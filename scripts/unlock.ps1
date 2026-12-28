#Requires -Version 5.1
<#
.SYNOPSIS
    Emergency exit from MAWQFI Kiosk mode (for remote admin or emergency recovery).
    Run: mawqfi-exit  (or: mawqfi-exit -Pin 1234)
#>
param(
    [string]$Pin,
    [switch]$Force
)

$InstallDir = 'C:\MawqfiDisplay'
$ConfigPath = Join-Path $InstallDir 'config.json'
$UnlockFlag = Join-Path $InstallDir 'unlock.flag'

function Get-Sha256Hex {
    param([string]$Text)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Text))
        return ([System.BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

if (-not $Force -and (Test-Path $ConfigPath)) {
    $cfg = Get-Content $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($cfg.PinHash) {
        if (-not $Pin) {
            $sec = Read-Host -Prompt 'Enter MAWQFI Emergency PIN' -AsSecureString
            $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
            try { $Pin = [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) }
            finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
        }
        $hash = Get-Sha256Hex $Pin
        if ($hash -ne $cfg.PinHash.ToLowerInvariant()) {
            Write-Host '[ERROR] Invalid PIN.' -ForegroundColor Red
            exit 1
        }
    }
}

# Signal native app and watchdog to exit cleanly
if (Test-Path $InstallDir) {
    Set-Content -Path $UnlockFlag -Value (Get-Date).ToString('o') -Encoding UTF8 -Force
}

Start-Sleep -Milliseconds 900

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

Write-Host '[OK] MAWQFI Kiosk unlocked. Desktop restored.' -ForegroundColor Green
Write-Host '     (It will automatically re-lock after reboot, or run: mawqfi-lock)' -ForegroundColor Cyan
