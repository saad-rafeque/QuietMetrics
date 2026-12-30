# Distribution and maintenance

[Back to README](../README.md)

## Packages

**QuietMetrics-portable.zip** is for running and sharing the application. It contains:

```text
QuietMetrics.exe
BUILD.txt
README.md
VALIDATION.md
LICENSE
LUCIDE-LICENSE
PAWNIO-MODULES.md
PAWNIO-MODULES-LICENSE.txt
docs/*.md
docs/images/dashboard-dark.png
```

**QuietMetrics-source.zip** is the editable project. It contains:

```text
README.md
VALIDATION.md
BUILD.txt
LICENSE
build.ps1
package.ps1
app.manifest
import_icons.py
src/*.cs
assets/QuietMetrics.ico
assets/LUCIDE-LICENSE
assets/icons/*.svg
assets/pawnio/*
verification/*.cs
docs/*.md
docs/images/dashboard-dark.png
CONTRIBUTING.md
SECURITY.md
```

The source package does not require the portable package to compile. Build outputs are generated into `dist`. The root `BUILD.txt` describes the executable distributed alongside that source release, rather than promising every subsequent rebuild has identical bytes.

The dashboard preview uses sample readings. User settings, error logs, diagnostic JSON and desktop captures are excluded from release packages.

## Create a release

From the source root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

The script builds, runs `--self-test` and `--ui-test`, stops on a failing exit code, creates `dist\BUILD.txt` with the version and executable SHA-256, then writes both ZIPs from an explicit file list. It prints archive SHA-256 values after packaging. Existing ZIPs of those names are replaced.

If the current executable has already been built and inspected:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1 -UseCurrentBuild
```

`-UseCurrentBuild` skips compilation, **not** verification. Use it only when `dist\QuietMetrics.exe` corresponds to the source you intend to release. It still reruns both test modes. Update `VALIDATION.md` before packaging; the script does not invent a validation report or automatically certify manual checks.

Set the release version in `src/AssemblyInfo.cs` and `app.manifest`. Tag the tested commit and attach both ZIPs and the generated `SHA256SUMS.txt` to its GitHub release.

### Publish an update

1. Set the version, such as `1.2.0` or `1.2.0-beta.2`, in `src/AssemblyInfo.cs` and `app.manifest`.
2. Add the notes as `.github/release-notes/v<version>.md` and commit.
3. Push the tag `v<version>`, or publish a release with that new tag on GitHub's [release page](https://github.com/saad-rafeque/QuietMetrics/releases/new). The workflow adds the notes and files.

The `Publish release` workflow builds, tests and publishes, then checks that an older build can update itself from the result. A `-beta.N` version becomes a pre-release and never replaces the stable download link. Installed copies show a notice within about six hours.

The updater needs `QuietMetrics-portable.zip` and `SHA256SUMS.txt` under those exact names. It trusts HTTPS and this repository, so protect the GitHub account with two-factor authentication: whoever can publish a release here can update every copy.

## Verify a received copy

Extract to a writable folder, then compute the executable's hash:

```powershell
Get-FileHash -LiteralPath .\QuietMetrics.exe -Algorithm SHA256
Get-Content -LiteralPath .\BUILD.txt
```

The hash should match `BUILD.txt`. This checks agreement with the bundled manifest; authenticity still depends on obtaining the archive/hash from a trusted sender. The app is unsigned. For a source review, inspect the C# files, build script and asset notices, then rebuild locally.

## Updates and startup

The app announces new versions and installs one after a click. To update by hand instead, exit through the tray menu before replacing `QuietMetrics.exe`. Settings live in `%LOCALAPPDATA%\QuietMetrics`, so replacing the portable executable normally preserves them. Back up `settings.json` before testing a modified build.

Keep the application folder path stable if **Start with Windows** is enabled. If moving it, disable startup, exit, move, launch from the new location and enable startup again. The Run entry points to an absolute executable path; merely copying the folder does not update it.

Only one normal instance runs for the current username within a Windows session. Opening another copy wakes the existing dashboard instead of applying that copy's code. Exit the old instance before testing a rebuilt version. CLI test/diagnostic modes run independently and do not constitute replacement of the running monitor.

## Privacy and local data

The application has no telemetry endpoint, account system, upload function, web UI, or packet capture. Its update check is an ordinary web request to GitHub, and the optional CPU temperature setup downloads the PawnIO installer from GitHub. It reads local Windows counters and geometry. Network route selection queries the Windows routing table without sending probe traffic. Sensor integration reads a hardware monitor already running on the same computer.

Local settings can reveal monitor device names and drive choices. Diagnostics/logs can reveal Windows version, adapter/sensor names, filesystem paths, exceptions and current utilization. Review and redact them before sharing a bug report. Do not place a user's `%LOCALAPPDATA%\QuietMetrics` folder inside a release ZIP.

## Licensing

Original QuietMetrics application code and accompanying documentation are under the **MIT license** in `LICENSE`, with the notice `Copyright (c) 2026 QuietMetrics contributors`. Keep its copyright and permission notice with redistributed copies or substantial portions, including modified versions.

Lucide-derived metric icons have separate ISC terms and notices for Feather-derived icons in `assets/LUCIDE-LICENSE` (copied to `LUCIDE-LICENSE` in the portable archive). Preserve that complete notice file. The application pulse icon is generated by this project's `verification/IconBuilder.cs`.

No external service subscription or paid runtime package is required. The signed PawnIO modules in `assets/pawnio` are embedded in the executable under the LGPL 2.1; keep their notice and license text. The PawnIO driver is not bundled; users download it from its author. Optional hardware monitors are not bundled either; its own distribution terms apply if a downstream distributor chooses to include it separately. The Microsoft framework and Windows components are operating-system dependencies, not copied into these archives.

## Maintaining a fork

Keep a versioned change history for source modifications and preserve the notices. Document any metric semantics, minimum-Windows requirements, startup behavior or data-collection behavior that changes. Re-run tests and affected physical-device checks, update the validation record, bump version metadata and package the final source alongside the final executable.

A practical bug report includes the app version/hash, Windows build, configuration, reproducible steps, expected/actual behavior and relevant local diagnostic/log excerpt. Do not bundle private machine state by default. For collaborative development, initialize a version-control repository after extracting the source and exclude `dist`, ZIPs and machine-specific diagnostic artifacts from routine commits.
