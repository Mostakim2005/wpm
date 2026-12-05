# System Architecture (`ARCHITECTURE.md`)
> Plain-English visual map of how WPM Overlay captures keys, calculates speed, stores history, and renders its themed HUD.

## 1. High-Level Visual System Map
* **Plain-English Overview:** Keys arrive at `KeyboardHook`, enter `TypingEngine`'s lock-free queue, feed the rolling and 5-minute windows, persist to local SQLite on idle, and render through `MainWindow` using `ThemeManager` tokens and `TrayIconService`.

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
| Diagnostics | `AppLogger` writing `%APPDATA%\WPMOverlay\error.log` | Bounded 512 KB error log in Release builds with zero keystroke logging. |
| Packaging | GitHub Actions tag releases | Produces both `Portable.exe` (self-contained) and `FrameworkDependent.exe` (lightweight). |

## 3. Core Subsystems, Feature Flows & Canonical Code Anchors

### Global Keyboard Hook
Installs a low-level Windows hook, heals stale modifiers, forwards typing keys and IME scan codes, and triggers hotkeys.
* **Plain-English Walkthrough:** `HookCallback` reads `KBDLLHOOKSTRUCT`, ignores injected input, updates modifier tracking with `GetAsyncKeyState` stale-flag self-healing (`Win+L`/UAC recovery), dispatches `Ctrl+Alt+W/P/T` global hotkeys (preserving `AltGr`), differentiates IME `VK_PROCESSKEY` (`0xE5`) via hardware `scanCode`, and calls `CallNextHookEx` immediately.
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.Start`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HookCallback`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.ProcessHookKey`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.IsShortcutChordActive`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HealStaleModifiers`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.IsIgnoredKey`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.Dispose`

### Typing Engine And Windows
Converts queued keystrokes into live rolling/5m WPM and accuracy, saves sessions on 5s idle, and sleeps immediately.
* **Plain-English Walkthrough:** `ProcessKeystroke` queues events lock-free and wakes `RunCalcLoopAsync`. Each 150 ms tick runs `ProcessTick`, computing 15s/30s/60s rolling net WPM and 5m burst-stitched WPM via `ComputeNetWpm` / `ComputeAccuracyPercent`. Once `_isSessionActive` ends and `_pendingKeys` is empty, the loop sleeps with zero CPU until the next keystroke (`SetPaused` also pauses capture cleanly).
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

### Smart Anti Spam Filter
Rejects physically implausible keystroke patterns so accidental noise never becomes a record.
* **Plain-English Walkthrough:** Drops keys under 30 ms apart, suppresses the 3rd+ consecutive identical key, drops unbroken runs past 25 chars without a space/enter/tab/backspace boundary, and blocks 6-key two-key oscillation.
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.IsValidTypingKeystroke`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.IsValidTypingKeystrokeCore`

### SQLite Persistence
Persists completed sessions in local SQLite WAL storage and serves filtered queries, backups, CSV export, and deletion.
* **Plain-English Walkthrough:** Uses WAL mode, `PRAGMA user_version`, transactional `GetStatsSummary` reads (including `LastSessionAccuracy`), date/min-WPM SQL filters, `BackupDatabase` (`SqliteConnection.BackupDatabase`), UTF-8 no-BOM `ExportToCsv`, and `ClearHistory` with `wal_checkpoint(TRUNCATE)` + `VACUUM`.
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

### Theme Token Engine
Computes WCAG AA (`>= 4.5:1`) contrast-safe brushes from presets or custom hex colors and themes every control state.
* **Plain-English Walkthrough:** `ThemeManager.ComputeTokens` calculates gamma-corrected relative luminance, ensures `TextPrimary`/`TextSecondary`/`Danger` meet `4.5:1`, sets `AppTextOnAccentBrush` and `AppTextOnHighlightBrush`, and updates `Application.Current.Resources`. `Styles/SharedStyles.xaml` styles Buttons, CheckBoxes, Menus, TextBoxes, and `DynamicComboBoxStyle` without Aero2 leaks.
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ComputeTokens`
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ApplyTheme`
  * `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxStyle`
  * `src/WPMOverlay/App.xaml :: AppBackgroundBrush`
  * `src/WPMOverlay/Models/AppSettings.cs :: AppSettings.ApplyThemePreset`

### Overlay HUD And Tray
Renders full or Mini Pill HUD with cached shadow, smoothed counters, exact auto-hide, click-through, and tray control.
* **Plain-English Walkthrough:** `MainWindow` loads asynchronously without blocking on SQLite, interpolates displayed values via `_lerpTimer` (`50ms`, stopping automatically when converged), toggles `FullHudContainer` vs `MiniPillContainer`, applies `WS_EX_TRANSPARENT` when `ClickThroughEnabled` or faded out, and delegates tray icons to `TrayIconService`. Re-launching the exe signals `ShowSignalEventName` to unhide the running HUD.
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

### Settings And Startup
Safely loads, backs up, edits (including custom hex), previews, and persists preferences plus Windows Run startup.
* **Plain-English Walkthrough:** `SettingsService.Load` preserves disk files on transient `IOException` and creates `.corrupt.*.bak` backups before resetting bad JSON. `SettingsWindow` clones settings before `InitializeComponent`, offers preset + custom hex color pickers, and commits atomically as UTF-8 without BOM. `AppLogger` captures bounded errors across all services.
* **Code Anchors (Canonical):**
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.Load`
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.Save`
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.BackupCorruptConfig`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.CommitToSettings`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.PickColor_Click`
  * `src/WPMOverlay/Services/StartupManager.cs :: StartupManager.SetStartup`
  * `src/WPMOverlay/Services/AppLogger.cs :: AppLogger.LogError`

