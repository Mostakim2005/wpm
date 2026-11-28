# Product Intent & Feature Map (`PRODUCT.md`)
> **1-Line Summary:** The permanent source of truth for what WPM Overlay should do and feel like, written for humans and AI agents before any code is changed.

## 1. Core Vision & User Experience Intent

* **What This App Does (Plain English):** A tiny floating Windows overlay that measures how fast you type in any application, without interrupting what you are doing.
* **How It Must Feel to Use:** Instant, silent, and unobtrusive. It appears the moment you type, stays out of the way, keeps working offline, and never sends keystrokes or statistics anywhere.
* **Non-Negotiable Product Rules:**
  * Keystroke capture must add no noticeable typing latency.
  * All history stays on the local machine in SQLite.
  * Every metric must be honest: backspaces and accidental key mashing must not inflate speed.
  * Every visual surface, button, menu, and preset must satisfy WCAG AA (`4.5:1`) contrast across both light and dark modes.

## 2. Active Features (Do Not Break)

### [FEATURE: System-Wide-Keystroke-Tracking] | Aliases: global hook, WH_KEYBOARD_LL, input capture, IME, sticky modifier
> **1-Line Summary:** Captures typing in every Windows application through a native low-level keyboard hook with IME and UIPI recovery.
* **User Intention:** Works across browsers, editors, chat apps, IMEs, and after `Win+L` or UAC focus transitions without getting stuck.
* **Links:** `[SUBSYSTEM: Global-Keyboard-Hook]`, `[TRAP: Low-Level-Hook-Must-Never-Block]`, `[TRAP: Sticky-Modifier-UIPI-SelfHeal]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: KeyboardHook_IsIgnoredKey_FiltersSystemNavigationFunctionAndMediaKeys`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_StickyModifierSelfHeal_RecoversWhenKeyUpMissed`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_ImeProcessKey_DistinguishesScanCodes`

### [FEATURE: Rolling-WPM-Metrics] | Aliases: 15s, 30s, 60s, live speed, sliding window
> **1-Line Summary:** Shows live typing speed over rolling 15-second, 30-second, and 60-second windows with zero idle wakeups.
* **User Intention:** Reacts quickly to bursts while showing steadier medium-term pace and sleeping immediately when idle.
* **Links:** `[SUBSYSTEM: Typing-Engine-And-Windows]`, `[TRAP: Idle-Loop-Zero-Wakeup-Invariant]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_NetWpmAndAccuracy_DeductsBackspacesCorrectly`

### [FEATURE: Five-Minute-Sustained-WPM] | Aliases: 5m, sustained typing, burst stitching
> **1-Line Summary:** Measures a five-minute sustained pace by stitching active typing bursts together and ignoring reading pauses.
* **User Intention:** Short pauses to think or read must not destroy a sustained five-minute speed reading.
* **Links:** `[SUBSYSTEM: Typing-Engine-And-Windows]`, `[DECISION: Burst-Stitched-Five-Minute-WPM]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_Sustained5mBurstStitching_IgnoresLongPauses`

### [FEATURE: Net-WPM-Accuracy-Penalty] | Aliases: backspace penalty, error correction, accuracy, net speed
> **1-Line Summary:** Deducts erased characters and wasted correction keystrokes so only correct typing counts toward speed.
* **User Intention:** Typing garbage quickly must never outscore careful typing (`0.5x` to `2.0x` configurable penalty).
* **Links:** `[SUBSYSTEM: Typing-Engine-And-Windows]`, `[DECISION: Net-WPM-With-Error-Penalty]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_NetWpmAndAccuracy_DeductsBackspacesCorrectly`

