#Requires -Version 5.1
<#
.SYNOPSIS
    Updates MAWQFI Display source & scripts from GitHub, recompiles MawqfiDisplay.exe,
    and restarts the locked display.
    Run: mawqfi-update
#>

$ErrorActionPreference = 'Stop'

$InstallDir = 'C:\MawqfiDisplay'
$ConfigPath = Join-Path $InstallDir 'config.json'

if (-not (Test-Path $ConfigPath)) {
    Write-Host '[ERROR] config.json not found. Run install.ps1 first.' -ForegroundColor Red
    exit 1
}

$cfg = Get-Content $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $cfg.RepoRawBase) {
    Write-Host '[ERROR] RepoRawBase is not configured in config.json.' -ForegroundColor Red
    exit 1
}

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$base = $cfg.RepoRawBase.TrimEnd('/')

Write-Host '[INFO] Unlocking kiosk before update...' -ForegroundColor Cyan
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'scripts\unlock.ps1') -Force

$files = @(
    'src/MawqfiDisplay.cs',
    'scripts/build-app.ps1',
    'scripts/unlock.ps1',
    'scripts/lock.ps1',
    'scripts/update.ps1',
    'scripts/uninstall.ps1'
)

foreach ($rel in $files) {
    $url = "$base/$rel"
    $dest = Join-Path $InstallDir ($rel -replace '/', '\')
    $dir = Split-Path $dest -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Write-Host "  Downloading $rel ..."
    Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
}

Write-Host '[INFO] Recompiling native MawqfiDisplay.exe...' -ForegroundColor Cyan
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'scripts\build-app.ps1') `
    -SourcePath (Join-Path $InstallDir 'src\MawqfiDisplay.cs') `
    -OutputPath (Join-Path $InstallDir 'MawqfiDisplay.exe')
if ($LASTEXITCODE -ne 0) { throw 'Failed to recompile MawqfiDisplay.exe' }

Write-Host '[OK] Update complete. Re-locking display...' -ForegroundColor Green
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'scripts\lock.ps1')
