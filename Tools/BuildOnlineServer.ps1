param([switch]$PrepareOnly)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ($taskRoot -match 'OneDrive') { throw 'Use the local project.' }
& (Join-Path $PSScriptRoot 'SyncOnlineRules.ps1')
$taskActualServer = Join-Path $taskRoot 'Server'
# vcpkg's vcvars subprocess corrupts non-ASCII environment paths. A temporary
# alias keeps every dependency/build file in this project, without relocating it.
if (Test-Path 'Q:\') { throw 'Q: is already in use; choose another free build alias in this script.' }
& subst.exe Q: $taskActualServer
if ($LASTEXITCODE) { throw 'Cannot create temporary build alias.' }
try {
$taskServer = 'Q:\'
$taskDeps = Join-Path $taskServer '.deps'
$taskVcpkg = Join-Path $taskDeps 'vcpkg'
$taskBaseline = 'b8dfe957ec8b5c0ef5c4b31eea594b8486af744f'
New-Item -ItemType Directory -Force -Path $taskDeps | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $taskVcpkg '.git'))) {
    & git clone --depth 1 https://github.com/microsoft/vcpkg.git $taskVcpkg
    if ($LASTEXITCODE) { throw 'vcpkg download failed.' }
}
$taskHead = & git -C $taskVcpkg rev-parse HEAD
if ($taskHead -ne $taskBaseline) {
    & git -C $taskVcpkg fetch --depth 1 origin $taskBaseline
    if ($LASTEXITCODE) { throw 'Pinned dependency revision unavailable.' }
    & git -C $taskVcpkg checkout --detach $taskBaseline
    if ($LASTEXITCODE) { throw 'Cannot select pinned dependency revision.' }
}
if (-not (Test-Path -LiteralPath (Join-Path $taskVcpkg 'vcpkg.exe'))) {
    & (Join-Path $taskVcpkg 'bootstrap-vcpkg.bat') -disableMetrics
    if ($LASTEXITCODE) { throw 'Project-local vcpkg bootstrap failed.' }
}
# No global integration, SDK changes, or system-wide package installation.
$taskInstallRoot = Join-Path $taskServer 'vcpkg_installed'
# Explicit path for vcpkg's CMake helper (the package checkout and bootstrap
# tool may not populate this variable when launched from a regular shell).
$env:VCPKG_COMMAND = Join-Path $taskVcpkg 'vcpkg.exe'
$env:VCPKG_KEEP_ENV_VARS = 'VCPKG_COMMAND'
$taskBinaryCache = Join-Path $taskDeps 'binary-cache'
New-Item -ItemType Directory -Force -Path $taskBinaryCache | Out-Null
$env:VCPKG_BINARY_SOURCES = "clear;files,$taskBinaryCache,readwrite"
& (Join-Path $taskVcpkg 'vcpkg.exe') install --triplet x64-windows-static-md "--x-manifest-root=$taskServer" "--x-install-root=$taskInstallRoot" "--overlay-ports=$taskServer/vcpkg-overlays" --disable-metrics
if ($LASTEXITCODE) { throw 'Dependency preparation failed; inspect the first error before retrying.' }
if ($PrepareOnly) { return }
$taskVswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$taskVs = & $taskVswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $taskVs) { throw 'Installed MSVC x64 build tools are required. No installer was run.' }
$taskVsVersion = & $taskVswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationVersion
$taskGenerator = if([int]($taskVsVersion.Split('.')[0]) -ge 18){'Visual Studio 18 2026'}else{'Visual Studio 17 2022'}
$taskCmake = & (Join-Path $taskVcpkg 'vcpkg.exe') fetch cmake --x-stderr-status
if ($LASTEXITCODE -or -not (Test-Path -LiteralPath $taskCmake)) { throw 'Project-local CMake is unavailable.' }
& $taskCmake -S $taskServer -B (Join-Path $taskServer 'build') -G $taskGenerator -A x64 "-DCMAKE_TOOLCHAIN_FILE=$taskVcpkg/scripts/buildsystems/vcpkg.cmake" "-DVCPKG_INSTALLED_DIR=$taskInstallRoot" -DVCPKG_MANIFEST_INSTALL=OFF -DVCPKG_TARGET_TRIPLET=x64-windows-static-md -DProtobuf_USE_STATIC_LIBS=ON
if ($LASTEXITCODE) { throw 'CMake configure failed.' }
& $taskCmake --build (Join-Path $taskServer 'build') --config Release --parallel 4
if ($LASTEXITCODE) { throw 'Server/native bridge build failed.' }
# App-local VC runtime deployment: no redistributable installer or machine change.
$taskRedistVersion=Get-ChildItem -LiteralPath (Join-Path $taskVs 'VC\Redist\MSVC') -Directory | Where-Object Name -match '^\d' | Sort-Object Name | Select-Object -Last 1
$taskCrt=Get-ChildItem -LiteralPath (Join-Path $taskRedistVersion.FullName 'x64') -Directory | Where-Object Name -like 'Microsoft.VC*.CRT' | Select-Object -First 1 -ExpandProperty FullName
foreach($taskDll in @(Get-ChildItem -LiteralPath $taskCrt -Filter '*.dll')) { Copy-Item -LiteralPath $taskDll.FullName -Destination (Join-Path $taskServer 'build\Release') }
$taskPlugin = Join-Path $taskRoot 'Assets\Plugins\x86_64'
New-Item -ItemType Directory -Force -Path $taskPlugin | Out-Null
$taskNativeSource=Join-Path $taskServer 'build\Release\JujutsuNet.dll'
$taskNativeTarget=Join-Path $taskPlugin 'JujutsuNet.dll'
$taskNativeHash=(Get-FileHash -LiteralPath $taskNativeSource -Algorithm SHA256).Hash
if(-not(Test-Path -LiteralPath $taskNativeTarget) -or (Get-FileHash -LiteralPath $taskNativeTarget -Algorithm SHA256).Hash -ne $taskNativeHash){
    try { Copy-Item -LiteralPath $taskNativeSource -Destination $taskNativeTarget }
    catch { throw 'The native DLL may be loaded: close owned online players and the Unity Editor before replacing it. No process was stopped.' }
}
[ordered]@{abi=1;gameNetworkingSockets='1.6.1';vcpkgBaseline=$taskBaseline;visualStudio=$taskVsVersion;architecture='Windows x64';sha256=$taskNativeHash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskActualServer 'native-build-info.json') -Encoding utf8
$taskNotices = Join-Path $taskActualServer 'ThirdPartyNotices'
New-Item -ItemType Directory -Force -Path $taskNotices | Out-Null
foreach($taskPackage in @('gamenetworkingsockets','protobuf','abseil','utf8-range','openssl')) {
    $taskCopyright = Join-Path $taskInstallRoot "x64-windows-static-md/share/$taskPackage/copyright"
    if(Test-Path -LiteralPath $taskCopyright) { Copy-Item -LiteralPath $taskCopyright -Destination (Join-Path $taskNotices "$taskPackage.txt") }
}
Write-Output 'Built Server/build/Release/JujutsuServer.exe and Assets/Plugins/x86_64/JujutsuNet.dll'
}
finally { & subst.exe Q: /D }
