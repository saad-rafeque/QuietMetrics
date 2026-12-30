# Testing and troubleshooting

[Back to README](../README.md)

This file explains how to reproduce checks. [VALIDATION.md](../VALIDATION.md) records the checks actually completed for the distributed build. Automated tests, independent code review and physical-device tests cover different failure modes; none is a certification that every Windows/hardware combination is bug-free.

## Build and run tests

Work from an extracted source folder. Exit a running copy before rebuilding its executable. Do not test from a read-only folder or inside a ZIP.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

$qmExe = Join-Path $PWD 'dist\QuietMetrics.exe'
$qmSelfTest = Start-Process -FilePath $qmExe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if ($qmSelfTest.ExitCode -ne 0) { throw 'Self-test failed. Read dist\self-test.txt.' }

$qmUiTest = Start-Process -FilePath $qmExe -ArgumentList '--ui-test' -WindowStyle Hidden -Wait -PassThru
if ($qmUiTest.ExitCode -ne 0) { throw 'UI test failed. Read dist\verification\ui-checks.txt.' }
```

These are GUI executables, so `Start-Process -Wait -PassThru` is used to wait reliably and inspect their exit codes. A passing process exits 0; a failed check exits nonzero. Do not judge completion solely from an old report file: inspect the process result and report timestamp. The self-test includes live Windows sampling and recovery waits, so it takes longer than the pure calculation checks.

### Self-test coverage

The `--self-test` mode covers:

- Percentage/rate/capacity formatting, bit conversion and rounding at unit boundaries.
- Invalid/unavailable/stale values and future timestamps.
- Preference normalization, independent copies, serialization, atomic save and corrupt-file fallback using a temporary settings directory.
- Grid positioning/swaps, clipping/overflow and randomized layout cases.
- Collision intervals, occupied-space policy, geometry freshness and randomized geometry cases.
- CPU arithmetic, counter rollback, actual elapsed-time rates and long scheduling gaps.
- Live CPU/RAM/storage/route sampling, pause/resume-handler behavior and repeated recovery.
- Demand changes, where hidden/unselected optional counters stop reporting.

Regression coverage changes as fixes are added. Read `Checks.cs`, `LayoutChecks.cs` and `CollisionChecks.cs` for the executable assertions rather than treating this list as a separate specification.

### UI/render checks

`--ui-test` uses clearly synthetic readings to render panels and icons and exercise layout/settings behavior. Output is under the executable's `verification` subfolder. Check `ui-checks.txt` and inspect the PNGs, especially after changing fonts, icon geometry, spacing, row fitting or WPF styles.

Typical artifacts include dashboard light/dark/stale states, settings tabs, an icon sheet and stacked strips at multiple DPI scales. Synthetic screenshot values are test fixtures, not measured performance of the test computer. Automated image bounds and distinct-icon checks do not replace a human inspection of the actual taskbar.

## Local diagnostics

From the portable folder, or use the `dist` path from the source folder:

```powershell
$qmDiagnostic = Start-Process -FilePath .\QuietMetrics.exe -ArgumentList '--diagnose' -WindowStyle Hidden -Wait -PassThru
if ($qmDiagnostic.ExitCode -ne 0) { throw 'Diagnostic collection failed.' }
Get-Content -LiteralPath .\diagnostics.json
```

The mode samples for approximately seven seconds, then writes `diagnostics.json` beside the executable. It records sampled values, each GPU with its temperature and the source of that reading, adapter/sensor descriptions, detected taskbar bounds and free gaps. It does not send the file anywhere. A numeric `null` indicates an unavailable diagnostic reading; it is not zero.

Run taskbar diagnostics in the same interactive Windows session where the issue occurs. A locked, remote, disconnected or noninteractive desktop can expose a different window tree or no normal taskbar. An empty taskbar list in that environment does not identify the same cause as an empty list on an unlocked local desktop.

Caught errors are written to `%LOCALAPPDATA%\QuietMetrics\errors.log`. Logs are bounded, and repeated sampling/locator errors are rate-limited. Preserve the entries around the failure time. No new exception in the log does not prove that a rendering or placement defect is absent.

## Startup, sleep and hibernate

CPU and throughput rates need two observations. At startup/resume, displaying a remembered rate or fake zero would be misleading. The strip stays hidden while the global snapshot is warming up, paused, recovering, delayed or stale; it appears when a fresh global sampling interval is live. The dashboard/tray remain available during recovery.

Once globally live, individual missing counters do not hide healthy readings. A network baseline still being collected shows **Wait**, no usable internet route shows **Offline**, and a failed/unsupported reading shows **N/A** on the strip. The dashboard retains an em dash for unavailable values. These states do not mean a measured zero rate. Address-change notifications refresh adapter discovery, preserving a valid rate baseline when the chosen adapter is unchanged. A real adapter change, rollback or full suspend/resume resets the applicable baselines.

Physical test procedure:

1. Start with CPU, RAM, upload and download enabled. Confirm the strip does not briefly show a partially warmed-up set of network dashes.
2. Start a known local/network workload and compare units against an independent monitor. Stop it and allow values to settle.
3. Sleep, then wake and unlock. Check that no pre-sleep throughput is displayed as current, the strip returns with fresh readings, and the dashboard history does not connect across the sleep gap.
4. Repeat using hibernate if supported on that device. Repeat with a longer suspension.
5. Repeat after session lock/unlock, network disconnect/reconnect, VPN adapter changes and changing Wi-Fi/Ethernet routes.
6. Confirm offline/error states are readable and reconnecting recovers without restarting the app.

Do these on a test machine when interrupting the system is acceptable. The automated suite invokes recovery logic and simulates long elapsed gaps; it does **not** physically hibernate the computer or validate firmware/driver behavior.

## Readings overlap another application

The strip cannot reserve native taskbar space. Its position depends on detected occupied bounds and must be revalidated as those bounds change.

Test with the actual programs implicated by the report, especially an embedded network meter or desk band:

1. Enable another taskbar meter. Confirm QuietMetrics chooses a different free area or hides if none exists.
2. Change that program's width/position and open, close or pin taskbar applications. Check that the strip moves or hides without covering their controls.
3. Resize the Windows taskbar where supported. Test auto-hide entering/leaving, centered/left taskbar alignment and fullscreen hiding both on and off.
4. Restart Explorer through normal Windows controls on a test session. Confirm the tray/strip recover after the shell returns.
5. Repeat with a long layout, large labels, multiple rows, extreme offsets and available secondary monitors at different DPI scales.

An intentional hide or overflow indicator in a crowded taskbar is safe behavior. Try reducing enabled readings, spacing, font size or empty grid columns if you want more to fit. Manual offsets are clamped to the free area and should never be used as an overlap workaround.

For a report, include a full-width taskbar screenshot and a diagnostic capture while the overlap is present. Name the other taskbar utility and version if known. Include Windows build, screen scale, alignment/auto-hide state, row count and selected metrics. A tightly cropped screenshot can omit the occupied bounds that explain the collision.

## Values differ from Task Manager

Compare simultaneous samples over several seconds rather than a single unsynchronized instant. Use the same network adapter, disk scope and units. One megabyte per second is eight megabits per second. Memory capacities use binary GiB; Task Manager commonly labels that scale GB. Pagefile usage is not committed memory, disk readings aggregate physical disks, and GPU is the busiest physical engine.

For CPU/RAM development verification, `verification/CounterComparison.cs` is a standalone reference-counter harness. From the source root:

```powershell
$qmCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$qmCompareSources = @(
    '.\verification\CounterComparison.cs', '.\src\Sampler.cs',
    '.\src\Native.cs', '.\src\GpuSensors.cs', '.\src\Settings.cs',
    '.\src\ReadingValidity.cs', '.\src\MetricLayout.cs', '.\src\CpuTemperature.cs'
)
& $qmCompiler /nologo /target:exe /out:verification\CounterComparison.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Management.dll $qmCompareSources
if ($LASTEXITCODE -ne 0) { throw 'Comparison harness build failed.' }
& .\verification\CounterComparison.exe | Set-Content -LiteralPath .\verification\counter-comparison.json -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw 'Comparison exceeded its configured tolerance; inspect matched samples.' }
```

The harness takes eight matched comparisons after baseline initialization, reports percentage-point differences and exits nonzero for its configured CPU/RAM tolerances. It also records CPU utility separately to expose semantic differences. It is a developer diagnostic, not a calibration certificate. Inspect the harness and matched sample timestamps, and do not assume a previous device's results for a new CPU, Windows build or load pattern. A warning about an unassigned optional dashboard flag can arise in this isolated harness because it does not instantiate the UI.

## Resource-use checks

Measure the normal executable with the dashboard closed and with the relevant taskbar metrics selected. Use a stable interval after warm-up and avoid including build/self-test work in the measurement.

```text
normalized CPU % = 100 × CPU-time delta / (wall-time delta × logical-processor count)
```

Record the interval, selected metrics, whether the dashboard was visible, Windows build, processor count, working set, private bytes and handle count. Compare the same conditions before and after a change. Working set fluctuates with Windows memory management; one instantaneous number is not a leak measurement. Repeat dashboard/settings open-close cycles and watch whether handles/private bytes keep increasing rather than settling.

Use CPU/RAM-only, network, disk/pagefile and GPU-selected configurations separately when isolating cost. GPU counter enumeration and external sensor providers can cost more than basic system-time/memory reads. No monitoring application has literally zero cost.

## Release checklist

1. Build without compiler errors and investigate warnings.
2. Pass both automated modes and inspect altered rendered states.
3. Perform the affected live workflow, including startup/recovery and the collision reproducer for this release.
4. Check settings save/cancel, startup path, single-instance wake and clean exit.
5. Record the actual platform, checks, observations and remaining physical-device gaps in `VALIDATION.md`.
6. Package from the tested build. Check both archive contents and the executable SHA-256 against `BUILD.txt`.
7. Extract each archive to a separate folder: run the portable executable and rebuild the source package.

Independent review should inspect the final changes and tests. Do not label an internal independent review as external certification or promise that a passing test suite eliminates every possible bug.
