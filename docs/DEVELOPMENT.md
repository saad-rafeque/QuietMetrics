# Developer guide

[Back to README](../README.md)

## Build environment

Use the source archive on 64-bit Windows 10/11. The project deliberately uses the C# compiler and desktop assemblies supplied with .NET Framework; there is no solution file, SDK project, package restore or NuGet dependency.

`build.ps1` expects:

```text
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll
```

.NET Framework 4.8 is recommended. The `v4.0.30319` directory name is normal for later .NET Framework 4.x installations too. Build with Windows PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script creates `dist`, compiles and runs the icon generator, then compiles every `src\*.cs` file into an optimized AnyCPU GUI executable with the DPI-aware manifest and embedded icon. Compiler warning level is 4. The generated icon is a build asset; running the app does not require loose SVG or ICO files.

Close any running copy before overwriting that same executable. If compiler/runtime files are missing, repair the Windows/.NET Framework installation rather than downloading individual DLLs from unrelated sites. Python 3 is optional, only for `import_icons.py`.

The Framework compiler accepts the older C# language supported by the installed compiler. Existing code follows C# 5-era syntax. Avoid modern syntax and APIs unless the build environment is deliberately migrated. If migrating to an SDK project, retain STA startup, DPI settings, WPF/WinForms references, embedded icon name, native struct layouts and the existing tests.

## Architecture and source map

| File | Responsibility |
| --- | --- |
| `Program.cs` | Entry point/CLI, per-user single instance, UI lifecycle, tray, window coordination, power/session/network events, save/preview |
| `Sampler.cs` | One-second sampling, immutable-by-convention published snapshots, baselines, demand-driven counters, route selection and sensor worker |
| `ReadingValidity.cs` | Freshness, interval continuity, CPU and rate calculation validation |
| `GpuSensors.cs` | GPU enumeration, temperature/fan/power, NVIDIA and AMD driver fallbacks, hardware-monitor sensor filtering |
| `CpuTemperature.cs` | Shared-memory block of the temperature service, LibreHardwareMonitor and Core Temp readers, sensor choice |
| `CpuDriver.cs` | PawnIO access, Intel and AMD registers, the Windows service and its setup |
| `Notice.cs` | The app's own message window for updates and setup results |
| `Native.cs` | Windows interop declarations and PDH counter wrapper |
| `Settings.cs` | Preferences, persistence/startup/logging, metric catalog, value formatting |
| `MetricLayout.cs` | Placement normalization, swaps, grid measurement and overflow fitting |
| `Taskbars.cs` | Taskbar discovery coordination, accessibility scanning, fresh-space publication, fullscreen detection |
| `CollisionGeometry.cs` | Native taskbar/obstacle geometry and free-interval calculation |
| `TaskbarStrip.cs` | WinForms layered taskbar window, layout/drawing cache, transparent bitmap render, tooltips and hit areas |
| `Dashboard.cs` | WPF dashboard, metric cards, details and bounded recent-history graphs |
| `SettingsForm.cs` | Appearance/Layout/Metrics/Behavior tabs and transactional preview/save/cancel |
| `LayoutEditor.cs` | Grid drag-and-drop, keyboard/button movement, presets and positioning controls |
| `GlassWindow.cs` | Shared WPF glass window, theme resources, controls and animation |
| `Theme.cs` | Windows theme preferences and GDI colors/fonts |
| `Symbols.cs` | Shared vector geometry rendered into WPF and GDI icons |
| `AppBrand.cs` | Embedded application icon loading for tray, executable and panels |
| `AssemblyInfo.cs` | Product, assembly and file version metadata |
| `Checks.cs` | Self-test entry point, live sampler checks and diagnostics |
| `CollisionChecks.cs` | Collision geometry/policy regression checks |
| `UpdateButton.cs` | Check, answer and install button in the dashboard and settings |
| `Updater.cs` | Release check, checksum verification and executable replacement |
| `UpdateChecks.cs` | Version order, channel, tampering and replacement checks |
| `GpuChecks.cs` | Native structure sizes, sensor units, adapter matching and a live probe |
| `CpuChecks.cs` | Temperature registers, service hand-over, monitor formats and driver modules |
| `AuditChecks.cs` | Independent regressions from the audit: strip widths, DPI, tooltips, baselines |
| `LayoutChecks.cs` | Grid normalization, swapping, measurement and randomized checks |
| `UiChecks.cs` | Synthetic panel/icon/strip rendering and interaction checks |
| `Layout.cs` | Older one-row fitting helper retained with its regression checks |
| `verification/IconBuilder.cs` | Generates the pulse ICO at multiple sizes |
| `verification/CounterComparison.cs` | Standalone paired CPU/RAM comparison harness |
| `assets/icons` | Vendored Material Symbols SVGs (Rounded, weight 600) |
| `import_icons.py` | Converts those SVGs into the generated geometry table in `Symbols.cs` |
| `app.manifest` | Normal-user execution and per-monitor DPI declarations |

