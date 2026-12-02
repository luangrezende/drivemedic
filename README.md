# <img src="docs/images/logo.png" alt="" width="40" align="top"> Overtune

[Português](README.pt-BR.md)

Finds what is wrong with a Windows PC, makes it faster and looks after its disks. Every change can be undone, and
nothing is deleted until you confirm it.

<p align="center">
  <a href="https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip"><img src="https://img.shields.io/badge/Download_for_Windows-C8102E?style=for-the-badge&logo=windows&logoColor=white" alt="Download for Windows" height="48"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/luangrezende/overtune?style=for-the-badge&label=version&color=1f1f1f" alt="Latest version" height="48"></a>
</p>

![Overtune: the dashboard, diagnostics, the monitor, disk health, a speed test, a cleanup scan reviewed by the local AI, the space map, optimization, Windows tweaks and app removal](docs/images/demo.gif)

## Quick start

Unzip `Overtune-win-x64.zip` anywhere and run `Overtune.exe`. Windows 10 or 11, 64-bit; nothing else to install. Run
it as administrator to see disk health in full and use the system cleanups. In English and Brazilian Portuguese.

## What it does

- **Dashboard**: processor, memory and disk right now, and what needs attention first.
- **Diagnostics**: blue screens, crashes, hardware and disk errors and other problems Windows recorded in the last 30
  days, each with what to do.
- **Monitor**: live processor, memory and disk use, and the program behind each spike.
- **Disks**: health (S.M.A.R.T.), speed test, firmware, cleanup, optimization and a space map.
- **Tweaks**: about 50 performance, gaming and privacy settings, one switch each, with presets.
- **Updates**: updates your programs through winget.
- **Remove apps**: removes the preinstalled apps most people never use.
- **Local AI**: a model that runs on the PC ([Ollama](https://ollama.com)) reviews the cleanup and summarizes the
  diagnosis. It sees only file names, sizes and dates; nothing leaves the PC.
- **Portable mode**: runs from a USB stick on a customer's PC without installing anything
  ([how](docs/user-guide.md#portable-usb-mode)).

| Dashboard | Diagnostics | Monitor |
|---|---|---|
| ![Dashboard](docs/images/dashboard.png) | ![Diagnostics](docs/images/diagnostics.png) | ![Monitor](docs/images/monitor.png) |
| **Cleanup** | **Tweaks** | **Updates** |
| ![Cleanup](docs/images/cleanup.png) | ![Tweaks](docs/images/tweaks.png) | ![Updates](docs/images/updates.png) |

## How it works

```mermaid
flowchart LR
    scan["Scanners find items and delete nothing"]
    ai["Local AI advisor via Ollama: names, sizes and dates only"]
    review["You review and confirm"]
    safety["Safety check refuses protected paths"]
    exec["Executor"]
    bin["Recycle Bin or quarantine"]
    journal["Journal of every action"]
    undo["Undo puts items back"]
    scan --> ai
    ai -->|"suggestions"| review
    review --> safety
    safety --> exec
    exec --> bin
    exec --> journal
    journal --> undo
    undo -->|"restores"| bin
```

Scanning only reports. The advisor is optional and only suggests; it never runs anything. Tweaks follow a similar
path: they save the previous values and, as administrator, create a restore point before changing anything.

## Safety

- Scanning never deletes anything. Your own files go to the Recycle Bin by default, or to a quarantine you can undo.
- Windows, Program Files, your profile folders, browser profiles and code repositories are protected.
- Tweaks save the previous values and, as administrator, create a restore point first. Defender, Windows Update and
  processor security mitigations are never touched.
- Firmware is only updated by the manufacturer's own app.

## Command line

`otune.exe` comes in the same zip:

```
otune diagnose          problems Windows recorded
otune scan              find what can be cleaned (deletes nothing)
otune apply             clean what the scan selected
otune health            health of each disk
otune help              everything else
```

## More

- [User guide](docs/user-guide.md): every page in detail, the AI and where data is kept.
- [Command line](docs/cli.md): all commands and options.
- [Development](docs/development.md): build from source (`run.cmd`, .NET 10 SDK), tests, architecture and releases.

## License

[MIT](LICENSE)
