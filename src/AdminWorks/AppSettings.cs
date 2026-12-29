using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AdminWorks
{
    internal enum ThemeMode
    {
        System,
        Dark,
        Light
    }

    internal static class AppSettings
    {
        public static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AdminWorks");

        private static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");

        public static ThemeMode ThemePreference { get; private set; } = ThemeMode.System;

        public static void Load()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                var map = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                if (map != null && map.TryGetValue("themeMode", out object raw) && raw != null &&
                    Enum.TryParse(raw.ToString(), true, out ThemeMode parsed))
                {
                    ThemePreference = parsed;
                }
            }
            catch { }
        }

        public static void SaveThemeMode(ThemeMode mode)
        {
            ThemePreference = mode;
            try
            {
                Directory.CreateDirectory(AppDataDir);
                var data = new Dictionary<string, string> { ["themeMode"] = mode.ToString() };
                string json = SystemHelpers.FormatJsonIndented(new JavaScriptSerializer().Serialize(data));
                File.WriteAllText(SettingsPath, json, Encoding.UTF8);
            }
            catch { }
        }
    }
}
