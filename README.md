# Kestrel

See everything that starts with Windows — and keep it tidy.

Task Manager's *Startup apps* tab shows only part of the picture. Kestrel lists every autostart
location (Run keys, startup folders, scheduled tasks, services, drivers, Winlogon, image hijacks),
tells you what each entry is, measures how long your PC takes to boot, and cleans up safely.

* **Startup** — one inventory of everything that runs at boot or logon; disable, delay or re-enable.
* **Boot** — boot-time history from Windows' own diagnostics; time left at the sign-in screen isn't counted as boot time.
* **Memory** — what's really available, which programs use the most, and a standby-cache purge offered only when memory is actually tight.
* **Cleanup** — temp files, caches, crash dumps, developer caches; preview before anything goes.
* **Disk map** — what is eating your space.
* **Apps & leftovers** — uninstall and find what programs left behind.
* **Registry** — only provable leftovers, always with a `.reg` backup.
* **Tweaks** — labelled, reversible privacy, Explorer, speed, gaming and update settings.
* **Care** — weekly clean-up, a watch that tells you when something new starts with Windows, and Windows' own repair tools (SFC, DISM, network and Windows Update reset).
* **Desktop card** — an optional small card with memory, last boot and free space (Care › Desktop card).
* **History** — every change is journaled and can be undone.

No ads, no telemetry, nothing running in the background. The only network request is asking
GitHub for the latest version (at most once a day; can be turned off in **Care › About**), and
**Update now** installs it in place.

![Cleanup](docs/screenshots/cleanup.png)
![Tweaks, light theme](docs/screenshots/tweaks-light.png)
![Care](docs/screenshots/care.png)

## Download

From [Releases](../../releases):

* **Kestrel-Setup-x.y.z.exe** (recommended) — installs for all users in Program Files (one admin
  prompt; "only for me" is offered too), includes everything it needs, and removes itself cleanly:
  uninstalling puts back any program Kestrel delayed and deletes Kestrel's scheduled tasks.
* **Kestrel-x.y.z-portable.exe** — a single file, no install; needs the
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Kestrel opens without a UAC prompt and asks only when a change needs admin rights (**Restart as
admin**, the shield at the bottom of the menu). If you'd rather it always had them, turn on
**Care › Open as admin without asking**: like CCleaner's "skip UAC", it creates a task once (one
prompt) and Kestrel starts through it from then on. It's only offered when Kestrel is in Program
Files, because a task like that pointing at a user-writable folder would let any program gain admin
rights silently.

## Safety

* Every change is written to a journal first and can be undone from **History**.
* Startup items are switched off the way Task Manager does it, not deleted.
* Registry entries are exported to a `.reg` file before removal.
* Leftover folders go to the Recycle Bin.
* Cleanup only touches caches and temp folders, never follows links, and skips files in use.

## Build

```
dotnet build Kestrel.slnx
dotnet test
./tools/build-setup.ps1 -Version 1.6.0   # installer, needs Inno Setup 6
```

Code signing is optional: set `KESTREL_SIGN_PFX` and `KESTREL_SIGN_PASSWORD` locally, or the
`SIGN_PFX_BASE64` and `SIGN_PASSWORD` repository secrets for releases. Without them builds stay unsigned.

Requires Windows 10/11 and the .NET 10 SDK. See [docs/PLAN.md](docs/PLAN.md),
[docs/DESIGN.md](docs/DESIGN.md) and [docs/QA.md](docs/QA.md).

## License

MIT
