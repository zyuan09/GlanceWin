@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
"%CSC%" /nologo /optimize+ /define:GLANCE_TEST,PERF_TEST /win32manifest:assets\Glance.manifest /lib:"%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,System.Xaml.dll /main:PerfTest /out:bin\PerfTest.exe /recurse:src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
bin\PerfTest.exe
exit /b %errorlevel%
