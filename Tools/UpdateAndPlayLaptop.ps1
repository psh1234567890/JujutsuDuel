[CmdletBinding()]
param(
    [string]$ServerAddress,
    [ValidateRange(1024,65535)][int]$Port=27888,
    [string]$InstallRoot=(Join-Path $env:LOCALAPPDATA 'JujutsuDuel\OnlineLan'),
    [switch]$NoLaunch,
    [switch]$Help
)
$ErrorActionPreference='Stop'
if($Help) {
    Write-Host 'Install GitHub CLI from https://cli.github.com/ then run gh auth login (browser, private-repo access).'
    Write-Host 'Run StartLaptop.cmd or UpdateAndPlayLaptop.ps1 [-ServerAddress IP] [-Port 27888] [-NoLaunch] [-InstallRoot PATH]'
    return
}
function CheckExit([string]$what) {
    if($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE). Run gh auth login if authentication failed." }
}
function FindExe([string]$path) {
    $found=@(Get-ChildItem -LiteralPath $path -Filter 'JujutsuDuel.exe' -File -Recurse)
    if($found.Count -ne 1) { throw "Expected exactly one JujutsuDuel.exe in $path, found $($found.Count)" }
    return $found[0].FullName
}
function Assert-ServerAddress([string]$value) {
    if ([string]::IsNullOrWhiteSpace($value) -or $value -cne $value.Trim()) { throw 'Invalid address: whitespace' }
    $ip=$null
    if ([Net.IPAddress]::TryParse($value,[ref]$ip)) {
        if ($ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork) { throw 'Only LAN IPv4 is allowed' }
        $b=$ip.GetAddressBytes()
        if (-not ($b[0] -eq 10 -or ($b[0] -eq 172 -and $b[1] -ge 16 -and $b[1] -le 31) -or ($b[0] -eq 192 -and $b[1] -eq 168))) { throw 'Only private LAN IPv4 is allowed' }
        return
    }
    if ($value -match '^[0-9.]+$' -or $value.Length -gt 253 -or $value -notmatch '^[a-zA-Z0-9.-]+$') { throw 'Invalid DNS hostname' }
    foreach ($label in $value.Split('.')) {
        if ($label.Length -eq 0 -or $label.Length -gt 63 -or $label -notmatch '^[a-zA-Z0-9](?:[a-zA-Z0-9-]*[a-zA-Z0-9])?$') { throw 'Invalid DNS label' }
    }
}
function Get-ExistingInstall([string]$versionsPath,[string]$preferredTag) {
    $folders=@(Get-ChildItem -LiteralPath $versionsPath -Directory | Where-Object { $_.Name -match '^lan-v[0-9]+(?:\.[0-9]+)*-[a-fA-F0-9]{7,12}$' } | Sort-Object LastWriteTimeUtc -Descending)
    if ($preferredTag) { $folders=@(@($folders | Where-Object { $_.Name -ceq $preferredTag }) + @($folders | Where-Object { $_.Name -cne $preferredTag })) }
    foreach ($folder in $folders) {
        try { $exe=FindExe $folder.FullName; return @{ Tag=$folder.Name; Exe=$exe } }
        catch { Write-Warning "Skipping incomplete install: $($folder.Name)" }
    }
    return $null
}
$repo='psh1234567890/JujutsuDuel'
$zipName='JujutsuDuel_LAN_Windows_x64.zip'
$root=[IO.Path]::GetFullPath($InstallRoot)
$versions=Join-Path $root 'Versions'
$addressFile=Join-Path $root 'ServerAddress.txt'
$currentFile=Join-Path $root 'CurrentVersion.txt'
if(Get-Process -Name 'JujutsuDuel' -ErrorAction SilentlyContinue) {
    Write-Host 'Game is already running. Close it before checking for updates.'
    return
}
New-Item -ItemType Directory -Path $versions -Force | Out-Null
if($PSBoundParameters.ContainsKey('ServerAddress')) {
    Assert-ServerAddress $ServerAddress
    [IO.File]::WriteAllText($addressFile,$ServerAddress,(New-Object Text.UTF8Encoding($false)))
} elseif(Test-Path -LiteralPath $addressFile) {
    $ServerAddress=(Get-Content -LiteralPath $addressFile -Raw -Encoding UTF8).Trim()
} else {
    $ServerAddress='172.30.1.54'
}
Assert-ServerAddress $ServerAddress
$offline=$false
$releaseText=''
if(-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw 'GitHub CLI is required: https://cli.github.com/ ; then run gh auth login'
}
& gh auth status --hostname github.com *> $null
CheckExit 'GitHub authentication'
try {
    $releaseText=(& gh release list --repo $repo --limit 100 --json tagName,isDraft,isPrerelease,publishedAt 2>&1 | Out-String)
    CheckExit 'Release list'
} catch {
    Write-Warning "Could not retrieve latest release: $($_.Exception.Message)"
    $offline=$true
}
if($offline) {
    $preferred=''
    if(Test-Path -LiteralPath $currentFile -PathType Leaf) {
        $preferred=(Get-Content -LiteralPath $currentFile -Raw -Encoding UTF8).Trim()
    }
    $existing=Get-ExistingInstall $versions $preferred
    if(-not $existing) { throw 'GitHub is unreachable and no previous working version is installed.' }
    Write-Warning "Using installed version $($existing.Tag); update check could not complete."
    $tag=$existing.Tag
    $destination=Join-Path $versions $tag
} else {
$releases=@($releaseText | ConvertFrom-Json | Where-Object {
    -not $_.isDraft -and -not $_.isPrerelease -and $_.tagName -match '^lan-v[0-9]+(\.[0-9]+)*-[a-fA-F0-9]{7,12}$'
} | Sort-Object publishedAt -Descending)
if($releases.Count -eq 0) { throw 'No release matching lan-v<version>-<sha7> was found.' }
$tag=[string]$releases[0].tagName
$destination=Join-Path $versions $tag
if(-not (Test-Path -LiteralPath $destination -PathType Container)) {
    $staging=Join-Path $versions ('.install-'+[guid]::NewGuid().ToString('N'))
    $download=Join-Path $staging 'download'
    $unpack=Join-Path $staging 'unpacked'
    New-Item -ItemType Directory -Path $download,$unpack -Force | Out-Null
    try {
        & gh release download $tag --repo $repo --dir $download --pattern $zipName --pattern SHA256.txt --pattern manifest.json --clobber
        CheckExit 'Release download'
        foreach($asset in @($zipName,'SHA256.txt','manifest.json')) {
            if(-not (Test-Path -LiteralPath (Join-Path $download $asset) -PathType Leaf)) { throw "Missing asset $asset" }
        }
        $manifest=Get-Content -LiteralPath (Join-Path $download 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        if($manifest.tag -cne $tag) { throw 'Manifest tag does not match release tag' }
        if(-not $manifest.protocolVersion -or $tag -notmatch ('^lan-v'+[regex]::Escape([string]$manifest.protocolVersion)+'-')) { throw 'Manifest protocolVersion does not match tag' }
        if(-not $manifest.commit -or -not ([string]$manifest.commit).StartsWith(($tag -split '-')[-1],[StringComparison]::OrdinalIgnoreCase)) { throw 'Manifest SHA does not match tag' }
        $check=Get-Content -LiteralPath (Join-Path $download 'SHA256.txt') -Raw -Encoding UTF8
        $match=[regex]::Match($check.Trim(),'(?im)^\s*([a-f0-9]{64})(?:\s+\*?([^\r\n]+))?\s*$')
        if(-not $match.Success) { throw 'SHA256.txt has no valid 64-character digest' }
        if($match.Groups[2].Success -and $match.Groups[2].Value.Trim() -ne $zipName) { throw 'SHA256.txt names the wrong ZIP' }
        $actual=(Get-FileHash -LiteralPath (Join-Path $download $zipName) -Algorithm SHA256).Hash
        if($actual -ine $match.Groups[1].Value) { throw 'ZIP SHA256 verification FAILED' }
        if(-not $manifest.zipSha256 -or $actual -ine [string]$manifest.zipSha256) { throw 'Manifest SHA256 verification FAILED' }
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive=[IO.Compression.ZipFile]::OpenRead((Join-Path $download $zipName))
        try {
            $base=[IO.Path]::GetFullPath($unpack+[IO.Path]::DirectorySeparatorChar)
            foreach($entry in $archive.Entries) {
                $rel=$entry.FullName.Replace('/','\')
                $entryPath=[IO.Path]::GetFullPath((Join-Path $unpack $rel))
                if(-not $entryPath.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe ZIP path $($entry.FullName)" }
            }
        } finally { $archive.Dispose() }
        [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $download $zipName),$unpack)
        $null=FindExe $unpack
        Move-Item -LiteralPath $unpack -Destination $destination
        Write-Host "Verified SHA256 and installed $tag"
    } finally {
        if(Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    }
}
}
$exe=FindExe $destination
[IO.File]::WriteAllText($currentFile,$tag,(New-Object Text.UTF8Encoding($false)))
if($NoLaunch) { Write-Host "Verified installation: $exe"; return }
$logs=Join-Path $root 'Logs'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$log=Join-Path $logs ('client-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.log')
$arguments=@('--online','--online-connect',"--online-address=$ServerAddress","--online-port=$Port",'-screen-fullscreen','0','-screen-width','1024','-screen-height','720','-logFile',('"'+$log+'"'))
Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $arguments
Write-Host "Started $tag on $ServerAddress port $Port ; log $log"