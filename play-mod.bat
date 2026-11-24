@echo off
rem Launch the Cuervo Air Jump test (offline, separate save).
cd /d "%~dp0"

set "ME3=tools\me3\bin\me3.exe"
set "PROFILE=build\duskbloods-airjump\profile.me3"

if not exist "%ME3%" (
  echo me3 not found: %ME3%
  pause
  exit /b 1
)
if not exist "%PROFILE%" (
  echo Mod profile not found: %PROFILE%
  echo Build it first: scripts\build-cuervo-airjump-test.ps1 -DuskbloodsNup PATH
  pause
  exit /b 1
)

echo Starting the Cuervo Air Jump test (offline only)...
set "NR_CUERVO_AIRJUMP_PROBE=1"
"%ME3%" launch --online false -p "%PROFILE%"
if errorlevel 1 (
  echo me3 exited with error %errorlevel%
  pause
)
