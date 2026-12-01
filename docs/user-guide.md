# User guide

[Português](user-guide.pt-BR.md)

Overtune finds what is wrong with a Windows PC, makes it faster and looks after its disks and SSDs. The sidebar has
Dashboard, Diagnostics, Monitor, Disks, Tweaks, Updates, Remove apps and Settings. Disks holds everything about the disks in tabs at the
top of the page: Health, Cleanup, Results, Optimize, Space and History. Each section below matches a page or a tab.

## Administrator or not

The app opens as a normal user. That is enough to scan, clean your own files, see the space map and test speed.
Administrator rights add:

- the full health data (temperature, life left, hours, data written, errors) read through smartmontools;
- installing smartmontools and the manufacturer's firmware app automatically;
- cleaning system areas (Windows\Temp, Windows Update leftovers, component store, hibernation file);
- optimizing and checking disks, Compact OS and the restore point cap;
- tweaks that change the whole PC, and the restore point before them;
- removing apps from Windows itself, so updates do not bring them back;
- updating programs without Windows asking for permission for each one.

"Reopen as administrator" at the bottom of the sidebar restarts the app elevated. To open it elevated every time, turn
on **Always open as administrator** in Settings.

## Dashboard

The start page. The subtitle says how many areas need attention. At the top, processor, memory and disk use now, as
bars with the redline from 90%, and the spikes recorded; click the bars to open the Monitor.

Below, one row per area with its state in a line or two:

| Area | Shows |
|---|---|
| Diagnostics | The verdict and the number of problems, warnings and tips |
| Disks | The worst disk health and the list of disks |
| Cleanup | How much the last scan can free, and the free space on C: |
| Tweaks | How many tweaks are on, and how many Overtune changed |
| Updates | How many programs have a newer version in winget |
| Remove apps | How many apps you may not need, and how many were removed |

The most urgent rows come first: problems (red cross), then attention (yellow warning), then the rest, and the areas
that are fine (green check) last. A row that needs attention says what to do there (for example, See updates). Click a
row to open its page.

## Diagnostics

It reads what Windows already records about the last 30 days and turns it into a list of issues, most
serious first. Each issue says how often it happened, when it last happened and what to do, and most have a button that
opens the right place: Reliability Monitor, Device Manager, Task Manager, or the Disks, Optimize or Cleanup page.
Nothing on the PC changes; "Check again" reads everything again.

| What it looks for | Where Windows records it |
|---|---|
| Blue screens, with the name of the stop code | System log: WER-SystemErrorReporting 1001, Kernel-Power 41 |
| Turning off without shutting down (power cut, freeze, power button held) | Kernel-Power 41, EventLog 6008 |
| Graphics driver resets | Display 4101 |
| Hardware errors, fatal and corrected | WHEA-Logger 17, 18, 19, 47 |
| Disk trouble: damaged areas, reading and writing errors | disk 7, 11, 51, 153; storage drivers 129; disk health from the Disks page |
| File system errors | Ntfs 55 |
| Programs that crash or freeze 3 times or more | Application log: Application Error 1000, Application Hang 1002 |
| Services that keep stopping | Service Control Manager 7031, 7034 |
| Low memory, and the program that used the most | Resource-Exhaustion-Detector 2004 |
| Devices that do not work (disabled or unplugged ones are left out) | Device Manager problem codes |
| Battery wear, from 75% of the original charge down | Battery capacity reported by the firmware |
| System disk almost full | Free space on the Windows drive |
| No restart in two weeks or more | Time since Windows started |

Each issue is a **Problem** (fix it), a **Warning** (worth a look) or a **Tip**. When the local AI is on it writes the
summary at the top; otherwise a short line says where to start. Without administrator rights only the disk health part
is shorter.

## Monitor

What the PC is doing right now, read every second:

- **Processor, memory and busiest disk**: the value now, the program using the most of it, and the last minute as a
  line. "Busiest disk" is the active time of whichever disk is working hardest, which is what makes a PC feel stuck
  even when the processor is idle.
- **What is using the PC**: the eight programs using the most processor, memory or disk (pick one in "Sort by"). A
  program with several processes, such as a browser, is shown once with the count in brackets.
- **Spikes**: when the processor, memory or a disk stays above 90% for 15 seconds or more, Overtune records it with
  the program that used the most during it. A short burst does not count. Recording runs while Overtune is open, on
  any page, so you can leave it open while the slowdown happens and look afterwards. "Clear" empties the list.

