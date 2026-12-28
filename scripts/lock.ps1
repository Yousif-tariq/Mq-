#Requires -Version 5.1
<#
.SYNOPSIS
    Immediately locks and starts the MAWQFI Kiosk Display.
    Run: mawqfi-lock
#>

$InstallDir = 'C:\MawqfiDisplay'
$UnlockFlag = Join-Path $InstallDir 'unlock.flag'
$ExePath    = Join-Path $InstallDir 'MawqfiDisplay.exe'

if (Test-Path $UnlockFlag) {
    Remove-Item $UnlockFlag -Force -ErrorAction SilentlyContinue
}

if (Test-Path $ExePath) {
    Start-Process -FilePath $ExePath -ArgumentList "--watchdog --dir `"$InstallDir`""
    Write-Host '[OK] MAWQFI Kiosk Display locked and started.' -ForegroundColor Green
} else {
    Write-Host '[ERROR] MAWQFI Display is not installed. Run install.ps1 first.' -ForegroundColor Red
    exit 1
}
