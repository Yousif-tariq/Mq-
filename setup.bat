@echo off
setlocal
set "PIN=%~1"
if "%PIN%"=="" set "PIN=2026"

:: Check Administrator privileges; auto-elevate if needed
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%PIN%' -Verb RunAs"
    exit /b
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Pin "%PIN%"
if %errorlevel% neq 0 (
    echo.
    echo [ERROR] Installation failed. Press any key to close...
    pause >nul
)
