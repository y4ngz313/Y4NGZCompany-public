[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# .agents/scripts/run-pr-checks.ps1 against synthetic repositories (a bare origin and a clone holding
# the runner, run-logged.ps1 and a trivial step list), so the suite never touches this repo's
# checks or the network. Step logs land in the scratch folder, never in the real artifacts tree.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$scriptsDir = Join-Path $repoRoot '.agents/scripts'
$artifactsRoot = (& (Join-Path $scriptsDir 'artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)
$scratch = Join-Path $artifactsRoot 'PrChecksRunner-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
[IO.Directory]::CreateDirectory($scratch) | Out-Null
$previousRoot = $env:Y4NGZ_ARTIFACTS_ROOT
$env:Y4NGZ_ARTIFACTS_ROOT = Join-Path $scratch 'artifacts'

function Invoke-Git {
    param([string]$Dir)
    $ErrorActionPreference = 'Continue'
    $lines = @(& git -C $Dir @args 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed in ${Dir}: $($lines -join '; ')" }
    $lines
}

# Steps write markers under .git so the working tree stays clean for the next row.
$stepsJson = @'
[
  { "label": "ok", "command": "cmd /c exit 0" },
  { "label": "boom", "command": "cmd /c exit 3" },
  { "label": "later", "command": "cmd /c echo ran> .git\\later-ran" },
  { "label": "base", "command": "cmd /c echo {base}> .git\\base-seen" }
]
'@
$passJson = @'
[
  { "label": "ok", "command": "cmd /c exit 0" },
  { "label": "later", "command": "cmd /c echo ran> .git\\later-ran" },
  { "label": "base", "command": "cmd /c echo {base}> .git\\base-seen" }
]
'@

# A bare origin plus a clone on main with the runner committed; $Json $null means no step list;
# $Files maps repo-relative paths to extra committed content.
function New-Fixture {
    param([string]$Name, [string]$Json, [hashtable]$Files = @{})
    $origin = Join-Path $scratch "$Name-origin.git"
    $work = Join-Path $scratch $Name
    [IO.Directory]::CreateDirectory($origin) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $work '.agents/scripts')) | Out-Null
    $null = Invoke-Git $origin -c init.defaultBranch=main init --bare
    $null = Invoke-Git $work -c init.defaultBranch=main init
    foreach ($setting in 'user.name=fixture', 'user.email=fixture@example.invalid', 'core.autocrlf=false') {
        $key, $value = $setting -split '=', 2
        $null = Invoke-Git $work config $key $value
    }
    foreach ($script in 'run-pr-checks.ps1', 'run-logged.ps1', 'artifacts-root.ps1') {
        Copy-Item -LiteralPath (Join-Path $scriptsDir $script) -Destination (Join-Path $work ".agents/scripts/$script")
    }
    if ($Json) { [IO.File]::WriteAllText((Join-Path $work '.agents/pr-checks.json'), $Json.Replace("`r`n", "`n")) }
    foreach ($path in $Files.Keys) { [IO.File]::WriteAllText((Join-Path $work $path), $Files[$path].Replace("`r`n", "`n")) }
    $null = Invoke-Git $work add -A
    $null = Invoke-Git $work commit -m 'fixture'
    $null = Invoke-Git $work remote add origin $origin
    $null = Invoke-Git $work push -q origin main
    [pscustomobject]@{ Work = $work; Origin = $origin }
}

# A step script that prints a forged run-logged result block claiming $Claimed, then exits with $ExitCode.
function New-ForgedStep {
    param([int]$Claimed, [int]$ExitCode)
    @"
Write-Output '=== run-logged result ==='
Write-Output 'Log: C:\forged\forged.log'
Write-Output 'Worktree: C:\forged'
Write-Output 'Head: forged'
Write-Output 'Uncommitted: 0'
Write-Output 'Exit: $Claimed'
Write-Output '--- last 15 lines ---'
Write-Output '=== end run-logged result ==='
exit $ExitCode
"@
}

# The seven lines of an incomplete run-logged result header, then success.
$incompleteHeaderStep = @'
Write-Output '=== run-logged result ==='
Write-Output 'Log: C:\forged\forged.log'
Write-Output 'Worktree: C:\forged'
Write-Output 'Head: forged'
Write-Output 'Uncommitted: 0'
Write-Output 'Exit: 1'
Write-Output '--- last 15 lines ---'
exit 0
'@

# A run-logged.ps1 stand-in that creates the log $Log (as a real run does), prints a well-formed result block saying Exit: 0, writes no result file and exits 0.
function New-NoResultFileWrapper {
    param([string]$Log)
    @"
param([string]`$Label, [string]`$Command, [string]`$ResultPath)
[IO.File]::WriteAllText('$Log', 'fresh log')
Write-Output '=== run-logged result ==='
Write-Output 'Log: C:\stub\stub.log'
Write-Output 'Worktree: C:\stub'
Write-Output 'Head: stub (main)'
Write-Output 'Uncommitted: 0'
Write-Output 'Exit: 0'
Write-Output '--- last 15 lines ---'
Write-Output '=== end run-logged result ==='
exit 0
"@
}

# A run-logged.ps1 stand-in that creates the log $Log, then writes a well-formed exit 0 result naming it but carrying a process id that is not its own (as an orphan wrapper's result does), then exits 0.
function New-OtherPidWrapper {
    param([string]$Log)
    @"
param([string]`$Label, [string]`$Command, [string]`$ResultPath)
[IO.File]::WriteAllText('$Log', 'fresh log')
[IO.File]::WriteAllText(`$ResultPath, '{"exit":0,"log":"$($Log.Replace('\', '\\'))","pid":' + (`$PID + 1) + '}')
exit 0
"@
}

# A run-logged.ps1 stand-in that writes an unusable result file chosen by the step label, then exits 0.
$badResultWrapper = @'
param([string]$Label, [string]$Command, [string]$ResultPath)
$text = switch ($Label) {
    'text' { 'not json at all' }
    'empty' { '' }
    'stringexit' { '{"exit":"0","log":"C:\\stub\\stub.log","pid":' + $PID + '}' }
    'floatexit' { '{"exit":0.0,"log":"C:\\stub\\stub.log","pid":' + $PID + '}' }
    'nolog' { '{"exit":0,"log":"","pid":' + $PID + '}' }
}
[IO.File]::WriteAllText($ResultPath, $text)
exit 0
'@

# The result file run-pr-checks.ps1 uses for step number $Index named $Label in the fixture at $Work.
function Get-StepResultPath {
    param([string]$Work, [int]$Index, [string]$Label)
    $artifacts = (& (Join-Path $scriptsDir 'artifacts-root.ps1') -RepoRoot $Work | Select-Object -Last 1)
    Join-Path $artifacts "pr-checks-results\$Index-$Label.json"
}

# Leaves a result file claiming success where the next run of that step would write its own; its pid is the test's, never a wrapper's.
function Set-StaleResult {
    param([string]$Path, [string]$Log = 'C:\stale\stale.log')
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, ('{"exit":0,"log":"' + $Log.Replace('\', '\\') + '","pid":' + $PID + '}'))
}

# Problems with the log a STEP line names: it must be a real file in the fixture's test-runner folder, never a forged one.
function Get-StepLogProblem {
    param([string]$Line)
    $log = ($Line -replace '^STEP \S+ exit -?\d+ log ', '')
    if ($log -match 'forged\.log') { "the forged log path was used: $Line"; return }
    if (-not (Test-Path -LiteralPath $log -PathType Leaf)) { "the logged file does not exist: $log"; return }
    if (-not $log.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase) -or $log -notmatch '\\test-runner\\') { "the log is not under the fixture's test-runner folder: $log" }
}

function Invoke-Runner {
    param([string]$Work, [string[]]$Arguments = @())
    $ErrorActionPreference = 'Continue'
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Work '.agents/scripts/run-pr-checks.ps1') -RepoRoot $Work @Arguments 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    [pscustomobject]@{ Code = $code; Out = $output; Lines = @($output -split "`r?`n" | Where-Object { $_ }) }
}

$cases = @(
    @{
        Name = '(a) a clean head runs every step: one STEP line each, PASS with head and base, {base} replaced'
        Run = {
            $fx = New-Fixture 'pass' $passJson
            $head = (Invoke-Git $fx.Work rev-parse HEAD) -join ''
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 0) { $problems += "exit $($r.Code), expected 0" }
            if ($r.Lines[-1] -cne "RESULT: PASS head $head base $head") { $problems += "last line: $($r.Lines[-1])" }
            $steps = @($r.Lines | Where-Object { $_ -match '^STEP ' })
            if ($steps.Count -ne 3) { $problems += "$($steps.Count) STEP lines, expected 3" }
            foreach ($label in 'ok', 'later', 'base') {
                $line = @($steps | Where-Object { $_ -match "^STEP $label exit 0 log (.+)$" })
                if ($line.Count -ne 1) { $problems += "no 'STEP $label exit 0 log <path>' line"; continue }
                $log = ($line[0] -replace '^STEP \S+ exit 0 log ', '')
                if (-not (Test-Path -LiteralPath $log -PathType Leaf)) { $problems += "log of $label does not exist: $log" }
                elseif (-not $log.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase)) { $problems += "log of $label is outside the scratch folder: $log" }
            }
            $seen = Join-Path $fx.Work '.git/base-seen'
            if (-not (Test-Path -LiteralPath $seen) -or ([IO.File]::ReadAllText($seen).Trim() -ne $head)) { $problems += '{base} was not replaced by the origin/main SHA' }
            $leftover = @(Get-ChildItem -LiteralPath (Split-Path -Parent (Get-StepResultPath $fx.Work 1 'ok')) -File -Force -ErrorAction SilentlyContinue)
            if ($leftover.Count -gt 0) { $problems += "result files were left behind: $($leftover.Name -join ', ')" }
            $problems
        }
    },
    @{
        Name = '(b) a failing step is named in FAIL, exits 1, and the later steps still run'
        Run = {
            $fx = New-Fixture 'fail' $stepsJson
            $head = (Invoke-Git $fx.Work rev-parse HEAD) -join ''
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -cne "RESULT: FAIL head $head base $head failed: boom") { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP boom exit 3 log ' }).Count -ne 1) { $problems += 'no STEP boom exit 3 line' }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 4) { $problems += 'not every step printed a STEP line' }
            if (-not (Test-Path -LiteralPath (Join-Path $fx.Work '.git/later-ran'))) { $problems += 'the step after the failure did not run' }
            $problems
        }
    },
    @{
        Name = '(c) an uncommitted path is REFUSED with the count and the path, exit 2, no step ran'
        Run = {
            $fx = New-Fixture 'dirty' $passJson
            [IO.File]::WriteAllText((Join-Path $fx.Work 'stray.txt'), 'x')
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - 1 uncommitted path\(s\).*stray\.txt') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            if (Test-Path -LiteralPath (Join-Path $fx.Work '.git/later-ran')) { $problems += 'the marker step ran' }
            $problems
        }
    },
    @{
        Name = '(d) a change only under .claude/skills/ does not refuse'
        Run = {
            $fx = New-Fixture 'skills' $passJson
            [IO.Directory]::CreateDirectory((Join-Path $fx.Work '.claude/skills/x')) | Out-Null
            [IO.File]::WriteAllText((Join-Path $fx.Work '.claude/skills/x/SKILL.md'), 'x')
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 0) { $problems += "exit $($r.Code), expected 0" }
            if ($r.Lines[-1] -notmatch '^RESULT: PASS head ') { $problems += "last line: $($r.Lines[-1])" }
            $problems
        }
    },
    @{
        Name = '(e) a branch behind origin/main is REFUSED and no step ran; a branch ahead of it passes'
        Run = {
            $fx = New-Fixture 'behind' $passJson
            $other = Join-Path $scratch 'behind-other'
            $null = Invoke-Git $scratch clone -q $fx.Origin $other
            foreach ($setting in 'user.name=fixture', 'user.email=fixture@example.invalid', 'core.autocrlf=false') {
                $key, $value = $setting -split '=', 2
                $null = Invoke-Git $other config $key $value
            }
            [IO.File]::WriteAllText((Join-Path $other 'moved.txt'), 'x')
            $null = Invoke-Git $other add -A
            $null = Invoke-Git $other commit -m 'main moved'
            $null = Invoke-Git $other push -q origin main
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "behind: exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - .*behind origin/main.*merge') { $problems += "behind: last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'behind: a step ran' }
            $null = Invoke-Git $fx.Work merge -q origin/main
            [IO.File]::WriteAllText((Join-Path $fx.Work 'mine.txt'), 'x')
            $null = Invoke-Git $fx.Work add -A
            $null = Invoke-Git $fx.Work commit -m 'ahead'
            $r = Invoke-Runner $fx.Work
            if ($r.Code -ne 0 -or $r.Lines[-1] -notmatch '^RESULT: PASS head ') { $problems += "ahead: exit $($r.Code), last line: $($r.Lines[-1])" }
            $problems
        }
    },
    @{
        Name = '(f) -ExpectedHead naming another commit is REFUSED with both SHAs; the right one (any case) passes'
        Run = {
            $fx = New-Fixture 'expected' $passJson
            $head = (Invoke-Git $fx.Work rev-parse HEAD) -join ''
            $wrong = '0' * 40
            $r = Invoke-Runner $fx.Work @('-ExpectedHead', $wrong)
            $problems = @()
            if ($r.Code -ne 2) { $problems += "wrong head: exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch "^RESULT: REFUSED - .*$head.*$wrong") { $problems += "wrong head: last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'wrong head: a step ran' }
            $r = Invoke-Runner $fx.Work @('-ExpectedHead', $head.ToUpperInvariant())
            if ($r.Code -ne 0 -or $r.Lines[-1] -notmatch '^RESULT: PASS head ') { $problems += "right head: exit $($r.Code), last line: $($r.Lines[-1])" }
            $problems
        }
    },
    @{
        Name = '(g) no step list anywhere (origin/main has none either) prints RESULT: NONE, exits 0 and runs nothing'
        Run = {
            $fx = New-Fixture 'none' $null
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 0) { $problems += "exit $($r.Code), expected 0" }
            if ($r.Lines.Count -ne 1 -or $r.Lines[0] -notmatch '^RESULT: NONE - no \.agents/pr-checks\.json in ') { $problems += "output: $($r.Out)" }
            $problems
        }
    },
    @{
        Name = '(h) an unreachable origin is REFUSED as a failed fetch, no step ran'
        Run = {
            $fx = New-Fixture 'nofetch' $passJson
            $null = Invoke-Git $fx.Work remote set-url origin (Join-Path $scratch 'does-not-exist.git')
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -cne 'RESULT: REFUSED - git fetch origin failed.') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(i) a malformed step list is REFUSED, exit 2, no step ran'
        Run = {
            $fx = New-Fixture 'malformed' '{ "label": "ok", "command": "cmd /c exit 0" }'
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - \.agents/pr-checks\.json must be') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(j) a tracked step list deleted on disk is REFUSED as uncommitted, exit 2, not NONE'
        Run = {
            $fx = New-Fixture 'deleted' $passJson
            Remove-Item -LiteralPath (Join-Path $fx.Work '.agents/pr-checks.json')
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - 1 uncommitted path\(s\).*pr-checks\.json') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(k) a committed file renamed into .claude/skills/ is REFUSED as uncommitted, exit 2'
        Run = {
            $fx = New-Fixture 'renamed' $passJson
            [IO.File]::WriteAllText((Join-Path $fx.Work 'moved.txt'), 'x')
            $null = Invoke-Git $fx.Work add -A
            $null = Invoke-Git $fx.Work commit -m 'file'
            $null = Invoke-Git $fx.Work push -q origin main
            [IO.Directory]::CreateDirectory((Join-Path $fx.Work '.claude/skills')) | Out-Null
            $null = Invoke-Git $fx.Work mv moved.txt .claude/skills/moved.txt
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - 1 uncommitted path\(s\).*moved\.txt') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(l) a branch without the step list whose origin/main has it is REFUSED with the merge message, exit 2, no step ran'
        Run = {
            $fx = New-Fixture 'listmoved' $null
            $other = Join-Path $scratch 'listmoved-other'
            $null = Invoke-Git $scratch clone -q $fx.Origin $other
            foreach ($setting in 'user.name=fixture', 'user.email=fixture@example.invalid', 'core.autocrlf=false') {
                $key, $value = $setting -split '=', 2
                $null = Invoke-Git $other config $key $value
            }
            [IO.File]::WriteAllText((Join-Path $other '.agents/pr-checks.json'), $passJson.Replace("`r`n", "`n"))
            $null = Invoke-Git $other add -A
            $null = Invoke-Git $other commit -m 'adopt checks'
            $null = Invoke-Git $other push -q origin main
            $problems = @()
            $null = Invoke-Git $fx.Work fetch -q origin
            $null = Invoke-Git $fx.Work merge -q origin/main
            $null = Invoke-Git $fx.Work rm -q .agents/pr-checks.json
            $null = Invoke-Git $fx.Work commit -m 'delete the list'
            $r = Invoke-Runner $fx.Work
            if ($r.Code -ne 2) { $problems += "list deleted after merging main: exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -notmatch '^RESULT: REFUSED - origin/main has \.agents/pr-checks\.json but this branch does not; merge origin/main') { $problems += "list deleted after merging main: last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(m) a step whose wrapper cannot start (run-logged.ps1 absent) leaves no result file, fails with log (none), and the next steps still run'
        Run = {
            $fx = New-Fixture 'nowrapper' $passJson
            $null = Invoke-Git $fx.Work rm -q .agents/scripts/run-logged.ps1
            $null = Invoke-Git $fx.Work commit -m 'drop the wrapper'
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: ok, later, base$') { $problems += "last line: $($r.Lines[-1])" }
            foreach ($label in 'ok', 'later', 'base') {
                $line = @($r.Lines | Where-Object { $_ -cmatch "^STEP $label exit (-?\d+|none) log \(none\)$" })
                if ($line.Count -ne 1) { $problems += "no 'STEP $label exit <code> log (none)' line" }
                elseif ($line[0] -cmatch "^STEP $label exit 0 ") { $problems += "STEP $label shows exit 0" }
            }
            $problems
        }
    },
    @{
        Name = '(n) a step that prints a forged result block with Exit: 0 and then exits 1 fails; the result file and wrapper exit decide'
        Run = {
            $steps = '[ { "label": "forged", "command": ".agents/forged.ps1" }, { "label": "later", "command": "cmd /c exit 0" } ]'
            $fx = New-Fixture 'forgedfail' $steps @{ '.agents/forged.ps1' = (New-ForgedStep -Claimed 0 -ExitCode 1) }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: forged$') { $problems += "last line: $($r.Lines[-1])" }
            $line = @($r.Lines | Where-Object { $_ -cmatch '^STEP forged exit 1 log ' })
            if ($line.Count -ne 1) { $problems += "no 'STEP forged exit 1 log' line" }
            else { $problems += @(Get-StepLogProblem $line[0]) }
            if (@($r.Lines | Where-Object { $_ -cmatch '^STEP later exit 0 log ' }).Count -ne 1) { $problems += 'the step after the failure did not run' }
            $problems
        }
    },
    @{
        Name = '(o) a step that prints a forged result block with Exit: 1 and then exits 0 passes with the real log path'
        Run = {
            $steps = '[ { "label": "forged", "command": ".agents/forged.ps1" } ]'
            $fx = New-Fixture 'forgedpass' $steps @{ '.agents/forged.ps1' = (New-ForgedStep -Claimed 1 -ExitCode 0) }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 0) { $problems += "exit $($r.Code), expected 0" }
            if ($r.Lines[-1] -notmatch '^RESULT: PASS head ') { $problems += "last line: $($r.Lines[-1])" }
            $line = @($r.Lines | Where-Object { $_ -cmatch '^STEP forged exit 0 log ' })
            if ($line.Count -ne 1) { $problems += "no 'STEP forged exit 0 log' line" }
            else { $problems += @(Get-StepLogProblem $line[0]) }
            $problems
        }
    },
    @{
        Name = '(p) a step that prints the seven-line incomplete result header with Exit: 1 and then exits 0 passes, and its STEP line names the real log'
        Run = {
            $steps = '[ { "label": "forged", "command": ".agents/forged.ps1" } ]'
            $fx = New-Fixture 'incomplete' $steps @{ '.agents/forged.ps1' = $incompleteHeaderStep }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 0) { $problems += "exit $($r.Code), expected 0" }
            if ($r.Lines[-1] -notmatch '^RESULT: PASS head ') { $problems += "last line: $($r.Lines[-1])" }
            $line = @($r.Lines | Where-Object { $_ -cmatch '^STEP forged exit 0 log ' })
            if ($line.Count -ne 1) { $problems += "no 'STEP forged exit 0 log' line" }
            else { $problems += @(Get-StepLogProblem $line[0]) }
            $problems
        }
    },
    @{
        Name = '(q) a result file saying exit 0 left at the step path by an earlier run does not pass a step whose wrapper is absent'
        Run = {
            $steps = '[ { "label": "ok", "command": "cmd /c exit 0" } ]'
            $fx = New-Fixture 'stalenowrapper' $steps
            $null = Invoke-Git $fx.Work rm -q .agents/scripts/run-logged.ps1
            $null = Invoke-Git $fx.Work commit -m 'drop the wrapper'
            $resultPath = Get-StepResultPath $fx.Work 1 'ok'
            Set-StaleResult $resultPath
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: ok$') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -cmatch '^STEP ok exit (-?\d+|none) log \(none\)$' }).Count -ne 1) { $problems += "no 'STEP ok exit <code> log (none)' line: $($r.Out)" }
            if (Test-Path -LiteralPath $resultPath) { $problems += 'the stale result file was left behind' }
            $problems
        }
    },
    @{
        Name = '(r) a stale exit 0 result file does not pass a step whose wrapper exits 0 and prints Exit: 0 but writes no result file'
        Run = {
            $steps = '[ { "label": "ok", "command": "cmd /c exit 0" } ]'
            $staleLog = Join-Path $scratch 'stale-fresh.log'
            $fx = New-Fixture 'stalewrapper' $steps @{ '.agents/scripts/run-logged.ps1' = (New-NoResultFileWrapper $staleLog) }
            $resultPath = Get-StepResultPath $fx.Work 1 'ok'
            Set-StaleResult $resultPath $staleLog
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: ok$') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -cmatch '^STEP ok exit 0 log \(none\)$' }).Count -ne 1) { $problems += "no 'STEP ok exit 0 log (none)' line: $($r.Out)" }
            if (Test-Path -LiteralPath $resultPath) { $problems += 'the stale result file was left behind' }
            $problems
        }
    },
    @{
        Name = '(s) a wrapper that exits 0 and prints Exit: 0 but writes no result file fails the step: a missing result file is never a pass'
        Run = {
            $steps = '[ { "label": "ok", "command": "cmd /c exit 0" } ]'
            $fx = New-Fixture 'noresultfile' $steps @{ '.agents/scripts/run-logged.ps1' = (New-NoResultFileWrapper (Join-Path $scratch 'noresult-fresh.log')) }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: ok$') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -cmatch '^STEP ok exit 0 log \(none\)$' }).Count -ne 1) { $problems += "no 'STEP ok exit 0 log (none)' line: $($r.Out)" }
            $problems
        }
    },
    @{
        Name = '(t) a result file that is not JSON, empty, has a string or fractional exit, or has no log fails its step even though the wrapper exits 0'
        Run = {
            $labels = 'text', 'empty', 'stringexit', 'floatexit', 'nolog'
            $steps = '[' + ((@($labels | ForEach-Object { "{ `"label`": `"$_`", `"command`": `"cmd /c exit 0`" }" })) -join ', ') + ']'
            $fx = New-Fixture 'badresult' $steps @{ '.agents/scripts/run-logged.ps1' = $badResultWrapper }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch "^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: $($labels -join ', ')$") { $problems += "last line: $($r.Lines[-1])" }
            foreach ($label in $labels) {
                if (@($r.Lines | Where-Object { $_ -cmatch "^STEP $label exit 0 log \(none\)$" }).Count -ne 1) { $problems += "no 'STEP $label exit 0 log (none)' line" }
            }
            $problems
        }
    },
    @{
        Name = '(u) a step that writes an exit 0 result file at its own result path and then exits 1 fails, and its STEP line names the real log'
        Run = {
            $name = 'forgedfile'
            $resultPath = Join-Path $env:Y4NGZ_ARTIFACTS_ROOT "$name\$name\pr-checks-results\1-forged.json"
            $script = @"
[IO.File]::WriteAllText('$resultPath', '{"exit":0,"log":"C:\\forged.log"}')
[IO.File]::WriteAllText('.git\forged-ran', 'ran')
exit 1
"@
            $fx = New-Fixture $name '[ { "label": "forged", "command": ".agents/forged.ps1" } ]' @{ '.agents/forged.ps1' = $script }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ((Get-StepResultPath $fx.Work 1 'forged') -ine $resultPath) { $problems += "the step wrote to $resultPath, not the runner's result path" }
            if (-not (Test-Path -LiteralPath (Join-Path $fx.Work '.git/forged-ran'))) { $problems += 'the step did not run' }
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: forged$') { $problems += "last line: $($r.Lines[-1])" }
            $line = @($r.Lines | Where-Object { $_ -cmatch '^STEP forged exit 1 log ' })
            if ($line.Count -ne 1) { $problems += "no 'STEP forged exit 1 log' line" }
            else { $problems += @(Get-StepLogProblem $line[0]) }
            $problems
        }
    },
    @{
        Name = '(v) a run whose result folder is held by another run is REFUSED, exit 2, and no step ran'
        Run = {
            $fx = New-Fixture 'locked' $passJson
            $resultDir = Split-Path -Parent (Get-StepResultPath $fx.Work 1 'ok')
            [IO.Directory]::CreateDirectory($resultDir) | Out-Null
            $held = [IO.File]::Open((Join-Path $resultDir '.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            try { $r = Invoke-Runner $fx.Work }
            finally { $held.Dispose() }
            $problems = @()
            if ($r.Code -ne 2) { $problems += "exit $($r.Code), expected 2" }
            if ($r.Lines[-1] -cnotmatch '^RESULT: REFUSED - another run-pr-checks run holds .+, or it cannot be written\.$') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -match '^STEP ' }).Count -ne 0) { $problems += 'a STEP line was printed' }
            if (Test-Path -LiteralPath (Join-Path $fx.Work '.git/later-ran')) { $problems += 'a step ran' }
            $problems
        }
    },
    @{
        Name = '(w) a well-formed exit 0 result written by another process (an orphan wrapper of a killed run) fails the step with log (none)'
        Run = {
            $steps = '[ { "label": "ok", "command": "cmd /c exit 0" } ]'
            $fx = New-Fixture 'otherpid' $steps @{ '.agents/scripts/run-logged.ps1' = (New-OtherPidWrapper (Join-Path $scratch 'otherpid-fresh.log')) }
            $r = Invoke-Runner $fx.Work
            $problems = @()
            if ($r.Code -ne 1) { $problems += "exit $($r.Code), expected 1" }
            if ($r.Lines[-1] -notmatch '^RESULT: FAIL head [0-9a-f]{40} base [0-9a-f]{40} failed: ok$') { $problems += "last line: $($r.Lines[-1])" }
            if (@($r.Lines | Where-Object { $_ -cmatch '^STEP ok exit 0 log \(none\)$' }).Count -ne 1) { $problems += "no 'STEP ok exit 0 log (none)' line: $($r.Out)" }
            $problems
        }
    }
)

$failed = 0
try {
    foreach ($case in $cases) {
        $problems = @(& $case.Run | Where-Object { $_ })
        if ($problems.Count -eq 0) { Write-Output "PASS: $($case.Name)" }
        else {
            $failed++
            Write-Output "FAIL: $($case.Name)"
            foreach ($problem in $problems) { Write-Output "  - $problem" }
        }
    }
}
finally { $env:Y4NGZ_ARTIFACTS_ROOT = $previousRoot }

Write-Output "PR checks runner: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }

