#Requires -Version 5.1
<#
.SYNOPSIS
    Safe local test of MAWQFI Native WPF Kiosk Display on your laptop.
    Does NOT modify Windows Startup, Scheduled Tasks, or Power Settings.
    Default Test PIN: 1234
#>
param(
    [string]$Pin = '1234'
)

$ErrorActionPreference = 'Stop'

$RepoDir  = $PSScriptRoot
$SourceCs = Join-Path $RepoDir 'src\MawqfiDisplay.cs'
$ExePath  = Join-Path $RepoDir 'MawqfiDisplay.exe'
$Builder  = Join-Path $RepoDir 'scripts\build-app.ps1'

Write-Host ''
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '   MAWQFI Native Display - Safe Laptop Test Mode             ' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '[INFO] Compiling lightweight native MawqfiDisplay.exe...' -ForegroundColor Cyan
& $Builder -SourcePath $SourceCs -OutputPath $ExePath
$sizeKb = [math]::Round((Get-Item $ExePath).Length / 1KB, 1)
Write-Host "[OK] Ready ($sizeKb KB - Zero Browser, Always-On-Top, Win+D Immune)" -ForegroundColor Green
Write-Host ''
Write-Host "  Test PIN : $Pin" -ForegroundColor Yellow
Write-Host '  To Exit  : Press Ctrl + Shift + Alt + X  -> Enter PIN' -ForegroundColor Green
Write-Host '             OR click top-left corner 5 times -> Enter PIN' -ForegroundColor Green
Write-Host '  Try It   : Press Win+D or Alt+F4 - it snaps right back!' -ForegroundColor Cyan
Write-Host '  Note     : No permanent Windows settings will be changed.' -ForegroundColor Gray
Write-Host ''
Write-Host 'Starting Kiosk Display in 2 seconds...' -ForegroundColor Cyan
Start-Sleep -Seconds 2

$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $hb = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Pin))
    $pinHash = ([System.BitConverter]::ToString($hb) -replace '-', '').ToLowerInvariant()
} finally {
    $sha.Dispose()
}

& $ExePath --watchdog --dir $RepoDir --pin-hash $pinHash
