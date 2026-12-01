<#
.SYNOPSIS
Runs the regression suites under tests/: the ones covering your diff, the fast ones, named ones, or every suite before landing.

.DESCRIPTION
A suite is a folder under tests/ holding a .csproj (run with dotnet run) or a run.ps1.

-Changed takes the files changed since the merge base of -Base and HEAD, including uncommitted and untracked files, and runs the suites that cover them. A suite covers its own folder, the files its .csproj links or imports, the projects it references with their Directory.Build files, and the repository paths named by string literals in its sources. Changed files no suite covers are listed. -Changed runs the -LintSourceText check first.

After each suite the runner records its wall-clock seconds in y4ngz-regression-timings.json in the Git common directory, which every worktree of the clone shares. -List prints the last recorded time beside each suite name; -Fast selects by it.

A bare 'all' is refused. 'all -BeforeLanding' runs every self-contained suite; suites that need Unity, bundles or built DLLs are skipped and run only by name with -IncludeExternal.

.PARAMETER Suite
Suites to run by exact name, comma separated, or 'all' with -BeforeLanding. Alias: Name.

.PARAMETER Configuration
Build configuration for dotnet suites. Default: Debug.

.PARAMETER Arguments
Arguments passed to every selected suite (after -- for dotnet suites).

.PARAMETER List
Print the selection with each suite's last recorded seconds ('-' when never timed) and exit without running it. Alone, it lists every suite.

.PARAMETER IncludeExternal
Allow suites that need Unity, bundles or built DLLs; pass their inputs with -Arguments.

.PARAMETER Changed
Select the suites that cover the files changed since the merge base of -Base and HEAD.

.PARAMETER Base
The ref that -Changed and -LintSourceText compare against. Default: origin/main.

.PARAMETER Fast
Keep only suites whose last recorded time is under -FastSeconds (default 30 s). Suites never timed, or whose last run failed, are left out. Combines with -Changed or -Suite.

.PARAMETER FastSeconds
The -Fast threshold in seconds. Default: 30.

.PARAMETER BeforeLanding
Required with -Suite all; runs every self-contained suite before landing.

.PARAMETER LintSourceText
Check the lines the diff adds to tests/**/*.cs for string literals naming .cs files (a test reading source as text) and exit 1 on any.

.EXAMPLE
.\tests\run-regressions.ps1 -Changed
Runs the suites covering the diff against origin/main.

.EXAMPLE
.\tests\run-regressions.ps1 -Changed -Fast
Runs the suites covering the diff whose last run took under 30 s.

.EXAMPLE
.\tests\run-regressions.ps1 -Fast
Runs every self-contained suite whose last run took under 30 s.

.EXAMPLE
.\tests\run-regressions.ps1 all -BeforeLanding
Runs every self-contained suite before landing.

.EXAMPLE
.\tests\run-regressions.ps1 -List
Lists every suite with its last recorded time.

