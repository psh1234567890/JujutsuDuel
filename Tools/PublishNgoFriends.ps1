# Standardizes future NGO test releases for UpdateAndPlayNgo.ps1.
# Safe by default: packages locally. -Upload requires a private repository.
[CmdletBinding()]
param(
    [ValidateSet('vfx','beta','rc')][string]$Flavor = 'vfx',
    [ValidateRange(1024,65535)][int]$Port = 27890,
    [string]$BuildRoot = '',
    [switch]$SkipSmoke,
    [switch]$Upload
)
$ErrorActionPreference = 'Stop'
$repoDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repo = 'psh1234567890/JujutsuDuel'
if ([string]::IsNullOrWhiteSpace($BuildRoot)) {
    $BuildRoot = Join-Path $repoDir 'Build\NgoPrototypeVfx'
}
$build = [IO.Path]::GetFullPath($BuildRoot)
$exe = Join-Path $build 'JujutsuDuelNGO.exe'
$data = Join-Path $build 'JujutsuDuelNGO_Data'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf) -or
    -not (Test-Path -LiteralPath $data -PathType Container)) {
    throw 'BuildRoot must contain a complete validated NGO Windows build.'
}
$branch = (& git -C $repoDir branch --show-current).Trim()
if ($LASTEXITCODE -ne 0 -or -not $branch) { throw 'Cannot find Git branch.' }
$commit = (& git -C $repoDir rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[a-fA-F0-9]{40}$') { throw 'Cannot resolve HEAD commit.' }
$tag = ('ngo-{0}-{1}' -f $Flavor, $commit.Substring(0,7))
$dirty = @(git -C $repoDir status --porcelain -- 'Assets/Scripts/NgoPrototype' 'Assets/Scripts/Prototype' 'Assets/Editor/DuelNgoSetup.cs' 'Assets/Prefabs/NgoPrototype' 'Assets/Scenes/NgoPrototype' 'Packages/manifest.json' 'Packages/packages-lock.json')
if ($dirty.Count -gt 0) {
    throw 'Gameplay source or NGO prefabs have uncommitted changes. Commit them before packaging.'
}
Write-Host "NGO channel: $tag, branch: $branch"
Write-Host "Build source: $build"
if (-not $SkipSmoke) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'VerifyNgoFriends.ps1') -BuildRoot $build -Players 8 -HoldSeconds 10 -Port 28389
    if ($LASTEXITCODE -ne 0) { throw 'Required eight-player connection smoke test failed.' }
}
$releaseDir = Join-Path $repoDir ('Build\NgoRelease\' + $tag)
if (Test-Path -LiteralPath $releaseDir) {
    throw "Release output already exists: $releaseDir"
}
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null
$zipName = ('JujutsuDuel_NGO_{0}_{1}_Windows.zip' -f $Flavor.ToUpperInvariant(),$commit.Substring(0,7))
$zip = Join-Path $releaseDir $zipName
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($build,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$exeHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    if ($archive.Entries.Count -lt 150 -or
        -not @($archive.Entries | Where-Object { $_.FullName -eq 'JujutsuDuelNGO.exe' }).Count) {
        throw 'Incomplete NGO ZIP archive.'
    }
} finally {
    $archive.Dispose()
}
$metadata = [ordered]@{
    schemaVersion = 1
    channel = 'ngo-test'
    repo = $repo
    tag = $tag
    commit = $commit
    zipName = $zipName
    zipSha256 = $zipHash
    exeName = 'JujutsuDuelNGO.exe'
    exeSha256 = $exeHash
    defaultPort = $Port
    privateLanOnly = $true
}
$manifest = Join-Path $releaseDir 'manifest.json'
$checksum = Join-Path $releaseDir 'SHA256.txt'
[IO.File]::WriteAllText($manifest,($metadata | ConvertTo-Json -Depth 5),
    (New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText($checksum,
    ($zipHash + '  ' + $zipName + [Environment]::NewLine),[Text.Encoding]::ASCII)

# Every new release carries the same small launcher bundle.
$launcherZip = Join-Path $releaseDir 'JujutsuDuel_NGO_OneClick_Launcher.zip'
$launcherStage = Join-Path $releaseDir 'Launcher'
New-Item -ItemType Directory -Path $launcherStage -Force | Out-Null
foreach ($name in @('UpdateAndPlayNgo.ps1','StartNgoHost.cmd','StartNgoLaptop.cmd','NGO_OneClick_README.txt')) {
    $source = Join-Path $PSScriptRoot $name
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing launcher file: $source" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $launcherStage $name)
}
[IO.Compression.ZipFile]::CreateFromDirectory($launcherStage,$launcherZip,[IO.Compression.CompressionLevel]::Optimal,$false)
Write-Host "Release ZIP: $zip"
Write-Host "Launcher: $launcherZip"
Write-Host "SHA256: $zipHash"

if ($Upload) {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'GitHub CLI is required.' }
    & gh auth status --hostname github.com *> $null
    if ($LASTEXITCODE -ne 0) { throw 'GitHub CLI not authenticated.' }
    $visibility = (& gh repo view $repo --json visibility --jq '.visibility').Trim()
    if ($LASTEXITCODE -ne 0 -or $visibility -ne 'PRIVATE') {
        throw 'Refusing to upload to an unexpected or non-private repository.'
    }
    $existing = & gh release list --repo $repo --limit 100 --json tagName --jq '.[].tagName'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect existing releases.' }
    if (@($existing | Where-Object { $_ -ceq $tag }).Count -gt 0) {
        throw "Release already exists: $tag"
    }
    & gh release create $tag $zip $manifest $checksum $launcherZip --repo $repo --target $commit --prerelease --latest=false --title "NGO friends LAN $tag" --notes "Unity NGO 2-8 friends LAN preview. Private LAN only; experimental gameplay. Update clients with StartNgoLaptop.cmd and host with StartNgoHost.cmd."
    if ($LASTEXITCODE -ne 0) { throw 'NGO release upload failed.' }
    Write-Host "Published NGO pre-release $tag"
} else {
    Write-Host 'Packaging verified. Add -Upload to publish after reviewing the build.'
}