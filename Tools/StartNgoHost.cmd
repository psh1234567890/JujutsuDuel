@echo off
setlocal
set "UPDATER=%~dp0UpdateAndPlayNgo.ps1"
if not exist "%UPDATER%" (
  echo UpdateAndPlayNgo.ps1 must be next to StartNgoHost.cmd.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%UPDATER%" -Mode Host %*
if errorlevel 1 (
  echo NGO host update or launch failed. Read the error above.
  pause
  exit /b 1
)
endlocal