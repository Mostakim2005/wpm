# Product Intent & Feature Map (`PRODUCT.md`)
> The permanent source of truth for what WPM Overlay should do and feel like, written for humans and AI agents before any code is changed.

## 1. Core Vision & User Experience Intent

* **What This App Does (Plain English):** A tiny floating Windows overlay that measures how fast you type in any application, without interrupting what you are doing.
* **How It Must Feel to Use:** Instant, silent, and unobtrusive. It appears the moment you type, stays out of the way, keeps working offline, and never sends keystrokes or statistics anywhere.
* **Non-Negotiable Product Rules:**
  * Keystroke capture must add no noticeable typing latency.
  * All history stays on the local machine in SQLite.
  * Every metric must be honest: backspaces and accidental key mashing must not inflate speed.
  * Every visual surface, button, menu, and preset must satisfy WCAG AA (`4.5:1`) contrast across both light and dark modes.

## 2. Active Features (Do Not Break)

### System Wide Keystroke Tracking
Captures typing in every Windows application through a native low-level keyboard hook with IME and UIPI recovery.
* **User Intention:** Works across browsers, editors, chat apps, IMEs, and after `Win+L` or UAC focus transitions without getting stuck.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: KeyboardHook_IsIgnoredKey_FiltersSystemNavigationFunctionAndMediaKeys`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_StickyModifierSelfHeal_RecoversWhenKeyUpMissed`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_ImeProcessKey_DistinguishesScanCodes`

### Rolling WPM Metrics
Shows live typing speed over rolling 15-second, 30-second, and 60-second windows with zero idle wakeups.
* **User Intention:** Reacts quickly to bursts while showing steadier medium-term pace and sleeping immediately when idle.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_NetWpmAndAccuracy_DeductsBackspacesCorrectly`

### Five Minute Sustained WPM
Measures a five-minute sustained pace by stitching active typing bursts together and ignoring reading pauses.
* **User Intention:** Short pauses to think or read must not destroy a sustained five-minute speed reading.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_Sustained5mBurstStitching_IgnoresLongPauses`

### Net WPM Accuracy Penalty
Deducts erased characters and wasted correction keystrokes so only correct typing counts toward speed.
* **User Intention:** Typing garbage quickly must never outscore careful typing (`0.5x` to `2.0x` configurable penalty).
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_NetWpmAndAccuracy_DeductsBackspacesCorrectly`

### Smart Keystroke Anti Spam Filter
Rejects hardware chatter, held keys, unbroken mashing, and two-key oscillation before they reach metrics.
* **User Intention:** Accidental key holds and keyboard-smash tests must never create fake record scores.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_ConsecutiveSameKey_DropsThirdAndLaterRepeats`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_ChatterUnder30ms_IsDropped`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_LongUnspacedMash_DropsAfter25CharsUntilBoundary`, `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_OscillationSpam_IsDropped`

### Compact Two Column HUD
A small two-column card shows live windows on the left, personal records on the right, and status/accuracy in the footer.
* **User Intention:** Remains glanceable in a screen corner and collapses empty columns dynamically when rows are hidden.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### Mini Pill And Smooth Counter
Optional Mini Pill layout displays one live speed readout with smooth interpolation and toggleable `"WPM"` suffix.
* **User Intention:** Offers LiveWPM-style minimal distraction and fluid number transitions without dropping full-HUD features.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### Click Through And Global Hotkeys
Lets mouse clicks pass through the visible HUD and exposes global hotkeys to hide, pause tracking, or toggle click-through.
* **User Intention:** Keep the overlay over editors or games without blocking clicks, and pause tracking cleanly via `Ctrl+Alt+P`.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_AltGrAndGlobalHotkeys_BehaveCorrectly`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: TypingEngine_LastFinishedAccuracy_SyncedOnStartupAndPauseWorks`

### Idle Retention
When typing stops, the HUD keeps showing the last session's speed, peaks, and accuracy instead of dropping to zero.
* **User Intention:** The user can read their finished burst metrics across idle states and restarts.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: TypingEngine_RefreshStatsSummary_ClearsLastFinishedAfterHistoryCleared`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: TypingEngine_LastFinishedAccuracy_SyncedOnStartupAndPauseWorks`

### Auto Hide And Pop In
Fades in on typing start and fades out after the exact configured 1–15s idle delay, including on app launch.
* **User Intention:** Short `1–4s` delays work accurately, open context menus pause hiding, and Settings/mouse-leave route through the grace timer.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### Drag Position And Always On Top
Left-drag repositions the HUD across multi-DPI monitors, saves placement, and pins above other windows.
* **User Intention:** Placement survives restarts, clamps cleanly inside virtual screen bounds, and scales sharply under `PerMonitorV2`.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: AppSettings_Sanitize_ClampsOutOfRangeValuesAndFixesInvalidHex`

