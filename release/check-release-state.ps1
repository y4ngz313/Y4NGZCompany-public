<#
.SYNOPSIS
    Check this repository's release state against the live Thunderstore listings.
.DESCRIPTION
    Reads every package's local version sources, changelog and first-party (Y4NGZ313-*)
    dependency pins, asks Thunderstore for the live version of each package and of each
    pinned dependency, and applies the release rules of y4ngz313/Y4NGZCompany#1250:

      - a changelog has at most one section above the live version (D5). `## Unreleased`
        counts as above live, and for an unpublished package every section does;
      - the top section is the candidate: `## Unreleased` when local == live, otherwise
        `## <local>` (optionally `## <local> - ...`);
      - local is never behind live, and every local version source agrees;
      - a first-party pin never names a version above its dependency's live version,
        except a pin to a same-repo package whose local version equals the pin (same
        release train, D6), which is reported as a WARN.

    Nothing is built, staged or executed: stagers are read through the PowerShell AST.
.PARAMETER Offline
    JSON file of recorded API responses keyed by Thunderstore package name. Each value is
    the recorded response object (its latest.version_number is used), null for a 404
    (unpublished), or {"error": "..."} for an API failure. A missing key is an API failure.
.PARAMETER RepoRoot
    Repository root to read. Defaults to the repository that contains this script.
.NOTES
    Exit codes: 0 pass (warnings allowed), 1 rule failure, 2 live data unavailable,
    3 local sources unreadable or usage error.
.EXAMPLE
    powershell -NoProfile -File release/check-release-state.ps1
#>
[CmdletBinding()]
param(
    [string]$Offline,
    [string]$RepoRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ============================================================================
# BEGIN LOCAL READER (Y4NGZCompany)
# Repository-specific. Get-LocalReleaseState returns one object per package:
# Key (display name), Name (Thunderstore name), Local (the version the stager
# would upload), Sources (Label/Version pairs, Local's own source first),
# Changelog (full path) and Dependencies (manifest dependency strings). It
# throws when a local source cannot be read.
# ============================================================================

function Read-StagerAssignments {
    # Evaluates only the named top-level `$Name = <literal>` assignments of a stager, in
    # source order, in a fresh runspace under strict mode, so a variable the captured
    # statements do not define fails instead of resolving to one of this checker's. A
    # right-hand side that calls a command or method, or casts to anything but [ordered],
    # [string] or [string[]], is refused, so nothing else in the stager runs.
    param([string]$Path, [string[]]$Patterns)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Stager not found: $Path" }
    $tokens = $null
    $parseErrors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$parseErrors)
    if (@($parseErrors).Count -gt 0) { throw "Cannot parse ${Path}: $($parseErrors[0].Message)" }
    $isUnsafe = {
        param($node)
        $node -is [System.Management.Automation.Language.CommandAst] -or
        $node -is [System.Management.Automation.Language.InvokeMemberExpressionAst] -or
        $node -is [System.Management.Automation.Language.ScriptBlockExpressionAst] -or
        $node -is [System.Management.Automation.Language.SubExpressionAst] -or
        ($node -is [System.Management.Automation.Language.ConvertExpressionAst] -and
            @('ordered', 'string', 'string[]') -notcontains $node.Type.TypeName.FullName)
    }
    $statements = [System.Collections.Generic.List[string]]::new()
    $names = [System.Collections.Generic.List[string]]::new()
    $topLevel = if ($null -ne $ast.EndBlock) { @($ast.EndBlock.Statements) } else { @() }
    foreach ($statement in $topLevel) {
        if ($statement -isnot [System.Management.Automation.Language.AssignmentStatementAst]) { continue }
        $target = $statement.Left
        while ($target -is [System.Management.Automation.Language.ConvertExpressionAst]) { $target = $target.Child }
        if ($target -isnot [System.Management.Automation.Language.VariableExpressionAst]) { continue }
        if (-not $target.VariablePath.IsUnqualified) { continue }
        $name = $target.VariablePath.UserPath
        if (@($Patterns | Where-Object { $name -like $_ }).Count -eq 0) { continue }
        if (@($statement.Right.FindAll($isUnsafe, $true)).Count -gt 0) {
            throw "${Path} line $($statement.Extent.StartLineNumber): `$$name is not a literal assignment; refusing to evaluate it."
        }
        $statements.Add($statement.Extent.Text)
        if (-not $names.Contains($name)) { $names.Add($name) }
    }
    $quoted = @($names | ForEach-Object { "'$_'" }) -join ', '
    $collect = '$__values = @{}; foreach ($__name in @(' + $quoted + ')) { $__values[$__name] = Get-Variable -Name $__name -Scope 0 -ValueOnly }; $__values'
    $source = (@('Set-StrictMode -Version Latest', '$ErrorActionPreference = ''Stop''') + @($statements) + $collect) -join [Environment]::NewLine
    $shell = [powershell]::Create()
    try {
        $output = @($shell.AddScript($source).Invoke())
        if ($shell.HadErrors -or $output.Count -ne 1) { throw 'the evaluation reported errors or returned no values' }
        return $output[0]
    }
    catch {
        $reason = if ($null -ne $_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }
        throw "${Path}: evaluating the top-level literal assignments failed: $reason"
    }
    finally {
        $shell.Dispose()
    }
}

