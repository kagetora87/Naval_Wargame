@echo off
rem Opens this project in the .NET (C#) build of Godot. The standard Godot cannot load the C# scripts.
set "GODOT=D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%GODOT%" (
  echo Could not find Godot .NET at:
  echo   %GODOT%
  echo Edit the GODOT line in this file to point at your Godot .NET exe.
  pause
  exit /b 1
)
start "" "%GODOT%" --path "%~dp0." -e
