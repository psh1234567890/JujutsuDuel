[CmdletBinding()]
param(
    [string]$BindAddress = '',
    [ValidateRange(1024,65535)][int]$Port = 27888,
    [ValidateRange(2,7200)][int]$Seconds = 1800,
    [switch]$NoClient
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskServer = Join-Path $taskRoot 'Server\build\Release\JujutsuServer.exe'
$taskBuildRecord = Join-Path $taskRoot 'Logs\OnlinePhase12\build.json'
if(-not (Test-Path -LiteralPath $taskServer -PathType Leaf)){
    throw 'Online C++ server not built. Run Tools/BuildOnlineServer.ps1.'
}
if(-not (Test-Path -LiteralPath $taskBuildRecord -PathType Leaf)){
    throw 'Unity client not built. Run the standard Windows client build.'
}
$taskBuild = Get-Content -LiteralPath $taskBuildRecord -Raw -Encoding UTF8 | ConvertFrom-Json
if($taskBuild.result -ne 'Succeeded' -or $taskBuild.errors -ne 0){
    throw 'Most recent Unity client build did not succeed.'
}
$taskExe = [IO.Path]::GetFullPath([string]$taskBuild.executable)
$taskAllowedBuild = (Join-Path $taskRoot 'Build') + [IO.Path]::DirectorySeparatorChar
if(-not $taskExe.StartsWith($taskAllowedBuild,[StringComparison]::OrdinalIgnoreCase) -or
   -not (Test-Path -LiteralPath $taskExe -PathType Leaf)){
    throw 'Recorded client executable not found under project Build/.'
}

function Test-PrivateLanAddress([string]$value){
    $parsed = $null
    if(-not [Net.IPAddress]::TryParse($value,[ref]$parsed) -or
        $parsed.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork){return $false}
    $octets = $parsed.GetAddressBytes()
    return ($octets[0] -eq 10 -or
      ($octets[0] -eq 172 -and $octets[1] -ge 16 -and $octets[1] -le 31) -or
      ($octets[0] -eq 192 -and $octets[1] -eq 168) -or
      $value -eq '127.0.0.1')
}
if([string]::IsNullOrWhiteSpace($BindAddress)){
    $candidates = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop |
        Where-Object { $_.AddressState -eq 'Preferred' -and
                       (Test-PrivateLanAddress $_.IPAddress) -and
                       $_.IPAddress -ne '127.0.0.1' } |
        Sort-Object @{Expression={if($_.InterfaceAlias -match 'Wi-Fi|Ethernet'){0}else{1}}},
                    @{Expression={$_.InterfaceMetric}})
    if($candidates.Count -eq 0){throw 'No suitable private LAN IPv4 found. Supply -BindAddress manually.'}
    $BindAddress = $candidates[0].IPAddress
}
if(-not (Test-PrivateLanAddress $BindAddress)){
    throw 'Only loopback or RFC1918 private IPv4 is accepted; no public network exposure.'
}
$taskSessionDir = Join-Path $taskRoot ('Logs\OnlineLanManual\'+[DateTime]::Now.ToString('yyyyMMdd-HHmmss'))
$taskServerProcess = @(Get-CimInstance Win32_Process -Filter "Name='JujutsuServer.exe'" -ErrorAction SilentlyContinue)
$taskPortOwners = @(Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue)
if($taskServerProcess.Count -gt 0){
    if($taskServerProcess.Count -ne 1 -or
       -not (@($taskPortOwners | Where-Object { $_.LocalAddress -eq $BindAddress -and
                 $_.OwningProcess -eq $taskServerProcess[0].ProcessId }).Count -eq 1)){
        throw 'Another JujutsuServer process exists, but not bound as expected. Close it manually; no automatic termination.'
    }
    Write-Output ("Reusing already running LAN server PID "+$taskServerProcess[0].ProcessId)
}
else {
    if($taskPortOwners.Count -gt 0){
        throw ("UDP port "+$Port+" is occupied. Not disrupting another process.")
    }
    New-Item -ItemType Directory -Path $taskSessionDir -Force | Out-Null
    $serverArgs = @('--bind',$BindAddress,'--port',$Port,'--seconds',$Seconds,
                    '--trace',('"'+(Join-Path $taskSessionDir 'server.csv')+'"'))
    $serverProcess = Start-Process -FilePath $taskServer -WorkingDirectory (Split-Path $taskServer -Parent) -ArgumentList $serverArgs -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $taskSessionDir 'server.log') -RedirectStandardError (Join-Path $taskSessionDir 'server-errors.log')
    $ready = $false
    for($try = 0; $try -lt 25; $try++){
        Start-Sleep -Milliseconds 150
        $serverProcess.Refresh()
        if($serverProcess.HasExited){break}
        $ready = @((Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue) |
            Where-Object { $_.LocalAddress -eq $BindAddress -and
                           $_.OwningProcess -eq $serverProcess.Id }).Count -eq 1
        if($ready){break}
    }
    if(-not $ready){
        $errors = ''
        $errorFile = Join-Path $taskSessionDir 'server-errors.log'
        if(Test-Path $errorFile){$errors=Get-Content $errorFile -Raw -Encoding UTF8}
        throw ("Online server failed to bind to "+$BindAddress+":"+$Port+". "+$errors)
    }
    Write-Output ("Started LAN server PID "+$serverProcess.Id+" on "+$BindAddress+":"+$Port)
    Write-Output ("Server evidence: "+$taskSessionDir)
}
if($NoClient){
    Write-Output 'NoClient requested; no game window started.'
    return
}
$existingClients = @(Get-Process -Name JujutsuDuel -ErrorAction SilentlyContinue)
if($existingClients.Count -gt 0){
    Write-Warning 'A JujutsuDuel client window is already running; leaving it untouched to avoid a duplicate player.'
    return
}
if(-not (Test-Path -LiteralPath $taskSessionDir)){New-Item -ItemType Directory -Path $taskSessionDir -Force | Out-Null}
$clientArgs = @('--online','--online-connect',"--online-address=$BindAddress",
    "--online-port=$Port",'-screen-fullscreen','0','-screen-width','1024',
    '-screen-height','720','-logFile',('"'+(Join-Path $taskSessionDir 'desktop-client.log')+'"'))
$client = Start-Process -FilePath $taskExe -WorkingDirectory (Split-Path $taskExe -Parent) -ArgumentList $clientArgs -WindowStyle Normal -PassThru
Write-Output ("Started desktop Gojo client PID "+$client.Id)
Write-Output ("Laptop server address: "+$BindAddress+":"+$Port)
