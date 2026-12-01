# overtune

Windows PC tool: diagnostics (errors, crashes and anomalies Windows recorded), live monitor, performance/gaming/privacy
tweaks, preinstalled app removal, disk and SSD health (S.M.A.R.T.), speed test, firmware, optimization, space map and
cleanup with a local AI (Ollama). Avalonia app and CLI over the same Core.
Scope: diagnosing the PC (read only), making it faster with reversible changes, disks and SSDs.

## Commands
- Open the app: `run.cmd` (builds into `build-temp\run`; closes the running copy only if the build succeeds; copies to
  `artifacts\app`)
- Build: `dotnet build Overtune.slnx`
- Tests: `dotnet test tests/Overtune.Tests` (includes headless renders in both languages; images in
  `tests/Overtune.Tests/bin/Debug/net10.0-windows/screenshots`)
- Lint: warnings are errors; `dotnet format Overtune.slnx --verify-no-changes` (CI runs it)
- CLI: `dotnet run --project src/Overtune.Cli -- scan [--no-ai] [--details]`, `-- apply --dry-run`,
  `-- health [--no-install|--check]`, `-- optimize --dry-run`, `-- speed --letter C`, `-- space [folder]`,
  `-- diagnose [--days 30] [--no-ai]`, `-- tweaks [--on ids|--off ids|--preset X|--undo-all]`, `-- monitor [--minutes N] [--history]`,
  `-- apps [--remove ids|--suggested]`, `-- updates [--update ids|--all]`, `--lang pt-BR`
- Portable (USB) folder: `tools\make-portable.cmd -OllamaVersion latest|vX.Y.Z [-AmdGpu] [-Model name]` or
  `-OllamaFrom <folder>` (smartctl from the local smartmontools or `-SmartctlFrom`) into `artifacts\portable\Overtune`
- Release: bump `<Version>` in `Directory.Build.props`, add the `CHANGELOG.md` section, push tag `v<version>`
  (`.github/workflows/release.yml` builds the zip and the GitHub release)

## Architecture and conventions
- Docs: `README.md`, `docs/user-guide.md`, `docs/cli.md`, `docs/development.md` (architecture, safety, translations).
  `README.pt-BR.md` and `docs/user-guide.pt-BR.md` are Portuguese copies; keep them in step with the English ones.
