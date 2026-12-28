using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AdminWorks
{
    internal sealed class TabDef
    {
        public string Id { get; set; }
        public string Icon { get; set; }
        public string Name { get; set; }
        public string Desc { get; set; }
        public List<CardDef> Cards { get; set; } = new List<CardDef>();
    }

    internal sealed class CardDef
    {
        public string Icon { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public bool IsToggle { get; set; }
        public bool RunOnUiThread { get; set; }

        public Action<ActionContext> Execute { get; set; }
        public Action<ActionContext, Win11Button> ExecuteOnUi { get; set; }

        public Func<bool> CheckState { get; set; }
        public Action<ActionContext> Enable { get; set; }
        public Action<ActionContext> Disable { get; set; }

        public static CardDef Action(string icon, string title, string category, string desc, Action<ActionContext> execute)
            => new CardDef { Icon = icon, Title = title, Category = category, Description = desc, Execute = execute };

        public static CardDef UiAction(string icon, string title, string category, string desc, Action<ActionContext, Win11Button> executeOnUi)
            => new CardDef { Icon = icon, Title = title, Category = category, Description = desc, RunOnUiThread = true, ExecuteOnUi = executeOnUi };

        public static CardDef Toggle(string icon, string title, string category, string desc, Func<bool> check, Action<ActionContext> enable, Action<ActionContext> disable)
            => new CardDef { Icon = icon, Title = title, Category = category, Description = desc, IsToggle = true, CheckState = check, Enable = enable, Disable = disable };

        public static CardDef RegToggle(string icon, string title, string category, string desc, RegistryHive hive, string subKey, string name, int onVal = 1, int offVal = 0, bool restartExplorer = false)
        {
            return Toggle(
                icon, title, category, desc,
                () => SystemHelpers.RegDwordEquals(hive, subKey, name, onVal),
                ctx =>
                {
                    SystemHelpers.SetRegValue(hive, subKey, name, onVal, RegistryValueKind.DWord);
                    if (restartExplorer) SystemHelpers.RestartExplorer();
                    ctx.Log($"{title} enabled.", LogLevel.Success);
                },
                ctx =>
                {
                    SystemHelpers.SetRegValue(hive, subKey, name, offVal, RegistryValueKind.DWord);
                    if (restartExplorer) SystemHelpers.RestartExplorer();
                    ctx.Log($"{title} disabled.", LogLevel.Warning);
                });
        }
    }

    internal sealed class ActionContext
    {
        public Action<string, LogLevel> Log { get; }
        public Func<string, string, bool> Confirm { get; }
        public Action<Win11Button> ExportProfile { get; }
        public Action<Win11Button> ImportProfile { get; }

        public ActionContext(
            Action<string, LogLevel> log,
            Func<string, string, bool> confirm,
            Action<Win11Button> exportProfile,
            Action<Win11Button> importProfile)
        {
            Log = log;
            Confirm = confirm;
            ExportProfile = exportProfile;
            ImportProfile = importProfile;
        }
    }

    internal static class ActionCatalog
    {
        public static List<TabDef> BuildTabs()
        {
            return new List<TabDef>
            {
                BuildMaintenanceTab(),
                BuildPerformanceTab(),
                BuildNetworkTab(),
                BuildPrivacyTab(),
                BuildContextTab(),
                BuildHardwareTab(),
                BuildAppsTab(),
                BuildAdminTab()
            };
        }

        private static TabDef BuildMaintenanceTab() => new TabDef
        {
            Id = "Maint",
            Icon = Icons.Maint,
            Name = "Maintenance",
            Desc = "DISM, SFC, WinSxS reduction, Component Repair & Event Log Cleaning",
            Cards =
            {
                CardDef.Action(Icons.Maint, "Deep System Repair", "DISM & SFC",
                    "Executes DISM Component Cleanup and System File Checker (SFC) integrity restoration.", ctx =>
                {
                    ctx.Log("Beginning DISM /Online /Cleanup-Image /RestoreHealth...", LogLevel.Warning);
                    int dismCode = SystemHelpers.RunProcess("DISM.exe", "/Online /Cleanup-Image /RestoreHealth", l => ctx.Log(l, LogLevel.Info));
                    ctx.Log("Running System File Checker (sfc /scannow)...", LogLevel.Warning);
                    int sfcCode = SystemHelpers.RunProcess("sfc.exe", "/scannow", l => ctx.Log(l, LogLevel.Info), Encoding.Unicode);
                    ctx.Log($"System file integrity check complete (DISM exit: {dismCode}, SFC exit: {sfcCode}).",
                        dismCode == 0 && sfcCode == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Maint, "Clean Component Store", "WinSxS Reduction",
                    "Shrinks WinSxS store with /StartComponentCleanup /ResetBase.", ctx =>
                {
                    ctx.Log("Shrinking WinSxS component store...", LogLevel.Warning);
                    int code = SystemHelpers.RunProcess("DISM.exe", "/Online /Cleanup-Image /StartComponentCleanup /ResetBase", l => ctx.Log(l, LogLevel.Info));
                    ctx.Log(code == 0 ? "WinSxS Component store pruned." : $"DISM completed with exit code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Refresh, "Reset Windows Update", "Update Repair",
                    "Purges stuck SoftwareDistribution & Catroot2 caches and restarts services.", ctx =>
                {
                    ctx.Log("Halting Windows Update & cryptographic services...", LogLevel.Warning);
                    foreach (string svc in new[] { "wuauserv", "bits", "cryptsvc" }) SystemHelpers.StopServiceSafe(svc);
                    string sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    SystemHelpers.ClearDirectoryContents(Path.Combine(sysRoot, "SoftwareDistribution"));
                    SystemHelpers.ClearDirectoryContents(Path.Combine(sysRoot, "System32", "catroot2"));
                    foreach (string svc in new[] { "wuauserv", "bits", "cryptsvc" }) SystemHelpers.StartServiceSafe(svc);
                    ctx.Log("Windows Update cache reset and services restarted.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Context, "Rebuild Icon & Font Cache", "Explorer Repair",
                    "Clears corrupted thumbnail, font, and Windows Explorer icon databases.", ctx =>
                {
                    ctx.Log("Rebuilding icon and font cache...", LogLevel.Exec);
                    foreach (var p in Process.GetProcessesByName("explorer"))
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                        finally { p.Dispose(); }
                    }
                    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    try { File.Delete(Path.Combine(localAppData, "IconCache.db")); } catch { }
                    string explorerDir = Path.Combine(localAppData, "Microsoft", "Windows", "Explorer");
                    SystemHelpers.DeleteMatchingFiles(explorerDir, "iconcache*");
                    SystemHelpers.DeleteMatchingFiles(explorerDir, "thumbcache*");
                    System.Threading.Thread.Sleep(700);
                    SystemHelpers.ShellOpen("explorer.exe");
                    ctx.Log("Icon and font caches purged and rebuilt.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Disk, "Clear Delivery Optimization", "Disk Reclaim",
                    "Purges residual Windows Update peer-to-peer delivery caches to free gigabytes.", ctx =>
                {
                    ctx.Log("Purging Delivery Optimization cache...", LogLevel.Exec);
                    int code = SystemHelpers.RunPowerShell("Delete-DeliveryOptimizationCache -Force -ErrorAction Stop");
                    if (code != 0)
                    {
                        SystemHelpers.StopServiceSafe("dosvc");
                        string sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        string doCache = Path.Combine(sysRoot, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache");
                        SystemHelpers.ClearDirectoryContents(doCache);
                        SystemHelpers.StartServiceSafe("dosvc");
                    }
                    ctx.Log("Delivery Optimization cache purged.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Admin, "Repair WMI Repository", "WMI Fix",
                    "Verifies and repairs corrupt Windows Management Instrumentation (WMI) repositories.", ctx =>
                {
                    SystemHelpers.RunProcess("winmgmt.exe", "/verifyrepository", l => ctx.Log(l, LogLevel.Info));
                    int code = SystemHelpers.RunProcess("winmgmt.exe", "/salvagerepository", l => ctx.Log(l, LogLevel.Warning));
                    ctx.Log(code == 0 ? "WMI repository salvaged and verified." : $"WMI salvage exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Maint, "Reset Print Spooler", "Printer Fix",
                    "Clears stuck printer queue files and restarts the Print Spooler service.", ctx =>
                {
                    SystemHelpers.StopServiceSafe("Spooler");
                    string sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    SystemHelpers.ClearDirectoryContents(Path.Combine(sysRoot, "System32", "Spool", "Printers"));
                    SystemHelpers.StartServiceSafe("Spooler");
                    ctx.Log("Print Spooler reset and queue cleared.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Admin, "Purge Windows Event Logs", "Log Cleaner",
                    "Clears Application, System, and Setup event logs to free space (preserves Security audit log).", ctx =>
                {
                    if (!ctx.Confirm(
                        "Are you sure you want to clear Windows Event Logs (Application, System, Setup, etc.)?\n\nThe Security audit log will be preserved. This action is irreversible.",
                        "Confirm Event Log Purge"))
                    {
                        ctx.Log("Event Log purge cancelled by user.", LogLevel.Info);
                        return;
                    }
                    ctx.Log("Purging Windows Event Logs (preserving Security)...", LogLevel.Exec);
                    int cleared = 0;
                    var session = EventLogSession.GlobalSession;
                    foreach (string logName in session.GetLogNames())
                    {
                        if (string.Equals(logName, "Security", StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            var info = session.GetLogInformation(logName, PathType.LogName);
                            if (info?.RecordCount > 0)
                            {
                                session.ClearLog(logName);
                                ctx.Log($"Cleared: {logName}", LogLevel.Info);
                                cleared++;
                            }
                        }
                        catch { }
                    }
                    ctx.Log($"Windows Event Logs purge completed ({cleared} logs cleared; Security log preserved).", LogLevel.Success);
                }),

                CardDef.Action(Icons.Disk, "Empty All Recycle Bins", "Disk Reclaim",
                    "Purges deleted files in the Recycle Bin across all local and removable volumes.", ctx =>
                {
                    ctx.Log("Emptying Recycle Bin on all drives...", LogLevel.Exec);
                    NativeMethods.SHEmptyRecycleBin(
                        IntPtr.Zero, null,
                        NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND);
                    ctx.Log("Recycle Bins emptied successfully.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Refresh, "Rebuild Windows Search Index", "Search Fix",
                    "Stops search service, resets index catalog database, and forces rebuild.", ctx =>
                {
                    ctx.Log("Resetting Windows Search indexing database...", LogLevel.Warning);
                    SystemHelpers.StopServiceSafe("wsearch");
                    SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Search", "SetupCompletedSuccessfully", 0, RegistryValueKind.DWord);
                    SystemHelpers.StartServiceSafe("wsearch");
                    ctx.Log("Windows Search indexing service reset and catalog rebuilding.", LogLevel.Success);
                })
            }
        };

        private static TabDef BuildPerformanceTab() => new TabDef
        {
            Id = "Perf",
            Icon = Icons.Perf,
            Name = "Performance",
            Desc = "Power plans, Thread priority separation, RAM & Latency Tuning",
            Cards =
            {
                CardDef.Action(Icons.Perf, "Ultimate Power Plan", "Power Scheme",
                    "Unlocks and activates the hidden Windows Ultimate Performance power plan.", ctx =>
                {
                    const string ultimateGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
                    string output = SystemHelpers.RunProcessCapture("powercfg.exe", $"-duplicatescheme {ultimateGuid}");
                    var m = Regex.Match(output, @"([a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12})", RegexOptions.IgnoreCase);
                    string target = m.Success ? m.Groups[1].Value : ultimateGuid;
                    int code = SystemHelpers.RunProcess("powercfg.exe", $"/setactive {target}");
                    SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0", RegistryValueKind.String);
                    ctx.Log(code == 0 ? "Ultimate Performance power plan applied." : $"powercfg exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Sparkle, "Visual Responsiveness", "UI Boost",
                    "Disables window animations, fading effects, and acrylic transparency for max FPS without clobbering font smoothing.", ctx =>
                {
                    SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 2, RegistryValueKind.DWord);
                    SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", RegistryValueKind.String);
                    SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0", RegistryValueKind.String);
                    SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, RegistryValueKind.DWord);
                    ctx.Log("Visual latency minimized and UI animations disabled.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Cpu, "Foreground CPU Boost", "Thread Priority",
                    "Configures Win32PrioritySeparation to prioritize foreground applications.", ctx =>
                {
                    SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, RegistryValueKind.DWord);
                    ctx.Log("Foreground app priority separation optimized (Value: 38).", LogLevel.Success);
                }),

                CardDef.RegToggle(Icons.Sparkle, "Kill GameDVR & Capture", "Gaming Latency",
                    "Disables Xbox GameDVR background screen recording to eliminate micro-stuttering.",
                    RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1),

                CardDef.Toggle(Icons.Disk, "Compact OS Compression", "Storage & Power",
                    "Toggles Windows 11 Compact OS system binary compression to save 4-8 GB SSD storage with near-zero latency impact.",
                    () => SystemHelpers.RunProcessCapture("compact.exe", "/compactos:query")
                        .IndexOf("is in the compact state", StringComparison.OrdinalIgnoreCase) >= 0,
                    ctx =>
                    {
                        int code = SystemHelpers.RunProcess("compact.exe", "/compactos:always", l => ctx.Log(l, LogLevel.Info));
                        ctx.Log(code == 0 ? "Compact OS compression enabled." : $"compact.exe exited with code {code}.",
                            code == 0 ? LogLevel.Success : LogLevel.Warning);
                    },
                    ctx =>
                    {
                        int code = SystemHelpers.RunProcess("compact.exe", "/compactos:never", l => ctx.Log(l, LogLevel.Info));
                        ctx.Log(code == 0 ? "Compact OS compression disabled." : $"compact.exe exited with code {code}.",
                            code == 0 ? LogLevel.Warning : LogLevel.Error);
                    }),

                CardDef.Toggle(Icons.Disk, "Disable Hibernation", "Storage & Power",
                    "Runs 'powercfg -h off' to eliminate hiberfil.sys and free gigabytes of drive space.",
                    () =>
                    {
                        bool regDisabled = SystemHelpers.RegDwordEquals(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 0);
                        return regDisabled || !File.Exists(Path.Combine(SystemHelpers.GetSystemDriveRoot(), "hiberfil.sys"));
                    },
                    ctx =>
                    {
                        SystemHelpers.RunProcess("powercfg.exe", "-h off");
                        ctx.Log("Hibernation disabled (hiberfil.sys removed).", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.RunProcess("powercfg.exe", "-h on");
                        ctx.Log("Hibernation enabled (hiberfil.sys restored).", LogLevel.Warning);
                    }),

                CardDef.Action(Icons.Hardware, "Disable USB Suspend", "Hardware Latency",
                    "Disables USB Selective Suspend to prevent disconnects on peripherals.", ctx =>
                {
                    const string usbSub = "2a84c312-a001-40c3-b31f-1393d254d070";
                    const string usbSet = "48e6b7a6-50f2-4389-a784-1779c7b048db";
                    SystemHelpers.RunProcess("powercfg.exe", $"/SETACVALUEINDEX SCHEME_CURRENT {usbSub} {usbSet} 0");
                    SystemHelpers.RunProcess("powercfg.exe", $"/SETDCVALUEINDEX SCHEME_CURRENT {usbSub} {usbSet} 0");
                    SystemHelpers.RunProcess("powercfg.exe", "/setactive SCHEME_CURRENT");
                    ctx.Log("USB Selective Suspend disabled (AC & DC).", LogLevel.Success);
                }),

                CardDef.RegToggle(Icons.Display, "Auto HDR for Gaming", "DirectX Gaming",
                    "Toggles system-wide Auto HDR for DirectX 11 and 12 games on compatible displays.",
                    RegistryHive.CurrentUser, @"Software\Microsoft\Direct3D", "EnableAutoHDR", 1, 0),

                CardDef.Toggle(Icons.Sparkle, "Windowed Game Latency", "Gaming Boost",
                    "Upgrades presentation model for windowed games in Windows 11 to minimize latency & enable VRR.",
                    () => (SystemHelpers.GetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings")?.ToString() ?? "")
                        .IndexOf("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase) >= 0,
                    ctx =>
                    {
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;", RegistryValueKind.String);
                        ctx.Log("Windowed Game Optimizations enabled.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings");
                        ctx.Log("Windowed Game Optimizations restored to default.", LogLevel.Warning);
                    }),

                CardDef.Action(Icons.Shield, "Core Isolation (HVCI) Audit", "Security & VBS",
                    "Audits Virtualization-Based Security (VBS) and Hypervisor-Enforced Code Integrity (Memory Integrity).", ctx =>
                {
                    ctx.Log("Auditing Windows 11 Virtualization-Based Security (VBS)...", LogLevel.Exec);
                    try
                    {
                        var rows = SystemHelpers.QueryWmi("SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard");
                        if (rows.Count > 0)
                        {
                            int status = Convert.ToInt32(rows[0]["VirtualizationBasedSecurityStatus"] ?? 0);
                            string label = status == 0 ? "Disabled" : status == 1 ? "Enabled (Configured)" : status == 2 ? "Running (Active)" : "Unknown";
                            ctx.Log($"VBS Security Status: {label}", status == 2 ? LogLevel.Success : LogLevel.Warning);
                            bool hvci = SystemHelpers.RegDwordEquals(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
                            ctx.Log($"Memory Integrity (HVCI): {(hvci ? "Enabled (Active)" : "Disabled")}", hvci ? LogLevel.Success : LogLevel.Info);
                        }
                        else
                        {
                            ctx.Log("DeviceGuard VBS provider returned no data.", LogLevel.Warning);
                        }
                    }
                    catch (Exception ex)
                    {
                        ctx.Log($"DeviceGuard VBS provider not accessible: {ex.Message}", LogLevel.Warning);
                    }
                })
            }
        };

        private static TabDef BuildNetworkTab() => new TabDef
        {
            Id = "Net",
            Icon = Icons.Net,
            Name = "Network & DNS",
            Desc = "DNS benchmarks, Wi-Fi audit, TCP/IP stack, RDP & Port Listeners",
            Cards =
            {
                CardDef.Action(Icons.Net, "Reset Network Stack", "Network Repair",
                    "Performs full TCP/IP reset, Winsock catalog repair, and DNS cache flush.", ctx =>
                {
                    ctx.Log("Resetting network adapters & Winsock stack...", LogLevel.Warning);
                    SystemHelpers.RunProcess("ipconfig.exe", "/flushdns");
                    SystemHelpers.RunProcess("netsh.exe", "int ip reset");
                    SystemHelpers.RunProcess("netsh.exe", "winsock reset");
                    ctx.Log("Network stack successfully reset. (Reboot recommended)", LogLevel.Success);
                }),

                MakeDnsCard("Cloudflare DNS (1.1.1.1)", "1.1.1.1", "1.0.0.1", "https://cloudflare-dns.com/dns-query",
                    "Sets primary and secondary DNS on all active network adapters to Cloudflare with DNS-over-HTTPS."),

                MakeDnsCard("Google DNS (8.8.8.8)", "8.8.8.8", "8.8.4.4", "https://dns.google/dns-query",
                    "Sets primary and secondary DNS on all active network adapters to Google Public DNS with DNS-over-HTTPS."),

                CardDef.Action(Icons.Refresh, "Restore Automatic DNS", "DNS Reset",
                    "Reverts all active network interfaces to obtain DNS dynamically via DHCP.", ctx =>
                {
                    string script = "Get-NetAdapter | Where-Object { $_.Status -eq 'Up' } | ForEach-Object { Set-DnsClientServerAddress -InterfaceAlias $_.Name -ResetServerAddresses; Write-Output $_.Name }";
                    SystemHelpers.RunPowerShell(script, name => ctx.Log($"Restored DHCP DNS on: {name}", LogLevel.Success));
                }),

                CardDef.Action(Icons.Perf, "DNS Benchmark Test", "Diagnostics",
                    "Pings Cloudflare, Google, Quad9, and OpenDNS to find lowest latency provider.", ctx =>
                {
                    ctx.Log("Benchmarking DNS latency...", LogLevel.Exec);
                    var providers = new[]
                    {
                        ("Cloudflare", "1.1.1.1"),
                        ("Google", "8.8.8.8"),
                        ("Quad9", "9.9.9.9"),
                        ("OpenDNS", "208.67.222.222")
                    };
                    using (var ping = new Ping())
                    {
                        foreach (var (name, ip) in providers)
                        {
                            var samples = new List<long>();
                            for (int i = 0; i < 3; i++)
                            {
                                try
                                {
                                    var reply = ping.Send(ip, 1500);
                                    if (reply != null && reply.Status == IPStatus.Success)
                                        samples.Add(reply.RoundtripTime);
                                }
                                catch { }
                            }
                            if (samples.Count > 0)
                                ctx.Log($"{name} ({ip}): Avg Latency = {Math.Round(samples.Average(), 1)} ms", LogLevel.Success);
                            else
                                ctx.Log($"{name} ({ip}): 100% Packet Loss", LogLevel.Error);
                        }
                    }
                }),

                CardDef.Action(Icons.Privacy, "Wi-Fi Profiles & Security Audit", "Security & Keys",
                    "Audits all saved wireless network profiles, authentication types, and ciphers.", ctx =>
                {
                    ctx.Log("Auditing saved Wi-Fi profiles...", LogLevel.Exec);
                    string output = SystemHelpers.RunProcessCapture("netsh.exe", "wlan show profiles");
                    var profiles = new List<string>();
                    foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.IndexOf("All User Profile", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            int idx = line.IndexOf(':');
                            if (idx >= 0) profiles.Add(line.Substring(idx + 1).Trim());
                        }
                    }
                    if (profiles.Count == 0)
                    {
                        ctx.Log("No Wi-Fi profiles found.", LogLevel.Warning);
                        return;
                    }
                    foreach (string prof in profiles)
                    {
                        string safeProf = SystemHelpers.EscapeDoubleQuotedArg(prof);
                        string details = SystemHelpers.RunProcessCapture("netsh.exe", $"wlan show profile name=\"{safeProf}\"");
                        string auth = ExtractField(details, "Authentication");
                        string cipher = ExtractField(details, "Cipher");
                        ctx.Log($"SSID: '{prof}' | Auth: {auth} | Cipher: {cipher}", LogLevel.Success);
                    }
                }),

                CardDef.Action(Icons.Hardware, "Scan LAN Subnet Devices", "Network Discovery",
                    "Sweeps the local subnet and lists active IP and MAC addresses.", ctx =>
                {
                    ctx.Log("Discovering LAN devices on local subnet...", LogLevel.Exec);
                    string arp = SystemHelpers.RunProcessCapture("arp.exe", "-a");
                    foreach (string line in arp.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.IndexOf("dynamic", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string[] parts = Regex.Split(line.Trim(), @"\s+");
                        if (parts.Length >= 2)
                            ctx.Log($"Active Host: IP {parts[0]} | MAC {parts[1]}", LogLevel.Info);
                    }
                    ctx.Log("Subnet discovery complete.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Admin, "Port & Process Listeners", "Network Security",
                    "Scans active listening TCP ports and maps them to host application executables.", ctx =>
                {
                    ctx.Log("Auditing listening ports & processes...", LogLevel.Exec);
                    string netstat = SystemHelpers.RunProcessCapture("netstat.exe", "-ano -p TCP");
                    var procMap = new Dictionary<int, string>();
                    foreach (var p in Process.GetProcesses())
                    {
                        try { procMap[p.Id] = p.ProcessName; }
                        catch { }
                        finally { p.Dispose(); }
                    }
                    foreach (string line in netstat.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string[] parts = Regex.Split(line.Trim(), @"\s+");
                        if (parts.Length >= 5 && int.TryParse(parts[4], out int pid))
                        {
                            string pName = procMap.TryGetValue(pid, out string n) ? n : "System/Unknown";
                            ctx.Log($"{parts[1]} -> {pName} (PID {pid})", LogLevel.Info);
                        }
                    }
                    ctx.Log("Port audit complete.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Net, "Public IP & Geo-Location", "WAN Diagnostics",
                    "Queries external routing APIs to retrieve WAN IP, ISP, ASN, and city location.", ctx =>
                {
                    ctx.Log("Resolving Public WAN IP & ISP...", LogLevel.Exec);
                    try
                    {
                        string json = SystemHelpers.SharedHttp.GetStringAsync("https://ipinfo.io/json").GetAwaiter().GetResult();
                        var ser = new JavaScriptSerializer();
                        var map = ser.Deserialize<Dictionary<string, object>>(json);
                        ctx.Log($"Public IP: {SystemHelpers.GetString(map, "ip")} | ISP: {SystemHelpers.GetString(map, "org")}", LogLevel.Success);
                        ctx.Log($"Location: {SystemHelpers.GetString(map, "city")}, {SystemHelpers.GetString(map, "region")}, {SystemHelpers.GetString(map, "country")}", LogLevel.Info);
                    }
                    catch
                    {
                        ctx.Log("Failed to reach IP resolution service. Check internet connectivity.", LogLevel.Error);
                    }
                }),

                CardDef.Toggle(Icons.Shield, "Remote Desktop (RDP)", "Remote Admin",
                    "Toggles Windows Terminal Server RDP listener and firewall exception rule.",
                    () => SystemHelpers.RegDwordEquals(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 0),
                    ctx =>
                    {
                        SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 0, RegistryValueKind.DWord);
                        int code = SystemHelpers.RunPowerShell("Enable-NetFirewallRule -Name 'RemoteDesktop*' -ErrorAction Stop");
                        if (code != 0)
                            SystemHelpers.RunProcess("netsh.exe", "advfirewall firewall set rule group=\"remote desktop\" new enable=Yes");
                        ctx.Log("Remote Desktop (RDP) enabled and firewall opened.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 1, RegistryValueKind.DWord);
                        int code = SystemHelpers.RunPowerShell("Disable-NetFirewallRule -Name 'RemoteDesktop*' -ErrorAction Stop");
                        if (code != 0)
                            SystemHelpers.RunProcess("netsh.exe", "advfirewall firewall set rule group=\"remote desktop\" new enable=No");
                        ctx.Log("Remote Desktop (RDP) disabled.", LogLevel.Warning);
                    })
            }
        };

        private static CardDef MakeDnsCard(string name, string ip1, string ip2, string doh, string desc)
        {
            return CardDef.Action(Icons.Net, name, "DNS Switcher", desc, ctx =>
            {
                string script =
                    $"Get-NetAdapter | Where-Object {{ $_.Status -eq 'Up' }} | ForEach-Object {{ " +
                    $"Set-DnsClientServerAddress -InterfaceAlias $_.Name -ServerAddresses ('{ip1}','{ip2}'); " +
                    $"try {{ if (Get-Command Set-DnsClientDohServerAddress -ErrorAction SilentlyContinue) {{ " +
                    $"Set-DnsClientDohServerAddress -ServerAddress '{ip1}' -DohTemplate '{doh}' -AllowFallbackToUdp $false -AutoUpgrade $true -ErrorAction SilentlyContinue }} }} catch {{}}; " +
                    $"Write-Output $_.Name }}";
                SystemHelpers.RunPowerShell(script, adapter => ctx.Log($"Set {name} on adapter: {adapter} (DoH configured)", LogLevel.Success));
            });
        }

        private static TabDef BuildPrivacyTab() => new TabDef
        {
            Id = "Privacy",
            Icon = Icons.Privacy,
            Name = "Privacy & Bloat",
            Desc = "Telemetry removal, Bing search, Recall AI & Lock Screen Ads",
            Cards =
            {
                CardDef.Action(Icons.Apps, "Universal OEM Debloat", "App Purge",
                    "Removes consumer bloatware (TikTok, CandyCrush, McAfee, Netflix, DevHome, etc.).", ctx =>
                {
                    if (!ctx.Confirm(
                        "Are you sure you want to remove pre-installed third-party consumer packages?\n\nPackages targeted include Spotify, Netflix, TikTok, McAfee, DevHome, etc.",
                        "Confirm Universal Debloat"))
                    {
                        ctx.Log("Universal Debloat cancelled by user.", LogLevel.Info);
                        return;
                    }
                    string[] apps =
                    {
                        "*TikTok*", "*Instagram*", "*Facebook*", "*LinkedIn*", "*Twitter*", "*WhatsApp*",
                        "*Disney*", "*PrimeVideo*", "*Spotify*", "*Netflix*", "*Hulu*", "*CandyCrush*",
                        "*BubbleWitch*", "*MarchOfEmpires*", "*HiddenCity*", "*Asphalt*", "*MinecraftUWP*",
                        "*McAfee*", "*Norton*", "*Dropbox*", "*Evernote*", "*Clipchamp*", "*BingNews*",
                        "*BingFinance*", "*BingSports*", "*DevHome*", "*OutlookForWindows*", "*Copilot*",
                        "*QuickAssist*", "*Todos*", "*PowerAutomateDesktop*", "*FeedbackHub*"
                    };
                    string list = string.Join(",", apps.Select(a => $"'{a}'"));
                    string script =
                        $"$apps=@({list}); $prov=Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue; $c=0; " +
                        "foreach($a in $apps){ $i=Get-AppxPackage -Name $a -AllUsers -ErrorAction SilentlyContinue; " +
                        "if($i){ $i|Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                        "if($prov){ $prov|Where-Object{$_.DisplayName -like $a -or $_.PackageName -like $a}|Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue }; " +
                        "Write-Output \"Removed: $a\"; $c++ } }; Write-Output \"TOTAL:$c\"";
                    SystemHelpers.RunPowerShell(script, line =>
                    {
                        if (line.StartsWith("TOTAL:"))
                            ctx.Log($"{line.Substring(6)} bloatware packages purged.", LogLevel.Success);
                        else
                            ctx.Log(line, LogLevel.Success);
                    });
                }),

                CardDef.Toggle(Icons.Search, "Disable Copilot & Web Search", "Search & AI",
                    "Toggles Windows Copilot, Taskbar Widgets, and Start Menu Bing Web search.",
                    () => SystemHelpers.RegDwordEquals(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                    ctx =>
                    {
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 0, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Windows Copilot, Widgets, and Start Web Search disabled.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1, RegistryValueKind.DWord);
                        SystemHelpers.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 1, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Windows Copilot and Search Suggestions restored.", LogLevel.Warning);
                    }),

                CardDef.Action(Icons.Privacy, "Disable Recall & AI Tracking", "Privacy",
                    "Disables Windows 11 Recall AI screen recording, snapshots, and background image analysis.", ctx =>
                {
                    int code = SystemHelpers.RunPowerShell(
                        "if (Get-WindowsOptionalFeature -Online -FeatureName 'Recall' -ErrorAction SilentlyContinue) { " +
                        "Disable-WindowsOptionalFeature -Online -FeatureName 'Recall' -Remove -NoRestart -ErrorAction SilentlyContinue | Out-Null; " +
                        "Write-Output 'REMOVED' } else { Write-Output 'ABSENT' }",
                        line =>
                        {
                            if (line == "REMOVED") ctx.Log("Windows Recall AI feature uninstalled/removed.", LogLevel.Success);
                            else if (line == "ABSENT") ctx.Log("Windows Recall feature not present on this package image.", LogLevel.Info);
                        });
                    SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, RegistryValueKind.DWord);
                    ctx.Log("Windows Recall and AI telemetry policies disabled.", code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.RegToggle(Icons.Shield, "Disable AI Data Analysis", "Windows 11 AI",
                    "Toggles system-wide model training, telemetry feedback, and diagnostic AI analysis policies.",
                    RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, 0),

                CardDef.Toggle(Icons.Shield, "Kill Telemetry & DiagTrack", "Privacy",
                    "Toggles Connected User Experiences (DiagTrack), dmwappushservice, and telemetry.",
                    () => SystemHelpers.IsServiceDisabled("DiagTrack"),
                    ctx =>
                    {
                        foreach (string svc in new[] { "DiagTrack", "dmwappushservice" })
                        {
                            SystemHelpers.StopServiceSafe(svc);
                            SystemHelpers.SetServiceStartType(svc, "disabled");
                        }
                        SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, RegistryValueKind.DWord);
                        ctx.Log("Diagnostic data and telemetry logging disabled.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        foreach (string svc in new[] { "DiagTrack", "dmwappushservice" })
                            SystemHelpers.SetServiceStartType(svc, "auto");
                        SystemHelpers.StartServiceSafe("DiagTrack");
                        SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 1, RegistryValueKind.DWord);
                        ctx.Log("Telemetry services restored.", LogLevel.Warning);
                    }),

                CardDef.Action(Icons.Shield, "Block Telemetry via Firewall", "Security",
                    "Creates outbound Windows Defender Firewall rules blocking telemetry endpoints.", ctx =>
                {
                    ctx.Log("Applying Windows Defender Firewall outbound telemetry block rules...", LogLevel.Exec);
                    const string ruleName = "AdminWorks_BlockTelemetry";
                    string[] targets =
                    {
                        "telemetry.microsoft.com",
                        "v10.events.data.microsoft.com",
                        "browser.events.data.msn.com",
                        "watson.telemetry.microsoft.com"
                    };
                    var ips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string host in targets)
                    {
                        try
                        {
                            foreach (IPAddress ip in Dns.GetHostAddresses(host))
                                ips.Add(ip.ToString());
                        }
                        catch { }
                    }
                    if (ips.Count == 0)
                    {
                        ctx.Log("Could not resolve telemetry IP targets. Check network connection.", LogLevel.Warning);
                        return;
                    }
                    SystemHelpers.RunProcess("netsh.exe", $"advfirewall firewall delete rule name=\"{ruleName}\"");
                    int code = SystemHelpers.RunProcess("netsh.exe",
                        $"advfirewall firewall add rule name=\"{ruleName}\" dir=out action=block remoteip={string.Join(",", ips)} enable=yes");
                    ctx.Log(code == 0
                        ? $"Firewall rule '{ruleName}' active ({ips.Count} endpoints blocked)."
                        : $"Firewall configuration failed (exit {code}).",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.RegToggle(Icons.Privacy, "Lock Screen Spotlight & Ads", "UI Cleanup",
                    "Toggles dynamic promotional suggestions, lockscreen tips, and feedback notifications.",
                    RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, 1),

                CardDef.RegToggle(Icons.Admin, "Activity History & Timeline", "Privacy",
                    "Toggles local Windows application activity tracking and cloud telemetry sync.",
                    RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0, 1)
            }
        };

        private static TabDef BuildContextTab() => new TabDef
        {
            Id = "Context",
            Icon = Icons.Context,
            Name = "Shell & Explorer",
            Desc = "Classic Context Menus, File extensions, Compact Mode & Pro Tools",
            Cards =
            {
                CardDef.Toggle(Icons.Context, "Classic Context Menu", "Context Menu",
                    "Toggles the Windows 10 full right-click context menu without 'Show more options'.",
                    () => SystemHelpers.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),
                    ctx =>
                    {
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "", RegistryValueKind.String);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Classic Context Menu enabled.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.DeleteRegTree(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}");
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Windows 11 Modern Context Menu restored.", LogLevel.Warning);
                    }),

                CardDef.Toggle(Icons.Admin, "Add 'Take Ownership'", "Context Menu",
                    "Toggles a per-user 'Take Ownership' option on file and folder right-click menus.",
                    () => SystemHelpers.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\*\shell\TakeOwnership") &&
                          SystemHelpers.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\Directory\shell\TakeOwnership"),
                    ctx =>
                    {
                        foreach (string p in new[] { @"Software\Classes\*\shell\TakeOwnership", @"Software\Classes\Directory\shell\TakeOwnership" })
                        {
                            SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "", "Take Ownership", RegistryValueKind.String);
                            SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "HasLUAShield", "", RegistryValueKind.String);
                        }
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Classes\*\shell\TakeOwnership\command", "", "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant *S-1-5-32-544:F", RegistryValueKind.String);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, @"Software\Classes\Directory\shell\TakeOwnership\command", "", "cmd.exe /c takeown /f \"%1\" /r /d y && icacls \"%1\" /grant *S-1-5-32-544:F /t", RegistryValueKind.String);
                        ctx.Log("Take Ownership context menu shortcut added (per-user).", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.DeleteRegTree(RegistryHive.CurrentUser, @"Software\Classes\*\shell\TakeOwnership");
                        SystemHelpers.DeleteRegTree(RegistryHive.CurrentUser, @"Software\Classes\Directory\shell\TakeOwnership");
                        SystemHelpers.DeleteRegTree(RegistryHive.ClassesRoot, @"*\shell\TakeOwnership");
                        SystemHelpers.DeleteRegTree(RegistryHive.ClassesRoot, @"Directory\shell\TakeOwnership");
                        ctx.Log("Take Ownership context menu shortcut removed.", LogLevel.Warning);
                    }),

                CardDef.Toggle(Icons.Admin, "Add 'PowerShell Admin Here'", "Context Menu",
                    "Toggles a per-user 'Open PowerShell as Administrator' shortcut on background folder clicks.",
                    () => SystemHelpers.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\Directory\Background\shell\OpenElevatedPS"),
                    ctx =>
                    {
                        const string p = @"Software\Classes\Directory\Background\shell\OpenElevatedPS";
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "", "Open PowerShell As Admin Here", RegistryValueKind.String);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "Icon", "powershell.exe", RegistryValueKind.String);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p + @"\command", "", "cmd.exe /c set \"TARGET_DIR=%V\" && powershell.exe -NoProfile -Command \"Start-Process powershell.exe -Verb RunAs -WorkingDirectory $env:TARGET_DIR\"", RegistryValueKind.String);
                        ctx.Log("'Open PowerShell As Admin Here' added (per-user).", LogLevel.Success);
                    },
                    ctx =>
                    {
                        SystemHelpers.DeleteRegTree(RegistryHive.CurrentUser, @"Software\Classes\Directory\Background\shell\OpenElevatedPS");
                        SystemHelpers.DeleteRegTree(RegistryHive.ClassesRoot, @"Directory\Background\shell\OpenElevatedPS");
                        ctx.Log("'Open PowerShell As Admin Here' removed.", LogLevel.Warning);
                    }),

                CardDef.Toggle(Icons.Context, "File Explorer Pro Mode", "File System",
                    "Toggles file extensions (.exe, .txt), unhides system files, and shows full title paths.",
                    () => SystemHelpers.RegDwordEquals(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0),
                    ctx =>
                    {
                        const string p = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "HideFileExt", 0, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "Hidden", 1, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("File Explorer configured to show extensions and hidden files.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        const string p = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "HideFileExt", 1, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "Hidden", 2, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("File Explorer returned to default view.", LogLevel.Warning);
                    }),

                CardDef.RegToggle(Icons.Context, "Explorer Compact View", "File Explorer",
                    "Toggles dense compact folder row spacing in Windows 11 File Explorer.",
                    RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode", 1, 0, true),

                CardDef.RegToggle(Icons.Context, "Taskbar Align Left", "Taskbar Layout",
                    "Toggles Windows 11 taskbar icons between standard Center alignment and classic Left alignment.",
                    RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 0, 1, true),

                CardDef.RegToggle(Icons.Context, "Taskbar Never Combine", "Taskbar Behavior",
                    "Shows individual window labels on the taskbar without combining identical application icons.",
                    RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarGlomLevel", 2, 0, true),

                CardDef.RegToggle(Icons.Context, "Hide Start Recommendations", "Start Menu",
                    "Hides recommended recent files, newly installed app suggestions, and tips in the Windows 11 Start Menu.",
                    RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1, 0, true),

                CardDef.Toggle(Icons.Context, "Hide Widgets & Chat", "Taskbar Items",
                    "Removes the Widgets weather feed and Microsoft Teams Chat icon from the Windows 11 Taskbar.",
                    () => SystemHelpers.RegDwordEquals(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0) &&
                          SystemHelpers.RegDwordEquals(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 0),
                    ctx =>
                    {
                        const string p = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "TaskbarDa", 0, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "TaskbarMn", 0, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Widgets and Chat taskbar icons hidden.", LogLevel.Success);
                    },
                    ctx =>
                    {
                        const string p = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "TaskbarDa", 1, RegistryValueKind.DWord);
                        SystemHelpers.SetRegValue(RegistryHive.CurrentUser, p, "TaskbarMn", 1, RegistryValueKind.DWord);
                        SystemHelpers.RestartExplorer();
                        ctx.Log("Widgets and Chat taskbar icons restored.", LogLevel.Warning);
                    })
            }
        };

        private static TabDef BuildHardwareTab() => new TabDef
        {
            Id = "Hardware",
            Icon = Icons.Hardware,
            Name = "Hardware Audit",
            Desc = "SMART Disk health, BIOS/UEFI, RAM Module speeds & GPU Specs",
            Cards =
            {
                CardDef.Action(Icons.Disk, "SMART Disk Health", "Storage Health",
                    "Audits physical drives, media type (NVMe/SSD/HDD), and SMART health statuses.", ctx =>
                {
                    var disks = SystemHelpers.QueryWmi("SELECT DeviceId, FriendlyName, HealthStatus, MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage");
                    foreach (var d in disks)
                    {
                        string health = SystemHelpers.GetString(d, "HealthStatus");
                        string healthName = health == "0" ? "Healthy" : health == "1" ? "Warning" : health == "2" ? "Unhealthy" : health;
                        string media = SystemHelpers.GetString(d, "MediaType");
                        string mediaName = media == "3" ? "HDD" : media == "4" ? "SSD" : media == "5" ? "SCM" : media;
                        ctx.Log($"Disk #{SystemHelpers.GetString(d, "DeviceId")} ({SystemHelpers.GetString(d, "FriendlyName")}): Health={healthName} | MediaType={mediaName}",
                            healthName == "Healthy" ? LogLevel.Success : LogLevel.Error);
                    }
                }),

                CardDef.Action(Icons.Ram, "RAM Bank & Slot Audit", "Memory Specs",
                    "Inspects physical RAM slots, module capacities, clock speeds, and manufacturers.", ctx =>
                {
                    var sticks = SystemHelpers.QueryWmi("SELECT BankLabel, Capacity, Speed, Manufacturer FROM Win32_PhysicalMemory");
                    double totalGb = sticks.Sum(s => Convert.ToDouble(s["Capacity"] ?? 0)) / (1024d * 1024 * 1024);
                    ctx.Log($"Total Installed Memory: {Math.Round(totalGb, 2)} GB across {sticks.Count} slots:", LogLevel.Success);
                    foreach (var s in sticks)
                    {
                        double gb = Math.Round(Convert.ToDouble(s["Capacity"] ?? 0) / (1024d * 1024 * 1024), 2);
                        ctx.Log($"Slot {SystemHelpers.GetString(s, "BankLabel")}: {gb} GB @ {SystemHelpers.GetString(s, "Speed")} MHz ({SystemHelpers.GetString(s, "Manufacturer")})", LogLevel.Info);
                    }
                }),

                CardDef.Action(Icons.Perf, "Battery Health Report", "Power Report",
                    "Generates a detailed HTML battery capacity and degradation report on Desktop.", ctx =>
                {
                    string path = Path.Combine(SystemHelpers.GetDesktopPath(), "BatteryReport.html");
                    int code = SystemHelpers.RunProcess("powercfg.exe", $"/batteryreport /output \"{path}\"");
                    ctx.Log(code == 0 ? $"Battery Diagnostic report saved to: {path}" : $"Battery report failed (exit {code}). Device may not have a battery.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Hardware, "GPU & Display Audit", "Graphics Specs",
                    "Inspects installed GPU adapters, driver versions, and display resolutions.", ctx =>
                {
                    var gpus = SystemHelpers.QueryWmi("SELECT Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController");
                    foreach (var g in gpus)
                    {
                        ctx.Log($"GPU: {SystemHelpers.GetString(g, "Name")} - Driver: {SystemHelpers.GetString(g, "DriverVersion")} - Res: {SystemHelpers.GetString(g, "CurrentHorizontalResolution")}x{SystemHelpers.GetString(g, "CurrentVerticalResolution")} @ {SystemHelpers.GetString(g, "CurrentRefreshRate")}Hz", LogLevel.Success);
                    }
                }),

                CardDef.Action(Icons.Admin, "Motherboard & BIOS Audit", "Firmware Specs",
                    "Retrieves baseboard manufacturer, model, BIOS/UEFI version, and Secure Boot status.", ctx =>
                {
                    ctx.Log("Inspecting Motherboard & BIOS/UEFI firmware...", LogLevel.Exec);
                    var bb = SystemHelpers.QueryWmi("SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
                    var bios = SystemHelpers.QueryWmi("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
                    string relDate = "N/A";
                    if (bios != null && bios.TryGetValue("ReleaseDate", out object rawDate) && rawDate != null)
                    {
                        try { relDate = ManagementDateTimeConverter.ToDateTime(rawDate.ToString()).ToString("yyyy-MM-dd"); }
                        catch { relDate = rawDate.ToString(); }
                    }
                    string sb = GetSecureBootStatus();
                    ctx.Log($"Motherboard: {(bb != null ? SystemHelpers.GetString(bb, "Manufacturer") + " " + SystemHelpers.GetString(bb, "Product") : "N/A")}", LogLevel.Success);
                    ctx.Log($"BIOS/UEFI: {(bios != null ? SystemHelpers.GetString(bios, "SMBIOSBIOSVersion") : "N/A")} (Released: {relDate})", LogLevel.Info);
                    ctx.Log($"Secure Boot State: {sb}", LogLevel.Info);
                }),

                CardDef.Action(Icons.Cpu, "CPU Virtualization Audit", "CPU Topology",
                    "Checks hardware virtualization flags (VT-x / AMD-V), Hyper-V status, and core topology.", ctx =>
                {
                    ctx.Log("Auditing CPU architecture & virtualization...", LogLevel.Exec);
                    var cpu = SystemHelpers.QueryWmi("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, VirtualizationFirmwareEnabled FROM Win32_Processor").FirstOrDefault();
                    if (cpu == null) { ctx.Log("Unable to query CPU information.", LogLevel.Warning); return; }
                    ctx.Log($"Processor: {SystemHelpers.GetString(cpu, "Name")}", LogLevel.Success);
                    ctx.Log($"Cores: {SystemHelpers.GetString(cpu, "NumberOfCores")} | Threads: {SystemHelpers.GetString(cpu, "NumberOfLogicalProcessors")} | Max Clock: {SystemHelpers.GetString(cpu, "MaxClockSpeed")} MHz", LogLevel.Info);
                    ctx.Log($"Firmware Virtualization Enabled: {SystemHelpers.GetString(cpu, "VirtualizationFirmwareEnabled")}", LogLevel.Success);
                }),

                CardDef.Action(Icons.Disk, "Disk Sector & Partition Audit", "Drive Specs",
                    "Audits physical sector sizes (4Kn vs 512e) and partition tables per disk.", ctx =>
                {
                    ctx.Log("Auditing disk geometry & partition styles...", LogLevel.Exec);
                    var disks = SystemHelpers.QueryWmi("SELECT Number, FriendlyName, PartitionStyle, PhysicalSectorSize FROM MSFT_Disk", @"root\Microsoft\Windows\Storage");
                    foreach (var d in disks)
                    {
                        string style = SystemHelpers.GetString(d, "PartitionStyle");
                        string styleName = style == "1" ? "MBR" : style == "2" ? "GPT" : style == "0" ? "RAW" : style;
                        ctx.Log($"Disk #{SystemHelpers.GetString(d, "Number")}: {SystemHelpers.GetString(d, "FriendlyName")} | Style: {styleName} | SectorSize: {SystemHelpers.GetString(d, "PhysicalSectorSize")}B", LogLevel.Info);
                    }
                    ctx.Log("Storage geometry audit complete.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Shield, "TPM 2.0 & Platform Security", "Security Hardware",
                    "Audits Trusted Platform Module (TPM 2.0) chip presence, specification version, and Secure Boot state.", ctx =>
                {
                    ctx.Log("Auditing TPM 2.0 & Platform Security...", LogLevel.Exec);
                    try
                    {
                        var tpms = SystemHelpers.QueryWmi("SELECT IsActivated_InitialValue, IsEnabled_InitialValue, IsOwned_InitialValue, SpecVersion FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm");
                        if (tpms.Count > 0)
                        {
                            var t = tpms[0];
                            bool enabled = string.Equals(SystemHelpers.GetString(t, "IsEnabled_InitialValue"), "True", StringComparison.OrdinalIgnoreCase);
                            bool activated = string.Equals(SystemHelpers.GetString(t, "IsActivated_InitialValue"), "True", StringComparison.OrdinalIgnoreCase);
                            ctx.Log($"TPM Present: True | Enabled: {enabled} | Activated: {activated}", enabled && activated ? LogLevel.Success : LogLevel.Warning);
                            ctx.Log($"TPM Spec Version: {SystemHelpers.GetString(t, "SpecVersion")}", LogLevel.Info);
                        }
                        else
                        {
                            ctx.Log("TPM module not detected or query restricted.", LogLevel.Warning);
                        }
                    }
                    catch
                    {
                        ctx.Log("TPM module not detected or query restricted.", LogLevel.Warning);
                    }
                    string sb = GetSecureBootStatus();
                    ctx.Log($"UEFI Secure Boot Status: {sb}", sb.Equals("True", StringComparison.OrdinalIgnoreCase) ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Disk, "DirectStorage BypassIO Audit", "Storage Architecture",
                    "Inspects Windows 11 BypassIO status on the System Drive for ultra-fast NVMe game loading.", ctx =>
                {
                    string sysDrive = SystemHelpers.GetSystemDriveRoot().TrimEnd('\\');
                    ctx.Log($"Checking DirectStorage BypassIO storage pipeline on {sysDrive}...", LogLevel.Exec);
                    SystemHelpers.RunProcess("fsutil.exe", $"bypassIo state {sysDrive}", line =>
                    {
                        if (line.IndexOf("BypassIo is supported", StringComparison.OrdinalIgnoreCase) >= 0) ctx.Log(line, LogLevel.Success);
                        else if (Regex.IsMatch(line, "Error|Not supported|Incompatible", RegexOptions.IgnoreCase)) ctx.Log(line, LogLevel.Warning);
                        else ctx.Log(line, LogLevel.Info);
                    });
                })
            }
        };

        private static TabDef BuildAppsTab() => new TabDef
        {
            Id = "Apps",
            Icon = Icons.Apps,
            Name = "Software Hub",
            Desc = "AdminWorks updater, Winget package updater, WinToys, VLC & SysAdmin Bundles",
            Cards =
            {
                CardDef.Action(Icons.Refresh, "Update AdminWorks (AdminWorks.exe)", "Software Update",
                    "Opens the latest GitHub release page (KushagraKarira/AdminWorks).", ctx =>
                {
                    ctx.Log("Navigating to AdminWorks GitHub Releases...", LogLevel.Exec);
                    SystemHelpers.ShellOpen(Program.ReleasesUrl);
                    ctx.Log("GitHub Releases opened in browser.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Net, "AdminWorks Release Page", "GitHub Releases",
                    "Opens the official GitHub releases page to inspect release notes, changelogs, and binary assets.", ctx =>
                {
                    SystemHelpers.ShellOpen(Program.ReleasesUrl);
                    ctx.Log("Opened GitHub Releases.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Apps, "Install / Repair Winget", "Package Manager",
                    "Downloads and forces the installation of the latest Microsoft App Installer (Winget).", ctx =>
                {
                    ctx.Log("Downloading latest Winget MSIX Bundle from Microsoft...", LogLevel.Warning);
                    string tempFile = Path.Combine(Path.GetTempPath(), $"winget_{Guid.NewGuid():N}.msixbundle");
                    try
                    {
                        byte[] bytes = SystemHelpers.SharedHttp
                            .GetByteArrayAsync("https://github.com/microsoft/winget-cli/releases/latest/download/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle")
                            .GetAwaiter().GetResult();
                        File.WriteAllBytes(tempFile, bytes);

                        if (!SystemHelpers.VerifyMicrosoftSignature(tempFile, out string sigDetail))
                            throw new InvalidOperationException($"Downloaded Winget bundle failed Authenticode verification ({sigDetail}).");

                        int code = SystemHelpers.RunPowerShell($"Add-AppxPackage -Path '{tempFile.Replace("'", "''")}' -ForceUpdateFromAnyVersion -ErrorAction Stop");
                        if (code != 0) throw new InvalidOperationException($"Add-AppxPackage exited with code {code}.");
                        ctx.Log("Winget signature verified and installed/repaired.", LogLevel.Success);
                    }
                    catch (Exception ex)
                    {
                        ctx.Log($"Failed to install Winget: {ex.Message}", LogLevel.Error);
                    }
                    finally
                    {
                        try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                    }
                }),

                CardDef.Action(Icons.Refresh, "Winget Upgrade All Apps", "Package Manager",
                    "Runs winget upgrade --all with auto-accepted package agreements.", ctx =>
                {
                    if (!SystemHelpers.CommandExists("winget.exe"))
                    {
                        ctx.Log("Winget is missing. Run 'Install / Repair Winget' first.", LogLevel.Error);
                        return;
                    }
                    ctx.Log("Scanning for package upgrades via Winget...", LogLevel.Warning);
                    int code = SystemHelpers.RunProcess("winget.exe",
                        "upgrade --all --include-unknown --accept-package-agreements --accept-source-agreements",
                        line => ctx.Log(line, LogLevel.Info));
                    ctx.Log(code == 0 ? "Winget package sync complete." : $"Winget exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Apps, "Backup Installed Apps List", "Package Manager",
                    "Exports list of all installed packages via Winget to desktop as JSON.", ctx =>
                {
                    string outPath = Path.Combine(SystemHelpers.GetDesktopPath(), $"Winget_App_Backup_{DateTime.Now:yyyyMMdd}.json");
                    int code = SystemHelpers.RunProcess("winget.exe", $"export -o \"{outPath}\" --include-versions");
                    ctx.Log(code == 0 ? $"Installed apps exported to: {outPath}" : $"Winget export exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                MakeWingetCard("9P8LTPGCBZXD", "WinToys", "Optimization Tools", "Installs WinToys from the Microsoft Store for advanced Windows customization.", "msstore"),
                MakeWingetCard("VideoLAN.VLC", "VLC Media Player", "Media Players", "Installs the open-source VLC Media Player package via Winget."),
                MakeWingetCard("SumatraPDF.SumatraPDF", "Sumatra PDF", "Productivity", "Installs the lightweight Sumatra PDF reader package via Winget."),
                MakeWingetCard("Microsoft.PowerToys", "PowerToys", "Essential Tools", "Installs Microsoft PowerToys for advanced system utilities and window management."),
                MakeWingetCard("7zip.7zip", "7-Zip", "Essential Tools", "Installs the industry-standard 7-Zip file compression utility."),
                MakeWingetCard("Microsoft.SysinternalsSuite", "Sysinternals Suite", "SysAdmin Tools", "Installs Microsoft Sysinternals troubleshooting suite via Winget."),

                CardDef.Action(Icons.Admin, "Install Developer Bundle", "Winget Bundle",
                    "Installs Git, VS Code, Windows Terminal, and PowerShell 7 in one batch.", ctx =>
                {
                    InstallWingetBatch(ctx, new[] { "Git.Git", "Microsoft.VisualStudioCode", "Microsoft.WindowsTerminal", "Microsoft.PowerShell" }, "Developer Essentials Bundle");
                }),

                CardDef.Action(Icons.Shield, "Install SysAdmin Bundle", "Winget Bundle",
                    "Installs Wireshark, Nmap, PuTTY, and System Informer in one batch.", ctx =>
                {
                    InstallWingetBatch(ctx, new[] { "WiresharkFoundation.Wireshark", "Insecure.Nmap", "PuTTY.PuTTY", "Winsiderss.SystemInformer" }, "SysAdmin Diagnostics Bundle");
                }),

                CardDef.Action(Icons.Admin, "Install / Update WSL 2", "Linux Subsystem",
                    "Installs or updates the Windows Subsystem for Linux (WSL 2) kernel package directly.", ctx =>
                {
                    ctx.Log("Checking and updating Windows Subsystem for Linux (WSL 2)...", LogLevel.Exec);
                    int code = SystemHelpers.RunProcess("wsl.exe", "--update", l => ctx.Log(l, LogLevel.Info));
                    SystemHelpers.RunProcess("wsl.exe", "--status", l => ctx.Log(l, LogLevel.Info));
                    ctx.Log(code == 0 ? "WSL 2 verification complete." : $"wsl --update exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                })
            }
        };

        private static CardDef MakeWingetCard(string id, string name, string category, string desc, string source = null)
        {
            return CardDef.Action(Icons.Apps, $"Install {name}", category, desc, ctx =>
            {
                if (!SystemHelpers.CommandExists("winget.exe"))
                {
                    ctx.Log("Winget is missing. Run 'Install / Repair Winget' first.", LogLevel.Error);
                    return;
                }
                ctx.Log($"Installing {name} via Winget...", LogLevel.Exec);
                string args = $"install \"{id}\" --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
                if (!string.IsNullOrEmpty(source)) args += $" --source \"{source}\"";
                int code = SystemHelpers.RunProcess("winget.exe", args);
                ctx.Log(code == 0 ? $"{name} installation completed." : $"{name} installation exited with code {code}.",
                    code == 0 ? LogLevel.Success : LogLevel.Warning);
            });
        }

        private static void InstallWingetBatch(ActionContext ctx, string[] ids, string label)
        {
            if (!SystemHelpers.CommandExists("winget.exe"))
            {
                ctx.Log("Winget is missing.", LogLevel.Error);
                return;
            }
            int failures = 0;
            foreach (string id in ids)
            {
                ctx.Log($"Installing: {id}...", LogLevel.Exec);
                int code = SystemHelpers.RunProcess("winget.exe", $"install \"{id}\" --silent --accept-package-agreements --accept-source-agreements");
                if (code != 0)
                {
                    ctx.Log($"{id} exited with code {code}.", LogLevel.Warning);
                    failures++;
                }
            }
            ctx.Log(failures == 0 ? $"{label} installed." : $"{label} finished with {failures} warning(s).",
                failures == 0 ? LogLevel.Success : LogLevel.Warning);
        }

        private static TabDef BuildAdminTab()
        {
            var cards = new List<CardDef>
            {
                CardDef.Action(Icons.Refresh, "Check for AdminWorks Updates", "Suite Update",
                    "Checks GitHub Releases (KushagraKarira/AdminWorks) and opens the latest release.", ctx =>
                {
                    ctx.Log("Navigating to AdminWorks GitHub Releases...", LogLevel.Exec);
                    SystemHelpers.ShellOpen(Program.ReleasesUrl);
                    ctx.Log("GitHub Releases opened in browser.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Shield, "Create System Restore Point", "Safety Checkpoint",
                    "Generates a fresh Windows System Restore point named 'AdminWorks_Checkpoint'.", ctx =>
                {
                    ctx.Log("Creating Windows System Restore Point...", LogLevel.Exec);
                    try
                    {
                        SystemHelpers.SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
                        int code = SystemHelpers.RunPowerShell(
                            "Enable-ComputerRestore -Drive 'C:\\' -ErrorAction SilentlyContinue; " +
                            "Checkpoint-Computer -Description 'AdminWorks_Checkpoint' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop",
                            l => ctx.Log(l, LogLevel.Info));
                        ctx.Log(code == 0 ? "Restore point created successfully." : $"Restore point creation exited with code {code}.",
                            code == 0 ? LogLevel.Success : LogLevel.Error);
                    }
                    catch (Exception ex)
                    {
                        ctx.Log($"Restore Point Error: {ex.Message}", LogLevel.Error);
                    }
                }),

                CardDef.Action(Icons.Admin, "Create GodMode Shortcut", "Master Control",
                    "Creates a master GodMode folder on the Desktop linking to all 200+ control applets.", ctx =>
                {
                    string path = Path.Combine(SystemHelpers.GetDesktopPath(), "GodMode.{ED7BA470-8E54-465E-825C-99712043E01C}");
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                        ctx.Log("GodMode shortcut created on Desktop.", LogLevel.Success);
                    }
                    else
                    {
                        ctx.Log("GodMode shortcut already exists.", LogLevel.Warning);
                    }
                }),

                CardDef.Action(Icons.Privacy, "Audit Local Administrators", "Security Audit",
                    "Lists all members of the local Administrators group for unauthorized access.", ctx =>
                {
                    ctx.Log("Auditing local Administrator members...", LogLevel.Exec);
                    int code = SystemHelpers.RunPowerShell(
                        "Get-LocalGroupMember -SID 'S-1-5-32-544' -ErrorAction Stop | ForEach-Object { Write-Output \"$($_.Name) ($($_.PrincipalSource))\" }",
                        line => ctx.Log($"Admin Member: {line}", LogLevel.Info));
                    ctx.Log(code == 0 ? "Local Administrator audit complete." : $"Audit exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }),

                CardDef.Action(Icons.Net, "Audit Active SMB Shares", "Security Audit",
                    "Audits all active network shared folders, admin shares, and paths.", ctx =>
                {
                    ctx.Log("Auditing active SMB network shares...", LogLevel.Exec);
                    var shares = SystemHelpers.QueryWmi("SELECT Name, Path, Type FROM Win32_Share");
                    foreach (var s in shares)
                        ctx.Log($"Share '{SystemHelpers.GetString(s, "Name")}' -> Path: {SystemHelpers.GetString(s, "Path")} [Type: {SystemHelpers.GetString(s, "Type")}]", LogLevel.Info);
                    ctx.Log("SMB Shares audit complete.", LogLevel.Success);
                }),

                CardDef.Action(Icons.Shield, "Windows License Audit", "License Status",
                    "Checks Windows digital licensing, product keys, and activation status.", ctx =>
                {
                    ctx.Log("Verifying Windows licensing state...", LogLevel.Exec);
                    var lic = SystemHelpers.QueryWmi("SELECT Name, LicenseStatus, Description FROM SoftwareLicensingProduct WHERE ApplicationId = '55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL").FirstOrDefault();
                    if (lic == null)
                    {
                        ctx.Log("Unable to retrieve licensing details.", LogLevel.Warning);
                        return;
                    }
                    int stCode = Convert.ToInt32(lic["LicenseStatus"] ?? 0);
                    string st = stCode == 1 ? "Licensed" : stCode == 2 ? "OOB Grace" : stCode == 3 ? "OOT Grace" : stCode == 4 ? "Non-Genuine" : stCode == 5 ? "Notification" : "Unknown";
                    ctx.Log($"Product: {SystemHelpers.GetString(lic, "Name")}", LogLevel.Info);
                    ctx.Log($"License Status: {st} (Key Channel: {SystemHelpers.GetString(lic, "Description")})", LogLevel.Success);
                })
            };

            var launchers = new[]
            {
                ("ncpa.cpl", "Network Connections (NCPA)", "Opens ncpa.cpl to manage network adapters.", Icons.Net),
                ("sysdm.cpl", "System Properties (SYSDM)", "Opens sysdm.cpl to configure advanced performance, vars & computer name.", Icons.Hardware),
                ("devmgmt.msc", "Launch Device Manager", "Opens devmgmt.msc directly to inspect hardware drivers.", Icons.Hardware),
                ("services.msc", "Launch Services Console", "Opens services.msc to inspect and configure background services.", Icons.Admin),
                ("eventvwr.msc", "Launch Event Viewer", "Opens eventvwr.msc to review system diagnostics and crash logs.", Icons.Admin),
                ("taskschd.msc", "Launch Task Scheduler", "Opens taskschd.msc to inspect automated Windows tasks.", Icons.Admin),
                ("wf.msc", "Launch Advanced Firewall", "Opens wf.msc to configure inbound and outbound network filtering rules.", Icons.Shield),
                ("ms-settings:windowsupdate", "Windows Update Settings", "Opens modern Windows 11 Windows Update settings.", Icons.Refresh),
                ("ms-settings:appsfeatures", "Installed Apps Settings", "Opens modern Windows 11 Installed Apps & Features settings.", Icons.Apps),
                ("ms-settings:network-advancedsettings", "Advanced Network Settings", "Opens modern Windows 11 Advanced Network settings.", Icons.Net),
                ("ms-settings:privacy", "Privacy & Security Settings", "Opens modern Windows 11 Privacy & Security settings.", Icons.Privacy)
            };

            foreach (var (cmd, name, desc, icon) in launchers)
            {
                string localCmd = cmd;
                string localName = name;
                cards.Add(CardDef.Action(icon, name, "Quick Launcher", desc, ctx =>
                {
                    SystemHelpers.ShellOpen(localCmd);
                    ctx.Log($"{localName} opened.", LogLevel.Success);
                }));
            }

            cards.Add(CardDef.UiAction(Icons.Admin, "Export Tweak Profile", "Profile Manager",
                "Exports all current toggle tweak configurations to a JSON profile on Desktop.",
                (ctx, btn) => ctx.ExportProfile(btn)));

            cards.Add(CardDef.UiAction(Icons.Refresh, "Import Tweak Profile", "Profile Manager",
                "Scans Desktop for AdminWorks_Profile_*.json and synchronizes toggle states.",
                (ctx, btn) => ctx.ImportProfile(btn)));

            cards.Add(CardDef.Action(Icons.Shield, "Defender Quick Scan", "Antivirus",
                "Updates threat intelligence signatures and launches a Windows Defender scan.", ctx =>
            {
                string mpCmd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
                if (File.Exists(mpCmd))
                {
                    ctx.Log("Updating Microsoft Defender signatures...", LogLevel.Exec);
                    SystemHelpers.RunProcess(mpCmd, "-SignatureUpdate", l => ctx.Log(l, LogLevel.Info));
                    ctx.Log("Running Microsoft Defender Quick Scan...", LogLevel.Exec);
                    int code = SystemHelpers.RunProcess(mpCmd, "-Scan -ScanType 1", l => ctx.Log(l, LogLevel.Info));
                    ctx.Log(code == 0 ? "Microsoft Defender Quick Scan complete." : $"Defender scan exited with code {code}.",
                        code == 0 ? LogLevel.Success : LogLevel.Warning);
                }
                else
                {
                    SystemHelpers.RunPowerShell("Update-MpSignature | Out-Null; Start-MpScan -ScanType QuickScan | Out-Null");
                    ctx.Log("Microsoft Defender Quick Scan complete.", LogLevel.Success);
                }
            }));

            return new TabDef
            {
                Id = "Admin",
                Icon = Icons.Admin,
                Name = "Admin Utilities",
                Desc = "Master GodMode, License audit, Open shares & Windows Admin Consoles",
                Cards = cards
            };
        }

        private static string ExtractField(string text, string fieldName)
        {
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.TrimStart().StartsWith(fieldName, StringComparison.OrdinalIgnoreCase))
                {
                    int idx = line.IndexOf(':');
                    if (idx >= 0) return line.Substring(idx + 1).Trim();
                }
            }
            return "N/A";
        }

        private static string GetSecureBootStatus()
        {
            try
            {
                string outText = string.Empty;
                int code = SystemHelpers.RunPowerShell("try { Confirm-SecureBootUEFI } catch { 'Unsupported/Legacy' }", l => outText = l.Trim());
                return code == 0 && !string.IsNullOrEmpty(outText) ? outText : "Unsupported/Legacy";
            }
            catch { return "Unsupported/Legacy"; }
        }
    }
}