### [FEATURE: Smart-Keystroke-Anti-Spam-Filter] | Aliases: key hold, autorepeat, key mash, chatter, oscillation
> **1-Line Summary:** Rejects hardware chatter, held keys, unbroken mashing, and two-key oscillation before they reach metrics.
* **User Intention:** Accidental key holds and keyboard-smash tests must never create fake record scores.
* **Links:** `[SUBSYSTEM: Smart-Anti-Spam-Filter]`, `[TRAP: Anti-Spam-Filter-Thresholds]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_ConsecutiveSameKey_DropsThirdAndLaterRepeats`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_ChatterUnder30ms_IsDropped`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_LongUnspacedMash_DropsAfter25CharsUntilBoundary`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_OscillationSpam_IsDropped`

### [FEATURE: Compact-Two-Column-HUD] | Aliases: overlay card, floating HUD, card layout
> **1-Line Summary:** A small two-column card shows live windows on the left, personal records on the right, and status/accuracy in the footer.
* **User Intention:** Remains glanceable in a screen corner and collapses empty columns dynamically when rows are hidden.
* **Links:** `[SUBSYSTEM: Overlay-HUD-And-Tray]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### [FEATURE: Mini-Pill-And-Smooth-Counter] | Aliases: mini mode, pill, lerp, smooth counter, suffix toggle
> **1-Line Summary:** Optional Mini Pill layout displays one live speed readout with smooth interpolation and toggleable `"WPM"` suffix.
* **User Intention:** Offers LiveWPM-style minimal distraction and fluid number transitions without dropping full-HUD features.
* **Links:** `[SUBSYSTEM: Overlay-HUD-And-Tray]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### [FEATURE: Click-Through-And-Global-Hotkeys] | Aliases: click through, WS_EX_TRANSPARENT, pause, hotkey, Ctrl+Alt+W, Ctrl+Alt+P, Ctrl+Alt+T
> **1-Line Summary:** Lets mouse clicks pass through the visible HUD and exposes global hotkeys to hide, pause tracking, or toggle click-through.
* **User Intention:** Keep the overlay over editors or games without blocking clicks, and pause tracking cleanly via `Ctrl+Alt+P`.
* **Links:** `[SUBSYSTEM: Global-Keyboard-Hook]`, `[SUBSYSTEM: Overlay-HUD-And-Tray]`, `[TRAP: Sticky-Modifier-UIPI-SelfHeal]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_AltGrAndGlobalHotkeys_BehaveCorrectly`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: TypingEngine_LastFinishedAccuracy_SyncedOnStartupAndPauseWorks`

### [FEATURE: Idle-Retention] | Aliases: last session, no flat zero, idle metrics, accuracy retention
> **1-Line Summary:** When typing stops, the HUD keeps showing the last session's speed, peaks, and accuracy instead of dropping to zero.
* **User Intention:** The user can read their finished burst metrics across idle states and restarts.
* **Links:** `[SUBSYSTEM: Typing-Engine-And-Windows]`, `[SUBSYSTEM: Overlay-HUD-And-Tray]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_RefreshStatsSummary_ClearsLastFinishedAfterHistoryCleared`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: TypingEngine_LastFinishedAccuracy_SyncedOnStartupAndPauseWorks`

### [FEATURE: Auto-Hide-And-Pop-In] | Aliases: fade, timeout, grace period, auto show
> **1-Line Summary:** Fades in on typing start and fades out after the exact configured 1–15s idle delay, including on app launch.
* **User Intention:** Short `1–4s` delays work accurately, open context menus pause hiding, and Settings/mouse-leave route through the grace timer.
* **Links:** `[SUBSYSTEM: Overlay-HUD-And-Tray]`, `[TRAP: Auto-Hide-Grace-Timer]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### [FEATURE: Drag-Position-And-Always-On-Top] | Aliases: move overlay, topmost, placement, pin, PerMonitorV2
> **1-Line Summary:** Left-drag repositions the HUD across multi-DPI monitors, saves placement, and pins above other windows.
* **User Intention:** Placement survives restarts, clamps cleanly inside virtual screen bounds, and scales sharply under `PerMonitorV2`.
* **Links:** `[SUBSYSTEM: Overlay-HUD-And-Tray]`, `[SUBSYSTEM: Settings-And-Startup]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: AppSettings_Sanitize_ClampsOutOfRangeValuesAndFixesInvalidHex`

### [FEATURE: SQLite-History-Persistence] | Aliases: database, sessions table, typing_history.db, backup
> **1-Line Summary:** Saves completed typing sessions locally in SQLite WAL storage with snapshot reads and one-click `.db` backups.
* **User Intention:** History stays private, offline, crash-safe, and easy to back up into a single clean database file.
* **Links:** `[SUBSYSTEM: SQLite-Persistence]`, `[DECISION: Local-First-SQLite-Persistence]`, `[TRAP: SQLite-WAL-Sidecar-Files]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_SaveAndQuerySummary_WorksCorrectly`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: DatabaseService_BackupAndFilteredQuery_WorkCorrectly`

### [FEATURE: History-Analytics-Dashboard] | Aliases: KPI cards, DataGrid, analytics, filters, search, empty state
> **1-Line Summary:** Shows five summary cards, date-range and min-WPM filters, text search, pagination, empty states, and a sortable table.
* **User Intention:** Inspect, filter, paginate, and manage recorded typing history without reading raw database rows.
* **Links:** `[SUBSYSTEM: SQLite-Persistence]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: HistoryWindow_Instantiation_SucceedsStandalone`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: DatabaseService_BackupAndFilteredQuery_WorkCorrectly`

