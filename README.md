# QuietMetrics

[![Latest release](https://img.shields.io/github/v/release/saad-rafeque/QuietMetrics)](https://github.com/saad-rafeque/QuietMetrics/releases/latest)
[![Windows build and tests](https://github.com/saad-rafeque/QuietMetrics/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/saad-rafeque/QuietMetrics/actions/workflows/windows.yml)
[![Linux tests](https://github.com/saad-rafeque/QuietMetrics/actions/workflows/linux.yml/badge.svg?branch=main)](https://github.com/saad-rafeque/QuietMetrics/actions/workflows/linux.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

QuietMetrics is an open-source system monitor for the Windows taskbar and the GNOME top bar on Linux. It shows CPU, memory, GPU, temperature, disk and network readings without opening a window.

<img src="docs/images/taskbar-strip.png" width="440" alt="CPU, memory, upload and download readings on the Windows taskbar, beside the clock">

<img src="docs/images/dashboard-dark.png" width="390" alt="QuietMetrics dashboard with CPU and memory trends, network rates, disk activity, pagefile, and CPU and GPU temperature">

*Top: the Windows app on a test computer. Bottom: the Windows dashboard with sample readings.*

## Download

| | Windows | Linux |
| --- | --- | --- |
| **Requires** | Windows 10 or 11, with .NET Framework 4.6.2 or later | GNOME 46, the version in Ubuntu 24.04 |
| **Download** | [QuietMetrics-portable.zip](https://github.com/saad-rafeque/QuietMetrics/releases/latest/download/QuietMetrics-portable.zip) | [QuietMetrics-linux.zip](https://github.com/saad-rafeque/QuietMetrics/releases/latest/download/QuietMetrics-linux.zip) |
| **Install** | Extract to a permanent folder and open **QuietMetrics.exe** | [Four steps](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/README.md#install) |
| **Guide** | [Windows guide](docs/WINDOWS.md) | [Linux guide](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/README.md) |

The files are not code-signed, so Windows may show a warning. [Verify a download](https://github.com/saad-rafeque/QuietMetrics/blob/main/SECURITY.md#release-verification) with the published SHA-256 checksums.

## Features

- **Readings:** CPU, memory, swap, GPU load, CPU and GPU temperature, disk, storage and network.
- **Graphics cards:** NVIDIA and AMD on both systems, and Intel on Windows where the driver reports a temperature.
- **Layout:** choose which readings appear, their order, size, spacing and position. Windows supports up to four rows.
- **Details on click:** recent trends, video memory, fan speed and power, where the hardware reports them.
- **Updates:** a notice when a new version is available. Nothing installs without a click.
- **Privacy:** no account and no telemetry. The apps contact only GitHub, for updates and the optional CPU temperature setup on Windows.

A reading that is missing or out of date is marked as unavailable. It is never estimated or shown as zero.

## Known limitations

- CPU and GPU temperatures on Windows have not yet been confirmed on physical hardware. Compare them once with another tool and [report any difference](https://github.com/saad-rafeque/QuietMetrics/issues/new/choose).
- CPU temperature on Windows needs a [one-time setup](docs/WINDOWS.md#cpu-temperature) that installs a signed driver.
- The Linux version has been checked with NVIDIA cards, but not with a physical AMD card.

The [validation record](VALIDATION.md) lists what has and has not been tested.

## Documentation

| Document | Contents |
| --- | --- |
| [Windows guide](docs/WINDOWS.md) | Setup, readings, temperatures, updates and removal |
| [Linux guide](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/README.md) | Installation, settings, sensor sources and updates |
| [Configuration reference](docs/CONFIGURATION.md) | Every Windows setting, default and JSON field |
| [Developer guide](docs/DEVELOPMENT.md) | Windows architecture, metric definitions and source map |
| [Testing and troubleshooting](docs/TESTING.md) | Test commands, diagnostics and problem solving on Windows |
| [Distribution guide](docs/DISTRIBUTION.md) | Packages, release process and licensing |
| [Validation record](VALIDATION.md) | Completed checks and their limits |
| [Changelog](https://github.com/saad-rafeque/QuietMetrics/blob/main/CHANGELOG.md) | Changes in each version |

## Build from source

**Windows**, on 64-bit Windows with .NET Framework 4.8:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The result is `dist\QuietMetrics.exe`. There are no NuGet dependencies.

**Linux**, from a clone of this repository:

```sh
./linux/package.sh
```

The result is `dist/QuietMetrics-linux.zip`.

## Contributing and support

- [Report a problem or suggest a feature](https://github.com/saad-rafeque/QuietMetrics/issues/new/choose)
- [Contributing guide](https://github.com/saad-rafeque/QuietMetrics/blob/main/CONTRIBUTING.md) and [code of conduct](https://github.com/saad-rafeque/QuietMetrics/blob/main/CODE_OF_CONDUCT.md)
- [Report a security vulnerability privately](https://github.com/saad-rafeque/QuietMetrics/security/advisories/new)

## License

QuietMetrics is released under the [MIT License](LICENSE). Icons and the PawnIO modules keep their own licenses, listed in the [distribution guide](docs/DISTRIBUTION.md#licensing).
