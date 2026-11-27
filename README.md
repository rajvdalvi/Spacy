<div align="center">
  <img src="src/Spacy/Assets/spacy_logo.png" alt="Spacy Logo" width="84" />
  <h1>Spacy</h1>
  <p><strong>Minimal storage cleaner, interactive space explorer, and duplicate finder for Windows.</strong></p>

  <p>
    <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(x64)-0ea5e9?style=flat-square" alt="Platform" />
    <img src="https://img.shields.io/badge/.NET-10.0%20WPF-512bd4?style=flat-square" alt="Framework" />
    <img src="https://img.shields.io/badge/version-1.0.1-10b981?style=flat-square" alt="Version" />
    <img src="https://img.shields.io/badge/license-MIT-6b7280?style=flat-square" alt="License" />
  </p>
</div>

---

**Spacy** is a native Windows desktop utility built with `.NET 10` and `WPF` focused on fast, read-first disk cleanup and visual storage analysis. It adapts seamlessly between **Obsidian Dark** and **Alabaster Light** themes with native Windows 11 DWM rounded window chrome and subtle motion transitions.

> **Safe by design:** Every scan is read-only first — nothing is modified or deleted until you explicitly review categories and confirm.

---

## Screenshots

| Dark Mode — Home | Light Mode — Home |
| :---: | :---: |
| ![Spacy Home Dark](screenshots/home-dark.png) | ![Spacy Home Light](screenshots/home-light.png) |

| Live Storage Scan | Interactive Space Map |
| :---: | :---: |
| ![Spacy Storage Scan](screenshots/scan-results.png) | ![Spacy Space Explorer](screenshots/space-explorer.png) |

---

## Features

### Storage Cleanup (`Cleanup`)
Targeted, category-based scanner covering 14 Windows storage areas:
- **Safe Everyday Caches**: Recycle Bin, System & User Temp, Browser Caches, App & Launcher Caches
- **Developer & GPU Workloads**: Developer Tool Caches, GPU & Game Shader Caches, Crash Dumps & Error Logs
- **System & Downloads**: Windows Update & System Cache, Old Installers in Downloads, Large Old Downloads
- **Deep Space Reclamation**: Dormant Steam Games, Previous Windows (`Windows.old`), Uninstalled App Leftovers, Hibernation File (`hiberfil.sys`)

### Visual Storage Explorer (`Space Map`)
- Multi-drive switcher (`C:`, `D:`, etc.) with instant rescanning
- Proportional **Treemap** layout highlighting the heaviest directories at a glance
- Synchronized **Folders** breakdown and **Largest files** inspector with quick `Open`, `Reveal`, `Copy path`, and `Bin` actions
- One-click **Export Report** for storage audits

### Duplicate Finder (`Duplicates`)
- Fast SHA-256 content hashing to identify redundant duplicate files without relying on filenames alone

### Native Desktop Experience (`Settings`)
- Instant **Obsidian Dark** and **Alabaster Light** mode switching (`DWMWA_USE_IMMERSIVE_DARK_MODE` + rounded corners)
- Configurable UI animations and theme presets
- Windows toast notifications via `Microsoft.Toolkit.Uwp.Notifications` and clean system tray background support

---

## Installation

Download **`Spacy-Setup.exe`** from the [Releases](https://github.com/rajvdalvi/Spacy/releases) page (Windows 10 / 11 `x64`, per-user install with no admin prompt required for standard installation).

---

## Building from Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`net10.0-windows10.0.19041.0`)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) *(optional, for building the Windows installer)*

### 1. Build & Publish Portable Executable
```powershell
dotnet publish src/Spacy/Spacy.csproj -c Release -r win-x64 -o publish
```
This outputs a self-contained single-file executable to `publish/Spacy.exe`.

### 2. Build Single-File Setup Installer *(Optional)*
```powershell
iscc installer/Spacy-Setup.iss
```
Outputs `outputs/Spacy-Setup.exe`.

---

## Project Structure

```text
Spacy/
├── installer/
│   └── Spacy-Setup.iss          # Inno Setup 6 installer script
├── screenshots/
│   ├── home-dark.png
│   ├── home-light.png
│   ├── scan-results.png
│   └── space-explorer.png
├── src/
│   └── Spacy/
│       ├── Assets/              # App icons & PNG logo
│       ├── Controls/            # Custom treemap & vector mark controls
│       ├── Core/                # Scanners, SpaceAnalyzer, DuplicateFinder, SafeFs
│       ├── Services/            # Desktop tray & toast notification services
│       ├── Themes/              # Dark/Light token palettes & control styles
│       ├── ViewModels/          # MVVM state & commands
│       ├── Views/               # MainWindow & share card views
│       └── Spacy.csproj
├── .gitignore
├── LICENSE
└── README.md
```

---

## License

Released under the [MIT License](LICENSE) — © 2026 **Raj Dalvi**.
