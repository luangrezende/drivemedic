# <img src="docs/images/logo.png" alt="" width="40" align="top"> Overtune

[Português](README.pt-BR.md)

A Windows tool that finds what is wrong with a PC, makes it faster and looks after its disks: a diagnosis of the
errors, crashes and anomalies Windows recorded, a live monitor that records the spikes that slow the PC down, about 50
performance, gaming and privacy tweaks, removal of preinstalled apps, disk health (S.M.A.R.T.), speed, firmware,
optimization, a space map and cleanup reviewed by a local AI. Every change can be undone, and nothing is deleted until
you confirm it. Formerly PC Cleaner.

<p align="center">
  <a href="https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip"><img src="https://img.shields.io/badge/Download_for_Windows-C8102E?style=for-the-badge&logo=windows&logoColor=white" alt="Download for Windows" height="48"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/luangrezende/overtune?style=for-the-badge&label=version&color=1f1f1f" alt="Latest version" height="48"></a>
</p>

![Overtune: the dashboard, diagnostics, the monitor, disk health, a speed test, a cleanup scan reviewed by the local AI, the space map, optimization, Windows tweaks and app removal](docs/images/demo.gif)

## Download

**[Download Overtune for Windows](https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip)** (`Overtune-win-x64.zip`, always the latest version; older ones are on
the [releases page](../../releases)). Unzip it anywhere and run `Overtune.exe`. The zip also has `otune.exe`, the
command-line version.

- Windows 10 or 11, 64-bit. The .NET runtime is included; nothing else to install.
- Run as administrator for the full picture. Without it, the app still works but shows only what Windows reports about
  disk health, and the system cleanups and optimizations stay disabled. The sidebar has a "Reopen as administrator"
  button, and Settings can open the app as administrator every time.
- The interface is in English and Brazilian Portuguese (Settings > Language). It starts in your Windows language.

## What it does

| Page | What you get |
|---|---|
| Dashboard | The start page: processor, memory and disk now, then one row per area with its state (issues found, disk health, space to free, tweaks on, updates, apps to remove), the most urgent first. Click a row to open the page. |
| Diagnostics | What Windows recorded in the last 30 days, read for you: blue screens with their stop codes, unexpected shutdowns, graphics driver resets, hardware errors, disk and file system errors, programs and services that keep crashing, low memory and the program behind it, devices that do not work, battery wear, a nearly full system disk and weeks without a restart. Each issue says what to do and opens the right Windows tool or page. The local AI writes a short summary. Read only: nothing on the PC changes. |
| Monitor | Processor, memory and the busiest disk right now, with the last minute as a line, and the programs using them (sort by processor, memory or disk). When one of them stays above 90% for 15 seconds or more, the spike is recorded with the program behind it, for as long as Overtune is open. Everything stays on the PC. |
| Disks | Everything about the disks, in tabs at the top of the page: |
| &nbsp;&nbsp;Health | Health of each disk: temperature, life left with an estimate in years, power-on hours, data written, errors and bad sectors. Free space per volume. A speed test (sequential and random 4K, read and write). A button that opens, or installs, the manufacturer's firmware app. An optional daily alert that shows a Windows notification when a disk gets worse. |
| &nbsp;&nbsp;Cleanup | Scans for what can go and shows how much you can free. One click cleans what is checked, after a confirmation. |
| &nbsp;&nbsp;Results | Everything the scan found, by category, item by item. Each item says why it is there and whether it can go. |
| &nbsp;&nbsp;Optimize | TRIM on SSDs and defragmentation on HDDs through the Windows optimizer, turns on TRIM and automatic optimization if they are off, checks and fixes file system errors, compresses Windows (Compact OS) and caps the space used by restore points. |
| &nbsp;&nbsp;Space | What takes the most space, folder by folder. Click to go in, go back, switch disks, open in Explorer. |
| &nbsp;&nbsp;History | What was cleaned. Quarantined and moved files can be restored. |
| Tweaks | About 50 Windows settings for performance, games and privacy, one switch each. Games: Game Mode, the High performance and Ultimate Performance power plans, more processor time for games, no network or power throttling, the app in front first, no mouse acceleration, no background game recording, GPU scheduling, fullscreen optimizations and memory integrity off. Speed: startup apps without the delay, faster menus and key repeat, no animations or transparency, Edge and Store apps not running in the background. Privacy and Windows: no advertising ID, telemetry, activity history, typing and speech collection, Bing in Start, Copilot, Recall, Widgets, tips, ads or apps installed on their own. Background services you may not need (telemetry, maps, SysMain, search indexing, Xbox, printing). Presets (Recommended, Gaming, Privacy) turn on a group at once. Tweaks with a trade-off say so and are never part of a preset. Everything can be undone: the app saves the previous values and creates a restore point first. |
| Updates | The programs with a newer version in winget, all checked, each with a short summary of what changed: update one or all at once. Programs you pinned in winget are left out. Windows and driver updates open Windows Update. |
| Remove apps | The apps that came with Windows or the PC and that most people never use (News, Weather, Solitaire, Clipchamp, Copilot, Candy Crush and other promotions), already checked, and the ones some people use (Xbox, Phone Link, Teams) for you to decide. As administrator they are also removed from Windows itself, so updates do not bring them back. Each one can be installed again from the Microsoft Store. |