### Keystroke To Hud
Turns a physical keypress into live rolling WPM on the HUD and persists the finished session after five idle seconds.
* **Plain-English Walkthrough:** The hook receives every key, filters non-typing keys, and hands valid keystrokes to the engine without blocking Windows. The engine drains them on a 150 ms tick, updates the 15s/30s/60s/5m values, and pushes a snapshot to the HUD; five seconds after typing stops it finalizes and saves the session to SQLite.

```mermaid
flowchart LR
    %% Color Definitions (Obsidian & GitHub compatible)
    classDef startNode fill:#1d4ed8,stroke:#1e3a8a,color:#ffffff
    classDef processNode fill:#0f766e,stroke:#115e59,color:#ffffff
    classDef outputNode fill:#15803d,stroke:#14532d,color:#ffffff
    classDef trapNode fill:#b91c1c,stroke:#7f1d1d,color:#ffffff

    In([Physical key press]):::startNode -->|WH_KEYBOARD_LL| Hook[KeyboardHook.HookCallback]:::processNode
    Hook -->|valid typing key| Engine[TypingEngine.ProcessKeystroke]:::processNode
    Engine -->|lock-free queue| Tick[TypingEngine.ProcessTick]:::processNode
    Tick -->|metric snapshot| Hud[MainWindow.UpdateVisuals]:::outputNode
    Tick -->|5 s idle| Save[TypingEngine.FinalizeSessionLocked]:::processNode
    Save -->|SQLite insert| Db[(DatabaseService.SaveSession)]:::outputNode
    Db -->|summary refresh| Hud
    Hook -.->|Ctrl+Alt+W/P/T| Hud
    Hook -.->|never blocks| Guard[CallNextHookEx]:::trapNode

    subgraph Legend["Legend (Color Guide)"]
        L1([Blue = Trigger / Input]):::startNode
        L2[Teal = Parent-Child Processing]:::processNode
        L3([Green = Final Output]):::outputNode
        L4[Red = Non-Blocking Guard]:::trapNode
    end
```

* **Code Anchors:**
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HookCallback`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessKeystroke`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessTick`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.FinalizeSessionLocked`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.SaveSession`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.UpdateVisuals`

