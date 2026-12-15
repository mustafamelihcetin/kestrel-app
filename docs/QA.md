# Kestrel — QA report (v1.13)

How Kestrel was checked before release, and what is still open.

## Automated (191 tests, `dotnet test`)

| Area | What is verified |
|---|---|
| Startup parsing | Quoted / unquoted / rundll32 / `\SystemRoot` command lines; bare names found in System32 and PATH |
| StartupApproved | Enabled/disabled flag format and timestamp, Run → Run32 mapping |
| Classification | Windows / Microsoft / signed / unsigned / missing; no Windows driver or task falsely reported missing; a "Microsoft" company name in an unsigned file outside admin-only folders counts as unsigned |
| Failure paths | Registry backup of a missing key fails and leaves no file; empty or foreign `.reg` files are not backups; undo refuses a backup changed after it was made; two processes writing one History keep both records; a record taken back after a failed change never returns; admin-task starts can only open a page; a folder swapped for a junction after the scan is not followed; offline site data is kept until looked at |
| Actions (end to end) | Disable → undo, delay → logon task created → enable removes it, leftover removal → undo, missing programs can't be delayed |
| Journal | Survives reload; a damaged file is kept aside, never silently lost |
| Registry restore | DWORD, string, binary restored exactly; values and keys that did not exist are removed again |
| Registry care | Fix exports a `.reg` backup and undo imports it; nothing under Windows/WindowsApps is ever judged |
| Cleanup | Age and pattern rules, files in use skipped, root folder kept, junctions/symlinks never followed, no rule touches Documents or Desktop |
| Leftovers | Name normalisation, confidence levels, publisher folders never above Low, protected folders never offered |
| Tweaks | Apply → undo restores the exact previous state; catalog ids unique; admin flag matches HKLM keys |
| Boot | Event 100/101 parsing, culprit ranking |
| Health | Score 0–100, every deduction has a reason |
| Palette | WCAG 2.2 AA contrast for all text colours on light and dark surfaces |
| Performance | Full startup scan < 3 s |
| Machine-wide (admin) | HKLM tweak, HKLM Run entry, a real probe service (off → on, delay → normal), HKLM registry fix + undo, admin-only boot log — run on GitHub's elevated runners |
| Updates | Release tag parsing and version comparison |

## Measured on a real PC

| Target (ISO/IEC 25010, see DESIGN.md) | Result |
|---|---|
| Cold start < 1.5 s | 0.54–0.75 s (Release) |
| Startup scan < 3 s | met (327 entries) |
| No data loss | every change journaled before it is made; undo verified in tests |

## Accessibility (ISO 9241-171, WCAG 2.2 AA)

