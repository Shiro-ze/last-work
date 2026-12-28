@echo off
setlocal
cd /d "%~dp0"
if not exist "Metro.exe" exit /b 2
if not exist "QA\Temp" mkdir "QA\Temp"
set "TEMP=%CD%\QA\Temp"
set "TMP=%TEMP%"
echo 1. Exit comparison - 10 matched pairs
echo 2. All stations and incidents - 21 runs
echo 3. West Lake route comparison - 8 runs
echo 4. Passenger and exit limits - 3 runs
echo 5. Guided walks - 3 runs with graphics
echo 6. Staff-authorized up escalators - 6 runs
echo 7. All incidents with matched route and spawn settings - 21 runs
echo 8. Fixed-step speed comparison - six runs
echo 9. Guided walks - 80 NPCs per station
echo Q. Quit
choice /C 123456789Q /N /M "Select test: "
set "number=%ERRORLEVEL%"
if %number% GEQ 10 exit /b 0
if %number% LEQ 0 exit /b 1
set "flags=-batchmode -nographics"
if %number%==8 set "mode=rates"
if %number%==9 set "mode=crowdwalk"
if %number%==7 set "mode=matched"
if %number%==6 set "mode=up"
if %number%==1 set "mode=paired"
if %number%==2 set "mode=matrix"
if %number%==3 set "mode=diagnosis"
if %number%==4 set "mode=boundary"
if %number%==5 set "mode=walk"
if %number%==9 set "flags=-screen-fullscreen 0 -screen-width 1280 -screen-height 720 -force-d3d11"
if %number%==5 set "flags=-screen-fullscreen 0 -screen-width 1280 -screen-height 720 -force-d3d11"
echo Running %mode%. See QA\%mode%_*\study.txt for progress.
start "" /wait "%CD%\Metro.exe" -metroStudy %mode% %flags% -logFile "QA\%mode%_%RANDOM%.log"
set "code=%ERRORLEVEL%"
echo Exit code %code%. Verify the final line of study.txt in the latest QA folder.
pause
exit /b %code%
