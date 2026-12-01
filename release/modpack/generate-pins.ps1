#requires -Version 5.1
<#
.SYNOPSIS
    Writes release/modpack/pins.txt: the first-party packages of first-party.tsv plus the other
    enabled Thunderstore mods of the Gale source profile, one pinned dependency per line. A
    first-party package the profile also holds takes the first-party.tsv version.
#>
param(
    [string]$DatabasePath = (Join-Path $env:APPDATA 'com.kesomannen.gale\data.sqlite3'),
    [string]$ProfileName,
    [string]$RepoRoot = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PackShared.ps1')

$packDir = Join-Path $RepoRoot 'release\modpack'
$pack = Read-Pack -Root $RepoRoot
if (-not $ProfileName) { $ProfileName = [string]$pack.sourceProfile }
$namespace = [string]$pack.namespace
$excluded = @($pack.excluded | ForEach-Object { [string]$_ })

$firstParty = @{}
$pins = [System.Collections.Generic.List[string]]::new()
foreach ($row in @(Read-FirstParty -Root $RepoRoot)) {
    $firstParty[$row.Key] = $row
    $pins.Add("$($row.Key)-$($row.VersionText)")
}
$firstPartyCount = $pins.Count

$enabledCount = 0
$disabledCount = 0
$excludedCount = 0
$alsoInProfileCount = 0
$seen = @{}
foreach ($mod in @(Get-GaleProfileMods -DatabasePath $DatabasePath -ProfileName $ProfileName)) {
    if (-not $mod.Enabled) { $disabledCount++; continue }
    if ($mod.Backend -ne 'Thunderstore') { Write-Warning "Skipping enabled $($mod.Backend) mod: $(if ($mod.Backend -eq 'Local') { $mod.Name } else { $mod.FullName })"; continue }
    $pin = ConvertTo-Pin $mod.FullName
    if ($null -eq $pin) { throw "Gale profile entry is not a Namespace-Name-x.y.z pin: $($mod.FullName)" }
    if ($pin.Namespace -ieq $namespace -and $excluded -contains $pin.Name) { $excludedCount++; continue }
    if ($firstParty.ContainsKey($pin.Key)) {
        $alsoInProfileCount++
        $row = $firstParty[$pin.Key]
        if ($row.VersionText -ne $pin.VersionText) { Write-Host "first-party $($pin.Name): profile has $($pin.VersionText), pin $($row.VersionText)" }
        continue
    }
    if ($seen.ContainsKey($pin.Key)) { throw "Two pins of one package: $($seen[$pin.Key]) and $($mod.FullName)" }
    $seen[$pin.Key] = $mod.FullName
    $pins.Add($mod.FullName)
    $enabledCount++
}

$body = $pins.ToArray()
[Array]::Sort($body, [System.StringComparer]::OrdinalIgnoreCase)
$lines = @(
    "# Pins for $namespace-$($pack.name), written by release/modpack/generate-pins.ps1.",
    "# Source: Gale profile '$ProfileName': $enabledCount enabled Thunderstore mods, $disabledCount disabled left out; $firstPartyCount first-party packages from first-party.tsv.",
    "# Generated: $([DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ', [Globalization.CultureInfo]::InvariantCulture))"
) + $body
[System.IO.File]::WriteAllText((Join-Path $packDir 'pins.txt'), (($lines -join "`r`n") + "`r`n"), [System.Text.UTF8Encoding]::new($false))

Write-Host "Pins: $enabledCount enabled, $disabledCount disabled left out, $excludedCount excluded, $alsoInProfileCount first-party also in profile, $firstPartyCount first-party, $($body.Count) total."
