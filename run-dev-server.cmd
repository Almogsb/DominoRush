@echo off
rem DEV SANDBOX, development only: its own config (config\dev\game-config.dev.json) and data (data\dev).
rem Game: http://localhost:5081/   Dev panel (odds, parameters, simulation, shortcuts): http://localhost:5081/dev/
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-server.ps1" -Dev %*
if errorlevel 1 pause
