# MistyBar

<p align="center">
  <strong>A &lt;150 KB, zero-dependency, native Windows 10/11 liquid-glass floating capsule that replaces cluttered desktop icons.</strong>
</p>

<p align="center">
  <a href="README_ZH.md">简体中文</a> ·
  <a href="#features">Features</a> ·
  <a href="#quick-start">Quick Start</a> ·
  <a href="#build-from-source">Build from Source</a> ·
  <a href="#license">License</a>
</p>

---

> **Preview**: *(Record a short 10-second desktop video or GIF, place it at `assets/demo.gif`, and display it here with `![MistyBar Demo](assets/demo.gif)`.)*

## Why MistyBar?

Windows desktops accumulate shortcuts, temporary files, and downloads fast. Existing organizers are often paid, ad-supported, or ship heavy Electron/web runtimes.

**MistyBar** is a pure native C# / WPF desktop capsule compiled against the built-in Windows .NET Framework 4.8:
- **Single ~110 KB executable** — zero external installers, zero Electron bloat, zero telemetry, zero ads.
- **~40 MB RAM & ~0% idle CPU** — rests quietly on the desktop layer (never covers maximized windows, stays visible on `Win + D`).
- **Summon anywhere with `Alt + Q`** — float MistyBar over any fullscreen window and drop back instantly on `Esc` or click-outside.

## Features

| Feature | Description |
| :--- | :--- |
| **Liquid Frosted Glassmorphism** | Real-time blurred wallpaper refraction behind both the rounded capsule and popover, with specular glass rim & adaptive accent color. |
| **Clean 5-Tab Capsule** | `Pinned` · `Games` · `Apps` · `Docs` · `Inbox` — drag shortcuts/files directly onto any tab to add. |
| **In-Folder Drag Reordering** | Browse inside any folder right in the capsule and **drag-and-drop files into your own custom order** (persisted across reboots — something Windows 10/11 Explorer lacks). |
| **Auto Desktop Inbox + Recent Downloads** | Automatically catches unclassified Desktop files + files downloaded within the last `24h / 48h / 72h / 7d`, with 1-click right-click triage (`Move to Folder`) and safe Recycle Bin delete. |
| **Markdown / Obsidian Quick Notes (`✎`)** | Press `✎`, type a note, hit `Enter` — appends timestamped bullets straight into any `.md` file (works seamlessly with Obsidian vaults). |
| **Hidden Minimalist Pomodoro** | Invisible when idle; launch `25+5+25` chained cycles or `25m / 45m / 5m` focus timers from `⋯`, displaying a subtle countdown beside the capsule dot. |
| **Silent Daily Wallpaper Rotation + Adaptive Accent** | Point MistyBar at your own local wallpaper folder for daily rotation; automatically samples a subtle low-saturation accent from the active wallpaper. |
| **Built-in Settings UI & Bilingual Support** | Full English / 简体中文 switching, top/bottom dock, multi-monitor & high-DPI centering, custom hotkey, and one-click Windows logon auto-start. |

## Quick Start

1. Download **`MistyBar.exe`** from [Releases](../../releases).
2. Double-click `MistyBar.exe` — no installation required.
3. Click **`⋯` → `Settings...`** to customize your language, folders, hotkey (`Alt + Q`), Markdown note path, or optional wallpaper folder.
4. *(Optional)* Click **`⋯` → `Show / Hide Desktop Icons`** to enjoy a zero-icon minimalist desktop.

### Recommended Companion Tools (Optional)
MistyBar pairs wonderfully with these independent open-source/free tools (not bundled):
- [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) — transparent Windows taskbar
- [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) — `Alt + Space` keyboard search
- [Obsidian](https://obsidian.md) — local Markdown knowledge base

## Build from Source

No Visual Studio or .NET SDK download needed — builds directly on any Windows 10/11 machine using the built-in .NET Framework 4.8 compiler:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The standalone binary is generated at `dist\MistyBar.exe`.

## Privacy & Data

MistyBar runs **100% offline**. All configuration (`config.json`, `custom_order.txt`, `hidden_apps.txt`) is stored locally in `%APPDATA%\MistyBar`.

## License

Released under the [MIT License](LICENSE).
