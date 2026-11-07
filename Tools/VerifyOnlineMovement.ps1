param([ValidateRange(1024,65535)][int]$Port=27889,
      [string]$ServerAddress='127.0.0.1',
      [ValidateSet(0,100,200)][int]$LatencyMs=0,
      [switch]$Raw,
      [switch]$VerifyLatency,
      [switch]$VerifyAir,
      [switch]$Hidden,
      [string]$ServerExe)
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskRecord=Get-Content -LiteralPath (Join-Path $taskRoot 'Logs/OnlinePhase12/build.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskRecord.result -ne 'Succeeded' -or $taskRecord.errors -ne 0){throw 'A successful current client build is required.'}
$taskExe=[IO.Path]::GetFullPath($taskRecord.executable)
if(-not $taskExe.StartsWith((Join-Path $taskRoot 'Build')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Client executable must be in this project Build folder.'}
$taskEvidenceGroup=if($VerifyAir){'OnlinePhase5Air'}elseif($VerifyLatency){'OnlinePhase3'}else{'OnlinePhase12'}
if([string]::IsNullOrWhiteSpace($ServerExe)){$ServerExe=Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe'}
$taskServerExe=[IO.Path]::GetFullPath($ServerExe)
if(-not(Test-Path -LiteralPath $taskServerExe -PathType Leaf)){throw 'Selected online server executable is missing.'}
$taskFolder=Join-Path $taskRoot ("Logs/$taskEvidenceGroup/Run-"+[DateTime]::Now.ToString('yyyyMMdd-HHmmss'))
if(Test-Path -LiteralPath $taskFolder){throw 'Use a fresh evidence folder.'}
New-Item -ItemType Directory -Path $taskFolder -Force | Out-Null
$taskServer=$null;$taskPlayers=@()
try {
    $taskServer=Start-Process -FilePath $taskServerExe -ArgumentList @('--bind',$ServerAddress,'--port',$Port,'--seconds','40','--trace',('"'+(Join-Path $taskFolder 'server.csv')+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $taskFolder 'server.log') -RedirectStandardError (Join-Path $taskFolder 'server-errors.log')
    Start-Sleep -Milliseconds 300
    for($taskIndex=1;$taskIndex -le 2;++$taskIndex){
        $taskArgs=@('--online','--online-connect',"--online-address=$ServerAddress","--online-port=$Port",('"--online-probe='+(Join-Path $taskFolder "p$taskIndex.json")+'"'),('"--online-trace='+(Join-Path $taskFolder "p$taskIndex.csv")+'"'),'-screen-fullscreen','0','-screen-width','960','-screen-height','600','-logFile',('"'+(Join-Path $taskFolder "p$taskIndex.log")+'"'))
        if(-not $Hidden){$taskArgs+=('"--online-capture='+(Join-Path $taskFolder "p$taskIndex.png")+'"')}
        if($VerifyLatency){$taskArgs+=@('--online-verify-latency',"--online-latency=$LatencyMs")}
        if($VerifyAir){$taskArgs+='--online-verify-air'}
        if($Raw){$taskArgs+=@('--online-no-interpolation','--online-no-prediction')}
        $taskWindowStyle=if($Hidden){'Hidden'}else{'Normal'}
        $taskPlayers+=Start-Process -FilePath $taskExe -WorkingDirectory ([IO.Path]::GetDirectoryName($taskExe)) -ArgumentList $taskArgs -WindowStyle $taskWindowStyle -PassThru
        Start-Sleep -Milliseconds 500
    }
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(60)
    while(@($taskPlayers | Where-Object {-not $_.HasExited}).Count -gt 0){
        if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned online test clients timed out.'}
        Start-Sleep -Milliseconds 250
    }
    foreach($taskPlayer in $taskPlayers){$taskPlayer.WaitForExit();if($taskPlayer.ExitCode -ne 0){throw 'An online client check failed; inspect p1/p2 JSON and logs.'}}
    foreach($taskIndex in 1,2){
        $taskResult=Get-Content -LiteralPath (Join-Path $taskFolder "p$taskIndex.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        if(-not $taskResult.completed -or -not $taskResult.passed){throw "Player $taskIndex checks failed."}
        $taskResult | ConvertTo-Json
    }
    # Let the owned bounded server exit normally so its trace is fully flushed.
    while(-not $taskServer.HasExited){if([DateTime]::UtcNow -gt $taskDeadline){throw 'Owned server timed out.'};Start-Sleep -Milliseconds 250}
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
