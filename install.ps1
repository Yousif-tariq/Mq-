#Requires -Version 5.1
<#
.SYNOPSIS
    MAWQFI Gate Display - One-Command Windows 10 Native Kiosk Installer
    Compiles a tiny (~25 KB) native WPF app (no Edge/Chrome, zero disk cache,
    Always-On-Top, Win+D immune, 0% CPU watchdog), sets permanent auto-start
    on reboot, disables sleep, and locks exit behind a secret SHA-256 PIN.

.EXAMPLE
    # Remote 1-command install from GitHub (Unattended for 100+ gates):
    $env:MAWQFI_PIN="4829"; irm https://raw.githubusercontent.com/Yousif-tariq/Mq-/main/install.ps1 | iex

.EXAMPLE
    # Local install from folder:
    .\install.ps1 -Pin 4829
#>
param(
    [string]$Pin = $env:MAWQFI_PIN,
    [string]$RepoRawBase = $env:MAWQFI_REPO,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
try { Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force -ErrorAction SilentlyContinue } catch {}

# ==============================================================================
# CHANGE THIS AFTER UPLOADING TO YOUR GITHUB REPOSITORY:
# ==============================================================================
$DefaultRepoRawBase = 'https://raw.githubusercontent.com/Yousif-tariq/Mq-/main'

if (-not $RepoRawBase) {
    $RepoRawBase = $DefaultRepoRawBase
}
$RepoRawBase = $RepoRawBase.TrimEnd('/')

$InstallDir = 'C:\MawqfiDisplay'
$TaskName   = 'MawqfiGateDisplay'

Write-Host ''
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '   MAWQFI Gate Display - Native Windows 10 Kiosk Installer  ' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host ''

# 1. Require Administrator privileges
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator
)
if (-not $isAdmin) {
    Write-Host '[ERROR] Please run PowerShell as Administrator!' -ForegroundColor Red
    Write-Host '        Right-click Start -> Windows PowerShell (Admin)' -ForegroundColor Yellow
    exit 1
}

# 2. Configure Secret Emergency Exit PIN
if (-not $Pin) {
    try {
        $inputPin = Read-Host 'Enter your secret Emergency Exit PIN (4-12 digits, default: 2026)'
        if ([string]::IsNullOrWhiteSpace($inputPin)) { $Pin = '2026' } else { $Pin = $inputPin.Trim() }
    } catch {
        $Pin = '2026'
    }
}

$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $hashBytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Pin))
    $PinHash = ([System.BitConverter]::ToString($hashBytes) -replace '-', '').ToLowerInvariant()
} finally {
    $sha.Dispose()
}

# 3. Stop any existing MAWQFI kiosk instance before updating
$existingUnlock = Join-Path $InstallDir 'scripts\unlock.ps1'
if (Test-Path $existingUnlock) {
    Write-Host '[INFO] Stopping existing MAWQFI Display...' -ForegroundColor Yellow
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $existingUnlock -Force | Out-Null
}
Get-Process -Name 'MawqfiDisplay' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# 4. Prepare installation directories
$SrcDir     = Join-Path $InstallDir 'src'
$ScriptsDir = Join-Path $InstallDir 'scripts'
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
New-Item -ItemType Directory -Path $SrcDir     -Force | Out-Null
New-Item -ItemType Directory -Path $ScriptsDir -Force | Out-Null

# 5. Install source & scripts (local copy if run from repo folder, else download from GitHub)
$files = @(
    'src/MawqfiDisplay.cs',
    'scripts/build-app.ps1',
    'scripts/unlock.ps1',
    'scripts/lock.ps1',
    'scripts/update.ps1',
    'scripts/uninstall.ps1'
)

$localRoot = $PSScriptRoot
$useLocal = ($localRoot -and (Test-Path (Join-Path $localRoot 'src\MawqfiDisplay.cs')) -and (Test-Path (Join-Path $localRoot 'scripts\build-app.ps1')))

