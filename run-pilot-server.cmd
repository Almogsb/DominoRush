@echo off
rem LOCAL MULTI-PLAYER PILOT: the real config, its own data (data\pilot), several players on this machine.
rem Game: http://localhost:5082/   Each browser tab picks a player name in the strip at the top.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-server.ps1" -Pilot %*
if errorlevel 1 pause
