@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
for %%T in (Test PolicyTest SortTest FlowTest CheckLayout) do (
  "%CSC%" /nologo /win32icon:assets\Glance.ico /main:%%T /out:bin\%%T.exe /recurse:src\*.cs tests\*.cs
  if errorlevel 1 exit /b 1
  "bin\%%T.exe"
  if errorlevel 1 exit /b 1
)



