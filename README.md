<div align="center">
  <img src="src/Spacy/Assets/spacy_logo.png" alt="Spacy Logo" width="84" />
  <h1>Spacy</h1>
  <h3>Minimal Storage Cleaner, Space Explorer &amp; Duplicate Finder for Windows</h3>

  <p>
    <a href="https://rajvdalvi.github.io/Spacy/"><img src="https://img.shields.io/badge/Website-Live%20Showcase-38BDF8?style=flat-square" alt="Website" /></a>
    <a href="https://github.com/rajvdalvi/Spacy/releases"><img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0ea5e9?style=flat-square" alt="Platform" /></a>
    <a href="https://github.com/rajvdalvi/Spacy/releases"><img src="https://img.shields.io/badge/Release-v1.0.1-10b981?style=flat-square" alt="Latest Release" /></a>
    <img src="https://img.shields.io/badge/.NET-10.0%20WPF-512bd4?style=flat-square" alt="Framework" />
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-6b7280?style=flat-square" alt="License" /></a>
    <a href="https://github.com/rajvdalvi"><img src="https://img.shields.io/badge/Developer-Raj%20Dalvi-111827?style=flat-square" alt="Developer" /></a>
  </p>

  <p>
    A fast, read-only-first Windows storage utility built in <strong>.NET 10 WPF</strong> with matching <strong>Obsidian Dark</strong> and <strong>Alabaster Light</strong> interfaces, proportional treemap visualization, 14 targeted cleanup categories, and SHA-256 duplicate detection.
  </p>

  <p>
    <a href="https://github.com/rajvdalvi/Spacy/releases/download/v1.0.1/Spacy-Setup.exe"><strong>Download Windows Installer</strong></a> •
    <a href="https://rajvdalvi.github.io/Spacy/"><strong>Live Showcase</strong></a> •
    <a href="RELEASE_NOTES.md"><strong>Release Notes</strong></a> •
    <a href="#building-from-source"><strong>Build from Source</strong></a>
  </p>
</div>

---

## Screenshots

<table>
  <tr>
    <td align="center" width="50%">
      <img src="screenshots/home-dark.png" width="100%" alt="Spacy Home — Obsidian Dark" />
      <br />
      <b>Home — Obsidian Dark</b>
      <br />
      <sub>Drive capacity overview and read-only pre-check before touching a single file</sub>
    </td>
    <td align="center" width="50%">
      <img src="screenshots/home-light.png" width="100%" alt="Spacy Home — Alabaster Light" />
      <br />
      <b>Home — Alabaster Light</b>
      <br />
      <sub>Full light-mode palette synchronized with native DWM window framing</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="screenshots/scan-results.png" width="100%" alt="Spacy Storage Scan" />
      <br />
      <b>Storage Cleanup Scan</b>
      <br />
      <sub>Live per-category progress across caches, logs, installers, and system leftovers</sub>
    </td>
    <td align="center" width="50%">
      <img src="screenshots/space-explorer.png" width="100%" alt="Spacy Space Map" />
      <br />
      <b>Interactive Space Map</b>
      <br />
      <sub>Proportional treemap, folder usage bars, and largest-file inspector</sub>
    </td>
  </tr>
</table>

---

## Key Features

### Storage Cleanup (`Cleanup`)
Targeted scanner covering 14 Windows storage areas, always read-only until you select items and confirm:
- **Safe Everyday Caches**: Recycle Bin, System &amp; User Temp, Browser Caches, App &amp; Launcher Caches
- **Developer &amp; GPU Workloads**: Developer Tool Caches, GPU &amp; Game Shader Caches, Crash Dumps &amp; Error Logs
- **System &amp; Downloads**: Windows Update &amp; System Cache, Old Installers in Downloads, Large Old Downloads
- **Deep Space Reclamation**: Dormant Steam Games, Previous Windows (`Windows.old`), Uninstalled App Leftovers, Hibernation File (`hiberfil.sys`)

### Visual Storage Explorer (`Space Map`)
- Multi-drive switcher (`C:`, `D:`, etc.) with instant rescanning
- Proportional **Treemap** layout highlighting the largest folders immediately
- Synchronized **Folders** breakdown and **Largest files** list with `Open`, `Reveal`, `Copy path`, and `Bin` actions
- One-click **Export Report** for storage audits

### Duplicate Finder (`Duplicates`)
- Exact SHA-256 content hashing so duplicate detection never relies on file names alone

### Native Desktop Experience (`Settings`)
- Instant **Obsidian Dark** and **Alabaster Light** mode switching (`DWMWA_USE_IMMERSIVE_DARK_MODE` + Windows 11 rounded corners)
- Configurable motion transitions, accent presets, tray background mode, and native toast notifications via `Microsoft.Toolkit.Uwp.Notifications`

---

## Installation

Download **`Spacy-Setup.exe`** from [Releases](https://github.com/rajvdalvi/Spacy/releases) (Windows 10 / 11 `x64`, self-contained `.NET 10` — no extra runtime download needed). See [RELEASE_NOTES.md](RELEASE_NOTES.md) for checksums and release details.

---

## Building from Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`net10.0-windows10.0.19041.0`)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) *(optional, for building the single-file setup installer)*

### 1. Publish Portable Single-File Executable
```powershell
dotnet publish src/Spacy/Spacy.csproj -c Release -r win-x64 -o publish
```
Outputs a self-contained executable at `publish/Spacy.exe`.

### 2. Build Single-File Setup Installer *(Optional)*
```powershell
iscc installer/Spacy-Setup.iss
```
Outputs `outputs/Spacy-Setup.exe`.

---

## Project Structure

```text
Spacy/
├── docs/                        # GitHub Pages showcase website
├── installer/
│   └── Spacy-Setup.iss          # Inno Setup 6 installer script
├── screenshots/                 # Verified 96 DPI dark & light UI captures
├── src/
│   └── Spacy/
│       ├── Assets/              # Multi-DPI .ico & PNG logo assets
│       ├── Controls/            # Custom treemap & geometric emblem controls
│       ├── Core/                # Scanners, SpaceAnalyzer, DuplicateFinder, SafeFs
│       ├── Services/            # Desktop tray & toast notification services
│       ├── Themes/              # Dark & Light token palettes
│       ├── ViewModels/          # MVVM commands & state
│       ├── Views/               # MainWindow & share card views
│       └── Spacy.csproj
├── .gitignore
├── LICENSE
├── README.md
└── RELEASE_NOTES.md
```

---

## License

Released under the [MIT License](LICENSE) — © 2026 **Raj Dalvi**.
