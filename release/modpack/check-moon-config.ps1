<#
.SYNOPSIS
    Checks the moon rows of release/modpack/config-values.tsv (constellations, LunarConfig monster lists,
    weather whitelists, unlock ladder) against release/modpack/moons/{chart,spread,weather,vanilla}.tsv, its
    contract spread, escalation switches and fuel switches against moons/contracts.tsv and the MoonContractType enum,
    and its free travel prices, quota pace and takeover rewards against moons/economy.tsv, its unlock schedule and takeover text against moons/ladder.tsv,
    its added interiors against moons/interiors.tsv, its XP amounts against moons/xp.tsv, the WeatherRegistry selection rows,
    and the BepInEx.cfg Chainloader row that keeps plugins alive.
.DESCRIPTION
    Prints one line per failure as "RULE <id>: <message>" and exits 1 on any failure, 0 otherwise; exit 2
    when an input file cannot be read. Rules R1-R26 are described in docs/WORKFLOW_THUNDERSTORE_RELEASE.md, sections
    "Moon config: constellations, monsters, weather", "Contracts, escalations and fuel", "Economy: free travel, quota pace and takeover rewards"
    and "Balance: weather, XP and interiors".
.PARAMETER ConfigValuesPath
    The shipped values file. Default: release/modpack/config-values.tsv next to this script.
.PARAMETER MoonDataDir
    The folder holding chart.tsv, spread.tsv, weather.tsv, vanilla.tsv, contracts.tsv, economy.tsv, ladder.tsv, interiors.tsv and xp.tsv. Default: release/modpack/moons.
#>
[CmdletBinding()]
param(
    [string]$ConfigValuesPath,
    [string]$MoonDataDir
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfigValuesPath) { $ConfigValuesPath = Join-Path $PSScriptRoot 'config-values.tsv' }
if (-not $MoonDataDir) { $MoonDataDir = Join-Path $PSScriptRoot 'moons' }

. (Join-Path $PSScriptRoot 'PackShared.ps1')

$failures = [Collections.Generic.List[string]]::new()
function Add-Failure([string]$Rule, [string]$Message) { $failures.Add("RULE ${Rule}: $Message") }

function Read-MoonTsv([string]$Name, [string[]]$Columns) {
    $path = Join-Path $MoonDataDir $Name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$Name not found in $MoonDataDir" }
    $lines = [IO.File]::ReadAllLines($path)
    if ($lines.Count -eq 0 -or $lines[0] -cne ($Columns -join "`t")) { throw "$Name needs the header $($Columns -join ', ') (tab separated)" }
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -eq '') { continue }
        $cells = $lines[$i].Split("`t")
        if ($cells.Count -ne $Columns.Count) { throw "$Name line $($i + 1): expected $($Columns.Count) tab-separated columns, found $($cells.Count)" }
        $row = [ordered]@{}
        for ($c = 0; $c -lt $Columns.Count; $c++) { $row[$Columns[$c]] = $cells[$c] }
        [pscustomobject]$row
    }
}

try {
    $rows = @(Read-ConfigValues -Path $ConfigValuesPath)
    $chart = @(Read-MoonTsv 'chart.tsv' @('tier', 'seat', 'moon', 'label', 'lunar_section', 'planet_name', 'author_step'))
    $spread = @(Read-MoonTsv 'spread.tsv' @('monster', 'list', 'home_tiers', 'author_steps', 'owner', 'owner_default'))
    $weather = @(Read-MoonTsv 'weather.tsv' @('weather', 'tiers', 'author_blacklist', 'default_weight'))
    $vanilla = @(Read-MoonTsv 'vanilla.tsv' @('moon', 'list', 'enemy', 'weight'))
    $contracts = @(Read-MoonTsv 'contracts.tsv' @('tier', 'contract', 'weight'))
    $economy = @(Read-MoonTsv 'economy.tsv' @('file', 'section', 'key', 'value', 'ships'))
    $ladder = @(Read-MoonTsv 'ladder.tsv' @('quota', 'tier', 'name', 'dialogue_sha256'))
    $interiors = @(Read-MoonTsv 'interiors.tsv' @('moon', 'author', 'added'))
    $xp = @(Read-MoonTsv 'xp.tsv' @('key', 'default'))
    $enumPath = Join-Path $PSScriptRoot '../../src/Y4NGZCompany/Contracts/_Shared/MoonContractType.cs'
    if (-not (Test-Path -LiteralPath $enumPath -PathType Leaf)) { throw "MoonContractType.cs not found at $enumPath" }
    $enumText = [Regex]::Replace([IO.File]::ReadAllText($enumPath), '//[^\r\n]*', '')
    $enumBody = [Regex]::Match($enumText, 'enum\s+MoonContractType\b[^{]*\{(?<body>[^}]*)\}')
    if (-not $enumBody.Success) { throw 'MoonContractType.cs has no enum MoonContractType' }
    $contractTypes = @([Regex]::Matches($enumBody.Groups['body'].Value, '(?m)^\s*(?<name>[A-Za-z_]\w*)\s*(=|,|$)') | ForEach-Object { $_.Groups['name'].Value })
    if ($contractTypes.Count -eq 0) { throw 'MoonContractType.cs enum MoonContractType has no members' }
}
catch {
    Write-Output "INPUT: $($_.Exception.Message)"
    exit 2
}

$moonsFile = 'LunarConfig/LunarConfigMoons.cfg'
$centralFile = 'LunarConfigCentral.cfg'
$constellationsFile = 'com.github.darmuh.LethalConstellations.cfg'
$generatedFile = 'LethalConstellations_Generated.cfg'
$takeoverFile = 'com.y4ngz.company.monitortakeover.cfg'
$companyFile = 'com.y4ngz.company.cfg'
$shipSystemsFile = 'com.y4ngz.company.shipsystems.cfg'
$bepInExFile = 'BepInEx.cfg'
$listKeys = [ordered]@{ inside = 'Spawnable Interior Enemies'; outside = 'Spawnable Outside Enemies'; daytime = 'Spawnable Daytime Enemies' }
$allowedMoonKeys = @('Configure Content', 'Risk Level', 'Route Price', 'Possible Interiors') + @($listKeys.Values)

# The economy keys: a config row is an economy row when its file matches and its section and key match one of the patterns (-like, case-insensitive).
$economyKeys = @(
    @{ File = $generatedFile; Section = 'Constellation *'; Keys = @('* constellationPrice', '* One-Time Purchase') }
    @{ File = $generatedFile; Section = 'Moons'; Keys = @('* Price') }
    @{ File = $moonsFile; Section = '*'; Keys = @('Route Price') }
    @{ File = $companyFile; Section = 'Quota'; Keys = @('*') }
    @{ File = $takeoverFile; Section = '*'; Keys = @('GrantGroupCredits', 'GrantTokensPerPlayer', 'DeadlineDays') }
    @{ File = 'darmuh.TerminalStuff.cfg'; Section = '*'; Keys = @('StartingCreds') }
    @{ File = 'Y4NGZUpgrades.cfg'; Section = '*'; Keys = @('* - Prices - *', 'Appearance Prices - *', 'Emote Prices by Rarity - *', 'Promotion Token Rewards - *', 'Token Coins - *') }
    @{ File = 'LunarConfig/LunarConfigItems.cfg'; Section = '*'; Keys = @('Cost') }
    @{ File = 'LunarConfig/LunarConfigUnlockables.cfg'; Section = '*'; Keys = @('Cost') }
    @{ File = $shipSystemsFile; Section = 'Ship Upgrades'; Keys = @('* Price') }
    @{ File = 'com.y4ngz.betterarmory.cfg'; Section = '*'; Keys = @('Shop Price', 'Shop Price Multiplier') }
    @{ File = 'com.malco.lethalcompany.moreshipupgrades.cfg'; Section = '*'; Keys = @('*Price*') }
    @{ File = 'FlipMods.TooManyEmotes.cfg'; Section = 'Emote Store'; Keys = @('*') }
)
function Test-EconomyRow($Row) {
    foreach ($pattern in $economyKeys) {
        if ($Row.File -ine $pattern.File -or $Row.Section -notlike $pattern.Section) { continue }
        foreach ($keyPattern in $pattern.Keys) { if ($Row.Key -like $keyPattern) { return $true } }
    }
    return $false
}

