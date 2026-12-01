[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Part A: release/modpack/check-config-markers.ps1 against the real tables and against copies with one rule broken at a time; every
# case asserts the exit code, the exact set of failing rule ids and one text fragment. Part B: the shipped config tree
# (Get-PackConfigFiles) is written to a fresh BepInEx config folder and each first-party plugin built from this repo starts twice
# through the driver, which fails when a launch changes, backs up or loses a shipped value or marker.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$modpackSource = 'release/modpack/'
$checker = Join-Path $repoRoot ($modpackSource + 'check-config-markers.ps1')
$markersPath = Join-Path $repoRoot ($modpackSource + 'config-markers.tsv')
$utf8NoBom = [Text.UTF8Encoding]::new($false)

. (Join-Path $repoRoot ($modpackSource + 'PackShared.ps1'))

# One entry per plugin the driver launches: the source folder (the repository path that selects this suite) and its project file.
$plugins = @(
    @{ Name = 'Contracted'; Source = 'src/Y4NGZCompany/'; Project = 'Y4NGZCompany.csproj' }
    @{ Name = 'MonitorTakeover'; Source = 'src/Y4NGZMonitorTakeover/'; Project = 'Y4NGZMonitorTakeover.csproj' }
    @{ Name = 'LethalCCTV'; Source = 'src/LethalCCTV/'; Project = 'LethalCCTV.csproj' }
    @{ Name = 'Y4NGZShipSystems'; Source = 'src/Y4NGZShipSystems/'; Project = 'Y4NGZShipSystems.csproj' }
    @{ Name = 'Y4NGZUI'; Source = 'src/Y4NGZUI/'; Project = 'Y4NGZUI.csproj' }
)
$driverProject = Join-Path $PSScriptRoot 'Driver/ModpackConfigStartupDriver.csproj'

$companyFile = 'com.y4ngz.company.cfg'
$upgradesLayout = 'Y4NGZUpgrades/lgu-layout-default.migrated'
$contractedRow = @(Read-ConfigMarkers -Root $repoRoot | Where-Object { $_.Package -ceq 'Contracted' -and $_.Kind -eq 'key' })[0]
$schemaLine = "$($contractedRow.Key) = $($contractedRow.Value)"

$artifacts = [IO.Path]::GetFullPath(([string](& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)).Trim())
$scratch = Join-Path $artifacts "ModpackConfigStartupChecks-$PID"

$script:caseCount = 0
$script:failed = 0
function Write-Case([string]$Name, [string[]]$Problems, [string]$Output) {
    $script:caseCount++
    if ($Problems.Count -eq 0) { Write-Output "PASS: $Name"; return }
    $script:failed++
    Write-Output "FAIL: $Name"
    foreach ($problem in $Problems) { Write-Output "  - $problem" }
    if ($Output) { Write-Output (($Output.TrimEnd() -split "`r?`n" | ForEach-Object { "    | $_" }) -join [Environment]::NewLine) }
}

# Runs a native command with stderr merged into its output; the exit code and the text come back together.
function Invoke-Native([string]$File, [string[]]$Arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & $File @Arguments 2>&1 | Out-String
    [pscustomobject]@{ Exit = $LASTEXITCODE; Output = $output }
}

# A case whose only assertion is the exit code of a native run; the run's output is shown on failure.
function Write-ExitCase([string]$Name, $Run, [int]$Expected) {
    $problems = [Collections.Generic.List[string]]::new()
    if ($Run.Exit -ne $Expected) { $problems.Add("exit $($Run.Exit), expected $Expected") }
    Write-Case $Name $problems $(if ($problems.Count -gt 0) { $Run.Output } else { '' })
}

function Write-Tree($Tree, [string]$Dir) {
    foreach ($name in $Tree.Keys) {
        $target = Join-Path $Dir $name
        New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
        [IO.File]::WriteAllText($target, $Tree[$name], $utf8NoBom)
    }
}

# The driver's expect.tsv: every shipped value, every key marker and every side-file marker (empty section and key).
function Get-ExpectText($Values, $Markers) {
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add("file`tsection`tkey`tvalue")
    foreach ($row in $Values) { $lines.Add("$($row.File)`t$($row.Section)`t$($row.Key)`t$($row.Value)") }
    foreach ($row in @($Markers | Where-Object { $_.Kind -eq 'key' })) { $lines.Add("$($row.File)`t$($row.Section)`t$($row.Key)`t$($row.Value)") }
    foreach ($row in @($Markers | Where-Object { $_.Kind -eq 'side' })) { $lines.Add("$($row.Path)`t`t`t$($row.Value)") }
    return (($lines -join "`n") + "`n")
}

# --- Part A: the check ---------------------------------------------------------------------------------------------
function Edit-MarkerRow($Lines, [string]$Package, [int]$Column, [string]$Text) {
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].StartsWith("$Package`t", [StringComparison]::Ordinal)) {
            $cells = $Lines[$i].Split("`t")
            $cells[$Column] = $Text
            $Lines[$i] = $cells -join "`t"
            return
        }
    }
    throw "fixture error: no marker row for $Package"
}
function Edit-TreeFile([string]$Dir, [string]$Name, [string]$Old, [string]$New) {
    $path = Join-Path $Dir $Name
    $text = [IO.File]::ReadAllText($path)
    if (-not $text.Contains($Old)) { throw "fixture error: $Name does not hold '$Old'" }
    [IO.File]::WriteAllText($path, $text.Replace($Old, $New), $utf8NoBom)
}
function Edit-RootFile([string]$Root, [string]$Name, [scriptblock]$Edit) {
    $path = Join-Path $Root ('release/modpack/' + $Name)
    $lines = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines($path))
    & $Edit $lines
    [IO.File]::WriteAllLines($path, $lines)
}
function Remove-MarkerRow($Lines, [string]$Package) {
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].StartsWith("$Package`t", [StringComparison]::Ordinal)) { $Lines.RemoveAt($i); return }
    }
    throw "fixture error: no marker row for $Package"
}

