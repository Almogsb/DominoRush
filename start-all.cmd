@echo off
rem Start PRODUCTION (5080), DEV (5081) and MULTI-PLAYER PILOT (5082), then print the URLs.
rem Stop them with stop-all.cmd.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start-local.ps1" %*
if errorlevel 1 pause
