<p align="center"><img src="docs/screenshots/icon.png" width="96" alt=""></p>
<h1 align="center">Kestrel</h1>
<p align="center">A calm PC care app for Windows 10 and 11.<br>See what starts with Windows, clean up with a preview, switch off the ads. You decide, every time.</p>
<p align="center">
<a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/mustafamelihcetin/kestrel-app?label=download&color=A4481E" alt="Latest release"></a>
<a href="../../actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/mustafamelihcetin/kestrel-app/build.yml?branch=main" alt="Build"></a>
<a href="LICENSE"><img src="https://img.shields.io/github/license/mustafamelihcetin/kestrel-app" alt="MIT license"></a>
</p>

![Boot time history](docs/screenshots/boot.png)

Task Manager's *Startup apps* tab shows only part of the picture. Kestrel lists every place a program can start from
(Run keys, startup folders, scheduled tasks, services, drivers, Winlogon, image hijacks) and says in plain words what each one is.

**What makes it different**

* **It only suggests.** Nothing changes until you choose it. Settings and startup changes are listed in History and can be undone.
* **It doesn't oversell.** No "1,437 problems found", no promised speed. If cleaning won't make a difference, it says so.
* **It's yours.** Free, MIT licensed, no account, no ads, no tracking.

## What it does

* **Startup:** one list of everything that runs at boot or sign-in; turn off, delay or turn back on.
* **Boot time:** how long your PC takes to start, over time. Time spent waiting at the sign-in screen isn't counted.
* **Cleanup:** temporary files and caches, with a preview of every group.
* **Disk map:** what is taking your space.
* **Apps:** uninstall, and review what programs left behind.
* **Registry:** only entries that point to programs that no longer exist, always with a `.reg` backup.
* **Performance:** what memory is really available, disk and security status, devices that drop off, recent crashes.
* **Tweaks:** privacy, Explorer, speed and gaming settings, each explained and reversible.
* **Care:** weekly clean-up, a note when something new starts with Windows, and Windows' own repair tools.
* **Desktop card:** a small optional card with memory, processor, graphics card or free space.

| Cleanup | Tweaks |
|---|---|
| ![Cleanup](docs/screenshots/cleanup.png) | ![Tweaks](docs/screenshots/tweaks.png) |

## Download

From [Releases](../../releases):

* **Kestrel-Setup-x.y.z.exe** (recommended) — installs for all users in Program Files (one admin
  prompt; "only for me" is offered too), includes everything it needs, and removes itself cleanly:
  uninstalling puts back any program Kestrel delayed and deletes Kestrel's scheduled tasks.
* **Kestrel-x.y.z-portable.exe** — a single file, no install; needs the
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

The installed copy asks for administrator rights once when it opens; say no and it still works, with fewer powers and a
shield in the title bar. **Open as admin without asking** is off until you turn it on in **Settings › Care**: a scheduled
task then starts Kestrel with administrator rights. It works only from Program Files, where no other program can replace
Kestrel, and a start through that task can only open a page.

Releases are not code-signed yet, so Windows may show "Windows protected your PC" the first time. You can compare the
file's SHA-256 with the one GitHub lists next to each download.

## Privacy

Nothing about you or your files leaves your PC unless you choose it. Kestrel connects to GitHub to look for a new version
(can be turned off) and to download its cleaning rules when you open Cleanup. Error reports are sent only if you agree.
Details: [PRIVACY.md](PRIVACY.md).

## Safety

* Every change is written to History before it is made; if History can't be written, nothing is changed. Settings changes can be undone; deleted temp files can't.
* As administrator, Kestrel keeps History and registry backups in a folder only administrators can change, and checks a backup is unchanged before importing it.
* Startup items are switched off the way Task Manager does it, not deleted.
* Registry entries are exported to a `.reg` file before removal.
* Leftover folders go to the Recycle Bin.
* Cleanup only touches caches and temp folders, never follows links (re-checked right before each file is deleted), and skips files in use. Anything that needs a look first (videos, documents, zip copies, offline site data) is kept, also by the weekly clean-up.
* Startup programs show a publisher only when Windows confirms the file's signature.
* Updates run only if the download matches the checksum GitHub publishes for it.

## Build

```
dotnet build Kestrel.slnx
dotnet test
./tools/build-setup.ps1                  # installer, needs Inno Setup 6 (version from Directory.Build.props)
```

Code signing is optional: set `KESTREL_SIGN_PFX` and `KESTREL_SIGN_PASSWORD` locally, or the
`SIGN_PFX_BASE64` and `SIGN_PASSWORD` repository secrets for releases. Without them builds stay unsigned.

Requires Windows 10/11 and the .NET 10 SDK. See [docs/PLAN.md](docs/PLAN.md),
[docs/DESIGN.md](docs/DESIGN.md) and [docs/QA.md](docs/QA.md).

## Contributing

Translations, startup programs Kestrel doesn't know yet and bug reports are all welcome, with or without programming:
[CONTRIBUTING.md](CONTRIBUTING.md).

## License

MIT. Provided as is, without warranty.
