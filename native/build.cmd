@echo off
setlocal
cd /d "%~dp0.."
if not exist bin mkdir bin
if "%ZIG%"=="" set "ZIG=zig"
if exist "..\work\zig-windows-x86_64-0.13.0\zig.exe" set "ZIG=..\work\zig-windows-x86_64-0.13.0\zig.exe"
set "ZIG_GLOBAL_CACHE_DIR=%CD%\obj\zig"
"%ZIG%" c++ -target x86_64-windows-gnu -shared -O2 -std=c++17 -fno-exceptions -fno-rtti -nostdlib++ -s native\Taskbar.cpp -luser32 -lgdi32 -o bin\Glance.Taskbar.dll
exit /b %errorlevel%