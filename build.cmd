@echo off
setlocal
call "%~dp0native\build.cmd"
if errorlevel 1 exit /b 1
cd /d "%~dp0"
if not exist bin mkdir bin
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /lib:"%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,System.Xaml.dll /target:winexe /platform:anycpu /optimize+ /win32icon:assets\Glance.ico /win32manifest:assets\Glance.manifest /out:bin\Glance.exe /recurse:src\*.cs
exit /b %errorlevel%
