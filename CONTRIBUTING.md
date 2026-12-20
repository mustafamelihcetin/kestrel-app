# Contributing to Kestrel

Thank you for looking in. Small contributions are as welcome as big ones.

## Translate Kestrel (no programming needed)

1. Copy [`lang/_template.json`](lang/_template.json) to `lang/<code>.json`, with the two-letter code of your language (`de`, `fr`, `es`…).
2. Write the translation after each English text. Leave `""` for anything you skip: Kestrel shows it in English, so a partial file is fine.
3. Keep placeholders such as `{0}`: they become numbers and names. You may change their order.
4. Open a pull request. The build checks the placeholders for you.

Keep the tone plain and calm: say what happens, avoid jargon, never alarm the reader.

## Teach it a program

* **What a startup program is:** one line in [`KnownEntries.cs`](src/Kestrel.Core/Startup/KnownEntries.cs) with the file name, what the program does, and whether turning it off at startup costs anything.
* **A cache folder to clean:** an entry in [`rules/cleanup.json`](rules/cleanup.json). Only folders a program rebuilds by itself, inside app data or temp. Never documents, saves, sign-ins or history.

Say in the pull request how you checked it.

## Code

Needs Windows 10/11 and the .NET 10 SDK.

```
dotnet build Kestrel.slnx
dotnet test Kestrel.slnx
```

* One change per pull request, in the style of the code around it. For anything large, open an issue first.
* Every change Kestrel makes to a PC must be the user's choice, written to History first and, where Windows allows it, undoable.
* New texts go through `Loc.T("English", "Türkçe")`; then run `python tools/make-lang-template.py`. If you don't speak Turkish, repeat the English text and say so.
* Warnings are errors. Add a test for what you fix.

## Report a problem

[Open an issue](../../issues/new/choose) with the Kestrel version (Settings › Care › About), the Windows version and what you did. Remove your name and private paths from screenshots and logs.

Security problems: see [SECURITY.md](SECURITY.md).
