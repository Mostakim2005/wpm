# System Architecture (`ARCHITECTURE.md`)
> **1-Line Summary:** Plain-English visual map of how WPM Overlay captures keys, calculates speed, stores history, and renders its themed HUD.

## 1. High-Level Visual System Map

Keys arrive at `KeyboardHook`, enter `TypingEngine`'s lock-free queue, feed rolling and 5-minute windows, persist to local SQLite on idle, and render through `MainWindow` using `ThemeManager` tokens and `TrayIconService`.

```mermaid
flowchart TB
    classDef input fill:#1e3a5f,stroke:#38bdf8,color:#f8fafc
    classDef core fill:#162447,stroke:#818cf8,color:#f8fafc
    classDef store fill:#133b2e,stroke:#10b981,color:#f8fafc
    classDef ui fill:#2d1b3d,stroke:#f472b6,color:#f8fafc

    subgraph Legend["Legend"]
        L1["Input / OS Hook"]:::input
        L2["Engine / Logic"]:::core
        L3["Local Storage"]:::store
        L4["Themed UI / Tray"]:::ui
    end

    Keyboard["User Keyboard"]:::input -->|WM_KEYDOWN| Hook["KeyboardHook (WH_KEYBOARD_LL)"]:::input
    Hook -->|typing key| Engine["TypingEngine (rolling buffer)"]:::core
    Hook -->|Ctrl+Alt+W/P/T| HUD["MainWindow HUD"]:::ui
    Engine -->|session idle| DB[("SQLite typing_history.db")]:::store
    DB -->|summary + list| HUD
    DB -->|queries + CSV + backup| History["HistoryWindow"]:::ui
    Config[("config.json")]:::store -->|SettingsService| Theme["ThemeManager (WCAG AA)"]:::core
    Theme -->|SharedStyles| HUD
    Theme -->|SharedStyles| SettingsUI["SettingsWindow"]:::ui
    Theme -->|SharedStyles| History
    Tray["TrayIconService"]:::ui -->|actions| HUD
```

## 2. Tech Stack & Why We Chose It

| Layer | Tool / Library | Plain-English Reason Why |
| --- | --- | --- |
| Language / runtime | C# on .NET 8 (`net8.0-windows`, `PerMonitorV2`) | Fast, modern, and crisp on mixed-DPI multi-monitor setups. |
| UI & shared styles | WPF + `Styles/SharedStyles.xaml` | Borderless transparent HUD with cached drop shadow and tokenized controls. |
| Tray integration | Windows Forms `NotifyIcon` via `TrayIconService` | Dependable tray menu without third-party WPF tray packages. |
| Input capture | Win32 `SetWindowsHookEx(WH_KEYBOARD_LL)` | System-wide capture across apps without per-app plugins. |
| Persistence | `Microsoft.Data.Sqlite` + `SQLitePCLRaw` `2.1.13` | Single local WAL database with CVE-patched native SQLite. |
| Configuration | `System.Text.Json` + `%APPDATA%\WPMOverlay\config.json` | Atomic UTF-8 no-BOM writes with corrupt-file `.bak` protection. |
| Diagnostics | `AppLogger` -> `%APPDATA%\WPMOverlay\error.log` | Bounded 512 KB error log in Release builds with zero keystroke logging. |
| Packaging | GitHub Actions tag releases | Produces both `Portable.exe` (self-contained) and `FrameworkDependent.exe` (lightweight). |

## 3. Core Subsystems & Canonical Code Anchors

### [SUBSYSTEM: Global-Keyboard-Hook] | Aliases: KeyboardHook, WH_KEYBOARD_LL, hook callback, modifier filter, hotkeys
> **1-Line Summary:** Installs a low-level Windows hook, heals stale modifiers, forwards typing keys and IME scan codes, and triggers hotkeys.
* **How It Works (Plain English):** `HookCallback` reads `KBDLLHOOKSTRUCT`, ignores injected input, updates modifier tracking with `GetAsyncKeyState` stale-flag self-healing (`Win+L`/UAC recovery), dispatches `Ctrl+Alt+W/P/T` global hotkeys (preserving `AltGr`), differentiates IME `VK_PROCESSKEY` (`0xE5`) via hardware `scanCode`, and calls `CallNextHookEx` immediately.
* **Links:** `[FEATURE: System-Wide-Keystroke-Tracking]`, `[FEATURE: Click-Through-And-Global-Hotkeys]`, `[TRAP: Low-Level-Hook-Must-Never-Block]`, `[TRAP: Sticky-Modifier-UIPI-SelfHeal]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.Start`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HookCallback`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.ProcessHookKey`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.IsShortcutChordActive`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HealStaleModifiers`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.IsIgnoredKey`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.Dispose`

