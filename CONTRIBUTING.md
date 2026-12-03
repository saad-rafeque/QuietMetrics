# Contributing to QuietMetrics

QuietMetrics is a C# desktop app for Windows. The [developer guide](docs/DEVELOPMENT.md) maps the sampler, taskbar placement, strip renderer and settings UI to their source files.

## Make a change

1. Fork the repository and create a branch from `main`.
2. On a 64-bit Windows machine with .NET Framework 4.8, run `.\build.ps1` from PowerShell.
3. Start `.\dist\QuietMetrics.exe` to try the change. Exit that copy before rebuilding it.
4. Run `.\package.ps1` to build and run both test suites. The [testing guide](docs/TESTING.md) lists the reports and the checks that need a real desktop.
5. Open a pull request describing the user-visible change, how you tested it and any hardware or shell configuration it depends on.

For sampler changes, include the units, baseline and expected behavior after resume. For placement or UI changes, include your taskbar alignment, display scaling and a cropped screenshot when useful. Keep local diagnostics and generated binaries out of commits.

## Report a problem

Open a bug report with the release version and a short reproduction. Include expected and observed behavior. Review diagnostic output for account names, device names and private file paths before attaching it. Feature requests are welcome through Issues.
