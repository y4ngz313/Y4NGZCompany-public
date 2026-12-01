<#
.SYNOPSIS
    Check the modpack's pinned dependencies against Thunderstore and the source Gale profile.
.DESCRIPTION
    Reads release/modpack/pack.json, pins.txt and first-party.tsv (and the changelogs
    first-party.tsv names), then compares every pin with the live Thunderstore listing and
    with the mods of the source Gale profile. Per pin, a failure is:

      - the pinned version does not exist (package unpublished, version missing or removed);
      - the package is deprecated;
      - the package is pinned more than once;
      - more than one member of a pack.json `conflicts` group is pinned;
      - the profile holds the package disabled;
      - a local profile entry (enabled or disabled) is a copy of a pinned package: its name is the
        package name, optionally prefixed `Namespace-` or `Namespace_` and optionally followed by a
        version tail such as `-1.2.0`; its version field is ignored;
      - a Y4NGZ313 package listed in pack.json `excluded` is pinned;
      - a first-party (Y4NGZ313) pin is above the live latest version or unpublished.

    A pin to a same-repo release candidate (a first-party.tsv row of this repo whose changelog
    top version equals the pin) that is not yet uploaded, because its package is unpublished or
    the pin is above the live latest version, turns the first and last failure into the warning
    `upload <Name> <version> first`; a version whose is_active is false always fails. A pin
    below the live latest version is a warning that names the latest. Unavailable live data for
    any pin is reported and takes precedence over failures. A local profile entry that matches no
    pin is a warning. Nothing is written.
.PARAMETER Offline
    JSON file of recorded data: {"packages": {"Namespace-Name": null | {"error": "..."} |
    {"is_deprecated", "latest": {"version_number"}, "versions": {"x.y.z": {"is_active"}}}},
    "profile": {"name", "mods": [{"fullName", "enabled"} | {"local": true, "name", "version", "enabled"}]}}.
    "local": true marks a locally imported entry, which has a "name" and an optional "version" (absent, null
    or "" for a zip without a manifest); omitted means Thunderstore with a "fullName". A pin whose key is
    missing is unavailable. Without it, Thunderstore and the Gale database are read live.
.PARAMETER RepoRoot
    Repository root to read. Defaults to the repository that contains this script.
.PARAMETER DatabasePath
    Gale database for live mode. Defaults to %APPDATA%\com.kesomannen.gale\data.sqlite3.
.PARAMETER ProfileName
    Gale profile for live mode. Defaults to pack.json sourceProfile.
.NOTES
    Exit codes: 0 pass (warnings allowed), 1 rule failure, 2 live data unavailable,
    3 local sources unreadable.
.EXAMPLE
    powershell -NoProfile -File release/modpack/check-pins.ps1
