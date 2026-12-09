@echo off
rem Show whether PRODUCTION (5080), DEV (5081) and PILOT (5082) are up.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\local-status.ps1" %*
