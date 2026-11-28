# Architectural Decisions & Pivots (`DECISIONS_AND_TRAPS.md`)
> **1-Line Summary:** Records why the app is built this way, which alternatives failed, and links to protected invariants in `docs/modules/engineering-traps.md`.

## 1. Architectural Decisions & Pivot History

### [DECISION: WPF-HUD-With-WinForms-Tray] | Aliases: NotifyIcon, system tray, UseWindowsForms, TrayIconService
> **1-Line Summary:** Kept WPF for the overlay and isolated WinForms `NotifyIcon` cleanly inside `TrayIconService`.
* **Decision Maker:** `[DECIDED BY: AGENT - Approved by Human]`
* **Options Considered:** Third-party WPF tray packages (`Hardcodet`/`H.NotifyIcon`) vs built-in WinForms `NotifyIcon`. Chose WinForms `NotifyIcon` inside `TrayIconService` with zero extra NuGet packages.
* **Links:** `[FEATURE: System-Tray-Control]`, `[TRAP: WPF-WinForms-Type-Collisions]`
* **Code Anchors:** `src/WPMOverlay/WPMOverlay.csproj :: UseWindowsForms`, `src/WPMOverlay/Services/TrayIconService.cs :: TrayIconService.Initialize`

### [DECISION: Local-First-SQLite-Persistence] | Aliases: privacy, offline, database, typing_history.db
> **1-Line Summary:** Stores all history locally in SQLite WAL with patched `SQLitePCLRaw 2.1.13` instead of cloud APIs.
* **Decision Maker:** `[DECIDED BY: HUMAN]`
* **Options Considered:** Cloud dashboard vs local SQLite. Chose `%APPDATA%\WPMOverlay\typing_history.db` (WAL mode, indexed `started_at`, patched `SQLitePCLRaw.bundle_e_sqlite3 2.1.13` clearing `GHSA-2m69-gcr7-jv3q`).
* **Links:** `[FEATURE: SQLite-History-Persistence]`, `[TRAP: SQLite-WAL-Sidecar-Files]`
* **Code Anchors:** `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.InitializeDatabase`, `src/WPMOverlay/WPMOverlay.csproj :: PackageReference`

### [DECISION: Net-WPM-With-Error-Penalty] | Aliases: accuracy, backspace penalty, honest speed
> **1-Line Summary:** Counts net correct characters rather than raw keystrokes so fast sloppy typing cannot beat careful typing.
* **Decision Maker:** `[DECIDED BY: HUMAN]`
* **Options Considered:** Gross WPM (`chars / 5 / minutes`) vs Net WPM deducting backspaces + configurable penalty (`0.5x–2.0x`).
* **Links:** `[FEATURE: Net-WPM-Accuracy-Penalty]`, `[SUBSYSTEM: Typing-Engine-And-Windows]`
* **Code Anchors:** `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ComputeNetWpm`, `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.FinalizeSessionLocked`

### [DECISION: Dynamic-Resource-Theme-Tokens] | Aliases: ThemeManager, contrast inversion, light mode, WCAG AA
> **1-Line Summary:** Replaced hardcoded XAML colors with WCAG AA (`4.5:1`) computed `DynamicResource` brushes across all windows.
* **Decision Maker:** `[DECIDED BY: AGENT - Approved by Human]`
* **Options Considered:** Per-window hardcoded colors vs luminance-aware tokens computed by `ThemeManager.ComputeTokens`.
* **Links:** `[FEATURE: Adaptive-Theme-Presets]`, `[TRAP: WCAG-Contrast-Solver-And-Tokenized-Controls]`
* **Code Anchors:** `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ComputeTokens`, `src/WPMOverlay/App.xaml :: AppBackgroundBrush`

