@echo off
cd /d "%~dp0"

rem Zapret Manager build (.NET 8, WinForms). Requires .NET 8 SDK.
rem Download: https://dotnet.microsoft.com/download/dotnet/8.0

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET 8 SDK not found. Install it and run this file again.
    pause
    exit /b 1
)

dotnet build src\ZapretManager.csproj -c Release
if errorlevel 1 (
    echo.
    echo [ERROR] Build failed. See messages above.
    pause
    exit /b 1
)

echo.
echo Done: %~dp0src\bin\Release\net8.0-windows\ZapretManager.exe
echo Run ZapretManager.exe as Administrator.
pause
