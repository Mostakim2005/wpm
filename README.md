# WPM Overlay

> A tiny, privacy-first Windows overlay that shows your real typing speed in any application.

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6.svg)](#requirements)
[![CI](https://github.com/Mostakim2005/wpm/actions/workflows/ci.yml/badge.svg)](https://github.com/Mostakim2005/wpm/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-PolyForm%20Noncommercial%201.0.0-orange.svg)](LICENSE)

WPM Overlay runs quietly in the background, watches your keystrokes through a native Win32 hook, and displays live 15-second, 30-second, 60-second, and 5-minute typing speeds in a compact floating card or minimal pill. Everything stays on your machine: no account, no cloud, no telemetry.

## Features

- **Works everywhere** — tracks typing in browsers, IDEs, chat apps, games, and documents through a system-wide `WH_KEYBOARD_LL` hook with sticky-modifier recovery and IME scan-code support.
- **Honest speed** — net WPM deducts backspaces and mistyped characters, with an adjustable `0.5x` to `2.0x` error penalty.
- **Four live windows** — 15s, 30s, and 60s rolling speed plus a 5-minute sustained figure that stitches active bursts and ignores reading pauses.
- **Mini Pill Mode & Smooth Counter** — switch between the two-column HUD and an ultra-compact single-number pill with optional `"WPM"` suffix and smooth interpolated transitions.
- **Click-Through & Global Hotkeys** — optionally let mouse clicks pass straight through the visible overlay, and control it anywhere with `Ctrl+Alt+W` (show/hide), `Ctrl+Alt+P` (pause tracking), and `Ctrl+Alt+T` (click-through).
- **Records and retention** — Top, Avg, and Last values (including last accuracy) stay on screen when you stop typing instead of resetting to zero.
- **Anti-spam filter** — held keys, hardware chatter, keyboard mashing, and two-key oscillation never inflate your records.
- **Auto-hide with exact grace period** — pops in when you type and fades out after your configured `1`–`15` second delay.
- **Local history dashboard** — five KPI cards, date-range and min-WPM search filters, load-more table, selective deletion, clear-all, SQLite backup, and CSV export.
- **Nine WCAG AA themes + custom hex** — contrast-verified presets, tokenized controls across light and dark modes, and GUI color pickers.
- **Tray control and optional auto-start** — manage the app from the system tray and launch it with Windows.
- **Portable or lightweight release** — download either the self-contained single-file `.exe` (no runtime needed) or the compact framework-dependent `.exe` (requires .NET 8 Desktop Runtime).

## Download

Grab the latest build from **[GitHub Releases](https://github.com/Mostakim2005/wpm/releases/latest)**.

1. Download `WPMOverlay-v*-Portable.exe` (all-in-one) or `WPMOverlay-v*-FrameworkDependent.exe` (lightweight if .NET 8 Desktop Runtime is installed).
2. Double-click it. The overlay appears in the top-right corner.
3. Type anywhere to see live speeds.
4. Right-click the overlay (or use the tray icon) for Mini Pill Mode, Click-Through, Pause, Settings, and History.

> Windows SmartScreen may warn about an unsigned executable. Choose **More info → Run anyway** if you trust the source.

## Requirements

- Windows 10 or Windows 11, x64
- No installation required for `WPMOverlay-v*-Portable.exe`
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) only if building from source

## Build From Source

```powershell
git clone https://github.com/Mostakim2005/wpm.git
cd wpm

dotnet restore WPMOverlay.sln
dotnet build WPMOverlay.sln -c Release --no-restore
dotnet test WPMOverlay.sln -c Release --no-build
dotnet run --project src/WPMOverlay/WPMOverlay.csproj
```

To produce the portable executable locally:

```powershell
dotnet publish src/WPMOverlay/WPMOverlay.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o artifacts/publish
```

The result is `artifacts/publish/WPMOverlay.exe`.

## Where Your Data Lives

| Item | Location |
| --- | --- |
| Settings | `%APPDATA%\WPMOverlay\config.json` |
| Typing history | `%APPDATA%\WPMOverlay\typing_history.db` |
| Diagnostic errors | `%APPDATA%\WPMOverlay\error.log` |
| Portable executable | Anywhere you choose; it is not installed |

WPM Overlay makes no network requests. History is stored in a local SQLite database using WAL journaling, and can be backed up, exported to CSV, or deleted from the History window.

## Documentation

| Document | What it covers |
| --- | --- |
| [PRODUCT.md](docs/PRODUCT.md) | User intent, active features, verification tests, and wishlist. |
| [ARCHITECTURE.md](docs/ARCHITECTURE.md) | System map, tech-stack rationale, subsystems, feature flows, and extension recipes. |
| [DECISIONS_AND_TRAPS.md](docs/DECISIONS_AND_TRAPS.md) | Why choices were made, what failed, and code invariants that must not be broken. |
| [engineering-traps.md](docs/modules/engineering-traps.md) | Detailed strict rules and protected anchors for every engineering landmine. |
| [visual-guide.html](preview/visual-guide.html) | Interactive browser dashboard of intent, architecture, decisions, and landmines. |

Open `preview/visual-guide.html` in any browser for the visual guide.

## Project Structure

```text
.
├── docs/                       # Search-first Product, Architecture, Decisions & Traps
│   └── modules/                # Detailed engineering trap rules and protected anchors
├── preview/                    # Interactive HTML visual guide
├── src/WPMOverlay/             # C# / .NET 8 WPF application
│   ├── Models/                 # Settings, sessions, summaries, keystrokes
│   ├── Services/               # Hook, engine, database, theme, tray, logger, startup
│   ├── Styles/                 # Shared DynamicResource control templates
│   └── Views/                  # HUD, settings, and history windows
├── tests/WPMOverlay.Tests/     # xUnit unit and regression tests
├── .github/workflows/          # CI (tests, security, doc parity) and tag-triggered releases
├── WPMOverlay.sln
├── LICENSE
└── THIRD_PARTY_NOTICES.md
```

## How Releases Work

Pushing a tag such as `v1.5.0` runs the release workflow on `windows-latest`. It restores, tests, publishes both a self-contained `Portable.exe` and a lightweight `FrameworkDependent.exe`, and attaches them with `SHA256SUMS.txt` to the GitHub Release. Compiled binaries are intentionally kept out of git.

## Contributing

1. Read `docs/DECISIONS_AND_TRAPS.md` before changing input handling, theming, settings initialization, or database code.
2. Keep every visible color on a `DynamicResource` token in `Styles/SharedStyles.xaml` so all themes meet WCAG AA contrast.
3. Run the build, test, and package-vulnerability checks before opening a pull request.
4. Describe user-visible behavior changes in plain English.

## License

Source code is licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE). Personal, educational, research, and other noncommercial use is permitted; commercial use requires a separate license.

Third-party components and their licenses are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
