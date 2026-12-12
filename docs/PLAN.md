# Kestrel — plan

Kestrel shows everything that starts with Windows — not only the Run keys Task Manager lists, but
scheduled tasks, services, drivers, Winlogon hooks and image hijacks — and keeps the PC tidy with
safe, reversible maintenance.

## Principles

1. **See everything, explain everything.** One inventory of every autostart location, each entry
   classified (Windows / signed / unsigned / missing file) and explained in plain words.
2. **Measure, don't guess.** Boot times come from the Diagnostics-Performance event log
   (event 100 = boot summary, 101–110 = what slowed it down).
3. **Nothing is destroyed.** Disabling uses the same `StartupApproved` flag Task Manager uses,
   tasks are disabled not deleted, services go to *Manual*. Every change is written to a journal
   and can be undone one by one or all at once.
4. **Honest registry care.** Microsoft does not support registry cleaners (KB2563254). Kestrel only
   removes provable leftovers (a value pointing to a file that no longer exists) and exports a
   `.reg` backup first.
5. **Preview before clean.** Cleaners are declarative rules; the user sees categories and sizes
   before anything is removed.
6. **No ads, no telemetry, no resident service.**

## Prior art and what we take from it

| Tool | Method | Kestrel |
|---|---|---|
| Sysinternals Autoruns | ~20 autostart locations, signature check | Same depth, plus plain-language notes and risk class |
| Task Manager | `StartupApproved` flags, reversible | Same mechanism, extended to tasks/services, with a journal |
| Diagnostics-Performance log | Boot duration and degradation events | Boot timeline and culprits |
| BleachBit | Declarative cleaners, preview | Declarative rule set in code, preview first |
| Bulk Crap Uninstaller | Many program sources, leftover confidence | Leftover finder with evidence |
| privacy.sexy | Every tweak has an apply + revert script | Every tweak is `Apply`/`Revert`/`IsApplied` |
| WinUtil / SophiApp | Curated tweaks, repair tools | Curated, labelled tweaks and a repair hub |
| WizTree / WinDirStat | Fast scan, treemap | Disk map |

## Modules

| Module | What it does |
|---|---|
| Overview | Health score, last boot time, reclaimable space, one-click maintenance |
| Startup | Unified inventory; disable / delay / enable; details (signature, path, source) |
| Boot | Boot-time history and the entries Windows blamed |
| Cleanup | Rule-based cleaners with preview (temp, caches, crash dumps, dev caches, recycle bin) |
| Disk map | Biggest folders under a drive or folder |
| Apps | Installed programs, uninstall, leftovers |
| Registry | Safe leftover rules with `.reg` backup |
| Tweaks | Privacy, performance, gaming, updates; risk-labelled; apply/revert |
| Repair | SFC, DISM, network reset, icon cache, Windows Update cache |
| Schedule | Weekly maintenance as a visible scheduled task |
| History | Journal of every change, undo |

## Architecture

```
src/Kestrel.Core   pure logic: models, providers, journal, rules, scoring (testable)
src/Kestrel        WPF UI (net10.0-windows, Fluent theme, EN/TR)
tests/Kestrel.Tests
```

* Providers (`IAutostartSource`) read one autostart location each.
* Every change is an `ChangeRecord` in the journal (`%LocalAppData%\Kestrel\journal.json`) with
  what to do to undo it.
* Admin-only operations ask for elevation by restarting Kestrel elevated; scanning does not.
* Local data never enters the repository.

## Roadmap

| Version | Scope |
|---|---|
| v0.0 | Docs, icon, solution skeleton, design tokens, navigation shell, CI |
| v0.1 | Startup inventory, disable/delay/enable, history and undo |
| v0.2 | Boot analysis, overview and health score |
| v0.3 | Cleanup and disk map |
| v0.4 | Apps, leftovers, registry |
| v0.5 | Tweaks, repair, schedule |
| v1.0 | Accessibility pass, QA, release build — see [QA.md](QA.md) |

All milestones shipped.
