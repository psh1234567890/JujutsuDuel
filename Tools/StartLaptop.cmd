@echo off
setlocal
set "UPDATER=%~dp0UpdateAndPlayLaptop.ps1"
if not exist "%UPDATER%" (
  echo UpdateAndPlayLaptop.ps1 must be next to StartLaptop.cmd
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%UPDATER%" %*
if errorlevel 1 (
  echo Update or launch failed. Read the error above.
  pause
  exit /b 1
)
endlocal