# Architectural Decisions & Pivots (`DECISIONS_AND_TRAPS.md`)
> Records why the app is built this way, which alternatives failed, and links to protected invariants in `docs/modules/engineering-traps.md`.

## 1. Architectural Decisions & Pivot History

### WPF HUD With WinForms Tray
Kept WPF for the overlay and isolated WinForms `NotifyIcon` cleanly inside `TrayIconService`.
* **Decision Maker:** Agent - Approved By Human
* **Options Considered:** Third-party WPF tray packages (`Hardcodet`/`H.NotifyIcon`) vs built-in WinForms `NotifyIcon`. Chose WinForms `NotifyIcon` inside `TrayIconService` with zero extra NuGet packages.
* **Code Anchors:** `src/WPMOverlay/WPMOverlay.csproj :: UseWindowsForms`, `src/WPMOverlay/Services/TrayIconService.cs :: TrayIconService.Initialize`

### Local First SQLite Persistence
Stores all history locally in SQLite WAL with patched `SQLitePCLRaw 2.1.13` instead of cloud APIs.
* **Decision Maker:** Human
* **Options Considered:** Cloud dashboard vs local SQLite. Chose `%APPDATA%\WPMOverlay\typing_history.db` (WAL mode, indexed `started_at`, patched `SQLitePCLRaw.bundle_e_sqlite3 2.1.13` clearing `GHSA-2m69-gcr7-jv3q`).
* **Code Anchors:** `src/WPMOverlay/Services/DatabaseService.cs :: DatabaseService.InitializeDatabase`, `src/WPMOverlay/WPMOverlay.csproj :: PackageReference`

### Net WPM With Error Penalty
Counts net correct characters rather than raw keystrokes so fast sloppy typing cannot beat careful typing.
* **Decision Maker:** Human
* **Options Considered:** Gross WPM (`chars / 5 / minutes`) vs Net WPM deducting backspaces + configurable penalty (`0.5x–2.0x`).
* **Code Anchors:** `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.ComputeNetWpm`, `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.FinalizeSessionLocked`

### Dynamic Resource Theme Tokens
Replaced hardcoded XAML colors with WCAG AA (`4.5:1`) computed `DynamicResource` brushes across all windows.
* **Decision Maker:** Agent - Approved By Human
* **Options Considered:** Per-window hardcoded colors vs luminance-aware tokens computed by `ThemeManager.ComputeTokens`.
* **Code Anchors:** `src/WPMOverlay/Services/ThemeManager.cs :: ThemeManager.ComputeTokens`, `src/WPMOverlay/App.xaml :: AppBackgroundBrush`

### Shared Styles Pack Uri Merging
Places shared tokenized WPF control templates in `Styles/SharedStyles.xaml` merged via assembly-qualified pack URI.
* **Decision Maker:** Agent - Approved By Human
* **Options Considered:** Duplicating styles across windows vs placing styles only in `App.xaml` (breaks standalone unit tests) vs merging `SharedStyles.xaml` in both `App.xaml` and windows.
* **Code Anchors:** `src/WPMOverlay/Styles/SharedStyles.xaml :: DynamicComboBoxStyle`, `src/WPMOverlay/Views/SettingsWindow.xaml :: SharedStyles`

### Burst Stitched Five Minute WPM
Calculates five-minute pace from active typing bursts (`<= 3.5s` gaps) rather than wall-clock time.
* **Decision Maker:** Human
* **Code Anchors:** `src/WPMOverlay/Services/TypingEngine.cs :: TypingEngine.CalculateSustained5mWpmLocked`

### Source Only Repo With Tag Releases
Keeps compiled binaries out of git and publishes executables solely through tag-triggered GitHub Releases.
* **Decision Maker:** Human
* **Code Anchors:** `.github/workflows/release.yml :: publish-portable`

### Framework Dependent And Portable Releases
Publishes both the all-in-one self-contained `Portable.exe` and a lightweight `FrameworkDependent.exe` on `v*` tags.
* **Decision Maker:** Human
* **Options Considered:** Rewriting the app in bare WinForms like `LiveWPM.exe` vs keeping WPF + adding a tiny framework-dependent single-file asset alongside the portable release.
* **Code Anchors:** `.github/workflows/release.yml :: publish-portable`

---

## 2. Do-Not-Touch Engineering Landmines (`Traps`)

All twelve protected engineering trap invariants live in [engineering-traps.md](modules/engineering-traps.md) to keep file sizes lean and search-first.

* `SettingsWindow Initialization Order` — Construct `_tempSettings` before `InitializeComponent()`.
* `Assembly Qualified Pack URIs` — Always use `/WPMOverlay;component/` pack URIs.
* `WPF WinForms Type Collisions` — Keep explicit `Wpf*` and `Forms` aliases.
* `ComboBox Popup Tokenization` — Always apply `DynamicComboBoxStyle`.
* `Auto Hide Grace Timer` — Route all auto-hides through `_autoHideGraceTimer`.
* `Anti Spam Filter Thresholds` — Never weaken anti-spam floors without regression tests.
* `SQLite WAL Sidecar Files` — Account for `-wal`/`-shm` or use `BackupDatabase`.
* `Low Level Hook Must Never Block` — Keep `HookCallback` O(1) and always call `CallNextHookEx`.
* `Sticky Modifier UIPI SelfHeal` — Preserve `HealStaleModifiers` and `AltGr` exclusions.
* `Idle Loop Zero Wakeup Invariant` — Keep `canSleep` independent of `_rollingBuffer.Count`.
* `Config Corrupt Backup Before Reset` — Never overwrite `config.json` on `IOException`; back up corrupt JSON.
* `WCAG Contrast Solver And Tokenized Controls` — Keep `4.5:1` contrast solver and `SharedStyles.xaml` templates.