It works without administrator rights. Some protected system processes may show less than they use.

## Disks: Health

One card per physical disk.

- **Health** is the worst of the notes below it. The limits:

  | Reading | Needs attention | At risk |
  |---|---|---|
  | Rated life used (SSD) | 90% or more | — (100% or more is still "attention": it is the maker's estimate, not a defect) |
  | Spare blocks (NVMe) | within 10 points of the maker's threshold | at or below the threshold |
  | Reallocated sectors | any | more than 100 |
  | Pending sectors | any | more than 10 |
  | Media errors, unreadable sectors, cable (CRC) errors | any | — |
  | NVMe warnings: temperature, power-loss protection | any | — |
  | NVMe warnings: spare below minimum, reliability dropped, read-only; failed self-test | — | any |
  | Temperature, SSD | 70 °C | 80 °C |
  | Temperature, HDD | 50 °C | 60 °C |

- **Estimate** projects the remaining life in years from the hours used so far, at 8 hours a day.
- **Free space** for each volume on the disk.
- **Speed test** writes and reads a temporary 1 GB file with the Windows cache bypassed and shows sequential and random
  4K speeds. The file is deleted at the end. The result is compared with what is normal for the disk type (NVMe SSD,
  SATA SSD, HDD); USB drives are measured but not judged.
- **Firmware**: firmware is only updated through the manufacturer's official app (Kingston SSD Manager, Samsung
  Magician, Crucial Storage Executive, WD Dashboard, Solidigm, SeaTools, ADATA SSD ToolBox, Kioxia SSD Utility). The
  button opens it, installing it through winget first when there is a package. Overtune never writes firmware.

### Automatic alert

"Turn on alert" creates a Windows scheduled task (`\Overtune\Disk health`) that runs `Overtune.exe --check-health`
every day at noon, or as soon as the PC is on if it was off at noon. It compares each disk with the last check and
shows a Windows notification when:

- the health level got worse;
- reallocated sectors, pending sectors or media errors went up;
- a new critical warning appeared;
- life left dropped to 10% or less.

The first check only alerts for a disk that is already at risk. With administrator rights the task runs elevated and
uses the full health data; otherwise it uses what Windows reports. "Turn off alert" removes the task.

## Disks: Cleanup and Results

"Analyze" runs the scanners you picked under "What to analyze" and shows how much can be freed. The local AI writes a
short summary. "Clean" asks for confirmation and then runs what is checked. "Review item by item" (or the Results page)
shows each category with every item, its size, why it is there and a suggestion: "Can go", "You decide" or "Keep".

What decides where things go:

- Temporary files and caches that programs rebuild are always deleted outright: sending them to the Recycle Bin would
  not free any space.
- Your own files (installers, duplicates, big files) follow the mode in Settings: Delete, Recycle Bin (the default) or
  Quarantine.
  Quarantine moves them to `%LOCALAPPDATA%\Overtune\quarantine` and you can bring them back from History.
- Big files are never checked automatically, not even by the AI.
- Only obvious duplicate copies come checked: names like "(1)" or "- Copy", or a second download of the same file.
  Duplicates inside browser profiles and code repositories are ignored.

For developers, two more categories turn up only when the PC has something for them: caches of programming tools
(package managers, test browsers) and build folders in code projects you have not touched for a while. Docker and WSL
disks appear under "Recycle Bin and Windows" only if they are installed. Someone without these tools never sees them.

## Disks: Optimize

- **Windows tweaks**: turns on TRIM and the weekly automatic optimization if either is off.
- **Windows space**: compresses Windows system files (Compact OS, 2 to 4 GB, 10 to 20 minutes, safe and reversible
  with `compact /compactos:never`) and caps restore points at 5% of the volume. Only the oldest restore points beyond
  the cap are deleted.
- **Disks**: for each volume, when it was last optimized and whether it needs it now. SSDs get TRIM; HDDs get
  defragmented. "Check for errors" scans the file system and fixes what it can online.

Everything here uses the tools built into Windows (`defrag`, `fsutil`, `schtasks`, `Repair-Volume`, `compact`,
`vssadmin`) and needs administrator rights.

## Tweaks

About 50 Windows settings for performance, games and privacy, grouped by what they are for, with one switch each. Each
tweak says what it does and, when it matters, the catch (game recording stops working, the battery drains faster) and
when it shows (right away, after signing out, after a restart).