- Code, comments and docs are always English. Every text a person sees goes through `L.T`/`L.F` (C#) or `{l:T '...'}`
  (XAML) with an entry in `src/Overtune.Core/Localization/pt-BR/*.json`; `LocalizationTests` enforce it.
- `src/Overtune.Core`: scanners (`Scanning/`), `Safety`, `FileOps`, `Executor`, `Journal`, AI (`Ai/`), disks (`Disks/`),
  diagnostics (`Diagnostics/`), tweaks (`Tweaks/`), apps (`Apps/`), monitor (`Monitoring/`), updates (`Updates/`).
  Never references UI.
- `src/Overtune.Desktop`: Avalonia 12, CommunityToolkit.Mvvm, compiled bindings. `Views/Styles.axaml` and
  `AppStyles.axaml` come from ai-engine-tools (shared look); app-specific styles only in `CleanerStyles.axaml`, which
  also overrides the color tokens with the brand (asphalt black, white, racing red; `LinkBrush` is the red for small
  text) and holds the `BrandMark` drawing used by the sidebar and the window icon. The exe icon and `docs/images/logo.png`
  come from `python tools/make-icon.py` (same drawing).
- Sidebar (`MainViewModel.Nav`): Dashboard (start page; `DashboardViewModel` only reads the other view models),
  Diagnostics, Monitor, Disks, Tweaks, Updates, Remove apps, Settings. Disks is a
  section whose pages are tabs (`DiskTabs`: Health, Cleanup, Results, Optimize, Space, History); `SelectedSection` is the
  sidebar item, `SelectedNav` the page, and the section reopens its last tab.
  Diagnostics/Disks/Optimize/Tweaks/Updates/Apps/Space/Monitor have their own view models and load on first visit
  (Monitor, Tweaks, Updates and Apps start with the app: spikes are recorded on any page and the Dashboard needs them).
- One window at a time: mutex `Local\Overtune.Desktop` (`SingleInstance`). "Reopen as administrator" and the
  `AlwaysAdmin` setting start an elevated copy with `--elevated`, which waits up to 30 s for the previous window to close
  and never asks to elevate again.
- Portable mode (`Portable.cs`, `Ai/BundledOllama.cs`): `portable.txt` next to the exe puts `AppPaths` in `<exe>\data`
  (`AppPaths.Resolve`, no legacy migration), skips the `\Overtune\Disk health` task (`HealthWatch(portable)`) and the
  `AlwaysAdmin` relaunch, and `OllamaSetup(portable: PortableAi)` never installs or opens an installed Ollama. The
  bundled `<exe>\ollama\ollama.exe serve` runs inside a kill-on-close Job object on a free port with
  `OLLAMA_MODELS`, `OLLAMA_HOST` and the profile folders (`BundledOllama.ProfileVariables`) pointing at the stick;
  every Ollama address goes through `PortableAi.UrlFor`. `DiskService(portable)` uses `<exe>\smartctl\smartctl.exe`
  and never installs smartmontools.
- `legacy-python/`: the old Python version, local reference only (not in git).
- Named PC Cleaner until 2.0.0 (repo `pc-cleaner`) and DriveMedic in 2.x (repo `drivemedic`, CLI `dmedic`). Data
  lives in `%LOCALAPPDATA%\Overtune`; `AppPaths.ForUser` moves `%LOCALAPPDATA%\DriveMedic` (or the older `PCCleaner`)
  there on first start, and `HealthWatch.MoveLegacyTaskAsync` moves the `\DriveMedic\` scheduled task.
- Tests use `KnownFolders.Sandbox` and a temporary `AppPaths`; they never touch the real profile.

## Business rules and constraints
- Nothing is deleted without confirmation. Regenerable caches are deleted outright; personal files follow the chosen mode
  (Delete, Recycle Bin, Quarantine with undo).
- `Safety` blocks Windows, Program Files, profile roots and anything inside `.git`; the executor checks again before
  each item. `%TEMP%` is a protected root that may be emptied (`Safety.ReasonUnsafeToEmpty`).
- Duplicates and installers skip managed folders (git repositories, browser profiles). Only obvious duplicate copies come
  checked; big files are never checked, not even by the AI.
- The AI sees only names, sizes and dates (and the issue list for the diagnostics summary) and runs locally.
  `Ai/OllamaSetup` installs, starts and downloads a model on its own (app on start, CLI before scan); a scan only starts what exists and never downloads. The website installer
  runs only with a valid `CN=Ollama Inc.` signature. The AI answers in the interface language.
- Health: smartctl installed through winget when missing and running as administrator; otherwise only what Windows
  reports, with a note. Limits in `HealthAssessor` (life >= 90% attention, 100% still attention; spare; reallocated and
  pending sectors; SSD 70/80 °C, HDD 50/60 °C).
- Health alert: scheduled task `\Overtune\Disk health` runs `Overtune.exe --check-health` daily; state in
  `%LOCALAPPDATA%\Overtune\disk-health.json`.
- Firmware only through the manufacturer's app (`VendorTools`: winget or website). The app never writes firmware.
- Optimize uses only Windows tools (`defrag /O`, `fsutil`, `schtasks`, `Repair-Volume`, `compact`, `vssadmin`); all need
  administrator rights.
- Diagnostics is read only: `Get-WinEvent -FilterXPath` with provider + event id pairs (a FilterHashtable query fails
  on an unknown provider), reading only event data, never the localized message; devices from `Win32_PnPEntity`
  (codes 22 and 45 are not faults); battery from `root\wmi`. Rules and thresholds live in `IssueRules`.
- Tweaks (`Tweaks/TweakCatalog`): only documented, reversible Windows settings (registry values, the power plan and
  the start type of non-essential services, which are `MustExist` so a missing service is never created); never
  timer/BCD hacks, processor mitigations, Defender or Windows Update. A tweak with a real cost is `Careful` and says so.
  Before a change, the previous
  values go to `%LOCALAPPDATA%\Overtune\tweaks.json` (first backup kept); undo restores them, or the Windows default
  when the app did not apply it; a missing value counts as the default. A failed write rolls back. As administrator a
  restore point comes first. Presets never include `Careful` tweaks, nor `AvoidOnBattery` ones on a laptop.
- Apps (`Apps/`): only packages matching the allow list in `AppCatalog` (essential apps such as the Store, App
  Installer and Windows Security are never there); names validated before they reach PowerShell. Removed per user, and
  as administrator also deprovisioned. Journal `%LOCALAPPDATA%\Overtune\removed-apps.json`, Store link to get it back.
- Updates (`Updates/`): `winget list --upgrade-available` read by the column positions of its header, so any Windows
  language works; winget itself leaves pinned packages out. Each update runs silently for the exact id and source, both
  validated before they reach winget; App Installer goes last. Windows and drivers only through Windows Update.
  Release notes (`ReleaseNotesSource`) come from the public winget-pkgs manifests on GitHub (only id and new version
  are requested, winget source only, 10 s timeout, any failure means no notes); notes links open only if https.
- Monitor (`Monitoring/`): Win32 APIs (GetSystemTimes, GlobalMemoryStatusEx, per-process times and I/O with limited
  query rights) and the PDH counter by its English name, so nothing depends on the Windows language. A spike is >= 90%
  that stays >= 75% for 15 s or more (`SpikeDetector`); log in `%LOCALAPPDATA%\Overtune\spikes.jsonl`, newest 1,000
  kept. Local only, nothing is sent.
- Read Windows tool output language-independently (numbers, JSON, Win32 APIs, our own markers via `PowerShell.Lines`).

<!-- BEGIN:ai-engine-tools -->
## AI Engine Tools
Hub (stable). Perfis: minimal, dotnet, python, desktop, infra. Stack: csharp, python, dotnet-desktop.
Núcleo no CLAUDE.md do usuário; regras por caminho em `.claude/rules/ai-engine/` (carregam só ao tocar arquivo compatível).
Pendências: `aet pending add`. Checkpoint de tarefa longa: `.claude/session/checkpoint.md`.
Regra de negócio, decisão e comando deste projeto ficam fora deste bloco.
<!-- END:ai-engine-tools -->
