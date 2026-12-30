using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("QuietMetrics")]
[assembly: AssemblyDescription("Customizable Windows taskbar system monitor")]
[assembly: AssemblyProduct("QuietMetrics")]
[assembly: AssemblyCopyright("Copyright (c) 2026 QuietMetrics contributors")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: AssemblyInformationalVersion("1.2.0-beta.1")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
// Without this, .NET applies pre-4.6.2 behavior and WPF ignores per-monitor DPI.
[assembly: TargetFramework(".NETFramework,Version=v4.6.2",FrameworkDisplayName=".NET Framework 4.6.2")]
[assembly: ComVisible(false)]