| Group | Tweaks |
|---|---|
| Games | Game Mode; no background game recording; High performance or Ultimate Performance power plan; more processor time for games (multimedia scheduler); no network throttling; the app in front gets more processor time; no power throttling; no mouse acceleration; the Xbox button does not open the Game Bar; GPU scheduling; fullscreen optimizations off; memory integrity off |
| Speed and responsiveness | Startup apps without the delay; faster menus; faster key repeat; no transparency, window or taskbar animations; fast startup off; Store apps and Edge not running in the background |
| Privacy | No advertising ID, tailored experiences, activity history, Bing in Start, feedback requests, typing and handwriting collection, online speech recognition or app launch tracking; only required diagnostic data; updates only from Microsoft (no sharing with other PCs) |
| Windows annoyances | File extensions shown; no tips, lock screen tips, Start recommendations, apps installed on their own or "finish setting up" screens; Copilot, Recall and Widgets off |
| Background services | Telemetry, offline maps and store demo services off; SysMain, search indexing, Xbox services and printing off (each with its catch) |

- **Presets**: Recommended, Gaming and Privacy turn on a group of tweaks at once. Tweaks marked "Trade-off" are never
  part of a preset; turn them on yourself if you want them. On a laptop the Gaming preset leaves the power plan alone.
- **Undo**: turning a switch off puts back the value that was there before Overtune changed it. "Undo everything"
  does that for every tweak the app changed. A tweak you turned on yourself in Windows goes back to the Windows
  default.
- **Restore point**: as administrator, the app creates a Windows restore point before the first change of the
  session. Windows makes at most one a day, so a second one the same day is skipped (the app says so).
- **Administrator**: tweaks that change the whole PC (power and scheduler settings, GPU scheduling, fast startup,
  background apps, diagnostic data, Recall, Widgets, Edge, services) need administrator rights; without them their
  switches are locked.
- **Not on this PC**: a service that this edition of Windows does not have is never created; its switch is locked.

Tweaks marked **Trade-off** cost something real: memory integrity off makes the PC less protected against malicious
drivers, Ultimate Performance uses more power, search indexing off makes search slow, printing off stops printing.
Left out on purpose: timer and boot (BCD) hacks, processor security mitigations, Defender and Windows Update, and
anything that only moves a benchmark number.

## Updates

The programs with a newer version in winget (the Windows package manager), by name, all checked. The list is checked
when the app opens; "Check again" checks once more.

- "Update" asks for confirmation, then updates the checked programs one after the other, silently. A program that is
  open may close while it updates.
- Each row has its own Update button for that program alone, with its own confirmation on the row.
- Under the versions, a short summary of what changed in the new version, from the release notes its publisher gave
  winget. "Show all notes" opens the full text when the summary is cut, and "Release notes" opens the publisher's page
  in the browser. The notes are read from the public winget repository on GitHub; only the program id and the new
  version are asked for. Programs without notes there show only the versions.
- Programs you pinned in winget (`winget pin add`) are left out.
- A program that fails stays in the list with what winget said; the ones that updated leave the list.
- App Installer, which carries winget itself, is updated last.
- Windows and driver updates come through Windows Update: "Open Windows Update" opens it.

Without administrator rights, Windows may ask for permission for programs that install for every user.

## Remove apps

The apps that came with Windows or the PC, from a fixed list. Nothing outside the list is ever shown, so the Store, App
Installer, Photos, Calculator, Notepad, Paint, Terminal, Snipping Tool and Windows Security cannot be removed here.

- **Usually not needed**: News, Weather, Money and Sports, Tips, Get Help, Feedback Hub, the Microsoft 365 app (your
  Office apps stay), Solitaire, Clipchamp, Maps, Movies and TV, People, Mail and Calendar, discontinued apps (Skype,
  Cortana, Dev Home), Copilot and promotions such as Candy Crush, TikTok and Disney+. They come checked.
- **Used by some people**: Xbox, Game Bar, Phone Link, Teams, Outlook, To Do, Family Safety, Quick Assist, Media
  Player, Sound Recorder, Clock, Sticky Notes, Spotify and Netflix. Each says what stops working; check one only if you
  do not use it.

"Remove" asks for confirmation first. The app is removed for your account; as administrator it is also removed from
Windows itself, so new accounts and feature updates do not install it again. **Removed by Overtune** lists what was
removed; "Get it back" opens the app in the Microsoft Store. Only apps on this PC are listed; one you install again
leaves the removed list.

