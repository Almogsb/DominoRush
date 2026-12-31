@echo off
setlocal
set "ACTION=%~1"
if "%ACTION%"=="" set "ACTION=status"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\dev-servers.ps1" -Action %ACTION%
exit /b %ERRORLEVEL%
