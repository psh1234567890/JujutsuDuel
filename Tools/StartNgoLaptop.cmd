@echo off
setlocal
set "UPDATER=%~dp0UpdateAndPlayNgo.ps1"
if not exist "%UPDATER%" (
  echo UpdateAndPlayNgo.ps1 must be next to StartNgoLaptop.cmd.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%UPDATER%" -Mode Client %*
if errorlevel 1 (
  echo NGO update or launch failed. Read the error above.
  pause
  exit /b 1
)
endlocal