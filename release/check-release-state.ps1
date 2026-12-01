<#
.SYNOPSIS
    Check this repository's release state against the live Thunderstore listings.
.DESCRIPTION
    Reads every package's local version sources, changelog and first-party (Y4NGZ313-*)
    dependency pins, asks Thunderstore for the live version of each package and of each
    pinned dependency, and applies the release rules of y4ngz313/Y4NGZCompany#1250:

      - a changelog never reads `## Unreleased`, and no version heading carries an
        `Unreleased` suffix: each such heading is one failure. The fix is a bare version
        heading: `## <local>` when local is above live (or the package is unpublished), or
        `## <new version>` after bumping the package version above live when local equals
        live;
      - a changelog has at most one section above the live version (D5). A heading that
        is still `Unreleased` counts as above live, and for an unpublished package every
        section does;
      - local == live with no new user-visible change means nothing is pending: the top
        section is the live version and no section is above live. The first PR that lands
        a new user-visible change while local == live bumps the package version above live
        and opens `## <new version>` at the top. Local above live needs exactly one section
        above live, and it is the top section, named `## <local>`;
      - the top section's version equals local;
      - local is never behind live, and every local version source agrees;
      - a first-party pin never names a version above its dependency's live version,
        except a pin to a same-repo package whose local version equals the pin (same
        release train, D6), which is reported as a WARN;
      - a candidate section (above live) fails on a bullet over 300 characters or more than
        25 top-level bullets, and warns on a bullet of 201 to 300 characters; sections at or
        below live are exempt (D7).

    With -ChangelogBase <sha> only the live-section rule runs: a line added since <sha> to a
    changelog never sits under a `## X.Y.Z` section whose version is not above the package's
    live version, whatever suffix the heading carries (`## 1.0.0 - Unreleased` at live 1.0.0
    fails too). The fix is to bump the version and add the line under a new section. Removed
    lines, lines under a section above live, lines of an unpublished package, and lines above the
    first section or under an ignored or numberless heading (`## Unreleased`) pass. A changed
    changelog that no package or modpack owns fails, so it never passes unchecked.

    Nothing is built, staged or executed: stagers are read through the PowerShell AST.
.PARAMETER Offline
    JSON file of recorded API responses keyed by Thunderstore package name. Each value is
    the recorded response object (its latest.version_number is used), null for a 404
    (unpublished), or {"error": "..."} for an API failure. A missing key is an API failure.
.PARAMETER RepoRoot
    Repository root to read. Defaults to the repository that contains this script.
