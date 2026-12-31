# Configuration reference

[Back to README](../README.md)

Open **Settings** from the tray/strip context menu or dashboard. Changes preview immediately, except startup, which is applied only on **Save changes**. **Cancel**, or closing the settings window, restores the settings active when it opened. Saving uses a temporary file and atomic replacement.

## Appearance

| Control | Range/default | Behavior |
| --- | --- | --- |
| Text size | 7–18 pt; default 9 | Preferred size; the taskbar height and row count set the maximum |
| Icon size | 14–28 px; default 18 | Preferred size; the taskbar height and row count set the maximum |
| Space between metrics | 0–48 px; default 14 | Column gap; same setting as Layout's horizontal spacing |
| Move left / right | −2000 to +2000 px; default 0 | Offset from the alignment, then moved to the nearest free space anywhere on the taskbar |
| Show short labels | Default off | Adds CPU, RAM, SWP, GPU, GPU°, CPU°, DSK, R, W, USED, FREE, UP or DN beside its icon |

Text, icon and spacing dimensions scale with taskbar DPI. Position offsets are screen pixels. Preferred font/icon sizes remain saved when the renderer temporarily reduces their size to fit a short taskbar.

## Layout

The grid supports **one to four rows and thirteen columns**. Readings occupy aligned cells; placement must remain inside a detected free taskbar area.

1. Enable readings in **Metrics**.
2. Open **Layout** and choose the row count.
3. Drag a reading to a cell. Horizontal scrolling exposes additional columns. An empty `+` cell is a drop target; it does not enable a metric.
4. Alternatively, select a tile and use the on-screen arrows, or keyboard arrow keys while the grid has focus.
5. Adjust spacing, alignment and offsets, then save.

Dropping onto an occupied cell swaps positions. Each metric retains a saved position while disabled. Choosing a row count fills that many rows with the visible readings, in their current order. Invalid or duplicate positions loaded from JSON are normalized into unique cells.

| Control | Range/default |
| --- | --- |
| Rows | 1–4; default 2 |
| Horizontal spacing | 0–48 px; default 14 |
| Vertical spacing | 0–16 px; default 2 |
| Position on the taskbar | Left, Center, Right of the whole taskbar; default Right |
| Move left / right | −2000 to +2000 px; default 0 |
| Move up / down | −40 to +40 px; default 0. Only as far as the taskbar height allows |

**Stacked pairs** resets positions to CPU/RAM in column 1, upload/download in column 2, GPU usage/temperature in column 3, swap/disk activity in column 4, disk read/write in column 5, storage used/free in column 6, and CPU temperature in column 7. Only enabled metrics appear. **Single row** uses the same order across one row. Presets do not change metric selection.

Each column uses the width required by its widest enabled metric. Rows and columns without an enabled metric take no space. Layouts wider than the free area close up their columns first, then show whole columns that fit plus an overflow indicator; a very narrow safe area hides the strip.

## Metrics

Default selection: CPU, RAM, upload and download. The thirteen identifiers are:

```text
cpu ram cputemp page gpu gputemp disk read write used free up down
```

The `Metrics` array and checkbox order do not determine positions; `Placements` does. The whole-computer "Hottest sensor" is dashboard-only because it needs a separate hardware monitor and includes a sensor name.

