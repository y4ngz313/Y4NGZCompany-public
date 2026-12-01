[CmdletBinding()]
param(
    [switch]$ShowOutput
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# release/publish-thunderstore.ps1 inside fixture repositories with a bare origin. The stager,
# the release-state checker, the uploader and the mirror script are stubs that append their name
# to order.log, record their arguments and exit as each case scripts, so the suite sends no
# request and builds nothing. Each case asserts the exit code, the printed text and the exact
# order of the steps that ran.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$chain = Join-Path $repoRoot 'release/publish-thunderstore.ps1'
$artifactsRoot = Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1'
$scratch = Join-Path ((& $artifactsRoot -RepoRoot $repoRoot) | Select-Object -Last 1).Trim() 'ThunderstorePublishChecks-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }

# Every stub first appends its step name to order.log and its arguments to <step>.log, then
# exits or writes as the case's scenario.json says.
$stubHeader = @'
$stubDir = $env:STUB_DIR
$scenario = Get-Content -LiteralPath (Join-Path $stubDir 'scenario.json') -Raw | ConvertFrom-Json
Add-Content -LiteralPath (Join-Path $stubDir 'order.log') -Value '<step>'
Add-Content -LiteralPath (Join-Path $stubDir '<step>.log') -Value ($args -join ' ')
'@
$stubs = @{
    'release/check-release-state.ps1' = @('check', @'
foreach ($line in @($scenario.checkLines)) { Write-Output $line }
exit $scenario.checkExit
'@)
    'release/stage-all.ps1' = @('stage', @'
if ($scenario.stageExit -ne 0) { exit $scenario.stageExit }
$outputDir = $args[[array]::IndexOf($args, '-OutputDir') + 1]
$package = $args[[array]::IndexOf($args, '-Package') + 1]
$folder = Join-Path $outputDir $package
[IO.Directory]::CreateDirectory($folder) | Out-Null
Set-Content -LiteralPath (Join-Path $folder $scenario.zipName) -Value 'zip'
exit 0
'@)
    '.agents/scripts/thunderstore-upload.ps1' = @('upload', 'exit $scenario.uploadExit')
    'release/sync-public-mirrors.ps1' = @('mirror', 'exit $scenario.mirrorExit')
}

$tableHead = @('Package                        | Local  | Live   | Above live | Pins             | Result', '-------------------------------|--------|--------|------------|------------------|-------')
$tableRows = @(
    'Y4NGZCore                      | 1.0.16 | 1.0.15 | 1          | -                | PASS',
    'Y4NGZShipSystems (ShipSystems) | 1.0.2  | 1.0.1  | 1          | Y4NGZCore-1.0.16 | PASS',
    'BloodVFX                       | 1.1.8  | 1.1.7  | 1          | -                | PASS',
    'Y4NGZExtra                     | 1.0.0  | 1.0.0  | 0          | -                | PASS'
)
$pinWarning = "WARN Y4NGZShipSystems (ShipSystems): pin Y4NGZ313-Y4NGZCore-1.0.16 is above Y4NGZCore's live version (live 1.0.15); allowed because it is this repo's Y4NGZCore candidate in the same release train: upload Y4NGZCore 1.0.16 first"

function Invoke-FixtureGit([string]$root, [string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & git -C $root -c core.autocrlf=false -c user.name=fixture -c user.email=fixture@example.invalid @arguments 2>&1
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($exitCode -ne 0) { throw "git $($arguments -join ' ') failed in ${root}: $(($output | Out-String).Trim())" }
    return ($output | Out-String).Trim()
}

# Builds the case folder: origin.git, work (the repository the chain runs in, pushed to origin/main)
# and stub (scenario and logs, outside work so they never dirty it). Returns work and stub paths.
function New-Fixture([string]$name, [hashtable]$scenario) {
    $caseDir = Join-Path $scratch $name
    $work = Join-Path $caseDir 'work'
    $stub = Join-Path $caseDir 'stub'
    [IO.Directory]::CreateDirectory($stub) | Out-Null
    Invoke-FixtureGit $caseDir @('init', '--bare', '-q', 'origin.git') | Out-Null
    Invoke-FixtureGit $caseDir @('init', '-q', 'work') | Out-Null
    $files = @{
        'release/publish-thunderstore.ps1'     = [IO.File]::ReadAllText($chain)
        '.agents/scripts/artifacts-root.ps1'   = [IO.File]::ReadAllText($artifactsRoot)
        'notes.txt'                            = 'notes'
        '.claude/skills/demo/SKILL.md'         = 'skill'
    }
    foreach ($path in $stubs.Keys) { $files[$path] = $stubHeader.Replace('<step>', $stubs[$path][0]) + "`r`n" + $stubs[$path][1] }
    foreach ($path in $files.Keys) {
        $full = Join-Path $work $path
        [IO.Directory]::CreateDirectory((Split-Path -Parent $full)) | Out-Null
        [IO.File]::WriteAllText($full, $files[$path])
    }
    Invoke-FixtureGit $work @('add', '-A') | Out-Null
    Invoke-FixtureGit $work @('commit', '-q', '-m', 'base') | Out-Null
    Invoke-FixtureGit $work @('branch', '-M', 'main') | Out-Null
    Invoke-FixtureGit $work @('remote', 'add', 'origin', (Join-Path $caseDir 'origin.git')) | Out-Null
    Invoke-FixtureGit $work @('push', '-q', 'origin', 'main') | Out-Null
    [IO.File]::WriteAllText((Join-Path $stub 'scenario.json'), (ConvertTo-Json -InputObject $scenario -Depth 4))
    return [pscustomobject]@{ Dir = $caseDir; Work = $work; Stub = $stub }
}

$full = @('check', 'stage', 'upload', 'mirror')
$cases = @(
    @{ Name = 'a tracked change refuses and nothing is staged'; ExitCode = 1; Order = @()
       Prepare = { param($w) [IO.File]::AppendAllText((Join-Path $w 'notes.txt'), 'changed') }
       Contains = @('working tree is not clean', 'notes.txt') },
    @{ Name = 'an untracked file outside .claude/skills refuses'; ExitCode = 1; Order = @()
       Prepare = { param($w) [IO.File]::WriteAllText((Join-Path $w 'stray.txt'), 'x') }
       Contains = @('working tree is not clean', 'stray.txt') },
    @{ Name = 'changes under .claude/skills are allowed'; ExitCode = 0; Order = $full
       Prepare = {
           param($w)
           [IO.File]::AppendAllText((Join-Path $w '.claude/skills/demo/SKILL.md'), 'changed')
           [IO.File]::WriteAllText((Join-Path $w '.claude/skills/demo/extra.md'), 'x')
       } },
    @{ Name = 'HEAD not on origin/main refuses'; ExitCode = 1; Order = @()
       Prepare = {
           param($w)
           [IO.File]::AppendAllText((Join-Path $w 'notes.txt'), 'local')
           Invoke-FixtureGit $w @('commit', '-q', '-a', '-m', 'local only') | Out-Null
       }
       Contains = @('not an ancestor of origin/main') },
    @{ Name = 'release-state exit 1 refuses'; ExitCode = 1; Order = @('check'); Scenario = @{ checkExit = 1 }
       Contains = @('check-release-state.ps1 exited 1') },
    @{ Name = 'release-state exit 3 refuses'; ExitCode = 1; Order = @('check'); Scenario = @{ checkExit = 3 }
       Contains = @('check-release-state.ps1 exited 3') },
    @{ Name = 'release-state exit 2 exits 2 and is never a pass'; ExitCode = 2; Order = @('check'); Scenario = @{ checkExit = 2 }
       Contains = @('live data unavailable is never a pass') },
    @{ Name = 'a pin warning for this package refuses'; Package = 'ShipSystems'; ExitCode = 1; Order = @('check')
       Scenario = @{ checkLines = $tableHead + $tableRows + $pinWarning }
       Contains = @('pin Y4NGZ313-Y4NGZCore-1.0.16', 'upload the pinned dependency first') },
    @{ Name = 'a pin warning for another package does not refuse'; ExitCode = 0; Order = $full
       Scenario = @{ checkLines = $tableHead + $tableRows + $pinWarning } },
    @{ Name = 'an unknown package refuses'; Package = 'Nope'; ExitCode = 1; Order = @('check')
       Contains = @("'Nope' is not a package", 'known: Y4NGZCore, ShipSystems, BloodVFX') },
    @{ Name = 'success stages the stage name, uploads the Thunderstore name and stages the mirror'
       Package = 'ShipSystems'; ExitCode = 0; Order = $full; Scenario = @{ zipName = 'Y4NGZ313-ShipSystems-1.0.2.zip' }
       Log = @{
           stage = @('-Package Y4NGZShipSystems', '-OutputDir')
           upload = @('Y4NGZ313-ShipSystems-1.0.2.zip', '-Name ShipSystems', '-Version 1.0.2', '-Commit {head}', '-RepoRoot')
           mirror = @('-Package ShipSystems', '-Ref {head}', '-Version 1.0.2')
       }
       NoLog = @{ upload = @('-DryRun'); mirror = @('-Commit', '-Push') }
       Contains = @('sync-public-mirrors.ps1 -Package ShipSystems -Ref {head} -Version 1.0.2 -Commit',
           'sync-public-mirrors.ps1 -Package ShipSystems -Ref {head} -Version 1.0.2 -Push', 'needs a push grant and Lawson') },
    @{ Name = 'a library package mirrors to Company'; ExitCode = 0; Order = $full
       Log = @{ mirror = @('-Package Company', '-Version 1.0.16') } },
    @{ Name = 'a package without a mirror prints no public mirror'; Package = 'Y4NGZExtra'; ExitCode = 0
       Order = @('check', 'stage', 'upload'); Scenario = @{ zipName = 'Y4NGZ313-Y4NGZExtra-1.0.0.zip' }
       Contains = @('no public mirror for Y4NGZExtra') },
    @{ Name = 'uploader exit 1 propagates and no mirror runs'; ExitCode = 1; Order = @('check', 'stage', 'upload'); Scenario = @{ uploadExit = 1 } },
    @{ Name = 'uploader exit 2 propagates and no mirror runs'; ExitCode = 2; Order = @('check', 'stage', 'upload'); Scenario = @{ uploadExit = 2 } },
    @{ Name = 'a failing stager refuses before the upload'; ExitCode = 1; Order = @('check', 'stage'); Scenario = @{ stageExit = 1 }
       Contains = @('stage-all.ps1 exited 1') },
    @{ Name = 'a failing mirror stage after the upload exits 2'; ExitCode = 2; Order = $full; Scenario = @{ mirrorExit = 1 }
       Contains = @('the upload succeeded') },
    @{ Name = 'DryRun passes through to the uploader and runs no mirror'; ExitCode = 0; Order = @('check', 'stage', 'upload')
       Args = @('-DryRun', '-ApiBaseUri', 'http://127.0.0.1:9', '-TokenPath', 'C:\fixture\none.token', '-PollTimeoutSec', '5', '-PollIntervalSec', '1')
       Log = @{ upload = @('-DryRun', '-ApiBaseUri http://127.0.0.1:9', '-TokenPath C:\fixture\none.token', '-PollTimeoutSec 5', '-PollIntervalSec 1') }
       Contains = @('dry run; after a real upload the mirror step runs: powershell -NoProfile -File release/sync-public-mirrors.ps1 -Package Company') }
)

$savedArtifactsRoot = $env:Y4NGZ_ARTIFACTS_ROOT
$failed = 0
try {
    $index = 0
    foreach ($case in $cases) {
        $index++
        $package = if ($case.ContainsKey('Package')) { $case.Package } else { 'Y4NGZCore' }
        $scenario = @{ checkExit = 0; checkLines = $tableHead + $tableRows; stageExit = 0; uploadExit = 0; mirrorExit = 0; zipName = 'Y4NGZ313-Y4NGZCore-1.0.16.zip' }
        if ($case.ContainsKey('Scenario')) { foreach ($key in $case.Scenario.Keys) { $scenario[$key] = $case.Scenario[$key] } }
        $fixture = New-Fixture ('case' + $index) $scenario
        if ($case.ContainsKey('Prepare')) { & $case.Prepare $fixture.Work }
        $head = Invoke-FixtureGit $fixture.Work @('rev-parse', 'HEAD')

        $env:STUB_DIR = $fixture.Stub
        $env:Y4NGZ_ARTIFACTS_ROOT = Join-Path $fixture.Dir 'artifacts'
        $arguments = @('-Package', $package)
        if ($case.ContainsKey('Args')) { $arguments += $case.Args }
        $ErrorActionPreference = 'Continue'
        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $fixture.Work 'release/publish-thunderstore.ps1') @arguments 2>&1 | Out-String
        $exitCode = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'

        $problems = [Collections.Generic.List[string]]::new()
        if ($exitCode -ne $case.ExitCode) { $problems.Add("exit $exitCode, expected $($case.ExitCode)") }
        $orderPath = Join-Path $fixture.Stub 'order.log'
        $ran = if (Test-Path -LiteralPath $orderPath) { @(Get-Content -LiteralPath $orderPath) } else { @() }
        if (($ran -join ',') -ne ($case.Order -join ',')) { $problems.Add("steps ran [$($ran -join ',')], expected [$($case.Order -join ',')]") }
        foreach ($expected in @($case['Contains'])) {
            if ($expected -and -not $output.Contains($expected.Replace('{head}', $head))) { $problems.Add("missing output: $expected") }
        }
        foreach ($step in @('stage', 'upload', 'mirror')) {
            $logPath = Join-Path $fixture.Stub "$step.log"
            $logText = if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Raw } else { '' }
            if ($case.ContainsKey('Log') -and $case.Log.ContainsKey($step)) {
                foreach ($expected in $case.Log[$step]) {
                    if (-not $logText.Contains($expected.Replace('{head}', $head))) { $problems.Add("$step call lacks: $expected") }
                }
            }
            if ($case.ContainsKey('NoLog') -and $case.NoLog.ContainsKey($step)) {
                foreach ($unexpected in $case.NoLog[$step]) {
                    if ($logText.Contains($unexpected)) { $problems.Add("$step call has: $unexpected") }
                }
            }
        }

        if ($problems.Count -eq 0) {
            Write-Output "PASS: $($case.Name)"
            if ($ShowOutput) { Write-Output (($output.TrimEnd() -split "`r?`n" | ForEach-Object { "    | $_" }) -join [Environment]::NewLine) }
        }
        else {
            $failed++
            Write-Output "FAIL: $($case.Name)"
            foreach ($problem in $problems) { Write-Output "  - $problem" }
            Write-Output (($output.TrimEnd() -split "`r?`n" | ForEach-Object { "    | $_" }) -join [Environment]::NewLine)
        }
    }
}
finally {
    $env:Y4NGZ_ARTIFACTS_ROOT = $savedArtifactsRoot
    $env:STUB_DIR = $null
}
# The chain's cases stub the uploader; the real one runs through its own offline selftest.
$selftest = Join-Path $repoRoot '.agents/scripts/thunderstore-upload.selftest.ps1'
$ErrorActionPreference = 'Continue'
$selftestLines = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $selftest 2>&1 | ForEach-Object { "$_" })
$selftestExit = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
$selftestLast = @($selftestLines | Where-Object { $_.Trim() })[-1]
if ($selftestExit -eq 0 -and $selftestLast -match '^thunderstore-upload selftest: \d+ passed, 0 failed$') {
    Write-Output 'PASS: the uploader selftest passes'
}
else {
    $failed++
    Write-Output "FAIL: the uploader selftest (exit $selftestExit, last line: $selftestLast)"
    Write-Output (($selftestLines | Select-Object -Last 30 | ForEach-Object { "    | $_" }) -join [Environment]::NewLine)
}

if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
Write-Output "Thunderstore publish checks: $($cases.Count + 1 - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
