@echo off
cd /d "%~dp0"
set EXE=%~dp0bin\Release\net8.0-windows\GhostCodeOverlay.exe
if not exist "%EXE%" (
    echo Building GhostCodeOverlay (Release)...
    dotnet build -c Release --nologo
)
start "" "%EXE%"
