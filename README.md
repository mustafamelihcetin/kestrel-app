# Kestrel

See everything that starts with Windows — and keep it tidy.

Task Manager's *Startup apps* tab shows only part of the picture. Kestrel lists every autostart
location (Run keys, startup folders, scheduled tasks, services, drivers, Winlogon, image hijacks),
tells you what each entry is, measures how long your PC takes to boot, and cleans up safely.

* **Startup** — one inventory of everything that runs at boot or logon; disable, delay or re-enable.
* **Boot** — boot-time history from Windows' own diagnostics.
* **Cleanup** — temp files, caches, crash dumps, developer caches; preview before anything goes.
* **Disk map** — what is eating your space.
* **Apps & leftovers** — uninstall and find what programs left behind.
* **Registry** — only provable leftovers, always with a `.reg` backup.
* **Tweaks** — labelled, reversible privacy, Explorer, speed, gaming and update settings.
* **Care** — weekly clean-up, a watch that tells you when something new starts with Windows, and Windows' own repair tools (SFC, DISM, network and Windows Update reset).
* **History** — every change is journaled and can be undone.

No ads, no telemetry, nothing running in the background. The only network request is asking
GitHub for the latest version (at most once a day; can be turned off in **Care › About**), and
**Update now** installs it in place.

![Cleanup](docs/screenshots/cleanup.png)
![Tweaks, light theme](docs/screenshots/tweaks-light.png)
![Care](docs/screenshots/care.png)

## Download

From [Releases](../../releases):

* **Kestrel-Setup-x.y.z.exe** (recommended) — installs for your user without an admin prompt,
  includes everything it needs, adds a Start menu entry, and removes itself cleanly: uninstalling
  puts back any program Kestrel delayed and deletes Kestrel's scheduled tasks.
* **Kestrel-x.y.z-portable.exe** — a single file, no install; needs the
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Run it as yourself; use **Restart as admin** (the shield at the bottom of the menu) only when you
want to change machine-wide entries. The ☰ button opens or closes the menu.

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
./tools/build-setup.ps1 -Version 1.3.0   # installer, needs Inno Setup 6
```

Requires Windows 10/11 and the .NET 10 SDK. See [docs/PLAN.md](docs/PLAN.md),
[docs/DESIGN.md](docs/DESIGN.md) and [docs/QA.md](docs/QA.md).

## License

MIT
