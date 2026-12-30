# Security

## Report a vulnerability

Use [GitHub private vulnerability reporting](https://github.com/saad-rafeque/QuietMetrics/security/advisories/new). Do not open a public issue. Include the affected release or commit, the operating system and its version, the observed impact and the minimum information needed to investigate. Remove credentials, account names and unrelated diagnostics from attachments.

## Runtime permissions and local data

**Windows:** QuietMetrics runs under the signed-in user's account. It reads operating-system counters and taskbar geometry. Enabling startup writes a per-user registry entry.

CPU temperature is off until the user turns it on. Its setup asks for administrator rights, installs the PawnIO driver after a fixed SHA-256 check, and adds a service that runs from `Program Files` and accepts no input. The app itself keeps running without administrator rights.

**Linux:** QuietMetrics is a GNOME Shell extension and runs inside the signed-in user's session. It reads kernel sensor files and runs `nvidia-smi` when an NVIDIA driver is installed. It does not ask for administrator rights.

The [distribution guide](docs/DISTRIBUTION.md#privacy-and-local-data) lists settings, logs and diagnostic files that may contain device information.

## Release verification

Download the portable archive and `SHA256SUMS.txt` from the same [versioned GitHub release](https://github.com/saad-rafeque/QuietMetrics/releases). In PowerShell, run:

```powershell
Get-FileHash .\QuietMetrics-portable.zip -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

Compare the hash with the entry for that filename before extracting. The executable is unsigned. The checksum verifies the downloaded bytes against the published release manifest. It does not provide an independent publisher signature.

## Supported versions

Security fixes go into the newest stable release only. Update before reporting a problem that may already be fixed.

## What protects an update

An installed copy with the in-app updater reads releases only from this repository, over HTTPS, and installs one only after a click. It checks the package against `SHA256SUMS.txt`, and against GitHub's own record of the file when the GitHub API is reachable.

| Threat | Protected? |
| --- | --- |
| A damaged or incomplete download | Yes |
| Someone altering the download on the network | Yes, through HTTPS |
| A release from another repository | Yes, it is refused |
| Someone who takes over the maintainer's GitHub account or can publish a release here | **No.** They can replace the package and its checksum together |

Closing that last gap needs a signature made with a key kept outside GitHub, which this project does not have.

The CPU temperature service on Windows is a separate copy in `Program Files`, which in-app updates do not replace. To update it, turn CPU temperature off and on again in **Settings → Behavior**.
