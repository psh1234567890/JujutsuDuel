param([ValidateRange(1024,65535)][int]$Port=27894,[switch]$Hidden,[string]$ServerExe)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskRecord=Get-Content -LiteralPath (Join-Path $taskRoot 'Logs/OnlinePhase12/build.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskRecord.result -ne 'Succeeded' -or $taskRecord.errors -ne 0){throw 'Build the current Windows online client first.'}
$taskExe=[IO.Path]::GetFullPath($taskRecord.executable)
if(-not $taskExe.StartsWith((Join-Path $taskRoot 'Build')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){
    throw 'Client executable must be in this project Build folder.'
}
if([string]::IsNullOrWhiteSpace($ServerExe)){$ServerExe=Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe'}
$taskServerExe=[IO.Path]::GetFullPath($ServerExe)
if(-not(Test-Path -LiteralPath $taskServerExe -PathType Leaf)){throw 'Selected online server executable is missing.'}
$taskFolder=Join-Path $taskRoot ('Logs/OnlinePhase4/Run-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss'))
if(Test-Path -LiteralPath $taskFolder){throw 'Use a fresh evidence folder.'}
New-Item -ItemType Directory -Path $taskFolder -Force | Out-Null
$taskServer=$null;$taskPlayers=@()
try {
    $taskServer=Start-Process -FilePath $taskServerExe -ArgumentList @('--bind','127.0.0.1','--port',$Port,'--seconds','25','--trace',('"'+(Join-Path $taskFolder 'server.csv')+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $taskFolder 'server.log') -RedirectStandardError (Join-Path $taskFolder 'server-errors.log')
    Start-Sleep -Milliseconds 300
    for($taskIndex=1;$taskIndex -le 2;++$taskIndex){
        $taskArgs=@('--online','--online-connect',"--online-port=$Port",('"--online-combat-probe='+(Join-Path $taskFolder "p$taskIndex.json")+'"'),('"--online-trace='+(Join-Path $taskFolder "p$taskIndex.csv")+'"'),'-screen-fullscreen','0','-screen-width','960','-screen-height','600','-logFile',('"'+(Join-Path $taskFolder "p$taskIndex.log")+'"'))
        $taskPlayers+=Start-Process -FilePath $taskExe -WorkingDirectory ([IO.Path]::GetDirectoryName($taskExe)) -ArgumentList $taskArgs -WindowStyle $(if($Hidden){'Hidden'}else{'Normal'}) -PassThru
        Start-Sleep -Milliseconds 500
    }
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(40)
    while(@($taskPlayers | Where-Object {-not $_.HasExited}).Count -gt 0){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned online combat clients timed out.'}
        Start-Sleep -Milliseconds 250
    }
    foreach($taskPlayer in $taskPlayers){
        $taskPlayer.WaitForExit()
        if($taskPlayer.ExitCode -ne 0){throw 'Online combat probe failed; inspect p1/p2 JSON and logs.'}
    }
    $taskIds=@()
    foreach($taskIndex in 1,2){
        $taskResult=Get-Content -LiteralPath (Join-Path $taskFolder "p$taskIndex.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        if(-not $taskResult.completed -or -not $taskResult.passed){throw "Player $taskIndex combat checks failed."}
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
    if($null -ne $taskServer.ExitCode -and $taskServer.ExitCode -ne 0){throw 'Online server exited with a nonzero code.'}
    if(-not (Select-String -LiteralPath (Join-Path $taskFolder 'server.log') -Pattern '^STOPPED$' -Quiet)){throw 'Online server did not stop cleanly.'}
    if((Get-Item -LiteralPath (Join-Path $taskFolder 'server-errors.log')).Length -ne 0){throw 'Online server reported errors.'}
    & (Join-Path $PSScriptRoot 'CheckOnlineTraces.ps1') -ServerTrace (Join-Path $taskFolder 'server.csv') -ClientOneTrace (Join-Path $taskFolder 'p1.csv') -ClientTwoTrace (Join-Path $taskFolder 'p2.csv') -Output (Join-Path $taskFolder 'same-tick.json')
    Write-Output "Evidence: $taskFolder"
} finally {
    foreach($taskPlayer in $taskPlayers){if(-not $taskPlayer.HasExited){Stop-Process -Id $taskPlayer.Id}}
    if($taskServer -and -not $taskServer.HasExited){Stop-Process -Id $taskServer.Id}
}
