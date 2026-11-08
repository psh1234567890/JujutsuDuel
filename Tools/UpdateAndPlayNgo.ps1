# NGO-only one-click update + play. Does not alter the C++ LAN v8 updater.
# Requires GitHub CLI authentication to the PRIVATE JujutsuDuel repository
# when checking for online updates. Offline mode needs an existing install.
[CmdletBinding()]
param(
    [ValidateSet('Client','Host')][string]$Mode = 'Client',
    [string]$ServerAddress,
    [ValidateRange(1024,65535)][int]$Port = 27890,
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'JujutsuDuel\NgoFriends'),
    [switch]$Offline,
    [switch]$NoLaunch,
    [switch]$Help
)
$ErrorActionPreference = 'Stop'

$repo = 'psh1234567890/JujutsuDuel'
$tagPattern = '^ngo-(?:poc|vfx|beta|rc)-[a-fA-F0-9]{7,12}$'
$root = [IO.Path]::GetFullPath($InstallRoot)
$versions = Join-Path $root 'Versions'
$currentFile = Join-Path $root 'CurrentVersion.txt'
$addressFile = Join-Path $root 'ServerAddress.txt'
$portFile = Join-Path $root 'ServerPort.txt'

if ($Help) {
    Write-Host 'NGO Friends LAN updater. This is separate from C++ LAN v8.'
    Write-Host 'Usage: StartNgoLaptop.cmd [-ServerAddress 172.30.1.81] [-Port 27890]'
    Write-Host '       StartNgoHost.cmd [-Port 27890]'
    Write-Host '       UpdateAndPlayNgo.ps1 [-Mode Client|Host] [-NoLaunch] [-Offline] [-InstallRoot PATH]'
    Write-Host 'The PRIVATE repository requires GitHub CLI (gh) and gh auth login for the initial download.'
    return
}

function Assert-Exit([string]$name) {
    if ($LASTEXITCODE -ne 0) {
        throw "$name failed (exit $LASTEXITCODE)"
    }
}

function Assert-LanAddress([string]$value) {
    if ([string]::IsNullOrWhiteSpace($value) -or $value -cne $value.Trim()) {
        throw 'Enter a valid LAN IPv4 address with no surrounding spaces.'
    }

    $ip = $null
    if (-not [Net.IPAddress]::TryParse($value, [ref]$ip) -or
        $ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork) {
        throw "Only private LAN IPv4 addresses are supported, not '$value'."
    }
    $octets = $ip.GetAddressBytes()
    $privateLan = ($octets[0] -eq 10) -or
        ($octets[0] -eq 172 -and $octets[1] -ge 16 -and $octets[1] -le 31) -or
        ($octets[0] -eq 192 -and $octets[1] -eq 168)
    if (-not $privateLan) {
        throw 'Only 10.x.x.x, 172.16-31.x.x or 192.168.x.x LAN IPv4 is allowed.'
    }
}

function Find-GameExe([string]$directory) {
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        throw "Missing install directory: $directory"
    }
    $found = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter 'JujutsuDuelNGO.exe')
    if ($found.Count -ne 1) {
        throw "Expected exactly one JujutsuDuelNGO.exe, found $($found.Count) in $directory"
    }
    if (-not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $found[0].FullName) 'JujutsuDuelNGO_Data') -PathType Container)) {
        throw 'Missing Unity game data directory.'
    }
    return $found[0].FullName
}