if ($useLocal) {
    Write-Host "[INFO] Installing from local folder: $localRoot" -ForegroundColor Cyan
    foreach ($rel in $files) {
        $src  = Join-Path $localRoot ($rel -replace '/', '\')
        $dest = Join-Path $InstallDir ($rel -replace '/', '\')
        Copy-Item -Path $src -Destination $dest -Force
    }
} else {
    Write-Host "[INFO] Downloading files from GitHub: $RepoRawBase" -ForegroundColor Cyan
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    foreach ($rel in $files) {
        $url  = "$RepoRawBase/$rel"
        $dest = Join-Path $InstallDir ($rel -replace '/', '\')
        Write-Host "  -> $rel"
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
    }
}

# 6. Install pre-built MawqfiDisplay.exe if present (zero compiler needed), else compile natively
$sourceCs = Join-Path $SrcDir 'MawqfiDisplay.cs'
$exeOut   = Join-Path $InstallDir 'MawqfiDisplay.exe'
$localPrebuiltExe = if ($localRoot) { Join-Path $localRoot 'MawqfiDisplay.exe' } else { '' }

if ($localPrebuiltExe -and (Test-Path $localPrebuiltExe)) {
    Write-Host '[INFO] Copying pre-built MawqfiDisplay.exe (zero dependencies needed)...' -ForegroundColor Cyan
    Copy-Item -Path $localPrebuiltExe -Destination $exeOut -Force
} else {
    Write-Host '[INFO] Compiling native MawqfiDisplay.exe (zero-browser WPF)...' -ForegroundColor Cyan
    $buildScript = Join-Path $ScriptsDir 'build-app.ps1'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $buildScript -SourcePath $sourceCs -OutputPath $exeOut
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile MawqfiDisplay.exe' }
}
$sizeKb = [math]::Round((Get-Item $exeOut).Length / 1KB, 1)
Write-Host "[OK] Ready: MawqfiDisplay.exe ($sizeKb KB)." -ForegroundColor Green

# 6b. Pre-compile to native image via built-in NGEN (much faster cold boot on weak HDD/eMMC)
try {
    $ngen = @(
        "$env:windir\Microsoft.NET\Framework64\v4.0.30319\ngen.exe",
        "$env:windir\Microsoft.NET\Framework\v4.0.30319\ngen.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($ngen) {
        Write-Host '[INFO] Optimizing startup speed (NGEN native image)...' -ForegroundColor Cyan
        & $ngen install $exeOut /nologo /silent 2>$null | Out-Null
    }
} catch {}

# 7. Save config.json (only SHA-256 hash of PIN is stored, never plain text)
$config = @{
    PinHash     = $PinHash
    HideTaskbar = $true
    RepoRawBase = $RepoRawBase
    InstalledAt = (Get-Date).ToString('o')
}
$config | ConvertTo-Json -Depth 3 | Set-Content -Path (Join-Path $InstallDir 'config.json') -Encoding UTF8 -Force
Write-Host '[OK] Configuration saved (PIN stored securely as SHA-256 hash).' -ForegroundColor Green

# 8. Create global CLI shims in System32 for quick remote admin control
$shims = @{
    'mawqfi-exit.cmd'      = "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$ScriptsDir\unlock.ps1`" %*"
    'mawqfi-lock.cmd'      = "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$ScriptsDir\lock.ps1`" %*"
    'mawqfi-update.cmd'    = "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$ScriptsDir\update.ps1`" %*"
    'mawqfi-uninstall.cmd' = "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$ScriptsDir\uninstall.ps1`" %*"
}
foreach ($kv in $shims.GetEnumerator()) {
    Set-Content -Path (Join-Path "$env:SystemRoot\System32" $kv.Key) -Value $kv.Value -Encoding ASCII -Force
}
Write-Host '[OK] Admin commands installed: mawqfi-exit, mawqfi-lock, mawqfi-update, mawqfi-uninstall' -ForegroundColor Green

# 9. Prevent Windows 10 screen sleep / standby / screensaver
Write-Host '[INFO] Configuring Windows 10 power settings (never sleep)...' -ForegroundColor Cyan
& powercfg -change -monitor-timeout-ac 0 2>$null
& powercfg -change -monitor-timeout-dc 0 2>$null
& powercfg -change -standby-timeout-ac 0 2>$null
& powercfg -change -standby-timeout-dc 0 2>$null
& powercfg -change -hibernate-timeout-ac 0 2>$null
try {
    Set-ItemProperty -Path 'HKCU:\Control Panel\Desktop' -Name 'ScreenSaveActive' -Value '0' -ErrorAction SilentlyContinue
} catch {}

# 10. Register TRIPLE-LAYER persistent auto-start (fast boot, 100% guaranteed on Windows 10/11)
#     All 3 launch native MawqfiDisplay.exe --watchdog (zero PowerShell at boot, single-instance Mutex)
Write-Host '[INFO] Registering fast triple-layer persistent auto-start...' -ForegroundColor Cyan
$watchdogArgs = "--watchdog --dir `"$InstallDir`""

# Remove Windows 10 artificial startup delay for Run/Startup apps
try {
    $serPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize'
    if (-not (Test-Path $serPath)) { New-Item -Path $serPath -Force | Out-Null }
    Set-ItemProperty -Path $serPath -Name 'StartupDelayInMSec' -Type DWord -Value 0 -Force
} catch {}

# Layer A: Windows Scheduled Task (AtLogOn, Highest privileges, Priority 4 = Normal instead of slow default 7)
$action = New-ScheduledTaskAction -Execute $exeOut -Argument $watchdogArgs
$trigger = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -GroupId 'BUILTIN\Users' -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -StartWhenAvailable `
    -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
    -RestartCount 999 `
    -RestartInterval (New-TimeSpan -Minutes 1) `
    -MultipleInstances IgnoreNew
$settings.Priority = 4

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null

# Layer B: Machine-wide Registry Run key (works for ALL accounts, Microsoft/Local/Auto-Logon)
$runKeyPath = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $runKeyPath -Name $TaskName -Value "`"$exeOut`" $watchdogArgs" -Force

# Layer C: All-Users Startup Folder Shortcut (backup guaranteed launch)
try {
    $startupDir = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\StartUp'
    $lnkPath = Join-Path $startupDir "$TaskName.lnk"
    $wsh = New-Object -ComObject WScript.Shell
    $sc = $wsh.CreateShortcut($lnkPath)
    $sc.TargetPath = $exeOut
    $sc.Arguments = $watchdogArgs
    $sc.WorkingDirectory = $InstallDir
    $sc.Save()
} catch {}

Write-Host '[OK] Triple-layer auto-start registered (Scheduled Task + HKLM Run + Startup Folder).' -ForegroundColor Green

Write-Host ''
Write-Host '============================================================' -ForegroundColor Green
Write-Host '   INSTALLATION COMPLETE! (Native Ultra-Light Mode)         ' -ForegroundColor Green
Write-Host '============================================================' -ForegroundColor Green
Write-Host '  Emergency Exit Methods:' -ForegroundColor Yellow
Write-Host '   1) Keyboard : Press Ctrl + Shift + Alt + X -> Enter PIN'
Write-Host '   2) Touch    : Tap top-left corner 5 times -> Enter PIN'
Write-Host '   3) Remote   : Run "mawqfi-exit" in PowerShell / CMD'
Write-Host '  Re-lock      : Run "mawqfi-lock" (or reboot Windows)'
Write-Host '  Update       : Run "mawqfi-update" to pull latest from GitHub'
Write-Host '  Uninstall    : Run "mawqfi-uninstall"'
Write-Host ''

if (-not $NoLaunch) {
    Write-Host '[INFO] Locking screen into MAWQFI Display now...' -ForegroundColor Cyan
    Start-Process -FilePath $exeOut -ArgumentList $watchdogArgs
}
