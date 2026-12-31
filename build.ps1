$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$output = Join-Path $projectRoot 'dist'
[System.IO.Directory]::CreateDirectory($output) | Out-Null
$sources = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' | ForEach-Object FullName)
$iconPath = Join-Path $projectRoot 'assets\QuietMetrics.ico'
$iconBuilder = Join-Path $output 'IconBuilder.exe'
& $compiler /nologo /target:winexe /r:System.Drawing.dll "/out:$iconBuilder" (Join-Path $projectRoot 'verification\IconBuilder.cs')
if ($LASTEXITCODE -ne 0) { throw 'Icon compiler failed.' }
$iconProcess = Start-Process -FilePath $iconBuilder -ArgumentList ('"' + $iconPath + '"') -WindowStyle Hidden -Wait -PassThru
if ($iconProcess.ExitCode -ne 0) { throw 'Icon generation failed.' }
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 "/out:$output\QuietMetrics.exe" "/win32manifest:$projectRoot\app.manifest" "/win32icon:$iconPath" "/resource:$iconPath,QuietMetrics.AppIcon" "/resource:$projectRoot\assets\pawnio\IntelMSR.bin,QuietMetrics.IntelMSR" "/resource:$projectRoot\assets\pawnio\AMDFamily17.bin,QuietMetrics.AMDFamily17" /r:System.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.ServiceProcess.dll /r:System.Xaml.dll "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'assets\MATERIAL-SYMBOLS-LICENSE') -Destination $output -Force
Write-Output "Built $output\QuietMetrics.exe"
