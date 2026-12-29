using System;
using System.Security.Principal;
using System.Windows.Forms;

namespace AdminWorks
{
    internal static class Program
    {
        public const string AppVersion = "7.1";
        public const string RepoSlug = "KushagraKarira/AdminWorks";
        public const string RepoUrl = "https://github.com/KushagraKarira/AdminWorks";
        public const string ReleasesUrl = RepoUrl + "/releases";
        public const string AuthorName = "Kushagra Karira";
        public const string AuthorDomain = "KushagraKarira.com";
        public const string AuthorUrl = "https://KushagraKarira.com";

        [STAThread]
        private static void Main()
        {
            Application.ThreadException += (_, e) => ShowFatalError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex) ShowFatalError(ex);
            };

            try
            {
                if (!NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    try { NativeMethods.SetProcessDpiAwareness(2); }
                    catch { NativeMethods.SetProcessDPIAware(); }
                }
            }
            catch
            {
                try { NativeMethods.SetProcessDPIAware(); } catch { }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppSettings.Load();
            Theme.Apply(AppSettings.ThemePreference);

            if (!IsAdministrator())
            {
                MessageBox.Show(
                    "AdminWorks Pro requires Administrator privileges.\nPlease run this application as Administrator.",
                    "Administrator Rights Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            int build = Environment.OSVersion.Version.Build;
            if (build < 22000)
            {
                MessageBox.Show(
                    $"AdminWorks Pro v{AppVersion} is exclusively designed for Windows 11 (Build 22000 or higher).\n\nDetected Windows Build: {build}\nThis application cannot run on Windows 10 or earlier versions.",
                    "AdminWorks Pro - Windows 11 Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Stop);
                return;
            }

            try
            {
                Application.Run(new MainForm(build));
            }
            catch (Exception ex)
            {
                ShowFatalError(ex);
            }
        }

        private static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static void ShowFatalError(Exception ex)
        {
            try
            {
                MessageBox.Show(
                    $"A runtime error occurred in AdminWorks:\n\n{ex.Message}\n\n{ex.StackTrace}",
                    "AdminWorks Pro - Runtime Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
