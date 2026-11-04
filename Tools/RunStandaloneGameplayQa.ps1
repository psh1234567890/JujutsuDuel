param(
    [ValidateCount(1,3)][ValidateSet('1920x1080','1280x720','1024x768')]
    [string[]]$Resolutions=@('1920x1080','1280x720','1024x768'),
    [string]$BuildReport='Logs/Gameplay-20261027/latest-build.json',
    [string]$ReportDirectory=''
)
$ErrorActionPreference='Stop'
$taskRoot=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if($taskRoot -match 'OneDrive'){throw 'Use the local non-OneDrive project.'}
if(@($Resolutions | Select-Object -Unique).Count -ne $Resolutions.Count){throw 'Resolution requests must be unique.'}
$taskBuildReport=if([IO.Path]::IsPathRooted($BuildReport)){[IO.Path]::GetFullPath($BuildReport)}else{[IO.Path]::GetFullPath((Join-Path $taskRoot $BuildReport))}
if(-not $taskBuildReport.StartsWith($taskRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){
    throw 'Build report must stay inside this project.'
}
$taskBuild=Get-Content -LiteralPath $taskBuildReport -Raw | ConvertFrom-Json
if($taskBuild.result -ne 'Succeeded' -or $taskBuild.errors -ne 0 -or $taskBuild.buildSceneOrderChanged){
    throw 'An error-free successful gameplay build with unchanged scene order is required.'
}
if($taskBuild.scene -ne 'Assets/Scenes/GojoSpellHandsSparring.unity'){
    throw 'The report is not for the current practice scene.'
}
$taskBuildRecorded=(Get-Item -LiteralPath $taskBuildReport).LastWriteTimeUtc
$taskSourcePaths=& rg --files --hidden --no-ignore (Join-Path $taskRoot 'Assets')
if($LASTEXITCODE -ne 0){throw 'Could not inspect current source freshness.'}
$taskNewer=@($taskSourcePaths | Where-Object {[IO.Path]::GetExtension($_) -ne '.meta'} |
    ForEach-Object {Get-Item -LiteralPath $_} | Where-Object {$_.LastWriteTimeUtc -gt $taskBuildRecorded})
if($taskNewer.Count -gt 0){
    $taskExamples=($taskNewer | Select-Object -First 3 -ExpandProperty FullName) -join ', '
    throw ('Project assets are newer than the recorded build; rebuild before QA. '+$taskExamples)
}
$taskExe=(Resolve-Path -LiteralPath $taskBuild.output).Path
$taskBuildRoot=[IO.Path]::GetFullPath((Join-Path $taskRoot 'Build'))+[IO.Path]::DirectorySeparatorChar
if((-not $taskExe.StartsWith($taskBuildRoot,[StringComparison]::OrdinalIgnoreCase)) -or
    ([IO.Path]::GetFileName($taskExe) -ne 'JujutsuDuel.exe')){
    throw 'Refusing to execute anything outside the local JujutsuDuel Build folder.'
}
if(-not $ReportDirectory){
    $ReportDirectory=('Logs/GameplayLoop2-20261027/Matrix-'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss')+
        '-'+[Guid]::NewGuid().ToString('N').Substring(0,6))
}
$taskOutput=if([IO.Path]::IsPathRooted($ReportDirectory)){[IO.Path]::GetFullPath($ReportDirectory)}else{[IO.Path]::GetFullPath((Join-Path $taskRoot $ReportDirectory))}
$taskLogRoot=[IO.Path]::GetFullPath((Join-Path $taskRoot 'Logs'))+[IO.Path]::DirectorySeparatorChar
if(-not $taskOutput.StartsWith($taskLogRoot,[StringComparison]::OrdinalIgnoreCase)){
    throw 'QA output must stay inside the project Logs folder.'
}
if(Test-Path -LiteralPath $taskOutput){throw 'Use a fresh output folder; previous evidence will not be overwritten.'}
New-Item -ItemType Directory -Path $taskOutput | Out-Null
$taskSummary=@()
$taskProcess=$null
try {
    foreach($taskResolution in $Resolutions){
        $taskSize=$taskResolution.Split('x')
        $taskReport=Join-Path $taskOutput ($taskResolution+'.json')
        $taskLog=Join-Path $taskOutput ($taskResolution+'.log')
        $taskStarted=[DateTime]::UtcNow
        # Explicitly visible: hidden Windows players may not render or capture.
        # Quote file paths, including when a project parent contains spaces.
        $taskArguments=@('-screen-width',$taskSize[0],'-screen-height',$taskSize[1],'-screen-fullscreen','0',
            ('"--gameplay-qa-report='+$taskReport+'"'),'-logFile',('"'+$taskLog+'"'))
        $taskProcess=Start-Process -FilePath $taskExe -ArgumentList $taskArguments -WindowStyle Normal -PassThru
        Write-Output ('Started '+$taskResolution+'; pid='+$taskProcess.Id)
        $taskDeadline=[DateTime]::UtcNow.AddSeconds(110)
        while(-not $taskProcess.HasExited){
            $null=$taskProcess.WaitForExit(30000)
            if([DateTime]::UtcNow -ge $taskDeadline -and -not $taskProcess.HasExited){
                throw ('Owned QA player timed out: '+$taskResolution)
            }
        }
        $taskProcess.WaitForExit()
        $taskExitCode=$taskProcess.ExitCode
        if(-not(Test-Path -LiteralPath $taskReport) -or (Get-Item -LiteralPath $taskReport).LastWriteTimeUtc -lt $taskStarted){
            throw ('No fresh QA report: '+$taskResolution)
        }
        $taskResult=Get-Content -LiteralPath $taskReport -Raw | ConvertFrom-Json
        $taskFailures=@($taskResult.checks | Where-Object {-not $_.passed})
        $taskSummary += [pscustomobject]@{resolution=$taskResolution;completed=$taskResult.completed;
            passed=$taskResult.passed;checks=$taskResult.checks.Count;errors=$taskResult.errors;
            failed=$taskFailures.Count;exitCode=$taskExitCode;report=$taskReport;phases=$taskResult.phases}
        Write-Output ($taskResolution+': '+$taskResult.checks.Count+' checks; '+$taskFailures.Count+' failed')
        if($taskExitCode -ne 0 -or -not $taskResult.completed -or -not $taskResult.passed -or $taskFailures.Count -gt 0){
            Write-Output ($taskFailures | Select-Object -First 12 | ConvertTo-Json -Depth 4)
            throw ('QA failed: '+$taskResolution)
        }
        $taskProcess=$null
    }
}
finally {
    # Only the exact child test player started here; never close the Unity Editor.
    if($null -ne $taskProcess -and -not $taskProcess.HasExited){$taskProcess.Kill()}
    $taskSummary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskOutput 'summary.json') -Encoding utf8
}
Write-Output ('Evidence: '+$taskOutput)
