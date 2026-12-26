# AstaLauncher

[![Build](https://github.com/MeChen618/AstaLauncher/actions/workflows/build.yml/badge.svg)](https://github.com/MeChen618/AstaLauncher/actions/workflows/build.yml)
[![Release](https://github.com/MeChen618/AstaLauncher/actions/workflows/release.yml/badge.svg)](https://github.com/MeChen618/AstaLauncher/actions/workflows/release.yml)

English · [简体中文](README_zh-CN.md)

A native Windows GPU-accelerated, single-window desktop launcher for **[AstaPS](https://github.com/MeChen618/AstaPS)** (Genshin Impact **7.3.0** research & preservation server), built with WPF and zero external runtime dependencies (compiles with Windows' built-in `.NET Framework 4.8`).

> [!NOTE]
> This project is intended strictly for offline research, preservation, and educational use. It is not affiliated with, endorsed by, or connected to HoYoverse / miHoYo in any way, and is not for commercial use.

---

## Highlights

- **Bilingual UI (English / Simplified Chinese)**: Automatic first-run language chooser modal plus live hot-switching anytime in **Settings → Client & Language** (no restart required).
- **One-Click GitHub AstaPS & Runtime Deploy Center**:
  - Live-fetches pre-compiled `grasscutter.jar` releases from GitHub (default `MeChen618/AstaPS`, supports custom forks and optional GitHub download accelerators).
  - Automatically downloads and configures portable **Adoptium Temurin Java 21 (JRE x64)**, **MongoDB 7.0 LTS Community Server** (matches AstaPS `mongo:7.0` and verified on Windows 10/11), **AstaPS-Resource 7.3.0** (`resources.zip`, read directly without extraction), and a ready-to-run `config.json` (auto-registration, full permissions, ports `8088 / 22101`).
- **Dual Built-in CN + OS 7.3.0 Client Patches & Lossless Official Protection**:
  - Embeds both China (`CN 7.3.0`) and Global (`OS 7.3.0`) `Astrolabe.dll` patches directly inside `AstaLauncher.exe`.
  - Automatically detects `YuanShen.exe` (CN) vs `GenshinImpact.exe` (OS), computes SHA-256 checksums, safely backs up original official files into `backups\official\`, applies the matching patch before launch, and restores the original official files losslessly when the game exits (including crash/unexpected-exit recovery on next launch).
- **Official 7.3.0 Sophon CDN Downloader & Existing Client Matching**:
  - Locate an already-installed Genshin Impact directory (`YuanShen.exe` or `GenshinImpact.exe`) in one click—no re-download needed.
  - Or download the latest official CN / Global **7.3.0** game client & voice packs directly via HoYoverse's Sophon chunk API (8-thread download with embedded 64-bit `libzstd.dll` streaming decompression & per-chunk MD5 verification).
- **Single-Window All-in-One Experience**:
  - Seamless dual-buffer 2K (`2560×1440`) background video playback with 2.5D parallax and custom `MP4 / WMV / GIF / PNG / JPG` support.
  - Integrated UTF-8 **AstaPS Server Console** (live logs & interactive commands), **Patch & Backup Center**, **Settings**, hover **Server Quick Popover**, and hover **`≡` Quick Menu**.

---

## Requirements

| Component | Requirement |
| --- | --- |
| OS | Windows 10 / Windows 11 (64-bit) |
| Runtime | `.NET Framework 4.8` (pre-installed on Windows 10/11) |
| Server Runtime | Java 21 + MongoDB 7.0.x LTS (auto-installed portably by the built-in **Deploy Center**, no manual installation required) |
| Game Client | Genshin Impact **7.3.0** — CN (`YuanShen.exe`) or Global OS (`GenshinImpact.exe`) |

---

## User Guide

### 1. Get or Build `AstaLauncher.exe`

- **Option A — Build from Source (Recommended, ~4 seconds, no Visual Studio or SDK needed)**:
  ```powershell
  git clone https://github.com/MeChen618/AstaLauncher.git
  cd AstaLauncher
  powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
  ```
  The compiled launcher will be generated at `dist\AstaLauncher.exe` with `assets\background.mp4` automatically copied alongside it.

- **Option B — Pre-built Single-File Executable (Recommended for most users)**:
  Download `AstaLauncher.exe` directly from **[GitHub Releases](https://github.com/MeChen618/AstaLauncher/releases/latest)**, place it in any folder without restricted permissions, and double-click to run (CN/OS 7.3.0 patches, `libzstd.dll`, and the 2K background video are all embedded inside the `.exe`).

---

### 2. First Launch & Language Selection

1. Double-click `AstaLauncher.exe`.
2. On first launch, the **Choose Language** modal appears:
   - **简体中文 (Simplified Chinese)** — defaults official CDN & voice pack to CN.
   - **English (Global Edition)** — defaults official CDN & voice pack to Global (OS).
3. You can switch languages anytime without restarting under **Settings (`⚙`) → Client & Language → Interface Language**.

---

### 3. Deploy AstaPS Server & Runtime Environment (Java 21 / MongoDB / Resources)

If you do not already have AstaPS, Java 21, or MongoDB set up:

1. Click the **Cloud Download icon** (`Deploy AstaPS & Java/MongoDB`) on the right-side dock (or open **`≡` → Deploy AstaPS & Env**, or **Settings → AstaPS Server → Open Deploy Center**).
2. In **GitHub AstaPS Pre-Compiled JAR**:
   - Keep the default repository `MeChen618/AstaPS` (or enter any compatible fork `owner/repo`).
   - Optionally choose a **GitHub Download Accelerator** if GitHub downloads are slow in your region.
   - Pick the desired compiled release tag from the dropdown (defaults to the latest release).
3. Check the **Runtime Environment Status** panel:
   - Click **Deploy All Missing** (bottom-right gold button) to automatically install missing components in order:
     1. Portable **Adoptium Temurin Java 21 (JRE x64)** → `runtime\java\`
     2. Portable **MongoDB 7.0 LTS Community Server** → `runtime\mongodb\` (auto-configured to start with the server on `127.0.0.1:27017`)
     3. Selected **AstaPS compiled JAR** → `server\AstaPS-<tag>.jar`
     4. Optional **AstaPS-Resource 7.3.0** → `server\resources.zip` (read directly by AstaPS without extracting)
     5. Ready-to-run **`server\config.json`** (auto-registration enabled, default permissions `["*"]`, ports `8088 / 22101`)
   - You can also install, update, or reinstall any single component individually.

---

### 4. Locate Existing Client or Download 7.3.0 Official Client

- **Already have Genshin Impact 7.3.0 installed (No re-download)**:
  1. Click **Locate Client** next to the main button (or click the **Folder icon** on the right dock / **Settings → Client & Language → Browse & Match**).
  2. Select either the folder containing `YuanShen.exe` / `GenshinImpact.exe` or its parent installation folder.
  3. `AstaLauncher` automatically identifies **CN** vs **Global (OS)** and selects the matching built-in 7.3.0 `Astrolabe.dll` patch.

- **Need to download the 7.3.0 client**:
  1. Click **Get Game** (bottom-right) or **`≡` → Official 7.3.0 Download**.
  2. Choose **China (CN)** or **Global (OS)** official Sophon 7.3.0 source, pick voice packs, choose a target directory, and start downloading.
  3. Once finished, the launcher automatically matches the newly downloaded client.

---

### 5. Start Server & Launch Game

1. **Hover** your mouse over the bottom-right golden **Launch Game** button to open the server quick popover:
   - **Start AstaPS Server**: Starts MongoDB (if auto-start is enabled) and the AstaPS server in the background.
   - **Launch Server + Game**: One-click starts the server, waits for readiness, backs up official client files, applies the matching CN/OS 7.3.0 patch, and launches the game.
   - **Server Console**: Opens the integrated UTF-8 live log viewer and interactive command input (closing the console does not stop the server).
   - **Launch Vanilla**: Launches the untouched official client without applying any patch.
2. **Automatic Official Restore on Exit**:
   - Keep `AstaLauncher` open while playing. Once the game exits, `AstaLauncher` automatically restores the original official client files and verifies their SHA-256 checksums.
   - If the launcher ever terminates abnormally while patched, reopening it immediately detects the active backup session and prompts to restore official files.

---

### 6. Customize Background & Hotkeys

- Click **Custom Media** on the main screen (or open **Settings → Background & Look**) to use any local `MP4 / WMV / AVI / MOV / GIF / PNG / JPG` as your animated or static background.
- Click the **`⏸ / ▶`** button to pause or resume background animation.
- Press **`F11`** (or double-click empty background area) to toggle fullscreen; press **`Esc`** to close any open in-window panel.

---

## Building & Packaging

```powershell
# Compile dist\AstaLauncher.exe (embeds CN/OS 7.3.0 Astrolabe.dll + libzstd.dll)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Build release zip archives (release\AstaLauncher-7.3.0-LauncherOnly.zip & Portable.zip)
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

### Repository Structure

```text
AstaLauncher/
├── assets/
│   ├── app.ico               # Launcher icon
│   ├── app.manifest          # PerMonitorV2 DPI manifest
│   ├── Astrolabe.dll         # Embedded CN 7.3.0 client patch
│   ├── Astrolabe_OS.dll      # Embedded OS 7.3.0 client patch
│   ├── libzstd.dll           # Embedded 64-bit Zstandard codec for Sophon 7.3.0
│   └── background.mp4        # Bundled 2K (2560x1440) seamless loop video
├── src/
│   ├── Models/               # LauncherConfig, PatchSession
│   ├── Services/             # L10n, ClientDetector, PatchBackupEngine, ServerManager,
│   │                         # ServerEnvDeployService, OfficialPackageService,
│   │                         # ResourceDownloader, SophonDownloader
│   └── UI/                   # MainWindow, OverlayHost, AnimatedBackgroundHost,
│       └── Panels/           # LanguageWelcomePanel, ServerDeployPanel, ServerConsolePanel,
│                             # SettingsPanel, PatchManagerPanel, DownloadPanel, AboutPanel
├── build.ps1                 # Zero-dependency .NET 4.8 x64 build script
├── package.ps1               # Portable & lightweight release packager
├── LICENSE                   # GNU General Public License v3.0
├── README.md                 # English documentation
└── README_zh-CN.md           # Simplified Chinese documentation
```

---

## Troubleshooting

- **Cannot connect / network error in-game**: Verify the AstaPS server is running in **Server Console** and listening on HTTP `8088` and Game `22101`. If using a CN 7.3.0 client, make sure your AstaPS server includes CN endpoint support.
- **Chinese characters in client directory path**: `AstaLauncher` automatically mounts a temporary pure-ASCII drive mapping (`subst`) when launching patched clients inside non-ASCII paths and cleanly unmounts it on exit.
- **GitHub download slow or timed out**: Open **Deploy Center** and switch **GitHub Download Accelerator** to `gh-proxy.com` or `ghfast.top` (or enable a local HTTP/HTTPS proxy in Windows Internet Settings).
- **Restore official client manually**: Click the **Restore Undo icon** on the right dock or **`≡` → Restore Official Files**.

---

## License

Released under the **[GNU General Public License v3.0](LICENSE)**.

## Credits

- Built for **[AstaPS](https://github.com/MeChen618/AstaPS)** (based on Grasscutter).
- Bundled client patches (`Astrolabe.dll` / `Astrolabe_OS.dll`, GPL-3.0) are derived from `hk4e-patch-universal` and AstaPS community patch releases.
- Uses **Zstandard (`libzstd`)** for official Sophon chunk decompression.
