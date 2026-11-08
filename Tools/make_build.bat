@echo off
rem Double-click to build the player and zip it (patch version +1). Pass extra args, e.g.: make_build.bat -BuildScene
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0make_build.ps1" %*
echo.
echo Exit code: %ERRORLEVEL%
pause
