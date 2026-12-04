@echo off
rem Plays the game in its own window, without the editor (faster than playing inside the editor).
rem Builds the C# code first so it always runs the latest version.
set "GODOT=D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%GODOT%" (
  echo Could not find Godot .NET at:
  echo   %GODOT%
  echo Edit the GODOT line in this file to point at your Godot .NET exe.
  pause
  exit /b 1
)
cd /d "%~dp0"
echo Building...
dotnet build NavalWargame.csproj -v q -nologo
if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)
if not exist ".godot\imported" (
  echo Importing Godot assets for first run...
  "%GODOT%" --headless --import --path "%~dp0."
)
start "" "%GODOT%" --path "%~dp0."
