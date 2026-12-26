@echo off
setlocal
rem Stop the meter, remove logon autostart, and delete the installed files.
set "DEST=%LOCALAPPDATA%\Programs\CpuTrayMeter"

taskkill /IM TrayCpuMeter.exe /F >nul 2>&1
timeout /t 1 /nobreak >nul

reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v TrayCpuMeter /f >nul 2>&1

if exist "%DEST%" rmdir /S /Q "%DEST%"

echo [ok] stopped, autostart removed, files deleted.
