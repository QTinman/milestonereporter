<#
.SYNOPSIS
    Runs the camera audit as a technician's report: device IPs, usernames and
    passwords, snapshots, HTML + PDF + CSV.

.DESCRIPTION
    Runs XProtectCameraAudit.exe with --passwords and --pdf. The report is the
    technician's copy (its file name ends in -technician); it holds device
    passwords in cleartext, so do not hand it to the customer.

    Every recording server is reported unless -Recorder names some. -PerLocation
    gives each location (device group with cameras in the Management Client) a
    report of its own.

    Put this script in the folder with XProtectCameraAudit.exe and its DLLs, or
    point -ExePath at the exe.

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Customer "Acme"
    All recording servers on this machine's Management Server, logged in as you.

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Customer "Acme" -Recorder RS-North
    Only the recording server RS-North (by name or host name).

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Customer "Acme" -PerLocation -SwitchPorts .\switches.txt
    One report per location, with each device's switch and port.

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Customer "Acme" -Location "Main office,Warehouse"
    One report, of these two locations only.

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Customer "Acme" -SwitchPorts .\switches.txt
    With each device's switch and port, from the switches' export.

.EXAMPLE
    .\Run-TechnicianReport.ps1 -Server https://mgmt.acme.local -Customer "Acme" -Recorder RS-North,RS-South -Auth basic -User tech
    Two recording servers on another Management Server, as a Basic user (the
    password is asked for).
#>
# Nothing positional: a stray word (an exe option, an unquoted file name with a
# space) must not end up as the server address.
[CmdletBinding(PositionalBinding = $false)]
param(
    # Management Server address.
    [string]$Server = "http://localhost",

    # Recording servers to report on, by name or host name. Leave out for all.
    [string[]]$Recorder = @(),

    # Locations (device groups) to report on, by name or path. Leave out for all.
    [string[]]$Location = @(),

    # A separate report per location, plus an index.
    [switch]$PerLocation,

    # Switch exports (IP, port, MAC, VLAN, switch per line; tab, comma or semicolon separated); each
    # device's switch and port is then shown. Several files: -SwitchPorts a.txt,b.txt
    [string[]]$SwitchPorts = @(),

    # Customer name; shown in the report and used in the file name.
    [string]$Customer = "",

    # Where the report goes (default: "reports" beside this script).
    [string]$Output = "",

    # windows-current = the logged-in Windows user; windows = another Windows
    # account; basic = an XProtect Basic user.
    [ValidateSet("windows-current", "windows", "basic")]
    [string]$Auth = "windows-current",

    # User for -Auth windows (DOMAIN\user) or basic. The password is asked for.
    [string]$User = "",

    # No PDF, only HTML and CSV.
    [switch]$NoPdf,

    # Inventory only, no snapshots (much faster).
    [switch]$SkipSnapshots,

    # For a self-signed Management Server certificate: trust exactly this one.
    [string]$TrustCertThumbprint = "",

    # XProtectCameraAudit.exe, if it is not beside this script.
    [string]$ExePath = "",

    # Open the report when done.
    [switch]$Open,

    # Anything else is passed to XProtectCameraAudit.exe as it is, so its own
    # options (--switch-ports, --page-per-recorder, ...) work here too.
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExeOptions = @()
)

$ErrorActionPreference = "Stop"

# Here, not as parameter defaults: with CmdletBinding, Windows PowerShell 5.1
# leaves $PSScriptRoot empty there.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Output) { $Output = Join-Path $here "reports" }
if (-not $ExePath) { $ExePath = Join-Path $here "XProtectCameraAudit.exe" }

if (-not (Test-Path $ExePath)) {
    throw "XProtectCameraAudit.exe was not found at '$ExePath'. Put this script in its folder, or pass -ExePath."
}

# Through the .cmd, a,b arrives as one string; from PowerShell, as two.
function Split-List([string[]]$values) {
    @($values | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

$arguments = @("--server", $Server, "--auth", $Auth, "--passwords", "--output", $Output)
if ($Customer) { $arguments += @("--customer", $Customer) }
foreach ($r in (Split-List $Recorder)) { $arguments += @("--recorder", $r) }
foreach ($l in (Split-List $Location)) { $arguments += @("--location", $l) }
foreach ($f in (Split-List $SwitchPorts)) { $arguments += @("--switch-ports", (Resolve-Path $f).Path) }
if ($PerLocation) { $arguments += "--per-location" }
if (-not $NoPdf) { $arguments += "--pdf" }
if ($SkipSnapshots) { $arguments += "--skip-snapshots" }
if ($TrustCertThumbprint) { $arguments += @("--trust-cert-thumbprint", $TrustCertThumbprint) }
foreach ($o in $ExeOptions) {
    if ($o -notmatch '^--' -and $arguments[-1] -notmatch '^--') {
        # A word with no option before it: most likely a file name with a space,
        # unquoted, which the shell split in two.
        throw "Unexpected '$o'. Put names with spaces in quotes, e.g. -SwitchPorts ""my file.csv""."
    }
    $arguments += $o
}

# The password goes through an environment variable of this process only, so
# it is never on a command line where other processes can read it.
$passwordVar = "CAMERA_AUDIT_PW"
if ($Auth -ne "windows-current") {
    if (-not $User) { throw "-Auth $Auth needs -User." }
    $secure = Read-Host "Password for $User" -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { [Environment]::SetEnvironmentVariable($passwordVar, [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr), "Process") }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
    $arguments += @("--user", $User, "--password-env", $passwordVar)
}

if ($Recorder.Count -gt 0) {
    Write-Host ("Recording servers: " + ($Recorder -join ", ")) -ForegroundColor Cyan
} else {
    Write-Host "Recording servers: all" -ForegroundColor Cyan
}

try {
    & $ExePath @arguments
    $code = $LASTEXITCODE
}
finally {
    [Environment]::SetEnvironmentVariable($passwordVar, $null, "Process")
}

Write-Host ""
switch ($code) {
    0 { Write-Host "Done: every camera gave a picture." -ForegroundColor Green }
    2 { Write-Host "Done, with cameras that gave no picture - see the report." -ForegroundColor Yellow }
    default { Write-Host "The report failed (exit code $code) - see the messages above." -ForegroundColor Red }
}
if ($code -eq 0 -or $code -eq 2) {
    Write-Host "Technician's copy, with device passwords - do not hand it to the customer." -ForegroundColor Yellow
    if ($Open) {
        $latest = Get-ChildItem $Output -Filter "*-technician*.html" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($latest) { Invoke-Item $latest.FullName }
    }
}
exit $code
