param([Parameter(Mandatory)][string]$ServerTrace,[Parameter(Mandatory)][string]$ClientOneTrace,[Parameter(Mandatory)][string]$ClientTwoTrace,[Parameter(Mandatory)][string]$Output,[ValidateRange(1,100000)][int]$MinimumStates=101)
$ErrorActionPreference='Stop'
function Read-States([string]$Path) {
    $taskRows=@{}
    foreach($taskRow in (Import-Csv -LiteralPath $Path)) { $taskRows["$($taskRow.tick):$($taskRow.id)"]=$taskRow }
    return $taskRows
}
$taskServer=Read-States $ServerTrace
$taskOne=Read-States $ClientOneTrace
$taskTwo=Read-States $ClientTwoTrace
$taskSame=0;$taskMaxError=0.0;$taskFailures=@()
foreach($taskKey in $taskOne.Keys) {
    if(-not $taskTwo.ContainsKey($taskKey) -or -not $taskServer.ContainsKey($taskKey)) { continue }
    $taskSame++
    $taskFields=@('lastInput','x','z','yaw')
    if($taskServer[$taskKey].PSObject.Properties['y']) {
        if(-not $taskOne[$taskKey].PSObject.Properties['y'] -or -not $taskTwo[$taskKey].PSObject.Properties['y']) {
            $taskFailures+="$taskKey / missing y"
            continue
        }
        $taskFields+='y'
    }
    foreach($taskOptional in @('health','energy','defense','punchSerial','cleaveSerial','cleaveHitSerial')) {
        if($taskServer[$taskKey].PSObject.Properties[$taskOptional]) {
            if(-not $taskOne[$taskKey].PSObject.Properties[$taskOptional] -or -not $taskTwo[$taskKey].PSObject.Properties[$taskOptional]) {
                $taskFailures+="$taskKey / missing $taskOptional"
                continue
            }
            $taskFields+=$taskOptional
        }
    }
    foreach($taskField in $taskFields) {
        $taskA=[double]::Parse($taskOne[$taskKey].$taskField,[Globalization.CultureInfo]::InvariantCulture)
        $taskB=[double]::Parse($taskTwo[$taskKey].$taskField,[Globalization.CultureInfo]::InvariantCulture)
        $taskS=[double]::Parse($taskServer[$taskKey].$taskField,[Globalization.CultureInfo]::InvariantCulture)
        $taskError=[Math]::Max([Math]::Abs($taskA-$taskB),[Math]::Abs($taskA-$taskS))
        $taskMaxError=[Math]::Max($taskMaxError,$taskError)
        if($taskError -gt .001) { $taskFailures+="$taskKey / $taskField" }
    }
}
$taskResult=[ordered]@{passed=($taskSame -ge $MinimumStates -and $taskFailures.Count -eq 0);sameTickActorStates=$taskSame;maxDifference=$taskMaxError;failed=$taskFailures.Count;note='Only identical server tick AND player ID are compared. These are snapshot agreement checks, not input-to-screen latency measurements.'}
$taskResult | ConvertTo-Json | Set-Content -LiteralPath $Output -Encoding utf8
$taskResult | ConvertTo-Json
if(-not $taskResult.passed){throw 'Same-tick snapshot verification failed.'}