The main executable includes the test entry points. The independent comparison harness is not launched during normal operation. Do not ship its local measurements as if they were universal benchmark results.

## Data flow and concurrency

```text
Windows counters/APIs → Sampler → latest Snapshot → MonitorContext
                                               ├→ tray text
                                               ├→ taskbar strips
                                               └→ dashboard + bounded history

Windows geometry/accessibility → TaskbarLocator → fresh free areas → strips
Settings draft → preview copies → render/sample preferences
Save → normalized copies + atomic JSON replacement
```

The STA entry point hosts a WPF application/message loop and WinForms tray/transparent windows. A WinForms UI timer normally checks for updates every 250 ms. Sampling uses a separate thread-pool timer, normally once per second. A gate prevents overlapping sampler ticks. The sampler publishes one latest snapshot instead of queuing every sample; a delayed UI therefore cannot replay a backlog as current data. Published objects should be treated as immutable.

Power/session notifications can arrive away from the UI thread. Pause/resume flags and generation numbers invalidate old work. The publication lock prevents an in-flight pre-reset sample replacing a post-reset snapshot. An interval above 2500 ms resets rate baselines; a timer callback less than 250 ms after the previous one is skipped. Freshness is based on `GetTickCount64`; network rate intervals use `Stopwatch` ticks. Wall-clock timestamps are display metadata.

The UI keeps at most 60 recent snapshots and clears history across sampling generations. Graph drawing breaks across discontinuities. CPU, pagefile and disk counters use separate queries, so a counter that is missing on a computer cannot reset the others. PDH queries are disposed when no longer demanded, and failed query creation/reading uses bounded retry timing. A sensor query runs on at most one background worker; stale/old-generation results cannot become a new reading. WMI enumeration requests have a timeout, but shutdown does not wait indefinitely for an unresponsive provider.

The taskbar locator uses one background accessibility worker, event-triggered invalidation and periodic native checks. Avoid moving UI Automation work onto the UI thread or creating unlimited replacement threads when a provider stalls. Invalid geometry must not be reused indefinitely.

`ReadingValidity.StripReady` gates strip visibility independently from dashboard rendering. The snapshot must be fresh and globally `Live`; global warm-up, pause, recovery and delayed states hide the strip. Individual unavailable counters do not hide healthy metrics after the global interval is ready. A newly selected network interface can show `Wait` until its own rate baseline is ready; no route shows `Offline`, and unavailable readings show `N/A` on the strip. The dashboard keeps its unavailable-value presentation. This prevents global startup/resume placeholders without making one unsupported counter hide the whole monitor indefinitely.

## Metric definitions

Internally, rates and capacities are bytes; percentages are floating-point percentages. `double.NaN` means unavailable, never zero. Formatting happens at the UI boundary. Number formatting follows the current culture; serialized preference field names remain fixed.

### CPU

For systems with up to 64 active logical processors, `GetSystemTimes` returns cumulative idle, kernel and user times. Kernel includes idle. For two valid samples:

```text
total_delta = kernel_delta + user_delta
CPU % = 100 × (total_delta − idle_delta) / total_delta
```

Reject counter rollback, zero total time and idle deltas larger than total. Systems with more than 64 logical processors use the `Processor Information(_Total)\% Processor Time` PDH counter. Do not switch to CPU utility without documenting the changed semantics and revalidating against the intended Windows view.

### RAM and storage

`GlobalMemoryStatusEx` supplies physical total and available memory:

```text
used = total_physical − available_physical
RAM % = 100 × used / total_physical
```

Storage uses `DriveInfo.TotalSize` and `TotalFreeSpace` for the selected ready fixed drive. Validate `0 ≤ free ≤ total` before publishing either value. Display capacity scales by 1024 through KiB/MiB/GiB; it does not use the decimal network scale.

### Pagefile and physical disks

English PDH paths are added with `PdhAddEnglishCounter`, avoiding a dependency on localized counter names:

```text
\Paging File(_Total)\% Usage
\PhysicalDisk(_Total)\% Idle Time
\PhysicalDisk(_Total)\Disk Read Bytes/sec
\PhysicalDisk(_Total)\Disk Write Bytes/sec
```

Disk activity is `clamp(100 − idle_percentage, 0, 100)`. It is aggregate disk activity, not a selected volume's used-capacity percentage or a selected physical disk's busy time. Pagefile percentage is the paging-file counter, not `GlobalMemoryStatusEx` commit totals. Rate counters require two successful collections. Native status, finite value and nonnegative value checks precede publication.