# Rows by file, section and key; every name compares case-insensitively (hashtable keys do). A second row that differs only in
# the case of its section or key is the same setting: it must repeat the first row's value, else the rule that reads the file fails.
# Values compare case-insensitively (tiers, moons, monster names) except a Risk Level, which is exact like the chart label.
$ruleOfFile = @{ $constellationsFile = 'R1'; $generatedFile = 'R1'; $moonsFile = 'R3'; $centralFile = 'R3'; 'mrov.WeatherRegistry.cfg' = 'R8'; $takeoverFile = 'R12'; $companyFile = 'R14'; $shipSystemsFile = 'R16'; $bepInExFile = 'R23' }
$index = @{}
foreach ($row in $rows) {
    $id = "$($row.File)`t$($row.Section)`t$($row.Key)"
    if (-not $index.ContainsKey($id)) { $index[$id] = $row; continue }
    $first = $index[$id]
    $rule = if ($row.File -ieq $companyFile -and $row.Section -ieq 'Escalations') { 'R15' } elseif (Test-EconomyRow $row) { 'R17' } else { $ruleOfFile[$row.File] }
    if (-not $rule) { continue }
    $differs = if ($row.Key -ieq 'Risk Level') { $first.Value -cne $row.Value } else { $first.Value -ine $row.Value }
    if ($differs) { Add-Failure $rule "$($row.File) line $($row.Line) repeats line $($first.Line) ([$($row.Section)] $($row.Key)) with another value" }
}
function Get-Row([string]$File, [string]$Section, [string]$Key) {
    $found = $index["$File`t$Section`t$Key"]
    if ($found) { $found }
}
function Get-FileRows([string]$File) { @($rows | Where-Object { $_.File -ieq $File }) }
function Split-List([string]$Text, [string]$Separator) {
    @($Text.Split($Separator) | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' })
}

$tiers = @($chart | ForEach-Object { $_.tier } | Select-Object -Unique)
$seated = @($chart | Where-Object { $_.seat -match '^\d+$' })
$hidden = @($chart | Where-Object { $_.seat -ceq 'hidden' })
$seatedSections = @{}
foreach ($moon in $seated) { $seatedSections[$moon.lunar_section] = $moon }

# --- R1 constellations --------------------------------------------------------------------------------------
$list = Get-Row $constellationsFile 'Setup' 'ConstellationList'
if (-not $list) { Add-Failure 'R1' "$constellationsFile [Setup] ConstellationList is missing" }
elseif ((@(Split-List $list.Value ',') -join ',') -ine ($tiers -join ',')) {
    Add-Failure 'R1' "ConstellationList is '$($list.Value)'; the chart's tiers in order are '$($tiers -join ',')'"
}
foreach ($moon in $chart) {
    $row = Get-Row $generatedFile 'Moons' "$($moon.moon) Constellation"
    if (-not $row) { Add-Failure 'R1' "$generatedFile [Moons] has no '$($moon.moon) Constellation' row" }
    elseif ($row.Value -ine $moon.tier) { Add-Failure 'R1' "$($moon.moon) is in constellation '$($row.Value)' but the chart says '$($moon.tier)'" }
}
foreach ($tier in $tiers) {
    $first = @($seated | Where-Object { $_.tier -ieq $tier -and $_.seat -eq '1' })
    $default = Get-Row $generatedFile "Constellation $tier" "$tier defaultMoon"
    if (-not $default) { Add-Failure 'R1' "$generatedFile [Constellation $tier] has no '$tier defaultMoon' row" }
    elseif ($first.Count -ne 1 -or $default.Value -ine $first[0].moon) { Add-Failure 'R1' "$tier defaultMoon is '$($default.Value)'; its seat 1 is '$(@($first | ForEach-Object { $_.moon }) -join ',')'" }
    $price = Get-Row $generatedFile "Constellation $tier" "$tier constellationPrice"
    if (-not $price) { Add-Failure 'R1' "$generatedFile [Constellation $tier] has no '$tier constellationPrice' row" }
    elseif ($price.Value -notmatch '^\d+$') { Add-Failure 'R1' "$tier constellationPrice must be a non-negative integer: '$($price.Value)'" }
}
$manual = Get-Row $constellationsFile 'Setup' 'ManualSetupListing'
if (-not $manual) { Add-Failure 'R1' "$constellationsFile [Setup] ManualSetupListing is missing" }
else {
    $fromManual = @{}
    foreach ($segment in (Split-List $manual.Value ';')) {
        $cut = $segment.IndexOf(':')
        if ($cut -lt 1) { Add-Failure 'R1' "ManualSetupListing segment '$segment' is not Tier:moon,moon"; continue }
        $tier = $segment.Substring(0, $cut).Trim()
        foreach ($name in (Split-List $segment.Substring($cut + 1) ',')) {
            if ($fromManual.ContainsKey($name.ToLowerInvariant())) { Add-Failure 'R1' "ManualSetupListing puts '$name' in two constellations" }
            $fromManual[$name.ToLowerInvariant()] = $tier
        }
    }
    $fromGenerated = @{}
    foreach ($row in @(Get-FileRows $generatedFile | Where-Object { $_.Section -ieq 'Moons' })) {
        if ($row.Key -notmatch '^(?<m>.+) Constellation$') { continue }
        $fromGenerated[$Matches['m'].ToLowerInvariant()] = $row.Value
    }
    foreach ($name in @(@($fromManual.Keys) + @($fromGenerated.Keys) | Sort-Object -Unique)) {
        if (-not $fromGenerated.ContainsKey($name)) { Add-Failure 'R1' "ManualSetupListing has '$name' but $generatedFile [Moons] does not" }
        elseif (-not $fromManual.ContainsKey($name)) { Add-Failure 'R1' "$generatedFile [Moons] has '$name' but ManualSetupListing does not" }
        elseif ($fromManual[$name] -ine $fromGenerated[$name]) { Add-Failure 'R1' "ManualSetupListing puts '$name' in '$($fromManual[$name])'; $generatedFile says '$($fromGenerated[$name])'" }
    }
}

# --- R2 labels ----------------------------------------------------------------------------------------------
foreach ($moon in $seated) {
    $row = Get-Row $moonsFile $moon.lunar_section 'Risk Level'
    if (-not $row) { Add-Failure 'R2' "[$($moon.lunar_section)] has no Risk Level row" }
    elseif ($row.Value -cne $moon.label) { Add-Failure 'R2' "$($moon.moon) Risk Level is '$($row.Value)'; the chart label is '$($moon.label)'" }
}

# --- R3 LunarConfig footprint -------------------------------------------------------------------------------
foreach ($moon in $seated) {
    $row = Get-Row $moonsFile $moon.lunar_section 'Configure Content'
    if (-not $row -or $row.Value -ine 'true') { Add-Failure 'R3' "[$($moon.lunar_section)] must have Configure Content = true (a moon left off keeps the startup copy)" }
}
foreach ($row in (Get-FileRows $moonsFile)) {
    if ($allowedMoonKeys -notcontains $row.Key) { Add-Failure 'R3' "$moonsFile line $($row.Line): key '$($row.Key)' is not one LunarConfig may apply (only Configure Content, Risk Level, Route Price, Possible Interiors and the three Spawnable * Enemies lists)" }
    if (-not $seatedSections.ContainsKey($row.Section)) { Add-Failure 'R3' "$moonsFile line $($row.Line): section [$($row.Section)] is not a seated moon" }
}
$moonSwitches = @('Display Name', 'Description', 'Is Hidden? & Is Locked?', 'Can Spawn Shrouds?', 'Can Be Challenge Moon?', 'Has Time?', 'Time Multiplier',
    'Daytime Probability Range', 'Daytime Curve', 'Max Daytime Power', 'Interior Probability Range', 'Interior Curve', 'Max Interior Power', 'Max Interior Diversity',
    'Outside Probability Range', 'Outside Curve', 'Max Outside Power', 'Max Outside Diversity', 'Min Scrap', 'Max Scrap', 'Interior Multiplier', 'Value Multiplier',
    'Amount Multiplier', 'Spawnable Scrap', 'Tags', 'LLL Tags', 'Catalogue Index')
foreach ($key in $moonSwitches) {
    $row = Get-Row $centralFile 'Enabled Moon Settings' $key
    if (-not $row -or $row.Value -ine 'false') { Add-Failure 'R3' "$centralFile [Enabled Moon Settings] $key must be false" }
}
# Route Price is the switch this pack turns on for free travel: DawnLib resets a LunarConfig-managed moon's route price to the author's
# unless LunarConfig replaces it, so the moon rows' Route Price 0 holds only with the switch on.
$routeSwitch = Get-Row $centralFile 'Enabled Moon Settings' 'Route Price'
if (-not $routeSwitch -or $routeSwitch.Value -ine 'true') { Add-Failure 'R3' "$centralFile [Enabled Moon Settings] Route Price must be true (DawnLib would reset every moon's route price to the author's)" }
# Possible Interiors is the switch that lets the moon rows add interiors: DawnLib picks from its own weight table, and LunarConfig rebuilds
# that table from the moon lists only with the switch on.
$interiorsSwitch = Get-Row $centralFile 'Enabled Moon Settings' 'Possible Interiors'
if (-not $interiorsSwitch -or $interiorsSwitch.Value -ine 'true') { Add-Failure 'R3' "$centralFile [Enabled Moon Settings] Possible Interiors must be true (LunarConfig would not apply the added interiors)" }
foreach ($section in 'Enabled Weather Injection Settings', 'Enabled Dungeon Injection Settings', 'Enabled Tag Injection Settings') {
    $row = Get-Row $centralFile $section 'Spawnable Scrap'
    if (-not $row -or $row.Value -ine 'false') { Add-Failure 'R3' "$centralFile [$section] Spawnable Scrap must be false (all four Spawnable Scrap switches go off together, else scrap is rebuilt from an empty moon list)" }
}
foreach ($key in (@('Risk Level') + @($listKeys.Values))) {
    $row = Get-Row $centralFile 'Enabled Moon Settings' $key
    if ($row -and $row.Value -ieq 'false') { Add-Failure 'R3' "$centralFile [Enabled Moon Settings] $key must not be false (LunarConfig has to apply it)" }
}
foreach ($row in (Get-FileRows $centralFile | Where-Object { @('Offset Time', 'Min Scrap Total', 'Max Scrap Total') -contains $_.Key -and $_.Value -ieq 'true' })) {
    Add-Failure 'R3' "$centralFile [$($row.Section)] $($row.Key) must not be true"
}

# --- R4 pack monsters and R5 home tiers ---------------------------------------------------------------------
# $lists[moon][list] is name -> weight for every seated moon; a list that does not parse reports once and keeps its good entries.
$lists = @{}
$knownMonsters = @{}
foreach ($entry in $spread) { $knownMonsters["$($entry.list)`t$($entry.monster)"] = $entry }
foreach ($row in (Get-FileRows $moonsFile)) {
    $listName = @($listKeys.Keys | Where-Object { $listKeys[$_] -ieq $row.Key })
    if ($listName.Count -ne 1) { continue }
    $listName = $listName[0]
    $weights = [ordered]@{}
    foreach ($item in (Split-List $row.Value ',')) {
        if ($item -notmatch '^(?<n>.+):(?<w>\d+)$') { Add-Failure 'R4' "$moonsFile line $($row.Line): '$item' is not Name:weight with an integer weight of 0 or more"; continue }
        $name = $Matches['n'].Trim()
        if ($weights.Contains($name)) { Add-Failure 'R4' "$moonsFile line $($row.Line): '$name' is listed twice"; continue }
        $weights[$name] = [int]$Matches['w']
        if (-not $knownMonsters.ContainsKey("$listName`t$name")) { Add-Failure 'R4' "$moonsFile line $($row.Line): '$name' is not a $listName monster in spread.tsv (LunarConfig would warn and skip it)" }
    }
    if (-not $lists.ContainsKey($row.Section)) { $lists[$row.Section] = @{} }
    $lists[$row.Section][$listName] = $weights
}
function Get-ListWeights($Moon, [string]$ListName) {
    if ($lists.ContainsKey($Moon.lunar_section) -and $lists[$Moon.lunar_section].ContainsKey($ListName)) { return $lists[$Moon.lunar_section][$ListName] }
    return @{}
}
foreach ($entry in ($spread | Where-Object { $_.home_tiers -ine 'owner' })) {
    $weighted = @($seated | Where-Object { (Get-ListWeights $_ $entry.list)[$entry.monster] -gt 0 })
    if ($weighted.Count -eq 0) { Add-Failure 'R4' "$($entry.monster) ($($entry.list)) is owned by LunarConfig but has no weight above 0 on any seated moon's list" }
}

function Get-HalfwayWeight([int]$A, [int]$B) { [int][Math]::Floor(($A + $B) / 2.0 + 0.5) }   # half up; [Math]::Round would round 22.5 to 22
foreach ($entry in ($spread | Where-Object { $_.home_tiers -ine 'author' -and $_.home_tiers -ine 'owner' })) {
    $steps = @(Split-List $entry.author_steps ',')
    if ($steps.Count -ne 6 -or @($steps | Where-Object { $_ -notmatch '^\d+$' }).Count -gt 0) { Add-Failure 'R5' "$($entry.monster) ($($entry.list)): author_steps must be six integers: '$($entry.author_steps)'"; continue }
    $s = @($steps | ForEach-Object { [int]$_ })
    $homes = Split-List $entry.home_tiers ','
    foreach ($moon in $seated) {
        $actual = Get-ListWeights $moon $entry.list
        $present = $actual.Contains($entry.monster)
        if ($homes -notcontains $moon.tier) {
            if ($present) { Add-Failure 'R5' "$($entry.monster) is on $($moon.moon)'s $($entry.list) list but $($moon.tier) is not a home tier ($($entry.home_tiers))" }
            continue
        }
        $p = [array]::IndexOf($tiers, $moon.tier)
        if ($moon.author_step -ne '') { $expected = $s[[int]$moon.author_step] }
        else {
            $expected = switch ($p) {
                0 { $s[1] }
                1 { Get-HalfwayWeight $s[1] $s[2] }
                2 { Get-HalfwayWeight $s[2] $s[3] }
                3 { Get-HalfwayWeight $s[3] $s[4] }
                4 { $s[4] }
                5 { $s[5] }
                default { $null }
            }
        }
        if ($null -eq $expected) { Add-Failure 'R5' "$($moon.moon): tier position $p has no weight rule"; continue }
        if (-not $present) { Add-Failure 'R5' "$($entry.monster) is missing from $($moon.moon)'s $($entry.list) list (expected $expected)" }
        elseif ($actual[$entry.monster] -ne $expected) { Add-Failure 'R5' "$($entry.monster) on $($moon.moon)'s $($entry.list) list is $($actual[$entry.monster]); the rule gives $expected" }
    }
}

# --- R6 distinct pools --------------------------------------------------------------------------------------
foreach ($tier in $tiers) {
    $seen = @{}
    foreach ($moon in ($seated | Where-Object { $_.tier -ieq $tier })) {
        $weights = Get-ListWeights $moon 'inside'
        $signature = (@($weights.Keys | ForEach-Object { "$($_.ToLowerInvariant()):$($weights[$_])" } | Sort-Object) -join ',')
        if ($seen.ContainsKey($signature)) { Add-Failure 'R6' "$($moon.moon) and $($seen[$signature]) in $tier have the same inside list" }
        else { $seen[$signature] = $moon.moon }
    }
}

# --- R7 single weight owner ---------------------------------------------------------------------------------
foreach ($row in $rows) {
    $competing = ($row.File -like 'y4ngz.lethalcompany.*.cfg' -and @('MoonWeightOverrides', 'SpawnWeightMultiplier', 'MoonOverrides') -contains $row.Key) -or
        ($row.File -like 'me.biodiversity.*.cfg' -and $row.Key -match 'Rarity(Stormy)?$') -or
        ($row.File -ieq 'Scopophobia.cfg' -and $row.Key -ieq 'SpawnWeight')
    if ($competing) { Add-Failure 'R7' "$($row.File) line $($row.Line): [$($row.Section)] $($row.Key) would set a monster weight a second time; LunarConfig owns it" }
}
foreach ($entry in ($spread | Where-Object { $_.home_tiers -ieq 'owner' })) {
    foreach ($section in $lists.Keys) {
        foreach ($listName in $lists[$section].Keys) {
            if ($lists[$section][$listName].Contains($entry.monster)) { Add-Failure 'R7' "$($entry.monster) is placed by $($entry.owner) and must not be on the $listName list of [$section]" }
        }
    }
}

# --- R8 weather ---------------------------------------------------------------------------------------------
foreach ($entry in $weather) {
    $section = "Modded Weather: $($entry.weather)"
    $filtering = Get-Row 'mrov.WeatherRegistry.cfg' $section 'Filtering option'
    $filter = Get-Row 'mrov.WeatherRegistry.cfg' $section 'Level filter'
    if (-not $filtering -or $filtering.Value -ine 'true') { Add-Failure 'R8' "[$section] Filtering option must be true" }
    if (-not $filter) { Add-Failure 'R8' "[$section] has no Level filter row"; continue }
    $homes = Split-List $entry.tiers ','
    $blocked = @(Split-List $entry.author_blacklist ',' | ForEach-Object { $_.ToLowerInvariant() })
    $expected = @($seated | Where-Object { $homes -contains $_.tier -and $_.author_step -eq '' -and $blocked -notcontains $_.moon.ToLowerInvariant() } | ForEach-Object { $_.moon.ToLowerInvariant() })
    $actual = @(Split-List $filter.Value ';' | ForEach-Object { $_.ToLowerInvariant() })
    $extra = @($actual | Where-Object { $expected -notcontains $_ })
    $missing = @($expected | Where-Object { $actual -notcontains $_ })
    if ($extra.Count -gt 0) { Add-Failure 'R8' "[$section] Level filter has moons outside its tiers, blacklisted or vanilla: $($extra -join ', ')" }
    if ($missing.Count -gt 0) { Add-Failure 'R8' "[$section] Level filter is missing: $($missing -join ', ')" }
}

# --- R9 hidden moons ----------------------------------------------------------------------------------------
foreach ($moon in $hidden) {
    $row = Get-Row $generatedFile 'Moons' "$($moon.moon) Stay Hidden"
    if (-not $row -or $row.Value -ine 'true') { Add-Failure 'R9' "$generatedFile [Moons] '$($moon.moon) Stay Hidden' must be true" }
    foreach ($section in @(Get-FileRows $moonsFile | ForEach-Object { $_.Section } | Select-Object -Unique)) {
        if ($section.StartsWith("$($moon.moon) - ", [StringComparison]::OrdinalIgnoreCase)) { Add-Failure 'R9' "$moonsFile has a section for hidden moon '$($moon.moon)': [$section]" }
    }
}

# --- R10 LethalLevelLoader ----------------------------------------------------------------------------------
foreach ($row in $rows) {
    if ($row.File -like 'LethalLevelLoader*.cfg' -and $row.Key -ieq 'Enable Content Configuration' -and $row.Value -ieq 'true') {
        Add-Failure 'R10' "$($row.File) line $($row.Line): [$($row.Section)] Enable Content Configuration must not be true"
    }
}

# --- R11 UnlockMoons names and R12 tier locks ---------------------------------------------------------------
# MonitorTakeover's MoonKey: drop a leading number and its separator, then keep lowercase letters and digits.
function Get-MoonKey([string]$Text) {
    $text = $Text.Trim()
    if ($text -match '^\d+[-_ ](?<rest>.+)$') { $text = $Matches['rest'].Trim() }
    ([regex]::Replace($text.ToLowerInvariant(), '[^a-z0-9]', ''))
}
function Resolve-ChartMoons([string]$Item) { @($chart | Where-Object { (Get-MoonKey $_.planet_name) -ceq (Get-MoonKey $Item) }) }

$takeoverRows = @(Get-FileRows $takeoverFile)
$quotas = @{}
foreach ($row in $takeoverRows) {
    if ($row.Section -notmatch '^Quota (?<n>\d+)$') { continue }
    if (-not $quotas.ContainsKey($row.Section)) { $quotas[$row.Section] = @{ Number = [int]$Matches['n']; Rows = @{} } }
    $quotas[$row.Section].Rows[$row.Key] = $row
}
foreach ($row in ($takeoverRows | Where-Object { $_.Note -match 'draft' })) {
    Add-Failure 'R12' "$takeoverFile line $($row.Line): [$($row.Section)] $($row.Key) note says draft; the ladder is final"
}
# ladder.tsv is the unlock schedule: the tier each quota opens (blank when none), and so the moons its UnlockMoons holds.
$ladderTierOfQuota = @{}
foreach ($entry in $ladder) { if (-not $ladderTierOfQuota.ContainsKey($entry.quota)) { $ladderTierOfQuota[$entry.quota] = $entry.tier } }
$resolvedBySection = @{}
foreach ($section in $quotas.Keys) {
    $resolved = [Collections.Generic.List[string]]::new()
    if ($quotas[$section].Rows.ContainsKey('UnlockMoons')) {
        $row = $quotas[$section].Rows['UnlockMoons']
        foreach ($item in (Split-List $row.Value ',')) {
            $hits = @(Resolve-ChartMoons $item)
            if ($hits.Count -ne 1) { Add-Failure 'R11' "$takeoverFile line $($row.Line): [$section] UnlockMoons item '$item' resolves to $($hits.Count) chart moons (MoonKey '$(Get-MoonKey $item)'); write the planet name's own key, e.g. '67-2 Vindict'" }
            else { $resolved.Add($hits[0].moon) }
        }
    }
    $resolvedBySection[$section] = $resolved
    $opened = $ladderTierOfQuota["$($quotas[$section].Number)"]
    if (-not $opened) {
        if ($quotas[$section].Rows.ContainsKey('UnlockConstellations') -or $quotas[$section].Rows.ContainsKey('UnlockMoons')) {
            Add-Failure 'R12' "[$section] ships unlock rows; ladder.tsv opens no tier at quota $($quotas[$section].Number)"
        }
    }
    else {
        $openedMoons = @($chart | Where-Object { $_.tier -ieq $opened } | ForEach-Object { $_.moon })
        $extra = @($resolved | Where-Object { $openedMoons -notcontains $_ })
        if ($extra.Count -gt 0) { Add-Failure 'R12' "[$section] UnlockMoons holds moons outside tier ${opened}: $($extra -join ', ')" }
    }
    if (($quotas[$section].Rows.ContainsKey('UnlockConstellations') -or $quotas[$section].Rows.ContainsKey('UnlockMoons')) -and $quotas[$section].Rows.ContainsKey('Mode') -and
        @('TakeoverOnly', 'Nothing') -contains $quotas[$section].Rows['Mode'].Value) {
        Add-Failure 'R12' "$takeoverFile [$section] Mode '$($quotas[$section].Rows['Mode'].Value)' ignores the unlock rows; that tier would open from the start"
    }
}
$previousQuota = 0
for ($t = 0; $t -lt $tiers.Count; $t++) {
    $tier = $tiers[$t]
    $naming = @($quotas.Keys | Where-Object { $quotas[$_].Rows.ContainsKey('UnlockConstellations') -and (Split-List $quotas[$_].Rows['UnlockConstellations'].Value ',') -contains $tier })
    $tierMoons = @($chart | Where-Object { $_.tier -ieq $tier })
    if ($t -eq 0) {
        if ($naming.Count -gt 0) { Add-Failure 'R12' "first tier $tier must not be in UnlockConstellations ($($naming -join ', '))" }
        foreach ($section in $quotas.Keys) {
            foreach ($moon in $tierMoons) {
                if ($resolvedBySection[$section] -contains $moon.moon) { Add-Failure 'R12' "first tier moon $($moon.moon) must not be in [$section] UnlockMoons" }
            }
        }
        continue
    }
    if ($naming.Count -ne 1) { Add-Failure 'R12' "tier $tier is named in $($naming.Count) UnlockConstellations rows; it needs exactly one"; continue }
    $section = $naming[0]
    $opening = @($ladder | Where-Object { $_.tier -ieq $tier })
    if ($opening.Count -eq 1 -and $opening[0].quota -cne "$($quotas[$section].Number)") { Add-Failure 'R12' "tier $tier unlocks at quota $($quotas[$section].Number); ladder.tsv opens it at quota $($opening[0].quota)" }
    $uncovered = @($tierMoons | Where-Object { $resolvedBySection[$section] -notcontains $_.moon } | ForEach-Object { $_.moon })
    if ($uncovered.Count -gt 0) { Add-Failure 'R12' "[$section] UnlockMoons does not cover tier $tier moons: $($uncovered -join ', ')" }
    if ($quotas[$section].Number -le $previousQuota) { Add-Failure 'R12' "tier $tier unlocks at quota $($quotas[$section].Number); quotas must rise strictly in tier order (previous tier: quota $previousQuota)" }
    $previousQuota = $quotas[$section].Number
}

# --- R13 vanilla baseline -----------------------------------------------------------------------------------
# A vanilla enemy keeps its vanilla weight on a vanilla moon; pack monsters added to the list stay allowed.
foreach ($entry in $vanilla) {
    $moon = @($seated | Where-Object { $_.moon -ieq $entry.moon })
    if ($moon.Count -ne 1 -or -not $listKeys.Contains($entry.list)) { Add-Failure 'R13' "vanilla.tsv row '$($entry.moon) $($entry.list) $($entry.enemy)' names no seated moon or no list"; continue }
    if ($entry.weight -notmatch '^\d+$') { Add-Failure 'R13' "vanilla.tsv $($entry.moon) $($entry.list) $($entry.enemy): weight '$($entry.weight)' is not an integer"; continue }
    $actual = Get-ListWeights $moon[0] $entry.list
    $present = $actual.Contains($entry.enemy)
    $baseline = [int]$entry.weight
    if ($baseline -gt 0 -and -not $present) { Add-Failure 'R13' "$($entry.moon) $($entry.list) list is missing vanilla $($entry.enemy) (v81 weight $baseline)" }
    elseif ($baseline -gt 0 -and $actual[$entry.enemy] -ne $baseline) { Add-Failure 'R13' "$($entry.moon) $($entry.list) list has vanilla $($entry.enemy) at $($actual[$entry.enemy]); v81 weight is $baseline" }
    elseif ($baseline -eq 0 -and $present -and $actual[$entry.enemy] -gt 0) { Add-Failure 'R13' "$($entry.moon) $($entry.list) list has vanilla $($entry.enemy) at $($actual[$entry.enemy]); v81 weight is 0" }
}

# --- R14 contract spread ------------------------------------------------------------------------------------
# contracts.tsv is the approved table; the shipped string is parsed strictly (no whitespace, no empty part) because Contracted skips an
# entry it cannot parse and a skipped entry silently changes the spread.
$approved = [Collections.Generic.Dictionary[string, int]]::new()
foreach ($entry in $contracts) {
    if (-not ($tiers -ccontains $entry.tier)) { Add-Failure 'R14' "contracts.tsv names tier '$($entry.tier)', which is not a chart tier"; continue }
    if (-not ($contractTypes -ccontains $entry.contract)) { Add-Failure 'R14' "contracts.tsv tier $($entry.tier) names '$($entry.contract)', which is not a MoonContractType member"; continue }
    if ($entry.weight -notmatch '^\d+$') { Add-Failure 'R14' "contracts.tsv tier $($entry.tier) contract $($entry.contract): weight '$($entry.weight)' is not an integer >= 0"; continue }
    $approvedKey = "$($entry.tier)`t$($entry.contract)"
    if ($approved.ContainsKey($approvedKey)) { Add-Failure 'R14' "contracts.tsv lists tier $($entry.tier) contract $($entry.contract) twice" }
    else { $approved[$approvedKey] = [int]$entry.weight }
}
foreach ($tier in $tiers) {
    foreach ($contract in $contractTypes) {
        if (-not $approved.ContainsKey("$tier`t$contract")) { Add-Failure 'R14' "contracts.tsv has no valid weight for tier $tier contract $contract" }
    }
}
# BepInEx binds a section and key by their exact spelling, so a row that differs only in case would leave the default in force.
function Get-ExactRow([string]$Rule, [string]$File, [string]$Section, [string]$Key) {
    $exact = @($rows | Where-Object { $_.File -ceq $File -and $_.Section -ceq $Section -and $_.Key -ceq $Key })
    if ($exact.Count -gt 0) { return $exact[0] }
    $other = Get-Row $File $Section $Key
    if ($other) { Add-Failure $Rule "$($other.File) line $($other.Line): row is spelled '[$($other.Section)] $($other.Key)'; BepInEx binds it only as '$File [$Section] $Key'" }
    else { Add-Failure $Rule "$File [$Section] $Key is missing" }
}
$weightsRow = Get-ExactRow 'R14' $companyFile 'Contracts' 'Constellation Contract Weights'
if ($weightsRow) {
    $shippedWeights = [Collections.Generic.Dictionary[string, int]]::new()
    $shippedTiers = [Collections.Generic.HashSet[string]]::new()
    foreach ($segment in $weightsRow.Value.Split(';')) {
        if ($segment -eq '') { Add-Failure 'R14' 'Constellation Contract Weights has an empty tier part'; continue }
        $colon = $segment.IndexOf(':')
        if ($colon -lt 0) { Add-Failure 'R14' "Constellation Contract Weights part '$segment' has no 'Tier:' prefix"; continue }
        $tier = $segment.Substring(0, $colon)
        if (-not ($tiers -ccontains $tier)) { Add-Failure 'R14' "Constellation Contract Weights names tier '$tier', which is not a chart tier ($($tiers -join ', '))"; continue }
        if (-not $shippedTiers.Add($tier)) { Add-Failure 'R14' "Constellation Contract Weights names tier $tier twice"; continue }
        $named = [Collections.Generic.HashSet[string]]::new()
        foreach ($item in $segment.Substring($colon + 1).Split(',')) {
            if ($item -notmatch '^(?<name>[^=]+)=(?<weight>\d+)$') { Add-Failure 'R14' "tier ${tier}: entry '$item' is not Name=weight with an integer weight"; continue }
            $name = $Matches['name']
            if (-not ($contractTypes -ccontains $name)) { Add-Failure 'R14' "tier ${tier}: '$name' is not a MoonContractType member"; continue }
            if (-not $named.Add($name)) { Add-Failure 'R14' "tier ${tier}: contract $name appears twice"; continue }
            $shippedWeights["$tier`t$name"] = [int]$Matches['weight']
        }
        foreach ($contract in $contractTypes) {
            if (-not $named.Contains($contract)) { Add-Failure 'R14' "tier ${tier}: contract $contract is missing (an override replaces only the contracts it names)" }
        }
    }
    foreach ($tier in $tiers) {
        if (-not $shippedTiers.Contains($tier)) { Add-Failure 'R14' "Constellation Contract Weights has no part for tier $tier"; continue }
        foreach ($contract in $contractTypes) {
            $key = "$tier`t$contract"
            if ($shippedWeights.ContainsKey($key) -and $approved.ContainsKey($key) -and $shippedWeights[$key] -ne $approved[$key]) {
                Add-Failure 'R14' "tier $tier contract ${contract}: shipped weight $($shippedWeights[$key]), approved weight $($approved[$key]) (contracts.tsv)"
            }
        }
    }
}

# --- R15 escalations and test switches ----------------------------------------------------------------------
function Test-SwitchRow([string]$Rule, [string]$File, [string]$Section, [string]$Key, [string]$Expected) {
    $found = Get-ExactRow $Rule $File $Section $Key
    if ($found -and $found.Value -ine $Expected) { Add-Failure $Rule "$File line $($found.Line): [$Section] $Key is '$($found.Value)'; the pack ships $Expected" }
}
Test-SwitchRow 'R15' $companyFile 'Escalations' 'Enabled' 'true'
foreach ($key in 'Stranger Force Every Round', 'Blacksite Retrieval Force Every Round', 'Congregation Force Every Round') {
    Test-SwitchRow 'R15' $companyFile 'Escalations' $key 'false'
}
foreach ($setting in @(@('No Escalation Weight', '0.9'), @('Stranger Chance', '0.05'), @('Blacksite Retrieval Chance', '0.05'), @('Congregation Enabled', 'false'))) {
    Test-SwitchRow 'R15' $companyFile 'Escalations' $setting[0] $setting[1]
}

# --- R16 fuel -----------------------------------------------------------------------------------------------
Test-SwitchRow 'R16' $shipSystemsFile 'Fuel' 'Enabled' 'false'
Test-SwitchRow 'R16' $shipSystemsFile 'Ship Upgrades' 'Fuel Efficiency Enabled' 'false'

# --- R17 approved economy table -----------------------------------------------------------------------------
# economy.tsv is the approved economy. A 'yes' row ships with the table's value; a 'later' row is approved but may stay unshipped, and
# must match the table as soon as it ships. Rows bind by exact spelling, so a shipped row compares ordinally.
$economyById = @{}
foreach ($entry in $economy) {
    $label = "$($entry.file) [$($entry.section)] $($entry.key)"
    $economyId = "$($entry.file)`t$($entry.section)`t$($entry.key)"
    if ($economyById.ContainsKey($economyId)) { Add-Failure 'R17' "economy.tsv lists $label twice"; continue }
    $economyById[$economyId] = $entry
    if (-not (Test-EconomyRow $entry)) { Add-Failure 'R17' "economy.tsv row $label is not an economy value key"; continue }
    if ($entry.ships -cne 'yes' -and $entry.ships -cne 'later') { Add-Failure 'R17' "economy.tsv row $label has ships '$($entry.ships)'; it must be yes or later"; continue }
    $shipped = if ($entry.ships -ceq 'yes' -or (Get-Row $entry.file $entry.section $entry.key)) { Get-ExactRow 'R17' $entry.file $entry.section $entry.key }
    if ($shipped -and $shipped.Value -cne $entry.value) { Add-Failure 'R17' "$($shipped.File) line $($shipped.Line): [$($shipped.Section)] $($shipped.Key) is '$($shipped.Value)'; economy.tsv approves '$($entry.value)'" }
}
foreach ($row in $rows) {
    if ((Test-EconomyRow $row) -and -not $economyById.ContainsKey("$($row.File)`t$($row.Section)`t$($row.Key)")) {
        Add-Failure 'R17' "$($row.File) line $($row.Line): [$($row.Section)] $($row.Key) is an economy value economy.tsv does not approve"
    }
}

# --- R18 free travel ----------------------------------------------------------------------------------------
# Travel is free: every approved route price in economy.tsv is 0, and every writer of a route price has a row. A tier move charges the
# tier's constellationPrice. A moon route is priced by LethalConstellations' '<moon> Price' (every chart moon, hidden included) and, for a
# LunarConfig-managed (seated) moon, by LunarConfig's Route Price, which DawnLib applies over it. R17 holds the shipped rows to the table.
$freePrices = @($tiers | ForEach-Object { [pscustomobject]@{ Label = "tier $_ constellationPrice"; Id = "$generatedFile`tConstellation $_`t$_ constellationPrice" } }) +
    @($chart | ForEach-Object { [pscustomobject]@{ Label = "$($_.moon) Price (LethalConstellations)"; Id = "$generatedFile`tMoons`t$($_.moon) Price" } }) +
    @($seated | ForEach-Object { [pscustomobject]@{ Label = "$($_.moon) Route Price (LunarConfig)"; Id = "$moonsFile`t$($_.lunar_section)`tRoute Price" } })
foreach ($price in $freePrices) {
    $entry = $economyById[$price.Id]
    if (-not $entry) { Add-Failure 'R18' "economy.tsv has no approved $($price.Label) row" }
    elseif ($entry.value -cne '0') { Add-Failure 'R18' "economy.tsv approves $($price.Label) '$($entry.value)'; travel is free, so it must be 0" }
}

# --- R19 takeover rewards -----------------------------------------------------------------------------------
# Credits never drop from one quota to the next (Quotas 10 And Later follows Quota 9); every quota grants at least one token.
$rewardSections = @(1..9 | ForEach-Object { "Quota $_" }) + 'Quotas 10 And Later'
$previousSection = $null
$previousCredits = 0
foreach ($section in $rewardSections) {
    $creditsEntry = $economyById["$takeoverFile`t$section`tGrantGroupCredits"]
    $tokensEntry = $economyById["$takeoverFile`t$section`tGrantTokensPerPlayer"]
    if (-not $creditsEntry) { Add-Failure 'R19' "economy.tsv has no GrantGroupCredits row for [$section]" }
    elseif ($creditsEntry.value -notmatch '^\d{1,9}$') { Add-Failure 'R19' "economy.tsv [$section] GrantGroupCredits '$($creditsEntry.value)' is not an integer >= 0" }
    else {
        $credits = [int]$creditsEntry.value
        if ($previousSection -and $credits -lt $previousCredits) { Add-Failure 'R19' "[$section] GrantGroupCredits $credits is below $previousCredits of [$previousSection]" }
        $previousSection = $section
        $previousCredits = $credits
    }
    if (-not $tokensEntry) { Add-Failure 'R19' "economy.tsv has no GrantTokensPerPlayer row for [$section]" }
    elseif ($tokensEntry.value -notmatch '^\d{1,9}$' -or [int]$tokensEntry.value -lt 1) { Add-Failure 'R19' "economy.tsv [$section] GrantTokensPerPlayer '$($tokensEntry.value)' is not an integer >= 1" }
}
foreach ($row in ($takeoverRows | Where-Object { @('GrantShipFuel', 'GrantItems', 'GrantShipUpgrade') -contains $_.Key })) {
    Add-Failure 'R19' "$takeoverFile line $($row.Line): [$($row.Section)] $($row.Key) must not ship; takeover rewards are credits and tokens only"
}

# --- R20 no fuel price --------------------------------------------------------------------------------------
foreach ($row in (Get-FileRows $shipSystemsFile | Where-Object { @('Fuel Pricing', 'Fuel Moon Prices', 'Fuel Constellations') -contains $_.Section })) {
    Add-Failure 'R20' "$shipSystemsFile line $($row.Line): [$($row.Section)] $($row.Key) must not ship; fuel has no price in the pack"
}

# --- R21 ladder table ---------------------------------------------------------------------------------------
# ladder.tsv holds one row per quota 1 to 9: the tier that quota opens (blank when none), the approved takeover name and the
# fingerprint of the approved dialogue. Each later chart tier opens once, in chart order.
$tierIndex = @{}
for ($i = 0; $i -lt $tiers.Count; $i++) { $tierIndex[$tiers[$i]] = $i }
foreach ($quota in 1..9) {
    $count = @($ladder | Where-Object { $_.quota -ceq "$quota" }).Count
    if ($count -ne 1) { Add-Failure 'R21' "ladder.tsv lists quota $quota $count times; it needs exactly one row" }
}
foreach ($entry in $ladder) {
    if ($entry.quota -cnotmatch '^[1-9]$') { Add-Failure 'R21' "ladder.tsv quota '$($entry.quota)' is not a whole number from 1 to 9"; continue }
    if ($entry.tier -ne '' -and (-not $tierIndex.ContainsKey($entry.tier) -or $tierIndex[$entry.tier] -eq 0)) {
        Add-Failure 'R21' "ladder.tsv quota $($entry.quota) names tier '$($entry.tier)'; it must be blank or a chart tier after the starting tier"
    }
    if ($entry.name.Trim() -eq '') { Add-Failure 'R21' "ladder.tsv quota $($entry.quota) has no name" }
    if ($entry.dialogue_sha256 -cnotmatch '^[0-9a-f]{16}$') { Add-Failure 'R21' "ladder.tsv quota $($entry.quota) dialogue_sha256 '$($entry.dialogue_sha256)' is not 16 lowercase hex characters" }
}
foreach ($tier in ($tiers | Select-Object -Skip 1)) {
    $count = @($ladder | Where-Object { $_.tier -ieq $tier }).Count
    if ($count -ne 1) { Add-Failure 'R21' "ladder.tsv opens tier $tier in $count quotas; it needs exactly one" }
}
$previous = $null
foreach ($entry in ($ladder | Where-Object { $_.quota -cmatch '^[1-9]$' -and $tierIndex.ContainsKey($_.tier) } | Sort-Object { [int]$_.quota })) {
    if ($previous -and $tierIndex[$entry.tier] -le $tierIndex[$previous.tier]) {
        Add-Failure 'R21' "ladder.tsv opens tier $($entry.tier) at quota $($entry.quota), not after tier $($previous.tier) at quota $($previous.quota)"
    }
    $previous = $entry
}

# --- R22 takeover text --------------------------------------------------------------------------------------
# Each quota 1 to 9 ships its approved name and dialogue. The screen shows the dialogue with \n as a line break, cut at 1000
# characters by the host, typed one non-blank character at a time with rich text off, so the shipped text has hard limits.
function Get-TakeoverNumber([string]$Section, [string]$Key, [decimal]$Default) {
    $setting = Get-Row $takeoverFile $Section $Key
    if (-not $setting) { return $Default }
    $number = [decimal]0
    if ([decimal]::TryParse($setting.Value, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$number) -and $number -gt 0) { return $number }
    Add-Failure 'R22' "$takeoverFile line $($setting.Line): [$Section] $Key '$($setting.Value)' is not a positive number"
}
# Each character waits whole frames at 60 fps, and the last line gets 2 s to be read before the screen clears.
$duration = Get-TakeoverNumber 'General' 'Takeover Duration' 11
$speed = Get-TakeoverNumber 'Presentation' 'Typewriter Speed' 0.026
$typingLimit = if ($duration -and $speed) { [int][Math]::Floor(($duration - 2) * 60 / [Math]::Ceiling($speed * 60)) }
foreach ($quota in 1..9) {
    $section = "Quota $quota"
    $entry = @($ladder | Where-Object { $_.quota -ceq "$quota" })   # R21 reports a quota that is missing or listed twice
    $nameRow = Get-ExactRow 'R22' $takeoverFile $section 'Name'
    if ($nameRow -and $entry.Count -eq 1 -and $nameRow.Value -cne $entry[0].name) {
        Add-Failure 'R22' "$takeoverFile line $($nameRow.Line): [$section] Name is '$($nameRow.Value)'; ladder.tsv approves '$($entry[0].name)'"
    }
    $fileRow = Get-Row $takeoverFile $section 'DialogueFile'
    if ($fileRow) { Add-Failure 'R22' "$takeoverFile line $($fileRow.Line): [$section] DialogueFile must not ship; a file replaces the approved line" }
    $lineRow = Get-ExactRow 'R22' $takeoverFile $section 'Dialogue'
    if (-not $lineRow) { continue }
    $text = $lineRow.Value
    $label = "$takeoverFile line $($lineRow.Line): [$section] Dialogue"
    $shown = $text.Replace('\n', "`n").Trim()
    $nonBlank = ($shown -replace '\s', '').Length
    if ($nonBlank -eq 0) { Add-Failure 'R22' "$label is blank" }
    if ($entry.Count -eq 1) {
        $fingerprint = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '').ToLowerInvariant().Substring(0, 16)
        if ($fingerprint -cne $entry[0].dialogue_sha256) { Add-Failure 'R22' "$label fingerprint is $fingerprint; ladder.tsv approves $($entry[0].dialogue_sha256)" }
    }
    if ($shown.Length -gt 1000) { Add-Failure 'R22' "$label shows $($shown.Length) characters; the host cuts at 1000" }
    if ($null -ne $typingLimit -and $nonBlank -gt $typingLimit) { Add-Failure 'R22' "$label has $nonBlank non-blank characters; the typing limit is $typingLimit" }
    $odd = [regex]::Match($text, '[^\x20-\x7E]')
    if ($odd.Success) { Add-Failure 'R22' "$label holds U+$(([int][char]$odd.Value).ToString('X4')); only printable ASCII is allowed" }
    if ([regex]::IsMatch($text, '\\(?!n)')) { Add-Failure 'R22' "$label holds a backslash that does not start \n" }
    if ([regex]::IsMatch($text, '<[^<>]*>')) { Add-Failure 'R22' "$label holds a rich-text tag; the screen prints it" }
}
$randomize = Get-Row $takeoverFile 'Presentation' 'RandomizeDialogue'
if ($randomize -and $randomize.Value -ieq 'true') { Add-Failure 'R22' "$takeoverFile line $($randomize.Line): [Presentation] RandomizeDialogue must not be true; it detaches lines from their quotas" }

