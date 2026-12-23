@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1" %*
set "ERR=%ERRORLEVEL%"
if not "%MABLACKGUARDS_NOPAUSE%"=="1" (
  echo.
  pause
)
exit /b %ERR%