* UI Automation audit of all 10 pages: every enabled interactive element has a name (only the
  scroll bar's internal page buttons have none, which is standard).
* Keyboard: Tab order is rail → admin → page content; read-only details are not tab stops;
  Ctrl+1…9 jump to sections, F5 rescans, Enter/Backspace drill in the disk map.
* Visible focus ring on list rows, navigation and switches.
* Colour is never the only signal: every status has an icon and a word.
* High contrast: palette switches to system colours. Dark and light themes checked
  (`--theme light|dark` forces a theme for testing).
* Banners are polite live regions and never time out.

## Responsive

Checked at 760, 900, 1200 and 1400 px: the rail collapses to icons below 1280 px, the detail pane
moves under the list, cards go 4 → 2 → 1 columns, filters wrap.

## v1.1 hardening

* Unexpected errors are caught, logged to `%LocalAppData%\Kestrel\errors.log`, and shown
  without closing the app.
* One Kestrel per user; a second launch brings the first window forward (also when the first one
  runs elevated).
* Follows Windows' **Text size** setting up to 225 %; screenshot-checked at 175 %.
* Kestrel's scheduled tasks repair their path if Kestrel is moved or reinstalled.
* The menu can be opened on any window width with ☰, and the choice is remembered; the admin
  button has a shield icon and an explanation.
* Default Startup filter "Programs you installed" hides Microsoft's own tasks and services.
* Installer: per-user, no admin prompt, self-contained; verified install → run → uninstall
  leaves no files or Uninstall entry.

## v1.4

* **Open as admin without asking** (Care): a highest-privilege task for the current user, created
  with one UAC prompt; normal starts and "Restart as admin" go through it. Refused unless Kestrel
  is in Program Files, and refused if the task points at a different exe than the one running.
  Registration/removal is tested on elevated CI; the prompt-free start itself can't be automated
  (it needs a real UAC approval once) and was reasoned, not observed.
* Installer defaults to all users (Program Files); in-app updates keep the install's scope.
* Modern title bar: content extends into the caption, Windows draws its own buttons and Snap.
* Overview loading state: spinning ring and one sentence instead of a "0" score and empty buttons.
* Window size, position and maximised state are remembered (verified: 1000×650 at 150,120 and
  maximised both restored).

## v1.3 updates without a server

* Releases are built and published by GitHub Actions when a `v*` tag is pushed (installer +
  portable exe); hosting is GitHub Releases, free.
* Kestrel asks GitHub for the latest release at most once a day (switch in Care › About, on by
  default) or when "Check for updates" is pressed. "Update now" downloads the installer — only
  from this repository's releases — and runs it silently; Kestrel restarts by itself.
* Verified live: v1.2 found, installer downloaded (48.7 MB) and installed silently.

## v1.2 UI/UX audit

Every page was reviewed against "an ordinary user must understand it and not be scared by it".

* **Switches** are a custom control: mouse, keyboard and screen readers go through one path, and
  a switch only changes after the change really happened. Verified with UI Automation: one press
  → applied and journaled; second press → exactly as before.
* Tweaks that were already on before Kestrel (or set elsewhere) can now be turned off: Kestrel
  returns them to the Windows default, undoable from History.
* **Cleanup** is grouped as *Recommended* (ticked) and *If you like*, each with one calm sentence
  based on what was found (7 MB of blue-screen dumps → "small, better kept"; 30 GB shader cache →
  "games rebuild it, first launch a little slower"). Empty and admin-only items wait in a closed
  section. A visible promise: Downloads, Documents, Desktop and Pictures are never touched (also
  a test).
* **Boot** shows the typical (median) boot; boots that waited at the sign-in screen are clipped
  and marked ↑ instead of flattening the chart.
* "Unsigned" is a neutral badge with a one-line explanation, not a warning.
* The menu opens on any width (☰); the admin button has a shield and a tooltip.

## Bugs found and fixed during QA

* Bare program names (`explorer.exe`, `conhost.exe`) were reported as missing files.
* Scheduled tasks with COM handlers and drivers without ImagePath were reported as missing.
* A single unreadable service key made the whole service scan fail.
* "Google" folders were offered as leftovers of Google Chrome.
* App Paths under `C:\Windows\SystemApps` looked missing because of access rules.
* Deleting an already-deleted task threw.
* A delayed service stayed delayed after "Start normally".
* Screen-reader toggles flipped a switch without applying the setting.
* A tweak that was already on could not be switched off.
* (CI, admin) Tweaks that created a registry key left it behind after undo.
* (CI) A task deleted during a scan ended the whole scheduled-task scan.
* A normal launch crashed while an elevated Kestrel was running.
* NVIDIA's 30 GB shader cache was pre-selected for cleaning (it causes game stutter) — now opt-in.
* Disk map waited for a whole drive before showing anything — now progressive and cached.

## Known limits

* Detailed boot culprits need admin (Windows keeps them in an admin-only log).
* Changes to machine-wide entries need "Restart as admin".
* Admin paths are verified in CI, not by hand on this PC.
* Not code-signed yet, so SmartScreen will warn on first run.
