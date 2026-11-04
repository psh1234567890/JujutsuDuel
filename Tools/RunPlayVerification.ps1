param(
    [Parameter(Mandatory=$true)][string[]]$Suites,
    [string]$UnityCli='',
    [switch]$StageSafePlay,
    [string]$ReportDirectory=''
)
$ErrorActionPreference='Stop'
$taskRoot=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if(-not $UnityCli){$UnityCli=(Get-Command unity -CommandType Application -ErrorAction Stop).Source}
if($taskRoot -match 'OneDrive' -or -not(Test-Path -LiteralPath $UnityCli -PathType Leaf)){throw 'Invalid project or Unity CLI path.'}
Set-Location -LiteralPath $taskRoot
function Invoke-Editor {
    param([string[]]$Operation)
    $taskRaw=& $UnityCli command --project-path $taskRoot --caller plugin --skill unity-cli --format json --non-interactive @Operation
    $taskCode=$LASTEXITCODE
    $taskResult=($taskRaw -join "`n") | ConvertFrom-Json
    if($taskCode -ne 0 -or -not $taskResult.success -or $taskResult.data.result.success -eq $false){throw ($taskRaw -join "`n")}
    return $taskResult
}
function Wait-Editor {
    # Recent CLI versions fail fast on progress windows during a domain reload.
    # Retry only known loading states, never dismiss an interactive dialog.
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(45)
    do {
        $taskRaw=& $UnityCli status --until-ready --timeout 10 --project-path $taskRoot --format json --non-interactive
        if($LASTEXITCODE -eq 0){return}
        $taskState=($taskRaw -join "`n") | ConvertFrom-Json
        $taskError=$taskState.errors[0].code
        $taskTransient=$taskError -in @('STATUS_NO_INSTANCES','STATUS_NOT_READY','STATUS_ALL_UNREACHABLE','STATUS_PIPELINE_LOAD_PENDING')
        if($taskError -eq 'STATUS_BLOCKED_BY_DIALOG'){
            $taskDialogs=@($taskState.data.instances | ForEach-Object {$_.blockedBy.dialogs} | ForEach-Object {$_.title})
            $taskTransient=$taskDialogs.Count -gt 0 -and @($taskDialogs | Where-Object {$_ -notmatch '^(Reloading Domain|Running managed callbacks|Compiling|Importing|Hold on)'}).Count -eq 0
        }
        if(-not $taskTransient){throw ($taskRaw -join "`n")}
        Start-Sleep -Milliseconds 750
    } while([DateTime]::UtcNow -lt $taskDeadline)
    throw ($taskRaw -join "`n")
}
$taskSummary=@()
try {
    Wait-Editor
    $null=Invoke-Editor @('editor.playmode','set_run_in_background','--','--enable','true')
    foreach($taskSuite in $Suites){
        $taskFile=switch($taskSuite){'Combat'{'VerifyPunch.cs'} 'Energy'{'VerifyCursedEnergy.cs'} default{'Verify'+$taskSuite+'.cs'}}
        if(-not(Test-Path -LiteralPath (Join-Path $PSScriptRoot $taskFile))){throw ('Missing suite '+$taskSuite)}
        $null=Invoke-Editor @('editor.playmode','stop')
        Wait-Editor
        if($StageSafePlay){
            $null=Invoke-Editor @('editor','invoke_menu','--','--path','Tools/JujutsuDuel/Validation/Start safe verification Play')
        } else {
            $null=Invoke-Editor @('editor.playmode','start')
        }
        Wait-Editor
        $taskStarted=[DateTime]::UtcNow
        $null=Invoke-Editor @('script','eval_file','--','--file',('Tools/'+$taskFile))
        $taskRelative=switch($taskSuite){
            'DuelCamera' {'Logs/Gameplay-20261027/Camera/checks.json'}
            'SpellVisualFeedback' {'Logs/Gameplay-20261027/SpellFeedback/checks.json'}
            'HitReactionLifecycle' {'Logs/Gameplay-20261027/HitReaction/checks.json'}
            'GameplayRepeat' {'Logs/Gameplay-20261027/Repeat/checks.json'}
            default { 'Logs/'+$taskSuite+'-playtest.json' }
        }
        $taskPath=Join-Path $taskRoot $taskRelative
        $taskDeadline=[DateTime]::UtcNow.AddSeconds(120)
        while(-not((Test-Path -LiteralPath $taskPath) -and (Get-Item -LiteralPath $taskPath).LastWriteTimeUtc -ge $taskStarted)){
            if([DateTime]::UtcNow -ge $taskDeadline){throw ('Timed out: '+$taskSuite)}
            Start-Sleep -Milliseconds 500
        }
        $taskReport=Get-Content -LiteralPath $taskPath -Raw | ConvertFrom-Json
        if($ReportDirectory){
            $taskEvidence=Join-Path $taskRoot $ReportDirectory
            New-Item -ItemType Directory -Path $taskEvidence -Force | Out-Null
            Copy-Item -LiteralPath $taskPath -Destination (Join-Path $taskEvidence ($taskSuite+'.json'))
        }
        $taskChecks=if($null -ne $taskReport.checks){$taskReport.checks}else{$taskReport.results}
        if($null -eq $taskChecks -or @($taskChecks).Count -eq 0){throw ('Verification report contains no checks: '+$taskSuite)}
        $taskFailed=@($taskChecks | Where-Object {-not $_.passed})
        $taskSummary += [pscustomobject]@{name=$taskSuite;count=$taskChecks.Count;failed=$taskFailed.Count}
        Write-Output ($taskSuite+': '+$taskChecks.Count+' checks; '+$taskFailed.Count+' failed')
        if($taskFailed.Count -gt 0 -or $taskReport.completed -eq $false -or $taskReport.passed -eq $false){
            Write-Output ($taskFailed | ConvertTo-Json -Depth 8)
            throw ('Verification failed: '+$taskSuite)
        }
    }
    $taskSummary | ConvertTo-Json | Set-Content -LiteralPath 'Logs/Play-verification-summary.json' -Encoding utf8
}
finally {
    $null=Invoke-Editor @('editor.playmode','stop')
    Wait-Editor
    $null=Invoke-Editor @('editor.playmode','set_run_in_background','--','--enable','false')
}
