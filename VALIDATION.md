# Validation record

This page records what has been checked for QuietMetrics 1.2.0, and what has not. For each release, `BUILD.txt` in the Windows archives records the executable's version, SHA-256 and test results.

## Summary

| Area | Status |
| --- | --- |
| Calculations, layout, recovery and rendering on Windows | Passed, automated |
| Taskbar display and every layout setting, on Windows Server 2022 and 2025 desktops | Passed, automated |
| Update from an older build to the published release on Windows | Passed, automated |
| Calculations, sensors and updater on Linux | Passed, automated |
| Update from 1.2.0-beta.2 to the published release on Linux | Passed in a GNOME 46 session without a screen, not on a physical computer |
| GPU temperature on Linux with physical NVIDIA cards | Checked on one computer |
| GPU temperature on Linux with a physical AMD card | **Not tested** |
| GPU temperature on Windows with a physical card | **Not tested** |
| CPU temperature on Windows with a physical processor | **Not tested** |
| Several screens, vertical taskbars, physical sleep and hibernation | **Not tested** |

## Automated tests on Windows

The release script runs the built executable with both test switches. It writes BUILD.txt and creates the archives only when both suites exit successfully.

- Self-tests cover 2,000 seeded taskbar gap cases against an independent pixel occupancy model, embedded meters, fully occupied bars, negative coordinates, conditional stacking repair, fullscreen handling, freshness and 1,000 randomized grid layouts.
- Sampling tests exercise live Windows counters, genuine zero readings, stale data, network adapter changes, reconnect notification bursts, counter rollback, sleep-length gaps, optional metric demand, unit formatting, settings persistence and recovery from invalid JSON.
- UI tests render light and dark dashboards and the actual strip renderer at 100%, 125%, 150% and 200% DPI. They exercise settings previews, cancel, positioning controls, every selectable metric, all metric icons and the embedded application icon.

## Trial on live taskbars

`verification/DesktopTrial.cs` runs the built app on the live taskbars of Windows Server 2022 (the Windows 10 taskbar) and Windows Server 2025 (the Windows 11 taskbar) at 1920 × 1080. It opens and closes apps and the Start menu, maximizes a window, changes display scaling to 125%, 150% and 175%, and drives every Appearance, Layout and Metrics control through the real Settings window. It then saves, restarts the app and compares. The workflow fails if the strip hides, moves by itself, leaves the taskbar, covers the clock, or does not follow a setting.

Before the fixes in 1.2.0-beta.2 it showed: the strip disappearing for up to 0.8 seconds when apps opened or closed; larger text shrinking the icons; Left and Center meaning the middle of one gap; readings scattered after a row change; empty space for hidden readings; and tips covering the clock.

For updates, the trial starts a build labelled 0.0.1-beta.1 and waits. The notice for the newest published version must appear without being asked, stay until it is answered and leave the keyboard with the app in use. **Later** must close it, the dashboard must keep offering the update, and one click must install and start the new version. A second copy must update with GitHub's API blocked, through the release feed.

For CPU temperature, it turns the feature on through Settings. PawnIO installed, its signed module loaded, and the service ran, but these virtual machines answer the temperature registers with zero. The setup reported that and removed the driver, service and files. A stand-in for the service then checks the display and that a stopped service leaves no old value. **No CPU temperature has been read on a physical Windows computer yet.** The runners also have Windows test signing on, so driver loading under normal signing rules is not covered.

Windows 10 and 11 themselves, more than one screen, vertical taskbars and other taskbar tools were not part of this trial. While Start or Search is open, Windows draws the taskbar over the strip.

## GPU temperature

Six audit findings were reproduced by checks that failed on Windows Server 2022 before the fixes and pass after them: truncated strip values, strip text scaled twice for DPI, tooltips that could not appear, WPF panels without per-monitor scaling, a reset after bunched timer ticks, and a disk dropout when the dashboard opened. The checks stay in the UI test.

Structure sizes were compared with the published NVIDIA and AMD headers and the documented Windows layout. CI also runs the NVIDIA and AMD library calls against stand-in drivers (`verification/FakeDrivers.c`), which covers calling conventions, layouts, PCI matching and the three AMD Overdrive generations, but not a real driver. **No GPU temperature has been read on physical hardware in Windows yet**: the build machine has no GPU. NVIDIA, AMD and Intel cards all need a check against Task Manager on a real computer.

## Linux

The [Linux tests](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/tests/run.js) run on Ubuntu 24.04 for every change. They cover the calculations, sensor parsing, process cleanup and updater. A second check reads this repository's live release list.

## Measurements from version 1.1.0

These were recorded on one Windows 11 computer with a 1920 × 1080 display at 125% scale. They have not been repeated for 1.2.0.

- An eight-interval comparison of the CPU and RAM sampler against independent Windows PDH counters measured maximum differences of 0.453 and 0.00157 percentage points respectively. It did not compare all metrics. See the source package's verification/CounterComparison.cs to repeat the measurement.
- In a 22-second local observation of the running release with the panels closed, total-machine CPU averaged 0.444%, working set was 60.6 MiB and private memory was 40.0 MiB. These depend on machine, shell activity and enabled metrics.

### Overlap with another taskbar meter

On the affected desktop the external network meter had a visible child window inside Explorer's taskbar. The previous scanner looked for top-level overlays. Its strip at horizontal pixels 1211–1368 intersected the external meter at 1285–1391. The updated scanner includes embedded child windows, reserves their bounds and padding, and checks native geometry before displaying the strip. It can restore the strip above Explorer when the shell changes the window stacking order.

With both meters enabled, all 24 observations found both windows visible. QuietMetrics measured 157 × 49 physical pixels at (1108, 1025). The other meter measured 106 × 40 at (1285, 1030). Horizontal clearance was 20 pixels in every observation. A separate ten-second check returned fresh placement data on all 40 samples.

### Startup and resume

Global warm-up, stale readings and delayed samples keep the strip hidden until a fresh live interval. Individual unavailable counters then show N/A without hiding other readings. Offline identifies an absent route. Wait identifies a new network rate baseline. Zero traffic is shown as zero only when measured across a valid interval.

A separate sampler harness reproduced a failure in an intermediate fix by issuing an address-change notification during each of five consecutive sampling intervals. All five intervals lost their network baseline even with an unchanged adapter. After correcting the cache invalidation, the same five intervals stayed live. Additional checks exercised pause, resume, initial baseline suppression, generation change, restoration after the next interval and stale snapshot rejection. These checks invoked the sampler transitions used by the application's power-event handlers. No physical hibernation or system-wide freeze was performed.

## Limits

Taskbar geometry can change between checks. When a full taskbar, fullscreen preference, auto-hide transition or unavailable Explorer provider prevents safe placement, the tray icon and dashboard remain accessible. A provider that stays unresponsive can prevent fresh geometry until Explorer recovers or the app is restarted.

The [testing guide](docs/TESTING.md) explains how to repeat these checks and report a result.
