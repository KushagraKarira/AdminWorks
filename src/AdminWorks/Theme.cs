using System;
using System.Drawing;
using Microsoft.Win32;

namespace AdminWorks
{
    internal static class Theme
    {
        public static ThemeMode ActiveMode { get; private set; } = ThemeMode.System;
        public static bool IsDark { get; private set; } = true;

        // Dynamic palette fields updated by Apply(ThemeMode)
        public static Color Bg;
        public static Color Header;
        public static Color Sidebar;
        public static Color SidebarActive;
        public static Color SidebarHover;
        public static Color Card;
        public static Color CardHover;
        public static Color CardBorder;
        public static Color CardBorderHover;
        public static Color Divider;

        public static Color Accent;
        public static Color AccentHover;
        public static Color AccentPressed;
        public static Color AccentSoft;
        public static Color AccentText;
        public static Color AccentGlow;

        public static Color Success;
        public static Color SuccessSoft;
        public static Color Warning;
        public static Color WarningSolid;
        public static Color Danger;
        public static Color DangerText;

        public static Color TextMain;
        public static Color TextMuted;
        public static Color TextSubtle;

        public static Color TerminalBg;
        public static Color ConsoleBg;

        public static Color ControlBg;
        public static Color ControlHover;
        public static Color ControlPressed;
        public static Color ControlBorder;
        public static Color ControlTopHighlight;
        public static Color TextBoxBg;
        public static Color TextBoxFocusBg;
        public static Color ToggleOffBorder;
        public static Color ToggleOffKnob;
        public static Color ProgressTrack;

        static Theme()
        {
            Apply(ThemeMode.System);
        }

