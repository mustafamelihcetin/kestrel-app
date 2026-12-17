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
* **History** — every change is listed; settings changes can be undone (deleted temp files can't).

No ads, no tracking, and nothing runs in the background unless you turn it on (weekly clean-up, the startup watch, the tray icon). When Kestrel hits an unexpected error it sends a short report (version, error type, code location; no names, files or folders) so it gets fixed; turn it off in **Care › About**. The only other network request is asking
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

The installed copy asks for admin rights once when it opens; say no and it still works, with fewer
powers and a shield in the title bar. The all-users installer also sets up **Open as admin without
asking** (turn it off in **Care**): like CCleaner's "skip UAC", a scheduled task starts Kestrel with
admin rights. It's only used when Kestrel is in Program Files, where no other program can replace it,
and a start through that task can only open a page, nothing else. The Microsoft Store copy opens
without admin rights and asks only when you need them.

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

## Code signing

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md).

## License

MIT
