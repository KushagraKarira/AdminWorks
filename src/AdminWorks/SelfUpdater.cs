using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AdminWorks
{
    internal sealed class ReleaseAssetInfo
    {
        public string TagName { get; set; }
        public string ExeUrl { get; set; }
        public string ShaUrl { get; set; }
        public string HtmlUrl { get; set; }
    }

    internal static class SelfUpdater
    {
        public static async Task<ReleaseAssetInfo> FetchLatestReleaseAsync()
        {
            string json = await SystemHelpers.SharedHttp
                .GetStringAsync($"https://api.github.com/repos/{Program.RepoSlug}/releases/latest")
                .ConfigureAwait(false);
            var map = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            if (map == null) return null;

            var info = new ReleaseAssetInfo
            {
                TagName = SystemHelpers.GetString(map, "tag_name", string.Empty),
                HtmlUrl = SystemHelpers.GetString(map, "html_url", Program.ReleasesUrl)
            };

            if (map.TryGetValue("assets", out object rawAssets) && rawAssets is ArrayList assets)
            {
                foreach (object item in assets)
                {
                    if (!(item is Dictionary<string, object> asset)) continue;
                    string name = SystemHelpers.GetString(asset, "name", string.Empty);
                    string url = SystemHelpers.GetString(asset, "browser_download_url", string.Empty);
                    if (string.Equals(name, "AdminWorks.exe", StringComparison.OrdinalIgnoreCase))
                        info.ExeUrl = url;
                    else if (string.Equals(name, "AdminWorks.exe.sha256", StringComparison.OrdinalIgnoreCase))
                        info.ShaUrl = url;
                }
            }
            return info;
        }

        public static async Task<bool> DownloadVerifyAndApplyAsync(
            ReleaseAssetInfo release,
            IWin32Window owner,
            Action<string, LogLevel> log)
        {
            if (release == null || string.IsNullOrEmpty(release.ExeUrl) || string.IsNullOrEmpty(release.ShaUrl))
            {
                log?.Invoke("Release assets missing; opening GitHub Releases page instead.", LogLevel.Warning);
                SystemHelpers.ShellOpen(release?.HtmlUrl ?? Program.ReleasesUrl);
                return false;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), $"AdminWorks_Update_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            string newExe = Path.Combine(tempDir, "AdminWorks.exe");

            try
            {
                log?.Invoke($"Downloading {release.TagName} checksum...", LogLevel.Exec);
                string shaText = await SystemHelpers.SharedHttp.GetStringAsync(release.ShaUrl).ConfigureAwait(false);
                string expectedHash = shaText.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];

                log?.Invoke($"Downloading AdminWorks.exe ({release.TagName})...", LogLevel.Exec);
                byte[] exeBytes = await SystemHelpers.SharedHttp.GetByteArrayAsync(release.ExeUrl).ConfigureAwait(false);
                File.WriteAllBytes(newExe, exeBytes);

                string actualHash = ComputeSha256(newExe);
                if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"SHA-256 mismatch! Expected {expectedHash}, got {actualHash}.");
                log?.Invoke($"SHA-256 verified: {actualHash.Substring(0, 16)}...", LogLevel.Success);

                bool isSigned = SystemHelpers.VerifyAnyValidSignature(newExe, out bool hasSignature, out string sigDetail);
                if (hasSignature && !isSigned)
                    throw new InvalidOperationException($"Downloaded EXE has an invalid Authenticode signature ({sigDetail}).");
                log?.Invoke(isSigned ? $"Authenticode signature valid: {sigDetail}" : "Binary is unsigned (SHA-256 verified against GitHub Release).",
                    isSigned ? LogLevel.Success : LogLevel.Warning);

                string currentExe = Application.ExecutablePath;
                string batchPath = Path.Combine(tempDir, "apply_update.cmd");
                string script =
                    "@echo off\r\n" +
                    "timeout /t 2 /nobreak >nul\r\n" +
                    $"move /Y \"{newExe}\" \"{currentExe}\" >nul\r\n" +
                    $"start \"\" \"{currentExe}\"\r\n" +
                    $"rmdir /S /Q \"{tempDir}\" >nul 2>&1\r\n";
                File.WriteAllText(batchPath, script, Encoding.ASCII);

                log?.Invoke("Update verified. Relaunching AdminWorks...", LogLevel.Success);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c \"{batchPath}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke($"In-app update failed: {ex.Message}", LogLevel.Error);
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                MessageBox.Show(owner, $"Automatic update failed:\n\n{ex.Message}\n\nOpening GitHub Releases so you can update manually.",
                    "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SystemHelpers.ShellOpen(release.HtmlUrl ?? Program.ReleasesUrl);
                return false;
            }
        }

        private static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty);
            }
        }
    }
}