# --- R23 BepInEx manager object -----------------------------------------------------------------------------
# With HideManagerGameObject false the manager object is destroyable and plugins on it die mid-session.
Test-SwitchRow 'R23' $bepInExFile 'Chainloader' 'HideManagerGameObject' 'true'

# --- R24 interiors ------------------------------------------------------------------------------------------
# interiors.tsv lists each moon the pack adds interiors to: the author's Possible Interiors list and the added Flow:weight entries. The shipped
# list is the author list with each added flow's existing entry replaced in place, or appended in added order, so no author weight changes.
function Read-FlowList([string]$Moon, [string]$Column, [string]$Text) {
    foreach ($part in (Split-List $Text ',')) {
        if ($part -match '^(?<flow>[^:,\s]+):(?<weight>\d{1,9})$') { [pscustomobject]@{ Flow = $Matches['flow']; Weight = [long]$Matches['weight'] } }
        else { Add-Failure 'R24' "interiors.tsv $Moon $Column entry '$part' is not Flow:weight" }
    }
}
$interiorSections = @{}
$addedOnMoons = @{}
$interiorMoonNames = @{}
foreach ($entry in $interiors) {
    if ($interiorMoonNames.ContainsKey($entry.moon)) { Add-Failure 'R24' "interiors.tsv lists $($entry.moon) twice"; continue }
    $interiorMoonNames[$entry.moon] = $true
    $chartMoon = @($seated | Where-Object { $_.moon -ieq $entry.moon })
    if ($chartMoon.Count -eq 0) { Add-Failure 'R24' "interiors.tsv moon $($entry.moon) is not a seated chart moon"; continue }
    $section = $chartMoon[0].lunar_section
    $interiorSections[$section] = $true
    $expected = [Collections.Generic.List[object]]::new(@(Read-FlowList $entry.moon 'author' $entry.author))
    $seenAdded = @{}
    foreach ($add in @(Read-FlowList $entry.moon 'added' $entry.added)) {
        if ($seenAdded.ContainsKey($add.Flow)) { Add-Failure 'R24' "interiors.tsv $($entry.moon) adds $($add.Flow) twice"; continue }
        $seenAdded[$add.Flow] = $true
        if (-not $addedOnMoons.ContainsKey($add.Flow)) { $addedOnMoons[$add.Flow] = [Collections.Generic.List[string]]::new() }
        $addedOnMoons[$add.Flow].Add($entry.moon)
        $at = -1
        for ($i = 0; $i -lt $expected.Count; $i++) { if ($expected[$i].Flow -ieq $add.Flow) { $at = $i; break } }
        if ($at -ge 0) { $expected[$at] = $add } else { $expected.Add($add) }
    }
    $total = [decimal]0
    foreach ($item in $expected) { $total += $item.Weight }
    foreach ($flow in $seenAdded.Keys) {
        $item = @($expected | Where-Object { $_.Flow -ieq $flow })[0]
        $share = if ($total -gt 0) { [Math]::Round($item.Weight * 100 / $total, 2) } else { 0 }
        if ($share -lt 9 -or $share -gt 11) { Add-Failure 'R24' "$($entry.moon): added $($item.Flow) is $share% of the moon's interior weight; it must be between 9 and 11 percent" }
    }
    $shippedRow = Get-ExactRow 'R24' $moonsFile $section 'Possible Interiors'
    if (-not $shippedRow) { continue }
    $expectedText = ($expected | ForEach-Object { "$($_.Flow):$($_.Weight)" }) -join ', '
    if ($shippedRow.Value -ceq $expectedText) { continue }
    $shipped = @{}
    foreach ($item in @(Split-List $shippedRow.Value ',')) { $name, $weight = $item -split ':', 2; $shipped[$name] = $weight }
    $flowFailures = 0
    foreach ($item in $expected) {
        if (-not $shipped.ContainsKey($item.Flow)) { Add-Failure 'R24' "$($entry.moon): $($item.Flow) is missing from the shipped Possible Interiors (line $($shippedRow.Line)); it must be $($item.Weight)"; $flowFailures++ }
        elseif ($shipped[$item.Flow] -cne [string]$item.Weight) { Add-Failure 'R24' "$($entry.moon): $($item.Flow) ships $($shipped[$item.Flow]) (line $($shippedRow.Line)); it must be $($item.Weight)"; $flowFailures++ }
    }
    foreach ($name in $shipped.Keys) {
        if (-not @($expected | Where-Object { $_.Flow -ceq $name })) { Add-Failure 'R24' "$($entry.moon): $name is in the shipped Possible Interiors (line $($shippedRow.Line)) but in neither the author list nor the added entries"; $flowFailures++ }
    }
    if ($flowFailures -eq 0) { Add-Failure 'R24' "$($entry.moon): Possible Interiors (line $($shippedRow.Line)) must read '$expectedText' (author order, added entries in place or at the end, joined with ', ')" }
}
foreach ($row in (Get-FileRows $moonsFile | Where-Object { $_.Key -ieq 'Possible Interiors' })) {
    if (-not $interiorSections.ContainsKey($row.Section)) { Add-Failure 'R24' "$moonsFile line $($row.Line): [$($row.Section)] ships Possible Interiors but is not a moon in interiors.tsv" }
}
foreach ($flow in $addedOnMoons.Keys) {
    $count = $addedOnMoons[$flow].Count
    if ($count -lt 2 -or $count -gt 4) { Add-Failure 'R24' "interiors.tsv adds $flow on $count moons ($($addedOnMoons[$flow] -join ', ')); each added interior goes on 2 to 4 moons" }
}

