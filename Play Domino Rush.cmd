@echo off
rem Starts the built game, or opens the project in Unity when there is no build yet.
set "ROOT=%~dp0"
set "GAME=%ROOT%Builds\Windows\DominoRushTumble.exe"
set "UNITY=%ProgramFiles%\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if not exist "%UNITY%" set "UNITY=D:\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if exist "%GAME%" (start "" "%GAME%") else if exist "%UNITY%" (start "" "%UNITY%" -projectPath "%ROOT%unity\DominoRushTumble") else (
  echo No build found and Unity 6000.3.31f1 is not installed. See docs\HANDOFF.md.
  pause
)
