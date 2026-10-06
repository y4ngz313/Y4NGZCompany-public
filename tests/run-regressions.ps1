[CmdletBinding()]
param(
    [Alias('Name')][string[]]$Suite = @('all'),
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string[]]$Arguments = @(),
    [switch]$List,
    [switch]$IncludeExternal
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$externalReasons = @{
    CoreTypeCompatibilityRegression = 'requires a built Y4NGZCore.dll and one or more consumer DLL paths'
    LategameUpgradesCompatRegression = 'requires a LategameUpgrades.dll path or an installed Gale copy'
    BlacksiteDavitChecks = 'requires Unity 2022.3 and the local Blacksite ship bundle'
    BlacksiteLandingCombatChecks = 'requires Unity 2022.3 and local Blacksite bundles'
    PayloadCartPhysicsChecks = 'requires Unity 2022.3'
    PayloadPushArmChecks = 'requires a built Y4NGZCompany.dll path (pass it with -Arguments)'
    CctvSquadPingChecks = 'requires Unity 2022.3 (HDRP), a graphics device, the local outline and night-vision bundles, Debug-built LethalCCTV/Y4NGZCore, the installed game and the Gale profile'
    CctvSpawnChecks = 'requires Unity 2022.3.62f2, the ripped vanilla project (LethalModAssets_v2), Python, Debug-built LethalCCTV/Y4NGZCore, the installed game and the Gale profile'
    TakeoverAudioNativeChecks = 'requires Unity 2022.3, ffmpeg, the installed game, the Gale profile BepInEx core, and explicit -MonitorAssembly/-CoreAssembly/-ProjectDirectory (outside the repository)/-Label; full coverage needs -Interactive (batch mode BLOCKS the picture-video rows E5/E6/E8/E10)'
}

$projects = Get-ChildItem -LiteralPath $PSScriptRoot -Directory |
    ForEach-Object {
        $project = Get-ChildItem -LiteralPath $_.FullName -Filter '*.csproj' -File | Select-Object -First 1
        if ($project) {
            [pscustomobject]@{ Name = $_.Name; Kind = 'dotnet'; Path = $project.FullName }
        }
        else {
            $script = Get-ChildItem -LiteralPath $_.FullName -Filter 'run.ps1' -File | Select-Object -First 1
            if ($script) { [pscustomobject]@{ Name = $_.Name; Kind = 'powershell'; Path = $script.FullName } }
        }
    } | Sort-Object Name

if ($List) {
    foreach ($entry in $projects) {
        $suffix = if ($externalReasons.ContainsKey($entry.Name)) { " [external: $($externalReasons[$entry.Name])]" } else { '' }
        Write-Output "$($entry.Name)$suffix"
    }
    exit 0
}

$requested = @($Suite | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$runAll = $requested.Count -eq 1 -and $requested[0] -ieq 'all'
if ($runAll) {
    $selected = @($projects | Where-Object { -not $externalReasons.ContainsKey($_.Name) })
    $skipped = @($projects | Where-Object { $externalReasons.ContainsKey($_.Name) })
}
else {
    $selected = foreach ($name in $requested) {
        $match = @($projects | Where-Object Name -IEQ $name)
        if ($match.Count -ne 1) { throw "Unknown regression suite '$name'. Run with -List to see valid names." }
        $match[0]
    }
    $skipped = @()
}
$selected = @($selected)
$skipped = @($skipped)

foreach ($entry in $selected) {
    if ($externalReasons.ContainsKey($entry.Name) -and -not $IncludeExternal) {
        throw "$($entry.Name) $($externalReasons[$entry.Name]). Pass -IncludeExternal and supply its required -Arguments."
    }
}

$stampPath = Join-Path $repoRoot '.claude/regression-stamp.local.json'
Remove-Item -LiteralPath $stampPath -Force -ErrorAction SilentlyContinue

$gitCommon = (& git -C $repoRoot rev-parse --path-format=absolute --git-common-dir).Trim()
$canonicalRepo = Split-Path -Parent $gitCommon
$workspaceRoot = [IO.Path]::GetFullPath((Join-Path $canonicalRepo '../..'))
$upgrades = Join-Path $workspaceRoot 'Upgrades/Y4NGZUpgrades'
$interactions = Join-Path $workspaceRoot 'Interactions/Y4NGZInteractions/src/Y4NGZInteractions/Y4NGZInteractions.csproj'
if (-not $env:UpgradesRepo -and (Test-Path -LiteralPath $upgrades)) { $env:UpgradesRepo = $upgrades }
if (-not $env:Y4NGZInteractionsProject -and (Test-Path -LiteralPath $interactions)) { $env:Y4NGZInteractionsProject = $interactions }

$failures = [Collections.Generic.List[string]]::new()
$started = Get-Date
foreach ($entry in $selected) {
    Write-Host "`n=== $($entry.Name) ===" -ForegroundColor Cyan
    Push-Location $repoRoot
    try {
        if ($entry.Kind -eq 'dotnet') {
            $commandArgs = @('run', '--project', $entry.Path, '-c', $Configuration)
            if ($Arguments.Count -gt 0) { $commandArgs += '--'; $commandArgs += $Arguments }
            & dotnet @commandArgs
        }
        else {
            & powershell -NoProfile -ExecutionPolicy Bypass -File $entry.Path @Arguments
        }
        if ($LASTEXITCODE -ne 0) { $failures.Add("$($entry.Name) (exit $LASTEXITCODE)") }
    }
    catch {
        $failures.Add("$($entry.Name) ($($_.Exception.Message))")
    }
    finally {
        Pop-Location
    }
}

foreach ($entry in $skipped) {
    Write-Host "SKIP $($entry.Name): $($externalReasons[$entry.Name])" -ForegroundColor Yellow
}

$elapsed = (Get-Date) - $started
if ($failures.Count -gt 0) {
    Write-Error "Regression failure(s): $($failures -join '; ')"
    exit 1
}

$stamp = [ordered]@{
    completedAt = (Get-Date).ToUniversalTime().ToString('o')
    branch = (& git -C $repoRoot branch --show-current).Trim()
    commit = (& git -C $repoRoot rev-parse --short HEAD).Trim()
    configuration = $Configuration
    suites = @($selected | ForEach-Object Name)
    skipped = @($skipped | ForEach-Object Name)
    durationSeconds = [Math]::Round($elapsed.TotalSeconds, 1)
}
$stamp | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $stampPath -Encoding UTF8
Write-Host "`nPASS: $($selected.Count) suite(s) in $([Math]::Round($elapsed.TotalSeconds, 1))s. Stamp: $stampPath" -ForegroundColor Green
