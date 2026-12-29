#Requires -Version 5.1
<#
.SYNOPSIS
    Completely removes MAWQFI Kiosk Display from Windows 10/11 and restores normal desktop.
    Run: mawqfi-uninstall
#>

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator
)
if (-not $isAdmin) {
    Write-Host '[ERROR] Please run PowerShell as Administrator to uninstall.' -ForegroundColor Red
    exit 1
}

$InstallDir = 'C:\MawqfiDisplay'
$TaskName   = 'MawqfiGateDisplay'

Write-Host '[1/4] Stopping MAWQFI Kiosk...' -ForegroundColor Cyan
$unlockScript = Join-Path $InstallDir 'scripts\unlock.ps1'
if (Test-Path $unlockScript) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $unlockScript
}
Get-Process -Name 'MawqfiDisplay' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

Write-Host '[2/4] Removing all auto-start entries (Scheduled Task, Registry, Startup)...' -ForegroundColor Cyan
Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name $TaskName -ErrorAction SilentlyContinue
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $TaskName -ErrorAction SilentlyContinue
$lnkPath = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\StartUp\$TaskName.lnk"
if (Test-Path $lnkPath) { Remove-Item $lnkPath -Force -ErrorAction SilentlyContinue }

Write-Host '[3/4] Removing command shortcuts...' -ForegroundColor Cyan
$shims = @('mawqfi-exit.cmd', 'mawqfi-lock.cmd', 'mawqfi-update.cmd', 'mawqfi-uninstall.cmd')
foreach ($s in $shims) {
    $p = Join-Path "$env:SystemRoot\System32" $s
    if (Test-Path $p) { Remove-Item $p -Force -ErrorAction SilentlyContinue }
}

Write-Host '[4/4] Cleaning up C:\MawqfiDisplay...' -ForegroundColor Cyan
Set-Location $env:TEMP
Start-Sleep -Seconds 1
if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host '[OK] MAWQFI Kiosk Display completely uninstalled.' -ForegroundColor Green