$cases = @(
    @{ Name = 'real tables and the generated tree pass'; Exit = 0; Rules = @(); Fragment = 'RESULT: OK - ' }
    @{ Name = 'M1: a shipped first-party file without a marker row'; Exit = 1; Rules = @('M1'); Fragment = "$companyFile is a shipped first-party file with no row in config-markers.tsv"
        Markers = { param($lines) Remove-MarkerRow $lines 'Contracted' } }
    @{ Name = 'M2: a key marker that is also a value row'; Exit = 1; Rules = @('M2'); Fragment = 'is also a row of config-values.tsv'
        Markers = { param($lines) $lines.Add("Contracted`t$($contractedRow.Version)`t$companyFile`t[Quota] Starting Quota`t300`tfixture") } }
    @{ Name = 'M3: markers read from another version than the pin'; Exit = 1; Rules = @('M3'); Fragment = 'markers were read from 1.0.2; pins.txt pins'
        Markers = { param($lines) Edit-MarkerRow $lines 'Contracted' 1 '1.0.2' } }
    @{ Name = 'M4: a marker older than the constant in the code'; Exit = 1; Rules = @('M4'); Fragment = 'ConfigSchemaVersion = 15 is older than CurrentSchemaVersion = '
        Markers = { param($lines) Edit-MarkerRow $lines 'Contracted' 4 '15' } }
    @{ Name = 'M5: a cfg without its migration section'; Exit = 1; Rules = @('M5'); Fragment = "config/$companyFile lacks [00 - Migration] ConfigSchemaVersion"
        Tree = { param($dir) Edit-TreeFile $dir $companyFile "[00 - Migration]`r`n$schemaLine`r`n`r`n" '' } }
    @{ Name = 'M5: a side-file marker that is missing'; Exit = 1; Rules = @('M5'); Fragment = "config/$upgradesLayout is missing"
        Tree = { param($dir) Remove-Item -LiteralPath (Join-Path $dir $upgradesLayout) -Force } }
    @{ Name = 'M6: a schema version older than the pack needs'; Exit = 1; Rules = @('M6'); Fragment = "config/$companyFile [00 - Migration] ConfigSchemaVersion is 15, older than the $($contractedRow.Value)"
        Tree = { param($dir) Edit-TreeFile $dir $companyFile $schemaLine "$($contractedRow.Key) = 15" } }
    @{ Name = 'a malformed marker table exits 3 naming its line'; Exit = 3; Rules = @(); Fragment = 'config-markers.tsv line 2'
        Markers = { param($lines) $lines[1] = $lines[1] + "`textra" } }
    @{ Name = 'a malformed first-party.tsv exits 3 naming the file'; Exit = 3; Rules = @(); Fragment = 'first-party.tsv needs the header'
        Root = { param($root) Edit-RootFile $root 'first-party.tsv' { param($lines) $lines[0] = 'Package,Thunderstore,Repo,VersionSource' } } }
)

