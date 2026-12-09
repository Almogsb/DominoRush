@echo off
rem Normal local game server: http://localhost:5080/  (Ctrl+C to stop).
rem Plays with config\game-config.v*.json and the real local player in data\.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-server.ps1" %*
if errorlevel 1 pause