Disk, pagefile, storage and GPU collection runs when those values are selected or needed by the visible dashboard. GPU temperature is read every two seconds while it is selected or the dashboard is visible. CPU temperature comes from the [optional service](WINDOWS.md#cpu-temperature). Hardware-monitor sensors are queried while the dashboard is visible, or when a selected CPU or GPU temperature has no other source. CPU, RAM and network remain part of normal sampling even if their tiles are disabled.

## Behavior

- **Hide in fullscreen:** on by default. Hides the strip for a foreground window covering the monitor. Disabling it does not disable protection against other overlays and taskbar controls.
- **Start with Windows:** off for a fresh installation. Saving creates a current-user Run entry with the full executable path and `--background`. This setting installs no service or scheduled task.
- **Check for updates automatically:** on by default. Asks GitHub shortly after start and then every six hours. A new version shows a small notice above the notification area that stays until you answer; **Later** brings it back in three days or at the next start. The button in the dashboard, and **Check now** beside the installed version, check at any time and install a newer version. Nothing installs without a click.
- **CPU temperature:** turns the [optional driver and service](WINDOWS.md#cpu-temperature) on or off. Not part of the saved settings.
- **Network units:** default `KB/s · MB/s` (bytes); the alternative uses `Kbps · Mbps` (bits). Disk speeds remain bytes/s.
- **Storage drive:** defaults to the Windows system drive. Select a local fixed drive. This affects storage used/free, not the aggregate physical-disk counters.
- **Screens:** no selection follows the primary screen. If none of the saved screens is available, the primary screen is used. A selected screen needs its own Windows taskbar to host readings.

## Settings file

Location:

```text
%LOCALAPPDATA%\QuietMetrics\settings.json
```

Exit the app before manually editing this file. Back it up first. An unreadable/corrupt file falls back to defaults; the next save writes valid settings. Unknown or duplicate metric IDs are removed and numeric settings are clamped.

| JSON property | Type | Meaning |
| --- | --- | --- |
| `Metrics` | String array | Enabled metric IDs |
| `Screens` | String array | Windows device names, e.g. `\\.\DISPLAY1` |
| `NetworkUnits` | String | `bytes` or `bits`; invalid values become `bytes` |
| `Drive` | String | Chosen drive root, e.g. `C:\` |
| `CheckForUpdates` | Boolean | Automatic update check |
| `HideFullscreen` | Boolean | Fullscreen hiding |
| `StartWithWindows` | Boolean | Saved preference; actual Run entry is authoritative on launch |
| `Offset` | Integer | Horizontal offset |
| `FontSize` | Integer | Preferred text size |
| `Spacing` | Integer | Horizontal column gap |
| `ShowLabels` | Boolean | Short metric labels |
| `IconSize` | Integer | Preferred icon size |
| `LayoutRows` | Integer | Number of rows |
| `RowSpacing` | Integer | Vertical row gap |
| `VerticalOffset` | Integer | Vertical offset |
| `Alignment` | String | `left`, `center` or `right`; invalid values become `right` |
| `Placements` | Object array | Each has `Id`, zero-based `Row`, and zero-based `Column` |

Example starting configuration:

```json
{
  "Metrics": ["cpu", "ram", "up", "down"],
  "Screens": [],
  "NetworkUnits": "bytes",
  "Drive": "C:\\",
  "HideFullscreen": true,
  "StartWithWindows": false,
  "CheckForUpdates": true,
  "Offset": 0,
  "FontSize": 9,
  "Spacing": 14,
  "ShowLabels": false,
  "IconSize": 18,
  "LayoutRows": 2,
  "RowSpacing": 2,
  "VerticalOffset": 0,
  "Alignment": "right",
  "Placements": [
    { "Id": "cpu", "Row": 0, "Column": 0 },
    { "Id": "ram", "Row": 1, "Column": 0 },
    { "Id": "up", "Row": 0, "Column": 1 },
    { "Id": "down", "Row": 1, "Column": 1 },
    { "Id": "gpu", "Row": 0, "Column": 2 },
    { "Id": "gputemp", "Row": 1, "Column": 2 },
    { "Id": "page", "Row": 0, "Column": 3 },
    { "Id": "disk", "Row": 1, "Column": 3 },
    { "Id": "read", "Row": 0, "Column": 4 },
    { "Id": "write", "Row": 1, "Column": 4 },
    { "Id": "used", "Row": 0, "Column": 5 },
    { "Id": "free", "Row": 1, "Column": 5 },
    { "Id": "cputemp", "Row": 0, "Column": 6 }
  ]
}
```

## Reset, migration and removal

New fields use constructor defaults when older JSON omits them. Normalization adds missing metric placements and repairs invalid positions. A reading added by an update goes next to the visible ones and never moves them. There is no database or migration service.

To reset, exit and rename `settings.json` to a backup name, then launch again. Resetting JSON does **not** remove the Windows startup entry. Use the startup toggle for that.

To move the executable, disable startup, exit, move the folder, launch from its new location and re-enable startup. To remove it, follow [Remove QuietMetrics](WINDOWS.md#remove-quietmetrics).
