# Real life: each earlier PUBLISHED Windows release, installed from GitHub exactly as people did, finds the newest one
# on GitHub (win-latest), downloads it, installs it while the notch is idle and restarts as it. Nothing is published.
#   real-update.ps1 -Repo owner/name -Tags win-v1.0.0,win-v1.1.0 -Out <dir>
param([string]$Repo, [string[]]$Tags, [string]$Out)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$results = Join-Path $Out 'real-update.txt'
Set-Content $results ''
$failed = $false
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $line = ($(if ($ok) { 'PASS ' } else { 'FAIL ' })) + $name + $(if ($detail) { "  ($detail)" } else { '' })
    Add-Content $results $line; Write-Host $line
    if (-not $ok) { $script:failed = $true }
}
function Info([string]$l) { Add-Content $results "INFO $l"; Write-Host "INFO $l" }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$feed = "https://github.com/$Repo/releases/download/win-latest"
$newest = ((Invoke-RestMethod "$feed/releases.win.json").Assets | Where-Object { $_.Type -eq 'Full' } |
    ForEach-Object { [version]$_.Version } | Sort-Object -Descending | Select-Object -First 1).ToString()
Info "newest on win-latest: $newest"
$root = Join-Path $env:LOCALAPPDATA 'Notchyyyy'
$current = Join-Path $root 'current\Notchyyyy.exe'
$data = Join-Path $env:APPDATA 'Notchyyyy'
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content (Join-Path $data 'settings.json') '{ "UserName": "Robin", "Onboarded": true, "AutoUpdate": true }' -Encoding UTF8

foreach ($tag in $Tags) {
    $from = $tag -replace '^win-v', ''
    if ($from -eq $newest) { Info "$tag is the newest: nothing to update to"; continue }
    $setup = Join-Path $Out "setup-$from.exe"
    Invoke-WebRequest "https://github.com/$Repo/releases/download/$tag/Notchyyyy-Windows-Setup.exe" -OutFile $setup -UseBasicParsing
    $p = Start-Process $setup -ArgumentList '--silent', '--log', (Join-Path $Out "setup-$from.log") -Wait -PassThru
    Check "$from installs from GitHub" ($p.ExitCode -eq 0 -and (Test-Path $current)) "exit $($p.ExitCode)"
    Check "…as $from" ((Get-Item $current).VersionInfo.ProductVersion -like "$from*") (Get-Item $current).VersionInfo.ProductVersion
    # started as people start it (from the install), the pointer well away from the notch so it counts as idle
    [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point(120, 700)
    $log = Join-Path $Out "update-from-$from.log"
    Start-Process $current -ArgumentList '--update-now', '--update-log', $log
    $end = (Get-Date).AddSeconds(240)
    $ok = $false
    while ((Get-Date) -lt $end) {
        if ((Test-Path $log) -and ((Get-Content $log -Raw) -match "running $([regex]::Escape($newest)) after an update from $([regex]::Escape($from))")) { $ok = $true; break }
        Start-Sleep -Seconds 2
    }
    if (Test-Path $log) { Get-Content $log | ForEach-Object { Info "[$from] $_" } } else { Info "[$from] no update log at all" }
    $vel = Join-Path $root 'velopack.log'
    if (Test-Path $vel) { Get-Content $vel -Tail 25 | ForEach-Object { Info "[$from velopack] $_" } }
    Check "$from updates itself to $newest from GitHub" $ok
    Check "…and is $newest now" ((Get-Item $current).VersionInfo.ProductVersion -like "$newest*") (Get-Item $current).VersionInfo.ProductVersion
    Get-Process Notchyyyy -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    Start-Process (Join-Path $root 'Update.exe') -ArgumentList 'uninstall', '--silent' -Wait
    Start-Sleep -Seconds 2
}
Add-Content $results $(if ($failed) { 'SOME FAILED' } else { 'ALL PASS' })
if ($failed) { exit 1 } else { exit 0 }
