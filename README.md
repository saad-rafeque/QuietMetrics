<p align="center">
  <img src="https://raw.githubusercontent.com/saad-rafeque/QuietMetrics/main/docs/images/hero.webp" width="100%" alt="QuietMetrics on the Windows taskbar and in the GNOME top bar, with the details panel of each version">
</p>

<p align="center">
  <a href="https://github.com/saad-rafeque/QuietMetrics/releases/latest"><img src="https://img.shields.io/github/v/release/saad-rafeque/QuietMetrics?label=release&color=50c7ae" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-6ba7f5" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/Linux-GNOME%2046-6ba7f5" alt="Linux with GNOME 46">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-50c7ae" alt="MIT License"></a>
</p>

<p align="center">
  <b>A small, free system monitor that lives in the bar you already look at.</b>
</p>

<p align="center">
  <a href="#-download"><b>Download</b></a> ·
  <a href="#-why-i-built-it">Why I built it</a> ·
  <a href="#-what-makes-it-different">What makes it different</a> ·
  <a href="#-documentation">Documentation</a>
</p>

## 📥 Download

| | 🪟 Windows | 🐧 Linux |
| --- | --- | --- |
| **Works on** | Windows 10 and 11 | GNOME 46, included in Ubuntu 24.04 |
| **Get it** | [**Download for Windows**](https://github.com/saad-rafeque/QuietMetrics/releases/latest/download/QuietMetrics-portable.zip) | [**Download for Linux**](https://github.com/saad-rafeque/QuietMetrics/releases/latest/download/QuietMetrics-linux.zip) |
| **Start it** | Extract the ZIP and open **QuietMetrics.exe** | Follow the [four install steps](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/README.md#install) |

> [!NOTE]
> Windows may ask for confirmation at the first start, because the app is not code-signed. You can [check your download](https://github.com/saad-rafeque/QuietMetrics/blob/main/SECURITY.md#release-verification) against its published SHA-256.

## 💡 Why I built it

I wanted to see my processor, memory, graphics card temperature and network speed at a glance, without keeping a large monitoring window open. I looked for one simple app that did this the way I wanted, and did not find it. So I built QuietMetrics.

The idea is simple: **the numbers stay in the bar, the details are one click away, and nothing else gets in your way.**

## ✨ What makes it different

| | |
| --- | --- |
| 🧩 **Your own layout** | On Windows, drag any of thirteen readings into a grid of up to four rows. On Linux, choose the readings, order, style and side of the bar. |
| 🌡️ **GPU temperature without extra tools** | Supports NVIDIA and AMD on both systems, and Intel on Windows where the driver reports it. It uses the graphics driver you already have and needs no administrator rights. |
| 📍 **Keeps clear of your taskbar** | On Windows, it finds free space and moves aside when buttons, icons or other tools need it. |
| 🎯 **Honest numbers** | A missing or outdated reading is marked as unavailable. It is never guessed and never shown as zero. |
| 🪶 **Small and simple** | The Windows app is one file of about 400 KB with no installer. The Linux version is a download of about 40 KB. |
| 🔔 **Updates in one click** | You are told when a new version is available. Nothing installs until you agree. |
| 🔒 **Private** | No account, no ads and no telemetry. |

## 🪟 On Windows

Click the readings to open the dashboard. Open **Settings** to arrange them, and every change previews on your taskbar straight away.

<img src="https://raw.githubusercontent.com/saad-rafeque/QuietMetrics/main/docs/images/windows.webp" width="100%" alt="Windows dashboard beside the layout editor">

One row, two rows or more, in a dark or light theme:

<img src="https://raw.githubusercontent.com/saad-rafeque/QuietMetrics/main/docs/images/layouts.webp" width="100%" alt="Four example taskbar layouts: one row, two rows, three rows and the light theme">

## 🐧 On Linux

Click the top bar for CPU, memory, storage, graphics card, network and disk details. High usage and temperatures turn amber at limits you set.

<img src="https://raw.githubusercontent.com/saad-rafeque/QuietMetrics/main/docs/images/linux.webp" width="100%" alt="GNOME menu beside the settings window">

<sub>Pictures show the real apps with sample values.</sub>

## 📊 What you can see

| Reading | 🪟 Windows | 🐧 Linux |
| --- | :---: | :---: |
| CPU usage and temperature | ✅ [^cpu] | ✅ |
| Memory and swap | ✅ | ✅ |
| GPU usage and temperature | ✅ | ✅ |
| Video memory, fan speed and power | ✅ | ✅ |
| Upload and download speed | ✅ | ✅ |
| Disk read and write speed | ✅ | ✅ |
| Free storage | ✅ | ✅ |

Some readings depend on what your hardware and driver report.

[^cpu]: CPU temperature on Windows needs a [one-time setup](docs/WINDOWS.md#cpu-temperature) in Settings, which installs a signed driver.

## 📚 Documentation

| Guide | What it covers |
| --- | --- |
| 🪟 [Windows guide](docs/WINDOWS.md) | Setup, readings, temperatures, updates and removal |
| 🐧 [Linux guide](https://github.com/saad-rafeque/QuietMetrics/blob/main/linux/README.md) | Installation, settings and sensor sources |
| ⚙️ [Configuration reference](docs/CONFIGURATION.md) | Every Windows setting and its default |
| 🩺 [Testing and troubleshooting](docs/TESTING.md) | Diagnostics and problem solving on Windows |
| 🛠️ [Developer guide](docs/DEVELOPMENT.md) | Architecture and source map |
| 📦 [Distribution guide](docs/DISTRIBUTION.md) | Packages, release process and licensing |
| ✅ [Validation record](VALIDATION.md) | What has been tested, and how |
| 📝 [Changelog](https://github.com/saad-rafeque/QuietMetrics/blob/main/CHANGELOG.md) | Changes in each version |

<details>
<summary><b>🔨 Build from source</b></summary>

**Windows**, with .NET Framework 4.8. The result is `dist\QuietMetrics.exe`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

**Linux**. The result is `dist/QuietMetrics-linux.zip`.

```sh
./linux/package.sh
```

</details>

## 🤝 Contribute

Found a problem or have an idea? [Open an issue](https://github.com/saad-rafeque/QuietMetrics/issues/new/choose). To change the code, start with the [contributing guide](https://github.com/saad-rafeque/QuietMetrics/blob/main/CONTRIBUTING.md). Please report security problems [privately](https://github.com/saad-rafeque/QuietMetrics/security/advisories/new).

If QuietMetrics is useful to you, a ⭐ helps other people find it.

## 📄 License

QuietMetrics is free and open source under the [MIT License](LICENSE). Icons and driver modules keep their own licenses, listed in the [distribution guide](docs/DISTRIBUTION.md#licensing).
