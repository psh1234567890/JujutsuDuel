param(
    [switch]$SkipBuild,
    [switch]$SkipTests,
    [switch]$NoUpload,
    [string]$LaptopServer='172.30.1.54'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskUnity = 'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe'
$taskRepo = 'psh1234567890/JujutsuDuel'
$taskParsedIp = $null
if(-not [Net.IPAddress]::TryParse($LaptopServer,[ref]$taskParsedIp) -or
   $taskParsedIp.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork){
    throw 'LaptopServer must be a private IPv4 address.'
}
$taskOctets=$taskParsedIp.GetAddressBytes()
if(-not ($taskOctets[0] -eq 10 -or
    ($taskOctets[0] -eq 172 -and $taskOctets[1] -ge 16 -and $taskOctets[1] -le 31) -or
    ($taskOctets[0] -eq 192 -and $taskOctets[1] -eq 168))){
    throw 'LaptopServer must be RFC1918 private IPv4; public or wildcard bind is not allowed.'
}

function Invoke-Checked([string]$Program, [string[]]$Arguments, [string]$Description) {
    # String-array splatting to a PowerShell script does not reinterpret
    # '-VerifyAir' as a named switch. Invoke scripts through PowerShell.exe
    # so that the child process parses the intended named arguments.
    if($Program.EndsWith('.ps1',[StringComparison]::OrdinalIgnoreCase)){
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $Program @Arguments
    } else {
        & $Program @Arguments
    }
    if ($LASTEXITCODE -ne 0) { throw "$Description failed (exit $LASTEXITCODE)." }
}

function Get-RequiredFile([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Required file missing: $Path" }
    return [IO.Path]::GetFullPath($Path)
}

function Assert-Inside([string]$Child, [string]$Parent) {
    $taskRelativeRoot = [IO.Path]::GetFullPath($Parent).TrimEnd('\') + '\'
    if (-not ([IO.Path]::GetFullPath($Child)).StartsWith($taskRelativeRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path outside allowed directory: $Child"
    }
}

function Assert-NoActiveBuildProcesses {
    $taskActive = @(Get-Process -Name 'JujutsuServer','JujutsuDuel','Unity' -ErrorAction SilentlyContinue)
    if ($taskActive.Count -gt 0) {
        $taskDetails = ($taskActive | ForEach-Object { '{0} (PID {1})' -f $_.ProcessName,$_.Id }) -join ', '
        throw "Build blocked: close running server, game clients, and Unity editors first: $taskDetails"
    }
}

Push-Location -LiteralPath $taskRoot
try {
    $taskServerSource = Get-Content -LiteralPath (Join-Path $taskRoot 'Server/src/protocol.h') -Raw -Encoding UTF8
    $taskClientSource = Get-Content -LiteralPath (Join-Path $taskRoot 'Assets/Scripts/Online/OnlineProtocol.cs') -Raw -Encoding UTF8
    $taskServerMatch = [regex]::Match($taskServerSource, '(?m)^constexpr\s+uint16_t\s+Version\s*=\s*(\d+)\s*;')
    $taskClientMatch = [regex]::Match($taskClientSource, '(?m)^\s*internal\s+const\s+ushort\s+Version\s*=\s*(\d+)\s*;')
    if (-not $taskServerMatch.Success -or -not $taskClientMatch.Success) { throw 'Cannot parse online protocol version from both sources.' }
    $taskProtocol = [int]$taskServerMatch.Groups[1].Value
    if ($taskProtocol -ne [int]$taskClientMatch.Groups[1].Value) { throw 'Server/client protocol versions differ.' }
    if ($taskProtocol -lt 1) { throw 'Invalid protocol version.' }

    $taskCommit = (& git rev-parse --verify HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $taskCommit -notmatch '^[a-f0-9]{40}$') { throw 'Cannot identify Git HEAD.' }
    $taskTag = 'lan-v{0}-{1}' -f $taskProtocol, $taskCommit.Substring(0,7)
    $taskChanges = @(& git status --porcelain=v1 -uno)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect Git working tree.' }
    $taskAllowedChanges = @('ProjectSettings/GraphicsSettings.asset', 'ProjectSettings/Packages/com.unity.pipeline/EditorPipelineConfig.json', 'ProjectSettings/ShaderGraphSettings.asset', 'ProjectSettings/URPProjectSettings.asset')
    foreach ($taskChange in $taskChanges) {
        if ([string]::IsNullOrWhiteSpace($taskChange)) { continue }
        $taskChangedPath = $taskChange.Substring(3).Replace('"','')
        if ($taskAllowedChanges -cnotcontains $taskChangedPath) { throw "Tracked source changes must be committed first: $taskChangedPath" }
    }
    # Ignore unrelated pre-existing untracked Unity assets; reject untracked online/build sources.
    $taskUntracked = @(& git ls-files --others --exclude-standard)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect untracked files.' }
    foreach ($taskPath in $taskUntracked) {
        if ($taskPath -match '^(Server/|Assets/Scripts/Online/|Assets/Editor/Online|Assets/Plugins/x86_64/|Tools/(BuildOnlineServer|SyncOnlineRules|VerifyOnline|PublishOnlineLan))' -and $taskPath -ne 'Tools/PublishOnlineLan.ps1') {
            throw "Untracked online source must be reviewed and committed: $taskPath"
        }
    }

    if (-not $NoUpload) {
        Invoke-Checked 'gh' @('auth','status') 'GitHub authentication'
        $taskRemote = @(& git ls-remote origin refs/heads/main)
        if ($LASTEXITCODE -ne 0 -or $taskRemote.Count -ne 1) { throw 'Cannot verify origin/main on GitHub.' }
        $taskRemoteHead = ($taskRemote[0] -split '\s+')[0]
        if ($taskRemoteHead -ne $taskCommit) { throw 'HEAD must already be pushed to origin/main.' }
        $taskRepoName = (& gh repo view $taskRepo --json nameWithOwner --jq '.nameWithOwner').Trim()
        if ($LASTEXITCODE -ne 0 -or $taskRepoName -ne $taskRepo) { throw 'Unexpected GitHub repository.' }
        $taskVisibility = (& gh repo view $taskRepo --json visibility --jq '.visibility').Trim()
        if ($LASTEXITCODE -ne 0 -or $taskVisibility -ne 'PRIVATE') { throw 'Release is allowed only for the expected private repository.' }
        $taskReleaseList = & gh release list --repo $taskRepo --limit 100 --json tagName
        if($LASTEXITCODE -ne 0){throw 'Cannot inspect existing releases.'}
        $taskReleaseTags = ConvertFrom-Json -InputObject ([string]($taskReleaseList -join [Environment]::NewLine))
        foreach($taskExistingRelease in @($taskReleaseTags)){
            if($null -ne $taskExistingRelease -and $taskExistingRelease.PSObject.Properties['tagName'] -and
               [string]$taskExistingRelease.tagName -eq $taskTag){
                throw "Release already exists: $taskTag"
            }
        }
    }

    if ($SkipBuild) {
        Write-Warning 'SKIP BUILD: existing server/client binaries are reused. Confirm they match this commit.'
    } else {
        Assert-NoActiveBuildProcesses
        Invoke-Checked (Join-Path $PSScriptRoot 'BuildOnlineServer.ps1') @() 'Native server build'
        Get-RequiredFile $taskUnity | Out-Null
        $taskBuildLog = Join-Path $taskRoot 'Logs/OnlinePhase12/publish-unity-build.log'
        Invoke-Checked $taskUnity @('-batchmode','-nographics','-quit','-projectPath',$taskRoot,'-executeMethod','JujutsuDuel.EditorTools.OnlineDuelSetup.Build','-logFile',$taskBuildLog) 'Unity Windows client build'
    }

    $taskServerExe = Get-RequiredFile (Join-Path $taskRoot 'Server/build/Release/JujutsuServer.exe')
    $taskBuildRecord = Get-RequiredFile (Join-Path $taskRoot 'Logs/OnlinePhase12/build.json')
    $taskBuild = Get-Content -LiteralPath $taskBuildRecord -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($taskBuild.result -ne 'Succeeded' -or [int]$taskBuild.errors -ne 0) { throw 'Client build.json does not report successful error-free build.' }
    $taskClientExe = Get-RequiredFile ([string]$taskBuild.executable)
    $taskClientRoot = [IO.Path]::GetDirectoryName($taskClientExe)
    Assert-Inside $taskClientExe (Join-Path $taskRoot 'Build')
    if (-not (Test-Path -LiteralPath (Join-Path $taskClientRoot ($([IO.Path]::GetFileNameWithoutExtension($taskClientExe)) + '_Data')) -PathType Container)) { throw 'Unity client Data directory is missing.' }

    if ($SkipTests) {
        Write-Warning 'SKIP TESTS: 5 online regressions were not executed; publish only a previously verified build.'
    } else {
        $taskSuites = @(
            @{name='Ao'; file='VerifyOnlineAo.ps1'; args=@()},
            @{name='Combat'; file='VerifyOnlineCombat.ps1'; args=@()},
            @{name='Defense'; file='VerifyOnlineDefense.ps1'; args=@()},
            @{name='Cleave'; file='VerifyOnlineCleave.ps1'; args=@()},
            @{name='MovementAir'; file='VerifyOnlineMovement.ps1'; args=@('-VerifyAir')}
        )
        foreach ($taskSuite in $taskSuites) {
            Write-Host "Verifying $($taskSuite.name)..."
            Invoke-Checked (Join-Path $PSScriptRoot $taskSuite.file) $taskSuite.args $taskSuite.name
        }
    }

    $taskReleaseName = if($NoUpload){'dryrun-'+$taskTag+'-'+[DateTime]::Now.ToString('yyyyMMddHHmmss')}else{$taskTag}
    $taskReleaseDir = Join-Path $taskRoot ('Build/LanRelease/' + $taskReleaseName)
    $taskStage = Join-Path $taskReleaseDir 'stage'
    if (Test-Path -LiteralPath $taskReleaseDir) { throw "Release output already exists; inspect or relocate it: $taskReleaseDir" }
    New-Item -ItemType Directory -Path $taskStage -Force | Out-Null
    try {
        $taskStageClient = Join-Path $taskStage 'Client'
        $taskStageServer = Join-Path $taskStage 'Server'
        New-Item -ItemType Directory -Path $taskStageClient,$taskStageServer -Force | Out-Null
        # LiteralPath does not expand wildcards in Windows PowerShell.
        Get-ChildItem -LiteralPath $taskClientRoot -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $taskStageClient -Recurse -Force }
        Copy-Item -LiteralPath $taskServerExe -Destination (Join-Path $taskStageServer 'JujutsuServer.exe')
        $taskNativeDir = [IO.Path]::GetDirectoryName($taskServerExe)
        Get-ChildItem -LiteralPath $taskNativeDir -Filter '*.dll' -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $taskStageServer }
        $taskNotices = Join-Path $taskRoot 'Server/ThirdPartyNotices'
        if (Test-Path -LiteralPath $taskNotices -PathType Container) { Copy-Item -LiteralPath $taskNotices -Destination (Join-Path $taskStageServer 'ThirdPartyNotices') -Recurse }
        $taskClientName = [IO.Path]::GetFileName($taskClientExe)
        $taskJoin = '@echo off' + "`r`n" + 'setlocal' + "`r`n" + 'cd /d "%~dp0Client"' + "`r`n" + 'start "" "' + $taskClientName + '" --online --online-connect --online-address=' + $LaptopServer + ' --online-port=27888' + "`r`n"
        [IO.File]::WriteAllText((Join-Path $taskStage 'JOIN_LAPTOP.cmd'),$taskJoin,[Text.Encoding]::ASCII)
        $taskReadme = "JujutsuDuel LAN $taskTag`r`nDesktop host: run Server\JujutsuServer.exe --bind $LaptopServer --port 27888 (private LAN only)`r`nLaptop: double-click JOIN_LAPTOP.cmd (default $LaptopServer port 27888).`r`nBoth machines must be on the same reachable LAN. Allow UDP 27888 on the host firewall.`r`n"
        [IO.File]::WriteAllText((Join-Path $taskStage 'LAN_README.txt'),$taskReadme,[Text.Encoding]::UTF8)
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $taskZip = Join-Path $taskReleaseDir 'JujutsuDuel_LAN_Windows_x64.zip'
        [IO.Compression.ZipFile]::CreateFromDirectory($taskStage,$taskZip,[IO.Compression.CompressionLevel]::Optimal,$false)
        $taskHash = (Get-FileHash -LiteralPath $taskZip -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText((Join-Path $taskReleaseDir 'SHA256.txt'),("$taskHash  JujutsuDuel_LAN_Windows_x64.zip`r`n"),[Text.Encoding]::ASCII)
        $taskMetadata = [ordered]@{
            tag = $taskTag
            protocolVersion = $taskProtocol
            commit = $taskCommit
            zipSha256 = $taskHash
            releaseCreatedUtc = if ($NoUpload) { $null } else { [DateTime]::UtcNow.ToString('o') }
            skipBuild = [bool]$SkipBuild
            skipTests = [bool]$SkipTests
            sourceDirtyWarning = ($taskChanges.Count -gt 0 -or $taskUntracked.Count -gt 0)
        }
        $taskManifest = Join-Path $taskReleaseDir 'manifest.json'
        [IO.File]::WriteAllText($taskManifest,($taskMetadata | ConvertTo-Json -Depth 5),[Text.Encoding]::UTF8)
    } finally {
        if (Test-Path -LiteralPath $taskStage) { Remove-Item -LiteralPath $taskStage -Recurse -Force }
    }

    $taskCheck = (Get-FileHash -LiteralPath $taskZip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($taskCheck -ne $taskHash) { throw 'ZIP SHA256 verification failed.' }
    if ($NoUpload) {
        Write-Host "NO UPLOAD: release package verified at $taskReleaseDir"
    } else {
        Invoke-Checked 'gh' @('release','create',$taskTag,$taskZip,(Join-Path $taskReleaseDir 'SHA256.txt'),$taskManifest,'--repo',$taskRepo,'--target',$taskCommit,'--title',$taskTag,'--notes',"LAN protocol v$taskProtocol; commit $taskCommit; skipBuild=$([bool]$SkipBuild); skipTests=$([bool]$SkipTests)",'--latest=false') 'GitHub Release upload'
        Write-Host "Published private repository release $taskTag"
    }
} finally {
    Pop-Location
}
