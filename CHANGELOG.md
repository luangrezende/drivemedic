# Changelog

## [Unreleased]

### Fixed

- The README GIF opened with an event log error and the free space of the PC that recorded it, instead of the sample
  data.

## [2.7.2] - 2026-12-01

### Changed

- The portable folder holds 8 items instead of about 230: `Overtune.exe` and `otune.exe` are single files, with only
  the three graphics libraries beside them, so nothing is unpacked to the PC's temp folder. About 100 MB smaller.

### Fixed

- Portable mode: graphics drivers that ask Windows where app data goes (instead of reading `LOCALAPPDATA`) now write
  their caches to the stick too.

## [2.7.1] - 2026-11-30

### Added

- Portable (USB) mode: with a `portable.txt` file next to the exe, all data goes to a `data` folder beside it and
  nothing is installed or scheduled on the PC. An `ollama` folder with the official Windows zip contents is started as
  a child process on its own free port, with its models on the stick, and ends with the app. `tools\make-portable.cmd`
  builds the folder (`-OllamaVersion` with a SHA256 check, or `-OllamaFrom` for a local copy; optional `-Model`).
  The daily disk health alert and "Always open as administrator" are off in this mode.
- Portable mode: disk health reads S.M.A.R.T. with a `smartctl` folder on the stick and never installs smartmontools on
  the PC. The bundled Ollama keeps its temp, app data and GPU compute cache folders on the stick, and Settings shows
  that the Ollama address is not used. `make-portable.cmd` takes `-OllamaVersion latest`, `-AmdGpu` (ROCm runners) and
  `-SmartctlFrom`.

### Changed

- The release zip is now `Overtune-win-x64.zip`, the same name in every version, so the Download button in the README
  always gets the latest one directly.
- A shorter README: what it does in one line per page, a Download button, and the details in the user guide.

### Fixed

- `make-portable.cmd -OllamaVersion` rejected every official release: their `sha256sum.txt` lists `./name`.
- `make-portable.cmd -Model` left the bundled Ollama's private identity key in the folder, so every stick copied from it
  shared one; the build now removes `ollama\home` and each stick makes its own.
- `make-portable.cmd` started from a PowerShell 7 terminal could not find built-in cmdlets such as `Get-FileHash`.

## [2.6.0] - 2026-11-30

### Added

