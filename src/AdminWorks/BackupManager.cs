using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AdminWorks
{
    internal sealed class RegBackupEntry
    {
        public string Hive { get; set; }
        public string SubKey { get; set; }
        public string ValueName { get; set; }
        public bool Existed { get; set; }
        public string Kind { get; set; }
        public string Value { get; set; }
    }

    internal sealed class RegBackupSnapshot
    {
        public string TaskName { get; set; }
        public string CreatedUtc { get; set; }
        public List<RegBackupEntry> Entries { get; set; } = new List<RegBackupEntry>();
    }

    internal static class BackupManager
    {
        public static readonly string BackupsDir = Path.Combine(AppSettings.AppDataDir, "Backups");

        [ThreadStatic]
        private static RegBackupSnapshot _activeSession;

        [ThreadStatic]
        private static HashSet<string> _recordedKeys;

        public static void BeginSession(string taskName)
        {
            _activeSession = new RegBackupSnapshot
            {
                TaskName = taskName ?? "Task",
                CreatedUtc = DateTime.UtcNow.ToString("o")
            };
            _recordedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public static string EndSessionAndSave()
        {
            var session = _activeSession;
            _activeSession = null;
            _recordedKeys = null;

            if (session == null || session.Entries.Count == 0) return null;

            try
            {
                Directory.CreateDirectory(BackupsDir);
                string fileName = $"backup_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json";
                string fullPath = Path.Combine(BackupsDir, fileName);
                string json = SystemHelpers.FormatJsonIndented(new JavaScriptSerializer().Serialize(session));
                File.WriteAllText(fullPath, json, Encoding.UTF8);
                PruneOldBackups(maxCount: 30);
                return fullPath;
            }
            catch { return null; }
        }

        public static void RecordBeforeValueChange(RegistryHive hive, string subKey, string valueName)
        {
            if (_activeSession == null || _recordedKeys == null) return;
            string dedupe = $"{hive}|{subKey}|{valueName}";
            if (!_recordedKeys.Add(dedupe)) return;

            var entry = new RegBackupEntry
            {
                Hive = hive.ToString(),
                SubKey = subKey,
                ValueName = valueName ?? string.Empty
            };

            try
            {
                using (var baseKey = SystemHelpers.OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key != null && key.GetValueNames().Any(n => string.Equals(n, valueName ?? string.Empty, StringComparison.OrdinalIgnoreCase)))
                    {
                        var kind = key.GetValueKind(valueName ?? string.Empty);
                        object val = key.GetValue(valueName ?? string.Empty, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        entry.Existed = true;
                        entry.Kind = kind.ToString();
                        entry.Value = SerializeValue(kind, val);
                    }
                }
            }
            catch { }

            _activeSession.Entries.Add(entry);
        }

        public static void RecordBeforeTreeDelete(RegistryHive hive, string subKey)
        {
            if (_activeSession == null || _recordedKeys == null) return;
            try
            {
                using (var baseKey = SystemHelpers.OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key == null) return;
                    RecordKeyRecursive(hive, subKey, key);
                }
            }
            catch { }
        }

        private static void RecordKeyRecursive(RegistryHive hive, string path, RegistryKey key)
        {
            foreach (string name in key.GetValueNames())
                RecordBeforeValueChange(hive, path, name);

            foreach (string child in key.GetSubKeyNames())
            {
                using (var sub = key.OpenSubKey(child, false))
                {
                    if (sub != null)
                        RecordKeyRecursive(hive, $@"{path}\{child}", sub);
                }
            }
        }

        public static RegBackupSnapshot LoadSnapshot(string filePath)
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            return new JavaScriptSerializer().Deserialize<RegBackupSnapshot>(json);
        }

        public static int RestoreSnapshot(RegBackupSnapshot snapshot, Action<string, LogLevel> log)
        {
            if (snapshot?.Entries == null || snapshot.Entries.Count == 0) return 0;

            int restored = 0;
            // Temporarily detach active session so rollback doesn't recursively record itself
            var savedSession = _activeSession;
            _activeSession = null;
            try
            {
                foreach (var entry in snapshot.Entries)
                {
                    if (!Enum.TryParse(entry.Hive, true, out RegistryHive hive)) continue;
                    try
                    {
                        if (!entry.Existed)
                        {
                            SystemHelpers.DeleteRegValue(hive, entry.SubKey, entry.ValueName);
                            log?.Invoke($"Removed value: {entry.Hive}\\{entry.SubKey} [{entry.ValueName}]", LogLevel.Info);
                        }
                        else if (Enum.TryParse(entry.Kind, true, out RegistryValueKind kind))
                        {
                            object val = DeserializeValue(kind, entry.Value);
                            SystemHelpers.SetRegValue(hive, entry.SubKey, entry.ValueName, val, kind);
                            log?.Invoke($"Restored value: {entry.Hive}\\{entry.SubKey} [{entry.ValueName}]", LogLevel.Info);
                        }
                        restored++;
                    }
                    catch (Exception ex)
                    {
                        log?.Invoke($"Skipped {entry.SubKey} [{entry.ValueName}]: {ex.Message}", LogLevel.Warning);
                    }
                }
            }
            finally
            {
                _activeSession = savedSession;
            }
            return restored;
        }

        private static string SerializeValue(RegistryValueKind kind, object val)
        {
            if (val == null) return string.Empty;
            switch (kind)
            {
                case RegistryValueKind.Binary:
                    return val is byte[] bytes ? Convert.ToBase64String(bytes) : string.Empty;
                case RegistryValueKind.MultiString:
                    return val is string[] arr ? new JavaScriptSerializer().Serialize(arr) : "[]";
                default:
                    return Convert.ToString(val) ?? string.Empty;
            }
        }

        private static object DeserializeValue(RegistryValueKind kind, string raw)
        {
            switch (kind)
            {
                case RegistryValueKind.DWord:
                    return int.TryParse(raw, out int d) ? d : 0;
                case RegistryValueKind.QWord:
                    return long.TryParse(raw, out long q) ? q : 0L;
                case RegistryValueKind.Binary:
                    return string.IsNullOrEmpty(raw) ? Array.Empty<byte>() : Convert.FromBase64String(raw);
                case RegistryValueKind.MultiString:
                    return string.IsNullOrEmpty(raw)
                        ? Array.Empty<string>()
                        : new JavaScriptSerializer().Deserialize<string[]>(raw) ?? Array.Empty<string>();
                default:
                    return raw ?? string.Empty;
            }
        }

        private static void PruneOldBackups(int maxCount)
        {
            try
            {
                var files = new DirectoryInfo(BackupsDir)
                    .GetFiles("backup_*.json")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Skip(maxCount)
                    .ToList();
                foreach (var f in files)
                {
                    try { f.Delete(); } catch { }
                }
            }
            catch { }
        }
    }
}