.PARAMETER ChangelogBase
    Commit to compare changelogs with (for example the SHA of origin/main). Runs only the
    live-section rule against the lines the working tree adds to release/changelogs/*.md
    since that commit (every package's changelog and the modpack's); no release table is
    printed, and live data is read only for a package whose changelog adds a line.
.NOTES
    Exit codes: 0 pass (warnings allowed), 1 rule failure, 2 live data unavailable,
    3 local sources unreadable or usage error.
.EXAMPLE
    powershell -NoProfile -File release/check-release-state.ps1
#>
[CmdletBinding()]
param(
    [string]$Offline,
    [string]$RepoRoot,
    [string]$ChangelogBase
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

# Where the changelogs live: the git pathspec of the changed-file query, and the -like pattern of
# the "no package owns this changelog" rule.
$script:ChangelogPathspec = 'release/changelogs'
$script:ChangelogOrphanPattern = 'release/changelogs/*.md'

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

function Get-ChangelogOwners {
    # The packages plus the modpack of release/modpack/pack.json, each with Key, Name and
    # Changelog (full path), for the rules that read every changelog.
    param([object[]]$Packages, [string]$Root)
    $owners = @($Packages)
    $packPath = Join-Path $Root 'release\modpack\pack.json'
    if (Test-Path -LiteralPath $packPath -PathType Leaf) {
        $pack = [IO.File]::ReadAllText($packPath) | ConvertFrom-Json
        $changelog = Join-Path $Root ([string]$pack.changelog)
        $owners += [pscustomobject]@{ Key = [IO.Path]::GetFileNameWithoutExtension($changelog); Name = [string]$pack.name; Changelog = $changelog }
    }
    return $owners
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
    # `## X.Y.Z[ - anything]` are sections. Any other heading whose title contains the word
    # Unreleased (`## Unreleased`, `## Unreleased - 2026-10-02`) is a section of Kind
    # 'Unreleased'. A section whose title is or contains Unreleased has IsUnreleased set and
    # is reported as a failure by Test-Package. Any other `## ` heading is reported and
    # ignored (Ignored holds one object per such heading, with Line and Title); `###`
    # subheadings are not headings here. Each section carries the Line of its heading. A
    # section runs to the next `## ` heading or the end of the file.
    # Each section carries Bullets, one object per list item: Line (the item's first line),
    # Text (what follows the `-`, `*` or `+` marker, with each continuation line trimmed and
    # appended after one space, then trimmed), Length
    # (Text.Length) and TopLevel (the marker is at column 0). A non-blank line that is not a
    # heading (`#`) and not a new item continues the open item; a blank line or any heading
    # ends it. Items above the first section or under an ignored heading belong to none.
    param([string]$Path)
    $sections = [System.Collections.Generic.List[object]]::new()
    $ignored = [System.Collections.Generic.List[object]]::new()
    $bullets = $null
    $openBullet = $null
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        $lineNumber++
        if ($line -match '^#') {
            $openBullet = $null
            $heading = [regex]::Match($line, '^##(?!#)\s+(?<title>.*?)\s*$')
            if (-not $heading.Success) { continue }
            $bullets = [System.Collections.Generic.List[object]]::new()
            $title = $heading.Groups['title'].Value
            $versionHeading = [regex]::Match($title, '^(?<version>\d+\.\d+\.\d+)(?:\s+-\s+(?<suffix>.*))?$')
            if ($versionHeading.Success) {
                $suffixUnreleased = $versionHeading.Groups['suffix'].Value -match '\bunreleased\b'
                $sections.Add([pscustomobject]@{ Title = $title; Line = $lineNumber; Kind = 'Version'; Version = [version]$versionHeading.Groups['version'].Value; IsUnreleased = $suffixUnreleased; Bullets = $bullets })
            }
            elseif ($title -match '\bunreleased\b') {
                $sections.Add([pscustomobject]@{ Title = $title; Line = $lineNumber; Kind = 'Unreleased'; Version = $null; IsUnreleased = $true; Bullets = $bullets })
            }
            else {
                $ignored.Add([pscustomobject]@{ Line = $lineNumber; Title = $title })
                $bullets = $null
            }
            continue
        }
        if ([string]::IsNullOrWhiteSpace($line)) { $openBullet = $null; continue }
        $item = [regex]::Match($line, '^(?<indent>\s*)[-*+]\s+(?<text>.*)$')
        if ($item.Success) {
            $openBullet = $null
            if ($null -eq $bullets) { continue }
            $text = $item.Groups['text'].Value.Trim()
            $openBullet = [pscustomobject]@{ Line = $lineNumber; Length = $text.Length; TopLevel = ($item.Groups['indent'].Length -eq 0); Text = $text }
            $bullets.Add($openBullet)
        }
        elseif ($null -ne $openBullet) {
            $openBullet.Text = ($openBullet.Text + ' ' + $line.Trim()).Trim()
            $openBullet.Length = $openBullet.Text.Length
        }
    }
    foreach ($section in $sections) { $section.Bullets = $section.Bullets.ToArray() }
    return [pscustomobject]@{ Sections = $sections.ToArray(); Ignored = $ignored.ToArray() }
}

function Get-PackageLabel {
    param($Package)
    if ($Package.Name -ceq $Package.Key) { return $Package.Key }
    return "$($Package.Key) ($($Package.Name))"
}

function Invoke-Git {
    # Runs git in $Root and returns its standard output lines; a non-zero exit throws with
    # git's standard error.
    param([string]$Root, [string[]]$Arguments)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $output = @(& git -C $Root @Arguments 2>&1) }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) {
        $errors = @($output | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { [string]$_ }) -join ' '
        throw "git $($Arguments -join ' ') failed (exit $LASTEXITCODE): $errors"
    }
    return @($output | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { [string]$_ })
}

function Get-AddedLineNumbers {
    # Working-tree line numbers of the non-blank lines that differ from $Base as additions in
    # $RelativePath, read from the `@@ -a,b +start,count @@` hunks of a zero-context diff.
    param([string]$Root, [string]$Base, [string]$RelativePath)
    $added = [System.Collections.Generic.List[int]]::new()
    $next = 0
    foreach ($line in (Invoke-Git -Root $Root -Arguments @('diff', '--unified=0', '--no-color', '--no-renames', $Base, '--', $RelativePath))) {
        $hunk = [regex]::Match($line, '^@@ -\d+(?:,\d+)? \+(?<start>\d+)(?:,\d+)? @@')
        if ($hunk.Success) { $next = [int]$hunk.Groups['start'].Value; continue }
        if ($next -eq 0 -or -not $line.StartsWith('+')) { continue }
        if (-not [string]::IsNullOrWhiteSpace($line.Substring(1))) { $added.Add($next) }
        $next++
    }
    return $added.ToArray()
}

function Test-LiveSections {
    # The live-section rule: a version already on Thunderstore is closed, so a PR bumps the
    # version and opens a new section instead of adding lines under a section whose version
    # is not above live. Only changelogs that differ from $Base are read, and live data is
    # asked for only when such a changelog adds a line; a package whose live version cannot
    # be read stays in LiveStates as Unavailable. A changed changelog that no owner names
    # fails. Returns Failures (FAIL lines) and Checked (the number of owners with added lines).
    param([object[]]$Owners, [string]$Root, [string]$Base)
    try { $null = Invoke-Git -Root $Root -Arguments @('rev-parse', '--verify', "$Base^{commit}") }
    catch { throw "ChangelogBase is not a commit in ${Root}: $Base" }
    $changed = @(Invoke-Git -Root $Root -Arguments @('diff', '--name-only', '--relative', $Base, '--', $script:ChangelogPathspec))
    $failures = [System.Collections.Generic.List[string]]::new()
    $checked = 0
    foreach ($package in $Owners) {
        $changelogLabel = Get-DisplayPath -Root $Root -Path $package.Changelog
        if ($changed -notcontains $changelogLabel) { continue }
        $addedLines = @(Get-AddedLineNumbers -Root $Root -Base $Base -RelativePath $changelogLabel)
        if ($addedLines.Count -eq 0) { continue }
        $checked++
        $live = Get-LiveState -Name $package.Name
        if ($live.Status -ne 'Published') { continue }
        $changelog = Read-ChangelogSections -Path $package.Changelog
        foreach ($number in $addedLines) {
            $section = @($changelog.Sections | Where-Object { $_.Line -le $number }) | Select-Object -Last 1
            if ($null -eq $section -or $section.Line -eq $number -or $section.Kind -ne 'Version') { continue }
            $ignoredAbove = @($changelog.Ignored | Where-Object { $_.Line -le $number }) | Select-Object -Last 1
            if ($null -ne $ignoredAbove -and $ignoredAbove.Line -gt $section.Line) { continue }
            if ($section.Version -gt $live.Version) { continue }
            $failures.Add("FAIL $(Get-PackageLabel $package): ${changelogLabel}:$number adds a line under '## $($section.Title)' ($($section.Version)), which is not above live $($live.Version); bump the version and add the line under a new section")
        }
    }
    $owned = @($Owners | ForEach-Object { Get-DisplayPath -Root $Root -Path $_.Changelog })
    foreach ($file in @($changed | Where-Object { $_ -like $script:ChangelogOrphanPattern -and $owned -notcontains $_ -and (Test-Path -LiteralPath (Join-Path $Root $_) -PathType Leaf) })) {
        $failures.Add("FAIL ${file}: no package owns this changelog")
    }
    return [pscustomobject]@{ Failures = $failures.ToArray(); Checked = $checked }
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
            $warnings.Add("${changelogLabel}: ignored unrecognized heading at line $($ignoredHeading.Line) '## $($ignoredHeading.Title)'")
        }
        if ($changelog.Sections.Count -eq 0) {
            $failures.Add("no section in ${changelogLabel}: expected '## $($Package.Local)' at the top")
            $aboveLabel = '0'
        }
        else {
            $candidate = $changelog.Sections[0]
            foreach ($section in $changelog.Sections) {
                if (-not $section.IsUnreleased) { continue }
                $fix = if ($section.Kind -eq 'Version') { "name it '## $($section.Version)'" }
                elseif ($localAboveLive) { "name it '## $($Package.Local)'" }
                elseif ($live.Status -eq 'Published' -and $null -ne $local -and $local -eq $live.Version) { "bump the package version above live $liveLabel and name it '## <new version>'" }
                else { "name it '## <version>'" }
                $failures.Add("changelog heading '## $($section.Title)' in $changelogLabel is not allowed (a changelog never reads Unreleased): $fix")
            }
            $mismatchCovered = $false
            if ($live.Status -ne 'Unavailable') {
                $above = @($changelog.Sections | Where-Object {
                        $_.IsUnreleased -or $live.Status -eq 'Unpublished' -or $_.Version -gt $live.Version })
                $aboveLabel = [string]$above.Count
                if ($above.Count -gt 1) {
                    $headings = @($above | ForEach-Object { "'## $($_.Title)'" }) -join ', '
                    $failures.Add("$($above.Count) changelog sections above live $liveLabel in $changelogLabel (at most one candidate): $headings")
                }
                elseif ($above.Count -eq 0) {
                    if ($localAboveLive) {
                        $failures.Add("no section above live $liveLabel in ${changelogLabel}: local $local is above live; expected '## $local' at the top")
                        $mismatchCovered = $true
                    }
                }
                elseif (-not [object]::ReferenceEquals($above[0], $candidate)) {
                    $failures.Add("candidate section must be the top section: '## $($above[0].Title)' is above live $liveLabel in $changelogLabel but '## $($candidate.Title)' comes first")
                    $mismatchCovered = $true
                }
                # Bullet limits apply to candidate sections only, so released history never fails.
                foreach ($aboveSection in $above) {
                    foreach ($bullet in $aboveSection.Bullets) {
                        if ($bullet.Length -gt 300) { $failures.Add("${changelogLabel}:$($bullet.Line) bullet is $($bullet.Length) chars (limit 300)") }
                        elseif ($bullet.Length -gt 200) { $warnings.Add("${changelogLabel}:$($bullet.Line) bullet is $($bullet.Length) chars (over 200; the release check fails over 300)") }
                    }
                    $topLevelCount = @($aboveSection.Bullets | Where-Object { $_.TopLevel }).Count
                    if ($topLevelCount -gt 25) { $failures.Add("$changelogLabel section '## $($aboveSection.Title)' has $topLevelCount bullets (limit 25)") }
                }
            }
            if (-not $mismatchCovered -and $candidate.Kind -eq 'Version' -and $null -ne $local -and $candidate.Version -ne $local) {
                $failures.Add("candidate section '## $($candidate.Title)' in $changelogLabel names $($candidate.Version) but local is $local")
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
    $label = Get-PackageLabel $Package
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

$liveSections = $null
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
    if ([string]::IsNullOrWhiteSpace($ChangelogBase)) {
        $rows = @(foreach ($package in $packages) { Test-Package -Package $package -AllPackages $packages -Root $RepoRoot })
    }
    else { $liveSections = Test-LiveSections -Owners (Get-ChangelogOwners -Packages $packages -Root $RepoRoot) -Root $RepoRoot -Base $ChangelogBase }
}
catch {
    Write-Output "LOCAL SOURCES UNREADABLE - $($_.Exception.Message)"
    exit 3
}

$failureCount = 0
$warningCount = 0
if ($null -ne $liveSections) {
    foreach ($failure in $liveSections.Failures) { Write-Output $failure; $failureCount++ }
    $scope = "$($liveSections.Checked) changelog(s) with added lines"
}
else {
    Write-ReleaseTable -Rows $rows
    foreach ($row in $rows) {
        foreach ($failure in $row.Failures) { Write-Output "FAIL $($row.Package): $failure"; $failureCount++ }
        foreach ($warning in $row.Warnings) { Write-Output "WARN $($row.Package): $warning"; $warningCount++ }
    }
    $scope = "$($rows.Count) package(s)"
}
$unavailable = @($script:LiveStates.Values | Where-Object { $_.Status -eq 'Unavailable' } | Sort-Object Name)
foreach ($state in $unavailable) { Write-Output "LIVE $($state.Name): $($state.Detail)" }

if ($unavailable.Count -gt 0) {
    Write-Output "LIVE DATA UNAVAILABLE - result is not OK ($($unavailable.Count) package(s) unreachable; $failureCount failure(s), $warningCount warning(s) from the data that was available)"
    exit 2
}
if ($failureCount -gt 0) {
    Write-Output "RESULT: FAIL - $failureCount failure(s), $warningCount warning(s) across $scope"
    exit 1
}
Write-Output "RESULT: OK - $scope, $warningCount warning(s)"
exit 0

# ============================================================================
# END SHARED RELEASE RULES
# ============================================================================
