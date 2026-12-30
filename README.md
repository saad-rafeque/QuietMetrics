# QuietMetrics

See CPU, RAM, GPU load and temperature, swap, disk and network activity directly on the taskbar (Windows) or top bar (Linux).

## Choose your system

| | Windows 10 or 11 | Linux |
| --- | --- | --- |
| Where it shows | On the taskbar | In the GNOME top bar |
| Works with | Any edition with .NET Framework 4.6.2 or later | GNOME 46, the version in Ubuntu 24.04 |
| File | `QuietMetrics-portable.zip` | `QuietMetrics-linux.zip` |
| Guide | [Start here](#start-here) | [Linux guide](linux/README.md) |

**[Download the latest release](https://github.com/saad-rafeque/QuietMetrics/releases/latest).** The rest of this page covers the Windows app. The [Linux guide](linux/README.md) covers the Linux version.

## On Windows

Stack upload over download, put CPU beside RAM, or arrange any of the thirteen readings across up to four rows. Click the transparent strip for a dashboard with recent trends.

[Download the Windows portable ZIP](https://github.com/saad-rafeque/QuietMetrics/releases/latest/download/QuietMetrics-portable.zip) · [Release notes](https://github.com/saad-rafeque/QuietMetrics/releases) · [Contributing](https://github.com/saad-rafeque/QuietMetrics/blob/main/CONTRIBUTING.md)

<img src="docs/images/dashboard-dark.png" width="390" alt="QuietMetrics dark dashboard with CPU and memory trends, network rates, disk activity, pagefile, and CPU and GPU temperature">

*Dashboard preview with sample readings.*

## Start here

1. Extract **QuietMetrics-portable.zip** to a permanent, writable folder. Do not run it from inside the ZIP.
2. Open **QuietMetrics.exe**. The dashboard opens and a green pulse icon appears in the notification area. Windows may put that icon in the tray's hidden-icons menu.
3. Click the taskbar readings or tray icon to open the dashboard. Right-click either for **Settings**, **Task Manager**, or **Exit QuietMetrics**.
4. In **Settings → Metrics**, choose the readings to display. In **Layout**, arrange them. Changes preview immediately; **Save changes** keeps them, and **Cancel** restores the previous settings.

The application targets Windows 10/11 desktop systems with .NET Framework. A normal Windows 10/11 installation generally already has the required desktop components; no SDK or NuGet package is needed to run it. The supplied build script requires 64-bit Windows with the .NET Framework 4.x compiler and WPF assemblies. .NET Framework 4.8 is the recommended development environment. Administrator rights are needed only for the optional [CPU temperature](#cpu-temperature) setup. See [development setup](docs/DEVELOPMENT.md) for exact compiler paths.

The executable is unsigned. A downloaded copy can trigger Windows reputation checks. The source archive and build instructions are supplied for inspection and rebuilding; the app has no installer. The optional [CPU temperature](#cpu-temperature) setup adds a driver and a small service, and only after you agree.

## Documentation

| Document | Contents |
| --- | --- |
| [Configuration reference](docs/CONFIGURATION.md) | Every setting, grid behavior, defaults, JSON fields, startup, reset and removal |
| [Developer guide](docs/DEVELOPMENT.md) | Build, architecture, source map, data flow, threading, formulas, adding metrics and editing icons |
| [Testing and troubleshooting](docs/TESTING.md) | Test commands, diagnostic files, startup/resume checks, overlap checks, resource measurements and bug reports |
| [Distribution guide](docs/DISTRIBUTION.md) | Portable and source packages, updates, privacy, contents and licensing notes |
| [Validation record](VALIDATION.md) | Results and limits of the checks performed for this build |

## Customize the taskbar

**Appearance** controls text size, icon size, horizontal spacing, horizontal offset and short labels. The strip has a transparent background; the Windows taskbar shows through. Panels follow Windows' system theme, transparency and animation preferences. Native glass is used where the OS supports it, with a styled fallback elsewhere.

**Layout** provides a drag-and-drop grid, arrow controls, one to four rows, horizontal and vertical spacing, left/center/right alignment, and horizontal/vertical offsets. Dropping a reading onto an occupied cell swaps their positions. The **Stacked pairs** preset puts CPU over RAM beside upload over download. The **Single row** preset restores a horizontal strip. More rows reduce the rendered text and icon size as needed to fit the taskbar's height. Rows and columns without a visible reading take no space.

**Metrics** has independent switches for all thirteen taskbar readings:

| Reading | Short label | Meaning |
| --- | --- | --- |
| CPU usage | CPU | System CPU busy-time percentage |
| RAM usage | RAM | Physical memory used as a percentage of physical memory available to Windows |
| Swap (Windows pagefile) | SWP | Windows paging-file usage percentage |
| GPU utilization | GPU | Busiest physical GPU engine across available adapters |
| CPU temperature | CPU° | Processor temperature in °C, after a [one-time setup](#cpu-temperature) |
| GPU temperature | GPU° | Hottest GPU temperature that a display driver reports, in °C |
| Disk activity | DSK | Aggregate physical-disk activity derived from idle time |
| Disk read speed | R | Aggregate physical-disk bytes read per second |
| Disk write speed | W | Aggregate physical-disk bytes written per second |
| Storage used | USED | Used capacity on the selected fixed drive |
| Storage free | FREE | Free capacity on the selected fixed drive |
| Network upload | UP | Bytes or bits sent per second on the selected route's interface |
| Network download | DN | Bytes or bits received per second on that interface |

### CPU temperature

Windows gives normal apps no accurate CPU temperature, so this reading needs a one-time setup. Open **Settings → Behavior** and choose **Turn on…**, or click **N/A · turn on…** in the dashboard. After you agree and Windows asks for administrator permission, QuietMetrics:

- downloads the official installer of [PawnIO](https://github.com/namazso/PawnIO), a signed open-source driver, and checks it against a fixed SHA-256;
- copies itself to `Program Files\QuietMetrics` and adds the **QuietMetrics CPU temperature** service, which reads only this temperature.

If the sensor doesn't answer, everything is removed again. **Turn off…** in the same place removes the service. PawnIO stays, because other apps may use it; uninstall it in Windows under Apps.

- **Supported:** Intel Core and Xeon processors from about 2010, and AMD Ryzen, Threadripper and EPYC. Others show **N/A**, never an estimate.
- **Games:** some anti-cheat systems object to hardware drivers. FACEIT blocked PawnIO versions before 2.1; the setup installs 2.2.
- **Without the setup:** a running LibreHardwareMonitor with its web server on (**Options → Remote Web Server → Run**) or Core Temp also supplies the reading.

**Not yet confirmed on a real Windows PC.** The setup was tested on virtual machines, which have no sensor. Compare it once with another tool, and [report any difference](https://github.com/saad-rafeque/QuietMetrics/issues/new/choose).

### GPU temperature

Not yet confirmed on a real graphics card in Windows. Compare it once with Task Manager and report any difference.

NVIDIA, AMD and Intel GPUs are read through Windows, the same source as Task Manager's GPU temperature. If Windows has no reading for an NVIDIA or AMD card, QuietMetrics asks the library installed with that card's display driver. No administrator rights, extra software or sensor driver are needed. Many integrated GPUs report no temperature; those show **N/A** rather than an estimate. A running hardware monitor can fill that gap when the computer has one GPU of that vendor.

With several GPUs, the taskbar shows the hottest, and the dashboard numbers them by PCI slot so identical cards can be told apart. The dashboard adds video memory, and fan speed and power where the driver reports them. Hover the row to see every GPU and where its temperature came from.

The dashboard's **Hottest sensor** row covers the whole computer and needs LibreHardwareMonitor, OpenHardwareMonitor or Core Temp running. It ignores limits and thermal margins that they publish as temperatures.

**Behavior** controls fullscreen hiding, optional startup with Windows, network units, the storage drive and screens. An empty screen selection follows the primary screen. Each chosen screen needs a Windows taskbar. If none of the saved screens is present, QuietMetrics falls back to the primary screen. With no metrics selected, the tray icon remains available.

## Placement and recovery

QuietMetrics finds free taskbar space and keeps the strip within that space. Offsets cannot force readings outside a detected safe gap. When a full layout will not fit, it closes up the columns first, then shows the columns that fit with an overflow indicator, or hides the strip if there is no usable room. While the Start menu or Search is open, Windows draws its taskbar over every other window, so the readings disappear until you close it. The dashboard remains accessible through the tray icon.

The strip is a separate overlay and does **not** reserve room from Windows. Taskbar buttons, notification controls and other taskbar overlays can change while it is running. Geometry checks, event notifications and accessibility scans update placement; unknown or stale geometry is treated conservatively. See [the collision design and limits](docs/DEVELOPMENT.md#taskbar-placement) and [overlap troubleshooting](docs/TESTING.md#readings-overlap-another-application).

On startup, resume, session reconnect or a long sampling interruption, rate counters need a fresh baseline before they can report a current rate. The strip stays hidden during global warm-up/recovery and returns on a fresh live sampling interval. Individual missing counters do not then hide healthy readings: the strip uses **Wait** for a network baseline in progress, **Offline** for no usable route, and **N/A** for unavailable readings. QuietMetrics does not substitute zero for an unknown rate or reuse a pre-hibernate rate. The tray/dashboard remain available during recovery. See the [startup display policy and checks](docs/TESTING.md#startup-sleep-and-hibernate).

Sampling normally runs once per second. Rates use measured elapsed time, not an assumed one-second interval. Readings older than three seconds are not presented as current. Clock/date changes do not make old readings fresh because freshness uses monotonic uptime. The dashboard holds at most 60 samples in memory; no historical database is written.

## Understanding differences from Task Manager

Compare the same metric, device, units and sampling interval. Two applications refreshing at different times can legitimately show different instantaneous values.

- **Network:** `1 KB/s = 8 Kbps`. QuietMetrics uses decimal network units: `1 KB = 1,000 bytes`. A Task Manager graph labelled Mbps must be compared with bits/s, or converted. The selected interface includes local-network traffic and can be a VPN interface.
- **Memory/storage:** capacities use explicit binary units: `1 GiB = 1,073,741,824 bytes`. Windows often labels this scale “GB.” Percentages do not depend on the display unit.
- **Swap:** the Windows paging file is not total committed memory, the commit limit, or the complete virtual address space.
- **Disk:** activity and speed aggregate physical disks. Task Manager's selected-disk page describes one device, so it need not match an aggregate.
- **GPU:** the displayed value is the busiest engine, not a sum of all engines. It depends on Windows GPU performance-counter and driver support.
- **GPU temperature:** Task Manager shows the selected GPU; QuietMetrics shows the hottest one. A tool that shows the hot spot reads higher than the main GPU temperature.
- **CPU:** QuietMetrics measures CPU busy time. CPU utility metrics, different averaging windows and different Task Manager views can produce different values. The [developer guide](docs/DEVELOPMENT.md#metric-definitions) records the calculation.

Unknown, unsupported or failed readings are shown as unavailable rather than fabricated. A permanently unavailable GPU or pagefile counter is not proof that the rest of the app has stopped.

## Build and verify

Clone this repository or extract **QuietMetrics-source.zip**, then build from its root directory.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script produces `dist\QuietMetrics.exe`, including the application icon. There are no NuGet dependencies. Python is optional and needed only when regenerating vector icon geometry from vendored SVG files.

| Argument | Action |
| --- | --- |
| no argument | Start and open the dashboard; a second instance opens the existing dashboard |
| `--background` | Start with the dashboard closed, as used by Windows startup |
| `--exit` | Request a clean exit of the current user's running instance |
| `--update` | Install a newer release without opening the app; exits 0 when installed, 2 when already current, 1 on failure |
| `--cpu-setup`, `--cpu-remove` | Turn CPU temperature on or off; needs an administrator. Exits 0 when done, 3 for an unsupported processor, 10 when Windows must restart, 11 when the sensor gives no reading, 1 on failure |
| `--self-test` | Run calculation, configuration, layout, collision and sampler recovery checks |
| `--ui-test` | Render/check panels, icon geometry, layout and preview/cancel behavior with synthetic readings |
| `--diagnose` | Collect a short local diagnostic snapshot including taskbar geometry |

These are separate modes; pass only one mode flag at a time. Tests and diagnostics write next to the executable, so use a writable extracted folder. See [Testing](docs/TESTING.md) for commands that wait for completion and check exit codes.

## Files, privacy and removal

Settings are stored per user in `%LOCALAPPDATA%\QuietMetrics\settings.json`, and errors in `errors.log` in that folder. “Portable” means there is no installer; settings are not kept beside the executable. Optional startup uses the current user's `QuietMetrics` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

There is no telemetry, account, packet capture or external monitoring service. The update check described below is the only thing the app requests from the internet. Route selection asks Windows for a route; it does not send a probe to the destination. Diagnostics are local and may identify your adapter, screens, paths and system configuration, so inspect them before sharing. Source and release packages should exclude your saved settings, logs and machine-specific diagnostic captures.

### Updates

About once a day, QuietMetrics asks GitHub whether a newer release exists and shows a notification. Click it, or choose **Install update** in the tray menu, to install. The app downloads the release over HTTPS, compares it with the published SHA-256 checksum, replaces its own executable and restarts. Nothing installs without your click. Turn the check off in **Settings → Behavior**. A beta copy is also offered later betas; a stable copy is not.

To update by hand, exit QuietMetrics before replacing the executable. Keep the folder path stable if startup is enabled. If you move the folder, disable and re-enable startup after launching from the new path. To remove the app, disable startup, exit, delete its extracted folder and optionally delete `%LOCALAPPDATA%\QuietMetrics`.

## Assets and licensing

Lucide SVG icons are vendored in `assets/icons`; their ISC license and notices for Feather-derived icons are in `assets/LUCIDE-LICENSE` in the source package and `LUCIDE-LICENSE` in the portable package. Keep those notices with redistributed copies. The application pulse icon is generated from `verification/IconBuilder.cs`.

The original application code is released under the MIT license in `LICENSE`, allowing use, modification and redistribution subject to its notice requirements. Icon assets retain their separate licenses. See [distribution and licensing](docs/DISTRIBUTION.md#licensing).

No desktop monitor can promise zero overhead, fresh values while Windows is frozen, or compatibility with every shell modification and hardware driver. This project includes automated checks and a validation record so changes can be reviewed and tested against clear behavior.
