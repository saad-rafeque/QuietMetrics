# QuietMetrics for Linux

A GNOME top bar version of QuietMetrics: CPU, RAM, swap, GPU temperature, upload and download. Click it for CPU temperature, disk, storage, uptime, and each GPU's load, VRAM, fan and power.

Works on GNOME 46, the version in Ubuntu 24.04.

## Install

1. Download `QuietMetrics-linux.zip` from [Releases](https://github.com/saad-rafeque/QuietMetrics/releases).
2. Run `gnome-extensions install --force QuietMetrics-linux.zip`.
3. Log out and back in.
4. Run `gnome-extensions enable quietmetrics@saad-rafeque.github.io`.

To build the file yourself, run `./linux/package.sh`. Remove QuietMetrics with `gnome-extensions uninstall quietmetrics@saad-rafeque.github.io`.

## Where readings come from

| Reading | Source |
| --- | --- |
| NVIDIA GPUs | `nvidia-smi`, installed with NVIDIA's driver. One copy stays running and is stopped with the extension. |
| AMD GPUs | The kernel's `amdgpu` sensors ("edge" temperature). Nothing to install. A sleeping card is not woken. |
| CPU temperature | The kernel's `coretemp` or `k10temp` sensors |
| Network | The interface that carries the default route |
| Disk | All physical disks together |

A reading that is missing or out of date shows **N/A**, never zero. RAM is total minus available memory. Network units are decimal, as in the Windows version.

A running `nvidia-smi` can stop an NVIDIA laptop card from sleeping. Turn off **Settings → Read GPU sensors** if that matters more than the temperature.

## Updates

Once a day QuietMetrics asks GitHub for this repository's release list. If there is a newer version, it shows a notification with an **Update** button, and nothing is downloaded until you click it. The file is installed only if it comes from this repository's release over HTTPS and matches the published SHA-256. The new version starts at your next login. Turn the check off in **Settings → Updates**.

The checksum catches damaged or swapped files. It can't protect against someone who controls the GitHub account.

## Test

`gjs -m linux/tests/run.js` checks the calculations, sensors, process cleanup and updater. It needs `gjs`, `gir1.2-soup-3.0`, `zip` and `unzip`.
