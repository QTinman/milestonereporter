<#
.SYNOPSIS
    Builds the tool and gathers what a server needs into dist\XProtectCameraAudit.

.DESCRIPTION
    Release build, then a copy of the build output without what the tool does not
    need at run time (symbols, API documentation, the SDK's translations), plus the
    technician's script and guide. Copy the whole dist\XProtectCameraAudit folder to
    the server and run from inside it: double-click XProtectCameraAudit.exe for the
    window, or Run-TechnicianReport.cmd for the technician's report.

    Nothing is installed on the server. It needs what it has as a Milestone server:
    .NET Framework 4.7.2 or later and the Visual C++ 2015-2022 x64 runtime.

.PARAMETER Zip
    Also write dist\XProtectCameraAudit.zip, for moving it as one file.

.EXAMPLE
    scripts\Build-Dist.cmd
    scripts\Build-Dist.cmd -Zip
#>
[CmdletBinding()]
param([switch]$Zip)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$build = Join-Path $repo "src\XProtectCameraAudit\bin\x64\Release\net472"
$dist = Join-Path $repo "dist\XProtectCameraAudit"

dotnet build (Join-Path $repo "XProtectCameraAudit.sln") -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "The build failed." }

# A fresh folder each time, so a file a newer build no longer has does not linger.
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

# The SDK's translations: one folder per language, none of which the tool shows.
$locales = Get-ChildItem $build -Directory | Where-Object { $_.Name -match '^[a-z]{2}(-[A-Za-z]{2,4})+$' } | ForEach-Object Name

# reports\ and snapshots\ are a run's output (customer data), never part of the tool.
robocopy $build $dist /E /XF *.pdb *.xml /XD reports snapshots @locales /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copying the build output failed (robocopy $LASTEXITCODE)." }

Copy-Item (Join-Path $PSScriptRoot "Run-TechnicianReport.cmd"), (Join-Path $PSScriptRoot "Run-TechnicianReport.ps1"),
          (Join-Path $PSScriptRoot "TECHNICIAN-GUIDE.md") -Destination $dist

$files = Get-ChildItem $dist -Recurse -File
"{0}: {1} files, {2:N0} MB" -f $dist, $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB)

if ($Zip)
{
    $zipPath = Join-Path $repo "dist\XProtectCameraAudit.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path $dist -DestinationPath $zipPath
    "{0}: {1:N0} MB" -f $zipPath, ((Get-Item $zipPath).Length / 1MB)
}
