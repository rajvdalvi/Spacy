<div align="center">
  <img src="Assets/spacy_logo.png" alt="Spacy — Smart Storage Cleaner & Space Explorer Logo" width="96" />
  <h1>Spacy</h1>
  <h3>Fast Disk Cleaner, Space Explorer &amp; Duplicate Finder for Windows</h3>
  <p><strong>Visualize disk usage, clean junk &amp; caches safely, spot huge Steam games, and remove exact SHA-256 duplicates.</strong></p>

  <p>
    <a href="https://github.com/rajvdalvi/Spacy/releases/latest"><img src="https://img.shields.io/badge/Download-Windows%20Setup-5E5CE6?style=for-the-badge&logo=windows&logoColor=white" alt="Download Spacy for Windows" /></a>
    <a href="https://github.com/rajvdalvi/Spacy/releases/latest"><img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0A84FF?style=for-the-badge" alt="Windows 10/11 x64" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-64748B?style=for-the-badge" alt="MIT License" /></a>
  </p>

  <p>
    <a href="https://github.com/rajvdalvi/Spacy/releases/latest"><strong>Download Latest</strong></a> •
    <a href="#features"><strong>Features</strong></a> •
    <a href="#screenshots"><strong>Screenshots</strong></a> •
    <a href="#installation"><strong>Installation</strong></a> •
    <a href="#faq"><strong>FAQ</strong></a>
  </p>
</div>

---

**Spacy** is a lightweight, fast **Windows disk space analyzer, junk cleaner, and duplicate file finder** built with **.NET 10** and **WebView2**. Its zero-allocation parallel scanner maps drives rapidly while keeping every cleanup action transparent and Recycle Bin-safe.

## Features

| Feature | Description |
| :--- | :--- |
| **Blazing Parallel Disk Scanner** | Uses zero-allocation Win32 `FileSystemEnumerable` + multi-threaded `Parallel.ForEach` with live **`files/sec`** speed telemetry. |
| **Interactive Space Map (Treemap)** | Drill down through drives and folders visually to find the heaviest files and directories instantly. |
| **System &amp; Steam Insights** | Automatically detects **`hiberfil.sys` hibernation space** and scans installed **Steam game libraries** with exact sizes and one-click Explorer reveal. |
| **Categories Explorer** | Browse storage across Videos, Images, Audio, Archives &amp; Apps, Developer Files, Documents, and Other. |
| **SHA-256 Duplicate Finder** | Finds exact byte-identical duplicate files with content verification — never deletes anything automatically. |
| **Safe Junk &amp; Cache Cleaner** | Review temp files, browser caches, and cleanup candidates with explicit confirmation before sending to Recycle Bin. |
| **Light &amp; Dark Themes** | Clean translucent desktop UI on native Windows Mica with smooth spring animations and zero clutter. |

---

## Screenshots

<table>
  <tr>
    <td align="center" width="50%">
      <img src="screenshots/home-dark.png" width="100%" alt="Spacy disk overview in Dark mode" />
      <br /><b>Storage Overview (Dark Mode)</b>
    </td>
    <td align="center" width="50%">
      <img src="screenshots/home-light.png" width="100%" alt="Spacy disk overview in Light mode" />
      <br /><b>Storage Overview (Light Mode)</b>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="screenshots/space-explorer.png" width="100%" alt="Spacy interactive treemap space explorer" />
      <br /><b>Interactive Space Map</b>
    </td>
    <td align="center" width="50%">
      <img src="screenshots/scan-results.png" width="100%" alt="Spacy storage scan and cleanup results" />
      <br /><b>Scan &amp; Cleanup Results</b>
    </td>
  </tr>
</table>

---

## Installation

1. Download **`Spacy-Setup.exe`** (`51.38 MB`) from the [**Releases**](https://github.com/rajvdalvi/Spacy/releases/latest) page.
2. Run the setup — installs per-user into `%LOCALAPPDATA%\Programs\Spacy` (no administrator elevation required).
3. Optional SHA-256 verification in PowerShell:
   ```powershell
   Get-FileHash .\Spacy-Setup.exe -Algorithm SHA256
   # Expected: 828061B0AD28B6D59F16CAD6A89C4FB93CEC893CF5A10AB4D1C34669477F8541
   ```

---

## FAQ

**Does Spacy require installing .NET separately?**  
No. `Spacy-Setup.exe` bundles the self-contained .NET 10 runtime for Windows 10 / 11 (`x64`).

**Will Spacy ever delete files without asking?**  
No. Every cleanup and duplicate removal requires explicit confirmation and routes items safely through the Windows Recycle Bin.

**How does Spacy find Steam games?**  
It reads Steam's local registry path, `libraryfolders.vdf`, and `appmanifest_*.acf` metadata read-only to display accurate disk sizes with one-click reveal in File Explorer.

---

## License

Released under the [MIT License](LICENSE) — © 2026 **Raj Dalvi**.
