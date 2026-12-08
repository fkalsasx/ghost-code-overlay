<div align="center">

<img src="assets/banner.jpg" alt="GhostCodeOverlay — OBS-Invisible Inline Code Teleprompter" width="100%" />

# GhostCodeOverlay

**The OBS & screen-share invisible inline code teleprompter for Windows.**  
*Keep your eyes on your editor — never look away at a second monitor during live-coding streams, tutorials, or tech talks.*

[![Platform](https://img.shields.io/badge/Windows-10%20(2004%2B)%20%7C%2011-0078D6?style=flat-square&logo=windows)](https://github.com)
[![.NET 8](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Capture Shield](https://img.shields.io/badge/Capture%20Shield-WDA__EXCLUDEFROMCAPTURE-22C55E?style=flat-square)](#-how-capture-invisibility-works)
[![Dependencies](https://img.shields.io/badge/Dependencies-Zero-38BDF8?style=flat-square)](#-build-from-source)
[![License: MIT](https://img.shields.io/badge/License-MIT-F59E0B?style=flat-square)](LICENSE)

**English** · [🇹🇷 Türkçe](README.tr.md)

</div>

---

## 🎬 Live Demo (Your Monitor vs. OBS / Screen Share)

<div align="center">
  <img src="assets/demo.gif" alt="GhostCodeOverlay Live Demo — Your Monitor vs OBS Screen Share" width="100%" />
</div>

---

## ✨ Why GhostCodeOverlay?

Recording a live-coding YouTube tutorial, teaching a live class, or presenting code on stage usually forces an awkward trade-off: memorize every line, keep glancing sideways at notes on a second monitor, or stumble on typos mid-stream.

**GhostCodeOverlay** projects your prepared code **directly inline ahead of your real editor cursor** (just like GitHub Copilot ghost text) — while remaining **100% invisible** to OBS Studio, Discord, Zoom, Microsoft Teams, Google Meet, and browser screen sharing.

| Feature | Second Monitor Notes | Standard Teleprompter | **GhostCodeOverlay** |
|---|:---:|:---:|:---:|
| Invisible to OBS & Screen Share | ✅ | ❌ | **✅ (`0x11` + 1s Watchdog)** |
| Floats inline directly on active code line | ❌ | ❌ | **✅ (3-Tier Caret Tracker)** |
| Erases typed characters in real time (zero overlap) | ❌ | ❌ | **✅ (Stationary Suffix)** |
| Works in VS Code, Visual Studio, JetBrains, Notepad, Browser | ✅ | ✅ | **✅** |
| Zero external packages / Single native `.exe` | — | ❌ | **✅ (.NET 8 Native WPF)** |

---

## 🔥 Features

- **🛡️ Ironclad Capture Shield (`WDA_EXCLUDEFROMCAPTURE`):**
  - Applied in `OnSourceInitialized` **before the very first frame renders** (zero 1-frame startup flash).
  - Protected across **every surface** — inline ghost layer, corner control dock, code editor, verification dashboard, **and all WPF dropdown popups & tooltips**.
  - Backed by a **1-second fail-closed watchdog**: if Windows DWM, DPI, or a GPU driver reset ever drops affinity, it immediately re-locks `0x11` or auto-hides the surface.
  - Hidden from `Alt+Tab`, `Win+Tab` Task View, and Taskbar live thumbnails (`WS_EX_TOOLWINDOW`).
- **🎯 3-Tier Live Code-Line & Caret Tracking:**
  - Automatically locates your active code line across editors via **Windows UI Automation (`TextPattern`) → Win32 `GetGUIThreadInfo` → MSAA `OBJID_CARET`**, including empty-line detection right after pressing `Enter`.
  - Auto-matches your editor's line height and readable font size.
- **✨ Zero-Overlap Stationary Ghost Text:**
  - Characters you have already typed are stripped immediately in real time while the remaining unwritten suffix stays **rock-solid ahead of your cursor** (`FormattedText` exact width + live `CaretX + 2px` guard — never overlaps and never slides backwards even when an editor reports static UIA caret coordinates).
  - **4 Built-In Color Themes** (`Cyber Cyan`, `Copilot Ghost`, `Matrix Neon`, `Warm Amber`) + independent **Pill Backdrop opacity** (`0%` bare floating text → `92%` frosted glass) + syntax highlighting for **Python, TypeScript, C#, C++, Rust, Go, Java & SQL**.
  - **🛡️ Live In-App Verification Dashboard (`🛡 Verify`):** 1-click built-in OBS-invisible diagnostics window that verifies OS build, `0x11` affinity across every window, `Alt+Tab` stealth, caret tracker, AltGr keyboard hook, and renders a **side-by-side live `BitBlt` screen-capture proof** right inside the app!
  - **📐 Clean Multi-Row Dock & Smart Long-Line Wrapping:** Compact 2-row corner card that never stretches across your monitor + automatic screen-edge wrapping for long lines so nothing ever crams or clips.
- **⌨️ Human-Paced Line-by-Line Sync + Instant Mode:**
  - Types one line cleanly at a calm human cadence (with optional realistic QWERTY typo + self-correction simulation), waits at line end (`▍ ↵`), and advances cleanly to the next line when you press `Enter` — or flip on **⚡ Instant Line Mode** to reveal each line immediately with zero animation wait.
  - Step back cleanly with **`⏮` / `Alt+B`** if you accidentally double-press `Enter`, handle blank spacer lines cleanly, and auto-remember your last custom script across restarts (`last_script.txt`).
- **🔒 Smart Editor Focus Lock & System Tray Rescue:**
  - **Auto-Hide Outside Editor** automatically hides the ghost overlay and pauses keyboard tracking the instant you switch from your IDE to Discord, OBS, Browser, or Slack — and snaps back untouched the millisecond you return to your editor.
  - Built-in **System Tray icon** with a 6-language quick menu so you can always restore a hidden dock (`F3`) or overlay (`F1`) in one click.
- **🪶 Focus-Safe Corner Dock, Persistent Settings & 6-Language Global UI (`EN / TR / DE / ES / FR / RU`):**
  - The floating mini control dock uses `WS_EX_NOACTIVATE` so clicking `Find Line`, `Pause`, or `Speed` **never steals focus** from VS Code or hides your blinking cursor.
  - Saves your speed, opacity, backdrop, theme, font, language, and dock position atomically to `%LocalAppData%\GhostCodeOverlay\settings.json` — with 1-click **`⚡ Auto Font`** and **`↺ Defaults`** reset buttons.
  - **IDE-Safe Hotkey Mode:** Toggle bare `F1–F10` shortcuts off in 1 click if you use `F5`/`F2`/`F10` for debugging in VS Code or Visual Studio (`Alt+Letter` shortcuts stay active).
  - Full **international `AltGr` keyboard support** (Turkish-Q / German / French / Spanish `{ } [ ] \ @ | ~` keystrokes tracked accurately without drifting).
  - Built-in **6 languages** (English, Türkçe, Deutsch, Español, Français, Русский) with auto-detection and a 1-click **`🌐`** switcher right on the dock header & Settings drawer.

---

## 🚀 Quick Start

### Option 1 — Download Pre-Built Executable
1. Download `GhostCodeOverlay-win-x64.exe` from the [Releases](../../releases) page.
2. Double-click to run (Windows 10 version 2004+ / Windows 11).
3. Click any code line in VS Code / Notepad / Visual Studio and press **`F5`** (or wait a split second for auto-detection).
4. Paste your own script anytime with **`Alt + V`**, open the OBS-hidden editor with **`✎ Code`**, or drop any `.py` / `.ts` / `.cs` / `.cpp` / `.txt` file onto the dock.

### Option 2 — Build From Source
Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```powershell
git clone https://github.com/fkalsasx/ghost-code-overlay.git
cd ghost-code-overlay
dotnet build -c Release
.\Start.bat
```

To package a **single standalone `.exe`** for distribution:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

---

## ⌨️ Global Hotkeys

All shortcuts work globally even while typing inside VS Code (Click-Through mode active):

| Shortcut | Action |
|---|---|
| **`F5`** / **`Alt + F`** | Find active editor code line & snap directly onto it |
| **`Enter`** / **`F2`** / **`Alt + N`** | Advance to the next line (`Enter` after typing, or `F2` manually) |
| **`Alt + B`** | Step back to the previous code line (`⏮`) |
| **`F6`** / **`Alt + P`** | Pause / Resume typing animation |
| **`F7`** / **`F8`** | Decrease / Increase typing speed (`0.20x` – `3.00x`) |
| **`F4`** / **`Alt + G`** | Toggle manual Drag & Align mode |
| **`Alt + ↑ ↓ ← →`** | 1-pixel precision alignment nudge |
| **`F3`** / **`Alt + D`** | Hide / Show the top-right mini control dock |
| **`F1`** / **`Alt + H`** | Master Hide / Show everything |
| **`Alt + V`** | Load code directly from clipboard & start |
| **`Alt + R`** | Restart snippet from Line 1 |
| **`F10`** / **`Alt + Q`** | **Quit immediately** |

> **Tip:** Drop a `code.txt` file next to the `.exe` to automatically load your own script on startup.

---

## 🧠 How It Works (Architecture)

```mermaid
flowchart LR
    A[Active Code Editor<br/>VS Code / VS / Notepad / Chrome] -->|UIA TextPattern / Win32 / MSAA| B[CaretTracker<br/>3-Tier Async Finder]
    A -->|Passive WH_KEYBOARD_LL| C[PassiveKeyboardMonitor<br/>Non-blocking Observer]
    B -->|LineTopY + CaretX + TypedText| D[MainWindow Overlay<br/>Stationary Caret-Attached Suffix]
    C -->|Key / Backspace / Enter| E[HumanTypingEngine<br/>Line-by-Line Wait & Cadence]
    E -->|Unwritten Suffix| D
    F[Win32Helper<br/>WDA_EXCLUDEFROMCAPTURE 0x11] -->|Pre-paint + 1s Fail-Closed Watchdog| D
    F -->|Pre-paint + WS_EX_NOACTIVATE| G[ControlDockWindow<br/>OBS-Hidden Corner Pill]
```

### How Capture Invisibility Works
Windows 10 (build 19041 / 2004+) and Windows 11 expose [`SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)`](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity) (`0x00000011`). At the Desktop Window Manager (DWM) compositor level, this excludes the window surface from:
- **Windows Graphics Capture (WGC)** — OBS Studio, Discord, Chrome, Edge, Teams, Zoom
- **DXGI Desktop Duplication** — OBS Display Capture, NVIDIA ShadowPlay, AMD ReLive
- **GDI `BitBlt` / `PrintWindow`** — Legacy screen capture & Snipping Tool

Because DWM removes the surface during capture composition, viewers see **clean underlying editor pixels** — not even a black rectangle.

---

## ✅ Built-In Verification Tests

GhostCodeOverlay ships with two built-in empirical verification harnesses you can run directly on your own machine:

```powershell
# 1. Verifies WDA_EXCLUDEFROMCAPTURE (0x11) + Watchdog on your OS build
.\bin\Release\net8.0-windows\GhostCodeOverlay.exe --self-test

# 2. Runs a 76-step live QA suite against a real multiline editor
#    (moving caret, fast-typer ahead of animation, Backspace, AltGr/Win/Shift+Tab keys,
#     UIA prefix safety, Pause isolation, Previous Line & Instant Line, Tab normalization,
#     WPF Popup 0x11 shield, multi-monitor bounds, atomic settings/script persistence,
#     stale-Y rejection, auto-indent, & static-caret no-slide)
.\bin\Release\net8.0-windows\GhostCodeOverlay.exe --test-all
```

---

## 🤝 Contributing & Intended Use

Contributions, PRs, and editor compatibility reports are warmly welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

> **Note:** GhostCodeOverlay is built as a productivity and presentation aid for live-coding streamers, technical educators, conference speakers, and video creators. Please use it responsibly and respect the rules of any platform or environment you work in.

## 📄 License

Distributed under the [MIT License](LICENSE).
