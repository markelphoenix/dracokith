@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\playtest.ps1" %*
set "EXIT_CODE=%ERRORLEVEL%"
if not "%EXIT_CODE%"=="0" (
    echo.
    echo [Dracokith] Playtest launch failed ^(exit code %EXIT_CODE%^).
    if not defined PROMPT pause
)
exit /b %EXIT_CODE%
