# The timer across relaunches (an update restarts the app), on real Windows: a running timer carries on after the
# app is killed and started again; one that ran out while the app was closed comes back finished, chimes and shows
# the "Time's up" bubble. Uses a settings folder of its own (--settings-dir), never the machine's.
#   timer-relaunch.ps1 -App <Notchyyyy.exe> -Out <dir>
param([string]$App, [string]$Out)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$results = Join-Path $Out 'timer-relaunch.txt'
Set-Content $results ''
$failed = $false
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $line = ($(if ($ok) { 'PASS ' } else { 'FAIL ' })) + $name + $(if ($detail) { "  ($detail)" } else { '' })
    Add-Content $results $line; Write-Host $line
    if (-not $ok) { $script:failed = $true }
}

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
# the right edge of the screen around the notch only (its default place on Windows)
function Shot([string]$name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $w = [Math]::Min(1000, $b.Width); $h = [Math]::Min(800, $b.Height)
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen((New-Object System.Drawing.Point(($b.X + $b.Width - $w), ($b.Y + ($b.Height - $h) / 2))), [System.Drawing.Point]::Empty, (New-Object System.Drawing.Size($w, $h)))
    $bmp.Save((Join-Path $Out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
function Start-App([string]$log, [string[]]$extra) {
    # no --dark / --light: those test flags make the timer read-only, and this test is about what it saves
    Start-Process -FilePath $App -ArgumentList (@('--mute', '--settings-dir', $settings, '--log', $log) + $extra) -PassThru
}
function Stop-App($p) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800 }
function LogText([string]$f) { if (Test-Path $f) { Get-Content $f -Raw } else { '' } }

$settings = Join-Path $Out 'settings'
New-Item -ItemType Directory -Force -Path $settings | Out-Null
Set-Content (Join-Path $settings 'settings.json') '{ "UserName": "Robin", "Onboarded": true, "AutoUpdate": false }' -Encoding UTF8
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point(120, 700)
$timerFile = Join-Path $settings 'timer.json'

# ---- 1. a five-minute timer runs; the app is killed (as an update would close it) ----
$p = Start-App (Join-Path $Out 'run-1.log') @('--timer', '300', '--timer-label', 'Tea')
Start-Sleep -Seconds 4
Shot 'relaunch-1-running.png'
$saved = if (Test-Path $timerFile) { Get-Content $timerFile -Raw | ConvertFrom-Json } else { $null }
Check 'a running timer is saved with its end time' ($saved -and $saved.State -eq 'Running' -and $saved.EndUtc -and $saved.Label -eq 'Tea') ($(if ($saved) { "$($saved.State) $($saved.EndUtc) '$($saved.Label)'" } else { 'no timer.json' }))
Stop-App $p
Start-Sleep -Seconds 2

# ---- 2. started again: it carries on, and the closed pill counts down ----
$log2 = Join-Path $Out 'run-2.log'
$p = Start-App $log2 @()
Start-Sleep -Seconds 4
$t = LogText $log2
$left = if ($t -match 'timer: restored, running, (\d+) s left') { [int]$Matches[1] } else { -1 }
Check 'after a relaunch the timer carries on where it was' ($left -ge 285 -and $left -le 296) "$left s left"
Shot 'relaunch-2-carried-on.png'
Stop-App $p

# ---- 3. a timer that runs out while the app is closed comes back finished, chimes and says so ----
$p = Start-App (Join-Path $Out 'run-3.log') @('--timer', '4')
Start-Sleep -Seconds 2
Stop-App $p
Start-Sleep -Seconds 4
$log4 = Join-Path $Out 'run-4.log'
$p = Start-App $log4 @()
Start-Sleep -Seconds 4
$t = LogText $log4
$timerLines = (($t -split "`n") | Where-Object { $_ -match 'timer:' } | Select-Object -First 4) -join ' | '
Check 'one that ran out while closed comes back finished' ($t -match 'timer: restored, ran out') $timerLines
Check '…chimes' ($t -match 'timer: chime 1')
Check '…and shows the Time''s up bubble' ($t -match "timer: Time's up bubble")
Shot 'relaunch-3-times-up.png'
Stop-App $p

# ---- 4. long gone: a timer that ran out over ten minutes ago is forgotten ----
$j = Get-Content $timerFile -Raw | ConvertFrom-Json
$j.State = 'Running'; $j.EndUtc = (Get-Date).ToUniversalTime().AddMinutes(-20).ToString('o')
$j | ConvertTo-Json | Set-Content $timerFile -Encoding UTF8
$log5 = Join-Path $Out 'run-5.log'
$p = Start-App $log5 @()
Start-Sleep -Seconds 3
$t = LogText $log5
Check 'a timer that ran out long ago is forgotten' (-not ($t -match 'timer: restored') -and -not ($t -match 'timer: chime'))
Stop-App $p

Add-Content $results $(if ($failed) { 'SOME FAILED' } else { 'ALL PASS' })
if ($failed) { exit 1 } else { exit 0 }
