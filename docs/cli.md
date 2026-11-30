# Command line (`dmedic`)

`dmedic.exe` ships next to `DriveMedic.exe` and uses the same engine, settings and history. Run it from a terminal;
open the terminal as administrator for the full disk health data and for the system cleanups and optimizations.

Progress goes to standard error and results to standard output, so `dmedic scan > report.txt` keeps only the report.
Ctrl+C cancels and exits with code 130.

## Global option

| Option | Meaning |
|---|---|
| `--lang en\|pt-BR` | Output language. Default: the language chosen in the app, then the Windows display language. |

## Diagnostics

### `dmedic diagnose [--days 30] [--no-ai]`

Reads the errors, crashes and anomalies Windows recorded in the last `--days` days (1 to 365, default 30) and prints each
issue with what to do about it, most serious first. The local AI writes a short summary at the top; `--no-ai` skips it.
Read only. Exits with code 2 when there is at least one problem.

## Monitor

### `dmedic monitor [--minutes N] [--history]`

Prints processor, memory, the busiest disk and the busiest program every 2 seconds, and records spikes (a resource
above 90% for 15 seconds or more, with the program behind it) to the same log the app uses. Stops with Ctrl+C or after
`--minutes`. `--history` lists the spikes recorded so far, newest first.

## Cleanup

### `dmedic scan`

Scans, prints what can go by category and saves a plan. Deletes nothing.

| Option | Meaning |
|---|---|
| `--no-ai` | Skip the local AI review and summary. |
| `--only temp,apps,...` | Run only these groups (see [Groups](#groups)). |
| `--details` | Show the reason and path of each item. |
| `--all` | List every item instead of the first 12 per group. |
| `--plan file.json` | Where to save the plan. Default: `%LOCALAPPDATA%\DriveMedic\plan.json`. |

Before scanning it prepares the local AI the same way `dmedic ai` does, unless `--no-ai` is set or the AI is turned
off in the app.

### `dmedic apply`

Runs the items that are checked in the plan.

| Option | Meaning |
|---|---|
| `--dry-run` | Only show what would be done. |
| `--mode delete\|recycle\|quarantine` | Where your own files go (caches are always deleted outright). Default: the mode chosen in the app. |
| `--only group,...` | Apply only these groups. |
| `--plan file.json` | Plan to apply. Default: the one `scan` saved. |

Exit code 1 when any item failed, 2 when the plan does not exist.

### `dmedic history [--all]`

The last 40 actions (all of them with `--all`). Items marked `↶` can be restored.

### `dmedic undo <id> [<id>...]`

Restores quarantined or moved items by their history id. Exit code 1 when something could not be restored.

### `dmedic ai`

Installs Ollama if it is missing, starts it and downloads a model sized for the PC. Exit code 1 if the AI could not be
prepared (the scan still works without it).

### Groups

`temp`, `apps`, `system`, `installers`, `duplicates`, `big-files`, `downloads`, and for developers `dev` and
`projects` (left out of the report when they find nothing). `dmedic help` prints the current list. `downloads`
(organize Downloads into subfolders) is off unless named in `--only`.

## Disks

### `dmedic health`

Health of each disk: model, type, temperature, life left, power-on hours, data written, unsafe shutdowns, the notes
behind the verdict, each volume's free space and the manufacturer's firmware app.

| Option | Meaning |
|---|---|
| `--no-install` | Do not install smartmontools even if it is missing. |
| `--check` | Compare with the last check and show a Windows notification if any disk got worse. Prints only the changes. |

Exit code 2 when a disk is critical (or, with `--check`, when something got worse).

### `dmedic speed`

Writes and reads a temporary file with the Windows cache bypassed: 1 MiB blocks in sequence, then 4K blocks at random
(queue depth 1). The file is deleted at the end, even if the test is cancelled.

| Option | Meaning |
|---|---|
| `--letter C` | Volume to test. Default: the system drive. |
| `--mb 1024` | Size of the test file in MB. Needs that much free space plus 2 GB. |

### `dmedic optimize`

Shows TRIM, automatic optimization, each volume's last optimization and fragmentation, Compact OS and the restore
point space, then runs what is recommended.

| Option | Meaning |
|---|---|
| `--dry-run` | Only show the state and what would be done. |
| `--letter CD` | Only these volumes. |
| `--compact-os` | Also compress Windows (Compact OS, frees 2 to 4 GB, takes 10 to 20 minutes). |
| `--limit-restore-points` | Also cap restore points at 5% of each volume. |

Everything except `--dry-run` needs administrator rights.

### `dmedic space [folder]`

What takes the most space inside a folder (default `C:\`), largest first, including the files that sit directly in it.

## Tweaks

### `dmedic tweaks`

Without options, lists every tweak with its id, whether it is on, and notes (trade-off, needs administrator, changed
by DriveMedic). With an option, changes them; as administrator a restore point is created before turning anything on.

| Option | Meaning |
|---|---|
| `--preset recommended\|gaming\|privacy` | Turn on the tweaks of a preset (never the ones with a trade-off). |
| `--on id1,id2` | Turn on these tweaks. |
| `--off id1,id2` | Undo these tweaks (the previous value, or the Windows default). |
| `--undo-all` | Undo every tweak DriveMedic changed. |

Tweaks that change the whole PC need administrator rights. Notes in the list: `trade-off`, `needs administrator`,
`not on this PC` (a service this edition of Windows does not have) and `changed by DriveMedic`.

## Apps

### `dmedic apps`

Without options, lists the preinstalled apps from DriveMedic's list that are on this PC, with their id, and the ones
DriveMedic removed with their Microsoft Store link. Apps outside the list are never shown or removed.

| Option | Meaning |
|---|---|
| `--suggested` | Remove the apps listed under "Usually not needed". |
| `--remove id1,id2` | Remove these apps. |

The app is removed for the current user; as administrator it is also removed from Windows itself, so updates do not
bring it back. Exit code 1 when an app could not be removed, 2 when none of the ids is on this PC.

## Updates

### `dmedic updates`

Without options, lists the programs with a newer version in winget: id, name, installed and new version. Programs
pinned in winget are left out.

| Option | Meaning |
|---|---|
| `--all` | Update every program in the list. |
| `--update id1,id2` | Update these programs. |

Each update runs silently for the exact package id and source; App Installer, which carries winget, goes last. Exit
code 1 when an update failed, 2 when none of the ids has an update.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | Done, but something failed (see the output). |
| 2 | Nothing to do or bad input (missing plan, no ids), a disk is critical / got worse, or `diagnose` found a problem. |
| 130 | Cancelled with Ctrl+C. |