#>
[CmdletBinding()]
param(
    [string]$Offline,
    [string]$RepoRoot,
    [string]$DatabasePath,
    [string]$ProfileName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

. (Join-Path $PSScriptRoot 'PackShared.ps1')

$firstPartyNamespace = 'Y4NGZ313'
$versionPattern = '\d+\.\d+\.\d+'

function Get-JsonProperty {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    if ($property.Value -is [array]) { return , $property.Value }
    return $property.Value
}

function Invoke-ThunderstoreGet {
    # The parsed response, or $null for a 404; a 429 is retried with a growing pause, any other failure throws.
    param([string]$Uri)
    for ($attempt = 1; ; $attempt++) {
        try { return Invoke-RestMethod -Uri $Uri -Method Get -UseBasicParsing -TimeoutSec 30 -ErrorAction Stop }
        catch {
            $failure = $_.Exception
            $status = Get-JsonProperty (Get-JsonProperty $failure 'Response') 'StatusCode'
            if ($null -ne $status -and [int]$status -eq 404) { return $null }
            if ($null -ne $status -and [int]$status -eq 429 -and $attempt -lt 5) { Start-Sleep -Seconds (3 * $attempt); continue }
            throw "GET $Uri failed: $($failure.Message)"
        }
    }
}

function Get-LivePackage {
    # The offline-data entry of one package: $null (unpublished), {error} or the response fields the rules use.
    param([string]$Key, [string[]]$Versions)
    $uri = 'https://thunderstore.io/api/experimental/package/{0}/' -f $Key.Replace('-', '/')
    try {
        $package = Invoke-ThunderstoreGet $uri
        if ($null -eq $package) { return $null }
        $versionEntries = @{}
        foreach ($version in $Versions) {
            $detail = Invoke-ThunderstoreGet "$uri$version/"
            if ($null -ne $detail) { $versionEntries[$version] = @{ is_active = ((Get-JsonProperty $detail 'is_active') -ne $false) } }
        }
        return @{
            is_deprecated = ((Get-JsonProperty $package 'is_deprecated') -eq $true)
            latest = @{ version_number = [string](Get-JsonProperty (Get-JsonProperty $package 'latest') 'version_number') }
            versions = $versionEntries
        }
    }
    catch { return @{ error = $_.Exception.Message } }
}

function Get-LiveData {
    param($Pins, [string]$Database, [string]$GaleProfileName)
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $mods = @(Get-GaleProfileMods -DatabasePath $Database -ProfileName $GaleProfileName | Where-Object { $_.Backend -eq 'Thunderstore' -or $_.Backend -eq 'Local' } | ForEach-Object {
        if ($_.Backend -eq 'Local') { @{ local = $true; name = $_.Name; version = $_.Version; enabled = [bool]$_.Enabled } }
        else { @{ fullName = $_.FullName; enabled = [bool]$_.Enabled } }
    })
    $versionsByKey = @{}
    foreach ($pin in $Pins) {
        if (-not $versionsByKey.ContainsKey($pin.Key)) { $versionsByKey[$pin.Key] = [Collections.Generic.List[string]]::new() }
        $versionsByKey[$pin.Key].Add($pin.VersionText)
    }
    $packages = @{}
    foreach ($key in $versionsByKey.Keys) { $packages[$key] = Get-LivePackage -Key $key -Versions $versionsByKey[$key].ToArray() }
    return @{ packages = $packages; profile = @{ name = $GaleProfileName; mods = $mods } } | ConvertTo-Json -Depth 8 | ConvertFrom-Json
}

function Get-PackageState {
    param($PackageMap, [string]$Key)
    $state = @{ Status = 'Published'; Detail = ''; Deprecated = $false; Latest = $null; Versions = @{} }
    if (-not $PackageMap.ContainsKey($Key)) { $state.Status = 'Unavailable'; $state.Detail = 'no recorded response in the offline data'; return $state }
    $entry = $PackageMap[$Key]
    if ($null -eq $entry) { $state.Status = 'Unpublished'; return $state }
    if ($null -ne $entry.PSObject.Properties['error']) { $state.Status = 'Unavailable'; $state.Detail = "API failure: $($entry.error)"; return $state }
    $latest = [string](Get-JsonProperty (Get-JsonProperty $entry 'latest') 'version_number')
    if ($latest -notmatch "^$versionPattern$") { $state.Status = 'Unavailable'; $state.Detail = 'response has no x.y.z latest.version_number'; return $state }
    $state.Latest = [version]$latest
    $state.Deprecated = ((Get-JsonProperty $entry 'is_deprecated') -eq $true)
    $versions = Get-JsonProperty $entry 'versions'
    if ($null -ne $versions) {
        foreach ($property in $versions.PSObject.Properties) { $state.Versions[$property.Name] = ((Get-JsonProperty $property.Value 'is_active') -ne $false) }
    }
    return $state
}

try {
    if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
    if (-not (Test-Path -LiteralPath $RepoRoot -PathType Container)) { throw "RepoRoot is not a directory: $RepoRoot" }
    $RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).ProviderPath

    $pack = Read-Pack -Root $RepoRoot
    $excluded = Get-JsonProperty $pack 'excluded'
    $conflicts = Get-JsonProperty $pack 'conflicts'
    if ($excluded -isnot [array]) { throw "release/modpack/pack.json needs an 'excluded' array" }
    if ($conflicts -isnot [array]) { throw "release/modpack/pack.json needs a 'conflicts' array of arrays" }
    foreach ($group in $conflicts) {
        if ($group -isnot [array] -or @($group | Where-Object { $_ -isnot [string] -or $_ -notmatch '^\w+-\w+$' }).Count -gt 0) {
            throw "release/modpack/pack.json conflicts must hold arrays of Namespace-Name strings"
        }
    }
    $pins = @(Read-Pins -Root $RepoRoot)
    if ($pins.Count -eq 0) { throw 'release/modpack/pins.txt lists no pins' }
    $firstParty = @{}
    foreach ($row in @(Read-FirstParty -Root $RepoRoot)) { $firstParty[$row.Key] = $row }

    if (-not [string]::IsNullOrWhiteSpace($Offline)) {
        $data = Read-JsonFile -Path $Offline -Label "Offline data file $Offline"
    }
    else {
        if ([string]::IsNullOrWhiteSpace($DatabasePath)) { $DatabasePath = Join-Path $env:APPDATA 'com.kesomannen.gale\data.sqlite3' }
        if ([string]::IsNullOrWhiteSpace($ProfileName)) { $ProfileName = [string](Get-JsonProperty $pack 'sourceProfile') }
        if ([string]::IsNullOrWhiteSpace($ProfileName)) { throw 'No ProfileName given and pack.json has no sourceProfile' }
        $data = Get-LiveData -Pins $pins -Database $DatabasePath -GaleProfileName $ProfileName
    }
    $packages = Get-JsonProperty $data 'packages'
    if ($null -eq $packages -or $packages -is [string] -or $packages -is [array]) { throw "Offline data needs a 'packages' object keyed by Namespace-Name" }
    $galeProfile = Get-JsonProperty $data 'profile'
    $modList = Get-JsonProperty $galeProfile 'mods'
    if ($null -eq $galeProfile -or $modList -isnot [array]) { throw "Offline data needs a 'profile' object with a 'mods' array" }
    $profileLabel = [string](Get-JsonProperty $galeProfile 'name')
    $mods = @(foreach ($mod in $modList) {
        $enabled = ((Get-JsonProperty $mod 'enabled') -ne $false)
        if ((Get-JsonProperty $mod 'local') -eq $true) {
            $name = [string](Get-JsonProperty $mod 'name')
            if ($name -eq '') { throw 'The profile holds a local mod without a name' }
            $version = [string](Get-JsonProperty $mod 'version')
            [pscustomobject]@{
                Local = $true; Name = $name; Key = $null; Enabled = $enabled
                VersionText = $(if ($version -eq '') { 'no version' } else { $version })
                Label = $(if ($version -eq '') { $name } else { "$name-$version" })
            }
        }
        else {
            $fullName = [string](Get-JsonProperty $mod 'fullName')
            if ($fullName -eq '') { throw 'The profile holds a mod without a fullName' }
            $parsed = ConvertTo-Pin $fullName
            [pscustomobject]@{ Local = $false; Name = $fullName; Key = $(if ($null -eq $parsed) { $fullName } else { $parsed.Key }); Enabled = $enabled; VersionText = ''; Label = $fullName }
        }
    })
    $packageMap = @{}
    foreach ($property in $packages.PSObject.Properties) { $packageMap[$property.Name] = $property.Value }
}
catch {
    Write-Output "LOCAL SOURCES UNREADABLE - $($_.Exception.Message)"
    exit 3
}

