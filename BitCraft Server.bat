@echo off
setlocal
if not "%~1"=="" goto direct

echo BitCraft Dev1x1 Local Server
echo.
echo   1. Start all services
echo   2. Stop all services
echo   Q. Quit
choice /c 12Q /n /m "Choose an option: "
if errorlevel 255 exit /b 1
if errorlevel 3 exit /b 0
if not errorlevel 1 exit /b 0
if errorlevel 2 (set "action=Stop") else (set "action=Start")
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0BitCraft Server.ps1" "%action%"
set "result=%errorlevel%"
echo.
pause
exit /b %result%

:direct
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0BitCraft Server.ps1" "%~1"
exit /b %errorlevel%