### [FEATURE: CSV-History-Export] | Aliases: export csv, backup, spreadsheet
> **1-Line Summary:** Exports up to 10,000 recent sessions to a locale-invariant UTF-8 CSV file.
* **User Intention:** Users own their data and can analyze it in spreadsheets regardless of OS decimal locale.
* **Links:** `[SUBSYSTEM: SQLite-Persistence]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_ExportToCsv_IsLocaleInvariantUnderCommaDecimalCulture`

### [FEATURE: Selective-History-Deletion] | Aliases: delete sessions, clear all, purge, vacuum
> **1-Line Summary:** Deletes selected sessions or clears all history (checkpointing and vacuuming WAL), recalculating metrics immediately.
* **User Intention:** Accidental spam sessions can be removed cleanly with confirmation and instant metric sync.
* **Links:** `[SUBSYSTEM: SQLite-Persistence]`, `[TRAP: SQLite-WAL-Sidecar-Files]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_DeleteSession_RemovesRecordAndRecalculatesStats`

### [FEATURE: Adaptive-Theme-Presets] | Aliases: themes, colors, dark mode, light mode, custom hex, WCAG AA
> **1-Line Summary:** Nine WCAG AA contrast-verified presets plus custom hex color pickers and shared tokenized controls keep every surface readable.
* **User Intention:** Zero white-on-white popups, Aero2 hover contrast leaks, or failing `4.5:1` contrast in any preset.
* **Links:** `[SUBSYSTEM: Theme-Token-Engine]`, `[DECISION: Dynamic-Resource-Theme-Tokens]`, `[DECISION: Shared-Styles-Pack-Uri-Merging]`, `[TRAP: ComboBox-Popup-Tokenization]`, `[TRAP: WCAG-Contrast-Solver-And-Tokenized-Controls]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: AppSettings_ThemePresets_ProduceValidHexTokensForAllNinePresets`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: ThemeManager_AllNinePresets_MeetWcagAaContrast`

### [FEATURE: Live-Settings-Preview-And-Metric-Toggles] | Aliases: apply now, visible chips, opacity, scale, corrupt config backup
> **1-Line Summary:** Previews theme, layout, and custom hex edits live before saving and backs up corrupt `config.json` files safely.
* **User Intention:** Tune every visual option safely without losing custom configs on transient file locks or parse errors.
* **Links:** `[SUBSYSTEM: Settings-And-Startup]`, `[TRAP: SettingsWindow-Initialization-Order]`, `[TRAP: Config-Corrupt-Backup-Before-Reset]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SettingsWindow_Instantiation_DoesNotThrowNullReferenceException`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: SettingsService_CorruptJsonCreatesBackup_AndLockedFileIsNotOverwritten`

### [FEATURE: System-Tray-Control] | Aliases: tray icon, notify icon, context menu, single instance
> **1-Line Summary:** A tray icon controls visibility, Mini Pill, Click-Through, Pause, History, Settings, and Exit, and second launches wake the HUD.
* **User Intention:** Hiding the overlay keeps tracking active, and double-clicking the exe again surfaces the running overlay.
* **Links:** `[SUBSYSTEM: Overlay-HUD-And-Tray]`, `[DECISION: WPF-HUD-With-WinForms-Tray]`
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### [FEATURE: Windows-Boot-Startup] | Aliases: auto start, registry run key, launch on login
> **1-Line Summary:** Optionally starts WPM Overlay automatically when signing in to Windows via a quoted HKCU Run entry.
* **User Intention:** Syncs moved executable paths cleanly on launch and removes the entry when disabled.
* **Links:** `[SUBSYSTEM: Settings-And-Startup]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SettingsWindow_Instantiation_DoesNotThrowNullReferenceException`

### [FEATURE: Portable-Single-File-Executable] | Aliases: exe, no install, release, portable, framework-dependent
> **1-Line Summary:** Ships both a self-contained portable `.exe` and a lightweight framework-dependent `.exe` via tag-triggered releases.
* **User Intention:** Download one file with zero installer (or grab the tiny framework-dependent exe when .NET 8 is present).
* **Links:** `[DECISION: Source-Only-Repo-With-Tag-Releases]`, `[DECISION: Framework-Dependent-And-Portable-Releases]`
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_NetWpmAndAccuracy_DeductsBackspacesCorrectly`

## 3. Planned Features & App-Merge Wishlist

> **1-Line Summary:** No unimplemented wishlist items pending; add new `### [WISHLIST: <Slug>] | Aliases: ...` blocks here before future work.
* **Current Wishlist:** Empty.
