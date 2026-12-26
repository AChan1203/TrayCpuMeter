@echo off
setlocal
rem Build, install to %LOCALAPPDATA%\Programs\CpuTrayMeter, register logon autostart, and (re)start.
set "ROOT=%~dp0"
set "DEST=%LOCALAPPDATA%\Programs\CpuTrayMeter"
set "EXE=%DEST%\TrayCpuMeter.exe"

call "%ROOT%build.cmd" || exit /b 1

if not exist "%DEST%" mkdir "%DEST%"

rem stop a running copy so the binary can be replaced
taskkill /IM TrayCpuMeter.exe /F >nul 2>&1
timeout /t 1 /nobreak >nul

copy /Y "%ROOT%build\TrayCpuMeter.exe" "%EXE%" >nul || exit /b 1
copy /Y "%ROOT%lib\LibreHardwareMonitorLib.dll" "%DEST%\LibreHardwareMonitorLib.dll" >nul || exit /b 1

reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v TrayCpuMeter /t REG_SZ /d "\"%EXE%\"" /f >nul || exit /b 1

start "" "%EXE%"
echo [ok] installed to %EXE%
echo [ok] autostart registered (HKCU Run: TrayCpuMeter)
