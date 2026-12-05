# ClipLite — Ultra-Lightweight Windows Clipboard Manager

> [中文](README.md) | [English](README_EN.md)
> [![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-blue)](https://dotnet.microsoft.com/download/dotnet-framework/net48)
> [![License: MIT](https://img.shields.io/badge/License-MIT-green)](LICENSE)
> [![Release](https://img.shields.io/github/v/release/2039108952x-lab/ClipLite)](https://github.com/2039108952x-lab/ClipLite/releases)

![ClipLite v2.0 — Ultimate Clipboard Evolution](docs/hero.png)

## Download

Download the ready-to-run **[ClipLite.exe](https://github.com/2039108952x-lab/ClipLite/releases/latest/download/ClipLite.exe)** (single portable EXE, **~153 KB** / `157,184` bytes) and double-click it — no installer, no ads, zero external dependencies. Full source code is included and compiles with a single command.

- **Requirements**: Windows 10 / 11 (ships with .NET Framework 4.8), works on both 64-bit and 32-bit systems
- **First launch**: If SmartScreen prompts *"Windows protected your PC"*, click **More info → Run anyway** — normal for an unsigned open-source standalone executable

---

## Overview

ClipLite is a **Win11 Fluent, zero-polling, portable** clipboard manager built to replace Windows' built-in `Win + V`:

| Metric | v2.0.0 Measured |
| ------ | --------------- |
| EXE Size | **~153 KB** (`157,184` bytes, single file) |
| Idle RAM | **8 ~ 14 MB** |
| Startup | **< 50 ms** |
| Hotkey Popup | **Instant** (pre-created window + Per-Monitor V2 High-DPI rendering) |
| Idle CPU | **0%** (`WM_CLIPBOARDUPDATE` event-driven, zero polling) |

---

## Multi-View Preview

![ClipLite v2.0 Multi-View Preview](docs/showcase.png)

---

## Key Features in v2.0

### 1. Win11 Fluent Design & Dual Theme Engine
- **Light & Dark Themes**: Automatically follows your Windows 11 system theme or lets you lock Light/Dark mode manually in Settings.
- **Per-Monitor V2 High-DPI Crispness**: Sharp typography, vector icons, and anti-aliased GDI+ rounded cards on 1080p, 2K, and 4K displays.
- **Native DWM Rounded Corners & Shadows**: Uses `DwmSetWindowAttribute` for native Win11 rounded frames and soft drop shadows.

### 2. Two-Line Summary Cards, Pill Filters & Highlight Search
- **Rich Multi-Format Cards**: Captures plain text, images (with async thumbnails), file drops (with extension color badges and details), RTF, and HTML.
- **Top Filter Pills**: One-click switch across `All`, `Text`, `Image`, `Files`, `Rich Text`, and `Pinned`.
- **Instant Search Highlighting**: Press `Ctrl + F` or start typing to search text, file paths, RTF previews, and type names with yellow hit highlights and a sleek `5px` custom scrollbar.

### 3. Direct Paste & Keyboard-First Workflow
- **Click-to-Paste**: By default, clicking an item or pressing `Enter` copies it, restores the previous foreground window, and injects `Ctrl + V` (64-bit safe `SendInput`). You can switch back to *Copy only & keep panel open* in Settings.

| Action | Shortcut / Interaction |
| ------ | ---------------------- |
| Toggle history panel | `Ctrl + Shift + V` (configurable or disableable) |
| Direct paste / copy item | **Single-click** or `Enter` |
| Paste / copy as plain text | **`Shift + Click`** or **`Shift + Enter`** |
| Quick-select top 9 items | `Ctrl + 1` ~ `Ctrl + 9` |
| Open preview & editor popup | `Space` or hover Preview icon |
| Pin / Unpin item | `Ctrl + P` or hover / right-click menu |
| Delete item | `Delete` or hover Delete button |
| Focus search / Close panel | `Ctrl + F` / `Esc` |

### 4. `Space` Preview & Inline Text Editor (`PreviewForm`)
- Press `Space` or click the hover Preview icon to dock a sleek preview window beside the history panel:
  - **Plain text**: Edit content directly and click **Save Changes** to update the entry in place.
  - **Images**: Crisp enlarged preview with **Save Image As** (PNG / JPG).
  - **Context Menu Extras**: *Open Containing Folder* for file items and *Open Link in Browser* for URLs.

### 5. Multi-Monitor Adaptive Sizing & Free Edge Resizing
- **1K / 4K Adaptive Sizing**: Automatically computes sensible bounds from the target monitor's working area and DPI so it stays compact on 1080p laptops and spacious on 4K displays.
- **Border Resize + Presets**: Drag any edge or corner of the history panel to resize freely (remembers custom dimensions), or pick `Auto (Recommended)`, `Compact`, `Normal`, or `Large` under **Settings → Appearance & Toast**.

### 6. Scrollable 3-Tab Settings & Non-Intrusive Toasts
- **3-Tab Scrollable Settings**: Organized into *General & Behavior*, *Appearance & Toast*, and *Privacy & Storage*, each backed by a custom `5px` scrollbar for smooth vertical scrolling and easy future expansion.
- **Full Control**: Click behavior toggle, full/text-only capture mode, file details toggle, Windows autostart (automatically clears Task Manager's `StartupApproved` disabled flag), tag-chip excluded apps list, configurable max entries (`50–5000`) & max total size (`10–500 MB`), *Open Data Folder*, and *Test Toast*.
- **In-App Toast (`ToastForm`)**: Never steals focus and is never silenced by Windows Focus Assist; switchable between *Near cursor* and *Bottom center*.

### 7. Rock-Solid Persistence & Fixes
- **Multi-Stage Image Capture**: Extracts `PNG` → `DIB (BI_BITFIELDS)` → `GetImage()` → `Bitmap` cleanly into independent bitmaps (auto-falls back to 90% JPEG if PNG > 5 MB), eliminating empty shell image entries.
- **Format Preservation & Pinned Safety**: Restores full `RTF` and `HTML` clipboard formats on reuse, prevents Excel cell snapshots from degrading to images, and skips pinned entries during count/size eviction.
- **Encrypted Storage**: Stored locally under `cliplite_data/` (`index.jsonl` + `assets/`) with atomic writes, 3 rolling backups, and optional **AES-256 index encryption** (enters read-only protective mode if decryption fails).

---

## Project Structure

```text
ClipLite/
├── Program.cs              # Entry point, lifecycle & multi-screen/theme orchestration
├── Models.cs               # Data models & SafeStorage (JSONL / AES-256 / rolling backups)
├── Services.cs             # WM_CLIPBOARDUPDATE monitor, image extraction, HotkeyManager & PasteHelper
├── HistoryForm.cs          # Win11 Fluent history panel (2-line cards, pill filters, edge resize)
├── PreviewForm.cs          # Space preview & plain-text inline editor popup
├── Settings.cs             # Settings serialization & backwards-compatible defaults
├── SettingsForm.cs         # Scrollable 3-tab settings dialog with custom Fluent controls
├── ThumbnailCache.cs       # Async thumbnail generator & LRU cache
├── ToastForm.cs            # Non-activating dual-theme toast overlay
├── UiTheme.cs              # Dual-theme palette, Per-Monitor DPI, DWM frame & custom controls
├── build.bat               # One-click build script (system csc.exe)
├── dist/ClipLite.exe       # Prebuilt standalone executable
└── docs/                   # Hero banner & multi-view showcase screenshots
```

---

## Build from Source

```bat
git clone https://github.com/2039108952x-lab/ClipLite.git
cd ClipLite
build.bat
```

Outputs `ClipLite.exe` (~`153 KB`) using the built-in .NET Framework 4.x `csc.exe` compiler — no Visual Studio or NuGet required.

---

## Changelog

### v2.0.0 — 2026-12-06

**Highlights**
- **Win11 Fluent UI Overhaul**: Dual Light/Dark themes (follows Windows 11 system theme by default), DWM native rounded corners/shadows, and Per-Monitor V2 High-DPI crispness
- **Two-Line History Cards**: Top type filter pills (including Pinned), `5px` custom scrollbar, file extension color badges, file metadata details, and `Ctrl+1~9` quick-select badges
- **Click-to-Paste**: Click or press `Enter` to restore the previous window and paste via 64-bit safe `SendInput`, with `Shift` plain-text paste and an option to revert to copy-only
- **Preview & Editor Popup (`PreviewForm`)**: Press `Space` or click Preview to edit plain text in place, inspect enlarged images, or save images to disk
- **1K / 4K Adaptive Sizing & Free Edge Resize**: Automatically fits the target monitor's working area and DPI, supports dragging any border/corner to resize, and offers presets in Settings
- **Scrollable 3-Tab Settings**: *General & Behavior*, *Appearance & Toast*, and *Privacy & Storage* with custom wheel-scrollable panels, live theme preview, tag-chip app exclusions, visual storage bar, and adjustable entry/size limits

**Fixes**
- Fixed high-DPI blurriness and clipped button borders caused by `Region` masking
- Fixed `BI_BITFIELDS` DIB pixel offset and `MemoryStream` lifetime bugs; added native `PNG` stream capture and 90% JPEG fallback (> 5 MB), preventing empty `[Image]` shell entries
- Fixed `RTF` / `HTML` reuse dropping rich formats and Excel multi-format copies degrading to plain images
- Fixed eviction dropping pinned entries and implemented `MaxTotalSize` enforcement
- Fixed missing `\0` JSON escaping (`\u0000`), `ShowFileDetails` default mismatch, and tray `HICON` handle disposal

### v1.1.2 — 2026-11-07
- First GitHub Release with a direct single-file `ClipLite.exe` download (85,504 bytes)

### v1.1.1 — 2026-11-03
- Fixed `StartupApproved` blocking autostart and quoted the `Run` registry path

### v1.1.0 — 2026-11-03
- Added `ToastForm`, redesigned history/settings panels, and added protective mode for encrypted histories

---

## License

[MIT](LICENSE)
