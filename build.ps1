param(
    [switch]$SkipSmokeTest,
    [ValidateSet('8', '10')][string]$Runtime = '8'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($env:OS -ne 'Windows_NT') { throw 'Build and launch verification require Windows.' }

$project = Join-Path $PSScriptRoot 'src/FullLengthPlayer/FullLengthPlayer.csproj'
$package = if ($Runtime -eq '10') { 'FullLengthPlayer-net10-candidate-win-x64' } else { 'FullLengthPlayer-win-x64' }
$out = Join-Path $PSScriptRoot "publish/$package"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& (Join-Path $PSScriptRoot 'scripts/build-icons.ps1')
Write-Host "Publishing .NET $Runtime with SDK $(dotnet --version)"
dotnet publish $project "-p:FlpRuntime=$Runtime" -c Release -r win-x64 --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }
if (!(Test-Path (Join-Path $out 'FullLengthPlayer.exe'))) { throw 'Executable missing.' }
& (Join-Path $PSScriptRoot 'scripts/fetch-mpv.ps1') -Destination $out
& (Join-Path $PSScriptRoot 'scripts/fetch-youtube.ps1') -Destination $out
if (!$SkipSmokeTest) {
    & (Join-Path $PSScriptRoot 'scripts/smoke-window.ps1') -Executable (Join-Path $out 'FullLengthPlayer.exe') -Runtime $Runtime
}
Write-Host "Build available at $out"