$keys = @($pins | ForEach-Object { $_.Pin })
$sorted = @($pins)
[Array]::Sort($keys, $sorted, [StringComparer]::OrdinalIgnoreCase)
$pinsByKey = @{}
foreach ($pin in $sorted) {
    if (-not $pinsByKey.ContainsKey($pin.Key)) { $pinsByKey[$pin.Key] = [Collections.Generic.List[object]]::new() }
    $pinsByKey[$pin.Key].Add($pin)
}
$states = @{}
foreach ($key in $pinsByKey.Keys) { $states[$key] = Get-PackageState -PackageMap $packageMap -Key $key }

$findings = [Collections.Generic.List[object]]::new()
function Test-ModMatchesPin($Mod, $Pin) {
    if (-not $Mod.Local) { return $Mod.Key -eq $Pin.Key }
    # A local mod is a copy of the pin when its whole name is the package name, optionally behind the
    # namespace and optionally followed by a version tail (a separator, optional v, digit groups joined
    # by dots, optionally a - or + label); the local version field plays no part.
    $pattern = '^(?:' + [regex]::Escape($Pin.Namespace) + '[-_])?' + [regex]::Escape($Pin.Name) + '(?:[-_ ]v?\d+(?:\.\d+)*(?:[-+][A-Za-z0-9.-]+)?)?$'
    return $Mod.Name -match $pattern
}
$unavailable = [Collections.Generic.List[string]]::new()
foreach ($pin in $sorted) {
    $state = $states[$pin.Key]
    $isFirstParty = $pin.Namespace -eq $firstPartyNamespace
    $row = if ($firstParty.ContainsKey($pin.Key)) { $firstParty[$pin.Key] } else { $null }
    $candidate = $null -ne $row -and $row.SameRepo -and $row.Version -eq $pin.Version
    $failures = [Collections.Generic.List[string]]::new()
    $warnings = [Collections.Generic.List[string]]::new()

    if ($state.Status -eq 'Unavailable') { $unavailable.Add("LIVE $($pin.Pin): $($state.Detail)") }
    else {
        $removed = $state.Versions.ContainsKey($pin.VersionText) -and -not $state.Versions[$pin.VersionText]
        # A candidate is not uploaded yet only when its package is unpublished or the pin is above the live latest.
        $upload = $candidate -and -not $removed -and ($state.Status -eq 'Unpublished' -or $pin.Version -gt $state.Latest)
        $missing = $null
        if ($state.Status -eq 'Unpublished') { $missing = "pinned version $($pin.VersionText) does not exist: $($pin.Key) is unpublished" }
        elseif (-not $state.Versions.ContainsKey($pin.VersionText)) { $missing = "pinned version $($pin.VersionText) does not exist on Thunderstore" }
        elseif ($removed) { $missing = "pinned version $($pin.VersionText) was removed from Thunderstore (is_active is false)" }
        if ($null -ne $missing -and -not $upload) { $failures.Add($missing) }
        if ($state.Deprecated) { $failures.Add('package is deprecated on Thunderstore') }
        if ($isFirstParty -and -not $upload) {
            if ($state.Status -eq 'Unpublished') { $failures.Add('first-party package is unpublished') }
            elseif ($pin.Version -gt $state.Latest) { $failures.Add("first-party pin $($pin.VersionText) is above live latest $($state.Latest)") }
        }
        if ($state.Status -eq 'Published' -and $pin.Version -lt $state.Latest) { $warnings.Add("pin $($pin.VersionText) is below live latest $($state.Latest)") }
        if ($upload) { $warnings.Add("upload $($pin.Name) $($pin.VersionText) first") }
    }

    $sameKey = $pinsByKey[$pin.Key]
    if ($sameKey.Count -gt 1) { $failures.Add("package pinned more than once ($(($sameKey | ForEach-Object { $_.Pin }) -join ', '))") }
    foreach ($group in $conflicts) {
        $hit = @($sorted | Where-Object { $group -contains $_.Key })
        if (@($hit | ForEach-Object { $_.Key } | Sort-Object -Unique).Count -gt 1 -and [object]::ReferenceEquals($hit[0], $pin)) {
            $failures.Add("conflicting packages pinned together: $(($hit | ForEach-Object { $_.Pin }) -join ', ')")
        }
    }
    foreach ($mod in $mods) {
        if (-not (Test-ModMatchesPin $mod $pin)) { continue }
        if ($mod.Local) { $failures.Add("local mod $($mod.Name) $($mod.VersionText) ($(if ($mod.Enabled) { 'enabled' } else { 'disabled' })) shadows or duplicates this pin") }
        if (-not $mod.Enabled) { $failures.Add("profile '$profileLabel' has $($mod.Label) disabled") }
    }
    if ($isFirstParty -and $excluded -contains $pin.Name) { $failures.Add('excluded from the pack by pack.json (excluded)') }

    foreach ($failure in $failures) { $findings.Add("FAIL $($pin.Pin): $failure") }
    foreach ($warning in $warnings) { $findings.Add("WARN $($pin.Pin): $warning") }
}

foreach ($mod in $mods) {
    if ($mod.Local -and -not @($sorted | Where-Object { Test-ModMatchesPin $mod $_ }).Count) { $findings.Add("WARN local mod $($mod.Name) $($mod.VersionText) is in the profile but not pinned") }
}

$failureCount = @($findings | Where-Object { $_.StartsWith('FAIL ') }).Count
$warningCount = $findings.Count - $failureCount
foreach ($finding in $findings) { Write-Output $finding }
foreach ($line in $unavailable) { Write-Output $line }

if ($unavailable.Count -gt 0) {
    Write-Output "LIVE DATA UNAVAILABLE - result is not OK ($($unavailable.Count) pin(s) unreachable; $failureCount failure(s), $warningCount warning(s) from the data that was available)"
    exit 2
}
if ($failureCount -gt 0) {
    Write-Output "RESULT: FAIL - $failureCount failure(s), $warningCount warning(s) across $($sorted.Count) pin(s)"
    exit 1
}
Write-Output "RESULT: OK - $($sorted.Count) pin(s), $warningCount warning(s)"
exit 0