.EXAMPLE
.\tests\run-regressions.ps1 -LintSourceText -Base HEAD
Checks uncommitted test lines for tests that read .cs source as text.
#>
[CmdletBinding()]
param(
    [Alias('Name')][string[]]$Suite = @(),
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string[]]$Arguments = @(),
    [switch]$List,
    [switch]$IncludeExternal,
    [switch]$Changed,
    [string]$Base = 'origin/main',
    [switch]$Fast,
    [double]$FastSeconds = 30,
    [switch]$BeforeLanding,
    [switch]$LintSourceText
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
    PestControlVolumeChecks = 'requires Unity 2022.3'
    PayloadPushArmChecks = 'requires a built Y4NGZCompany.dll path (pass it with -Arguments)'
    ContractedEmbeddedResourceChecks = 'requires a built Y4NGZCompany.dll path (pass it with -Arguments)'
    CctvSquadPingChecks = 'requires Unity 2022.3 (HDRP), a graphics device, the local outline and night-vision bundles, Debug-built LethalCCTV/Y4NGZCore, the installed game and the Gale profile'
    CctvSpawnChecks = 'requires Unity 2022.3.62f2, the ripped vanilla project (LethalModAssets_v2), Python, Debug-built LethalCCTV/Y4NGZCore, the installed game and the Gale profile'
    TakeoverAudioNativeChecks = 'requires Unity 2022.3, ffmpeg, the installed game, the Gale profile BepInEx core, and explicit -MonitorAssembly/-CoreAssembly/-ProjectDirectory (outside the repository)/-Label; full coverage needs -Interactive (batch mode BLOCKS the rendered-frame rows E5/E6/E8/E10/M2)'
    UiNativeChecks = 'requires Unity 2022.3 with graphics, the installed game, the Gale profile BepInEx core, TextMesh Pro 3 in the Unity package cache, and explicit -UiAssembly/-CoreAssembly/-ProjectDirectory (outside the repository)'
    WhistleblowerDriverChecks = 'requires Unity 2022.3.9f1 with graphics and the local y4ngz-whistleblower.bundle'
}
# Paths a suite exercises that the -Changed derivation cannot reach: suite name -> repo-relative files, or folders ending in '/'.
# The package folders hold Unity-bound files no headless suite compiles: a change there selects that package's suites and proves nothing about the file.
$extraCoverage = @{
    BaselineCompareChecks = @('.claude/skills/baseline-compare/baseline-compare.ps1', 'tests/run-regressions.ps1')
    BloodFXBodyBloodRegression = @('src/Y4NGZBloodFX/')
    BloodFXCreatureStreamRegression = @('src/Y4NGZBloodFX/')
    BloodFXFootprintRegression = @('src/Y4NGZBloodFX/')
    BloodFXGibImpactRegression = @('src/Y4NGZBloodFX/')
    BloodFXGibRegression = @('src/Y4NGZBloodFX/')
    BloodFXHeadBodyRegression = @('src/Y4NGZBloodFX/')
    BloodFXNetRegression = @('src/Y4NGZBloodFX/')
    DocsHygieneChecks = @('.agents/scripts/check-docs-hygiene.ps1')
    GlobalUiToggleRegression = @('src/Y4NGZUI/')
    HudCoreCompatibilityRegression = @('src/Y4NGZUI/')
    LandSliceChecks = @('.claude/skills/slice-coordinator/land-slice.sh')
    ModuleDecouplingRegression = @('src/Y4NGZMonitorTakeover/')
    PerMonitorMediaAssignmentRegression = @('src/Y4NGZMonitorTakeover/')
    PrChecksRunner = @('.agents/scripts/run-pr-checks.ps1', '.agents/scripts/run-logged.ps1', '.agents/pr-checks.json')
    TakeoverSoundtrackRegression = @('src/Y4NGZMonitorTakeover/')
    UiNativeChecks = @('src/Y4NGZUI/Themes/Hairline/HairlineChrome.cs', 'src/Y4NGZUI/Themes/Hairline/Upgrades/HairlineTokenStripAttachment.cs',
        'src/Y4NGZUI/Themes/Immersive/VisorFrameChatRenderer.cs', 'src/Y4NGZUI/Themes/Immersive/VisorFrameLabel.cs', 'src/Y4NGZUI/Themes/Immersive/VisorFrameEdge.cs')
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

$requested = @($Suite | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$runAll = $requested.Count -eq 1 -and $requested[0] -ieq 'all'
$usage = "Refusing a bare 'all' (it runs every suite) and a run that names no suites. Use -Changed [-Base <ref>] for the suites that cover your diff, -Fast for suites recorded under $($FastSeconds)s, -Suite <name>[,<name>] for named suites, or 'all -BeforeLanding' for the full set before landing."
if ($BeforeLanding -and (-not $runAll -or $Fast -or $Changed)) { throw '-BeforeLanding goes only with -Suite all, without -Fast or -Changed.' }
if ($runAll -and -not $BeforeLanding) { throw $usage }
if ($Changed -and $requested.Count -gt 0) { throw '-Changed selects the suites from the diff; drop -Suite.' }
if (-not ($requested.Count -gt 0 -or $Changed -or $Fast -or $List -or $LintSourceText)) { throw $usage }

# A tree without its own .git (a git-archive export) records no timings and has no sibling checkouts.
$gitInfo = @(& { $ErrorActionPreference = 'Continue'; & git -C $repoRoot rev-parse --path-format=absolute --show-toplevel --git-common-dir 2>$null })
$gitCommon = if ($gitInfo.Count -eq 2 -and [IO.Path]::GetFullPath($gitInfo[0]) -ieq $repoRoot) { $gitInfo[1].Trim() }
$timingsPath = if ($gitCommon) { Join-Path $gitCommon 'y4ngz-regression-timings.json' }

function Read-Timings {
    $result = @{}
    # A missing or unreadable file means no recorded times.
    try { (Get-Content -LiteralPath $timingsPath -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $result[$_.Name] = $_.Value } }
    catch { }
    $result
}

# Re-reads the file so entries other runs wrote meanwhile survive, and replaces it whole so a reader never sees half a file.
function Save-Timing([string]$Name, [double]$Seconds, $ExitCode) {
    $all = Read-Timings
    $all[$Name] = [ordered]@{ seconds = [Math]::Round($Seconds, 1); exitCode = $ExitCode; configuration = $Configuration; at = [DateTime]::UtcNow.ToString('o') }
    $sorted = [ordered]@{}
    foreach ($key in @($all.Keys | Sort-Object)) { $sorted[$key] = $all[$key] }
    $temp = "$timingsPath.$PID.tmp"
    [IO.File]::WriteAllText($temp, (ConvertTo-Json -InputObject $sorted -Depth 3), [Text.UTF8Encoding]::new($false))
    if (Test-Path -LiteralPath $timingsPath) { [IO.File]::Replace($temp, $timingsPath, [NullString]::Value) }
    else { [IO.File]::Move($temp, $timingsPath) }
}

function Format-Seconds([string]$Name) {
    if (-not $timings.ContainsKey($Name)) { return '-' }
    ([double]$timings[$Name].seconds).ToString('0.0', [Globalization.CultureInfo]::InvariantCulture) + 's'
}

function Get-MergeBase {
    $null = & git -C $repoRoot rev-parse --verify --quiet "$Base^{commit}"
    if ($LASTEXITCODE -ne 0) { throw "Unknown base ref '$Base'." }
    $mergeBase = & git -C $repoRoot merge-base $Base HEAD
    if ($LASTEXITCODE -ne 0) { throw "'$Base' and HEAD share no history." }
    $mergeBase.Trim()
}

# Lines the diff adds to tests/**/*.cs, and every line of untracked ones, that hold a string literal naming a .cs file.
function Invoke-SourceTextLint([string]$MergeBase) {
    $findings = [Collections.Generic.List[string]]::new()
    function Test-AddedLine([string]$File, [int]$Number, [string]$Text) {
        $trimmed = $Text.Trim()
        if (-not $trimmed.StartsWith('//') -and $trimmed -match '"[^"]*\.cs"') { $findings.Add("${File}:${Number}: $trimmed") }
    }
    $file = $null
    $number = 0
    $header = $false
    foreach ($line in @(& git -C $repoRoot -c core.quotepath=off diff -U0 --no-color --no-ext-diff --no-renames --no-prefix $MergeBase -- 'tests/*.cs')) {
        if ($line.StartsWith('diff --git ')) { $header = $true }
        elseif ($header -and $line.StartsWith('+++ ')) { $file = $line.Substring(4) }
        elseif ($line -match '^@@ -\S+ \+(\d+)') { $header = $false; $number = [int]$Matches[1] }
        elseif (-not $header -and $line.StartsWith('+')) { Test-AddedLine $file $number $line.Substring(1); $number++ }
    }
    foreach ($file in @(& git -C $repoRoot -c core.quotepath=off ls-files --others --exclude-standard -- 'tests/*.cs')) {
        $number = 0
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $repoRoot $file))) { $number++; Test-AddedLine $file $number $line }
    }
    if ($findings.Count -eq 0) {
        Write-Host 'Source-text lint: OK, no added test line names a .cs file.'
        return $true
    }
    foreach ($finding in $findings) { Write-Host $finding }
    Write-Host "Source-text lint: tests must exercise compiled code (link the file in the suite's .csproj) instead of reading .cs source as text." -ForegroundColor Red
    $false
}