### [DECISION: Shared-Styles-Pack-Uri-Merging] | Aliases: SharedStyles, ResourceDictionary, standalone testability
> **1-Line Summary:** Places shared tokenized WPF control templates in `Styles/SharedStyles.xaml` merged via assembly-qualified pack URI.
* **Decision Maker:** `[DECIDED BY: AGENT - Approved by Human]`
* **Options Considered:** Duplicating styles across windows vs placing styles only in `App.xaml` (breaks standalone unit tests) vs merging `SharedStyles.xaml` in both `App.xaml` and windows.
* **Links:** `[FEATURE: Adaptive-Theme-Presets]`, `[TRAP: Assembly-Qualified-Pack-URIs]`, `[TRAP: ComboBox-Popup-Tokenization]`
* **Code Anchors:** `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxStyle`, `src/WPMOverlay/Views/SettingsWindow.xaml :: SharedStyles`

### [DECISION: Burst-Stitched-Five-Minute-WPM] | Aliases: 5m sustained, active time, pause handling
> **1-Line Summary:** Calculates five-minute pace from active typing bursts (`<= 3.5s` gaps) rather than wall-clock time.
* **Decision Maker:** `[DECIDED BY: HUMAN]`
* **Links:** `[FEATURE: Five-Minute-Sustained-WPM]`
* **Code Anchors:** `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.CalculateSustained5mWpmLocked`

### [DECISION: Source-Only-Repo-With-Tag-Releases] | Aliases: GitHub release, portable exe, repository hygiene
> **1-Line Summary:** Keeps compiled binaries out of git and publishes executables solely through tag-triggered GitHub Releases.
* **Decision Maker:** `[DECIDED BY: HUMAN]`
* **Links:** `[FEATURE: Portable-Single-File-Executable]`
* **Code Anchors:** `.github/workflows/release.yml :: publish-portable`

### [DECISION: Framework-Dependent-And-Portable-Releases] | Aliases: framework-dependent, lightweight exe, release assets
> **1-Line Summary:** Publishes both the all-in-one self-contained `Portable.exe` and a lightweight `FrameworkDependent.exe` on `v*` tags.
* **Decision Maker:** `[DECIDED BY: HUMAN]`
* **Options Considered:** Rewriting the app in bare WinForms like `LiveWPM.exe` vs keeping WPF + adding a tiny framework-dependent single-file asset alongside the portable release.
* **Links:** `[FEATURE: Portable-Single-File-Executable]`
* **Code Anchors:** `.github/workflows/release.yml :: publish-portable`

---

## 2. Do-Not-Touch Engineering Landmines (`Traps`)

> **1-Line Summary:** All twelve protected engineering trap invariants live in [engineering-traps.md](modules/engineering-traps.md) to keep file sizes lean and search-first.

* `[TRAP: SettingsWindow-Initialization-Order]` — Construct `_tempSettings` before `InitializeComponent()`.
* `[TRAP: Assembly-Qualified-Pack-URIs]` — Always use `/WPMOverlay;component/` pack URIs.
* `[TRAP: WPF-WinForms-Type-Collisions]` — Keep explicit `Wpf*` and `Forms` aliases.
* `[TRAP: ComboBox-Popup-Tokenization]` — Always apply `DynamicComboBoxStyle`.
* `[TRAP: Auto-Hide-Grace-Timer]` — Route all auto-hides through `_autoHideGraceTimer`.
* `[TRAP: Anti-Spam-Filter-Thresholds]` — Never weaken anti-spam floors without regression tests.
* `[TRAP: SQLite-WAL-Sidecar-Files]` — Account for `-wal`/`-shm` or use `BackupDatabase`.
* `[TRAP: Low-Level-Hook-Must-Never-Block]` — Keep `HookCallback` O(1) and always call `CallNextHookEx`.
* `[TRAP: Sticky-Modifier-UIPI-SelfHeal]` — Preserve `HealStaleModifiers` and `AltGr` exclusions.
* `[TRAP: Idle-Loop-Zero-Wakeup-Invariant]` — Keep `canSleep` independent of `_rollingBuffer.Count`.
* `[TRAP: Config-Corrupt-Backup-Before-Reset]` — Never overwrite `config.json` on `IOException`; back up corrupt JSON.
* `[TRAP: WCAG-Contrast-Solver-And-Tokenized-Controls]` — Keep `4.5:1` contrast solver and `SharedStyles.xaml` templates.