### [SUBSYSTEM: Typing-Engine-And-Windows] | Aliases: TypingEngine, rolling buffer, 15s, 30s, 60s, 5m, burst stitching, pause
> **1-Line Summary:** Converts queued keystrokes into live rolling/5m WPM and accuracy, saves sessions on 5s idle, and sleeps immediately.
* **How It Works (Plain English):** `ProcessKeystroke` queues events lock-free and wakes `RunCalcLoopAsync`. Each 150 ms tick runs `ProcessTick`, computing 15s/30s/60s rolling net WPM and 5m burst-stitched WPM via `ComputeNetWpm` / `ComputeAccuracyPercent`. Once `_isSessionActive` ends and `_pendingKeys` is empty, the loop sleeps with zero CPU until the next keystroke (`SetPaused` also pauses capture cleanly).
* **Links:** `[FEATURE: Rolling-WPM-Metrics]`, `[FEATURE: Five-Minute-Sustained-WPM]`, `[FEATURE: Net-WPM-Accuracy-Penalty]`, `[FEATURE: Idle-Retention]`, `[TRAP: Idle-Loop-Zero-Wakeup-Invariant]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessKeystroke`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.RunCalcLoopAsync`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessTick`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.DrainPendingKeysLocked`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.CalculateWindowWpmLocked`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.CalculateSustained5mWpmLocked`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ComputeNetWpm`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.FinalizeSessionLocked`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.RefreshStatsSummary`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.SetPaused`

### [SUBSYSTEM: Smart-Anti-Spam-Filter] | Aliases: IsValidTypingKeystroke, key hold, chatter, mash, oscillation
> **1-Line Summary:** Rejects physically implausible keystroke patterns so accidental noise never becomes a record.
* **How It Works (Plain English):** Drops keys under 30 ms apart, suppresses the 3rd+ consecutive identical key, drops unbroken runs past 25 chars without a space/enter/tab/backspace boundary, and blocks 6-key two-key oscillation.
* **Links:** `[FEATURE: Smart-Keystroke-Anti-Spam-Filter]`, `[TRAP: Anti-Spam-Filter-Thresholds]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.IsValidTypingKeystroke`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.IsValidTypingKeystrokeCore`

### [SUBSYSTEM: SQLite-Persistence] | Aliases: DatabaseService, sessions table, WAL, typing_history.db, backup, filters
> **1-Line Summary:** Persists completed sessions in local SQLite WAL storage and serves filtered queries, backups, CSV export, and deletion.
* **How It Works (Plain English):** Uses WAL mode, `PRAGMA user_version`, transactional `GetStatsSummary` reads (including `LastSessionAccuracy`), date/min-WPM SQL filters, `BackupDatabase` (`SqliteConnection.BackupDatabase`), UTF-8 no-BOM `ExportToCsv`, and `ClearHistory` with `wal_checkpoint(TRUNCATE)` + `VACUUM`.
* **Links:** `[FEATURE: SQLite-History-Persistence]`, `[FEATURE: History-Analytics-Dashboard]`, `[FEATURE: CSV-History-Export]`, `[FEATURE: Selective-History-Deletion]`, `[DECISION: Local-First-SQLite-Persistence]`, `[TRAP: SQLite-WAL-Sidecar-Files]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.InitializeDatabase`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.SaveSession`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.GetStatsSummary`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.GetRecentSessions`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.BackupDatabase`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.ExportToCsv`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.DeleteSessions`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.ClearHistory`
  * `src/WPMOverlay/Views/HistoryWindow.xaml.cs :: HistoryWindow.LoadDataAsync`
  * `src/WPMOverlay/Views/HistoryWindow.xaml.cs :: HistoryWindow.BackupDb_Click`

### [SUBSYSTEM: Theme-Token-Engine] | Aliases: ThemeManager, DynamicResource, WCAG AA, SharedStyles
> **1-Line Summary:** Computes WCAG AA (`>= 4.5:1`) contrast-safe brushes from presets or custom hex colors and themes every control state.
* **How It Works (Plain English):** `ThemeManager.ComputeTokens` calculates gamma-corrected relative luminance, ensures `TextPrimary`/`TextSecondary`/`Danger` meet `4.5:1`, sets `AppTextOnAccentBrush` and `AppTextOnHighlightBrush`, and updates `Application.Current.Resources`. `Styles/SharedStyles.xaml` styles Buttons, CheckBoxes, Menus, TextBoxes, and `DynamicComboBoxStyle` without Aero2 leaks.
* **Links:** `[FEATURE: Adaptive-Theme-Presets]`, `[DECISION: Dynamic-Resource-Theme-Tokens]`, `[DECISION: Shared-Styles-Pack-Uri-Merging]`, `[TRAP: ComboBox-Popup-Tokenization]`, `[TRAP: WCAG-Contrast-Solver-And-Tokenized-Controls]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ComputeTokens`
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ApplyTheme`
  * `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxStyle`
  * `src/WPMOverlay/App.xaml :: AppBackgroundBrush`
  * `src/WPMOverlay/Models/AppSettings.cs :: AppSettings.ApplyThemePreset`

