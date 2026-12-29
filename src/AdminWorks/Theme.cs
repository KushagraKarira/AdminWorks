using System;
using System.Drawing;
using Microsoft.Win32;

namespace AdminWorks
{
    internal static class Theme
    {
        // Official Windows 11 (WinUI 3) Dark Mode neutral charcoal tokens
        public static readonly Color Bg = Color.FromArgb(32, 32, 32);              // #202020 SolidBackgroundFillColorBase
        public static readonly Color Header = Color.FromArgb(32, 32, 32);          // #202020 seamless Win11 titlebar/header
        public static readonly Color Sidebar = Color.FromArgb(32, 32, 32);         // #202020 seamless NavigationView pane
        public static readonly Color SidebarActive = Color.FromArgb(45, 45, 45);   // #2D2D2D NavigationViewItem selected
        public static readonly Color SidebarHover = Color.FromArgb(41, 41, 41);    // #292929 NavigationViewItem hover
        public static readonly Color Card = Color.FromArgb(43, 43, 43);            // #2B2B2B CardBackgroundFillColorDefault
        public static readonly Color CardHover = Color.FromArgb(50, 50, 50);       // #323232 CardBackgroundFillColorSecondary
        public static readonly Color CardBorder = Color.FromArgb(53, 53, 53);      // #353535 CardStrokeColorDefault
        public static readonly Color CardBorderHover = Color.FromArgb(69, 69, 69); // #454545 CardStrokeColorDefaultSolid
        public static readonly Color Divider = Color.FromArgb(51, 51, 51);         // #333333 DividerStrokeColorDefault

        // Windows 11 System Accent Color (reads user's real DWM accent; falls back to Win11 Dark default #60CDFF)
        public static readonly Color Accent;
        public static readonly Color AccentHover;
        public static readonly Color AccentPressed;
        public static readonly Color AccentSoft;
        public static readonly Color AccentText;
        public static readonly Color AccentGlow;

        static Theme()
        {
            Accent = ReadWindowsAccentColor(out AccentHover, out AccentPressed, out AccentText, out AccentSoft);
            AccentGlow = Accent;
        }

        // WinUI 3 semantic colors (Dark Mode)
        public static readonly Color Success = Color.FromArgb(108, 203, 95);       // #6CCB5F SystemFillColorSuccess
        public static readonly Color SuccessSoft = Color.FromArgb(34, 54, 32);     // subtle tinted surface
        public static readonly Color Warning = Color.FromArgb(252, 225, 0);        // #FCE100 SystemFillColorCaution
        public static readonly Color WarningSolid = Color.FromArgb(217, 155, 0);   // readable filled amber
        public static readonly Color Danger = Color.FromArgb(196, 43, 28);         // #C42B1C Win11 native Close/Critical
        public static readonly Color DangerText = Color.FromArgb(255, 153, 164);   // #FF99A4 SystemFillColorCritical

        // WinUI 3 Typography hierarchy
        public static readonly Color TextMain = Color.FromArgb(255, 255, 255);     // #FFFFFF TextFillColorPrimary
        public static readonly Color TextMuted = Color.FromArgb(197, 197, 197);    // #C5C5C5 TextFillColorSecondary
        public static readonly Color TextSubtle = Color.FromArgb(154, 154, 154);   // #9A9A9A TextFillColorTertiary

        // Console surfaces (neutral Win11 Terminal charcoal)
        public static readonly Color TerminalBg = Color.FromArgb(24, 24, 24);      // #181818
        public static readonly Color ConsoleBg = Color.FromArgb(17, 17, 17);       // #111111

        // WinUI 3 Control tokens
        public static readonly Color ControlBg = Color.FromArgb(50, 50, 50);       // #323232 ControlFillColorDefault
        public static readonly Color ControlHover = Color.FromArgb(59, 59, 59);    // #3B3B3B ControlFillColorSecondary
        public static readonly Color ControlPressed = Color.FromArgb(42, 42, 42);  // #2A2A2A ControlFillColorTertiary
        public static readonly Color ControlBorder = Color.FromArgb(69, 69, 69);   // #454545 ControlStrokeColorDefault
        public static readonly Color ControlTopHighlight = Color.FromArgb(84, 84, 84); // subtle top bevel highlight
        public static readonly Color TextBoxBg = Color.FromArgb(43, 43, 43);       // #2B2B2B AutoSuggestBox rest
        public static readonly Color TextBoxFocusBg = Color.FromArgb(31, 31, 31);  // #1F1F1F AutoSuggestBox focused
        public static readonly Color ToggleOffBorder = Color.FromArgb(155, 155, 155); // #9B9B9B WinUI 3 ToggleSwitch off stroke
        public static readonly Color ToggleOffKnob = Color.FromArgb(206, 206, 206);   // #CECECE WinUI 3 ToggleSwitch off knob
        public static readonly Color ProgressTrack = Color.FromArgb(61, 61, 61);   // #3D3D3D ProgressBar track

        // Static Segoe UI avoids GDI+ variable-font rendering glitches on .NET Framework 4.8
        public const string GlobalFont = "Segoe UI";
        public const string GlobalFontText = "Segoe UI";
        public static readonly string IconFont = ResolveIconFont();
        public const string SearchPlaceholder = "Find a setting or tool";

        // Cached shared font instances (cuts startup GDI allocations from ~500 to ~16)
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

        private static Color ReadWindowsAccentColor(out Color hover, out Color pressed, out Color onText, out Color soft)
        {
            Color accent = Color.FromArgb(96, 205, 255); // Official Win11 Dark default (#60CDFF)
            try
            {
                // AccentPalette bytes 4..7 hold AccentLight2 (used for primary dark-mode accent controls in WinUI 3)
                using (var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (key?.GetValue("AccentPalette") is byte[] palette && palette.Length >= 16)
                    {
                        Color light2 = Color.FromArgb(palette[4], palette[5], palette[6]);
                        // Ensure readable luminance on dark #202020 surface
                        double lum = (0.299 * light2.R + 0.587 * light2.G + 0.114 * light2.B) / 255.0;
                        if (lum >= 0.35)
                            accent = light2;
                    }
                }
            }
            catch { }

            hover = Blend(accent, Color.White, 0.14);
            pressed = Blend(accent, Color.Black, 0.12);
            double accentLum = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255.0;
            onText = accentLum >= 0.5 ? Color.Black : Color.White;
            soft = Blend(accent, Card, 0.80);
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
