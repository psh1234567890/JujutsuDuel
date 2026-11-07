param([ValidateRange(1024,65535)][int]$Port=27896,[string]$ServerExe,[switch]$CaptureVisual)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskRecord=Get-Content -LiteralPath (Join-Path $taskRoot 'Logs/OnlinePhase12/build.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskRecord.result -ne 'Succeeded' -or $taskRecord.errors -ne 0){throw 'Build the current Windows online client first.'}
$taskRecordedExe=[IO.Path]::GetFullPath($taskRecord.executable)
$taskExe=Join-Path $taskRoot (Join-Path (Join-Path 'Build' ([IO.Path]::GetFileName([IO.Path]::GetDirectoryName($taskRecordedExe)))) ([IO.Path]::GetFileName($taskRecordedExe)))
if(-not $taskExe.StartsWith((Join-Path $taskRoot 'Build')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Client executable must be in this project Build folder.'}
if(-not (Test-Path -LiteralPath $taskExe -PathType Leaf)){throw 'The recorded Unity executable is missing. Build the v8 client.'}
$taskSources=@('Assets/Scripts/Online/OnlineAoProbe.cs','Assets/Scripts/Online/OnlineAoVisual.cs','Assets/Scripts/Online/OnlineDuelClient.cs','Assets/Scripts/Online/OnlineProtocol.cs')
foreach($taskSource in $taskSources){
    if((Get-Item -LiteralPath $taskExe).LastWriteTimeUtc -lt (Get-Item -LiteralPath (Join-Path $taskRoot $taskSource)).LastWriteTimeUtc){
        throw "Unity client predates $taskSource. Rebuild with OnlineDuelSetup.Build."
    }
}
if([string]::IsNullOrWhiteSpace($ServerExe)){$ServerExe=Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe'}
$taskServerExe=[IO.Path]::GetFullPath($ServerExe)
if(-not (Test-Path -LiteralPath $taskServerExe -PathType Leaf)){throw 'The selected v8 server executable is missing.'}
foreach($taskSource in @('Server/src/protocol.h','Server/src/server.cpp')){
    if((Get-Item -LiteralPath $taskServerExe).LastWriteTimeUtc -lt (Get-Item -LiteralPath (Join-Path $taskRoot $taskSource)).LastWriteTimeUtc){
        throw "Server executable predates $taskSource. Rebuild the server after closing the live LAN process."
    }
}
$taskFolder=Join-Path $taskRoot ('Logs/OnlinePhase8AoRange/Run-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss'))
if(Test-Path -LiteralPath $taskFolder){throw 'Use a fresh evidence folder.'}
New-Item -ItemType Directory -Path $taskFolder -Force | Out-Null
$taskServer=$null;$taskPlayers=@()
try {
    # 55-second server lifetime permits a full 20-second initial handshake window and
    # both Ao fields (each 3 seconds) to be seen by each client before either exits.
    $taskServer=Start-Process -FilePath $taskServerExe -ArgumentList @('--bind','127.0.0.1','--port',$Port,'--seconds','55','--trace',('"'+(Join-Path $taskFolder 'server.csv')+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $taskFolder 'server.log') -RedirectStandardError (Join-Path $taskFolder 'server-errors.log')
    Start-Sleep -Milliseconds 350
    for($taskIndex=1;$taskIndex -le 2;++$taskIndex){
        $taskArgs=@('--online','--online-connect',"--online-port=$Port",('"--online-ao-probe='+(Join-Path $taskFolder "p$taskIndex.json")+'"'),('"--online-trace='+(Join-Path $taskFolder "p$taskIndex.csv")+'"'),'-screen-fullscreen','0','-screen-width','960','-screen-height','600','-logFile',('"'+(Join-Path $taskFolder "p$taskIndex.log")+'"'))
        if($CaptureVisual){$taskArgs+=('"--online-ao-capture='+(Join-Path $taskFolder "p$taskIndex.png")+'"')}
        $taskPlayerWindow=if($CaptureVisual){'Normal'}else{'Hidden'}
        $taskPlayers+=Start-Process -FilePath $taskExe -WorkingDirectory ([IO.Path]::GetDirectoryName($taskExe)) -ArgumentList $taskArgs -WindowStyle $taskPlayerWindow -PassThru
        Start-Sleep -Milliseconds 500
    }
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(90)
    $taskSetupDeadline=[DateTime]::UtcNow.AddSeconds(20)
    while([DateTime]::UtcNow -lt $taskSetupDeadline){
        if($taskServer.HasExited){throw 'Ao server terminated during the initial setup window.'}
        if(@($taskPlayers | Where-Object {$_.HasExited}).Count -gt 0){throw 'Ao client exited before the setup window elapsed.'}
        Start-Sleep -Milliseconds 300
    }
    while(@($taskPlayers | Where-Object {-not $_.HasExited}).Count -gt 0){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned online Ao clients timed out.'}
        Start-Sleep -Milliseconds 250
    }
    $taskIds=@();$taskReports=@()
    foreach($taskIndex in 1,2){
        $taskPlayer=$taskPlayers[$taskIndex-1]
        $taskPlayer.WaitForExit();$taskPlayer.Refresh()
        $taskPath=Join-Path $taskFolder "p$taskIndex.json"
        if(-not (Test-Path -LiteralPath $taskPath -PathType Leaf)){throw "Player $taskIndex did not write its Ao report."}
        $taskResult=Get-Content -LiteralPath $taskPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $taskExitCode=$taskPlayer.ExitCode
        if($null -ne $taskExitCode -and $taskExitCode -ne 0){throw "Player $taskIndex exited with code $taskExitCode; inspect $taskFolder."}
        if(-not $taskResult.completed -or -not $taskResult.passed){throw "Player $taskIndex Ao lifecycle failed; inspect $taskFolder."}
        if(-not ($taskResult.heldOne -and $taskResult.flyingOne -and $taskResult.fieldOne -and $taskResult.expiredOne -and
                  $taskResult.heldTwo -and $taskResult.flyingTwo -and $taskResult.fieldTwo -and $taskResult.expiredTwo -and
                  $taskResult.firstHit -and $taskResult.secondHit -and $taskResult.pullObserved -and
                  $taskResult.amplificationDidNotBlock -and $taskResult.heldOrbVisual -and
                  $taskResult.flightOrbVisual -and $taskResult.fieldRingVisual -and $taskResult.noBlueSlash -and
                  $taskResult.rangePlusThree -and $taskResult.rangeMinusTwo -and
                  $taskResult.firstLaunchRange14 -and $taskResult.secondHeldRange14 -and
                  $taskResult.secondLaunchRange14 -and $taskResult.sukunaRangeZero)){
            throw "Player $taskIndex missed a required v8 Ao range/phase, combat result, or sphere visual."
        }
        $taskIds+=$taskResult.playerId
        $taskReports+=$taskResult
        $taskResult | ConvertTo-Json -Depth 5
    }
    if((@($taskIds | Sort-Object) -join ',') -ne '1,2'){throw 'Both distinct player IDs were not observed.'}
    if($taskReports[0].maxAoSerial -ne 2 -or $taskReports[1].maxAoHitSerial -ne 2){throw 'Both Ao hits were not observed on both players.'}
    while(-not $taskServer.HasExited){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned server timed out.'}
        Start-Sleep -Milliseconds 250
    }
    $taskServer.WaitForExit();$taskServer.Refresh()
    if($null -ne $taskServer.ExitCode -and $taskServer.ExitCode -ne 0){throw ("Online server exited with code " + $taskServer.ExitCode)}
    if(-not (Select-String -LiteralPath (Join-Path $taskFolder 'server.log') -Pattern '^STOPPED$' -Quiet)){throw 'Online server did not stop cleanly.'}
    if((Get-Item -LiteralPath (Join-Path $taskFolder 'server-errors.log')).Length -ne 0){throw 'Online server reported errors.'}
    & (Join-Path $PSScriptRoot 'CheckOnlineTraces.ps1') -ServerTrace (Join-Path $taskFolder 'server.csv') -ClientOneTrace (Join-Path $taskFolder 'p1.csv') -ClientTwoTrace (Join-Path $taskFolder 'p2.csv') -Output (Join-Path $taskFolder 'same-tick.json') -MinimumStates 50
    if($LASTEXITCODE -is [int] -and $LASTEXITCODE -ne 0){throw "Ao trace comparison failed with exit code $LASTEXITCODE."}
    Write-Output "Evidence: $taskFolder"
} finally {
    foreach($taskPlayer in $taskPlayers){if($taskPlayer -and -not $taskPlayer.HasExited){Stop-Process -Id $taskPlayer.Id}}
    if($taskServer -and -not $taskServer.HasExited){Stop-Process -Id $taskServer.Id}
}
