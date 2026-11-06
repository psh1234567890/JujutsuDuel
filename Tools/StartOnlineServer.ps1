param([string]$BindAddress='127.0.0.1',[ValidateRange(1024,65535)][int]$Port=27888)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskExe=Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe'
if(-not(Test-Path -LiteralPath $taskExe)){throw 'Run Tools/BuildOnlineServer.ps1 first.'}
# The server validates that this is loopback/private IPv4. No firewall or router changes.
& $taskExe --bind $BindAddress --port $Port
if($LASTEXITCODE){throw "Server stopped with code $LASTEXITCODE"}
