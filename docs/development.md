# Development

## Requirements

- Windows 10 or 11, 64-bit.
- .NET 10 SDK.

## Commands

| Task | Command |
|---|---|
| Build | `dotnet build Overtune.slnx` |
| Test | `dotnet test tests/Overtune.Tests` |
| Format check | `dotnet format Overtune.slnx --verify-no-changes` |
| Open the app | `run.cmd` |
| CLI | `dotnet run --project src/Overtune.Cli -- scan --no-ai --details` |

Portable (USB) folder: `tools\make-portable.cmd -OllamaVersion latest [-AmdGpu] [-Model qwen2.5:3b]` (or a tag such
as `v0.40.19`), or `-OllamaFrom "%LOCALAPPDATA%\Programs\Ollama"` to copy a local install (offline). It publishes the app
and the CLI self-contained as single files, but with the three native graphics libraries left beside them
(`IncludeNativeLibrariesForSelfExtract=false`; bundling them, as the release zip does, would unpack them to `%TEMP%` on
the customer's PC) and their `.pdb` files removed, into `artifacts\portable\Overtune`, adds `portable.txt`, the `ollama` folder and the `smartctl` folder, and prints the sizes.
Each download is checked against the `sha256sum.txt` of that release and the build stops on a mismatch. `-AmdGpu` adds
the ROCm runners (AMD graphics cards); `-Model` pulls the model into `ollama\models`. `smartctl.exe` (and `drivedb.h`)
come from the smartmontools installed on the build PC, or `-SmartctlFrom`; smartmontools is GPL-2, so a stick handed to
others must also offer its source (smartmontools.org). The script warns on a FAT32 target (use exFAT or NTFS) and stops
when the output path is too long for the Ollama files (260 characters). In the code, `PortableLayout` detects the
marker, `AppPaths.Resolve` moves the data folder, `BundledOllama` starts `ollama serve` inside a kill-on-close Job
object with its profile folders on the stick (`ProfileVariables`, mirrored by `Get-ProfileVariables` in the script;
`LOCALAPPDATA` and `APPDATA` are `home\AppData\Local` and `home\AppData\Roaming`, the folders Windows derives from
`USERPROFILE`, so drivers that ask the shell for known folders land in the same place),
`OllamaSetup` gets a `PortableAi` so it never installs, and `DiskService` gets the layout so it uses the bundled
smartctl and never runs winget for it.

Warnings are errors (`TreatWarningsAsErrors`, `AnalysisLevel latest`).

`run.cmd` builds the app and the CLI in Release into `build-temp\run`, and only if that succeeds closes the running app,
copies the build to `artifacts\app` and opens it. The running app locks its DLLs, which is why it builds elsewhere first.

## Layout

```
src/
  Overtune.Core      engine, no UI
    Scanning/         one scanner per cleanup category, plus the shared scan infrastructure
    Disks/            inventory (Windows Storage module), smartctl, HealthAssessor, HealthWatch (alert),
                      SpeedTest, Optimizer, SystemSpace (Compact OS, restore points), SpaceMap, VendorTools
    Diagnostics/      DiagnosticsService (event log, devices, battery, disk health, free space; read only) and
                      IssueRules (turns them into issues with advice)
    Monitoring/       WindowsProbe (Win32 and PDH counters), UsageCalculator, SpikeDetector, SpikeLog
                      (spikes.jsonl) and ResourceMonitor
    Tweaks/           TweakCatalog (the registry, power-plan and service start tweaks), TweakService (apply, undo,
                      journal in tweaks.json, restore point) and WindowsRegistry
    Apps/             AppCatalog (the allow list of preinstalled apps) and AppService (Get-AppxPackage,
                      Remove-AppxPackage, removed-apps.json)
    Updates/          UpdateService (reads winget's table by column position, updates one exact package at a time)
    Ai/               Ollama client, automatic setup and the advisor that reviews findings and summarizes the diagnostics
    Localization/     L (lookup) and the translation catalogs
    Safety, FileOps, Executor, Journal, ScanEngine, Settings, KnownFolders, Models
  Overtune.Desktop   Avalonia 12 app, MVVM with CommunityToolkit.Mvvm and compiled bindings
  Overtune.Cli       otune
tests/
  Overtune.Tests     xUnit, including a headless render of every page
```

The desktop app and the CLI are thin layers over Core. Core never references UI code.

## How cleanup stays safe

- `Safety` decides what may be touched. Windows, Program Files, the root folders of the profile (including their
  localized names), anything inside `.git` and browser profiles are refused. `%TEMP%` is a protected root that may be
  emptied, but every item inside it is checked.
- Scanners only report. `Executor` checks `Safety` again right before each item and records every action in the
  journal, so quarantined and moved items can be undone.
- Regenerable caches are deleted outright; personal files follow the mode the user picked.
- Duplicate and installer scanners skip "managed" folders (git repositories, browser profiles).
- Disk tools only call what ships with Windows (`defrag`, `fsutil`, `Repair-Volume`, `compact`, `vssadmin`,
  `schtasks`, the Storage module) and smartctl. Firmware is left to the manufacturer's app.
- Program updates go through winget only, for the exact package id and source; both are validated before the
  command line is built.
- Output from Windows tools is read in a language-independent way: numbers, JSON from PowerShell, Win32 APIs (for
  example `WofIsExternalFile` for Compact OS) or fixed markers printed by our own scripts. Windows PowerShell may print
  CLIXML progress records that echo the script; use `PowerShell.Lines` or `PowerShell.FirstJsonLine` to read output.

## Tests

- Tests never touch the real profile: `Sandbox` builds a fake folder tree in `%TEMP%` with `KnownFolders.Sandbox`
  and a temporary `AppPaths`, and `FakeRunner` answers external commands.
- `DiskFixtures` holds real (anonymized) output from PowerShell Storage and smartctl.
- `UiRenderTests` opens the real window headless, visits every page in both themes and both languages, and fails on
  any binding error. The images land in `tests/Overtune.Tests/bin/Debug/net10.0-windows/screenshots`.
- `LocalizationTests` keep the code and the catalogs in sync (see below).
- A new test should fail without the code it protects.

## Screenshots and the README GIF

The images in `docs/images` come from the headless render test (`logo.png` and the exe icon
`src/Overtune.Desktop/Assets/overtune.ico` from `python tools/make-icon.py`), and `docs/images/demo.gif` from `tools\record-demo.cmd`.
That script runs `tools/Overtune.Demo`, which opens the real window headless, walks through the pages with the sample
data in `tests/Overtune.Tests/DemoData.cs` and writes 10 frames per second; ffmpeg then encodes the GIF
(`winget install Gyan.FFmpeg`). Nothing from the machine that runs it appears in the images. Run it again after a visible
change.

## Translations

Code, comments and docs are English. Every text a person sees goes through `L`:

- C#: `L.T("Free space")`, or `L.F("{0} free of {1}", free, total)` for formatted text. The argument must be a plain
  string literal on the same line, because the tests read the literals from the source.
- XAML: `Text="{l:T 'Free space'}"` with `xmlns:l="using:Overtune.Desktop.Localization"`. No apostrophes and no
  backslashes inside the quotes (the markup parser treats `\` as an escape).

English text is the key. Translations live in `src/Overtune.Core/Localization/<language>/*.json`, a flat
`{ "English": "translation" }` object per area (`core`, `core-disks`, `desktop`, `cli`), embedded into Core.

`LocalizationTests` fail when a text has no Portuguese entry, an entry is no longer used, placeholders differ between
the key and the translation, two files translate the same text differently, a call is not a plain literal, or accented
Portuguese letters appear outside the catalogs. Portuguese data that the code must recognize (for example localized
Windows folder names) is written with `\u` escapes.

To add a language: add it to `L.Languages`, create `Localization/<code>/` with the same files, and extend the tests that
check Portuguese coverage to the new language.

Changing the language in Settings saves it and rebuilds the main window, because XAML text is resolved when a view
loads. The CLI takes `--lang`.

## Releases

1. Update `<Version>` in `Directory.Build.props` and add a section for it to `CHANGELOG.md`.
2. Commit, then push a tag `v<version>`.
3. `.github/workflows/release.yml` tests, publishes `Overtune.exe` and `otune.exe` as self-contained single files
   for win-x64, zips them with the license and README, and creates the GitHub release with the changelog section as
   notes. It stops if the tag and `<Version>` differ.

To build the same zip contents locally:

```
dotnet publish src/Overtune.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
dotnet publish src/Overtune.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```
