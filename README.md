# DriveMedic

A Windows tool for disks and SSDs: health (S.M.A.R.T.), speed, firmware, optimization, a space map and cleanup
reviewed by a local AI. Nothing is deleted until you confirm it. Formerly PC Cleaner.

![DriveMedic: disk health, a speed test, a cleanup scan reviewed by the local AI, the space map and optimization](docs/images/demo.gif)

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
| Disks | Health of each disk: temperature, life left with an estimate in years, power-on hours, data written, errors and bad sectors. Free space per volume. A speed test (sequential and random 4K, read and write). A button that opens, or installs, the manufacturer's firmware app. An optional daily alert that shows a Windows notification when a disk gets worse. |
| Cleanup | Scans for what can go and shows how much you can free. One click cleans what is checked, after a confirmation. |
| Results | Everything the scan found, by category, item by item. Each item says why it is there and whether it can go. |
| Optimize | TRIM on SSDs and defragmentation on HDDs through the Windows optimizer, turns on TRIM and automatic optimization if they are off, checks and fixes file system errors, compresses Windows (Compact OS) and caps the space used by restore points. |
| Space | What takes the most space, folder by folder. Click to go in, go back, switch disks, open in Explorer. |
| History | What was cleaned. Quarantined and moved files can be restored. |

| Cleanup | Optimize | Space |
|---|---|---|
| ![Cleanup](docs/images/cleanup.png) | ![Optimize](docs/images/optimize.png) | ![Space](docs/images/space.png) |

### What the cleanup finds

| Category | Examples | Checked by default? |
|---|---|---|
| Windows temporary files | %TEMP%, Windows\Temp, Windows Update leftovers, crash dumps, shader caches | Yes (some need administrator) |
| Browser and app caches | Chrome, Edge, Brave, Firefox, VS Code, Teams, Slack, Discord... | Yes (cache only; passwords and history stay) |
| Development caches | npm, pnpm, yarn, NuGet, uv, pip, Gradle, old Playwright browsers | What rebuilds itself |
| Code projects | node_modules, bin/obj, target, .next in projects untouched for a while | Only in projects idle for 30+ days |
| Recycle Bin, Docker and Windows | Recycle Bin, `docker system prune`, compacting the WSL/Docker disk, DISM component cleanup, hibernation file | Recycle Bin and Docker |
| Old installers | Old .exe/.msi/.iso files in Downloads and Desktop | The old ones |
| Duplicate files | Identical copies (checked by hash) | Only obvious copies: "(1)", "- Copy", downloaded again |
| Big files | Your largest personal files | Never |
| Organize Downloads | Sorts Downloads into subfolders by type | Optional; moves instead of deleting |

## Safety

- Scanning never deletes anything.
- Windows, Program Files, the root folders of your profile, git repositories and browser profiles are protected, and
  every item is checked again right before it is touched.
- Caches that programs rebuild are deleted outright (the Recycle Bin would not free any space). Your own files go where
  you choose: Delete, Recycle Bin or Quarantine, which you can undo from History.
- Firmware is only ever updated by the manufacturer's own app. DriveMedic never writes firmware.
- Every action is logged in `%LOCALAPPDATA%\DriveMedic\journal.jsonl`.

## Local AI

A local model (through [Ollama](https://ollama.com)) reviews old installers and big files and writes the summary on
the Cleanup page. It sees only file names, sizes and dates, and nothing leaves the PC. It sets itself up: on first
start the app installs Ollama if it is missing (winget, or the official installer only when its digital signature is
valid), starts the server and downloads a model sized for the PC. You can turn it off in Settings.

## Command line

```
dmedic scan                    scan and save a plan (deletes nothing)
dmedic apply --dry-run         show what the plan would do
dmedic apply                   clean what is checked in the plan
dmedic health                  health of each disk
dmedic speed --letter C        speed test
dmedic optimize --dry-run      show what would be optimized
dmedic space D:\               what takes the most space in a folder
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
