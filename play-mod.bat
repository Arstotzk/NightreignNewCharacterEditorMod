@echo off
rem Launch Nightreign with the new-heroes mod (offline, separate save NR0000_hero_test.sl2).
cd /d "%~dp0"

set "ME3=tools\me3\bin\me3.exe"
set "PROFILE=dist_plugin\profile.me3"

if not exist "%ME3%" (
  echo me3 not found: %ME3%
  pause
  exit /b 1
)
if not exist "%PROFILE%" (
  echo Mod profile not found: %PROFILE%
  echo Build it first: scripts\build-dist.ps1 and scripts\build-hero-plugin.ps1
  pause
  exit /b 1
)

echo Starting Nightreign with mod (offline only)...
"%ME3%" launch -p "%PROFILE%"
if errorlevel 1 (
  echo me3 exited with error %errorlevel%
  pause
)