### SQLite History Persistence
Saves completed typing sessions locally in SQLite WAL storage with snapshot reads and one-click `.db` backups.
* **User Intention:** History stays private, offline, crash-safe, and easy to back up into a single clean database file.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_SaveAndQuerySummary_WorksCorrectly`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: DatabaseService_BackupAndFilteredQuery_WorkCorrectly`

### History Analytics Dashboard
Shows five summary cards, date-range and min-WPM filters, text search, load-more table, empty states, and sortable columns.
* **User Intention:** Inspect, filter, load more, and manage recorded typing history without reading raw database rows.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: HistoryWindow_Instantiation_SucceedsStandalone`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: DatabaseService_BackupAndFilteredQuery_WorkCorrectly`

### CSV History Export
Exports up to 10,000 recent sessions to a locale-invariant UTF-8 CSV file.
* **User Intention:** Users own their data and can analyze it in spreadsheets regardless of OS decimal locale.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_ExportToCsv_IsLocaleInvariantUnderCommaDecimalCulture`

### Selective History Deletion
Deletes selected sessions or clears all history (checkpointing and vacuuming WAL), recalculating metrics immediately.
* **User Intention:** Accidental spam sessions can be removed cleanly with confirmation and instant metric sync.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: DatabaseService_DeleteSession_RemovesRecordAndRecalculatesStats`

### Adaptive Theme Presets
Nine WCAG AA contrast-verified presets plus custom hex color pickers and shared tokenized controls keep every surface readable.
* **User Intention:** Zero white-on-white popups, Aero2 hover contrast leaks, or failing `4.5:1` contrast in any preset.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: AppSettings_ThemePresets_ProduceValidHexTokensForAllNinePresets`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: ThemeManager_AllNinePresets_MeetWcagAaContrast`

### Live Settings Preview And Metric Toggles
Previews theme, layout, and custom hex edits live before saving and backs up corrupt `config.json` files safely.
* **User Intention:** Tune every visual option safely without losing custom configs on transient file locks or parse errors.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SettingsWindow_Instantiation_DoesNotThrowNullReferenceException`, `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: SettingsService_CorruptJsonCreatesBackup_AndLockedFileIsNotOverwritten`

### System Tray Control
A tray icon controls visibility, Mini Pill, Click-Through, Pause, History, Settings, and Exit, and second launches wake the HUD.
* **User Intention:** Hiding the overlay keeps tracking active, and double-clicking the exe again surfaces the running overlay.
* **Verified By:** `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: MainWindow_Instantiation_SucceedsStandaloneWithoutTouchingAppData`

### Windows Boot Startup
Optionally starts WPM Overlay automatically when signing in to Windows via a quoted HKCU Run entry.
* **User Intention:** Syncs moved executable paths cleanly on launch and removes the entry when disabled.
* **Verified By:** `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SettingsWindow_Instantiation_DoesNotThrowNullReferenceException`

### Portable Single File Executable
Ships both a self-contained portable `.exe` and a lightweight framework-dependent `.exe` via tag-triggered releases.
* **User Intention:** Download one file with zero installer (or grab the tiny framework-dependent exe when .NET 8 is present).
* **Verified By:** `dotnet publish src/WPMOverlay/WPMOverlay.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true` (portable single-file publish smoke test)

## 3. Planned Features & App-Merge Wishlist

No unimplemented wishlist items pending; add new `### [WISHLIST: <Slug>] | Aliases: ...` blocks here before future work.
* **Current Wishlist:** Empty.
