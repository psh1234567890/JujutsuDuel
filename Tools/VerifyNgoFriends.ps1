param(
    [ValidateRange(2,8)][int]$Players = 8,
    [ValidateRange(5,180)][int]$HoldSeconds = 15,
    [ValidateRange(1024,65535)][int]$Port = 27989,
    [string]$BuildRoot = "",
    [switch]$Combat,
    [switch]$SkipNinthTest
)
$ErrorActionPreference = 'Stop'
if($Combat -and $Players -ne 2){throw 'The combat smoke requires exactly two players.'}
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if([string]::IsNullOrWhiteSpace($BuildRoot)){
    $BuildRoot = Join-Path $repo 'Build\NgoPrototype'
}
$exe = Join-Path $BuildRoot 'JujutsuDuelNGO.exe'
if(-not(Test-Path -LiteralPath $exe -PathType Leaf)){
    throw "Missing NGO player executable: $exe"
}
if(Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue){
    throw "UDP test port is already in use: $Port"
}
$root = Join-Path $repo ('Logs\NgoSmoke\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
if(Test-Path -LiteralPath $root){throw "Test log folder collision: $root"}
New-Item -ItemType Directory -Path $root -Force | Out-Null
$procList = New-Object 'System.Collections.Generic.List[System.Diagnostics.Process]'

function Get-Events([string]$file,[string]$pattern){
    if(-not (Test-Path -LiteralPath $file)){return @()}
    return @(Select-String -LiteralPath $file -Pattern $pattern -ErrorAction SilentlyContinue | ForEach-Object { $_.Line })
}

function Start-Ngo([string]$mode,[int]$index){
    $log = Join-Path $root ($mode + '-' + $index + '.log')
    $args = @('-batchmode','-nographics','-logFile',$log)
    if($mode -eq 'host'){
        $args += @('--ngo-host',('--ngo-port=' + $Port))
    }else{
        $args += @('--ngo-client','--ngo-address=127.0.0.1',('--ngo-port=' + $Port))
    }
    if($Combat){
        $character = if($mode -eq 'host'){'sukuna'}else{'gojo'}
        $args += @('--ngo-combat-smoke',('--ngo-character=' + $character))
    }
    $proc = Start-Process -FilePath $exe -ArgumentList $args -PassThru -WindowStyle Hidden
    $procList.Add($proc)
    return $log
}

function Await-Pattern([string]$log,[string]$pattern,[int]$seconds){
    $end = (Get-Date).AddSeconds($seconds)
    while((Get-Date) -lt $end){
        $failures = @(Get-Events $log '\[NGO Combat\] FAIL')
        if($failures.Count -gt 0){throw "$($failures[0]) in $log"}
        if((Get-Events $log $pattern).Count -gt 0){return}
        Start-Sleep -Milliseconds 200
    }
    throw "Timeout waiting pattern $pattern in $log"
}

try{
    Write-Output ('NGO_SMOKE_BEGIN players=' + $Players + ' port=' + $Port)
    $hostLog = Start-Ngo 'host' 0
    Await-Pattern $hostLog '\[NGO LAN\] Host listening:' 20
    $clientLogs = @()
    for($slot=1;$slot -lt $Players;$slot++){
        $log = Start-Ngo 'client' $slot
        $clientLogs += $log
        Await-Pattern $log '\[NGO LAN\] CLIENT_READY id=' 20
    }
    if($Combat){
        foreach($file in @($hostLog) + $clientLogs){
            Await-Pattern $file '\[NGO Combat\] PASS complete' 30
            $problems = @(Get-Events $file 'duplicate GlobalObjectIdHash|Exception:|(?m)^.*Error:')
            if($problems.Count -gt 0){throw "Runtime error in $file : $($problems[0])"}
        }
        $rejoins = @(Get-Events $hostLog '\[NGO LAN\] JOIN id=\d+ slot=1 ')
        if($rejoins.Count -ne 2){throw 'The remote player did not reclaim slot 1 exactly once.'}
        Write-Output ('NGO_COMBAT_PASS players=2 rejoined_slot=1 log_dir=' + $root)
        return
    }
    $end = (Get-Date).AddSeconds(20)
    while((Get-Date) -lt $end){
        $joined = @(Get-Events $hostLog '\[NGO LAN\] JOIN id=')
        if($joined.Count -ge $Players){break}
        Start-Sleep -Milliseconds 200
    }
    if($joined.Count -ne $Players){
        throw "Server joined $($joined.Count) but expected $Players"
    }
    Write-Output ('JOINED_OK=' + $joined.Count)

    if($Players -eq 8 -and -not $SkipNinthTest){
        $ninthLog = Start-Ngo 'rejected' 8
        Await-Pattern $hostLog '\[NGO LAN\] REJECT_FULL id=' 20
        if((Get-Events $hostLog '\[NGO LAN\] JOIN id=8 ').Count -ne 0){
            throw 'Ninth client unexpectedly joined'
        }
        Write-Output 'NINTH_REJECTED_OK'
    }

    Start-Sleep -Seconds $HoldSeconds
    $joins = @(Get-Events $hostLog '\[NGO LAN\] JOIN id=')
    $unexpectedLeaves = @(Get-Events $hostLog ('\[NGO LAN\] LEAVE id=[0-' + ($Players-1) + '](\D|$)'))
    if($joins.Count -ne $Players -or $unexpectedLeaves.Count -gt 0){
        throw "After soak, joined=$($joins.Count), unexpected-leaves=$($unexpectedLeaves.Count)"
    }

    foreach($log in $clientLogs){
        $ready = @(Get-Events $log '\[NGO LAN\] CLIENT_READY')
        $spawned = @(Get-Events $log '\[NGO LAN\] PLAYER_SPAWN id=')
        if($ready.Count -ne 1 -or $spawned.Count -ne $Players){
            throw "Client replication incorrect: $log ready=$($ready.Count) spawned=$($spawned.Count)"
        }
    }
    $candidateLogs = @($hostLog) + $clientLogs
    foreach($file in $candidateLogs){
        $problems = @(Get-Events $file 'duplicate GlobalObjectIdHash|Exception:|(?m)^.*Error:')
        if($problems.Count -gt 0){
            throw "Runtime error in $file : $($problems[0])"
        }
    }

    $processes = @($procList | Where-Object {$null -ne (Get-Process -Id $_.Id -ErrorAction SilentlyContinue)})
    $rss = 0L
    foreach($pr in $processes){
        $running = Get-Process -Id $pr.Id -ErrorAction SilentlyContinue
        if($running){$rss += $running.WorkingSet64}
    }
    Write-Output ('NGO_SMOKE_PASS players=' + $Players +
        ' replicated=' + $clientLogs.Count +
        ' sum_memory_mib=' + [math]::Round($rss / 1MB) +
        ' log_dir=' + $root)
}finally{
    foreach($pr in $procList){
        $actual = Get-CimInstance Win32_Process -Filter ('ProcessId=' + $pr.Id) -ErrorAction SilentlyContinue
        if($null -ne $actual -and $actual.Name -eq 'JujutsuDuelNGO.exe' -and
            $actual.ExecutablePath -eq $exe){
            Stop-Process -Id $pr.Id -Force -ErrorAction SilentlyContinue
        }
    }
    Write-Output 'NGO_SMOKE_TEST_PROCESSES_CLEANED'
}
