param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$archive = Join-Path $env:TEMP 'flp-mpv-20261210.7z'
$url = 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/mpv-dev-x86_64-20261210-git-afd386480c.7z'
$hash = '9f7cb0c52e4e1297aa5ab2e33fe59273b81646a8d93b9361042d8d4c875d3af5'
if (!(Test-Path $archive) -or (Get-FileHash $archive).Hash -ne $hash) { Invoke-WebRequest $url -OutFile $archive }
if ((Get-FileHash $archive).Hash -ne $hash) { throw 'libmpv archive checksum mismatch.' }
$sevenZip = (Get-Command 7z -ErrorAction SilentlyContinue).Source
if (!$sevenZip) { $sevenZip = "$env:ProgramFiles/7-Zip/7z.exe" }
if (!(Test-Path $sevenZip)) { throw 'Install 7-Zip to unpack the pinned libmpv build.' }
$native = Join-Path $Destination 'mpv-distribution'
& $sevenZip x $archive "-o$native" -y | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Cannot unpack libmpv.' }
$dll = @(Get-ChildItem $native -Recurse -Filter libmpv-2.dll)
if ($dll.Count -ne 1) { throw 'Expected exactly one libmpv-2.dll.' }
# The application loads the root DLL. Leave every other upstream file in place.
Move-Item -LiteralPath $dll[0].FullName -Destination (Join-Path $Destination 'libmpv-2.dll')
Get-Item (Join-Path $Destination 'libmpv-2.dll') | Select-Object Name, Length | Format-Table
# This libmpv build imports the Vulkan loader even when using D3D11.
# Ship the official redistributable beside the app; do not install machine-wide.
$vulkanZip = Join-Path $env:TEMP 'flp-vulkan-1.4.357.0.zip'
Invoke-WebRequest 'https://sdk.lunarg.com/sdk/download/1.4.357.0/windows/vulkan-runtime-components.zip' -OutFile $vulkanZip
if ((Get-FileHash $vulkanZip).Hash -ne 'A14672EFED15AAFC7F5A16572D35CD3A3416EADF670AEEE3CDF50EE32D5FBF83') { throw 'Vulkan runtime checksum mismatch.' }
$vulkanDir = Join-Path $Destination 'vulkan-distribution'
Expand-Archive $vulkanZip -DestinationPath $vulkanDir -Force
$loaders = @(Get-ChildItem $vulkanDir -Recurse -Filter vulkan-1.dll | Where-Object FullName -Match '[\\/]x64[\\/]')
if ($loaders.Count -ne 1) { Get-ChildItem $vulkanDir -Recurse | Select-Object FullName; throw 'Expected one x64 Vulkan loader.' }
$signature = Get-AuthenticodeSignature $loaders[0].FullName
if ($signature.Status -ne 'Valid') { throw "Vulkan loader signature invalid: $($signature.Status)" }
Copy-Item -LiteralPath $loaders[0].FullName -Destination (Join-Path $Destination 'vulkan-1.dll')
Get-FileHash $vulkanZip | Format-List
# Include the application notice alongside both upstream distributions.
Copy-Item (Join-Path $PSScriptRoot '../docs/THIRD_PARTY.md') $Destination