### Network

Ask Windows for the best interface to `1.1.1.1`, falling back to `2606:4700:4700::1111` for IPv6. These are routing-table queries, not outbound traffic or an internet-connectivity test. Read cumulative sent/received bytes from the chosen active non-loopback interface:

```text
bytes_per_second = (current_bytes − previous_bytes) / elapsed_seconds
bits_per_second = bytes_per_second × 8
```

Reject rollback, zero/too-short intervals and intervals longer than 2.5 seconds. An adapter switch creates a new baseline. Adapter discovery is cached for 15 seconds while the route remains stable. The route is checked on sampling ticks. Network-address notifications invalidate adapter discovery, while a continuing sample from the same adapter retains its baseline. An actual adapter change or counter rollback needs a new baseline; unrelated virtual-adapter notifications must not repeatedly suppress valid rates. A route may select a VPN; local traffic on the interface is counted too. No default route is not a measured zero-byte rate.

### GPU

Collect `\GPU Engine(*)\Utilization Percentage`. Group per-process instances by their `luid_...` physical-engine identity, sum each group's process contributions, select the largest engine value and clamp to 0–100. Require valid PDH status and two samples. The native counter-array allocation is bounded and always released. Unsupported drivers/counters remain unavailable. Collection runs when GPU is selected or the dashboard is visible.

### GPU temperature

`KernelGpu` enumerates adapters with `D3DKMTEnumAdapters2`, skips software, indirect, display-only and compute-only ones, and requests `KMTQAITYPE_ADAPTERPERFDATA`. Temperature and power arrive in tenths. Drivers leave unsupported values at zero, so zero becomes `NaN`. Accept only temperatures above 0 and up to 150 °C.

For an NVIDIA or AMD adapter that Windows has never reported, `GpuProbe` opens the driver's own library: `nvml.dll`, or `atiadlxx.dll` through the Overdrive interface that the card supports. Match results by PCI bus and device, never by list position. Do not poll these libraries when Windows already answers: that can keep a laptop GPU awake. The last fallback is the hardware monitor's `GPU Core` sensor, used only when one GPU of that vendor exists.

Reads run every two seconds on at most one background worker and expire after six seconds. Reset the state with the other baselines. `Snapshot.GpuTemp` is the hottest adapter; `Snapshot.Gpus` holds all of them. Video memory in use comes from `\GPU Adapter Memory(*)\Dedicated Usage`, joined by adapter LUID, while details are visible.

### CPU temperature

Reading the sensor needs a kernel driver, and PawnIO admits only administrators. The app runs without those rights, so `CpuService` reads for it as a Windows service and publishes one value in the shared memory block `Global\QuietMetrics-CpuTemperature`. Users can read that block; nothing can be sent to the service. A reading older than eight seconds counts as missing.

- **Intel:** `TjMax` (MSR 1A2h) minus the package readout (1B1h), asked on each processor package, or the hottest core (19Ch) without a package sensor.
- **AMD family 17h, 19h and 1Ah:** register 59800h, with the range shift and model offsets of Linux `k10temp`. Hold `Global\Access_PCI` while reading, as other monitors do.
- Reject zero, all-ones and out-of-range values. Never use an ACPI thermal zone: it often isn't the processor.

`CpuSetup` runs elevated. It installs PawnIO from its official release after checking a fixed SHA-256, and runs the service from `Program Files`, where only administrators can replace the file. To move to a newer PawnIO, change the address and hash together. `assets/pawnio` holds the signed modules and their license.

Without the service, `MonitorServer` reads LibreHardwareMonitor's local web server, `CoreTemp` its shared memory, and WMI serves older monitors.

### Hottest sensor

Use every temperature that a running hardware monitor supplies. Drop limits and margins such as `Distance to TjMax`, which rise as the CPU cools, then display the highest value and its label. The application does not install or start those providers. A running monitor is asked every three seconds while its values are needed. Without one, the app looks again every 10 seconds with the dashboard open and every 30 seconds otherwise. The reading's age uses query-start time so a slow response cannot appear newly measured.

### Formatting

Network and disk rates use decimal prefixes; memory/storage use binary prefixes. Near a unit boundary, rounding can promote a value into the next unit (`999500 B/s` → `1 MB/s`) before rendering, preventing a misleading four-digit value from overflowing a reserved rate width. Unsupported and stale readings remain distinct from measured zero.

## Taskbar placement

The strip is a layered, non-activating tool window drawn with `UpdateLayeredWindow`. It does not appear as an extra taskbar application button. The dashboard/settings have the branded application icon, and the tray icon remains the control point when the strip is hidden.

