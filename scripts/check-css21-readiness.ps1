# Decides css21ProfileReady for the current tree: runs the complete screen matrix through the
# upstream `wpt serve`, the unit suite, and the profile with --require-css-ready over exactly
# those reports. Exits 0 only when CSS 2.1 is ready on this one build identity.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-css21-readiness.ps1 [-ShardCount 8]
#
# -ReportOnly prints the verdict and its blockers without failing. The working tree must not
# change during the run: every report carries the hash of all files Git sees.

param(
    [int]$ShardCount = 0,
    [string]$Framework = 'net8.0',
    [switch]$ReportOnly
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'Lite.Conformance\artifacts'
$started = Get-Date

& (Join-Path $PSScriptRoot 'run-css21-baseline.ps1') -ShardCount $ShardCount -StartWptServe -Framework $Framework
$shards = @(Get-ChildItem $artifacts -Filter 'css21-full-screen-*-of-*.json' | Where-Object { $_.LastWriteTime -gt $started })
if ($shards.Count -eq 0) { throw 'The matrix wrote no reports.' }

# A failing unit elsewhere does not decide CSS readiness; the mapped tests are read from the report.
$units = Join-Path $artifacts 'unit-results.json'
Remove-Item $units -Force -ErrorAction SilentlyContinue
Push-Location $repo
try {
    & dotnet run --project (Join-Path $repo 'Lite.Tests\Lite.Tests.csproj') -c Release --framework $Framework --no-build -- --report $units
    if (-not (Test-Path $units)) { throw 'The unit suite wrote no report.' }
    $arguments = @('--suite', 'profile', '--report', (Join-Path $artifacts 'css21-readiness.json'), '--evidence', $units)
    foreach ($shard in $shards) { $arguments += @('--evidence', $shard.FullName) }
    if (-not $ReportOnly) { $arguments += '--require-css-ready' }
    & dotnet run --project (Join-Path $repo 'Lite.Conformance\Lite.Conformance.csproj') -c Release --framework $Framework --no-build -- @arguments
    $verdict = $LASTEXITCODE
} finally { Pop-Location }
$report = Get-Content (Join-Path $artifacts 'css21-readiness.json') -Raw | ConvertFrom-Json
Write-Host "css21ProfileReady=$($report.css21ProfileReady); blockers: $(@($report.css21ScreenBlockers).Count)"
@($report.css21ScreenBlockers) | Select-Object -First 40 | ForEach-Object { Write-Host "  $_" }
exit $verdict
