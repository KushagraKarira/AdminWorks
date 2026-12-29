# AdminWorks Pro v7.1

**Native C# Windows 11 Administration & Optimization Suite**

AdminWorks is a lightweight, native **C# / .NET Framework 4.8** WinForms desktop suite designed for IT professionals, system administrators, and power users. It provides a Windows 11-native (WinUI 3) dashboard with live **System / Dark / Light** theme and **DWM accent color** sync, **zero external runtime dependencies**, and no `ps2exe` wrapper.

---

## Key Features

AdminWorks Pro v7.1 organizes **102 system tweaks, presets, diagnostics, and tools** into **9 categories** with **state-aware dynamic toggles**, **filter pills** (`All` / `Toggles` / `Actions` / `Enabled`), **per-card "What this changes" tooltips**, **automatic registry backups**, and **task cancellation**:

* **Presets:** 1-click curated configurations (**Gaming Mode**, **Privacy Lockdown**, **Clean Workstation**, **Express Maintenance**) with step preview and sequential execution.
* **Maintenance:** Clean `%TEMP%`, `Windows\Temp`, WER crash reports, and minidumps with reclaimed MB/GB reporting (plus `Windows.old` detection), DISM/SFC (UTF-16LE decoding), WinSxS reduction, Windows Update repair, icon/font cache rebuild, Delivery Optimization purge, WMI salvage, Print Spooler reset, Event Log purge (preserving `Security`), Recycle Bin purge (`SHEmptyRecycleBin`), and search index rebuild.
* **Performance:** Unlock the Ultimate Performance power plan, tune CPU foreground priority (`Win32PrioritySeparation`), reduce UI/window latency, toggle Xbox GameDVR, Compact OS compression, hibernation, USB selective suspend, Auto HDR, windowed game optimizations, and audit Core Isolation (VBS/HVCI).
* **Network & DNS:** Live active adapter & DNS/DoH status readout, TCP/IP & Winsock reset, Cloudflare/Google DNS with DNS-over-HTTPS, DNS latency benchmark (native `Ping`), Wi-Fi profile security audit, LAN ARP neighbors, listening TCP ports & owning processes, public WAN IP & ISP, and locale-independent RDP toggling.
* **Privacy & Bloat:** Universally remove OEM consumer bloatware, disable Windows 11 AI Recall & Copilot/Web Search, toggle AI Data Analysis & `DiagTrack` telemetry, block telemetry endpoints via Windows Defender Firewall, toggle Lock Screen Spotlight ads, and toggle Activity History.
* **Shell & Explorer:** Toggle the classic Windows 10 context menu on Windows 11, add per-user (`HKCU`) "Take Ownership" and elevated PowerShell right-click shortcuts, toggle Explorer Compact View, taskbar alignment/combining, Start recommendations, Widgets/Chat, and force-reveal hidden files & extensions.
* **Hardware Audit:** Export a unified self-contained HTML diagnostic report (Hardware, Security/TPM/VBS, Network/DNS, Ports, Licensing), plus S.M.A.R.T. disk health, RAM slots/speeds, GPU & display specs, motherboard & BIOS/UEFI (with Secure Boot), CPU virtualization (VT-x/AMD-V), disk sector geometry, TPM 2.0, DirectStorage BypassIO, and HTML battery reports.
* **Software Hub:** Verified in-app self-updater (GitHub Release download + SHA-256 + `WinVerifyTrust`), signature-verified Winget installer, batch Winget upgrades, JSON manifest backup, standalone installs (**WinToys**, **VLC**, **Sumatra PDF**, **PowerToys**, **7-Zip**, **Sysinternals Suite**), Developer & SysAdmin bundles, and WSL 2 updates.
* **Admin Utilities:** 1-click **Restore Registry Backup** rollback (`%LOCALAPPDATA%\AdminWorks\Backups`), interactive **Startup Apps Manager** (`StartupApproved` toggles + delete), System Restore Points, GodMode shortcut, local Administrators & SMB share audits, Windows license audit, pretty-printed JSON profile export/import, Defender Quick Scans (`MpCmdRun.exe`), and quick-launch consoles & Settings pages.

---

## Installation & Usage

1. Navigate to the **[Releases](../../releases)** page.
2. Download **`AdminWorks.exe`** (native x64 `.NET Framework 4.8` executable — runs out of the box on Windows 11 with nothing else to install).
3. Launch `AdminWorks.exe` (it will request elevation via UAC).

*(The previous PowerShell implementation, `AdminWorks.ps1`, is preserved in the repository and release assets for reference and auditing.)*

### Verify a Release

```powershell
# Verify SHA-256 checksum
Get-FileHash .\AdminWorks.exe -Algorithm SHA256
Get-Content .\AdminWorks.exe.sha256

# Verify GitHub build provenance attestation (requires GitHub CLI)
gh attestation verify .\AdminWorks.exe --owner KushagraKarira
```

---

## Building from Source

This repository uses **GitHub Actions** (`.github/workflows/build-exe.yml`) to compile `AdminWorks.sln` with the .NET SDK into a single x64 `.NET Framework 4.8` executable (`AdminWorks.exe`), validate legacy `AdminWorks.ps1` syntax, optionally Authenticode-sign it (when `CODE_SIGN_PFX_BASE64` and `CODE_SIGN_PASSWORD` secrets are configured), generate SHA-256 checksums, attest build provenance, and publish the release.

To compile locally (works on Windows, Linux, and macOS via `Microsoft.NETFramework.ReferenceAssemblies`):
```bash
dotnet build AdminWorks.sln -c Release -p:Platform=x64
```
Output: `src/AdminWorks/bin/x64/Release/net48/AdminWorks.exe`

---

## System Requirements

* **OS:** Windows 11 (Build 22000+)
* **Runtime:** .NET Framework 4.8 (built into Windows 11 — zero extra downloads)
* **Dependencies:** `winget` (Microsoft App Installer) is required for Software Hub package installations (signature-verified installer included).

---

## Disclaimer

*AdminWorks modifies the Windows Registry, toggles scheduled services, and configures firewall rules. Always review tweaks before applying them and create a System Restore Point first. Use at your own risk.*

---

**Repository:** https://github.com/KushagraKarira/AdminWorks  
Made by **Kushagra Karira** ([KushagraKarira.com](https://KushagraKarira.com))
