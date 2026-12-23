@echo off
setlocal
if "%~1"=="" (
  echo Usage: tools\build-patcher.bat "path\to\Blackguards 2"
  exit /b 1
)

set GAME=%~1
set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set OUT=%~dp0..\bin
if not exist "%OUT%" mkdir "%OUT%"

"%CSC%" /nologo /platform:x86 /target:exe ^
  /out:"%OUT%\PatchBepInExThreading.exe" ^
  /reference:"%GAME%\BepInEx\core\Mono.Cecil.dll" ^
  "%~dp0PatchBepInExThreading.cs"

if errorlevel 1 exit /b 1
echo Built %OUT%\PatchBepInExThreading.exe
