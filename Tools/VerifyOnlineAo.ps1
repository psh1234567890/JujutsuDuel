param([ValidateRange(1024,65535)][int]$Port=27896)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskRecord=Get-Content -LiteralPath (Join-Path $taskRoot 'Logs/OnlinePhase12/build.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskRecord.result -ne 'Succeeded' -or $taskRecord.errors -ne 0){throw 'Build the current Windows online client first.'}
$taskRecordedExe=[IO.Path]::GetFullPath($taskRecord.executable)
$taskExe=Join-Path $taskRoot (Join-Path (Join-Path 'Build' ([IO.Path]::GetFileName([IO.Path]::GetDirectoryName($taskRecordedExe)))) ([IO.Path]::GetFileName($taskRecordedExe)))
if(-not (Test-Path -LiteralPath $taskExe -PathType Leaf)){throw "The recorded Unity client executable is missing. Build the current client."}
if((Get-Item -LiteralPath $taskExe).LastWriteTimeUtc -lt (Get-Item -LiteralPath (Join-Path $taskRoot "Assets/Scripts/Online/OnlineAoProbe.cs")).LastWriteTimeUtc){throw "Unity client predates the Ao probe. Rebuild with OnlineDuelSetup.Build."}
if(-not $taskExe.StartsWith((Join-Path $taskRoot 'Build')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Client executable must be in this project Build folder.'}
$taskFolder=Join-Path $taskRoot ('Logs/OnlinePhase6Ao/Run-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss'))
if(Test-Path -LiteralPath $taskFolder){throw 'Use a fresh evidence folder.'}
New-Item -ItemType Directory -Path $taskFolder -Force | Out-Null
$taskServer=$null;$taskPlayers=@()
try {
    $taskServer=Start-Process -FilePath (Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe') -ArgumentList @('--bind','127.0.0.1','--port',$Port,'--seconds','27','--trace',('"'+(Join-Path $taskFolder 'server.csv')+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $taskFolder 'server.log') -RedirectStandardError (Join-Path $taskFolder 'server-errors.log')
    Start-Sleep -Milliseconds 300
    for($taskIndex=1;$taskIndex -le 2;++$taskIndex){
        $taskArgs=@('--online','--online-connect',"--online-port=$Port",('"--online-ao-probe='+(Join-Path $taskFolder "p$taskIndex.json")+'"'),('"--online-trace='+(Join-Path $taskFolder "p$taskIndex.csv")+'"'),'-screen-fullscreen','0','-screen-width','960','-screen-height','600','-logFile',('"'+(Join-Path $taskFolder "p$taskIndex.log")+'"'))
        $taskPlayers+=Start-Process -FilePath $taskExe -WorkingDirectory ([IO.Path]::GetDirectoryName($taskExe)) -ArgumentList $taskArgs -WindowStyle Hidden -PassThru
        Start-Sleep -Milliseconds 500
    }
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(38)
    while(@($taskPlayers | Where-Object {-not $_.HasExited}).Count -gt 0){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned online Ao clients timed out.'}
        Start-Sleep -Milliseconds 250
    }
    $taskIds=@()
    foreach($taskIndex in 1,2){
        $taskPlayer=$taskPlayers[$taskIndex-1]
        $taskPlayer.WaitForExit()
        $taskResult=Get-Content -LiteralPath (Join-Path $taskFolder "p$taskIndex.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        if($taskPlayer.ExitCode -ne 0 -or -not $taskResult.completed -or -not $taskResult.passed){throw "Player $taskIndex Ao checks failed; inspect $taskFolder."}
        $taskIds+=$taskResult.playerId
        $taskResult | ConvertTo-Json
    }
    if((@($taskIds | Sort-Object) -join ',') -ne '1,2'){throw 'Both player IDs were not observed.'}
    while(-not $taskServer.HasExited){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned server timed out.'}
        Start-Sleep -Milliseconds 250
    }
    $taskServer.WaitForExit()
    $taskServer.Refresh()
    if($null -ne $taskServer.ExitCode -and $taskServer.ExitCode -ne 0){throw ("Online server exited with code " + $taskServer.ExitCode)}
    if(-not (Select-String -LiteralPath (Join-Path $taskFolder 'server.log') -Pattern '^STOPPED$' -Quiet)){throw 'Online server did not stop cleanly.'}
    if((Get-Item -LiteralPath (Join-Path $taskFolder 'server-errors.log')).Length -ne 0){throw 'Online server reported errors.'}
    & (Join-Path $PSScriptRoot 'CheckOnlineTraces.ps1') -ServerTrace (Join-Path $taskFolder 'server.csv') -ClientOneTrace (Join-Path $taskFolder 'p1.csv') -ClientTwoTrace (Join-Path $taskFolder 'p2.csv') -Output (Join-Path $taskFolder 'same-tick.json') -MinimumStates 50
    Write-Output "Evidence: $taskFolder"
} finally {
    foreach($taskPlayer in $taskPlayers){if(-not $taskPlayer.HasExited){Stop-Process -Id $taskPlayer.Id}}
    if($taskServer -and -not $taskServer.HasExited){Stop-Process -Id $taskServer.Id}
}
