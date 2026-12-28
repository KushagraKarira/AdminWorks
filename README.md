# AdminWorks Pro v7.0

**Native C# Windows 11 Administration & Optimization Suite**

AdminWorks is a lightweight, native **C# / .NET Framework 4.8** WinForms desktop suite designed for IT professionals, system administrators, and power users. It provides a centralized dashboard to optimize, maintain, secure, and troubleshoot **Windows 11** environments—with **zero external runtime dependencies** and no `ps2exe` wrapper.

---

## Key Features

AdminWorks Pro v7.0 organizes **95 system tweaks, diagnostics, and tools** into **8 categories** with **state-aware dynamic toggles**:

* **Maintenance:** Execute deep system repairs (DISM/SFC with UTF-16LE output decoding), shrink the WinSxS component store, reset broken Windows Update caches, rebuild icon/font caches, purge Delivery Optimization cache, salvage WMI, reset the Print Spooler, purge Windows Event Logs (preserving the `Security` audit log), empty all Recycle Bins (native `SHEmptyRecycleBin`), and rebuild the search index.
* **Performance:** Unlock the Ultimate Performance power plan, tune CPU foreground priority (`Win32PrioritySeparation`), reduce UI/window latency, toggle Xbox GameDVR, Compact OS compression, hibernation, USB selective suspend, Auto HDR, windowed game optimizations, and audit Core Isolation (VBS/HVCI).
* **Network & DNS:** Reset TCP/IP & Winsock, apply Cloudflare/Google DNS with DNS-over-HTTPS, benchmark DNS latency (native `Ping`), audit saved Wi-Fi profile security (SSID, auth, cipher), scan LAN ARP neighbors, audit listening TCP ports & owning processes, look up public WAN IP & ISP, and toggle Remote Desktop (RDP, locale-independent rule matching).
* **Privacy & Bloat:** Universally remove OEM consumer bloatware, disable Windows 11 AI Recall & Copilot/Web Search, toggle AI Data Analysis & `DiagTrack` telemetry, block telemetry endpoints via Windows Defender Firewall, toggle Lock Screen Spotlight ads, and toggle Activity History.
* **Shell & Explorer:** Toggle the classic Windows 10 context menu on Windows 11, add per-user (`HKCU`) "Take Ownership" and elevated PowerShell right-click shortcuts, toggle Explorer Compact View, taskbar alignment/combining, Start recommendations, Widgets/Chat, and force-reveal hidden files & extensions.
* **Hardware Audit:** Check S.M.A.R.T. disk health, physical RAM slot population & clock speeds, GPU & display specs, motherboard & BIOS/UEFI version (with Secure Boot detection), CPU virtualization flags (VT-x/AMD-V), disk sector geometry (4Kn/512e), TPM 2.0 status, DirectStorage BypassIO, and HTML battery reports.
* **Software Hub:** Install/repair Winget (with native `WinVerifyTrust` Microsoft Authenticode + cert validity verification), batch-update installed software via Winget, export app manifests to JSON, and 1-click install standalone tools (**WinToys**, **VLC Media Player**, **Sumatra PDF**, **PowerToys**, **7-Zip**, **Sysinternals Suite**) plus Developer & SysAdmin bundles and WSL 2 updates.
* **Admin Utilities:** Create System Restore Points, generate a GodMode shortcut, audit local Administrators and active SMB shares, check Windows activation/license status, export/import pretty-printed tweak profiles via file picker, run Defender Quick Scans (via `MpCmdRun.exe`), and quick-launch management consoles & Settings pages.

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
