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
* **Tweaks & repair** — labelled, reversible privacy and performance settings; SFC/DISM.
* **History** — every change is journaled and can be undone.

No ads, no telemetry, nothing running in the background.

## Build

```
dotnet build Kestrel.slnx
dotnet test
```

Requires Windows 10/11 and the .NET 10 SDK. See [docs/PLAN.md](docs/PLAN.md) and
[docs/DESIGN.md](docs/DESIGN.md).

## License

MIT
