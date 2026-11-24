@echo off
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0"

echo ========================================================
echo   BG3ModdingDashboard — Single-File EXE Build
echo ========================================================
echo.

dotnet publish BG3ModdingDashboard.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
if errorlevel 1 (
    echo.
    echo [HIBA] A fordítás / publikálás sikertelen volt.
    pause
    exit /b %ERRORLEVEL%
)

copy /Y "publish\BG3ModdingDashboard.exe" "BG3ModdingDashboard.exe" >nul
if errorlevel 1 (
    echo [HIBA] Nem sikerült átmásolni a BG3ModdingDashboard.exe fájlt.
    pause
    exit /b 1
)

echo.
echo [SIKER] Elkészült az egyfájlos futtatható alkalmazás:
echo   %cd%\BG3ModdingDashboard.exe
echo.
