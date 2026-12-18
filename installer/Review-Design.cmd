@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Review-Windows.ps1"
if errorlevel 1 pause
