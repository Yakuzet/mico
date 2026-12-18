@echo off
rem MICO launcher: builds the MICO app (C# / WPF, source in native\) when needed, then starts it.
rem Needs the .NET 9 SDK (https://dotnet.microsoft.com/download). Arguments are passed on,
rem e.g.  MICO.cmd --dev   or   MICO.cmd --play starter
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (echo MICO needs the .NET 9 SDK: https://dotnet.microsoft.com/download & pause & exit /b 1)
dotnet build native\Mico.App -c Release -v q -nologo || (pause & exit /b 1)
start "" "native\Mico.App\bin\Release\net9.0-windows\MICO.exe" %*