function Read-ProjectVersion {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Project not found: $Path" }
    $document = New-Object System.Xml.XmlDocument
    $document.Load($Path)
    $values = @($document.SelectNodes("//*[local-name()='PropertyGroup']/*[local-name()='Version']") |
        ForEach-Object { $_.InnerText.Trim() } | Select-Object -Unique)
    if ($values.Count -eq 0) { throw "No <Version> in $Path" }
    return ($values -join ' / ')
}

function Get-LocalReleaseState {
    param([string]$Root)
    $values = Read-StagerAssignments -Path (Join-Path $Root 'release\stage-all.ps1') -Patterns @('PackageNamespace', '*Dependency*', 'PackageDefinitions')
    $definitions = $values['PackageDefinitions']
    if ($null -eq $definitions -or $definitions.Count -eq 0) { throw 'release/stage-all.ps1 has no top-level $PackageDefinitions literal.' }
    foreach ($key in @($definitions.Keys)) {
        $definition = $definitions[$key]
        $name = if ($definition.ContainsKey('PackageName')) { [string]$definition.PackageName } else { [string]$key }
        $stagerVersion = [string]$definition.Version
        $local = $stagerVersion
        $dependencies = @($definition.Dependencies)
        $sources = [System.Collections.Generic.List[object]]::new()
        if ($key -eq 'Y4NGZShipSystems') {
            # stage-all.ps1 replaces ShipSystems' name, version and dependencies with its
            # authored manifest's, so that manifest is the version it uploads.
            $manifestPath = Join-Path $Root 'release\manifests\Y4NGZShipSystems.json'
            if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw "ShipSystems manifest not found: $manifestPath" }
            $manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
            $name = [string]$manifest.name
            $local = [string]$manifest.version_number
            $dependencies = @($manifest.dependencies)
            $sources.Add([pscustomobject]@{ Label = 'release/manifests/Y4NGZShipSystems.json'; Version = $local })
        }
        $sources.Add([pscustomobject]@{ Label = 'release/stage-all.ps1'; Version = $stagerVersion })
        $project = [string]$definition.Project
        if ([string]::IsNullOrWhiteSpace($project)) { throw "release/stage-all.ps1: $key has no Project." }
        $sources.Add([pscustomobject]@{ Label = $project.Replace('\', '/'); Version = (Read-ProjectVersion -Path (Join-Path $Root $project)) })
        [pscustomobject]@{
            Key = [string]$key
            Name = $name
            Local = $local
            Sources = $sources.ToArray()
            Changelog = Join-Path $Root "release\changelogs\$key.md"
            Dependencies = @($dependencies | ForEach-Object { [string]$_ })
        }
    }
}

# ============================================================================
# END LOCAL READER
# ============================================================================

# ============================================================================
# BEGIN SHARED RELEASE RULES
# Textually identical (line endings may differ) in the Y4NGZCompany, Y4NGZUpgrades
# and Y4NGZMonsters copies of release/check-release-state.ps1. Change all three
# together; only the LOCAL READER section above differs per repository.
# ============================================================================

$script:ThunderstoreNamespace = 'Y4NGZ313'
$script:LiveStates = @{}
$script:OfflineData = $null

function New-LiveState {
    param([string]$Name, [string]$Status, $Version, [string]$Detail)
    return [pscustomobject]@{ Name = $Name; Status = $Status; Version = $Version; Detail = $Detail }
}

function ConvertTo-ReleaseVersion {
    param([string]$Text)
    $trimmed = ([string]$Text).Trim()
    if ($trimmed -notmatch '^\d+\.\d+\.\d+$') { return $null }
    return [version]$trimmed
}

function Get-DisplayPath {
    param([string]$Root, [string]$Path)
    $full = [IO.Path]::GetFullPath($Path)
    $base = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if ($full.StartsWith($base, [StringComparison]::OrdinalIgnoreCase)) { return $full.Substring($base.Length).Replace('\', '/') }
    return $full
}

function ConvertFrom-PackageResponse {
    param([string]$Name, $Response)
    if ($null -ne $Response.PSObject.Properties['error']) {
        return New-LiveState -Name $Name -Status 'Unavailable' -Version $null -Detail "API failure: $($Response.error)"
    }
    $versionText = ''
    $latest = $Response.PSObject.Properties['latest']
    if ($null -ne $latest -and $null -ne $latest.Value -and $null -ne $latest.Value.PSObject.Properties['version_number']) {
        $versionText = [string]$latest.Value.version_number
    }
    $version = ConvertTo-ReleaseVersion $versionText
    if ($null -eq $version) {
        return New-LiveState -Name $Name -Status 'Unavailable' -Version $null -Detail 'response has no x.y.z latest.version_number'
    }
    return New-LiveState -Name $Name -Status 'Published' -Version $version -Detail ''
}

function Get-LiveState {
    param([string]$Name)
    $cacheKey = $Name.ToLowerInvariant()
    if ($script:LiveStates.ContainsKey($cacheKey)) { return $script:LiveStates[$cacheKey] }
    if ($null -ne $script:OfflineData) {
        $entry = $script:OfflineData.PSObject.Properties[$Name]
        if ($null -eq $entry) { $state = New-LiveState -Name $Name -Status 'Unavailable' -Version $null -Detail 'no recorded response in the offline data' }
        elseif ($null -eq $entry.Value) { $state = New-LiveState -Name $Name -Status 'Unpublished' -Version $null -Detail '' }
        else { $state = ConvertFrom-PackageResponse -Name $Name -Response $entry.Value }
    }
    else {
        $uri = 'https://thunderstore.io/api/experimental/package/{0}/{1}/' -f $script:ThunderstoreNamespace, $Name
        try {
            $response = Invoke-RestMethod -Uri $uri -Method Get -UseBasicParsing -TimeoutSec 30 -ErrorAction Stop
            $state = ConvertFrom-PackageResponse -Name $Name -Response $response
        }
        catch {
            $failure = $_.Exception
            $statusCode = 0
            # Windows PowerShell throws WebException, PowerShell 7 HttpResponseException; both
            # carry the HTTP response (and its StatusCode) on .Response.
            $responseProperty = $failure.PSObject.Properties['Response']
            if ($null -ne $responseProperty -and $null -ne $responseProperty.Value) {
                $statusProperty = $responseProperty.Value.PSObject.Properties['StatusCode']
                if ($null -ne $statusProperty -and $null -ne $statusProperty.Value) { $statusCode = [int]$statusProperty.Value }
            }
            if ($statusCode -eq 404) { $state = New-LiveState -Name $Name -Status 'Unpublished' -Version $null -Detail '' }
            else { $state = New-LiveState -Name $Name -Status 'Unavailable' -Version $null -Detail "GET $uri failed: $($failure.Message)" }
        }
    }
    $script:LiveStates[$cacheKey] = $state
    return $state
}

function Read-ChangelogSections {
    # `## Unreleased` and `## X.Y.Z[ - anything]` are sections; any other `## ` heading
    # is reported and ignored; `###` subheadings are not headings here.
    param([string]$Path)
    $sections = [System.Collections.Generic.List[object]]::new()
    $ignored = [System.Collections.Generic.List[string]]::new()
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        $lineNumber++
        $heading = [regex]::Match($line, '^##(?!#)\s+(?<title>.*?)\s*$')
        if (-not $heading.Success) { continue }
        $title = $heading.Groups['title'].Value
        $versionHeading = [regex]::Match($title, '^(?<version>\d+\.\d+\.\d+)(?:\s+-\s+.*)?$')
        if ($title -match '^unreleased$') {
            $sections.Add([pscustomobject]@{ Title = $title; Kind = 'Unreleased'; Version = $null })
        }
        elseif ($versionHeading.Success) {
            $sections.Add([pscustomobject]@{ Title = $title; Kind = 'Version'; Version = [version]$versionHeading.Groups['version'].Value })
        }
        else {
            $ignored.Add("line ${lineNumber} '## $title'")
        }
    }
    return [pscustomobject]@{ Sections = $sections.ToArray(); Ignored = $ignored.ToArray() }
}

function Test-Package {
    param($Package, [object[]]$AllPackages, [string]$Root)
    $failures = [System.Collections.Generic.List[string]]::new()
    $warnings = [System.Collections.Generic.List[string]]::new()
    $unknown = $false

    $live = Get-LiveState -Name $Package.Name
    $liveLabel = switch ($live.Status) {
        'Published' { [string]$live.Version }
        'Unpublished' { 'unpublished' }
        default { 'unavailable' }
    }
    if ($live.Status -eq 'Unavailable') { $unknown = $true }

    $local = ConvertTo-ReleaseVersion $Package.Local
    if ($null -eq $local) { $failures.Add("local version '$($Package.Local)' is not x.y.z") }
    $disagreeing = @($Package.Sources | Where-Object { [string]$_.Version -cne [string]$Package.Local })
    if ($disagreeing.Count -gt 0) {
        $listing = @($disagreeing | ForEach-Object { "$($_.Label)=$($_.Version)" }) -join ', '
        $failures.Add("local version sources disagree with $($Package.Sources[0].Label)=$($Package.Local): $listing")
    }

    $localAboveLive = $false
    if ($null -ne $local -and $live.Status -eq 'Unpublished') { $localAboveLive = $true }
    elseif ($null -ne $local -and $live.Status -eq 'Published') {
        if ($local -lt $live.Version) { $failures.Add("local $local is behind live $($live.Version)") }
        $localAboveLive = $local -gt $live.Version
    }

    $aboveLabel = '?'
    $changelogLabel = Get-DisplayPath -Root $Root -Path $Package.Changelog
    if (-not (Test-Path -LiteralPath $Package.Changelog -PathType Leaf)) {
        $failures.Add("changelog missing: $changelogLabel")
        $aboveLabel = '-'
    }
    else {
        $changelog = Read-ChangelogSections -Path $Package.Changelog
        foreach ($ignoredHeading in $changelog.Ignored) {
            $warnings.Add("${changelogLabel}: ignored unrecognized heading at $ignoredHeading")
        }
        if ($changelog.Sections.Count -eq 0) {
            $failures.Add("no candidate section in ${changelogLabel}: expected '## Unreleased' or '## <version>' at the top")
            $aboveLabel = '0'
        }
        else {
            $candidate = $changelog.Sections[0]
            if ($candidate.Kind -eq 'Version' -and $null -ne $local -and $candidate.Version -ne $local) {
                $failures.Add("candidate section '## $($candidate.Title)' in $changelogLabel names $($candidate.Version) but local is $local")
            }
            if ($live.Status -ne 'Unavailable') {
                $above = @($changelog.Sections | Where-Object {
                        $_.Kind -eq 'Unreleased' -or $live.Status -eq 'Unpublished' -or $_.Version -gt $live.Version })
                $aboveLabel = [string]$above.Count
                if ($above.Count -gt 1) {
                    $headings = @($above | ForEach-Object { "'## $($_.Title)'" }) -join ', '
                    $failures.Add("$($above.Count) changelog sections above live $liveLabel in $changelogLabel (at most one candidate): $headings")
                }
                elseif ($above.Count -eq 0) {
                    $failures.Add("no candidate section above live $liveLabel in ${changelogLabel}: expected '## Unreleased' at the top")
                }
                elseif (-not [object]::ReferenceEquals($above[0], $candidate)) {
                    $failures.Add("candidate section must be the top section: '## $($above[0].Title)' is above live $liveLabel in $changelogLabel but '## $($candidate.Title)' comes first")
                }
                if ($candidate.Kind -eq 'Unreleased' -and $localAboveLive) {
                    $failures.Add("candidate section in $changelogLabel is '## $($candidate.Title)' but local $local is above live ${liveLabel}: name it '## $local'")
                }
            }
        }
    }

    $pinLabels = [System.Collections.Generic.List[string]]::new()
    foreach ($dependency in @($Package.Dependencies)) {
        $pin = [regex]::Match([string]$dependency, '^(?<namespace>[^-]+)-(?<name>[A-Za-z0-9_]+)-(?<version>\d+\.\d+\.\d+)$')
        if (-not $pin.Success -or $pin.Groups['namespace'].Value -ne $script:ThunderstoreNamespace) { continue }
        $dependencyName = $pin.Groups['name'].Value
        $pinText = $pin.Groups['version'].Value
        $pinLabels.Add("$dependencyName-$pinText")
        $dependencyLive = Get-LiveState -Name $dependencyName
        if ($dependencyLive.Status -eq 'Unavailable') { $unknown = $true; continue }
        if ($dependencyLive.Status -eq 'Published' -and [version]$pinText -le $dependencyLive.Version) { continue }
        $dependencyLiveLabel = if ($dependencyLive.Status -eq 'Published') { "live $($dependencyLive.Version)" } else { 'unpublished' }
        $sibling = @($AllPackages | Where-Object { $_.Name -eq $dependencyName })
        if ($sibling.Count -gt 0 -and [string]$sibling[0].Local -eq $pinText) {
            $warnings.Add("pin $dependency is above ${dependencyName}'s live version ($dependencyLiveLabel); allowed because it is this repo's $dependencyName candidate in the same release train: upload $dependencyName $pinText first")
        }
        else {
            $failures.Add("pin $dependency is above ${dependencyName}'s live version ($dependencyLiveLabel)")
        }
    }

    $result = if ($failures.Count -gt 0) { 'FAIL' } elseif ($unknown) { 'UNKNOWN' } elseif ($warnings.Count -gt 0) { 'WARN' } else { 'PASS' }
    $label = if ($Package.Name -ceq $Package.Key) { $Package.Key } else { "$($Package.Key) ($($Package.Name))" }
    return [pscustomobject]@{
        Package = $label
        Local = [string]$Package.Local
        Live = $liveLabel
        AboveLive = $aboveLabel
        Pins = if ($pinLabels.Count -gt 0) { $pinLabels -join ', ' } else { '-' }
        Result = $result
        Failures = $failures.ToArray()
        Warnings = $warnings.ToArray()
    }
}

function Write-ReleaseTable {
    param([object[]]$Rows)
    $columns = @(
        @{ Header = 'Package'; Property = 'Package' },
        @{ Header = 'Local'; Property = 'Local' },
        @{ Header = 'Live'; Property = 'Live' },
        @{ Header = 'Above live'; Property = 'AboveLive' },
        @{ Header = 'Pins'; Property = 'Pins' },
        @{ Header = 'Result'; Property = 'Result' }
    )
    foreach ($column in $columns) {
        $column.Width = $column.Header.Length
        foreach ($row in $Rows) {
            $length = ([string]$row.($column.Property)).Length
            if ($length -gt $column.Width) { $column.Width = $length }
        }
    }
    Write-Output ((@($columns | ForEach-Object { $_.Header.PadRight($_.Width) }) -join ' | ').TrimEnd())
    Write-Output (@($columns | ForEach-Object { '-' * $_.Width }) -join '-|-')
    foreach ($row in $Rows) {
        $cells = @($columns | ForEach-Object { ([string]$row.($_.Property)).PadRight($_.Width) })
        Write-Output (($cells -join ' | ').TrimEnd())
    }
}

try {
    if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
    if (-not (Test-Path -LiteralPath $RepoRoot -PathType Container)) { throw "RepoRoot is not a directory: $RepoRoot" }
    $RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).ProviderPath
    if (-not [string]::IsNullOrWhiteSpace($Offline)) {
        if (-not (Test-Path -LiteralPath $Offline -PathType Leaf)) { throw "Offline data file not found: $Offline" }
        $script:OfflineData = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Offline).ProviderPath) | ConvertFrom-Json
        if ($null -eq $script:OfflineData -or $script:OfflineData -is [string] -or $script:OfflineData -is [array]) {
            throw "Offline data must be a JSON object keyed by Thunderstore package name: $Offline"
        }
    }
    else {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    }
    $packages = @(Get-LocalReleaseState -Root $RepoRoot)
    if ($packages.Count -eq 0) { throw "No packages found under $RepoRoot" }
    $rows = @(foreach ($package in $packages) { Test-Package -Package $package -AllPackages $packages -Root $RepoRoot })
}
catch {
    Write-Output "LOCAL SOURCES UNREADABLE - $($_.Exception.Message)"
    exit 3
}

Write-ReleaseTable -Rows $rows
$failureCount = 0
$warningCount = 0
foreach ($row in $rows) {
    foreach ($failure in $row.Failures) { Write-Output "FAIL $($row.Package): $failure"; $failureCount++ }
    foreach ($warning in $row.Warnings) { Write-Output "WARN $($row.Package): $warning"; $warningCount++ }
}
$unavailable = @($script:LiveStates.Values | Where-Object { $_.Status -eq 'Unavailable' } | Sort-Object Name)
foreach ($state in $unavailable) { Write-Output "LIVE $($state.Name): $($state.Detail)" }

if ($unavailable.Count -gt 0) {
    Write-Output "LIVE DATA UNAVAILABLE - result is not OK ($($unavailable.Count) package(s) unreachable; $failureCount failure(s), $warningCount warning(s) from the data that was available)"
    exit 2
}
if ($failureCount -gt 0) {
    Write-Output "RESULT: FAIL - $failureCount failure(s), $warningCount warning(s) across $($rows.Count) package(s)"
    exit 1
}
Write-Output "RESULT: OK - $($rows.Count) package(s), $warningCount warning(s)"
exit 0

# ============================================================================
# END SHARED RELEASE RULES
# ============================================================================
