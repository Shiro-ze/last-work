@echo off
setlocal
cd /d "%~dp0"
if not exist "Metro.exe" exit /b 2
if not exist "Logs" mkdir "Logs"
if not exist "Logs\Temp" mkdir "Logs\Temp"
set "TEMP=%CD%\Logs\Temp"
set "TMP=%TEMP%"
start "" /D "%CD%" "%CD%\Metro.exe" -screen-fullscreen 0 -logFile Logs\Player.log
