@echo off
cd /d "%~dp0"
rem Needs the .NET 10 SDK (dotnet on PATH). Produces a self-contained win-x64 single file.
dotnet publish dfy_hid.csproj -c Release -r win-x64 --self-contained true -o publish || exit /b 1
copy /y publish\dfy_hid.exe ..\..\vk\dfy_hid.exe >nul
echo Built ..\..\vk\dfy_hid.exe

