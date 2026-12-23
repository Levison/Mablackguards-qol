@echo off
setlocal EnableExtensions
rem Always downloads the latest Mablackguards QoL release, then installs it into Blackguards 2.
rem Optional first argument: full path to the Blackguards 2 folder.

set "REPO=Levison/Mablackguards-qol"
set "URL=https://github.com/%REPO%/releases/latest/download/Mablackguards-qol.zip"
set "SUMS=https://github.com/%REPO%/releases/latest/download/SHA256SUMS.txt"
if defined MABLACKGUARDS_RELEASE_URL set "URL=%MABLACKGUARDS_RELEASE_URL%"
if defined MABLACKGUARDS_SUMS_URL set "SUMS=%MABLACKGUARDS_SUMS_URL%"

set "WORKDIR=%TEMP%\Mablackguards-qol-latest"
echo Downloading the latest Mablackguards QoL release...
echo %URL%

if exist "%WORKDIR%" rmdir /s /q "%WORKDIR%"
mkdir "%WORKDIR%" || goto :fail

curl.exe -L --fail --retry 3 --retry-delay 2 -o "%WORKDIR%\Mablackguards-qol.zip" "%URL%"
if errorlevel 1 (
  echo.
  echo Could not download the latest release zip.
  echo A release has to exist on https://github.com/%REPO%/releases
  goto :fail
)

curl.exe -L --fail --retry 3 --retry-delay 2 -o "%WORKDIR%\SHA256SUMS.txt" "%SUMS%"
if errorlevel 1 (
  echo Could not download SHA256SUMS.txt for the latest release.
  goto :fail
)

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$zip = Join-Path $env:TEMP 'Mablackguards-qol-latest\Mablackguards-qol.zip';" ^
  "$sums = Get-Content (Join-Path $env:TEMP 'Mablackguards-qol-latest\SHA256SUMS.txt');" ^
  "$line = $sums | Where-Object { $_ -match 'Mablackguards-qol\.zip$' } | Select-Object -First 1;" ^
  "if (-not $line) { Write-Error 'SHA256SUMS.txt has no entry for Mablackguards-qol.zip'; exit 1 };" ^
  "$expected = ($line -split '\s+')[0].ToUpperInvariant();" ^
  "$actual = (Get-FileHash $zip -Algorithm SHA256).Hash;" ^
  "if ($actual -ne $expected) { Write-Error ('Release zip hash mismatch. Expected ' + $expected + ', got ' + $actual); exit 1 };" ^
  "Write-Host ('Release zip SHA256 OK: ' + $actual)"
if errorlevel 1 goto :fail

tar.exe -xf "%WORKDIR%\Mablackguards-qol.zip" -C "%WORKDIR%"
if errorlevel 1 (
  echo Could not extract the release zip.
  goto :fail
)

if not exist "%WORKDIR%\install.cmd" (
  echo The release zip is missing install.cmd.
  goto :fail
)

call "%WORKDIR%\install.cmd" %*
exit /b %ERRORLEVEL%

:fail
echo.
echo Install failed.
if not "%MABLACKGUARDS_NOPAUSE%"=="1" pause
exit /b 1
