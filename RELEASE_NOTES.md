# Spacy v2.0.0 — iOS 26 Liquid Glass Release

**Release Date:** December 2026  
**Developer:** Raj Dalvi  
**Platform:** Windows 10 / 11 (`win-x64`)  
**Runtime:** Self-contained .NET 10 WinForms + WebView2 (no separate .NET runtime required)

---

### Highlights in v2.0.0

- **iOS 26 Liquid Glass v2 UI (Light & Dark Only):** Streamlined strictly to **Light** (Alabaster Liquid Glass) and **Dark** (Obsidian Liquid Glass) modes on native Windows Mica — Hyperglass removed for a calmer, sharper, Apple-level feel with dual-layer specular rims, floating thin scrollbars, instant pointer-down feedback, and WWDC spring animations.
- **New Minimal iOS 26 App Icon:** Vibrant cyan → royal indigo → violet Apple squircle icon featuring frosted Bento treemap tiles, matching the **Vyanqora** iOS icon family across `Spacy.exe`, Taskbar, Start Menu, Desktop, and Windows Settings → Apps.
- **Blazing Parallel Scanner Engine:** Rebuilt `DiskEngineService` with zero-allocation Win32 **`FileSystemEnumerable`** and **`Parallel.ForEach` up to `depth < 4`** (`ProcessorCount * 2`), lock-free `Interlocked` counters, floor-filtered top-file tracking, and live **`files/sec` scan speed telemetry**.
- **System & Steam Insights:** Automatically detects **`hiberfil.sys` hibernation space** and scans **installed Steam game libraries** (`libraryfolders.vdf` + `appmanifest_*.acf`) with exact sizes and one-click Explorer reveal inside **Overview**.
- **Interactive Space Map, Categories, Duplicates & Junk Cleanup:** Complete disk analysis suite with safe Recycle Bin operations and zero leftover third-party branding.

---

### Release Assets & Checksum

| File | Platform | Size | SHA-256 Checksum |
|:---|:---:|:---:|:---|
| [**Spacy-Setup.exe**](https://github.com/rajvdalvi/Spacy/releases/download/v2.0.0/Spacy-Setup.exe) | Windows 10 / 11 (x64) | 51.38 MB | `828061B0AD28B6D59F16CAD6A89C4FB93CEC893CF5A10AB4D1C34669477F8541` |

---

### Installation & Verification

1. Download **`Spacy-Setup.exe`** and run the installer (per-user install to `%LOCALAPPDATA%\Programs\Spacy`, no admin elevation required).
2. Verify integrity in PowerShell:
   ```powershell
   Get-FileHash .\Spacy-Setup.exe -Algorithm SHA256
   ```