- Updates: each row has its own Update button with a confirmation on the row, a short summary of what changed in the
  new version (from the winget release notes, with "Show all notes" and a link to the publisher's page), and a line
  between rows.

### Changed

- The Dashboard is a list: processor, memory and disk as bars with the redline from 90%, then one row per area with
  the most urgent first and what to do there. The subtitle counts the areas that need attention.

## [2.5.0] - 2026-11-30

### Added

- Updates page and `otune updates`: programs with a newer version in winget, updated one by one or all at once.
  Programs pinned in winget are left out; Windows and drivers go through Windows Update. The Dashboard has an Updates
  tile.
- Settings > Always open as administrator.

### Changed

- DriveMedic is now Overtune, and the command line is `otune`. Settings, history, quarantine and the daily disk
  health check carry over on the first start.
- New look and icon: black, white and racing red, a tachometer mark, and the Dashboard shows processor, memory and
  disk as dials with the redline from 90%.
- Notices after an action (Tweaks, Updates, Remove apps) float at the top of the page with a close button instead of
  pushing the page down. Notices are green, yellow or red by outcome, with an icon.
- State icons (check, warning, cross) instead of colored squares, errors under an item on a tinted line, and empty pages
  show an icon with what to expect.
- Personal files now go to the Recycle Bin by default (it was Delete). Caches are still deleted outright, and a mode
  already chosen in Settings is kept.
- Accessibility: the cleanup dialog takes the keyboard (focus starts on Cancel, Tab stays inside, focus returns to the
  Clean button), the page behind it cannot be reached, and it is announced by its title. Notices are announced when
  they appear (errors interrupt). Dashboard tiles and dials read their numbers to screen readers, state icons are
  hidden from them, and every button, switch, field and tab is at least 44 pixels each way.
- Banners share one look (tinted fill and a colored edge), "Reopen as administrator" has a border, switched-off
  buttons are gray instead of a faded red, and every switched-off control says why (tooltip and screen reader).
- Tweaks: the status and the restart note share one notice; rows have dividing lines, "Trade-off" is a tag with an
  icon, and notes such as "Needs administrator" stand out from the description. In Portuguese the page is now
  "Otimizações".
- Space: share bars are gray, red only for a folder holding half or more.
- Every page and tab has the same width; the selected sidebar item stands out more in dark mode; the cleanup dialog
  has a darker backdrop and a larger title; the Settings subtitle covers the whole page.
- The sample data used for screenshots reads in the interface language.

### Fixed

- "Reopen as administrator" closed the app without opening it again.
- The High performance power plan tweak always failed ("Windows did not switch the power plan").

## [2.4.0] - 2026-11-30

### Added

- Dashboard, the new start page: one tile per area with its state; a click opens the page.
- Monitor page and `dmedic monitor`: processor, memory and the busiest disk live, the programs using them, and a log
  of spikes (above 90% for 15 seconds or more) with the program behind each one, recorded while the app is open.
- 29 more tweaks, about 50 in all: Ultimate Performance plan, more processor time for games, no network or power
  throttling, the app in front first, fullscreen optimizations and memory integrity off, faster key repeat, no taskbar
  animations, Edge not running in the background, no feedback requests, typing, speech or app tracking, updates only
  from Microsoft, Copilot, Recall, Widgets and Start recommendations off, and a Background services group (telemetry,
  maps, store demo, SysMain, search indexing, Xbox, printing). Tweaks with a trade-off say so and stay out of presets.
- Remove apps page and `dmedic apps`: preinstalled apps from a fixed list, the unwanted ones checked; as administrator
  they are also removed from Windows itself. Removed apps can be found again in the Microsoft Store.
- Portuguese README and user guide.

### Changed

- Disks, Cleanup, Results, Optimize, Space and History are now tabs of a single Disks page.
- Shorter, plainer descriptions and help texts throughout the app.

## [2.3.0] - 2026-11-30

### Added

- Tweaks page and `dmedic tweaks`: Windows settings for games, speed and privacy, one switch each, with Recommended,
  Gaming and Privacy presets. Only documented settings that can be undone; the previous values are saved and a
  restore point is created first.

## [2.2.0] - 2026-11-30

### Added

- Diagnostics page, now the start page, and `dmedic diagnose`: blue screens with their stop codes, unexpected
  shutdowns, graphics driver resets, hardware errors, disk and file system errors, programs and services that keep
  crashing, low memory, devices that do not work, battery wear, a nearly full system disk and weeks without a restart.
  Each issue says what to do; the local AI writes a short summary. Read only.

### Changed

- Written for everyone, not just developers. Everyday categories come first; the developer ones (programming tool
  caches and code projects) come last and are left out of the results when nothing is found.
- "Recycle Bin, Docker and Windows" is now "Recycle Bin and Windows"; Docker and WSL still show up there when installed.
- New sample data for the README GIF and screenshots: an everyday PC instead of a developer's.

## [2.1.0] - 2026-11-30

### Changed

- Renamed from PC Cleaner to DriveMedic. The app is now `DriveMedic.exe` and the command line is `dmedic.exe`.
- Settings and history move from `%LOCALAPPDATA%\PCCleaner` to `%LOCALAPPDATA%\DriveMedic` on the first start.
- The daily health alert is now the scheduled task `\DriveMedic\Disk health`. If you turned the alert on in 2.0.0,
  turn it on again on the Disks page.

### Fixed

- A test of the space map could lose progress reports when folders finished at the same time.

## [2.0.0] - 2026-11-30

Released as PC Cleaner. First public release. A rewrite of the earlier Python tool in .NET 10 and Avalonia, now covering disks and SSDs as a
whole, not just cleanup.

### Added

- Disks page: S.M.A.R.T. health with clear verdicts and notes, life left with an estimate in years, free space per
  volume, and the manufacturer's firmware app one click away (installed through winget when available).
- Disk speed test: sequential and random 4K read and write with the Windows cache bypassed, judged against what is
  normal for NVMe, SATA SSD and HDD.
- Daily health alert: a scheduled task compares each disk with the last check and shows a Windows notification when
  something gets worse.
- Optimize page: TRIM and defragmentation through the Windows optimizer, automatic optimization, file system checks,
  Compact OS and a 5% cap for restore points.
- Space page: a folder-by-folder map of what takes the most space.
- Cleanup with a local AI (Ollama) that sets itself up and only sees file names, sizes and dates.
- English and Brazilian Portuguese interface, switchable in Settings.
- `pcclean` command line with the same features.
