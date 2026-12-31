@echo off
setlocal
set "ROOT=%~dp0"
set "LOCAL_EXE=%ROOT%Builds\Windows\DominoRushTumble.exe"
set "WORK_EXE=C:\UnityWork\Builds\Windows\DominoRushTumble.exe"
set "PROJECT=%ROOT%unity\DominoRushTumble"
set "UNITY_EXE=D:\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if not exist "%UNITY_EXE%" set "UNITY_EXE=%ProgramFiles%\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if exist "%LOCAL_EXE%" (
  start "" "%LOCAL_EXE%"
  exit /b 0
)
if exist "%WORK_EXE%" (
  start "" "%WORK_EXE%"
  exit /b 0
)
if exist "%UNITY_EXE%" (
  start "" "%UNITY_EXE%" -projectPath "%PROJECT%"
  exit /b 0
)
if exist "%PROJECT%\Assets\Scenes\TumbleKingdoms.unity" (
  start "" "%PROJECT%\Assets\Scenes\TumbleKingdoms.unity"
  exit /b 0
)
start "" "%PROJECT%\Assets\Scenes\SampleScene.unity"
exit /b 0