![Dashboard](docs/images/dashboard.png)

![Diagnostics](docs/images/diagnostics.png)

| Cleanup | Optimize | Space |
|---|---|---|
| ![Cleanup](docs/images/cleanup.png) | ![Optimize](docs/images/optimize.png) | ![Space](docs/images/space.png) |

![Monitor](docs/images/monitor.png)

| Tweaks | Updates | Remove apps |
|---|---|---|
| ![Tweaks](docs/images/tweaks.png) | ![Updates](docs/images/updates.png) | ![Remove apps](docs/images/apps.png) |

### What the cleanup finds

| Category | Examples | Checked by default? |
|---|---|---|
| Windows temp files | Temporary files, Windows Update leftovers, error reports, game shader caches | Yes (some need administrator) |
| Browser and app cache | Chrome, Edge, Firefox, Spotify, Teams, Discord and other apps | Yes (cache only; passwords, history and logins stay) |
| Recycle Bin and Windows | Emptying the Recycle Bin, cleaning up after Windows updates, the hibernation file | The Recycle Bin |
| Old installers | Setup files and disk images in Downloads and on the Desktop that were already used | The old ones |
| Duplicate files | Identical copies (checked byte by byte) | Only obvious copies: "(1)", "- Copy", downloaded again |
| Big files | Your largest personal files, so you can decide | Never |
| Organize Downloads | Sorts Downloads into subfolders by type | Optional; moves instead of deleting |

If you write code, Overtune also finds caches of programming tools, build folders in projects you have not touched in
a month, and Docker and WSL disks. These show up only when they exist on the PC; see the
[user guide](docs/user-guide.md#disks-cleanup-and-results).

## Safety

- Scanning never deletes anything.
- Windows, Program Files, the root folders of your profile, browser profiles and code repositories are protected, and
  every item is checked again right before it is touched.
- Caches that programs rebuild are deleted outright (the Recycle Bin would not free any space). Your own files go where
  you choose: Delete, Recycle Bin or Quarantine, which you can undo from History.
- Firmware is only ever updated by the manufacturer's own app. Overtune never writes firmware.
- Tweaks only change settings that can be put back: the previous values are saved and, as administrator, a restore
  point comes first. Processor security mitigations, Defender and Windows Update are never touched.
- Remove apps only offers apps from a fixed list; the Store, App Installer, Photos, Calculator, Notepad, Terminal and
  Windows Security never show up.
- Updates install only what winget lists, for the exact package and source, silently. App Installer, which carries
  winget, goes last.
- Every action is logged in `%LOCALAPPDATA%\Overtune\journal.jsonl`.

## Local AI

A local model (through [Ollama](https://ollama.com)) reviews old installers and big files and writes the summaries on
the Diagnostics and Cleanup pages. It sees only file names, sizes and dates and the list of issues, and nothing leaves
the PC. It sets itself up: on first
start the app installs Ollama if it is missing (winget, or the official installer only when its digital signature is
valid), starts the server and downloads a model sized for the PC. You can turn it off in Settings.

## Portable (USB) mode

A technician can run Overtune, local AI included, from a USB stick on a customer's PC without installing anything:
`tools\make-portable.cmd` builds the folder (self-contained apps, a `portable.txt` marker, a bundled Ollama and the disk health reader `smartctl`). See
[Portable (USB) mode](docs/user-guide.md#portable-usb-mode).

## Command line

```
otune diagnose                errors, crashes and anomalies Windows recorded
otune monitor                 watch processor, memory and disk and record spikes
otune scan                    scan and save a plan (deletes nothing)
otune apply --dry-run         show what the plan would do
otune apply                   clean what is checked in the plan
otune health                  health of each disk
otune speed --letter C        speed test
otune optimize --dry-run      show what would be optimized
otune space D:\               what takes the most space in a folder
otune tweaks --preset gaming  turn on the gaming tweaks (without options, lists them)
otune updates --all           update every program with a newer version (without options, lists them)
otune apps --suggested        remove the preinstalled apps you usually do not need
otune help                    everything else
```

Full reference: [docs/cli.md](docs/cli.md).

## Documentation

- [User guide](docs/user-guide.md) ([Português](docs/user-guide.pt-BR.md)): every page, the health limits, the alert,
  the AI and where data is kept.
- [Command line](docs/cli.md): all commands and options.
- [Development](docs/development.md): building, testing, architecture, translations and releases.

## Build from source

```
dotnet test tests/Overtune.Tests
run.cmd
```

`run.cmd` builds the app and the CLI and opens the app; if the build fails, the copy that is already open stays open.
Requires the .NET 10 SDK on Windows. See [docs/development.md](docs/development.md).

## License

[MIT](LICENSE)
