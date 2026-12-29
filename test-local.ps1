#Requires -Version 5.1
<#
.SYNOPSIS
    Safe local test of MAWQFI Native WPF Kiosk Display on your laptop.
    Does NOT modify Windows Startup, Scheduled Tasks, or Power Settings.
    Instant exit: Ctrl+Shift+Q  OR  5 quick clicks in top-left corner.
#>

$ErrorActionPreference = 'Stop'

$RepoDir  = $PSScriptRoot
$SourceCs = Join-Path $RepoDir 'src\MawqfiDisplay.cs'
$ExePath  = Join-Path $RepoDir 'MawqfiDisplay.exe'
$Builder  = Join-Path $RepoDir 'scripts\build-app.ps1'

Write-Host ''
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '   MAWQFI Native Display - Safe Laptop Test Mode            ' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '[INFO] Compiling lightweight native MawqfiDisplay.exe...' -ForegroundColor Cyan
& $Builder -SourcePath $SourceCs -OutputPath $ExePath
$sizeKb = [math]::Round((Get-Item $ExePath).Length / 1KB, 1)
Write-Host "[OK] Ready ($sizeKb KB - Zero Browser, Always-On-Top, Win+D Immune)" -ForegroundColor Green
Write-Host ''
Write-Host '  Easy Exit (no password):' -ForegroundColor Yellow
Write-Host '   - Press Ctrl + Shift + Q  (or Ctrl + Shift + Alt + X)' -ForegroundColor Green
Write-Host '   - OR click top-left corner 5 times quickly' -ForegroundColor Green
Write-Host '  Try It   : Press Win+D or Alt+F4 - it snaps right back!' -ForegroundColor Cyan
Write-Host '  Note     : No permanent Windows settings will be changed.' -ForegroundColor Gray
Write-Host ''
Write-Host 'Starting Kiosk Display in 2 seconds...' -ForegroundColor Cyan
Start-Sleep -Seconds 2

& $ExePath --watchdog --dir $RepoDir
