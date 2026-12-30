# PawnIO modules

`IntelMSR.bin` and `AMDFamily17.bin` are unmodified, signed modules from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), copyright namazso and contributors, licensed under the LGPL 2.1 (`LGPL-2.1.txt`). The source is in that repository. These copies were taken from the LibreHardwareMonitorLib 0.9.6 NuGet package.

| File | SHA-256 |
| --- | --- |
| `IntelMSR.bin` | `ed41a0d0de082f4668a9caccb9681ebbad97a8ed3452c41918dda1eb454b77a9` |
| `AMDFamily17.bin` | `099dc01d6db97ea997fec4a461e191cc64b9d7ce47c9d2153c451c56c2adcf50` |

The PawnIO driver accepts only modules signed by its author, so an altered file does not load. The driver itself is not included; QuietMetrics downloads its official installer when someone turns CPU temperature on.