function Assert-Manifest($manifest, [string]$tag) {
    if ($null -eq $manifest -or $manifest.schemaVersion -ne 1 -or
        $manifest.channel -cne 'ngo-test' -or
        $manifest.repo -cne $repo -or
        $manifest.tag -cne $tag -or
        $manifest.exeName -cne 'JujutsuDuelNGO.exe' -or
        $manifest.privateLanOnly -ne $true) {
        throw 'NGO release manifest identity/schema validation failed.'
    }

    $suffix = ($tag -split '-')[-1]
    if ([string]$manifest.commit -notmatch '^[a-fA-F0-9]{40}$' -or
        -not ([string]$manifest.commit).StartsWith($suffix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Release manifest commit does not match the release tag.'
    }
    if ([string]$manifest.zipName -notmatch '^JujutsuDuel_NGO_[a-zA-Z0-9_.-]+\.zip$' -or
        [string]$manifest.zipSha256 -notmatch '^[a-fA-F0-9]{64}$' -or
        [string]$manifest.exeSha256 -notmatch '^[a-fA-F0-9]{64}$') {
        throw 'Release ZIP name or SHA256 metadata is invalid.'
    }
    if ([int]$manifest.defaultPort -lt 1024 -or [int]$manifest.defaultPort -gt 65535) {
        throw 'Release default port is invalid.'
    }
}

function Get-VerifiedInstall([string]$tag) {
    if ($tag -cnotmatch $tagPattern) {
        throw "Unexpected NGO version tag: $tag"
    }
    $directory = Join-Path $versions $tag
    $receiptPath = Join-Path $directory '.ngo-install.json'
    if (-not (Test-Path -LiteralPath $receiptPath -PathType Leaf)) {
        throw "Install receipt missing: $tag"
    }
    $receipt = Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-Manifest $receipt $tag
    $exe = Find-GameExe $directory
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    if ($hash -ine [string]$receipt.exeSha256) {
        throw "Installed executable failed SHA256 verification: $tag"
    }
    return @{ Tag = $tag; Exe = $exe; Port = [int]$receipt.defaultPort }
}

function Get-OfflineInstall {
    $tags = @()
    if (Test-Path -LiteralPath $currentFile -PathType Leaf) {
        $previous = (Get-Content -LiteralPath $currentFile -Raw -Encoding UTF8).Trim()
        if ($previous -cmatch $tagPattern) { $tags += $previous }
    }
    if (Test-Path -LiteralPath $versions) {
        $tags += @(Get-ChildItem -LiteralPath $versions -Directory |
            Sort-Object LastWriteTimeUtc -Descending |
            Where-Object { $_.Name -cmatch $tagPattern } |
            ForEach-Object { $_.Name })
    }
    foreach ($tag in ($tags | Select-Object -Unique)) {
        try {
            return Get-VerifiedInstall $tag
        } catch {
            Write-Warning "Skipping incomplete/corrupted cached version $tag : $($_.Exception.Message)"
        }
    }
    throw 'No verified NGO install is available offline. Connect to GitHub and run the updater first.'
}

function Install-Release([string]$tag) {
    if ($tag -cnotmatch $tagPattern) {
        throw "Refusing unknown release tag: $tag"
    }
    $destination = Join-Path $versions $tag
    if (Test-Path -LiteralPath $destination) {
        return Get-VerifiedInstall $tag
    }

    $staging = Join-Path $versions ('.install-ngo-' + [guid]::NewGuid().ToString('N'))
    $download = Join-Path $staging 'download'
    $unpacked = Join-Path $staging 'unpacked'
    New-Item -ItemType Directory -Path $download,$unpacked -Force | Out-Null
    try {
        # Fetch and verify metadata BEFORE downloading a potentially large ZIP.
        & gh release download $tag --repo $repo --dir $download --pattern 'manifest.json' --pattern 'SHA256.txt'
        Assert-Exit 'NGO release metadata download'
        $manifestFile = Join-Path $download 'manifest.json'
        $checksumFile = Join-Path $download 'SHA256.txt'
        if (-not (Test-Path -LiteralPath $manifestFile -PathType Leaf) -or
            -not (Test-Path -LiteralPath $checksumFile -PathType Leaf)) {
            throw "NGO release $tag is missing signed-in-repository manifest/checksum assets."
        }

        $manifest = Get-Content -LiteralPath $manifestFile -Raw -Encoding UTF8 | ConvertFrom-Json
        Assert-Manifest $manifest $tag
        $zipName = [string]$manifest.zipName
        $checksum = (Get-Content -LiteralPath $checksumFile -Raw -Encoding ASCII).Trim()
        $match = [regex]::Match($checksum, '^([a-fA-F0-9]{64})\s+\*?([^\r\n]+)$')
        if (-not $match.Success -or $match.Groups[2].Value -cne $zipName -or
            $match.Groups[1].Value -ine [string]$manifest.zipSha256) {
            throw 'NGO SHA256.txt and manifest disagree.'
        }

        Write-Host "Downloading NGO $tag ($zipName) ..."
        & gh release download $tag --repo $repo --dir $download --pattern $zipName
        Assert-Exit 'NGO ZIP download'
        $archivePath = Join-Path $download $zipName
        if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf)) {
            throw "Missing ZIP after download: $zipName"
        }
        if ((Get-Item -LiteralPath $archivePath).Length -gt 2GB) {
            throw 'NGO ZIP exceeds the configured download limit.'
        }
        $zipHash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash
        if ($zipHash -ine [string]$manifest.zipSha256) {
            throw "NGO ZIP SHA256 FAILED. Expected $($manifest.zipSha256); got $zipHash."
        }

        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
        try {
            if ($archive.Entries.Count -eq 0 -or $archive.Entries.Count -gt 12000) {
                throw 'Unexpected NGO ZIP entry count.'
            }
            $base = [IO.Path]::GetFullPath($unpacked + [IO.Path]::DirectorySeparatorChar)
            [long]$expandedSize = 0
            foreach ($entry in $archive.Entries) {
                $name = $entry.FullName.Replace('/','\')
                if ([string]::IsNullOrWhiteSpace($name) -or $name.Contains(':') -or
                    [IO.Path]::IsPathRooted($name)) {
                    throw "Unsafe NGO ZIP entry: $($entry.FullName)"
                }
                $entryPath = [IO.Path]::GetFullPath((Join-Path $unpacked $name))
                if (-not $entryPath.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) {
                    throw "ZIP path traversal rejected: $($entry.FullName)"
                }
                $unixMode = ($entry.ExternalAttributes -shr 16) -band 0xF000
                if ($unixMode -eq 0xA000) {
                    throw "ZIP symbolic link rejected: $($entry.FullName)"
                }
                $expandedSize += $entry.Length
                if ($expandedSize -gt 3GB) {
                    throw 'Expanded NGO build exceeds the configured size limit.'
                }
            }
        } finally {
            $archive.Dispose()
        }

        [IO.Compression.ZipFile]::ExtractToDirectory($archivePath,$unpacked)
        $exe = Find-GameExe $unpacked
        $exeHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
        if ($exeHash -ine [string]$manifest.exeSha256) {
            throw 'Extracted NGO executable SHA256 does not match release manifest.'
        }
        [IO.File]::WriteAllText((Join-Path $unpacked '.ngo-install.json'),
            ($manifest | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
        Move-Item -LiteralPath $unpacked -Destination $destination
        Write-Host "Verified and installed NGO $tag"
        return Get-VerifiedInstall $tag
    } finally {
        if (Test-Path -LiteralPath $staging) {
            # Only a GUID-named directory created in this invocation is deleted.
            Remove-Item -LiteralPath $staging -Recurse -Force
        }
    }
}

New-Item -ItemType Directory -Path $versions -Force | Out-Null
$installed = $null

if ($Offline) {
    Write-Warning 'Offline mode requested; no update check will be performed.'
    $installed = Get-OfflineInstall
} else {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw 'GitHub CLI is required for this private repository: https://cli.github.com/ and gh auth login.'
    }
    & gh auth status --hostname github.com *> $null
    if ($LASTEXITCODE -ne 0) {
        throw 'GitHub CLI is not authenticated. Run gh auth login on this computer.'
    }

    $releasesText = ''
    $listFailed = $false
    try {
        $releasesText = (& gh release list --repo $repo --limit 100 --json 'tagName,isDraft,isPrerelease,publishedAt' 2>&1 | Out-String)
        Assert-Exit 'GitHub release listing'
        # Windows PowerShell 5.1 can pass the entire JSON array as one object
        # through ConvertFrom-Json in a pipeline. Materialize then enumerate it.
        $releaseItems = ConvertFrom-Json -InputObject $releasesText
        $releases = @($releaseItems |
            Where-Object { -not $_.isDraft -and $_.tagName -cmatch $tagPattern } |
            Sort-Object publishedAt -Descending)
        if ($releases.Count -eq 0) { throw 'No published NGO channel releases found.' }
    } catch {
        Write-Warning "GitHub release list unavailable: $($_.Exception.Message)"
        $listFailed = $true
    }

    if ($listFailed) {
        Write-Warning 'Using last verified install; online update status could not be determined.'
        $installed = Get-OfflineInstall
    } else {
        $latest = [string]$releases[0].tagName
        Write-Host "Latest NGO test release: $latest"
        $installed = Install-Release $latest
    }
}

[IO.File]::WriteAllText($currentFile,$installed.Tag,(New-Object Text.UTF8Encoding($false)))
if ($NoLaunch) {
    Write-Host "Verified NGO installation: $($installed.Exe)"
    return
}

# Prevent launching a second copy of this updater-managed installation.
$running = @(Get-CimInstance Win32_Process -Filter "Name = 'JujutsuDuelNGO.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith(
        $root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) {
    throw "An updater-managed NGO game is already running (PID $($running[0].ProcessId)). Close it first."
}

if ($PSBoundParameters.ContainsKey('Port')) {
    [IO.File]::WriteAllText($portFile,[string]$Port,(New-Object Text.UTF8Encoding($false)))
} elseif (Test-Path -LiteralPath $portFile -PathType Leaf) {
    $savedPort = (Get-Content -LiteralPath $portFile -Raw -Encoding UTF8).Trim()
    [int]$parsedPort = 0
    if ([int]::TryParse($savedPort,[ref]$parsedPort) -and $parsedPort -ge 1024 -and $parsedPort -le 65535) {
        $Port = $parsedPort
    }
} else {
    $Port = $installed.Port
}

$logs = Join-Path $root 'Logs'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$log = Join-Path $logs (($Mode.ToLowerInvariant()) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')
if ($Mode -eq 'Client') {
    if ($PSBoundParameters.ContainsKey('ServerAddress')) {
        Assert-LanAddress $ServerAddress
        [IO.File]::WriteAllText($addressFile,$ServerAddress,(New-Object Text.UTF8Encoding($false)))
    } elseif (Test-Path -LiteralPath $addressFile -PathType Leaf) {
        $ServerAddress = (Get-Content -LiteralPath $addressFile -Raw -Encoding UTF8).Trim()
    } else {
        $ServerAddress = Read-Host 'Enter the host desktop LAN IPv4 (e.g. 172.30.1.81)'
        Assert-LanAddress $ServerAddress
        [IO.File]::WriteAllText($addressFile,$ServerAddress,(New-Object Text.UTF8Encoding($false)))
    }
    Assert-LanAddress $ServerAddress
    $arguments = @('--ngo-client',"--ngo-address=$ServerAddress","--ngo-port=$Port")
} else {
    if (Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue) {
        throw "UDP port $Port is already occupied. Close the older host or choose another port."
    }
    $arguments = @('--ngo-host',"--ngo-port=$Port")
}
$arguments += @('-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',('"' + $log + '"'))
Start-Process -FilePath $installed.Exe -WorkingDirectory (Split-Path -Parent $installed.Exe) -ArgumentList $arguments
if ($Mode -eq 'Client') {
    Write-Host "Started NGO $($installed.Tag) joining $ServerAddress : $Port"
} else {
    Write-Host "Started NGO $($installed.Tag) hosting UDP $Port"
}
Write-Host "Game log: $log"