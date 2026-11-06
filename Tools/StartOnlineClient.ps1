param([string]$ServerAddress='127.0.0.1',[ValidateRange(1024,65535)][int]$Port=27888,[ValidateRange(1,2)][int]$Count=1)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskRecord=Join-Path $taskRoot 'Logs/OnlinePhase12/build.json'
if(-not(Test-Path -LiteralPath $taskRecord)){throw 'Build the online Windows client first; see Docs/OnlinePlay.md.'}
$taskBuild=Get-Content -LiteralPath $taskRecord -Raw | ConvertFrom-Json
$taskExe=[IO.Path]::GetFullPath($taskBuild.executable)
$taskBuildRoot=(Join-Path $taskRoot 'Build')+[IO.Path]::DirectorySeparatorChar
if($taskBuild.result -ne 'Succeeded' -or -not $taskExe.StartsWith($taskBuildRoot,[StringComparison]::OrdinalIgnoreCase) -or -not(Test-Path -LiteralPath $taskExe)){throw 'No valid local online build.'}
for($taskIndex=0;$taskIndex -lt $Count;++$taskIndex){
    # The user is opening interactive game windows; ordinary launches never run QA or auto-quit.
    Start-Process -FilePath $taskExe -WorkingDirectory ([IO.Path]::GetDirectoryName($taskExe)) -ArgumentList @('--online','--online-connect',"--online-address=$ServerAddress","--online-port=$Port",'-screen-fullscreen','0','-screen-width','1024','-screen-height','720') -WindowStyle Normal
}
