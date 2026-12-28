using System.Drawing;

namespace AdminWorks
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(16, 18, 24);
        public static readonly Color Header = Color.FromArgb(22, 26, 36);
        public static readonly Color Sidebar = Color.FromArgb(24, 28, 38);
        public static readonly Color SidebarActive = Color.FromArgb(35, 44, 62);
        public static readonly Color SidebarHover = Color.FromArgb(29, 36, 48);
        public static readonly Color Card = Color.FromArgb(26, 31, 42);
        public static readonly Color CardHover = Color.FromArgb(35, 43, 58);
        public static readonly Color CardBorder = Color.FromArgb(46, 56, 76);
        public static readonly Color Accent = Color.FromArgb(0, 120, 215);
        public static readonly Color AccentGlow = Color.FromArgb(96, 165, 250);
        public static readonly Color Success = Color.FromArgb(16, 185, 129);
        public static readonly Color Warning = Color.FromArgb(245, 158, 11);
        public static readonly Color Danger = Color.FromArgb(239, 68, 68);
        public static readonly Color TextMain = Color.FromArgb(249, 250, 251);
        public static readonly Color TextMuted = Color.FromArgb(160, 168, 182);
        public static readonly Color TextSubtle = Color.FromArgb(112, 122, 138);
        public static readonly Color TerminalBg = Color.FromArgb(11, 13, 17);
        public static readonly Color ConsoleBg = Color.FromArgb(6, 8, 11);

        public const string GlobalFont = "Segoe UI Variable Display";
        public const string GlobalFontText = "Segoe UI Variable Text";
        public const string IconFont = "Segoe Fluent Icons";
        public const string SearchPlaceholder = "Search tools, tweaks & features...";

        public static Font CreateMonoFont(float size)
        {
            var f = new Font("Cascadia Mono", size, FontStyle.Regular);
            if (!f.FontFamily.Name.Equals("Cascadia Mono", System.StringComparison.OrdinalIgnoreCase))
            {
                f.Dispose();
                f = new Font("Consolas", size, FontStyle.Regular);
            }
            return f;
        }
    }

    internal static class Icons
    {
        public const string Bullet = "\u2022";
        public const string Dot = "\u25CF";
        public const string EmDash = "\u2014";
        public const string Close = "\uE8BB";
        public const string Maximize = "\uE922";
        public const string Restore = "\uE923";
        public const string Minimize = "\uE921";
        public const string Search = "\uE721";
        public const string Bolt = "\uE945";
        public const string Maint = "\uE90F";
        public const string Perf = "\uE945";
        public const string Net = "\uE774";
        public const string Privacy = "\uE72E";
        public const string Context = "\uE8B7";
        public const string Hardware = "\uE7F8";
        public const string Apps = "\uEB49";
        public const string Admin = "\uE7EF";
        public const string Sparkle = "\uE7FC";
        public const string Shield = "\uEA18";
        public const string Refresh = "\uE72C";
        public const string Cpu = "\uE950";
        public const string Ram = "\uE7B8";
        public const string Disk = "\uEDA2";
        public const string Uptime = "\uE823";
        public const string Display = "\uE7F4";
    }
}
