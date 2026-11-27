# Spacy v1.0.1 — Official Release

**Release Date:** November 2026  
**Developer:** Raj Dalvi  
**Platform:** Windows 10 / 11 (`win-x64`)  
**Runtime:** Self-contained .NET 10 WPF (no separate .NET runtime required)

---

### What's Included in v1.0.1

- **Redesigned Minimal Desktop UI:** Crisp **Obsidian Dark** (`#0D0F14`) and **Alabaster Light** palettes with native Windows 11 DWM immersive titlebar theming, rounded window corners, and smooth entrance transitions.
- **Custom Geometric Spacy Emblem:** Dedicated vector mark and multi-size high-DPI icon (`spacy.ico` / `spacy_logo.png`) integrated across taskbar, window chrome, Start Menu, desktop shortcut, and uninstaller.
- **14 Storage Cleanup Categories:** Read-first scanner covering Recycle Bin, System & User Temp, Browser Caches, App & Launcher Caches, Developer Tool Caches, GPU & Game Shader Caches, Crash Dumps & Error Logs, Windows Update & System Cache, Old Installers in Downloads, Large Old Downloads, Dormant Steam Games, `Windows.old`, Uninstalled App Leftovers, and `hiberfil.sys`.
- **Interactive Space Map:** Per-drive visual treemap paired with folder usage bars, largest files inspector (`Open`, `Reveal`, `Copy path`, `Bin`), and storage report export.
- **Duplicate Finder:** Content-verified SHA-256 duplicate file detection.
- **System Tray & Toast Notifications:** Background monitoring alerts powered by `Microsoft.Toolkit.Uwp.Notifications` with clean `--uninstall` cleanup.

---

### Release Assets & Downloads

| File | Platform | Size | SHA-256 Checksum |
|:---|:---:|:---:|:---|
| [**Spacy-Setup.exe**](https://github.com/rajvdalvi/Spacy/releases/download/v1.0.1/Spacy-Setup.exe) | Windows 10 / 11 (x64) | 73.33 MB | `ABB2B9E49B8D3F18C849DBB1FACBD52FD8D9EEF31A2E0ABD348887775E7DFF5A` |

---

### Installation

1. Download **`Spacy-Setup.exe`** from the Releases section.
2. Run the installer (per-user install into `%LOCALAPPDATA%\Programs\Spacy` — no administrator elevation required for standard installation).
3. Verify the SHA-256 checksum in PowerShell if desired:
   ```powershell
   Get-FileHash .\Spacy-Setup.exe -Algorithm SHA256
   ```