        public static void Apply(ThemeMode mode)
        {
            ActiveMode = mode;
            IsDark = mode == ThemeMode.Dark || (mode == ThemeMode.System && ReadSystemIsDark());

            if (IsDark)
            {
                // Official Windows 11 (WinUI 3) Dark Mode neutral charcoal tokens
                Bg = Color.FromArgb(32, 32, 32);
                Header = Color.FromArgb(32, 32, 32);
                Sidebar = Color.FromArgb(32, 32, 32);
                SidebarActive = Color.FromArgb(45, 45, 45);
                SidebarHover = Color.FromArgb(41, 41, 41);
                Card = Color.FromArgb(43, 43, 43);
                CardHover = Color.FromArgb(50, 50, 50);
                CardBorder = Color.FromArgb(53, 53, 53);
                CardBorderHover = Color.FromArgb(69, 69, 69);
                Divider = Color.FromArgb(51, 51, 51);

                Accent = ReadWindowsAccentColor(true, out AccentHover, out AccentPressed, out AccentText, out AccentSoft);

                Success = Color.FromArgb(108, 203, 95);
                SuccessSoft = Color.FromArgb(34, 54, 32);
                Warning = Color.FromArgb(252, 225, 0);
                WarningSolid = Color.FromArgb(217, 155, 0);
                Danger = Color.FromArgb(196, 43, 28);
                DangerText = Color.FromArgb(255, 153, 164);

                TextMain = Color.FromArgb(255, 255, 255);
                TextMuted = Color.FromArgb(197, 197, 197);
                TextSubtle = Color.FromArgb(154, 154, 154);

                TerminalBg = Color.FromArgb(24, 24, 24);
                ConsoleBg = Color.FromArgb(17, 17, 17);

                ControlBg = Color.FromArgb(50, 50, 50);
                ControlHover = Color.FromArgb(59, 59, 59);
                ControlPressed = Color.FromArgb(42, 42, 42);
                ControlBorder = Color.FromArgb(69, 69, 69);
                ControlTopHighlight = Color.FromArgb(84, 84, 84);
                TextBoxBg = Color.FromArgb(43, 43, 43);
                TextBoxFocusBg = Color.FromArgb(31, 31, 31);
                ToggleOffBorder = Color.FromArgb(155, 155, 155);
                ToggleOffKnob = Color.FromArgb(206, 206, 206);
                ProgressTrack = Color.FromArgb(61, 61, 61);
            }
            else
            {
                // Official Windows 11 (WinUI 3) Light Mode tokens
                Bg = Color.FromArgb(243, 243, 243);
                Header = Color.FromArgb(243, 243, 243);
                Sidebar = Color.FromArgb(243, 243, 243);
                SidebarActive = Color.FromArgb(234, 234, 234);
                SidebarHover = Color.FromArgb(230, 230, 230);
                Card = Color.FromArgb(255, 255, 255);
                CardHover = Color.FromArgb(249, 249, 249);
                CardBorder = Color.FromArgb(229, 229, 229);
                CardBorderHover = Color.FromArgb(204, 204, 204);
                Divider = Color.FromArgb(229, 229, 229);

                Accent = ReadWindowsAccentColor(false, out AccentHover, out AccentPressed, out AccentText, out AccentSoft);

                Success = Color.FromArgb(15, 123, 15);
                SuccessSoft = Color.FromArgb(223, 246, 221);
                Warning = Color.FromArgb(157, 93, 0);
                WarningSolid = Color.FromArgb(217, 155, 0);
                Danger = Color.FromArgb(196, 43, 28);
                DangerText = Color.FromArgb(196, 43, 28);

                TextMain = Color.FromArgb(26, 26, 26);
                TextMuted = Color.FromArgb(92, 92, 92);
                TextSubtle = Color.FromArgb(118, 118, 118);

                TerminalBg = Color.FromArgb(236, 236, 236);
                ConsoleBg = Color.FromArgb(250, 250, 250);

                ControlBg = Color.FromArgb(251, 251, 251);
                ControlHover = Color.FromArgb(243, 243, 243);
                ControlPressed = Color.FromArgb(234, 234, 234);
                ControlBorder = Color.FromArgb(214, 214, 214);
                ControlTopHighlight = Color.FromArgb(255, 255, 255);
                TextBoxBg = Color.FromArgb(255, 255, 255);
                TextBoxFocusBg = Color.FromArgb(255, 255, 255);
                ToggleOffBorder = Color.FromArgb(134, 134, 134);
                ToggleOffKnob = Color.FromArgb(92, 92, 92);
                ProgressTrack = Color.FromArgb(218, 218, 218);
            }
            AccentGlow = Accent;
        }

