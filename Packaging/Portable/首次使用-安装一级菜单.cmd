@echo off
setlocal
title QuickActions Portable Setup
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-QuickActions.ps1"
if errorlevel 1 (
  echo.
  echo QuickActions installation did not complete.
  pause
)
endlocal
