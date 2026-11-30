# DriveMedic

A Windows tool that finds what is wrong with a PC and looks after its disks: a diagnosis of the errors, crashes and
anomalies Windows recorded, a live monitor that records the spikes that slow the PC down, disk health (S.M.A.R.T.), speed, firmware, optimization, a space map and cleanup reviewed
by a local AI. Nothing is deleted until you confirm it. Formerly PC Cleaner.

![DriveMedic: diagnostics, disk health, a speed test, a cleanup scan reviewed by the local AI, the space map, optimization and Windows tweaks](docs/images/demo.gif)

## Download

Get `DriveMedic-<version>-win-x64.zip` from the [latest release](../../releases/latest), unzip it anywhere and run
`DriveMedic.exe`. The zip also has `dmedic.exe`, the command-line version.

- Windows 10 or 11, 64-bit. The .NET runtime is included; nothing else to install.
- Run as administrator for the full picture. Without it, the app still works but shows only what Windows reports about
  disk health, and the system cleanups and optimizations stay disabled. The sidebar has a "Reopen as administrator"
  button.
- The interface is in English and Brazilian Portuguese (Settings > Language). It starts in your Windows language.

## What it does

| Page | What you get |
|---|---|
| Diagnostics | What Windows recorded in the last 30 days, read for you: blue screens with their stop codes, unexpected shutdowns, graphics driver resets, hardware errors, disk and file system errors, programs and services that keep crashing, low memory and the program behind it, devices that do not work, battery wear, a nearly full system disk and weeks without a restart. Each issue says what to do and opens the right Windows tool or page. The local AI writes a short summary. Read only: nothing on the PC changes. |
| Monitor | Processor, memory and the busiest disk right now, with the last minute as a line, and the programs using them (sort by processor, memory or disk). When one of them stays above 90% for 15 seconds or more, the spike is recorded with the program behind it, for as long as DriveMedic is open. Everything stays on the PC. |
| Disks | Health of each disk: temperature, life left with an estimate in years, power-on hours, data written, errors and bad sectors. Free space per volume. A speed test (sequential and random 4K, read and write). A button that opens, or installs, the manufacturer's firmware app. An optional daily alert that shows a Windows notification when a disk gets worse. |
| Cleanup | Scans for what can go and shows how much you can free. One click cleans what is checked, after a confirmation. |
| Results | Everything the scan found, by category, item by item. Each item says why it is there and whether it can go. |
| Optimize | TRIM on SSDs and defragmentation on HDDs through the Windows optimizer, turns on TRIM and automatic optimization if they are off, checks and fixes file system errors, compresses Windows (Compact OS) and caps the space used by restore points. |
| Tweaks | Windows settings for games, speed and privacy, one switch each: Game Mode, no background game recording, the High performance power plan, no mouse acceleration, startup apps without the delay, faster menus, no advertising ID, Start search without Bing, no tips, ads or apps installed on their own, and more. Presets (Recommended, Gaming, Privacy) turn on a group at once. Only documented settings that can be undone: the app saves the previous values and creates a restore point first. |
| Space | What takes the most space, folder by folder. Click to go in, go back, switch disks, open in Explorer. |
| History | What was cleaned. Quarantined and moved files can be restored. |

![Diagnostics](docs/images/diagnostics.png)

| Cleanup | Optimize | Space |
|---|---|---|
| ![Cleanup](docs/images/cleanup.png) | ![Optimize](docs/images/optimize.png) | ![Space](docs/images/space.png) |

![Monitor](docs/images/monitor.png)

![Tweaks](docs/images/tweaks.png)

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

If you write code, DriveMedic also finds caches of programming tools, build folders in projects you have not touched in
a month, and Docker and WSL disks. These show up only when they exist on the PC; see the
[user guide](docs/user-guide.md#cleanup-and-results).

## Safety

- Scanning never deletes anything.
- Windows, Program Files, the root folders of your profile, browser profiles and code repositories are protected, and
  every item is checked again right before it is touched.
- Caches that programs rebuild are deleted outright (the Recycle Bin would not free any space). Your own files go where
  you choose: Delete, Recycle Bin or Quarantine, which you can undo from History.
- Firmware is only ever updated by the manufacturer's own app. DriveMedic never writes firmware.
- Every action is logged in `%LOCALAPPDATA%\DriveMedic\journal.jsonl`.

## Local AI

A local model (through [Ollama](https://ollama.com)) reviews old installers and big files and writes the summaries on
the Diagnostics and Cleanup pages. It sees only file names, sizes and dates and the list of issues, and nothing leaves
the PC. It sets itself up: on first
start the app installs Ollama if it is missing (winget, or the official installer only when its digital signature is
valid), starts the server and downloads a model sized for the PC. You can turn it off in Settings.

## Command line

```
dmedic diagnose                errors, crashes and anomalies Windows recorded
dmedic monitor                 watch processor, memory and disk and record spikes
dmedic scan                    scan and save a plan (deletes nothing)
dmedic apply --dry-run         show what the plan would do
dmedic apply                   clean what is checked in the plan
dmedic health                  health of each disk
dmedic speed --letter C        speed test
dmedic optimize --dry-run      show what would be optimized
dmedic space D:\               what takes the most space in a folder
dmedic tweaks --preset gaming  turn on the gaming tweaks (without options, lists them)
dmedic help                    everything else
```

Full reference: [docs/cli.md](docs/cli.md).

## Documentation

- [User guide](docs/user-guide.md): every page, the health limits, the alert, the AI and where data is kept.
- [Command line](docs/cli.md): all commands and options.
- [Development](docs/development.md): building, testing, architecture, translations and releases.

## Build from source

```
dotnet test tests/DriveMedic.Tests
run.cmd
```

`run.cmd` builds the app and the CLI and opens the app; if the build fails, the copy that is already open stays open.
Requires the .NET 10 SDK on Windows. See [docs/development.md](docs/development.md).

## License

[MIT](LICENSE)
