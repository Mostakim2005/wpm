# Project Operating Instructions (`AGENTS.md`)
> **Notice:** This project inherits user persona, confirmation gates, and documentation blueprints from the global master `AGENTS.md`. Do not duplicate those rules here.

## 1. Project Tech Stack & Environment
* **Project Name:** `WPM Overlay`
* **Runtime / Language:** C# / .NET 8 (`net8.0-windows`, `<ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode>`)
* **Framework / Host:** WPF (`<UseWPF>true</UseWPF>`) + Windows Forms (`<UseWindowsForms>true</UseWindowsForms>` strictly for system tray `NotifyIcon` and `ColorDialog`)
* **Target OS / Build Output:** Windows 10/11 x64 portable single-file `.exe` (`WPMOverlay-v*-Portable.exe`) and lightweight framework-dependent `.exe` (`WPMOverlay-v*-FrameworkDependent.exe`)

## 2. Mandatory Verification & Build Commands
* **Build Solution:** `dotnet build WPMOverlay.sln -c Release --no-restore`
* **Test Suite:** `dotnet test WPMOverlay.sln -c Release --no-build`
* **Vulnerability Scan:** `dotnet list WPMOverlay.sln package --vulnerable --include-transitive`
* **Run App:** `dotnet run --project src/WPMOverlay/WPMOverlay.csproj`
* **Portable Exe Publish:** `dotnet publish src/WPMOverlay/WPMOverlay.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o artifacts/publish`

## 3. Repository Directory Structure & Conventions
* `src/WPMOverlay/` — C# .NET 8 WPF application:
  * `Models/` — `AppSettings.cs`, `TypingSession.cs`, `StatsSummary.cs`, `KeystrokeRecord.cs`, `MetricsSnapshot.cs`.
  * `Services/` — `KeyboardHook.cs` (`WH_KEYBOARD_LL`), `TypingEngine.cs`, `DatabaseService.cs`, `ThemeManager.cs`, `SettingsService.cs`, `StartupManager.cs`, `TrayIconService.cs`, `AppLogger.cs`.
  * `Styles/` — `SharedStyles.xaml` (shared tokenized WPF control templates & `DynamicComboBoxStyle`).
  * `Views/` — `MainWindow.xaml` (full + Mini Pill floating HUD), `SettingsWindow.xaml`, `HistoryWindow.xaml`.
* `tests/WPMOverlay.Tests/` — xUnit regression test suite (`TypingEngineTests.cs`, `AuditRegressionTests.cs`).
* `docs/` — Search-First markdown documentation (`PRODUCT.md`, `ARCHITECTURE.md`, `DECISIONS_AND_TRAPS.md`, `modules/engineering-traps.md`).
* `preview/` — `visual-guide.html` (interactive browser dashboard).
* `.github/workflows/` — `ci.yml` (tests, NuGet CVE scan, UTF-8/doc parity) and `release.yml` (tag-triggered portable & framework-dependent `.exe` releases).

## 4. Repository-Specific Engineering Traps (1-Line Pointers)
* `[TRAP: SettingsWindow-Initialization-Order]` — Construct `_tempSettings` before `InitializeComponent()`, keeping `_isInitializing` guards.
* `[TRAP: WCAG-Contrast-Solver-And-Tokenized-Controls]` — Use `DynamicResource` brushes from `ThemeManager.ComputeTokens` and `Styles/SharedStyles.xaml`; never hardcode colors.
* `[TRAP: Low-Level-Hook-Must-Never-Block]` — Keep `KeyboardHook.HookCallback` O(1), non-blocking, and always call `CallNextHookEx`.
* `[TRAP: Sticky-Modifier-UIPI-SelfHeal]` — Preserve `HealStaleModifiers` and `AltGr` (`LCtrl+RAlt`) exclusions.
* `[TRAP: Idle-Loop-Zero-Wakeup-Invariant]` — Keep `TypingEngine` calc loop sleeping immediately when idle.
* `[TRAP: Config-Corrupt-Backup-Before-Reset]` — Never overwrite `config.json` on `IOException`; back up corrupt JSON before reset.
* `[TRAP: Assembly-Qualified-Pack-URIs]` — Always use `pack://application:,,,/WPMOverlay;component/...` pack URIs.
* `[TRAP: WPF-WinForms-Type-Collisions]` — Keep explicit `Wpf*` and `Forms` type aliases.
* `[TRAP: ComboBox-Popup-Tokenization]` — Always apply `DynamicComboBoxStyle` from `Styles/SharedStyles.xaml`.
* `[TRAP: Auto-Hide-Grace-Timer]` — Route all auto-hides through `_autoHideGraceTimer` and guard `_isContextMenuOpen`.
* `[TRAP: Anti-Spam-Filter-Thresholds]` — Do not loosen anti-spam thresholds without regression tests.
* `[TRAP: SQLite-WAL-Sidecar-Files]` — Account for `-wal`/`-shm` sidecars and use `DatabaseService.BackupDatabase`.
* `[DECISION: Source-Only-Repo-With-Tag-Releases]` — Never commit compiled `.exe` binaries into git.
