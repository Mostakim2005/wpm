# Project Operating Instructions (`AGENTS.md`)
> Inherits universal operating rules, tool routing, security boundaries, and delivery workflow from global `AGENTS.md`. Do not duplicate those rules here.

## 1. Run & Recover
- **Run app:** `dotnet run --project src/WPMOverlay/WPMOverlay.csproj`
- **Build Release:** `dotnet build WPMOverlay.sln -c Release --no-restore`
- **Run tests:** `dotnet test WPMOverlay.sln -c Release --no-build`
- **Smoke check:** `python scripts/validate-repo.py` and `dotnet test WPMOverlay.sln -c Release`

## 2. Repository Identity & Stack
- **Project Name:** WPM Overlay
- **Verification Mode:** `GitHub-First (Remote Configured)` — `https://github.com/Mostakim2005/wpm.git`
- **Runtime / Stack:** C# / .NET 8 (`net8.0-windows`, `PerMonitorV2`), WPF + WinForms (`NotifyIcon` / `ColorDialog` only).
- **Target OS / Build Output:** Windows 10/11 x64; tag releases publish `WPMOverlay-v*-Portable.exe` (self-contained single-file) and `WPMOverlay-v*-FrameworkDependent.exe`.
- **Shared Libraries & Local Ports:** None.

## 3. Verification & Build Commands
*(Mirrored in `.github/workflows/ci.yml` on `windows-latest`.)*
- **Restore:** `dotnet restore WPMOverlay.sln`
- **Build & Typecheck:** `dotnet build WPMOverlay.sln -c Release --no-restore` (`<Nullable>enable</Nullable>`)
- **Unit Tests:** `dotnet test WPMOverlay.sln -c Release --no-build` (xUnit suite in `tests/WPMOverlay.Tests/`)
- **Security Scan:** `dotnet list WPMOverlay.sln package --vulnerable --include-transitive`
- **Portable Exe Publish:** `dotnet publish src/WPMOverlay/WPMOverlay.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o artifacts/publish`
- **Structure & Doc Parity:** `python scripts/validate-repo.py`.

## 4. Repository Layout
- `.github/workflows/` — `ci.yml` (restore, NuGet CVE scan, build, xUnit tests, `validate-repo.py`) and `release.yml` (tag-triggered `.exe` releases + `SHA256SUMS.txt`).
- `src/WPMOverlay/` — C# .NET 8 WPF application (`Models/`, `Services/`, `Styles/SharedStyles.xaml`, `Views/`).
- `tests/WPMOverlay.Tests/` — xUnit regression suite (`TypingEngineTests.cs`, `AuditRegressionTests.cs`).
- `scripts/` — `validate-repo.py`, `report-ci-failure.py`.
- `docs/` — Plain Markdown documentation (`PRODUCT.md`, `ARCHITECTURE.md`, `DECISIONS_AND_TRAPS.md`, `modules/engineering-traps.md`).
- `preview/` — `visual-guide.html` (HTML previews never live inside `docs/`).

## 5. Critical Trap Warnings
*(Full rationale and code anchors live in `docs/DECISIONS_AND_TRAPS.md` and `docs/modules/engineering-traps.md`.)*
- **SettingsWindow Initialization Order:** Construct `_tempSettings` before `InitializeComponent()`, keeping `_isInitializing` guards.
- **WCAG Contrast Solver & Tokenized Controls:** Use `DynamicResource` brushes from `ThemeManager.ComputeTokens` and `Styles/SharedStyles.xaml`; never hardcode colors.
- **Low-Level Hook Must Never Block:** Keep `KeyboardHook.HookCallback` O(1), non-blocking, and always call `CallNextHookEx`.
- **Sticky Modifier UIPI Self-Heal:** Preserve `HealStaleModifiers` and `AltGr` (`LCtrl+RAlt`) exclusions.
- **Idle Loop Zero Wakeup Invariant:** Keep the `TypingEngine` calc loop sleeping immediately when idle.
- **Config Corrupt Backup Before Reset:** Never overwrite `config.json` on `IOException`; back up corrupt JSON before reset.
- **Assembly-Qualified Pack URIs:** Always use `pack://application:,,,/WPMOverlay;component/...` pack URIs.
- **WPF WinForms Type Collisions:** Keep explicit `Wpf*` and `Forms` type aliases.
- **ComboBox Popup Tokenization:** Always apply `DynamicComboBoxStyle` from `Styles/SharedStyles.xaml`.
- **Auto-Hide Grace Timer:** Route all auto-hides through `_autoHideGraceTimer` and guard `_isContextMenuOpen`.
- **Anti-Spam Filter Thresholds:** Do not loosen anti-spam thresholds without regression tests.
- **SQLite WAL Sidecar Files:** Account for `-wal`/`-shm` sidecars and use `DatabaseService.BackupDatabase`.
