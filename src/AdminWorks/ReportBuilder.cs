using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AdminWorks
{
    internal static class ReportBuilder
    {
        public static string GenerateHtmlReport(int osBuild)
        {
            var sections = new StringBuilder();
            var sb = new StringBuilder();

            // System Overview
            var overview = new List<(string k, string v)>
            {
                ("Computer Name", Environment.MachineName),
                ("Windows Build", $"Windows 11 (Build {osBuild})"),
                ("Architecture", Environment.Is64BitOperatingSystem ? "x64" : "x86"),
                ("Uptime", FormatUptime()),
                ("AdminWorks Version", $"v{Program.AppVersion}"),
                ("Generated (Local)", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
            };
            AppendTableSection(sections, "System Overview", overview);

            // CPU
            var cpuRows = SafeQuery("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, VirtualizationFirmwareEnabled FROM Win32_Processor");
            var cpuKv = new List<(string, string)>();
            foreach (var c in cpuRows)
            {
                cpuKv.Add(("Processor", SystemHelpers.GetString(c, "Name")));
                cpuKv.Add(("Cores / Threads", $"{SystemHelpers.GetString(c, "NumberOfCores")} / {SystemHelpers.GetString(c, "NumberOfLogicalProcessors")}"));
                cpuKv.Add(("Max Clock", $"{SystemHelpers.GetString(c, "MaxClockSpeed")} MHz"));
                cpuKv.Add(("Virtualization", SystemHelpers.GetString(c, "VirtualizationFirmwareEnabled")));
            }
            AppendTableSection(sections, "Processor & Virtualization", cpuKv);

            // Memory
            var memRows = SafeQuery("SELECT BankLabel, Capacity, Speed, Manufacturer FROM Win32_PhysicalMemory");
            double totGb = memRows.Sum(r => Convert.ToDouble(r["Capacity"] ?? 0)) / (1024d * 1024 * 1024);
            var memKv = new List<(string, string)> { ("Total Installed RAM", $"{Math.Round(totGb, 2)} GB ({memRows.Count} slot(s))") };
            foreach (var r in memRows)
            {
                double gb = Math.Round(Convert.ToDouble(r["Capacity"] ?? 0) / (1024d * 1024 * 1024), 2);
                memKv.Add(($"Slot {SystemHelpers.GetString(r, "BankLabel")}", $"{gb} GB @ {SystemHelpers.GetString(r, "Speed")} MHz ({SystemHelpers.GetString(r, "Manufacturer")})"));
            }
            AppendTableSection(sections, "Memory (RAM)", memKv);

            // GPU
            var gpuRows = SafeQuery("SELECT Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController");
            var gpuKv = new List<(string, string)>();
            foreach (var g in gpuRows)
            {
                gpuKv.Add((SystemHelpers.GetString(g, "Name"),
                    $"Driver {SystemHelpers.GetString(g, "DriverVersion")} — {SystemHelpers.GetString(g, "CurrentHorizontalResolution")}x{SystemHelpers.GetString(g, "CurrentVerticalResolution")} @ {SystemHelpers.GetString(g, "CurrentRefreshRate")} Hz"));
            }
            AppendTableSection(sections, "Graphics & Display", gpuKv);

            // Storage
            var diskRows = SafeQuery("SELECT DeviceId, FriendlyName, HealthStatus, MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage");
            var diskKv = new List<(string, string)>();
            foreach (var d in diskRows)
            {
                string h = SystemHelpers.GetString(d, "HealthStatus");
                string health = h == "0" ? "Healthy" : h == "1" ? "Warning" : h == "2" ? "Unhealthy" : h;
                string m = SystemHelpers.GetString(d, "MediaType");
                string media = m == "3" ? "HDD" : m == "4" ? "SSD" : m == "5" ? "SCM" : m;
                diskKv.Add(($"Disk #{SystemHelpers.GetString(d, "DeviceId")} ({SystemHelpers.GetString(d, "FriendlyName")})", $"Health: {health} | Media: {media}"));
            }
            AppendTableSection(sections, "Storage & S.M.A.R.T. Health", diskKv);

            // Security / Platform
            var secKv = new List<(string, string)>();
            var bb = SafeQuery("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
            var bios = SafeQuery("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
            secKv.Add(("Motherboard", bb != null ? $"{SystemHelpers.GetString(bb, "Manufacturer")} {SystemHelpers.GetString(bb, "Product")}" : "N/A"));
            if (bios != null)
            {
                string rel = "N/A";
                if (bios.TryGetValue("ReleaseDate", out object rd) && rd != null)
                {
                    try { rel = ManagementDateTimeConverter.ToDateTime(rd.ToString()).ToString("yyyy-MM-dd"); }
                    catch { rel = rd.ToString(); }
                }
                secKv.Add(("BIOS / UEFI", $"{SystemHelpers.GetString(bios, "SMBIOSBIOSVersion")} ({rel})"));
            }
            var tpm = SafeQuery("SELECT IsEnabled_InitialValue, IsActivated_InitialValue, SpecVersion FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm").FirstOrDefault();
            secKv.Add(("TPM 2.0", tpm != null
                ? $"Enabled: {SystemHelpers.GetString(tpm, "IsEnabled_InitialValue")} | Activated: {SystemHelpers.GetString(tpm, "IsActivated_InitialValue")} | Spec: {SystemHelpers.GetString(tpm, "SpecVersion")}"
                : "Not detected / restricted"));
            var dg = SafeQuery("SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard").FirstOrDefault();
            if (dg != null)
            {
                int vs = Convert.ToInt32(dg["VirtualizationBasedSecurityStatus"] ?? 0);
                secKv.Add(("VBS Status", vs == 0 ? "Disabled" : vs == 1 ? "Configured" : vs == 2 ? "Running" : "Unknown"));
            }
            bool hvci = SystemHelpers.RegDwordEquals(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
            secKv.Add(("Memory Integrity (HVCI)", hvci ? "Enabled" : "Disabled"));
            string sbStatus = "Unknown";
            SystemHelpers.RunPowerShell("try { Confirm-SecureBootUEFI } catch { 'Unsupported/Legacy' }", l => sbStatus = l.Trim());
            secKv.Add(("UEFI Secure Boot", sbStatus));
            AppendTableSection(sections, "Firmware & Platform Security", secKv);

            // Licensing
            var lic = SafeQuery("SELECT Name, LicenseStatus, Description FROM SoftwareLicensingProduct WHERE ApplicationId = '55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL").FirstOrDefault();
            if (lic != null)
            {
                int code = Convert.ToInt32(lic["LicenseStatus"] ?? 0);
                string status = code == 1 ? "Licensed" : code == 2 ? "OOB Grace" : code == 3 ? "OOT Grace" : code == 4 ? "Non-Genuine" : code == 5 ? "Notification" : "Unknown";
                AppendTableSection(sections, "Windows Activation", new List<(string, string)>
                {
                    ("Product", SystemHelpers.GetString(lic, "Name")),
                    ("Status", status),
                    ("Channel", SystemHelpers.GetString(lic, "Description"))
                });
            }

            // Network Adapters
            var netKv = new List<(string, string)>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
            {
                var props = ni.GetIPProperties();
                string ips = string.Join(", ", props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()));
                string dns = string.Join(", ", props.DnsAddresses.Select(d => d.ToString()));
                string gw = string.Join(", ", props.GatewayAddresses.Select(g => g.Address.ToString()));
                string speed = ni.Speed > 0 ? $"{ni.Speed / 1_000_000} Mbps" : "N/A";
                netKv.Add((ni.Name, $"IP: {(string.IsNullOrEmpty(ips) ? "N/A" : ips)} | GW: {(string.IsNullOrEmpty(gw) ? "N/A" : gw)} | DNS: {(string.IsNullOrEmpty(dns) ? "DHCP/None" : dns)} | Speed: {speed}"));
            }
            AppendTableSection(sections, "Active Network Adapters & DNS", netKv);

            // Listening Ports (top 40)
            var portKv = new List<(string, string)>();
            string netstat = SystemHelpers.RunProcessCapture("netstat.exe", "-ano -p TCP");
            var procMap = new Dictionary<int, string>();
            foreach (var p in Process.GetProcesses())
            {
                try { procMap[p.Id] = p.ProcessName; } catch { }
                finally { p.Dispose(); }
            }
            foreach (string line in netstat.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (portKv.Count >= 40) break;
                if (line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string[] parts = Regex.Split(line.Trim(), @"\s+");
                if (parts.Length >= 5 && int.TryParse(parts[4], out int pid))
                {
                    string pName = procMap.TryGetValue(pid, out string n) ? n : "System";
                    portKv.Add((parts[1], $"{pName} (PID {pid})"));
                }
            }
            AppendTableSection(sections, "Listening TCP Ports (Top 40)", portKv);

            sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">");
            sb.AppendLine($"<title>AdminWorks Diagnostic Report — {WebUtility.HtmlEncode(Environment.MachineName)}</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(":root{--bg:#f3f3f3;--card:#fff;--border:#e5e5e5;--text:#1a1a1a;--muted:#5c5c5c;--accent:#005fb8;}");
            sb.AppendLine("@media (prefers-color-scheme:dark){:root{--bg:#202020;--card:#2b2b2b;--border:#353535;--text:#fff;--muted:#c5c5c5;--accent:#60cdff;}}");
            sb.AppendLine("body{font-family:'Segoe UI',system-ui,sans-serif;background:var(--bg);color:var(--text);margin:0;padding:24px;}");
            sb.AppendLine(".wrap{max-width:960px;margin:0 auto;}h1{margin:0 0 4px;font-size:22px;}");
            sb.AppendLine(".sub{color:var(--muted);margin:0 0 20px;font-size:13px;}");
            sb.AppendLine("section{background:var(--card);border:1px solid var(--border);border-radius:8px;margin:0 0 16px;padding:16px 20px;}");
            sb.AppendLine("h2{margin:0 0 10px;font-size:14px;color:var(--accent);text-transform:uppercase;letter-spacing:.4px;}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:13px;}");
            sb.AppendLine("td{padding:6px 8px;border-top:1px solid var(--border);vertical-align:top;}");
            sb.AppendLine("tr:first-child td{border-top:none;}td.k{width:32%;color:var(--muted);font-weight:600;}");
            sb.AppendLine("@media print{body{background:#fff;color:#000;}section{border-color:#ccc;break-inside:avoid;}}");
            sb.AppendLine("</style></head><body><div class=\"wrap\">");
            sb.AppendLine($"<h1>AdminWorks Pro Diagnostic Report</h1><p class=\"sub\">{WebUtility.HtmlEncode(Environment.MachineName)} &bull; Generated {DateTime.Now:yyyy-MM-dd HH:mm:ss} &bull; AdminWorks v{Program.AppVersion}</p>");
            sb.Append(sections);
            sb.AppendLine($"<p class=\"sub\" style=\"text-align:center;margin-top:20px;\">Generated by <a href=\"{Program.RepoUrl}\" style=\"color:var(--accent);text-decoration:none;\">AdminWorks Pro v{Program.AppVersion}</a> &bull; Made by {WebUtility.HtmlEncode(Program.AuthorName)} (<a href=\"{Program.AuthorUrl}\" style=\"color:var(--accent);text-decoration:none;\">{WebUtility.HtmlEncode(Program.AuthorDomain)}</a>)</p>");
            sb.AppendLine("</div></body></html>");

            string outPath = Path.Combine(SystemHelpers.GetDesktopPath(), $"AdminWorks_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            return outPath;
        }

        private static void AppendTableSection(StringBuilder target, string title, List<(string key, string value)> rows)
        {
            target.Append("<section><h2>").Append(WebUtility.HtmlEncode(title)).Append("</h2>");
            if (rows.Count == 0)
            {
                target.Append("<p class=\"sub\">No data reported.</p>");
            }
            else
            {
                target.Append("<table>");
                foreach (var (k, v) in rows)
                {
                    target.Append("<tr><td class=\"k\">").Append(WebUtility.HtmlEncode(k))
                          .Append("</td><td>").Append(WebUtility.HtmlEncode(v)).Append("</td></tr>");
                }
                target.Append("</table>");
            }
            target.Append("</section>");
        }

        private static List<Dictionary<string, object>> SafeQuery(string query, string scope = @"root\cimv2")
        {
            try { return SystemHelpers.QueryWmi(query, scope); }
            catch { return new List<Dictionary<string, object>>(); }
        }

        private static string FormatUptime()
        {
            TimeSpan up = TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64());
            return $"{up.Days}d {up.Hours}h {up.Minutes}m";
        }
    }
}