# --- R25 weather selection ----------------------------------------------------------------------------------
Test-SwitchRow 'R25' 'mrov.WeatherRegistry.cfg' '|WeatherSelection' 'Weather Selection Algorithm' 'Hybrid'
Test-SwitchRow 'R25' 'mrov.WeatherRegistry.cfg' '|WeatherSelection' 'First Day Clear Weather' 'true'

# --- R26 XP -------------------------------------------------------------------------------------------------
# Every XP amount in xp.tsv ships at twice the Upgrades default; failed contracts pay 0; no other [XP Sources] row ships, so no amount escapes the rule.
$xpFile = 'Y4NGZUpgrades.cfg'
$xpSection = 'XP Sources'
function ConvertTo-InvariantDecimal([string]$Text) {
    $parsed = [decimal]0
    if ([decimal]::TryParse($Text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) { return $parsed }
}
$xpShipped = @(Get-FileRows $xpFile | Where-Object { $_.Section -ieq $xpSection })
function Test-XpRow([string]$Key, $Expected) {
    $found = Get-ExactRow 'R26' $xpFile $xpSection $Key
    if (-not $found) { return }
    if (@($xpShipped | Where-Object { $_.Section -ceq $xpSection -and $_.Key -ceq $Key }).Count -gt 1) { Add-Failure 'R26' "$xpFile [$xpSection] $Key ships more than once" }
    $value = ConvertTo-InvariantDecimal $found.Value
    if ($null -eq $value -or $value -ne $Expected) { Add-Failure 'R26' "$xpFile line $($found.Line): [$xpSection] $Key is '$($found.Value)'; the pack ships $Expected" }
}
$xpKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($entry in $xp) {
    $default = ConvertTo-InvariantDecimal $entry.default
    [void]$xpKeys.Add($entry.key)
    if ($null -eq $default) { Add-Failure 'R26' "xp.tsv $($entry.key) default '$($entry.default)' is not a number"; continue }
    Test-XpRow $entry.key (2 * $default)
}
$failedContractsKey = 'Failed Contracts - XP'
Test-XpRow $failedContractsKey ([decimal]0)
# BepInEx binds by exact spelling, so a row in another case is an extra setting the rule must reject.
foreach ($row in $xpShipped) {
    if ($row.Section -cne $xpSection -or (-not $xpKeys.Contains($row.Key) -and $row.Key -cne $failedContractsKey)) { Add-Failure 'R26' "$xpFile line $($row.Line): [$($row.Section)] $($row.Key) is not an XP key in xp.tsv spelled exactly; every shipped XP row must be doubled there" }
}

foreach ($failure in $failures) { Write-Output $failure }
if ($failures.Count -gt 0) { exit 1 }
Write-Output "Moon config OK: $($seated.Count) seated moons, $($hidden.Count) hidden, $($tiers.Count) tiers, $($spread.Count) monster lists, $($weather.Count) weathers, $($contractTypes.Count) contract types, $($economy.Count) economy values, $($ladder.Count) ladder quotas, $($interiors.Count) interior moons, $($xp.Count) XP keys."
