# Spacy

**Developer:** Raj Dalvi  
**Platform:** Windows 10 / 11 (`win-x64`)  
**Runtime:** Self-contained .NET 10 WinForms + WebView2 (no separate .NET runtime required)

---

### Highlights

- **Light & Dark Modes:** Streamlined strictly to **Light** and **Dark** appearances on native Windows Mica with smooth spring transitions and clean translucent surfaces.
- **Minimal App Icon:** Vibrant cyan-to-violet squircle emblem featuring layered treemap tiles across `Spacy.exe`, Taskbar, Start Menu, Desktop, and Windows Settings → Apps.
- **Fast Parallel Scanner Engine:** Zero-allocation Win32 **`FileSystemEnumerable`** with **`Parallel.ForEach`** (`ProcessorCount * 2`), lock-free `Interlocked` counters, floor-filtered top-file tracking, and live **`files/sec` scan speed telemetry**.
- **System & Steam Insights:** Automatically detects **`hiberfil.sys` hibernation space** and scans **installed Steam game libraries** (`libraryfolders.vdf` + `appmanifest_*.acf`) with exact sizes and one-click Explorer reveal inside **Overview**.
- **Interactive Space Map, Categories, Duplicates & Junk Cleanup:** Complete disk analysis suite with safe Recycle Bin operations.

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
