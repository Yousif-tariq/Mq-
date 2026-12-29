#Requires -Version 5.1
<#
.SYNOPSIS
    Instant exit from MAWQFI Kiosk mode (no password required).
    Run: mawqfi-exit
#>

$InstallDir = 'C:\MawqfiDisplay'
$UnlockFlag = Join-Path $InstallDir 'unlock.flag'

# Signal native app and watchdog to exit cleanly
if (Test-Path $InstallDir) {
    Set-Content -Path $UnlockFlag -Value (Get-Date).ToString('o') -Encoding UTF8 -Force
}

Start-Sleep -Milliseconds 700

# Ensure native display process is stopped
Get-Process -Name 'MawqfiDisplay' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# Restore Windows taskbar
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class MawqfiRestore {
    [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string w);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
}
"@ -ErrorAction SilentlyContinue

$h1 = [MawqfiRestore]::FindWindow('Shell_TrayWnd', $null)
if ($h1 -ne [IntPtr]::Zero) { [void][MawqfiRestore]::ShowWindow($h1, 5) }
$h2 = [MawqfiRestore]::FindWindow('Shell_SecondaryTrayWnd', $null)
if ($h2 -ne [IntPtr]::Zero) { [void][MawqfiRestore]::ShowWindow($h2, 5) }

if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) {
    Start-Process explorer.exe
}

Write-Host '[OK] MAWQFI Kiosk exited. Desktop & taskbar restored.' -ForegroundColor Green
Write-Host '     (It will automatically launch again on reboot, or run: mawqfi-lock)' -ForegroundColor Cyan
