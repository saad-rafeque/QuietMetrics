# Contributing to QuietMetrics

Contributions are welcome. Everyone taking part is expected to follow the [code of conduct](CODE_OF_CONDUCT.md).

QuietMetrics has two separate applications in one repository:

| | Windows | Linux |
| --- | --- | --- |
| Source | `src/` | `linux/` |
| Language | C# 5 on .NET Framework, with WPF and Windows Forms | JavaScript (GJS), as a GNOME Shell extension |
| Guide | [Developer guide](docs/DEVELOPMENT.md) | [Linux guide](linux/README.md) |

## Report a problem

[Open an issue](https://github.com/saad-rafeque/QuietMetrics/issues/new/choose) with the version and the steps to reproduce it. Remove account names, device names and private file paths from logs and screenshots. Report security vulnerabilities [privately](SECURITY.md).

## Make a change

Fork the repository and create a branch from `main`. For a large change, open an issue first to agree on the approach.

**Windows**, on 64-bit Windows with .NET Framework 4.8:

1. Run `.\build.ps1` in PowerShell.
2. Start `.\dist\QuietMetrics.exe` to try the change. Exit that copy before rebuilding.
3. Run `.\package.ps1` to build and run both test suites. The [testing guide](docs/TESTING.md) lists the reports and the checks that need a real desktop.

**Linux**, on GNOME 46:

1. Run `gjs -m linux/tests/run.js` to test the calculations, sensors and updater. The [Linux guide](linux/README.md#test) lists the packages it needs.
2. Run `./linux/package.sh`, then install `dist/QuietMetrics-linux.zip` as described in the [Linux guide](linux/README.md#install) to try the change.

## Open a pull request

- Describe the visible change and how you tested it. State what you could not test.
- For a sensor or rate change, include the units, the source of the value and the behavior after sleep.
- For a layout change, include the screen scale and a screenshot.
- Never show an unknown reading as zero or as an estimate.
- Do not commit generated files or local diagnostics.

The automated Windows and Linux checks run on every pull request, and the Windows check must pass before merging. Contributions are accepted under the [MIT License](LICENSE).
