@echo off
setlocal
rem Build with the .NET Framework compiler shipped with Windows (no SDK required).
set "ROOT=%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "GAC=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL"
set "UIA=%GAC%\UIAutomationClient\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationClient.dll"
set "UIAT=%GAC%\UIAutomationTypes\v4.0_4.0.0.0__31bf3856ad364e35\UIAutomationTypes.dll"
set "WB=%GAC%\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll"

if not exist "%CSC%" (
  echo [x] csc.exe not found: %CSC%
  exit /b 1
)
if not exist "%ROOT%build" mkdir "%ROOT%build"

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /win32manifest:"%ROOT%app.manifest" ^
  /reference:System.dll ^
  /reference:System.Core.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:System.Web.Extensions.dll ^
  /reference:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\System.Management.dll" ^
  /reference:"%UIA%" ^
  /reference:"%UIAT%" ^
  /reference:"%WB%" ^
  /reference:"%ROOT%lib\LibreHardwareMonitorLib.dll" ^
  /out:"%ROOT%build\TrayCpuMeter.exe" ^
  "%ROOT%TrayCpuMeter.cs" ^
  "%ROOT%EnergyStore.cs" ^
  "%ROOT%EnergyStats.cs" ^
  "%ROOT%Weather.cs" ^
  "%ROOT%WeatherIcon.cs" ^
  "%ROOT%NetworkStore.cs" ^
  "%ROOT%NetworkSampler.cs" ^
  "%ROOT%TrafficStats.cs" ^
  "%ROOT%MeterSettings.cs" ^
  "%ROOT%MeterSettingsForm.cs"

if errorlevel 1 (
  echo [x] BUILD FAILED
  exit /b 1
)
echo [ok] build\TrayCpuMeter.exe
copy /Y "%ROOT%lib\LibreHardwareMonitorLib.dll" "%ROOT%build\LibreHardwareMonitorLib.dll" >nul
