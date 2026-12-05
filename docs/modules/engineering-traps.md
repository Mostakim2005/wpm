# Protected Engineering Traps (`engineering-traps.md`)
> Detailed rules and protected code anchors for every code landmine that must never be reopened.

### SettingsWindow Initialization Order
Never move the settings clone below `InitializeComponent`, and never remove the initialization guards.
* **Strict Rule:** **NEVER** construct `_tempSettings` after `InitializeComponent()`, and **NEVER** remove `_isInitializing` / null checks from slider or hex handlers.
* **Why This Trap Exists:** WPF coerces slider bounds during XAML loading, raising `ValueChanged` before the constructor finishes.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.SliderOpacity_ValueChanged`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: SettingsWindow.SliderHideDelay_ValueChanged`
  * `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SettingsWindow_Instantiation_DoesNotThrowNullReferenceException`

### Assembly Qualified Pack URIs
Always use the fully qualified `/WPMOverlay;component/` pack URI for embedded resources and merged dictionaries.
* **Strict Rule:** **NEVER** shorten `pack://application:,,,/WPMOverlay;component/...` to `pack://application:,,,/...`.
* **Why This Trap Exists:** Test runners resolve un-qualified pack URIs against `testhost.exe` instead of `WPMOverlay.dll`, throwing `IOException: Cannot locate resource`.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Views/MainWindow.xaml :: SharedStyles`
  * `src/WPMOverlay/Views/SettingsWindow.xaml :: SharedStyles`
  * `src/WPMOverlay/Views/HistoryWindow.xaml :: SharedStyles`
  * `src/WPMOverlay/Services/TrayIconService.cs :: TrayIconService.Initialize`

### WPF WinForms Type Collisions
Keep explicit aliases (`Wpf*` and `Forms`) for every type shared between WPF and Windows Forms.
* **Strict Rule:** **NEVER** remove `WpfApplication`, `WpfColor`, `WpfColorConverter`, `WpfButton`, `WpfMessageBox`, `WpfSaveFileDialog`, or `Forms` aliases while both UI frameworks are enabled.
* **Why This Trap Exists:** Enabling both `UseWPF` and `UseWindowsForms` with implicit usings causes compiler error `CS0104`.
* **Protected Code Anchors:**
  * `src/WPMOverlay/App.xaml.cs :: WpfApplication`
  * `src/WPMOverlay/Services/ThemeManager.cs :: WpfColor`
  * `src/WPMOverlay/Services/TrayIconService.cs :: Forms`
  * `src/WPMOverlay/Views/SettingsWindow.xaml.cs :: WpfButton`
  * `src/WPMOverlay/Views/HistoryWindow.xaml.cs :: WpfMessageBox`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: WpfMessageBox`

### ComboBox Popup Tokenization
Every `ComboBox` must use `DynamicComboBoxStyle`; native WPF combo popups paint hardcoded white surfaces.
* **Strict Rule:** **NEVER** drop `DynamicComboBoxStyle` or remove the tokenized `Popup` / `ComboBoxItem` templates in `SharedStyles.xaml`.
* **Why This Trap Exists:** Default WPF `ComboBox` popups inherit system white window brushes, inverting contrast in dark themes.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxToggleButton`
  * `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxStyle`
  * `src/WPMOverlay/Views/SettingsWindow.xaml :: CmbPreset`
  * `src/WPMOverlay/Views/HistoryWindow.xaml :: CmbDateFilter`

### Auto Hide Grace Timer
Never hide directly on mouse-leave, menu-close, or settings-close; always mediate through `_autoHideGraceTimer`.
* **Strict Rule:** **NEVER** call `StartFadeOut()` directly on mouse-leave/menu-close/dialog-close, and keep `_isContextMenuOpen` guarded.
* **Why This Trap Exists:** Direct hides ignore the `1–15s` delay setting and make the HUD vanish while reading menus.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.TriggerAutoHideGracePeriod`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.ResetAutoHideCountdown`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.OverlayContextMenu_Opened`
  * `src/WPMOverlay/Views/MainWindow.xaml.cs :: MainWindow.OpenSettingsWindow`

