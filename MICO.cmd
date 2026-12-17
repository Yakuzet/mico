@echo off
rem MICO launcher: starts the local server if it is not running, then opens the cartridge shelf in the browser.
cd /d "%~dp0"
netstat -an | findstr /c:"127.0.0.1:8088" | findstr LISTENING >nul
if errorlevel 1 (
  start "MICO server - closing it stops the console" /min python -m http.server 8088 --bind 127.0.0.1
  timeout /t 1 /nobreak >nul
)
start "" "http://127.0.0.1:8088/MICO.html"
