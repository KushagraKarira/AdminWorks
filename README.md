# AdminWorks Pro v6.1

**Windows 11 Administration & Optimization Suite**

AdminWorks is a GUI-driven PowerShell suite designed for IT professionals, system administrators, and power users. It provides a centralized dashboard to optimize, maintain, secure, and troubleshoot **Windows 11** environments—all without navigating through endless control panels.

---

## Key Features

AdminWorks Pro v6.1 organizes system tweaks, diagnostics, and tools into **8 categories** with **state-aware dynamic toggles**:

* **Maintenance:** Execute deep system repairs (DISM/SFC), shrink the WinSxS component store, reset broken Windows Update caches, rebuild icon/font caches, purge Delivery Optimization cache, salvage WMI, reset the Print Spooler, purge Windows Event Logs, empty all Recycle Bins, and rebuild the search index.
* **Performance:** Unlock the Ultimate Performance power plan, tune CPU foreground priority (`Win32PrioritySeparation`), reduce UI/window latency, toggle Xbox GameDVR, Compact OS compression, hibernation, USB selective suspend, Auto HDR, windowed game optimizations, and audit Core Isolation (VBS/HVCI).
* **Network & DNS:** Reset TCP/IP & Winsock, apply Cloudflare/Google DNS with DNS-over-HTTPS, benchmark DNS latency, audit saved Wi-Fi profile security (SSID, auth, cipher), scan LAN ARP neighbors, audit listening TCP ports & owning processes, look up public WAN IP & ISP, and toggle Remote Desktop (RDP).
* **Privacy & Bloat:** Universally remove OEM consumer bloatware, disable Windows 11 AI Recall & Copilot/Web Search, toggle AI Data Analysis & `DiagTrack` telemetry, block telemetry endpoints via Windows Defender Firewall, toggle Lock Screen Spotlight ads, and toggle Activity History.
* **Shell & Explorer:** Toggle the classic Windows 10 context menu on Windows 11, add "Take Ownership" and elevated PowerShell right-click shortcuts, toggle Explorer Compact View, taskbar alignment/combining, Start recommendations, Widgets/Chat, and force-reveal hidden files & extensions.
* **Hardware Audit:** Check S.M.A.R.T. disk health, physical RAM slot population & clock speeds, GPU & display specs, motherboard & BIOS/UEFI version (with Secure Boot detection), CPU virtualization flags (VT-x/AMD-V), disk sector geometry (4Kn/512e), TPM 2.0 status, DirectStorage BypassIO, and HTML battery reports.
* **Software Hub:** Install/repair Winget (with Authenticode signature verification), batch-update installed software via Winget, export app manifests to JSON, and 1-click install standalone tools (**WinToys**, **VLC Media Player**, **Sumatra PDF**, **PowerToys**, **7-Zip**, **Sysinternals Suite**) plus Developer & SysAdmin bundles and WSL 2 updates.
* **Admin Utilities:** Create System Restore Points, generate a GodMode shortcut, audit local Administrators and active SMB shares, check Windows activation/license status, export/import tweak profiles as JSON, run Defender Quick Scans, and quick-launch management consoles & Settings pages.

---

## Installation & Usage

1. Navigate to the **[Releases](../../releases)** page.
2. Download either:
   * **`AdminWorks.ps1`** *(recommended if Windows warns about unsigned `.exe` files)* — plain, auditable source script.
   * **`AdminWorks.exe`** — standalone GUI executable compiled via `ps2exe` (x64, DPI-aware, Elevated).
3. Right-click `AdminWorks.ps1` → **Run with PowerShell** (it will self-elevate), or run `AdminWorks.exe` as Administrator.

### Why might Windows Defender or SmartScreen warn about `AdminWorks.exe`?

Releases compiled with `ps2exe` without a commercial/trusted Authenticode certificate frequently trigger false-positive warnings in Windows Defender (`Wacatac`, `Ps2exe`) and SmartScreen ("Windows protected your PC") because malware also wraps scripts with `ps2exe`.

You can verify any release before running it:
```powershell
# Verify SHA-256 checksum
Get-FileHash .\AdminWorks.exe -Algorithm SHA256
Get-Content .\AdminWorks.exe.sha256

# Verify GitHub build provenance attestation (requires GitHub CLI)
gh attestation verify .\AdminWorks.exe --owner KushagraKarira
```

---

## Building from Source

This repository uses **GitHub Actions** (`.github/workflows/build-exe.yml`) to validate `AdminWorks.ps1` syntax, compile `AdminWorks.exe` with `ps2exe`, optionally Authenticode-sign it (when `CODE_SIGN_PFX_BASE64` and `CODE_SIGN_PASSWORD` secrets are configured), generate SHA-256 checksums for both `.exe` and `.ps1`, attest build provenance, and publish the release.

To compile manually on your own machine:
1. Open an elevated PowerShell prompt.
2. Run `Install-Module -Name ps2exe -Force`
3. Run `Invoke-PS2EXE -InputFile ".\AdminWorks.ps1" -OutputFile ".\AdminWorks.exe" -NoConsole -x64 -DPIAware -SupportOS -RequireAdmin`

---

## System Requirements

* **OS:** Windows 11 (Build 22000+)
* **Engine:** Windows PowerShell 5.1 (Built-in) or PowerShell 7+
* **Dependencies:** `winget` (Microsoft App Installer) is required for Software Hub package installations (signature-verified installer included).

---

## Disclaimer

*AdminWorks modifies the Windows Registry, toggles scheduled services, and configures firewall rules. Always review tweaks before applying them and create a System Restore Point first. Use at your own risk.*
