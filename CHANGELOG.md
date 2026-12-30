# Changelog

Notable changes in each version. The files and full notes are on the [releases page](https://github.com/saad-rafeque/QuietMetrics/releases).

## [1.2.0](https://github.com/saad-rafeque/QuietMetrics/releases/tag/v1.2.0) (2026-12-30)

### Added

- Linux version for the GNOME top bar.
- GPU temperature for NVIDIA, AMD and Intel, with fan speed, power and video memory where the driver reports them.
- CPU temperature. On Windows this is an optional one-time setup that installs a signed driver.
- Updates inside the app, with a notice when a new version is available.

### Fixed on Windows

- Readings flickered or disappeared when apps opened or closed.
- Alignment and offset did not use the whole taskbar.
- Text and icon size changed each other, and rows filled out of order or left gaps.
- Tooltips did not appear, and later covered the clock.
- Panels ignored the scale of each screen, and long values were cut off.
- Readings could reset without cause, and disk activity could drop out.

### Pre-releases

- [1.2.0-beta.2](https://github.com/saad-rafeque/QuietMetrics/releases/tag/v1.2.0-beta.2) (2026-12-30)
- [1.2.0-beta.1](https://github.com/saad-rafeque/QuietMetrics/releases/tag/v1.2.0-beta.1) (2026-12-30)

## [1.1.1](https://github.com/saad-rafeque/QuietMetrics/releases/tag/v1.1.1) (2026-12-03)

First public release, for Windows.

- Eleven readings covering CPU, memory, pagefile, GPU, disk, storage and network.
- Transparent taskbar strip with a grid of up to four rows and placement on each screen.
- Detection of occupied taskbar space, including embedded network meters.
