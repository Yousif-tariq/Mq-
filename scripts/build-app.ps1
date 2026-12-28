#Requires -Version 5.1
<#
.SYNOPSIS
    Compiles src/MawqfiDisplay.cs into a tiny (~30 KB) native Windows 10 WPF executable
    using the .NET Framework 4.x compiler built into every Windows 10 machine.
    Zero external SDKs, zero Edge/Chrome, zero disk cache.
#>
param(
    [Parameter(Mandatory = $true)][string]$SourcePath,
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'

# Locate built-in .NET Framework 4.x compiler (64-bit preferred, fallback to 32-bit)
$fwCandidates = @(
    "$env:windir\Microsoft.NET\Framework64\v4.0.30319",
    "$env:windir\Microsoft.NET\Framework\v4.0.30319"
)

$fwDir = $fwCandidates | Where-Object { Test-Path (Join-Path $_ 'csc.exe') } | Select-Object -First 1
if (-not $fwDir) {
    throw 'Built-in .NET Framework 4.x compiler (csc.exe) was not found.'
}

$csc = Join-Path $fwDir 'csc.exe'
$wpfDir = Join-Path $fwDir 'WPF'

$refs = @(
    (Join-Path $wpfDir 'PresentationFramework.dll'),
    (Join-Path $wpfDir 'PresentationCore.dll'),
    (Join-Path $wpfDir 'WindowsBase.dll'),
    (Join-Path $fwDir  'System.Xaml.dll'),
    (Join-Path $fwDir  'System.dll'),
    (Join-Path $fwDir  'System.Core.dll')
)

$outDir = Split-Path $OutputPath -Parent
if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$argsList = @(
    '/nologo',
    '/codepage:65001',
    '/target:winexe',
    '/optimize+',
    "/out:$OutputPath"
)
foreach ($r in $refs) {
    $argsList += "/reference:$r"
}
$argsList += $SourcePath

$output = & $csc @argsList 2>&1
if ($LASTEXITCODE -ne 0) {
    throw "Failed to compile MawqfiDisplay.exe:`n$($output -join "`n")"
}
