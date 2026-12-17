# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## What gets signed

Only Kestrel release binaries (the installer and the portable exe) built by this repository's GitHub Actions workflow (`.github/workflows/release.yml`) from the public source code, when a version tag is pushed. Nothing built on a personal machine is ever signed.

## Team

- Committer, reviewer and approver: [mustafamelihcetin](https://github.com/mustafamelihcetin)

Every signing request is approved by hand. Two-factor authentication is required on GitHub and SignPath for everyone with access.

## Privacy

Kestrel collects no personal data. It connects to the internet only to check GitHub for a newer version (can be turned off) and, unless turned off, to send anonymous crash reports (app version, Windows version, error type and code location, with names and folders removed). See [PRIVACY.md](PRIVACY.md).
