[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# .claude/skills/baseline-compare/baseline-compare.ps1 against synthetic repositories: each holds a copy of
# the script and its two helpers, this worktree's tests/run-regressions.ps1 (so the base export, which has
# no .git, runs the real runner) and tiny suites whose behaviour differs between the base commit and the
# current one. An empty Y4NGZCompany.slnx stands in for the solution (dotnet builds it in about a second).
# Results, exports and fixtures live in the scratch folder, never in the real artifacts tree.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$artifactsRoot = (& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)
$scratch = Join-Path $artifactsRoot 'BaselineCompareChecks-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
[IO.Directory]::CreateDirectory($scratch) | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew()

function Invoke-Git {
    param([string]$Dir)
    $ErrorActionPreference = 'Continue'
    $lines = @(& git -C $Dir @args 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed in ${Dir}: $($lines -join '; ')" }
    $lines
}

function Write-Lf([string]$Path, [string]$Content) {
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, $Content.Replace("`r`n", "`n"))
}

# A repo whose base commit holds $BaseFiles and whose next commit adds $CurrentFiles (repo-relative path -> content).
function New-Fixture([string]$Name, [hashtable]$BaseFiles, [hashtable]$CurrentFiles) {
    $work = Join-Path $scratch "repos/$Name"
    [IO.Directory]::CreateDirectory($work) | Out-Null
    $null = Invoke-Git $work -c init.defaultBranch=main init
    foreach ($setting in 'user.name=fixture', 'user.email=fixture@example.invalid', 'core.autocrlf=false') {
        $key, $value = $setting -split '=', 2
        $null = Invoke-Git $work config $key $value
    }
    $copies = @{
        '.claude/skills/baseline-compare/baseline-compare.ps1' = '.claude/skills/baseline-compare/baseline-compare.ps1'
        '.agents/scripts/artifacts-root.ps1' = '.agents/scripts/artifacts-root.ps1'
        '.agents/scripts/fixture-lock.ps1' = '.agents/scripts/fixture-lock.ps1'
        'tests/run-regressions.ps1' = 'tests/run-regressions.ps1'
    }
    foreach ($path in $copies.Keys) { Write-Lf (Join-Path $work $path) ([IO.File]::ReadAllText((Join-Path $repoRoot $copies[$path]))) }
    Write-Lf (Join-Path $work 'Y4NGZCompany.slnx') "<Solution>`n</Solution>`n"
    foreach ($path in $BaseFiles.Keys) { Write-Lf (Join-Path $work $path) $BaseFiles[$path] }
    $null = Invoke-Git $work add -A
    $null = Invoke-Git $work commit -m base
    $base = @(Invoke-Git $work rev-parse HEAD)[0]
    foreach ($path in $CurrentFiles.Keys) {
        if ($null -eq $CurrentFiles[$path]) { Remove-Item -LiteralPath (Join-Path $work $path) }
        else { Write-Lf (Join-Path $work $path) $CurrentFiles[$path] }
    }
    $null = Invoke-Git $work add -A
    $null = Invoke-Git $work commit --allow-empty -m current
    [pscustomobject]@{ Work = $work; Base = $base }
}

# Runs baseline-compare in the fixture; Rows come from the verdicts.txt it kept, Export is where its base tree was.
function Invoke-Compare($Fixture, [string[]]$Suites) {
    $ErrorActionPreference = 'Continue'
    $script = Join-Path $Fixture.Work '.claude/skills/baseline-compare/baseline-compare.ps1'
    $lines = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $script -Base $Fixture.Base -Suite ($Suites -join ',') -Root $Fixture.Work 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $results = $null
    $logs = @($lines | Where-Object { $_ -cmatch '^Logs: ' })
    if ($logs.Count -eq 1) { $results = $logs[0].Substring(6).Trim() }
    $rows = @()
    $verdicts = if ($results) { Join-Path $results 'verdicts.txt' }
    if ($verdicts -and (Test-Path -LiteralPath $verdicts)) {
        $rows = @(foreach ($line in Get-Content -LiteralPath $verdicts) {
                if ($line -cmatch '^(\S+)\s+(NEW|FIXED|PRE-EXISTING|pass|ERROR)(?:\s+(.*))?$') {
                    [pscustomobject]@{ Item = $Matches[1]; Verdict = $Matches[2]; Detail = "$($Matches[3])".Trim() }
                }
            })
    }
    $export = if ($results) { (Split-Path -Parent $results) -replace '-results$', '' }
    [pscustomobject]@{ Code = $code; Lines = $lines; Results = $results; Rows = $rows; Export = $export }
}

function Get-Rows($Run, [string]$Item) { @($Run.Rows | Where-Object Item -eq $Item) }

# Empty when $Run has exactly the rows $Item should show, as 'Verdict|Detail' pairs.
function Test-Rows($Run, [string]$Item, [string[]]$Expected) {
    $actual = @(Get-Rows $Run $Item | ForEach-Object { "$($_.Verdict)|$($_.Detail)" } | Sort-Object)
    $want = @($Expected | Sort-Object)
    if (($actual -join "`n") -cne ($want -join "`n")) { "rows of ${Item}: [$($actual -join '; ')], expected [$($want -join '; ')]" }
}

$passes = 'exit 0'
$failSame = @'
Write-Output 'FAIL same-failure'
Write-Output 'failure(s) in 0.1s: noise the runner prints in its own words'
exit 1
'@
# The same file on both sides; the trees differ in root, and the side with a .git also in root case, the other in slash form.
$compileSame = @'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tail = 'src\Y4NGZCore\CorePlugin.cs'
$file = if (Test-Path -LiteralPath (Join-Path $root '.git')) { $root.ToUpper() + '\' + $tail } else { ($root + '\' + $tail).Replace('\', '/') }
foreach ($project in 1..2) {
    Write-Output "$file(31,32): error CS0234: The type or namespace name 'Foo' does not exist [$root\src\Y4NGZCore\Y4NGZCore$project.csproj]"
}
exit 1
'@
$compileNew = @'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Write-Output "$root\src\Y4NGZCore\CorePlugin.cs(128,57): error CS0246: The type or namespace name 'Foo' could not be found [$root\src\Y4NGZCore\Y4NGZCore.csproj]"
Write-Output "$root\src\Y4NGZCore\CorePlugin.cs(135,24): error CS0246: The type or namespace name 'Bar' could not be found [$root\src\Y4NGZCore\Y4NGZCore.csproj]"
exit 1
'@
$envSuite = @'
Write-Output "FAIL env UpgradesRepo=$env:UpgradesRepo Interactions=$env:Y4NGZInteractionsProject"
exit 1
'@
$suiteSpecs = [ordered]@{
    SuiteSame = @($failSame, $failSame)
    SuiteNew = @($passes, "Write-Output 'FAIL fresh-failure'`nexit 1")
    SuiteFixed = @("Write-Output 'FAIL old-failure'`nexit 1", $passes)
    SuitePass = @($passes, $passes)
    SuiteCompileSame = @($compileSame, $compileSame)
    SuiteCompileNew = @($passes, $compileNew)
    SuiteExitOnly = @($passes, 'exit 7')
    SuiteEnv = @($envSuite, $envSuite)
}
$baseFiles = @{}
$currentFiles = @{}
foreach ($name in $suiteSpecs.Keys) {
    $baseFiles["tests/$name/run.ps1"] = $suiteSpecs[$name][0]
    if ($suiteSpecs[$name][1] -cne $suiteSpecs[$name][0]) { $currentFiles["tests/$name/run.ps1"] = $suiteSpecs[$name][1] }
}

# The sibling checkouts the runner would find from the fixture's own Git directory (<scratch>/repos/<name>/.git).
$upgrades = Join-Path $scratch 'Upgrades\Y4NGZUpgrades'
$interactions = Join-Path $scratch 'Interactions\Y4NGZInteractions\src\Y4NGZInteractions\Y4NGZInteractions.csproj'
[IO.Directory]::CreateDirectory($upgrades) | Out-Null
Write-Lf $interactions ''

# The runner of a base commit that predates the guard: it dies at its top in a tree without .git.
$deadRunner = '$ErrorActionPreference = ''Stop''; $null.Trim()'
$okSuite = @{ 'tests/SuiteOk/run.ps1' = $passes }
$runnerSource = [IO.File]::ReadAllText((Join-Path $repoRoot 'tests/run-regressions.ps1'))

$previous = @{}
foreach ($name in 'Y4NGZ_ARTIFACTS_ROOT', 'UpgradesRepo', 'Y4NGZInteractionsProject') { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$env:Y4NGZ_ARTIFACTS_ROOT = Join-Path $scratch 'artifacts'
$env:UpgradesRepo = $null
$env:Y4NGZInteractionsProject = $null
try {
    $a = Invoke-Compare (New-Fixture 'main' $baseFiles $currentFiles) @($suiteSpecs.Keys)
    $baseMissing = Invoke-Compare (New-Fixture 'basemissing' @{} $okSuite) @('SuiteOk')
    $currentMissing = Invoke-Compare (New-Fixture 'currentmissing' $okSuite @{ 'tests/SuiteOk/run.ps1' = $null }) @('SuiteOk')
    $oldRunner = Invoke-Compare (New-Fixture 'oldrunner' ($okSuite + @{ 'tests/run-regressions.ps1' = $deadRunner }) @{ 'tests/run-regressions.ps1' = $runnerSource }) @('SuiteOk')
}
finally {
    foreach ($name in $previous.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
}

# A call whose runner never ran the suite on one side: ERROR rows only, naming that side and the exit code, exit non-zero, cleanup done.
function Test-ErrorRun($Run, [string]$Side, [int]$ExitCode) {
    $rows = @($Run.Rows)
    if ($Run.Code -eq 0) { 'baseline-compare exited 0' }
    if ($rows.Count -ne 1 -or $rows[0].Verdict -cne 'ERROR' -or $rows[0].Item -cne 'SuiteOk') { "rows: $(($rows | ForEach-Object { "$($_.Item) $($_.Verdict)" }) -join '; ')" }
    elseif ($rows[0].Detail -cnotmatch "^$Side did not run the suite \(exit $ExitCode\); log .+$Side-SuiteOk\.log$") { "detail: $($rows[0].Detail)" }
    if (-not $Run.Results) { 'no results folder' }
    elseif ($Run.Export -and (Test-Path -LiteralPath $Run.Export)) { 'the export was not removed' }
}

$cases = @(
    @{
        Name = '(a) the same FAIL line on both sides is PRE-EXISTING, and the runner''s own lower-case failure(s) line is not a row'
        Run = { Test-Rows $a 'SuiteSame' @('PRE-EXISTING|FAIL same-failure') }
    },
    @{
        Name = '(b) a FAIL line only here is NEW'
        Run = { Test-Rows $a 'SuiteNew' @('NEW|FAIL fresh-failure') }
    },
    @{
        Name = '(c) a FAIL line only on the base is FIXED'
        Run = { Test-Rows $a 'SuiteFixed' @('FIXED|FAIL old-failure') }
    },
    @{
        Name = '(d) a suite passing on both sides is pass, and the base side ran the real runner in a tree without .git'
        Run = {
            Test-Rows $a 'SuitePass' @('pass|')
            $log = if ($a.Results) { Join-Path $a.Results 'base-SuitePass.log' }
            if (-not $log -or -not (Test-Path -LiteralPath $log)) { 'no base-SuitePass.log' }
            else {
                $text = Get-Content -LiteralPath $log -Raw
                if ($text -notmatch 'PASS: 1 suite\(s\)') { 'the base log has no PASS line' }
                if ($text -match 'fatal:') { 'the base log holds a git error' }
            }
        }
    },
    @{
        Name = '(e) the same compiler error under different roots (slash form, case) is one PRE-EXISTING row, relative to the tree, printed twice'
        Run = { Test-Rows $a 'SuiteCompileSame' @('PRE-EXISTING|src\Y4NGZCore\CorePlugin.cs(31,32): error CS0234') }
    },
    @{
        Name = '(f) compiler errors only here are NEW rows, one per file position'
        Run = { Test-Rows $a 'SuiteCompileNew' @('NEW|src\Y4NGZCore\CorePlugin.cs(128,57): error CS0246', 'NEW|src\Y4NGZCore\CorePlugin.cs(135,24): error CS0246') }
    },
    @{
        Name = '(g) a suite exiting non-zero without any failure line is NEW as "exit 1", the exit code of the runner'
        Run = { Test-Rows $a 'SuiteExitOnly' @('NEW|exit 1') }
    },
    @{
        Name = '(h) the base side gets the sibling checkout paths of the current checkout, so both sides print the same'
        Run = {
            $rows = @(Get-Rows $a 'SuiteEnv')
            if ($rows.Count -ne 1 -or $rows[0].Verdict -cne 'PRE-EXISTING') { "rows: $(($rows | ForEach-Object { "$($_.Verdict) $($_.Detail)" }) -join '; ')" }
            elseif ($rows[0].Detail.Replace('/', '\') -ine "FAIL env UpgradesRepo=$upgrades Interactions=$interactions") { "detail: $($rows[0].Detail)" }
        }
    },
    @{
        Name = '(i) a run with no ERROR row exits 0 and no row is missing'
        Run = {
            if ($a.Code -ne 0) { "exit $($a.Code): $(($a.Lines | Select-Object -Last 3) -join ' | ')" }
            if (@($a.Rows | Where-Object Verdict -ceq 'ERROR').Count -ne 0) { 'an ERROR row' }
            $missing = @($suiteSpecs.Keys | Where-Object { @(Get-Rows $a $_).Count -eq 0 })
            if ($missing.Count -gt 0) { "no row for $($missing -join ', ')" }
        }
    },
    @{
        Name = '(j) a suite missing on the base (its runner throws before the suite) gives one ERROR row naming base and its log, exit non-zero, and the export removed'
        Run = { Test-ErrorRun $baseMissing 'base' 1 }
    },
    @{
        Name = '(k) a suite missing on the current tree gives one ERROR row naming current and its log, exit non-zero, and the export removed'
        Run = { Test-ErrorRun $currentMissing 'current' 1 }
    },
    @{
        Name = '(l) a base commit whose own runner dies without .git still runs, under the current runner: pass, exit 0'
        Run = {
            if ($oldRunner.Code -ne 0) { "exit $($oldRunner.Code)" }
            Test-Rows $oldRunner 'SuiteOk' @('pass|')
        }
    }
)

$failed = 0
foreach ($case in $cases) {
    $problems = @(& $case.Run | Where-Object { $_ })
    if ($problems.Count -eq 0) { Write-Output "PASS: $($case.Name)" }
    else {
        $failed++
        Write-Output "FAIL: $($case.Name)"
        foreach ($problem in $problems) { Write-Output "  - $problem" }
    }
}

Write-Output "Baseline compare checks: $($cases.Count - $failed) passed, $failed failed in $($clock.Elapsed.TotalSeconds.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture))s."
if ($failed -gt 0) { exit 1 }
