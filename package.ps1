param([switch]$UseCurrentBuild)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$dist = Join-Path $projectRoot 'dist'
if (-not $UseCurrentBuild) { & (Join-Path $projectRoot 'build.ps1') }
$exe = Join-Path $dist 'QuietMetrics.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build the application first.' }
$failed = @(foreach ($check in @('--self-test', '--ui-test')) {
    $run = Start-Process -FilePath $exe -ArgumentList $check -WindowStyle Hidden -Wait -PassThru
    if ($run.ExitCode -ne 0) { $check }
})
if ($failed.Count -gt 0) { throw "Verification failed: $($failed -join ', '). Inspect dist test reports." }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
@("QuietMetrics $([System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion)",
  "Built/packaged UTC: $([DateTime]::UtcNow.ToString('o'))", "QuietMetrics.exe SHA-256: $hash",
  'Self-test: PASS', 'UI-test: PASS') | Set-Content -LiteralPath (Join-Path $dist 'BUILD.txt') -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-ReleaseArchive([string]$target, [object[]]$entries) {
    $stream = [System.IO.File]::Open($target, [System.IO.FileMode]::Create)
    $archive = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $entries) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $item.Source, $item.Name, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
}
function Entry([string]$relative, [string]$name = $relative) {
    @{ Source = (Join-Path $projectRoot $relative); Name = $name.Replace('\', '/') }
}
$shared = @(Entry 'README.md'; Entry 'VALIDATION.md'; Entry 'LICENSE')
$shared += @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'docs') -File -Filter '*.md' | ForEach-Object { Entry ('docs\' + $_.Name) })
$shared += @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'docs\images') -File -Filter '*.png' | ForEach-Object { Entry ('docs\images\' + $_.Name) })
$portable = $shared + @(Entry 'dist\QuietMetrics.exe' 'QuietMetrics.exe'; Entry 'dist\BUILD.txt' 'BUILD.txt'; Entry 'assets\LUCIDE-LICENSE' 'LUCIDE-LICENSE'; Entry 'assets\pawnio\README.md' 'PAWNIO-MODULES.md'; Entry 'assets\pawnio\LGPL-2.1.txt' 'PAWNIO-MODULES-LICENSE.txt')
$source = $shared + @(Entry 'build.ps1'; Entry 'package.ps1'; Entry 'app.manifest'; Entry 'import_icons.py'; Entry 'CONTRIBUTING.md'; Entry 'CODE_OF_CONDUCT.md'; Entry 'CHANGELOG.md'; Entry 'SECURITY.md'; Entry 'dist\BUILD.txt' 'BUILD.txt')
foreach ($folder in @('src', 'assets')) {
    $source += @(Get-ChildItem -LiteralPath (Join-Path $projectRoot $folder) -File -Recurse | ForEach-Object { Entry ($_.FullName.Substring($projectRoot.Length + 1)) })
}
$source += @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'verification') -File | Where-Object { $_.Extension -in '.cs', '.c' } | ForEach-Object { Entry ('verification\' + $_.Name) })
New-ReleaseArchive (Join-Path $projectRoot 'QuietMetrics-portable.zip') $portable
New-ReleaseArchive (Join-Path $projectRoot 'QuietMetrics-source.zip') $source
$archiveHashes = Get-FileHash -LiteralPath (Join-Path $projectRoot 'QuietMetrics-portable.zip'), (Join-Path $projectRoot 'QuietMetrics-source.zip') -Algorithm SHA256
$archiveHashes | ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($_.Path) } | Set-Content -LiteralPath (Join-Path $projectRoot 'SHA256SUMS.txt') -Encoding ASCII
$archiveHashes | Format-Table -AutoSize
