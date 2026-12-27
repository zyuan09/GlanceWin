@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "TRAY_PROTOCOL_TEST="
if /i "%GLANCE_TRAY_TEST%"=="classic" set "TRAY_PROTOCOL_TEST=Overview.TrayTestWindow"
for %%T in (Test PolicyTest SortTest FlowTest CheckLayout BackgroundTest DockTest AltTest ExplorerTest HandoffTest %TRAY_PROTOCOL_TEST%) do (
  "%CSC%" /nologo /define:GLANCE_TEST /win32manifest:assets\Glance.manifest /lib:"%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,System.Xaml.dll /win32icon:assets\Glance.ico /main:%%T /out:bin\%%T.exe /recurse:src\*.cs tests\*.cs
  if errorlevel 1 exit /b 1
  if not errorlevel 0 exit /b 1
  "bin\%%T.exe"
  if errorlevel 1 exit /b 1
  if not errorlevel 0 exit /b 1
)



