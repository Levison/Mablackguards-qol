@echo off
setlocal
if "%~1"=="" (
  echo Usage: tools\build-skip-frozen-turns.bat "path\to\Blackguards 2"
  exit /b 1
)

set GAME=%~1
set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set OUT=%~dp0..\bin
if not exist "%OUT%" mkdir "%OUT%"

"%CSC%" /nologo /noconfig /nostdlib /platform:x86 /target:library ^
  /out:"%OUT%\Mablackguards.SkipFrozenTurns.dll" ^
  /reference:"%GAME%\Blackguards 2_Data\Managed\mscorlib.dll" ^
  /reference:"%GAME%\Blackguards 2_Data\Managed\System.dll" ^
  /reference:"%GAME%\Blackguards 2_Data\Managed\UnityEngine.dll" ^
  /reference:"%GAME%\BepInEx\core\BepInEx.dll" ^
  "%~dp0..\src\Mablackguards.SkipFrozenTurns\SkipFrozenTurnsOptionsMenu.cs" ^
  "%~dp0..\src\Mablackguards.SkipFrozenTurns\SkipFrozenTurnsPlugin.cs"

if errorlevel 1 exit /b 1
echo Built %OUT%\Mablackguards.SkipFrozenTurns.dll