# Repo-relative path of $Relative under $Folder with '..' collapsed: '' for the root, $null outside the repository.
function Resolve-RepoPath([string]$Folder, [string]$Relative) {
    if ($Relative -match '^(?:[A-Za-z]:|[\\/])') { return $null }
    $parts = [Collections.Generic.List[string]]::new()
    foreach ($segment in "$Folder/$Relative".Replace('\', '/').Split('/')) {
        if ($segment -eq '..') {
            if ($parts.Count -eq 0) { return $null }
            $parts.RemoveAt($parts.Count - 1)
        }
        elseif ($segment -and $segment -ne '.') { $parts.Add($segment) }
    }
    $parts -join '/'
}

# A listed file, a listed folder with a trailing '/', '' for the root, or $null; tried from the root, then from $Folder.
function Resolve-Literal([string]$Folder, [string]$Text) {
    foreach ($start in '', $Folder) {
        $path = Resolve-RepoPath $start $Text
        if ($null -eq $path) { continue }
        if ($path -eq '' -or $known.Contains($path)) { return $path }
        if ($dirs.Contains($path)) { return "$path/" }
    }
    $null
}

function Add-Rule($Rules, [string]$Path) {
    if (-not $Path) { return }
    if ($Path.IndexOfAny([char[]]'*?') -ge 0) { [void]$Rules.Globs.Add($Path) }
    elseif ($Path.EndsWith('/')) { [void]$Rules.Prefixes.Add($Path) }
    else { [void]$Rules.Files.Add($Path) }
}

# From each start, the longest join of consecutive literals that names a listed path; a join of only '.' and '..' names nothing.
# $Line is the source line the literals start on: a line that only probes existence names nothing, and a top-level
# folder counts only on a line that builds or scans a path.
function Add-LiteralRules($Rules, [string]$Folder, [string[]]$Pieces, [string]$Line) {
    if ($Line -match 'Directory\.Exists\(|File\.Exists\(|Test-Path') { return }
    for ($i = 0; $i -lt $Pieces.Count; $i++) {
        $best = $null
        $end = $i
        $joined = $null
        for ($j = $i; $j -lt $Pieces.Count; $j++) {
            $joined = if ($j -eq $i) { $Pieces[$j] } else { "$joined/$($Pieces[$j])" }
            $hit = Resolve-Literal $Folder $joined
            if ($null -eq $hit) { break }
            if ($hit -and $joined -match '[^./]') { $best = $hit; $end = $j }
            if ($hit -and -not $hit.EndsWith('/')) { break }
        }
        if (-not $best) { continue }
        if ($best -notmatch '^[^/]+/$' -or $Line -match 'Path\.Combine\(|Join-Path|GetFiles\(|EnumerateFiles\(|GetDirectories\(|EnumerateDirectories\(|Get-ChildItem') { Add-Rule $Rules $best }
        $i = $end
    }
}

# The static text before an interpolation hole, cut back to its last '/'; '' unless it keeps at least two segments.
function Get-StaticPrefix([string]$Text, [int]$Hole) {
    $static = $Text.Substring(0, $Hole).Replace('\', '/')
    $static = $static.Substring(0, [Math]::Max(0, $static.LastIndexOf('/')))
    if ($static.Contains('/')) { $static } else { '' }
}

# String literals of a C# or PowerShell file; consecutive C# literals separated only by commas and whitespace are joined with '/'.
function Add-SourceRules($Rules, [string]$Path) {
    $full = Join-Path $repoRoot $Path
    if (-not [IO.File]::Exists($full)) { return }
    $folder = $Path.Substring(0, $Path.LastIndexOf('/'))
    if ($Path.EndsWith('.cs', [StringComparison]::OrdinalIgnoreCase)) {
        $text = [IO.File]::ReadAllText($full)
        if (-not $headRegex.IsMatch($text)) { return }
        foreach ($match in $csLiterals.Matches($text)) {
            if (-not $match.Groups['run'].Success -or -not $headRegex.IsMatch($match.Value)) { continue }
            $prefixes = $match.Groups['pre'].Captures
            $bodies = $match.Groups['body'].Captures
            $pieces = for ($k = 0; $k -lt $bodies.Count; $k++) {
                $pre = $prefixes[$k].Value
                $body = if ($pre.Contains('@')) { $bodies[$k].Value.Replace('""', '"') } else { $bodies[$k].Value.Replace('\\', '\') }
                $hole = if ($pre.Contains('$')) { $body.IndexOf('{') } else { -1 }
                if ($hole -ge 0) { Get-StaticPrefix $body $hole } else { $body.Replace('\', '/') }
            }
            $lineStart = $text.LastIndexOf([char]10, $match.Index) + 1
            $lineEnd = $text.IndexOf([char]10, $match.Index)
            if ($lineEnd -lt 0) { $lineEnd = $text.Length }
            Add-LiteralRules $Rules $folder @($pieces) $text.Substring($lineStart, $lineEnd - $lineStart)
        }
        return
    }
    $tokens = $null
    $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile($full, [ref]$tokens, [ref]$errors)
    foreach ($token in $tokens) {
        if ($token -isnot [Management.Automation.Language.StringToken] -or -not $headRegex.IsMatch($token.Text)) { continue }
        $hole = if ($token -is [Management.Automation.Language.StringExpandableToken]) { $token.Value.IndexOf('$') } else { -1 }
        Add-LiteralRules $Rules $folder @($(if ($hole -ge 0) { Get-StaticPrefix $token.Value $hole } else { $token.Value.Replace('\', '/') })) $token.Extent.StartScriptPosition.Line
    }
}

# Linked items, imports, referenced projects and Directory.Build files of one .csproj, parsed once per run.
function Get-ProjectInfo([string]$Project) {
    if ($projectCache.ContainsKey($Project)) { return $projectCache[$Project] }
    $folder = $Project.Substring(0, [Math]::Max(0, $Project.LastIndexOf('/')))
    $info = [pscustomobject]@{ Rules = [Collections.Generic.List[string]]::new(); References = [Collections.Generic.List[string]]::new() }
    $xml = [xml]::new()
    $xml.Load((Join-Path $repoRoot $Project))
    foreach ($node in $xml.SelectNodes("//*[local-name()='Compile' or local-name()='EmbeddedResource' or local-name()='None' or local-name()='Content' or local-name()='Import' or local-name()='ProjectReference']")) {
        $value = if ($node.LocalName -eq 'Import') { $node.GetAttribute('Project') } else { $node.GetAttribute('Include') }
        foreach ($item in $value.Split(';')) {
            $item = $item.Trim()
            if (-not $item -or $item -match '[$@%]\(') { continue }
            $path = Resolve-RepoPath $folder $item
            if (-not $path) { continue }
            if ($node.LocalName -ne 'ProjectReference') { $info.Rules.Add($path) }
            elseif (Test-Path -LiteralPath (Join-Path $repoRoot $path)) { $info.References.Add($path) }
        }
    }
    $dir = $folder
    while ($true) {
        foreach ($name in 'Directory.Build.props', 'Directory.Build.targets') {
            $candidate = if ($dir) { "$dir/$name" } else { $name }
            if ($known.Contains($candidate)) { $info.Rules.Add($candidate) }
        }
        if (-not $dir) { break }
        $dir = $dir.Substring(0, [Math]::Max(0, $dir.LastIndexOf('/')))
    }
    $projectCache[$Project] = $info
    $info
}

function Add-ProjectRules($Rules, [string]$Project, $Visited) {
    if (-not $Visited.Add($Project)) { return }
    $info = Get-ProjectInfo $Project
    Add-Rule $Rules $Project.Substring(0, $Project.LastIndexOf('/') + 1)
    foreach ($rule in $info.Rules) { Add-Rule $Rules $rule }
    foreach ($reference in $info.References) { Add-ProjectRules $Rules $reference $Visited }
}

function Test-Covered($Rules, [string]$Path) {
    if ($Rules.Files.Contains($Path)) { return $true }
    foreach ($prefix in $Rules.Prefixes) { if ($Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { return $true } }
    foreach ($glob in $Rules.Globs) { if ($Path -like $glob) { return $true } }
    $false
}

if ($LintSourceText) {
    if (Invoke-SourceTextLint (Get-MergeBase)) { exit 0 }
    exit 1
}

$timings = Read-Timings
$lintPassed = $true
$skipped = @()
if ($Changed) {
    $mergeBase = Get-MergeBase
    $lintPassed = Invoke-SourceTextLint $mergeBase
    $changedFiles = @(@(& git -C $repoRoot -c core.quotepath=off diff --name-only --no-renames $mergeBase) + @(& git -C $repoRoot -c core.quotepath=off ls-files --others --exclude-standard) | Sort-Object -Unique)
    Write-Host "Changed files: $($changedFiles.Count) against $Base (merge base $($mergeBase.Substring(0, 8)))."

    # One listing of tracked and untracked files answers every literal lookup; literals match it case-sensitively.
    $known = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $dirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $tops = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $suiteSources = @{}
    foreach ($path in @(& git -C $repoRoot -c core.quotepath=off ls-files --cached --others --exclude-standard)) {
        [void]$known.Add($path)
        [void]$tops.Add($path.Split('/')[0])
        $cut = $path.LastIndexOf('/')
        while ($cut -gt 0 -and $dirs.Add($path.Substring(0, $cut))) { $cut = $path.LastIndexOf('/', $cut - 1) }
        if ($path -match '^tests/([^/]+)/.+\.(?:cs|ps1|psm1)$') { $suiteSources[$Matches[1]] += @($path) }
    }
    # A literal can name a path only if it starts with '..', './' or a top-level name; files with none are skipped unparsed.
    $topNames = @($tops | ForEach-Object { [regex]::Escape($_) }) -join '|'
    $headRegex = [regex]::new("[""'](?:\.\.?[/\\]|\.\.[""']|(?:$topNames)[""'/\\])")
    $csLiterals = [regex]::new(@'
//[^\r\n]*|/\*[\s\S]*?\*/|'(?:[^'\\\r\n]|\\.)+'|\$*"""[\s\S]*?"""|(?<run>(?:(?:(?<pre>\$?@\$?)"(?<body>(?:[^"]|"")*)"|(?<pre>\$?)"(?<body>(?:[^"\\\r\n]|\\.)*)")[\s,]*)+)
'@)

    $projectCache = @{}
    $coverage = @{}
    foreach ($entry in $projects) {
        $rules = [pscustomobject]@{
            Files = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            Prefixes = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            Globs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        }
        $folder = "tests/$($entry.Name)"
        Add-Rule $rules "$folder/"
        if ($entry.Kind -eq 'dotnet') {
            Add-ProjectRules $rules "$folder/$(Split-Path -Leaf $entry.Path)" ([Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase))
        }
        foreach ($source in $suiteSources[$entry.Name]) { Add-SourceRules $rules $source }
        # Scripts the suite runs from a nested tests folder (such as .claude/hooks/tests/): their literals count too, one level deep.
        foreach ($script in @($rules.Files | Where-Object { $_ -like '*/tests/*.ps1' })) {
            Add-SourceRules $rules $script
        }
        foreach ($path in $extraCoverage[$entry.Name]) { Add-Rule $rules $path }
        $coverage[$entry.Name] = $rules
    }

    $hits = @{}
    $uncovered = [Collections.Generic.List[string]]::new()
    foreach ($file in $changedFiles) {
        $covered = $false
        foreach ($entry in $projects) {
            if (-not (Test-Covered $coverage[$entry.Name] $file)) { continue }
            if (-not $hits.ContainsKey($entry.Name)) { $hits[$entry.Name] = [Collections.Generic.List[string]]::new() }
            $hits[$entry.Name].Add($file)
            $covered = $true
        }
        if (-not $covered) { $uncovered.Add($file) }
    }
    $selected = @($projects | Where-Object { $hits.ContainsKey($_.Name) -and ($IncludeExternal -or -not $externalReasons.ContainsKey($_.Name)) })
    $skipped = @($projects | Where-Object { $hits.ContainsKey($_.Name) -and -not $IncludeExternal -and $externalReasons.ContainsKey($_.Name) })
    Write-Host "Suites covering the diff: $($selected.Count)"
    foreach ($entry in $selected) {
        $files = $hits[$entry.Name]
        $more = if ($files.Count -gt 2) { " (+$($files.Count - 2) more)" } else { '' }
        Write-Output ('{0,8}  {1}  <- {2}{3}' -f (Format-Seconds $entry.Name), $entry.Name, (@($files | Select-Object -First 2) -join ', '), $more)
    }
    foreach ($entry in $skipped) { Write-Host "SKIP $($entry.Name): $($externalReasons[$entry.Name])" -ForegroundColor Yellow }
    if ($uncovered.Count -gt 0) {
        Write-Host 'Not covered by any suite:'
        foreach ($file in $uncovered) { Write-Output "  $file" }
    }
}
elseif ($runAll) {
    $selected = @($projects | Where-Object { -not $externalReasons.ContainsKey($_.Name) })
    $skipped = @($projects | Where-Object { $externalReasons.ContainsKey($_.Name) })
}
elseif ($requested.Count -gt 0) {
    $selected = @(foreach ($name in $requested) {
            $match = @($projects | Where-Object Name -IEQ $name)
            if ($match.Count -ne 1) { throw "Unknown regression suite '$name'. Run with -List to see valid names." }
            $match[0]
        })
}
elseif ($Fast) {
    $selected = @($projects | Where-Object { -not $externalReasons.ContainsKey($_.Name) })
}
else {
    $selected = @($projects)
}

if ($Fast) {
    $untimed = @($selected | Where-Object { -not ($timings.ContainsKey($_.Name) -and $timings[$_.Name].exitCode -eq 0) } | ForEach-Object Name)
    $kept = @($selected | Where-Object { $timings.ContainsKey($_.Name) -and $timings[$_.Name].exitCode -eq 0 -and [double]$timings[$_.Name].seconds -lt $FastSeconds })
    Write-Host "Fast: $($kept.Count) of $($selected.Count) suite(s) recorded under $($FastSeconds)s."
    if ($untimed.Count -gt 0) { Write-Host "Not timed by a passing run yet, left out: $($untimed -join ', ')" }
    $selected = $kept
}

$lintExit = if ($lintPassed) { 0 } else { 1 }
if ($List) {
    if (-not $Changed -or $Fast) {
        foreach ($entry in $selected) {
            $suffix = if ($externalReasons.ContainsKey($entry.Name)) { " [external: $($externalReasons[$entry.Name])]" } else { '' }
            Write-Output ('{0,8}  {1}{2}' -f (Format-Seconds $entry.Name), $entry.Name, $suffix)
        }
        if (-not $Changed) { foreach ($entry in $skipped) { Write-Host "SKIP $($entry.Name): $($externalReasons[$entry.Name])" -ForegroundColor Yellow } }
    }
    exit $lintExit
}
if ($selected.Count -eq 0) {
    Write-Host 'No suite to run.'
    exit $lintExit
}

foreach ($entry in $selected) {
    if ($externalReasons.ContainsKey($entry.Name) -and -not $IncludeExternal) {
        throw "$($entry.Name) $($externalReasons[$entry.Name]). Pass -IncludeExternal and supply its required -Arguments."
    }
}

if ($gitCommon) {
    $workspaceRoot = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $gitCommon) '../..'))
    $upgrades = Join-Path $workspaceRoot 'Upgrades/Y4NGZUpgrades'
    $interactions = Join-Path $workspaceRoot 'Interactions/Y4NGZInteractions/src/Y4NGZInteractions/Y4NGZInteractions.csproj'
    if (-not $env:UpgradesRepo -and (Test-Path -LiteralPath $upgrades)) { $env:UpgradesRepo = $upgrades }
    if (-not $env:Y4NGZInteractionsProject -and (Test-Path -LiteralPath $interactions)) { $env:Y4NGZInteractionsProject = $interactions }
}

$failures = [Collections.Generic.List[string]]::new()
$started = Get-Date
foreach ($entry in $selected) {
    Write-Host "`n=== $($entry.Name) ===" -ForegroundColor Cyan
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $exitCode = $null
    Push-Location $repoRoot
    try {
        # Continue keeps a suite's stderr lines from stopping it when the caller redirects streams; its exit code alone decides.
        & {
            $ErrorActionPreference = 'Continue'
            if ($entry.Kind -eq 'dotnet') {
                $commandArgs = @('run', '--project', $entry.Path, '-c', $Configuration)
                if ($Arguments.Count -gt 0) { $commandArgs += '--'; $commandArgs += $Arguments }
                & dotnet @commandArgs
            }
            else {
                & powershell -NoProfile -ExecutionPolicy Bypass -File $entry.Path @Arguments
            }
        }
        $exitCode = $LASTEXITCODE
        if ($exitCode -ne 0) { $failures.Add("$($entry.Name) (exit $exitCode)") }
    }
    catch {
        $failures.Add("$($entry.Name) ($($_.Exception.Message))")
    }
    finally {
        Pop-Location
    }
    $seconds = $clock.Elapsed.TotalSeconds
    Write-Host ('--- {0}: {1}s' -f $entry.Name, $seconds.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture))
    if ($timingsPath) {
        try { Save-Timing $entry.Name $seconds $exitCode }
        catch { Write-Warning "Could not record the time of $($entry.Name) in ${timingsPath}: $($_.Exception.Message)" }
    }
}

# -Changed already printed its skipped external suites with the mapping.
if (-not $Changed) { foreach ($entry in $skipped) { Write-Host "SKIP $($entry.Name): $($externalReasons[$entry.Name])" -ForegroundColor Yellow } }

if (-not $lintPassed) { $failures.Add('source-text lint') }
$total = ((Get-Date) - $started).TotalSeconds.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)
if ($failures.Count -gt 0) {
    Write-Error "Regression failure(s) in ${total}s: $($failures -join '; ')"
    exit 1
}
Write-Host "`nPASS: $($selected.Count) suite(s) in ${total}s." -ForegroundColor Green