New-Item -ItemType Directory -Path $scratch -Force | Out-Null
try {
    $n = 0
    foreach ($case in $cases) {
        $n++
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $checker)
        try {
            if ($case.ContainsKey('Markers')) {
                $lines = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines($markersPath))
                & $case.Markers $lines
                $copy = Join-Path $scratch "markers-$n.tsv"
                [IO.File]::WriteAllLines($copy, $lines)
                $arguments += @('-MarkersPath', $copy)
            }
            if ($case.ContainsKey('Tree')) {
                $dir = Join-Path $scratch "config-$n"
                Write-Tree (Get-PackConfigFiles -Root $repoRoot) $dir
                & $case.Tree $dir
                $arguments += @('-ConfigDir', $dir)
            }
            if ($case.ContainsKey('Root')) {
                $copyRoot = Join-Path $scratch "root-$n"
                $copyPack = Join-Path $copyRoot 'release/modpack'
                New-Item -ItemType Directory -Path $copyPack -Force | Out-Null
                foreach ($name in 'config-values.tsv', 'config-markers.tsv', 'first-party.tsv', 'pins.txt') { Copy-Item -LiteralPath (Join-Path $repoRoot ($modpackSource + $name)) -Destination $copyPack }
                & $case.Root $copyRoot
                $arguments += @('-Root', $copyRoot)
            }
        }
        catch {
            Write-Case $case.Name @("fixture error: $($_.Exception.Message)") ''
            continue
        }
        $run = Invoke-Native 'powershell' $arguments

        $problems = [Collections.Generic.List[string]]::new()
        if ($run.Exit -ne $case.Exit) { $problems.Add("exit $($run.Exit), expected $($case.Exit)") }
        $found = @([regex]::Matches($run.Output, '(?m)^RULE (M\d+):') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
        $wanted = @($case.Rules | Sort-Object)
        if (($found -join ',') -cne ($wanted -join ',')) { $problems.Add("failing rules '$($found -join ',')', expected '$($wanted -join ',')'") }
        if (-not $run.Output.Contains($case.Fragment)) { $problems.Add("output lacks '$($case.Fragment)'") }
        Write-Case $case.Name $problems $run.Output
    }

    # --- Part B: real startup of the plugins built from this repo ------------------------------------------------------
    function Write-BuildCase([string]$Name, $Run) {
        $problems = [Collections.Generic.List[string]]::new()
        if ($Run.Exit -ne 0) { $problems.Add("exit $($Run.Exit)") }
        Write-Case $Name $problems $(if ($problems.Count -gt 0) { $Run.Output } else { '' })
    }
    function Get-Property($Properties, [string]$Name) {
        $property = $Properties.PSObject.Properties[$Name]
        if ($null -ne $property) { [string]$property.Value } else { '' }
    }

    $driverOut = Join-Path $scratch 'driver'
    $build = Invoke-Native 'dotnet' @('build', $driverProject, '-c', 'Debug', '-o', $driverOut, '-nologo', '-v', 'q')
    Write-BuildCase 'startup: the driver builds' $build
    $driverDll = Join-Path $driverOut 'ModpackConfigStartupDriver.dll'

    $built = @{}
    foreach ($plugin in $plugins) {
        $project = Join-Path $repoRoot ($plugin.Source + $plugin.Project)
        $build = Invoke-Native 'dotnet' @('build', $project, '-c', 'Debug', '-nologo', '-v', 'q')
        if ($build.Exit -eq 0) {
            $build = Invoke-Native 'dotnet' @('msbuild', $project, '-getProperty:TargetPath,GameManagedDir,BepInExCore,BepInExPlugins', '-p:Configuration=Debug', '-nologo')
            $properties = $null
            try { $properties = ($build.Output | ConvertFrom-Json).Properties } catch { $build.Exit = 1 }
            if ($build.Exit -eq 0) {
                $targetPath = Get-Property $properties 'TargetPath'
                if (-not $targetPath -or -not (Test-Path -LiteralPath $targetPath -PathType Leaf)) { $build.Exit = 1; $build.Output = "no built TargetPath: '$targetPath'`n" + $build.Output }
                else {
                    $probe = @((Split-Path $targetPath -Parent), (Get-Property $properties 'GameManagedDir'), (Get-Property $properties 'BepInExCore'), (Get-Property $properties 'BepInExPlugins')) |
                        Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Container) }
                    $built[$plugin.Name] = @{ Dll = $targetPath; Probe = ($probe -join ';') }
                }
            }
        }
        Write-BuildCase "startup: $($plugin.Name) builds in Debug" $build
    }

    $values = @(Read-ConfigValues -Root $repoRoot)
    $markers = @(Read-ConfigMarkers -Root $repoRoot)
    $tree = Get-PackConfigFiles -Root $repoRoot
    $expect = Get-ExpectText $values $markers

    function Invoke-Launch([string]$Plugin, $Folder) {
        Invoke-Native 'dotnet' @($driverDll, '--plugin', $Plugin, '--dll', $built[$Plugin].Dll, '--config-dir', $Folder.ConfigDir, '--expect', $Folder.Expect, '--probe', $built[$Plugin].Probe)
    }
    function New-StartupFolder([string]$Name, $Tree, [string]$ExpectText) {
        $root = Join-Path $scratch "startup-$Name"
        $configDir = Join-Path $root 'BepInEx/config'
        Write-Tree $Tree $configDir
        $expectPath = Join-Path $root 'expect.tsv'
        [IO.File]::WriteAllText($expectPath, $ExpectText, $utf8NoBom)
        return @{ ConfigDir = $configDir; Expect = $expectPath }
    }

    if (Test-Path -LiteralPath $driverDll -PathType Leaf) {
        foreach ($plugin in @($plugins | Where-Object { $built.ContainsKey($_.Name) })) {
            $folder = New-StartupFolder $plugin.Name $tree $expect
            foreach ($launch in 1, 2) {
                Write-ExitCase "startup: $($plugin.Name) launch $launch keeps every shipped value" (Invoke-Launch $plugin.Name $folder) 0
            }
        }

        # The pack ships a schema version one below what the code expects: the launch migrates and the case must go red.
        if ($built.ContainsKey('Contracted')) {
            $behind = [Collections.Generic.List[string]]::new([string[]][IO.File]::ReadAllLines($markersPath))
            Edit-MarkerRow $behind 'Contracted' 4 '21'
            $behindPath = Join-Path $scratch 'markers-behind.tsv'
            [IO.File]::WriteAllLines($behindPath, $behind)
            $behindMarkers = @(Read-ConfigMarkers -Root $repoRoot -Path $behindPath)
            $folder = New-StartupFolder 'Contracted-behind' (Get-PackConfigFiles -Root $repoRoot -MarkersPath $behindPath) (Get-ExpectText $values $behindMarkers)
            Write-ExitCase 'startup: Contracted with a pack schema version behind the code fails' (Invoke-Launch 'Contracted' $folder) 1
        }
    }
}
finally {
    if ($scratch.StartsWith($artifacts, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $scratch)) { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Output "Modpack config startup checks: $($script:caseCount - $script:failed) passed, $script:failed failed."
if ($script:failed -gt 0) { exit 1 }
