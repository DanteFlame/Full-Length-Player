param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
# Live-service probe is separate from deterministic playback tests: CI IPs may be blocked.
$bin = Join-Path (Split-Path (Resolve-Path $Executable)) 'youtube'
$info = [Diagnostics.ProcessStartInfo]::new((Join-Path $bin 'yt-dlp.exe'))
$info.UseShellExecute = $false; $info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
foreach ($arg in @('--ignore-config','--no-plugin-dirs','--no-cache-dir','--no-playlist','--skip-download','--dump-single-json','--no-progress','--socket-timeout','15','--retries','0','--extractor-retries','0','--js-runtimes',"deno:$(Join-Path $bin 'deno.exe')",'--format','bestvideo+bestaudio/best','--','https://www.youtube.com/watch?v=aqz-KE-bpKQ')) { $info.ArgumentList.Add($arg) }
$p = [Diagnostics.Process]::new(); $p.StartInfo = $info
try {
    $null = $p.Start(); $outTask = $p.StandardOutput.ReadToEndAsync(); $errTask = $p.StandardError.ReadToEndAsync()
    if (!$p.WaitForExit(95000)) { $p.Kill($true); $p.WaitForExit(); $result = 'timeout' }
    else { $result = if ($p.ExitCode -eq 0) { 'extraction succeeded' } else { 'extraction failed' } }
    $rawError = $errTask.GetAwaiter().GetResult()
    # Never publish extractor output. Warnings about age or JS may accompany
    # an access refusal, even when the packaged runtime tests pass.
    $category = if ($result -eq 'timeout') { 'Timeout' }
        elseif ($p.ExitCode -eq 0) { 'Success' }
        elseif ($rawError -match 'not a bot') { 'YouTube sign-in/bot check (live playback unverified)' }
        elseif ($rawError -match 'format is not available') { 'Requested formats unavailable' }
        elseif ($rawError -match 'certificate') { 'Certificate error' }
        elseif ($rawError -match 'JavaScript|deno') { 'JavaScript runtime/challenge error' }
        else { 'Unclassified extraction error' }
    $summary = "Live public YouTube probe: $result`nCategory: $category"
    New-Item -ItemType Directory -Force test-results | Out-Null
    $summary | Set-Content test-results/youtube-probe.txt
    Write-Host $summary
} finally { $p.Dispose() }