        public static bool ReadSystemIsDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    object val = key?.GetValue("AppsUseLightTheme");
                    if (val != null) return Convert.ToInt32(val) == 0;
                }
            }
            catch { }
            return true;
        }

        public const string GlobalFont = "Segoe UI";
        public const string GlobalFontText = "Segoe UI";
        public static readonly string IconFont = ResolveIconFont();
        public const string SearchPlaceholder = "Find a setting or tool";

        public static readonly Font BrandFont = new Font(GlobalFont, 10.5f, FontStyle.Bold);
        public static readonly Font BadgeFont = new Font(GlobalFont, 7f, FontStyle.Bold);
        public static readonly Font SubFont = new Font(GlobalFont, 7.5f, FontStyle.Regular);
        public static readonly Font BannerTitleFont = new Font(GlobalFont, 15f, FontStyle.Bold);
        public static readonly Font BannerDescFont = new Font(GlobalFont, 9f, FontStyle.Regular);
        public static readonly Font NavSectionFont = new Font(GlobalFont, 7f, FontStyle.Bold);
        public static readonly Font NavFont = new Font(GlobalFont, 9f, FontStyle.Regular);
        public static readonly Font NavFontActive = new Font(GlobalFont, 9f, FontStyle.Bold);
        public static readonly Font StatTitleFont = new Font(GlobalFont, 7.25f, FontStyle.Regular);
        public static readonly Font StatValueFont = new Font(GlobalFont, 10.5f, FontStyle.Bold);
        public static readonly Font CardTitleFont = new Font(GlobalFont, 9.5f, FontStyle.Bold);
        public static readonly Font CardCategoryFont = new Font(GlobalFont, 7.5f, FontStyle.Regular);
        public static readonly Font CardDescFont = new Font(GlobalFontText, 8.25f, FontStyle.Regular);
        public static readonly Font ButtonFont = new Font(GlobalFont, 8.25f, FontStyle.Regular);
        public static readonly Font ToggleFont = new Font(GlobalFont, 8.5f, FontStyle.Regular);
        public static readonly Font SearchFont = new Font(GlobalFont, 9f, FontStyle.Regular);
        public static readonly Font ConsoleHeaderFont = new Font(GlobalFont, 8f, FontStyle.Bold);

        public static readonly Font IconLogoFont = new Font(IconFont, 11.5f, FontStyle.Regular);
        public static readonly Font IconBannerFont = new Font(IconFont, 14f, FontStyle.Regular);
        public static readonly Font IconNavFont = new Font(IconFont, 10.5f, FontStyle.Regular);
        public static readonly Font IconCardFont = new Font(IconFont, 11.5f, FontStyle.Regular);
        public static readonly Font IconStatFont = new Font(IconFont, 9.5f, FontStyle.Regular);
        public static readonly Font IconSearchFont = new Font(IconFont, 9f, FontStyle.Regular);
        public static readonly Font IconCaptionFont = new Font(IconFont, 8f, FontStyle.Regular);

        private static Color ReadWindowsAccentColor(bool isDark, out Color hover, out Color pressed, out Color onText, out Color soft)
        {
            Color accent = isDark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 95, 184);
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (key?.GetValue("AccentPalette") is byte[] palette && palette.Length >= 24)
                    {
                        // Dark mode uses AccentLight2 (bytes 4..6); Light mode uses AccentDark1 (bytes 16..18)
                        int offset = isDark ? 4 : 16;
                        Color candidate = Color.FromArgb(palette[offset], palette[offset + 1], palette[offset + 2]);
                        double lum = (0.299 * candidate.R + 0.587 * candidate.G + 0.114 * candidate.B) / 255.0;
                        if ((isDark && lum >= 0.35) || (!isDark && lum <= 0.65))
                            accent = candidate;
                    }
                }
            }
            catch { }

            hover = isDark ? Blend(accent, Color.White, 0.14) : Blend(accent, Color.Black, 0.10);
            pressed = isDark ? Blend(accent, Color.Black, 0.12) : Blend(accent, Color.Black, 0.20);
            double accentLum = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255.0;
            onText = accentLum >= 0.5 ? Color.Black : Color.White;
            soft = Blend(accent, isDark ? Color.FromArgb(43, 43, 43) : Color.White, isDark ? 0.80 : 0.88);
            return accent;
        }

        private static Color Blend(Color a, Color b, double amountB)
        {
            double amountA = 1.0 - amountB;
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round(a.R * amountA + b.R * amountB))),
                Math.Max(0, Math.Min(255, (int)Math.Round(a.G * amountA + b.G * amountB))),
                Math.Max(0, Math.Min(255, (int)Math.Round(a.B * amountA + b.B * amountB))));
        }

        private static string ResolveIconFont()
        {
            using (var test = new Font("Segoe Fluent Icons", 10f))
            {
                if (test.FontFamily.Name.Equals("Segoe Fluent Icons", StringComparison.OrdinalIgnoreCase))
                    return "Segoe Fluent Icons";
            }
            return "Segoe MDL2 Assets";
        }

        public static Font CreateMonoFont(float size)
        {
            var f = new Font("Cascadia Mono", size, FontStyle.Regular);
            if (!f.FontFamily.Name.Equals("Cascadia Mono", StringComparison.OrdinalIgnoreCase))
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
        public const string Preset = "\uE71D";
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
        public const string Clean = "\uE74D";
        public const string ThemeIcon = "\uE790";
        public const string History = "\uE81C";
        public const string Report = "\uE9F9";
        public const string Info = "\uE946";
    }
}
