@echo off
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0"

set "TAG=%~1"
if "%TAG%"=="" (
    for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "([xml](Get-Content 'BG3ModdingDashboard.csproj')).Project.PropertyGroup.Version | Select-Object -First 1"`) do set "TAG=v%%V"
)

echo ========================================================
echo   BG3ModdingDashboard — GitHub Release (%TAG%)
echo ========================================================
echo.

dotnet run --project Tests\BG3ModdingDashboard.Tests.csproj
if errorlevel 1 (
    echo [HIBA] A tesztek elbuktak, a kiadás megszakítva.
    pause
    exit /b 1
)

dotnet publish BG3ModdingDashboard.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
if errorlevel 1 (
    echo [HIBA] A fordítás sikertelen volt.
    pause
    exit /b 1
)

copy /Y "publish\BG3ModdingDashboard.exe" "BG3ModdingDashboard.exe" >nul
if not exist "publish\dashboard_config.json" rmdir /S /Q publish

git push origin main
git tag -f "%TAG%"
git push -f origin "%TAG%"

gh release view "%TAG%" >nul 2>&1
if errorlevel 1 (
    gh release create "%TAG%" "BG3ModdingDashboard.exe" --title "BG3 Modding Dashboard %TAG%" --generate-notes
) else (
    gh release upload "%TAG%" "BG3ModdingDashboard.exe" --clobber
)

echo.
echo [SIKER] GitHub Release frissítve: %TAG%
pause
