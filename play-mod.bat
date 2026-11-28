@echo off
setlocal
if not defined NR_FRAMEWORK_ROOT set "NR_FRAMEWORK_ROOT=%~dp0."
if not defined NR_CUERVO_ROOT set "NR_CUERVO_ROOT=%~dp0..\NightreignCuervoCharacter"
if not exist "%NR_CUERVO_ROOT%\play-mod.bat" (
  echo Cuervo launcher not found: "%NR_CUERVO_ROOT%\play-mod.bat"
  exit /b 1
)
call "%NR_CUERVO_ROOT%\play-mod.bat" %*
exit /b %errorlevel%
