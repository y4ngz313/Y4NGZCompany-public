[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# release/modpack/check-moon-config.ps1 against the real moon rows and against copies of them with one
# rule broken at a time. Every case asserts the exit code and the exact set of rule ids that fail.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$configPath = Join-Path $repoRoot 'release/modpack/config-values.tsv'
$moonDir = Join-Path $repoRoot 'release/modpack/moons/'
$checker = Join-Path $repoRoot 'release/modpack/check-moon-config.ps1'

$moonsFile = 'LunarConfig/LunarConfigMoons.cfg'
$central = 'LunarConfigCentral.cfg'
$setup = 'com.github.darmuh.LethalConstellations.cfg'
$generated = 'LethalConstellations_Generated.cfg'
$takeover = 'com.y4ngz.company.monitortakeover.cfg'
$company = 'com.y4ngz.company.cfg'
$shipSystems = 'com.y4ngz.company.shipsystems.cfg'
$bepInEx = 'BepInEx.cfg'
$weights = 'Constellation Contract Weights'
$registry = 'mrov.WeatherRegistry.cfg'
$upgrades = 'Y4NGZUpgrades.cfg'
$experimentation = 'Experimentation - lethal_company:experimentation'
$heap = 'Heap - magicwesleysmod:heap'
$faith = 'Faith - magicwesleysmod:faith'
$gratar = 'Gratar - magicwesleysmod:gratar'
$inside = 'Spawnable Interior Enemies'
$outside = 'Spawnable Outside Enemies'
$daytime = 'Spawnable Daytime Enemies'

# --- Mutation helpers: a copy is a set of line lists; a row is "file<TAB>section<TAB>key<TAB>value<TAB>note". ------------
function Find-Line([Collections.Generic.List[string]]$Lines, [string]$Prefix) {
    for ($i = 0; $i -lt $Lines.Count; $i++) { if ($Lines[$i].StartsWith($Prefix, [StringComparison]::Ordinal)) { return $i } }
    throw "fixture error: no line starts with '$Prefix'"
}
function Find-Row($Copy, [string]$File, [string]$Section, [string]$Key) { Find-Line $Copy.Config "$File`t$Section`t$Key`t" }
function Set-Cell($Copy, [string]$File, [string]$Section, [string]$Key, [int]$Column, [string]$Text) {
    $at = Find-Row $Copy $File $Section $Key
    $cells = $Copy.Config[$at].Split("`t")
    $cells[$Column] = $Text
    $Copy.Config[$at] = $cells -join "`t"
}
function Get-Value($Copy, [string]$File, [string]$Section, [string]$Key) { $Copy.Config[(Find-Row $Copy $File $Section $Key)].Split("`t")[3] }
function Set-Value($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Value) { Set-Cell $Copy $File $Section $Key 3 $Value }
function Replace-InValue($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Old, [string]$New) {
    $value = Get-Value $Copy $File $Section $Key
    if (-not $value.Contains($Old)) { throw "fixture error: '$Old' is not in $File [$Section] $Key" }
    Set-Value $Copy $File $Section $Key $value.Replace($Old, $New)
}
function Remove-Row($Copy, [string]$File, [string]$Section, [string]$Key) { $Copy.Config.RemoveAt((Find-Row $Copy $File $Section $Key)) }
function Add-Row($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Value, [string]$Note = '') { $Copy.Config.Add("$File`t$Section`t$Key`t$Value`t$Note") }
function Rename-Section($Copy, [string]$File, [string]$From, [string]$To) {
    $prefix = "$File`t$From`t"
    for ($i = 0; $i -lt $Copy.Config.Count; $i++) {
        if ($Copy.Config[$i].StartsWith($prefix, [StringComparison]::Ordinal)) { $Copy.Config[$i] = "$File`t$To`t" + $Copy.Config[$i].Substring($prefix.Length) }
    }
}
function Find-EconomyRow($Copy, [string]$File, [string]$Section, [string]$Key) { Find-Line $Copy.Economy "$File`t$Section`t$Key`t" }
function Set-EconomyCell($Copy, [string]$File, [string]$Section, [string]$Key, [int]$Column, [string]$Text) {
    $at = Find-EconomyRow $Copy $File $Section $Key
    $cells = $Copy.Economy[$at].Split("`t")
    $cells[$Column] = $Text
    $Copy.Economy[$at] = $cells -join "`t"
}
function Set-EconomyValue($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Value) { Set-EconomyCell $Copy $File $Section $Key 3 $Value }
function Set-EconomyShips($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Ships) { Set-EconomyCell $Copy $File $Section $Key 4 $Ships }
function Remove-EconomyRow($Copy, [string]$File, [string]$Section, [string]$Key) { $Copy.Economy.RemoveAt((Find-EconomyRow $Copy $File $Section $Key)) }
function Add-EconomyRow($Copy, [string]$File, [string]$Section, [string]$Key, [string]$Value, [string]$Ships) { $Copy.Economy.Add("$File`t$Section`t$Key`t$Value`t$Ships") }
# A tier price changed in the shipped config and in the approved table alike.
function Set-TierPrice($Copy, [string]$Tier, [string]$Value) {
    Set-Value $Copy $generated "Constellation $Tier" "$Tier constellationPrice" $Value
    Set-EconomyValue $Copy $generated "Constellation $Tier" "$Tier constellationPrice" $Value
}
# A takeover reward changed in the shipped config and in the approved table alike.
function Set-Reward($Copy, [string]$Section, [string]$Key, [string]$Value) {
    Set-Value $Copy $takeover $Section $Key $Value
    Set-EconomyValue $Copy $takeover $Section $Key $Value
}
function Set-LadderCell($Copy, [int]$Quota, [int]$Column, [string]$Text) {
    $at = Find-Line $Copy.Ladder "$Quota`t"
    $cells = $Copy.Ladder[$at].Split("`t")
    $cells[$Column] = $Text
    $Copy.Ladder[$at] = $cells -join "`t"
}
# The first 16 lowercase hex characters of SHA-256 over the UTF-8 bytes of a Dialogue value, as ladder.tsv holds them.
function Get-Fingerprint([string]$Text) {
    [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-', '').ToLowerInvariant().Substring(0, 16)
}
# A Dialogue changed in the shipped config and in the ladder fingerprint alike, so only a text clause can fail.
function Set-Dialogue($Copy, [int]$Quota, [string]$Value) {
    Set-Value $Copy $takeover "Quota $Quota" 'Dialogue' $Value
    Set-LadderCell $Copy $Quota 3 (Get-Fingerprint $Value)
}
function Replace-InDialogue($Copy, [int]$Quota, [string]$Old, [string]$New) {
    $value = Get-Value $Copy $takeover "Quota $Quota" 'Dialogue'
    if (-not $value.Contains($Old)) { throw "fixture error: '$Old' is not in Quota $Quota Dialogue" }
    Set-Dialogue $Copy $Quota $value.Replace($Old, $New)
}

$cases = @(
    @{ Name = 'real data passes'; Rules = @(); Mutate = { param($c) } }

    @{ Name = 'R1: a moon in another constellation than the chart says'; Rules = @('R1'); Mutate = { param($c) Set-Value $c $generated 'Moons' 'Experimentation Constellation' 'Industrial' } }
    @{ Name = 'R1: ManualSetupListing drops a moon'; Rules = @('R1'); Mutate = { param($c) Replace-InValue $c $setup 'Setup' 'ManualSetupListing' 'experimentation,heap,' 'experimentation,' } }
    @{ Name = 'R1: a default moon outside seat 1'; Rules = @('R1'); Mutate = { param($c) Set-Value $c $generated 'Constellation Industrial' 'Industrial defaultMoon' 'Calist' } }
    @{ Name = 'a constellationPrice row with an empty note passes'; Rules = @(); Mutate = { param($c) Set-Cell $c $generated 'Constellation Voidline' 'Voidline constellationPrice' 4 '' } }
    @{ Name = 'R1: a tier without a price row'; Rules = @('R1', 'R17'); Mutate = { param($c) Remove-Row $c $generated 'Constellation Terminal' 'Terminal constellationPrice' } }
    @{ Name = 'R1: a repeated moon row in other case with another tier'; Rules = @('R1'); Mutate = { param($c) Add-Row $c $generated 'Moons' 'experimentation Constellation' 'Industrial' } }
    @{ Name = 'R1: a repeated defaultMoon row in other case with another moon'; Rules = @('R1'); Mutate = { param($c) Add-Row $c $generated 'Constellation Frontier' 'frontier defaultMoon' 'Heap' } }
    @{ Name = 'lowercase tier names and a same-value repeated row in other case pass'; Rules = @(); Mutate = { param($c)
            Set-Value $c $setup 'Setup' 'ConstellationList' 'frontier,industrial,wreckage,voidline,terminal,unhallowed'
            Replace-InValue $c $setup 'Setup' 'ManualSetupListing' 'Frontier:experimentation' 'frontier:experimentation'
            Set-Value $c $generated 'Moons' 'Experimentation Constellation' 'frontier'
            Add-Row $c $generated 'Moons' 'experimentation Constellation' 'FRONTIER'
            Set-Value $c $generated 'Constellation Frontier' 'Frontier defaultMoon' 'experimentation' } }
    @{ Name = 'a repeated interior list in other case with lowercased monster names passes'; Rules = @(); Mutate = { param($c) Add-Row $c $moonsFile $heap 'spawnable interior enemies' ((Get-Value $c $moonsFile $heap $inside).ToLowerInvariant()) } }

    @{ Name = 'R2: a label that differs from the chart'; Rules = @('R2'); Mutate = { param($c) Set-Value $c $moonsFile $heap 'Risk Level' 'D' } }

    @{ Name = 'R3: a seated moon with Configure Content false'; Rules = @('R3'); Mutate = { param($c) Set-Value $c $moonsFile $heap 'Configure Content' 'false' } }
    @{ Name = 'R3: only the moon Spawnable Scrap switch is off, the injection switches are absent'; Rules = @('R3'); Mutate = { param($c)
            foreach ($section in 'Enabled Weather Injection Settings', 'Enabled Dungeon Injection Settings', 'Enabled Tag Injection Settings') { Remove-Row $c $central $section 'Spawnable Scrap' } } }
    @{ Name = 'R3: the moon Spawnable Scrap switch is absent'; Rules = @('R3'); Mutate = { param($c) Remove-Row $c $central 'Enabled Moon Settings' 'Spawnable Scrap' } }
    @{ Name = 'R3: an injection Spawnable Scrap switch is on'; Rules = @('R3'); Mutate = { param($c) Set-Value $c $central 'Enabled Dungeon Injection Settings' 'Spawnable Scrap' 'true' } }
    @{ Name = 'R3: a moon row with a key LunarConfig must not apply'; Rules = @('R3'); Mutate = { param($c) Add-Row $c $moonsFile $heap 'Display Name' 'Heap' } }
    @{ Name = 'R3: a moon row for an unseated moon'; Rules = @('R3'); Mutate = { param($c) Add-Row $c $moonsFile 'Gordion - lethal_company:gordion' 'Configure Content' 'true' } }
    @{ Name = 'R3: a moon switch turned on'; Rules = @('R3'); Mutate = { param($c) Set-Value $c $central 'Enabled Moon Settings' 'Display Name' 'true' } }
    @{ Name = 'R3: the Risk Level switch turned off'; Rules = @('R3'); Mutate = { param($c) Add-Row $c $central 'Enabled Moon Settings' 'Risk Level' 'false' } }
    @{ Name = 'R3: Min Scrap Total turned on'; Rules = @('R3'); Mutate = { param($c) Add-Row $c $central 'Enabled Moon Settings' 'Min Scrap Total' 'true' } }
    @{ Name = 'R3: the Possible Interiors switch turned off'; Rules = @('R3'); Mutate = { param($c) Set-Value $c $central 'Enabled Moon Settings' 'Possible Interiors' 'false' } }

    @{ Name = 'R4: a weight that is not an integer'; Rules = @('R4'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $inside 'Aloe:28' 'Aloe:abc' } }
    @{ Name = 'R4: a negative weight'; Rules = @('R4'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $outside 'Vermin:1' 'Vermin:-1' } }
    @{ Name = 'R4: a name that is not in spread.tsv'; Rules = @('R4'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $outside 'Vermin:1' 'Vermin:1, Zorp:3' } }
    @{ Name = 'R4: a monster listed twice on one list'; Rules = @('R4'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $outside 'Vermin:1' 'Vermin:1, Vermin:2' } }
    @{ Name = 'R4: a spread.tsv monster owned by LunarConfig on no moon'; Rules = @('R4'); Mutate = { param($c) $c.Spread.Add("Zorp`tinside`tauthor`t`tLunarConfig`t") } }

    @{ Name = 'R5: a weight other than the rule'; Rules = @('R5'); Mutate = { param($c) Replace-InValue $c $moonsFile $heap $inside 'Eye Monster:5' 'Eye Monster:6' } }
    @{ Name = 'R5: a monster on a moon outside its home tiers'; Rules = @('R5'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $inside 'Girl:1' 'Girl:1, Passenger:1' } }
    @{ Name = 'R5: a homed monster missing from a moon'; Rules = @('R5'); Mutate = { param($c) Replace-InValue $c $moonsFile $heap $inside 'Harmonic:6, ' '' } }
    @{ Name = 'R5: halfway weight rounds half up (22.5 is 23, not 22)'; Rules = @('R5'); Mutate = { param($c) Replace-InValue $c $moonsFile $gratar $daytime 'Beetle Bull:23' 'Beetle Bull:22' } }

    @{ Name = 'R6: two moons of one tier with the same inside list'; Rules = @('R6'); Mutate = { param($c) Set-Value $c $moonsFile $heap $inside (Get-Value $c $moonsFile $faith $inside) } }

    @{ Name = 'R7: a MoonWeightOverrides row'; Rules = @('R7'); Mutate = { param($c) Add-Row $c 'y4ngz.lethalcompany.anomalies.cfg' 'Spawning' 'MoonWeightOverrides' 'Vindict:10' } }
    @{ Name = 'R7: a Biodiversity rarity row'; Rules = @('R7'); Mutate = { param($c) Add-Row $c 'me.biodiversity.coilcrab.cfg' 'Misc' 'CoilCrabRarity' 'Offense:85' } }
    @{ Name = 'R7: a Scopophobia SpawnWeight row'; Rules = @('R7'); Mutate = { param($c) Add-Row $c 'Scopophobia.cfg' 'Experimentation Spawn Settings' 'SpawnWeight' '10' } }
    @{ Name = 'R7: Coil Crab on a LunarConfig list'; Rules = @('R7'); Mutate = { param($c) Replace-InValue $c $moonsFile $gratar $daytime 'Beetle Bull:23' 'Beetle Bull:23, Coil Crab:8' } }
    @{ Name = 'R7: Coil Crab on a seated moon''s inside list'; Rules = @('R4', 'R7'); Mutate = { param($c) Replace-InValue $c $moonsFile $heap $inside 'Puffer:34' 'Puffer:34, Coil Crab:8' } }
    @{ Name = 'R7: Coil Crab on an unseated section''s list'; Rules = @('R3', 'R7'); Mutate = { param($c) Add-Row $c $moonsFile 'Gordion - lethal_company:gordion' $daytime 'Coil Crab:5' } }

    @{ Name = 'R8: a weather on a vanilla moon'; Rules = @('R8'); Mutate = { param($c) Replace-InValue $c $registry 'Modded Weather: Hurricane' 'Level filter' 'Vindict;' 'Vindict;Experimentation;' } }
    @{ Name = 'R8: a weather on a blacklisted moon'; Rules = @('R8'); Mutate = { param($c) Replace-InValue $c $registry 'Modded Weather: Hurricane' 'Level filter' 'Scald;' 'Scald;Atlantica;' } }
    @{ Name = 'R8: a weather on a moon outside its tiers'; Rules = @('R8'); Mutate = { param($c) Replace-InValue $c $registry 'Modded Weather: Hallowed' 'Level filter' 'Release' 'Release;Heap' } }
    @{ Name = 'R8: a whitelist moon missing'; Rules = @('R8'); Mutate = { param($c) Replace-InValue $c $registry 'Modded Weather: Forsaken' 'Level filter' 'Core;' '' } }
    @{ Name = 'R8: filtering switched off'; Rules = @('R8'); Mutate = { param($c) Set-Value $c $registry 'Modded Weather: Minefield' 'Filtering option' 'false' } }

    @{ Name = 'R9: Wyskhansin not hidden'; Rules = @('R9'); Mutate = { param($c) Set-Value $c $generated 'Moons' 'Wyskhansin Stay Hidden' 'false' } }
    @{ Name = 'R9: Wyskhansin given a LunarConfig moon row'; Rules = @('R3', 'R9'); Mutate = { param($c) Add-Row $c $moonsFile 'Wyskhansin - granductor:wyskhansin' 'Configure Content' 'true' } }

    @{ Name = 'R10: LethalLevelLoader content configuration on'; Rules = @('R10'); Mutate = { param($c) Add-Row $c 'LethalLevelLoader.cfg' 'Content Configuration' 'Enable Content Configuration' 'true' } }

    @{ Name = 'R11: a bare Vindict does not resolve'; Rules = @('R11', 'R12'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 1' 'UnlockMoons' '67-2 Vindict' 'Vindict' } }
    @{ Name = 'R11: a name that is no chart moon'; Rules = @('R11'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 1' 'UnlockMoons' 'Syndication' 'Syndication, Nowhere' } }

    @{ Name = 'R12: a tier that no quota unlocks'; Rules = @('R12'); Mutate = { param($c) Remove-Row $c $takeover 'Quota 1' 'UnlockConstellations' } }
    @{ Name = 'R12: the first tier in an unlock row'; Rules = @('R12'); Mutate = { param($c) Set-Value $c $takeover 'Quota 1' 'UnlockConstellations' 'Industrial, Frontier' } }
    @{ Name = 'R12: a tier moon missing from UnlockMoons'; Rules = @('R12'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 3' 'UnlockMoons' ', Alcatras' '' } }
    @{ Name = 'R12: a first tier moon in UnlockMoons'; Rules = @('R12'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 7' 'UnlockMoons' 'Wyskhansin' 'Wyskhansin, Heap' } }
    @{ Name = 'R12: tier unlocks that do not rise in tier order'; Rules = @('R12'); Mutate = { param($c)
            Set-Cell $c $takeover 'Quota 2' 'UnlockConstellations' 1 'Quota 9'
            Set-Cell $c $takeover 'Quota 2' 'UnlockMoons' 1 'Quota 9' } }
    @{ Name = 'R12: a tier that opens at a quota other than the ladder''s'; Rules = @('R12'); Mutate = { param($c)
            Set-Cell $c $takeover 'Quota 2' 'UnlockConstellations' 1 'Quota 4'
            Set-Cell $c $takeover 'Quota 2' 'UnlockMoons' 1 'Quota 4' } }
    @{ Name = 'R12: an UnlockMoons list with an extra moon'; Rules = @('R12'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 2' 'UnlockMoons' 'Polarus' 'Polarus, Thalasso' } }
    @{ Name = 'R12: an unlock row at a quota the ladder opens nothing at'; Rules = @('R12'); Mutate = { param($c) Add-Row $c $takeover 'Quota 4' 'UnlockMoons' 'Offense' } }
    @{ Name = 'R12: an unlock row whose note says draft'; Rules = @('R12'); Mutate = { param($c) Set-Cell $c $takeover 'Quota 5' 'UnlockMoons' 4 'Draft ladder' } }
    @{ Name = 'R12: a Mode that ignores the unlock rows'; Rules = @('R12'); Mutate = { param($c) Add-Row $c $takeover 'Quota 1' 'Mode' 'TakeoverOnly' } }
    @{ Name = 'R4: a LunarConfig monster at weight 0 on every moon'; Rules = @('R4'); Mutate = { param($c)
            for ($i = 0; $i -lt $c.Config.Count; $i++) {
                if ($c.Config[$i].StartsWith("$moonsFile`t", [StringComparison]::Ordinal)) { $c.Config[$i] = [regex]::Replace($c.Config[$i], '\bAloe:\d+', 'Aloe:0') }
            } } }

    @{ Name = 'R13: a vanilla weight changed on a vanilla moon'; Rules = @('R13'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $inside 'Centipede:51' 'Centipede:52' } }
    @{ Name = 'R13: a vanilla enemy removed from a vanilla moon'; Rules = @('R13'); Mutate = { param($c) Replace-InValue $c $moonsFile $experimentation $inside 'Flowerman:13, ' '' } }
    @{ Name = 'R13: a baseline weight of 0 shipped above 0'; Rules = @('R13'); Mutate = { param($c) $c.Vanilla.Add("Experimentation`tinside`tGirl`t0") } }
    @{ Name = 'a baseline weight of 0 passes when the list omits the enemy'; Rules = @(); Mutate = { param($c) $c.Vanilla.Add("Experimentation`tinside`tCadaver Bloom`t0") } }

    @{ Name = 'R14: a weight entry that names no real contract'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'Defuse=4' } }
    @{ Name = 'R14: a tier that is not one of the six'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Voidline:' 'Void:' } }
    @{ Name = 'R14: an entry the parser would skip (Survey=x)'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'Survey=x' } }
    @{ Name = 'R14: an entry the parser would skip (Survey:4)'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'Survey:4' } }
    @{ Name = 'R14: a contract name in another case'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'survey=4' } }
    @{ Name = 'R14: a tier that names no contract of one member'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'None=8,' '' } }
    @{ Name = 'R14: a contract named twice in one tier'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'Survey=4,Survey=4' } }
    @{ Name = 'R14: a tier named twice'; Rules = @('R14'); Mutate = { param($c) Set-Value $c $company 'Contracts' $weights ((Get-Value $c $company 'Contracts' $weights) + ';Frontier:None=20') } }
    @{ Name = 'R14: a tier missing from the string'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights ';Unhallowed:None=2,Whistleblower=3,BlackoutAudit=3,ShadowRaid=4,ContainmentBreach=6,Survey=0,Payload=0,PestControl=0,WasteDisposal=0,LguDataRetrieval=0,LguExtermination=1,LguExtraction=0,LguExorcism=1,LguDefusal=0' '' } }
    @{ Name = 'R14: an empty part in the string'; Rules = @('R14'); Mutate = { param($c) Set-Value $c $company 'Contracts' $weights ((Get-Value $c $company 'Contracts' $weights) + ';') } }
    @{ Name = 'R14: a shipped weight that differs from contracts.tsv'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' 'Survey=5' } }
    @{ Name = 'R14: contracts.tsv changed so the shipped string no longer matches'; Rules = @('R14'); Mutate = { param($c) $at = Find-Line $c.Contracts "Frontier`tSurvey`t"; $c.Contracts[$at] = "Frontier`tSurvey`t5" } }
    @{ Name = 'R14: contracts.tsv without one tier and contract row'; Rules = @('R14'); Mutate = { param($c) $c.Contracts.RemoveAt((Find-Line $c.Contracts "Wreckage`tPayload`t")) } }
    @{ Name = 'R14: contracts.tsv with a negative weight'; Rules = @('R14'); Mutate = { param($c) $at = Find-Line $c.Contracts "Frontier`tSurvey`t"; $c.Contracts[$at] = "Frontier`tSurvey`t-4" } }
    @{ Name = 'R14: contracts.tsv names a tier that is not on the chart'; Rules = @('R14'); Mutate = { param($c) $c.Contracts.Add("Void`tSurvey`t1") } }
    @{ Name = 'R14: the weights row is missing'; Rules = @('R14'); Mutate = { param($c) Remove-Row $c $company 'Contracts' $weights } }
    @{ Name = 'R14: the weights key in other case'; Rules = @('R14'); Mutate = { param($c) Set-Cell $c $company 'Contracts' $weights 2 'constellation contract weights' } }
    @{ Name = 'R14: a tier in lower case'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Frontier:' 'frontier:' } }
    @{ Name = 'R14: a tier name cut short'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Frontier:' 'Front:' } }
    @{ Name = 'R14: a number in place of a contract name'; Rules = @('R14'); Mutate = { param($c) Replace-InValue $c $company 'Contracts' $weights 'Survey=4' '7=4' } }

    @{ Name = 'R15: Escalations Enabled false'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Enabled' 'false' } }
    @{ Name = 'R15: Escalations Enabled row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'Enabled' } }
    @{ Name = 'R15: Stranger forced every round'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Stranger Force Every Round' 'true' } }
    @{ Name = 'R15: Blacksite Retrieval forced every round'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Blacksite Retrieval Force Every Round' 'true' } }
    @{ Name = 'R15: Congregation forced every round'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Congregation Force Every Round' 'true' } }
    @{ Name = 'R15: a Force Every Round row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'Congregation Force Every Round' } }
    @{ Name = 'R15: a Force Every Round row repeated in other case with another value'; Rules = @('R15'); Mutate = { param($c) Add-Row $c $company 'escalations' 'stranger force every round' 'true' } }
    @{ Name = 'R15: a Force Every Round key in other case'; Rules = @('R15'); Mutate = { param($c) Set-Cell $c $company 'Escalations' 'Stranger Force Every Round' 2 'stranger force every round' } }
    @{ Name = 'R15: No Escalation Weight differs'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'No Escalation Weight' '1' } }
    @{ Name = 'R15: No Escalation Weight row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'No Escalation Weight' } }
    @{ Name = 'R15: Stranger Chance differs'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Stranger Chance' '0.1' } }
    @{ Name = 'R15: Stranger Chance row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'Stranger Chance' } }
    @{ Name = 'R15: Blacksite Retrieval Chance differs'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Blacksite Retrieval Chance' '0.1' } }
    @{ Name = 'R15: Blacksite Retrieval Chance row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'Blacksite Retrieval Chance' } }
    @{ Name = 'R15: Congregation Enabled true'; Rules = @('R15'); Mutate = { param($c) Set-Value $c $company 'Escalations' 'Congregation Enabled' 'true' } }
    @{ Name = 'R15: Congregation Enabled row missing'; Rules = @('R15'); Mutate = { param($c) Remove-Row $c $company 'Escalations' 'Congregation Enabled' } }

    @{ Name = 'R23: HideManagerGameObject false'; Rules = @('R23'); Mutate = { param($c) Set-Value $c $bepInEx 'Chainloader' 'HideManagerGameObject' 'false' } }
    @{ Name = 'R23: the HideManagerGameObject row missing'; Rules = @('R23'); Mutate = { param($c) Remove-Row $c $bepInEx 'Chainloader' 'HideManagerGameObject' } }
    @{ Name = 'R23: the Chainloader section in other case'; Rules = @('R23'); Mutate = { param($c) Rename-Section $c $bepInEx 'Chainloader' 'chainloader' } }

    @{ Name = 'R16: fuel enabled'; Rules = @('R16'); Mutate = { param($c) Set-Value $c $shipSystems 'Fuel' 'Enabled' 'true' } }
    @{ Name = 'R16: the fuel Enabled row missing'; Rules = @('R16'); Mutate = { param($c) Remove-Row $c $shipSystems 'Fuel' 'Enabled' } }
    @{ Name = 'R16: Fuel Efficiency Enabled true'; Rules = @('R16'); Mutate = { param($c) Set-Value $c $shipSystems 'Ship Upgrades' 'Fuel Efficiency Enabled' 'true' } }
    @{ Name = 'R16: the Fuel Efficiency Enabled row missing'; Rules = @('R16'); Mutate = { param($c) Remove-Row $c $shipSystems 'Ship Upgrades' 'Fuel Efficiency Enabled' } }
    @{ Name = 'R16: the Fuel section in other case'; Rules = @('R16'); Mutate = { param($c) Rename-Section $c $shipSystems 'Fuel' 'fuel' } }

    @{ Name = 'R17: a shipped tier price that differs from economy.tsv'; Rules = @('R17'); Mutate = { param($c) Set-Value $c $generated 'Constellation Industrial' 'Industrial constellationPrice' '801' } }
    @{ Name = 'R17: an approved yes value with no shipped row'; Rules = @('R17'); Mutate = { param($c) Remove-Row $c $company 'Quota' 'Starting Quota' } }
    @{ Name = 'R17: a yes row spelled in other case'; Rules = @('R17'); Mutate = { param($c) Set-Cell $c $company 'Quota' 'Starting Quota' 2 'starting quota' } }
    @{ Name = 'R17: an economy row the table does not hold'; Rules = @('R17'); Mutate = { param($c) Add-Row $c $shipSystems 'Ship Upgrades' 'Turret Price' '500' } }
    @{ Name = 'R17: an unapproved One-Time Purchase row'; Rules = @('R17'); Mutate = { param($c) Add-Row $c $generated 'Constellation Industrial' 'Industrial One-Time Purchase' 'true' } }
    @{ Name = 'R17: a shipped takeover reward with another value'; Rules = @('R17'); Mutate = { param($c) Set-Value $c $takeover 'Quota 1' 'GrantGroupCredits' '999' } }
    @{ Name = 'R17: an approved takeover reward with no shipped row'; Rules = @('R17'); Mutate = { param($c) Remove-Row $c $takeover 'Quota 4' 'GrantTokensPerPlayer' } }
    @{ Name = 'R17: a shipped later row with another value'; Rules = @('R17'); Mutate = { param($c)
            Set-EconomyShips $c $takeover 'Quota 1' 'GrantGroupCredits' 'later'
            Set-Value $c $takeover 'Quota 1' 'GrantGroupCredits' '999' } }
    @{ Name = 'R17: a table ships value that is neither yes nor later'; Rules = @('R17'); Mutate = { param($c) Set-EconomyShips $c $generated 'Constellation Industrial' 'Industrial constellationPrice' 'maybe' } }
    @{ Name = 'R17: a table row listed twice'; Rules = @('R17'); Mutate = { param($c) Add-EconomyRow $c $generated 'Constellation Frontier' 'Frontier constellationPrice' '0' 'yes' } }
    @{ Name = 'R17: a table row that is not an economy key'; Rules = @('R17'); Mutate = { param($c) Add-EconomyRow $c 'Zorp.cfg' 'Zorp' 'Zorp' '1' 'later' } }
    @{ Name = 'R17: a repeated [Quota] row in other case with another value'; Rules = @('R17'); Mutate = { param($c) Add-Row $c $company 'quota' 'starting quota' '301' } }
    @{ Name = 'a shipped later row with the approved value passes'; Rules = @(); Mutate = { param($c) Set-EconomyShips $c $takeover 'Quota 2' 'GrantGroupCredits' 'later' } }

    @{ Name = 'R18: a tier with an approved price above 0'; Rules = @('R18'); Mutate = { param($c) Set-TierPrice $c 'Wreckage' '100' } }
    # Removing the Terminal price from the config as well fails R1 (no price row) beside R18 (no approved price); R17 stays quiet because table and config agree.
    @{ Name = 'R18: a tier with no approved price'; Rules = @('R1', 'R18'); Mutate = { param($c)
            Remove-EconomyRow $c $generated 'Constellation Terminal' 'Terminal constellationPrice'
            Remove-Row $c $generated 'Constellation Terminal' 'Terminal constellationPrice' } }
    @{ Name = 'R18: a chart moon with an approved LethalConstellations price above 0'; Rules = @('R18'); Mutate = { param($c)
            Set-Value $c $generated 'Moons' 'Heap Price' '5'
            Set-EconomyValue $c $generated 'Moons' 'Heap Price' '5' } }
    @{ Name = 'R18: a seated moon without its LethalConstellations price'; Rules = @('R18'); Mutate = { param($c)
            Remove-EconomyRow $c $generated 'Moons' 'Heap Price'
            Remove-Row $c $generated 'Moons' 'Heap Price' } }
    @{ Name = 'R18: the hidden moon without its LethalConstellations price'; Rules = @('R18'); Mutate = { param($c)
            Remove-EconomyRow $c $generated 'Moons' 'Wyskhansin Price'
            Remove-Row $c $generated 'Moons' 'Wyskhansin Price' } }
    @{ Name = 'R18: a seated moon with an approved LunarConfig Route Price above 0'; Rules = @('R18'); Mutate = { param($c)
            Set-Value $c $moonsFile $heap 'Route Price' '5'
            Set-EconomyValue $c $moonsFile $heap 'Route Price' '5' } }
    @{ Name = 'R18: a seated moon without its LunarConfig Route Price'; Rules = @('R18'); Mutate = { param($c)
            Remove-EconomyRow $c $moonsFile $heap 'Route Price'
            Remove-Row $c $moonsFile $heap 'Route Price' } }
    @{ Name = 'R17: a shipped moon price the table does not hold'; Rules = @('R17', 'R18'); Mutate = { param($c) Remove-EconomyRow $c $generated 'Moons' 'Heap Price' } }
    @{ Name = 'R3: the central Route Price switch off'; Rules = @('R3'); Mutate = { param($c) Set-Value $c $central 'Enabled Moon Settings' 'Route Price' 'false' } }
    @{ Name = 'R3: a Route Price row in a section that is not a seated moon'; Rules = @('R3', 'R17'); Mutate = { param($c) Add-Row $c $moonsFile 'Gordion - lethal_company:gordion' 'Route Price' '0' } }

    @{ Name = 'R19: takeover credits drop from one quota to the next'; Rules = @('R19'); Mutate = { param($c) Set-Reward $c 'Quota 5' 'GrantGroupCredits' '200' } }
    @{ Name = 'R19: Quotas 10 And Later grants fewer credits than Quota 9'; Rules = @('R19'); Mutate = { param($c) Set-Reward $c 'Quotas 10 And Later' 'GrantGroupCredits' '400' } }
    @{ Name = 'R19: a quota that grants 0 tokens'; Rules = @('R19'); Mutate = { param($c) Set-Reward $c 'Quota 4' 'GrantTokensPerPlayer' '0' } }
    @{ Name = 'R19: a quota missing from the table'; Rules = @('R17', 'R19'); Mutate = { param($c) Remove-EconomyRow $c $takeover 'Quota 3' 'GrantGroupCredits' } }
    @{ Name = 'R19: a shipped GrantShipFuel row'; Rules = @('R19'); Mutate = { param($c) Add-Row $c $takeover 'Quota 1' 'GrantShipFuel' '10' } }
    @{ Name = 'R19: a shipped GrantItems row'; Rules = @('R19'); Mutate = { param($c) Add-Row $c $takeover 'Quota 1' 'GrantItems' 'Flashlight' } }

    @{ Name = 'R20: a shipped Fuel Pricing row'; Rules = @('R20'); Mutate = { param($c) Add-Row $c $shipSystems 'Fuel Pricing' 'Emergency Moon Price' '100' } }
    @{ Name = 'R20: a shipped Fuel Moon Prices row'; Rules = @('R20'); Mutate = { param($c) Add-Row $c $shipSystems 'Fuel Moon Prices' 'Experimentation' '10' } }

    @{ Name = 'R21: a tier opened by two quotas'; Rules = @('R21'); Mutate = { param($c) Set-LadderCell $c 8 1 'Unhallowed' } }
    @{ Name = 'R21: a quota missing from the ladder'; Rules = @('R21'); Mutate = { param($c) $c.Ladder.RemoveAt((Find-Line $c.Ladder "4`t")) } }
    @{ Name = 'R21: the starting tier opened by a quota'; Rules = @('R21'); Mutate = { param($c) Set-LadderCell $c 4 1 'Frontier' } }
    @{ Name = 'R21: tiers that do not rise with the quota'; Rules = @('R12', 'R21'); Mutate = { param($c) Set-LadderCell $c 6 1 'Wreckage'; Set-LadderCell $c 2 1 '' } }
    @{ Name = 'R21: a fingerprint that is not 16 lowercase hex characters'; Rules = @('R21', 'R22'); Mutate = { param($c) Set-LadderCell $c 1 3 '201A62B2446AE9B2' } }
    @{ Name = 'R21: a quota listed twice'; Rules = @('R21'); Mutate = { param($c) $c.Ladder.Add("4`t`tHOLDING PATTERN`t5e5fdfef7a6e16d2") } }
    @{ Name = 'R21: quota 10'; Rules = @('R21'); Mutate = { param($c) $c.Ladder.Add("10`t`tTENTH`t5e5fdfef7a6e16d2") } }
    @{ Name = 'R21: quota 01 (not a whole number from 1 to 9)'; Rules = @('R21'); Mutate = { param($c) $c.Ladder.Add("01`t`tFIRST`t5e5fdfef7a6e16d2") } }
    @{ Name = 'R21: a tier the chart does not have'; Rules = @('R21'); Mutate = { param($c) Set-LadderCell $c 4 1 'Atlantis' } }
    @{ Name = 'R21: a tier after Frontier that no quota opens'; Rules = @('R12', 'R21'); Mutate = { param($c) Set-LadderCell $c 7 1 '' } }
    @{ Name = 'R21: a quota with a blank name'; Rules = @('R21', 'R22'); Mutate = { param($c) Set-LadderCell $c 4 2 ' ' } }

    @{ Name = 'R22: a quota with no Dialogue row'; Rules = @('R22'); Mutate = { param($c) Remove-Row $c $takeover 'Quota 4' 'Dialogue' } }
    @{ Name = 'R22: a quota with no Name row'; Rules = @('R22'); Mutate = { param($c) Remove-Row $c $takeover 'Quota 4' 'Name' } }
    @{ Name = 'R22: a Name that differs from the ladder'; Rules = @('R22'); Mutate = { param($c) Set-Value $c $takeover 'Quota 1' 'Name' 'Cleared for Industrial' } }
    @{ Name = 'R22: a changed line (fingerprint mismatch)'; Rules = @('R22'); Mutate = { param($c) Replace-InValue $c $takeover 'Quota 3' 'Dialogue' 'quota three' 'quota 3' } }
    @{ Name = 'R22: a Dialogue of one \n break'; Rules = @('R22'); Mutate = { param($c) Set-Dialogue $c 4 '\n' } }
    @{ Name = 'R22: a Dialogue of only \n breaks and spaces'; Rules = @('R22'); Mutate = { param($c) Set-Dialogue $c 4 '\n \n' } }
    @{ Name = 'R22: a line over the 1000-character cut'; Rules = @('R22'); Mutate = { param($c) Set-Dialogue $c 6 ('x' + (' ' * 1100) + 'y') } }
    @{ Name = 'R22: a line over the typing limit'; Rules = @('R22'); Mutate = { param($c) Set-Dialogue $c 6 ('x' * 271) } }
    @{ Name = 'R22: a line holding \t'; Rules = @('R22'); Mutate = { param($c) Replace-InDialogue $c 1 'it says so' 'it says\tso' } }
    @{ Name = 'R22: a line with a rich-text tag'; Rules = @('R22'); Mutate = { param($c) Replace-InDialogue $c 1 'soundcloud' '<b>soundcloud</b>' } }
    @{ Name = 'R22: a line with a non-ASCII character'; Rules = @('R22'); Mutate = { param($c) Replace-InDialogue $c 1 'i''m' ("i$([char]0x2019)m") } }
    @{ Name = 'R22: a DialogueFile row'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'Quota 1' 'DialogueFile' 'lines.txt' } }
    @{ Name = 'R22: RandomizeDialogue true'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'Presentation' 'RandomizeDialogue' 'TRUE' } }
    @{ Name = 'R22: a typewriter speed that shrinks the typing limit'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'Presentation' 'Typewriter Speed' '0.06' } }
    @{ Name = 'R22: a typewriter speed that is not a number'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'Presentation' 'Typewriter Speed' 'fast' } }
    @{ Name = 'R22: a typewriter speed of 0'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'Presentation' 'Typewriter Speed' '0' } }
    @{ Name = 'R22: a takeover duration that is not a number'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'General' 'Takeover Duration' 'long' } }
    @{ Name = 'R22: a takeover duration of 0'; Rules = @('R22'); Mutate = { param($c) Add-Row $c $takeover 'General' 'Takeover Duration' '0' } }
    @{ Name = 'R22: a longer takeover duration keeps the lines passing'; Rules = @(); Mutate = { param($c) Add-Row $c $takeover 'General' 'Takeover Duration' '14' } }

    @{ Name = 'R24: an author weight changed'; Rules = @('R24'); Mutate = { param($c) Replace-InValue $c $moonsFile $heap 'Possible Interiors' 'Level1Flow:300' 'Level1Flow:301' } }
    @{ Name = 'R24: an added entry missing'; Rules = @('R24'); Mutate = { param($c) Replace-InValue $c $moonsFile $heap 'Possible Interiors' ', DrainsFlow:4428' '' } }
    @{ Name = 'R24: a Possible Interiors row for a moon not in interiors.tsv'; Rules = @('R24'); Mutate = { param($c) Add-Row $c $moonsFile $experimentation 'Possible Interiors' 'Level1Flow:1' } }
    @{ Name = 'R24: an added weight off the 10 percent share'; Rules = @('R24'); Mutate = { param($c)
            Replace-InValue $c $moonsFile $heap 'Possible Interiors' 'DrainsFlow:4428' 'DrainsFlow:1000'
            $at = Find-Line $c.Interiors "Heap`t"
            $c.Interiors[$at] = $c.Interiors[$at].Replace('DrainsFlow:4428', 'DrainsFlow:1000') } }

    @{ Name = 'R25: the selection algorithm is Registry'; Rules = @('R25'); Mutate = { param($c) Set-Value $c $registry '|WeatherSelection' 'Weather Selection Algorithm' 'Registry' } }
    @{ Name = 'R25: the first day is not clear'; Rules = @('R25'); Mutate = { param($c) Set-Value $c $registry '|WeatherSelection' 'First Day Clear Weather' 'false' } }

    @{ Name = 'R26: an XP value at 1x'; Rules = @('R26'); Mutate = { param($c) Set-Value $c $upgrades 'XP Sources' 'Body Retrieval - XP Per Body' '30' } }
    @{ Name = 'R26: Failed Contracts - XP missing'; Rules = @('R26'); Mutate = { param($c) Remove-Row $c $upgrades 'XP Sources' 'Failed Contracts - XP' } }
    @{ Name = 'R26: Failed Contracts - XP above 0'; Rules = @('R26'); Mutate = { param($c) Set-Value $c $upgrades 'XP Sources' 'Failed Contracts - XP' '5' } }
    @{ Name = 'R26: an XP row that xp.tsv does not list'; Rules = @('R26'); Mutate = { param($c) Add-Row $c $upgrades 'XP Sources' 'Monster Kills - XP Multiplier' '1' } }
    @{ Name = 'R26: an extra XP row in another case'; Rules = @('R26'); Mutate = { param($c) Add-Row $c $upgrades 'XP Sources' 'body retrieval - XP Per Body' '30' } }
    @{ Name = 'R26: an XP row in another section case'; Rules = @('R26'); Mutate = { param($c) Add-Row $c $upgrades 'XP sources' 'Monster Kills - XP Per Power Level' '24' } }
)

$artifacts = [IO.Path]::GetFullPath(([string](& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)).Trim())
$scratch = Join-Path $artifacts "ModpackMoonChecks-$PID"
$scratchMoons = Join-Path $scratch 'moons'
$scratchConfig = Join-Path $scratch 'config-values.tsv'
$moonFiles = 'chart.tsv', 'spread.tsv', 'weather.tsv', 'vanilla.tsv', 'contracts.tsv', 'economy.tsv', 'ladder.tsv', 'interiors.tsv', 'xp.tsv'
New-Item -ItemType Directory -Path $scratchMoons -Force | Out-Null

$failed = 0
try {
    foreach ($case in $cases) {
        $copy = @{
            Config = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines($configPath))
            Chart = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'chart.tsv')))
            Spread = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'spread.tsv')))
            Weather = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'weather.tsv')))
            Vanilla = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'vanilla.tsv')))
            Contracts = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'contracts.tsv')))
            Economy = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'economy.tsv')))
            Ladder = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'ladder.tsv')))
            Interiors = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'interiors.tsv')))
            Xp = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines((Join-Path $moonDir 'xp.tsv')))
        }
        & $case.Mutate $copy
        [IO.File]::WriteAllLines($scratchConfig, $copy.Config)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'chart.tsv'), $copy.Chart)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'spread.tsv'), $copy.Spread)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'weather.tsv'), $copy.Weather)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'vanilla.tsv'), $copy.Vanilla)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'contracts.tsv'), $copy.Contracts)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'economy.tsv'), $copy.Economy)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'ladder.tsv'), $copy.Ladder)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'interiors.tsv'), $copy.Interiors)
        [IO.File]::WriteAllLines((Join-Path $scratchMoons 'xp.tsv'), $copy.Xp)

        $ErrorActionPreference = 'Continue'
        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $checker -ConfigValuesPath $scratchConfig -MoonDataDir $scratchMoons 2>&1 | Out-String
        $exitCode = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'

        $problems = [Collections.Generic.List[string]]::new()
        $expectedExit = if (@($case.Rules).Count -eq 0) { 0 } else { 1 }
        if ($exitCode -ne $expectedExit) { $problems.Add("exit $exitCode, expected $expectedExit") }
        $found = @([regex]::Matches($output, '(?m)^RULE (R\d+):') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
        $wanted = @($case.Rules | Sort-Object)
        if (($found -join ',') -cne ($wanted -join ',')) { $problems.Add("failing rules '$($found -join ',')', expected '$($wanted -join ',')'") }

        if ($problems.Count -eq 0) { Write-Output "PASS: $($case.Name)" }
        else {
            $failed++
            Write-Output "FAIL: $($case.Name)"
            foreach ($problem in $problems) { Write-Output "  - $problem" }
            Write-Output (($output.TrimEnd() -split "`r?`n" | ForEach-Object { "    | $_" }) -join [Environment]::NewLine)
        }
    }
}
finally {
    foreach ($name in $moonFiles) { Remove-Item -LiteralPath (Join-Path $scratchMoons $name) -Force -ErrorAction SilentlyContinue }
    Remove-Item -LiteralPath $scratchConfig -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $scratchMoons -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $scratch -Force -ErrorAction SilentlyContinue
}

Write-Output "Modpack moon checks: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