## Disks: Space

The folders that take the most space, largest first, with the files sitting directly in the folder as their own row.
Click a folder to go in, use the back button to go up, pick another drive, or open the folder in Explorer. Folders
that cannot be read completely show their size as "≥".

## Disks: History

Every action, newest first. Quarantined or moved items have a restore button. "Empty quarantine" deletes what is in
quarantine for good.

## Settings

- **Language**: English or Brazilian Portuguese. Text, numbers and dates change right away.
- **Always open as administrator**: the app reopens elevated each time it starts, so every action works. Windows asks
  for permission each time.
- **Personal files**: Delete, Recycle Bin (the default) or Quarantine (see Cleanup).
- **Local AI**: on or off, the Ollama address and the model (empty picks one for you).
- **Rules**: when an installer counts as old, how big a "big file" is and, for developers, when a code project counts
  as idle.
- **Folders**: extra folders to search for installers, duplicates and big files, and an option to scan only those
  folders. Developers can also list where their code projects live; left empty, the usual places are searched.

## Local AI

The AI runs on the PC through Ollama. It receives only file names, sizes and dates, never file contents, and nothing
is sent anywhere. On first start the app installs Ollama if needed (winget, or the official installer after checking
its digital signature), starts it and downloads a model that fits the PC: qwen2.5 7B with 16 GB of RAM or more and
enough free space, otherwise 3B. If there is no room for the model, it waits for the first cleanup and tries again.
During a scan it only uses what is already installed and never downloads.

## Portable (USB) mode

Portable mode runs the whole tool, including the local AI, from a USB stick on a customer's PC without installing
anything there. A technician builds the stick once with `tools\make-portable.cmd` (see the development guide); it
holds `Overtune.exe`, `otune.exe` (both self-contained, no .NET needed), three graphics libraries the app loads from
beside them (nothing is unpacked to the PC's temp folder), an empty file called `portable.txt`, an `ollama` folder and
a `smartctl` folder.

- **The marker.** While `portable.txt` is next to the exe, portable mode is on. Delete the file to use the copy as a
  normal one.
- **Data.** Settings, history, quarantine and everything in "Where data is kept" go to the `data` folder next to the
  exe, never to `%LOCALAPPDATA%`. The paths follow the exe, so the drive letter may change between PCs. The old
  DriveMedic / PC Cleaner folders on the PC are not read or moved.
- **Local AI.** If `ollama\ollama.exe` (with its `lib` folder) is there, Overtune starts it as its own child process
  on a free local port, with its models in `ollama\models`, so an Ollama already installed on the PC is not touched.
  It stops when Overtune closes, even if Overtune crashes. Overtune never installs Ollama in this mode; a missing
  model is downloaded only into `ollama\models`, with the same consent as usual. Without the `ollama` folder, a scan
  uses only an AI that is already running, and downloads nothing. The server's own files (its key, temp files, the
  graphics driver caches, also when the driver asks Windows where app data goes) go to `ollama\home`, not to the PC's
  profile, and the "Ollama address" setting is not used.
- **Disk health.** Power-on hours, data written and errors come from `smartctl\smartctl.exe` on the stick, so
  smartmontools is never installed on the PC. Without that folder, Disks shows only what Windows reports and says so.
- **Left out on purpose.** The daily disk health alert (a scheduled task) and "Always open as administrator" stay
  off, and the pages say so. "Reopen as administrator" still works.
- **Drive format.** A model file can be larger than 4 GB, which FAT32 cannot hold. Format the stick exFAT or NTFS.

What you ask Overtune to change on the PC (tweaks, removed apps, cleanup) is still changed on that PC; portable mode
only keeps Overtune's own files, installs and tasks off it.

## Where data is kept

Everything lives in `%LOCALAPPDATA%\Overtune`:

| File | Contents |
|---|---|
| `settings.json` | Your settings. |
| `journal.jsonl` | Every action, one per line; History reads it. |
| `plan.json` | The last plan saved by `otune scan`. |
| `quarantine\` | Files sent to quarantine. |
| `disk-health.json` | The last state seen by the automatic alert. |
| `tweaks.json` | The values each tweak replaced, so it can be undone. |
| `spikes.jsonl` | The recorded spikes, one per line (the newest 1,000). |
| `removed-apps.json` | The apps removed by Overtune, with their Store link. |

Deleting the folder resets the app. Turn off the alert first if it is on.