### Anti Spam Filter Thresholds
Do not loosen anti-spam thresholds (`30ms`, `2` repeats, `25` unbroken chars, `6`-key oscillation) without tests.
* **Strict Rule:** **NEVER** raise or bypass any of the four anti-spam gates in `IsValidTypingKeystrokeCore` without matching regression tests.
* **Why This Trap Exists:** Key holds and mashing generate fake 300+ WPM spikes that pollute SQLite records.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.IsValidTypingKeystrokeCore`
  * `tests/WPMOverlay.Tests/TypingEngineTests.cs :: SmartFiltering_ConsecutiveSameKey_DropsThirdAndLaterRepeats`

### SQLite WAL Sidecar Files
WAL mode creates `-wal` and `-shm` sidecars; always use `BackupDatabase` rather than raw `.db` file copies.
* **Strict Rule:** **NEVER** copy only `typing_history.db` while running or remove `-wal`/`-shm` assumptions from cleanup/backup paths.
* **Why This Trap Exists:** Uncheckpointed sessions reside in `-wal`; copying the main file alone loses recent history.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.InitializeDatabase`
  * `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.BackupDatabase`

### Low Level Hook Must Never Block
`HookCallback` must remain O(1), non-blocking, and always invoke `CallNextHookEx`.
* **Strict Rule:** **NEVER** perform SQLite, file I/O, or UI work inside `HookCallback`, and **NEVER** skip `CallNextHookEx`.
* **Why This Trap Exists:** Windows enforces a strict low-level hook timeout; blocking causes system-wide input lag or dropped hooks.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HookCallback`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessKeystroke`

### Sticky Modifier UIPI SelfHeal
Always keep `HealStaleModifiers` and `AltGr` exclusion so missed key-ups never lock out typing.
* **Strict Rule:** **NEVER** remove `HealStaleModifiers` from `IsShortcutChordActive` / `TryMatchHotkey`, and **NEVER** treat `LCtrl+RAlt` as a suppressed chord or global hotkey.
* **Why This Trap Exists:** `Win+L`, `Ctrl+Alt+Del`, and UAC windows block user-mode `WM_KEYUP` delivery; without self-healing, modifiers stick permanently.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.HealStaleModifiers`
  * `src/WPMOverlay/Services/KeyboardHook.cs :: KeyboardHook.IsShortcutChordActive`
  * `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_StickyModifierSelfHeal_RecoversWhenKeyUpMissed`
  * `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: KeyboardHook_AltGrAndGlobalHotkeys_BehaveCorrectly`

### Idle Loop Zero Wakeup Invariant
Never gate `canSleep` on `_rollingBuffer.Count == 0`; sleep immediately on idle and prune on next wakeup.
* **Strict Rule:** **NEVER** force `RunCalcLoopAsync` to stay awake for 310 seconds after typing stops.
* **Why This Trap Exists:** Polling 2,000+ ticks while idle wastes CPU/battery and triggers pointless WPF UI dispatches.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ProcessTick`
  * `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.DrainPendingKeysLocked`

### Config Corrupt Backup Before Reset
Never overwrite `config.json` on transient `IOException`; back up corrupt JSON before resetting defaults.
* **Strict Rule:** **NEVER** call `Save()` inside `SettingsService.Load()` when an `IOException`/`UnauthorizedAccessException` occurs, and always call `BackupCorruptConfig` on parse failure.
* **Why This Trap Exists:** Antivirus or backup locks cause temporary read errors that previously wiped user settings permanently.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.Load`
  * `src/WPMOverlay/Services/SettingsService.cs :: SettingsService.BackupCorruptConfig`
  * `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: SettingsService_CorruptJsonCreatesBackup_AndLockedFileIsNotOverwritten`

### WCAG Contrast Solver And Tokenized Controls
Always route theme colors through `ThemeManager.ComputeTokens` (`>= 4.5:1`) and keep control styles tokenized in `SharedStyles.xaml`.
* **Strict Rule:** **NEVER** replace `ComputeTokens` gamma luminance math with raw byte sums or reintroduce untemplated Aero2 buttons/menus/check boxes.
* **Why This Trap Exists:** Five theme presets and stock hover/disabled Aero2 controls previously failed `4.5:1` contrast.
* **Protected Code Anchors:**
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ComputeTokens`
  * `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.EnsureContrast`
  * `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicFocusVisual`
  * `tests/WPMOverlay.Tests/AuditRegressionTests.cs :: ThemeManager_AllNinePresets_MeetWcagAaContrast`