### [SUBSYSTEM: Overlay-HUD-And-Tray] | Aliases: MainWindow, HUD, NotifyIcon, TrayIconService, Mini Pill, smoothing, click-through
> **1-Line Summary:** Renders full or Mini Pill HUD with cached shadow, smoothed counters, exact auto-hide, click-through, and tray control.
* **How It Works (Plain English):** `MainWindow` loads asynchronously without blocking on SQLite, interpolates displayed values via `_lerpTimer` (`50ms`, stopping automatically when converged), toggles `FullHudContainer` vs `MiniPillContainer`, applies `WS_EX_TRANSPARENT` when `ClickThroughEnabled` or faded out, and delegates tray icons to `TrayIconService`. Re-launching the exe signals `ShowSignalEventName` to unhide the running HUD.
* **Links:** `[FEATURE: Compact-Two-Column-HUD]`, `[FEATURE: Mini-Pill-And-Smooth-Counter]`, `[FEATURE: Click-Through-And-Global-Hotkeys]`, `[FEATURE: Auto-Hide-And-Pop-In]`, `[FEATURE: System-Tray-Control]`, `[TRAP: Auto-Hide-Grace-Timer]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.MainWindow_Loaded`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.ApplySettings`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.UpdateVisuals`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.LerpTimer_Tick`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.ResetAutoHideCountdown`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.TriggerAutoHideGracePeriod`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.UpdateWindowClickThroughState`
  * `src/WPMOverlay/Services/TrayIconService.cs :: TrayIconService.Initialize`
  * `src/WPMOverlay/App.xaml.cs :: App.OnStartup`

### [SUBSYSTEM: Settings-And-Startup] | Aliases: SettingsService, config.json, SettingsWindow, registry run key, AppLogger
> **1-Line Summary:** Safely loads, backs up, edits (including custom hex), previews, and persists preferences plus Windows Run startup.
* **How It Works (Plain English):** `SettingsService.Load` preserves disk files on transient `IOException` and creates `.corrupt.*.bak` backups before resetting bad JSON. `SettingsWindow` clones settings before `InitializeComponent`, offers preset + custom hex color pickers, and commits atomically as UTF-8 without BOM. `AppLogger` captures bounded errors across all services.
* **Links:** `[FEATURE: Live-Settings-Preview-And-Metric-Toggles]`, `[FEATURE: Windows-Boot-Startup]`, `[TRAP: SettingsWindow-Initialization-Order]`, `[TRAP: Config-Corrupt-Backup-Before-Reset]`
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.Load`
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.Save`
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.BackupCorruptConfig`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.CommitToSettings`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.PickColor_Click`
  * `src/WPMOverlay/Services/StartupManager.cs :: StartupManager.SetStartup`
  * `src/WPMOverlay/Services/AppLogger.cs :: AppLogger.LogError`

## 4. Verification & Safe Extension Notes

* **Build, Test & Security Scan:** Run `dotnet build WPMOverlay.sln -c Release --no-restore`, `dotnet test WPMOverlay.sln -c Release --no-build`, and `dotnet list WPMOverlay.sln package --vulnerable --include-transitive`. (CI wiring: `.github/workflows/ci.yml :: build-and-test`, `.github/workflows/release.yml :: publish-portable`).
* **Adding Settings Safely:** Add property + default in `src/WPMOverlay/Models/AppSettings.cs :: AppSettings.CopyFrom` and `Sanitize`, wire UI in `SettingsWindow`, and apply in `MainWindow.ApplySettings`.
