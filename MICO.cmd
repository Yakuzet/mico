@echo off
rem MICO launcher: starts the local server if it is not running, then opens the cartridge shelf in the browser.
rem The server is tools\serve.js (Node.js; it also installs engine updates from the editor).
rem Without Node.js it falls back to Python, which can play but not update.
cd /d "%~dp0"
netstat -an | findstr /c:"127.0.0.1:8088" | findstr LISTENING >nul
if not errorlevel 1 goto open
where node >nul 2>nul
if errorlevel 1 goto python
start "MICO server - closing it stops the console" /min node tools\serve.js
goto wait
:python
start "MICO server - closing it stops the console" /min python -m http.server 8088 --bind 127.0.0.1
:wait
timeout /t 1 /nobreak >nul
:open
start "" "http://127.0.0.1:8088/MICO.html"
