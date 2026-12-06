@echo off
cd /d "%~dp0"
set EXE=%~dp0bin\Release\net8.0-windows\GhostCodeOverlay.exe
if not exist "%EXE%" (
    dotnet build -c Release --nologo
)
start "" "%EXE%"
