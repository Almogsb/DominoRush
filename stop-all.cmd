@echo off
rem Stop the local live-testing servers started by start-all.cmd.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\stop-local.ps1" %*
if errorlevel 1 pause
