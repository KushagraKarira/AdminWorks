using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace AdminWorks
{
    internal enum LogLevel
    {
        Info,
        Exec,
        Success,
        Warning,
        Error
    }

    internal static class SystemHelpers
    {
        public static readonly HttpClient SharedHttp = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            try
            {
                SecurityProtocolType proto = ServicePointManager.SecurityProtocol | SecurityProtocolType.Tls12;
                if (Enum.IsDefined(typeof(SecurityProtocolType), "Tls13"))
                    proto |= (SecurityProtocolType)Enum.Parse(typeof(SecurityProtocolType), "Tls13");
                ServicePointManager.SecurityProtocol = proto;
            }
            catch { }

            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"AdminWorks/{Program.AppVersion}");
            return client;
        }

        public static string GetSystemDriveRoot()
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory);
            return !string.IsNullOrEmpty(root) ? root : "C:\\";
        }

        public static string EscapeDoubleQuotedArg(string value)
        {
            return (value ?? string.Empty).Replace("\"", "\\\"");
        }

        public static string GetDesktopPath()
        {
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrEmpty(desk) && Directory.Exists(desk)) return desk;
            string up = Environment.GetEnvironmentVariable("USERPROFILE");
            if (!string.IsNullOrEmpty(up))
            {
                string fallback = Path.Combine(up, "Desktop");
                if (Directory.Exists(fallback)) return fallback;
            }
            return Path.GetTempPath();
        }

        public static RegistryKey OpenBaseKey(RegistryHive hive)
        {
            return RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        }

        public static object GetRegValue(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                using (var baseKey = OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(subKey, false))
                    return key?.GetValue(valueName);
            }
            catch { return null; }
        }

        public static bool RegKeyExists(RegistryHive hive, string subKey)
        {
            try
            {
                using (var baseKey = OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(subKey, false))
                    return key != null;
            }
            catch { return false; }
        }

        public static bool RegDwordEquals(RegistryHive hive, string subKey, string valueName, int expected)
        {
            object val = GetRegValue(hive, subKey, valueName);
            if (val == null) return false;
            try { return Convert.ToInt32(val) == expected; }
            catch { return false; }
        }

        public static void SetRegValue(RegistryHive hive, string subKey, string valueName, object value, RegistryValueKind kind)
        {
            BackupManager.RecordBeforeValueChange(hive, subKey, valueName);
            using (var baseKey = OpenBaseKey(hive))
            using (var key = baseKey.CreateSubKey(subKey, true))
                key.SetValue(valueName, value, kind);
        }

        public static void DeleteRegValue(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                BackupManager.RecordBeforeValueChange(hive, subKey, valueName);
                using (var baseKey = OpenBaseKey(hive))
                using (var key = baseKey.OpenSubKey(subKey, true))
                    key?.DeleteValue(valueName, false);
            }
            catch { }
        }

        public static void DeleteRegTree(RegistryHive hive, string subKey)
        {
            try
            {
                BackupManager.RecordBeforeTreeDelete(hive, subKey);
                using (var baseKey = OpenBaseKey(hive))
                    baseKey.DeleteSubKeyTree(subKey, false);
            }
            catch { }
        }

        public static int RunProcess(
            string fileName,
            string arguments,
            Action<string> onLine = null,
            Encoding outputEncoding = null,
            CancellationToken cancellationToken = default,
            Action<Process> onStarted = null)
        {
            var enc = outputEncoding ?? Encoding.UTF8;
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments ?? string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = enc,
                StandardErrorEncoding = enc
            };

            using (var proc = new Process { StartInfo = psi })
            {
                if (onLine != null)
                {
                    proc.OutputDataReceived += (_, e) =>
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data))
                            onLine(e.Data.Replace("\0", string.Empty));
                    };
                    proc.ErrorDataReceived += (_, e) =>
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data))
                            onLine(e.Data.Replace("\0", string.Empty));
                    };
                }

                proc.Start();
                onStarted?.Invoke(proc);
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                while (!proc.WaitForExit(150))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        try { if (!proc.HasExited) proc.Kill(); } catch { }
                        throw new OperationCanceledException(cancellationToken);
                    }
                }
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        public static string RunProcessCapture(string fileName, string arguments, Encoding outputEncoding = null, CancellationToken cancellationToken = default)
        {
            var sb = new StringBuilder();
            RunProcess(fileName, arguments, line =>
            {
                lock (sb) sb.AppendLine(line);
            }, outputEncoding, cancellationToken);
            return sb.ToString();
        }

        public static int RunPowerShell(string command, Action<string> onLine = null, CancellationToken cancellationToken = default, Action<Process> onStarted = null)
        {
            string escaped = EscapeDoubleQuotedArg(command);
            return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -Command \"{escaped}\"", onLine, Encoding.UTF8, cancellationToken, onStarted);
        }

        public static void ShellOpen(string target)
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }

        public static bool CommandExists(string exeName)
        {
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                foreach (string dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string candidate = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(candidate)) return true;
                }
            }
            catch { }
            return false;
        }

        public static void RestartExplorer()
        {
            foreach (var p in Process.GetProcessesByName("explorer"))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
                finally { p.Dispose(); }
            }
            Thread.Sleep(600);
            if (Process.GetProcessesByName("explorer").Length == 0)
                ShellOpen("explorer.exe");
        }

        public static void StopServiceSafe(string serviceName)
        {
            try
            {
                using (var sc = new ServiceController(serviceName))
                {
                    if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                    }
                }
            }
            catch { }
        }

        public static void StartServiceSafe(string serviceName)
        {
            try
            {
                using (var sc = new ServiceController(serviceName))
                {
                    if (sc.Status != ServiceControllerStatus.Running && sc.Status != ServiceControllerStatus.StartPending)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                    }
                }
            }
            catch { }
        }

        public static void SetServiceStartType(string serviceName, string startMode)
        {
            RunProcess("sc.exe", $"config \"{serviceName}\" start= {startMode}");
        }

        public static bool IsServiceDisabled(string serviceName)
        {
            object val = GetRegValue(RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start");
            if (val == null) return false;
            try { return Convert.ToInt32(val) == 4; }
            catch { return false; }
        }

        public static long ClearDirectoryContents(string dirPath)
        {
            if (!Directory.Exists(dirPath)) return 0;
            long reclaimed = 0;
            foreach (string file in Directory.GetFiles(dirPath))
            {
                try
                {
                    var fi = new FileInfo(file);
                    long len = fi.Length;
                    File.SetAttributes(file, FileAttributes.Normal);
                    fi.Delete();
                    reclaimed += len;
                }
                catch { }
            }
            foreach (string dir in Directory.GetDirectories(dirPath))
            {
                try
                {
                    reclaimed += ClearDirectoryContents(dir);
                    Directory.Delete(dir, false);
                }
                catch { }
            }
            return reclaimed;
        }

        public static long GetDirectorySizeSafe(string dirPath)
        {
            if (!Directory.Exists(dirPath)) return 0;
            long total = 0;
            try
            {
                foreach (string file in Directory.GetFiles(dirPath))
                {
                    try { total += new FileInfo(file).Length; } catch { }
                }
                foreach (string dir in Directory.GetDirectories(dirPath))
                {
                    total += GetDirectorySizeSafe(dir);
                }
            }
            catch { }
            return total;
        }

        public static void DeleteMatchingFiles(string dirPath, string searchPattern)
        {
            if (!Directory.Exists(dirPath)) return;
            foreach (string file in Directory.GetFiles(dirPath, searchPattern))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); } catch { }
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024d * 1024 * 1024):0.00} GB";
            if (bytes >= 1024L * 1024) return $"{bytes / (1024d * 1024):0.0} MB";
            if (bytes >= 1024L) return $"{bytes / 1024d:0.0} KB";
            return $"{bytes} B";
        }

        public static List<Dictionary<string, object>> QueryWmi(string query, string scope = @"root\cimv2")
        {
            var results = new List<Dictionary<string, object>>();
            using (var searcher = new ManagementObjectSearcher(scope, query))
            using (var collection = searcher.Get())
            {
                foreach (ManagementBaseObject obj in collection)
                {
                    var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (PropertyData prop in obj.Properties)
                        row[prop.Name] = prop.Value;
                    results.Add(row);
                    obj.Dispose();
                }
            }
            return results;
        }

        public static string GetString(Dictionary<string, object> row, string key, string fallback = "N/A")
        {
            return row.TryGetValue(key, out object v) && v != null ? v.ToString().Trim() : fallback;
        }

        public static bool VerifyMicrosoftSignature(string filePath, out string detail)
        {
            bool valid = VerifyAnyValidSignature(filePath, out bool hasSig, out detail);
            if (!hasSig || !valid) return false;
            return detail.IndexOf("Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool VerifyAnyValidSignature(string filePath, out bool hasSignature, out string detail)
        {
            hasSignature = false;
            detail = "Unsigned";
            var fileInfo = new NativeMethods.WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(NativeMethods.WINTRUST_FILE_INFO)),
                pcwszFilePath = filePath
            };

            IntPtr pFileInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeMethods.WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fileInfo, pFileInfo, false);
                var data = new NativeMethods.WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(NativeMethods.WINTRUST_DATA)),
                    dwUIChoice = 2,          // WTD_UI_NONE
                    fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                    dwUnionChoice = 1,       // WTD_CHOICE_FILE
                    pFile = pFileInfo,
                    dwStateAction = 0        // WTD_STATEACTION_IGNORE
                };

                Guid action = NativeMethods.WINTRUST_ACTION_GENERIC_VERIFY_V2;
                int result = NativeMethods.WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                if (result == unchecked((int)0x800B0100)) // TRUST_E_NOSIGNATURE
                {
                    hasSignature = false;
                    detail = "No signature present";
                    return false;
                }

                hasSignature = true;
                if (result != 0)
                {
                    detail = $"WinVerifyTrust returned 0x{result:X8}";
                    return false;
                }

                using (var baseCert = X509Certificate.CreateFromSignedFile(filePath))
                using (var cert = new X509Certificate2(baseCert))
                {
                    detail = cert.Subject;
                    DateTime now = DateTime.UtcNow;
                    if (now < cert.NotBefore.ToUniversalTime() || now > cert.NotAfter.ToUniversalTime())
                    {
                        detail = $"Certificate expired or not yet valid ({cert.Subject})";
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(pFileInfo);
            }
        }

        public static string FormatJsonIndented(string json)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;
            var sb = new StringBuilder(json.Length * 2);
            bool inQuotes = false;
            bool escaped = false;
            int indent = 0;

            foreach (char ch in json)
            {
                if (escaped) { sb.Append(ch); escaped = false; continue; }
                if (ch == '\\' && inQuotes) { sb.Append(ch); escaped = true; continue; }
                if (ch == '"') { inQuotes = !inQuotes; sb.Append(ch); continue; }
                if (inQuotes) { sb.Append(ch); continue; }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch).AppendLine();
                        indent++;
                        sb.Append(' ', indent * 2);
                        break;
                    case '}':
                    case ']':
                        sb.AppendLine();
                        indent = Math.Max(0, indent - 1);
                        sb.Append(' ', indent * 2).Append(ch);
                        break;
                    case ',':
                        sb.Append(ch).AppendLine();
                        sb.Append(' ', indent * 2);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch)) sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