### History Query Export
Loads filtered sessions into the history grid, fills the five KPI cards, and routes export, backup, and deletion actions to SQLite.
* **Plain-English Walkthrough:** Opening the History window queries the local database with the active date, minimum-WPM, and search filters, then fills five summary cards and the load-more table. Export CSV, Backup, Delete, and Clear All each call a dedicated database method; Clear All checkpoints the WAL and vacuums before refreshing metrics.

```mermaid
flowchart LR
    %% Color Definitions (Obsidian & GitHub compatible)
    classDef startNode fill:#1d4ed8,stroke:#1e3a8a,color:#ffffff
    classDef processNode fill:#0f766e,stroke:#115e59,color:#ffffff
    classDef outputNode fill:#15803d,stroke:#14532d,color:#ffffff
    classDef trapNode fill:#b91c1c,stroke:#7f1d1d,color:#ffffff

    Open([Open History window]):::startNode -->|date, WPM, search filters| Load[HistoryWindow.LoadDataAsync]:::processNode
    Load -->|paged rows| Query[DatabaseService.GetRecentSessions]:::processNode
    Load -->|aggregates| Kpi[DatabaseService.GetStatsSummary]:::processNode
    Query -->|load-more table| Grid[(DataGrid rows)]:::outputNode
    Kpi -->|five cards| Cards[(KPI summary cards)]:::outputNode
    User([User action]):::startNode -->|Export CSV| Csv[DatabaseService.ExportToCsv]:::outputNode
    User -->|Backup| Backup[DatabaseService.BackupDatabase]:::outputNode
    User -->|Delete or Clear All| Delete[DatabaseService.DeleteSessions]:::processNode
    Delete -->|wal_checkpoint and VACUUM| Db[(typing_history.db)]:::outputNode
    Db -.->|WAL sidecars| Guard[Use BackupDatabase instead of file copy]:::trapNode

    subgraph Legend["Legend (Color Guide)"]
        L1([Blue = Trigger / Input]):::startNode
        L2[Teal = Query / Mutation]:::processNode
        L3([Green = Output / Result]):::outputNode
        L4[Red = WAL Safety Trap]:::trapNode
    end
```

* **Code Anchors:**
  * `src/WPMOverlay/Views/HistoryWindow.xaml.cs :: HistoryWindow.LoadDataAsync`
  * `src/WPMOverlay/Views/HistoryWindow.xaml.cs :: HistoryWindow.LoadMore_Click`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.GetRecentSessions`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.GetStatsSummary`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.ExportToCsv`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.BackupDatabase`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.DeleteSessions`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.ClearHistory`

## 4. Recipes: How to Add New Things Safely

* **Verification Wiring:** `.github/workflows/ci.yml :: build-and-test` runs restore, the NuGet CVE scan, build, xUnit tests, and Stage 9 doc parity; `.github/workflows/release.yml :: publish-portable` builds both release assets. Commands live in root `AGENTS.md`.
* **To add a new HUD metric row:**
  1. Add the property and default in `src/WPMOverlay/Models/AppSettings.cs :: AppSettings`, then copy and sanitize it in `AppSettings.CopyFrom` / `AppSettings.Sanitize`.
  2. Add the row in `src/WPMOverlay/Views/MainWindow.xaml :: MainWindow`, then show or hide it in `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.ApplySettings`.
  3. Add a regression test in `tests/WPMOverlay.Tests/TypingEngineTests.cs` and a `Verified By:` entry in `docs/PRODUCT.md`.
* **To add a theme preset:**
  1. Add a `case` in `src/WPMOverlay/Models/AppSettings.cs :: AppSettings.ApplyThemePreset` using WCAG AA hex tokens.
  2. Add the `ComboBoxItem` in `src/WPMOverlay/Views/SettingsWindow.xaml :: CmbPreset`.
  3. Extend `tests/WPMOverlay.Tests/TypingEngineTests.cs :: AppSettings_ThemePresets_ProduceValidHexTokensForAllNinePresets` and the contrast test in `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: ThemeManager_AllNinePresets_MeetWcagAaContrast`.
