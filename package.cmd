@echo off
setlocal
cd /d "%~dp0"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 7\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe"
if not defined ISCC set "ISCC=ISCC.exe"
call build.cmd
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File installer\PrepareAvif.ps1
if errorlevel 1 exit /b 1
call test.cmd
if errorlevel 1 exit /b 1
"%ISCC%" -q installer\Glance.iss
if errorlevel 1 exit /b 1
echo Installer ready in dist.