Native geometry locates `Shell_TrayWnd` and `Shell_SecondaryTrayWnd`, the notification area and foreign taskbar overlays. It inspects descendant windows too: some applications embed a child window inside Explorer's taskbar rather than exposing a separate top-level overlay. Custom desk bands and foreign embedded windows must consume space even when they are absent from an accessibility button query. Shell container geometry is fingerprinted so changing bounds invalidate the previous layout.

Accessibility supplies occupied app-button/control rectangles. Occupied spans are clipped to the bar, padded, merged and subtracted from the available interval. `StripPlacement` aligns the strip to the whole taskbar, applies the offset and takes the nearest gap that fits, closing up columns before it leaves a reading out. Native checks normally run every 500 ms, accessibility has a one-second fallback, and relevant window events request coalesced scans with a minimum 250 ms spacing. Published geometry expires after 2500 ms rather than remaining authoritative after a hung provider. Before placement, a lightweight native check verifies that the proposed rectangle still avoids native obstacles. While geometry is being measured again, `TaskbarForm.Hold` keeps the strip where it is for up to three seconds unless something covers that spot; hiding it on every scan made it flicker. While Start or Search is open, Windows lifts the taskbar above all normal windows and `EnumWindows` leaves it out, so `CollisionScene` looks it up by class. If Explorer rises above the strip, z-order is repaired when needed rather than forced on every UI tick.

The overlay design has an inherent boundary: Windows does not reserve this free area for QuietMetrics. Another program can move into it after a check. Native revalidation and invalidation reduce that race; on uncertainty, hiding is preferable to drawing over controls. A provider that does not expose its visible bounds or a shell that draws multiple widgets into one inaccessible surface can prevent precise placement. Vertical and very small taskbars have less usable space. Keep physical Windows taskbar, mixed-DPI, auto-hide and shell-modification cases in the release test matrix.

## Add or modify a metric

1. Choose a stable ID. Add a `Catalog.Items` entry and short name in `Settings.cs`.
2. Add the snapshot value with an unavailable default. Keep its unit explicit.
3. Implement collection in `Sampler.cs`, preferably demand-driven. Validate native status, time window and value; define reset/dispose behavior.
4. Add formatting in `Catalog.Value`. Never convert an unknown reading to zero merely to fill the UI.
5. Add a grid preset position/order in `MetricLayout.cs`; ensure old settings normalize correctly.
6. Add or reuse a licensed SVG and its mapping in `import_icons.py`, then regenerate `Symbols.cs` if necessary.
7. Reserve a suitable maximum display width in `StripDrawing`. Test boundary values, labels, rows and DPI scaling.
8. Add dashboard presentation only if useful; preserve hidden/minimized demand control.
9. Extend meaningful calculation/recovery/layout/UI regressions and update the metric definitions and configuration reference.

Changing only `Snapshot` or only a dashboard label is insufficient: selection, normalization, rendering, validity and recovery must agree on the metric's behavior.

## Icons and styling

Run `python .\import_icons.py` after changing vendored SVGs or their mapping. It is an offline generator that rewrites the `Paths` dictionary in `Symbols.cs`. Inspect the resulting diff, rebuild and run `--ui-test`. In particular, SVG paths starting with relative moves must remain correct when combined. Keep all third-party notices.

`verification/IconBuilder.cs` creates the separate pulse app icon at 16, 20, 24, 32, 48, 64, 128 and 256 pixels. `build.ps1` embeds it both as the Win32 icon and the managed `QuietMetrics.AppIcon` resource. Avoid replacing only one of these and reintroducing a generic panel/taskbar icon.

WPF resources live primarily in `GlassWindow.cs`; the taskbar's GDI theme lives in `Theme.cs`. Shared metric vectors keep both renderers visually consistent. Respect Windows animation/transparency preferences and high contrast. Dispose GDI pens, fonts, bitmaps, DCs and selected native objects correctly, including exception paths.

## Debugging and change workflow

Build, run `--self-test`, run `--ui-test`, inspect changed render artifacts, then exercise the affected live Windows flow. Use `--diagnose` for an observable snapshot and `%LOCALAPPDATA%\QuietMetrics\errors.log` for caught errors. Logs rotate by truncation after exceeding about 256 KB; absence of an exception does not prove correct geometry or sampling.

Tests are compiled into the GUI executable, so use `Start-Process -Wait -PassThru` to collect completion and exit status. Full commands and manual cases are in [TESTING.md](TESTING.md). For debugger symbols, a developer can make a local debug-build variant with `/debug+` and `/optimize-`; the supplied release build uses `/optimize+` and does not ship a PDB.

Keep preference compatibility, immutable publication and disposal invariants intact. Do not add external network traffic, privileged drivers, shell injection or startup behavior without making that change explicit to users. Update the validation record with what was actually tested on the resulting executable, and recreate release archives only after tests finish.
