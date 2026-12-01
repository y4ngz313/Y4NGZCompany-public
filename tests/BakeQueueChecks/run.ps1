[CmdletBinding()]
param()
# Pure PowerShell suite for #1842 D8 (bake lock and bake queue). Run it with
# tests/run-regressions.ps1 -Suite BakeQueueChecks -Configuration Debug, or
# powershell -NoProfile -ExecutionPolicy Bypass -File tests/BakeQueueChecks/run.ps1.
# Needs git; the R rows need Python 3 (py -3 or python) and the H rows bun (omp gate) or node (Claude
# gate); each SKIPs without its runtime. Every file lives under
# <this checkout's artifacts folder>\scratch\bakequeue-tests\<run>: every queue call passes -QueuePath and
# a fake gh, every lock and restore uses a scratch project, so the real queue (artifacts\_bakes) and the
# real isolated and Bundy copies are never read or written.
#   L rows  .agents/scripts/unity-bake-lock.ps1 in this process, a competing holder in a hidden powershell.
#   Q rows  .agents/scripts/bake-queue.ps1 as its own process, against scratch git repos with worktrees.
#   R rows  .claude/skills/unity-snapshot-bundle-rebuild/scripts/restore_isolated.py lock rule.
#   H rows  the bake lock gate of .omp/hooks/pre/git-gates.ts (bun driver) and .claude/hooks/enforce-git-gates.js
#           (node) on a scratch copy added through Y4NGZ_BAKE_LOCK_EXTRA_PROJECTS.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$scripts = Join-Path $repoRoot '.agents/scripts'
$bakeLock = Join-Path $scripts 'unity-bake-lock.ps1'
$queueScript = Join-Path $scripts 'bake-queue.ps1'
$restoreScripts = Join-Path $repoRoot '.claude/skills/unity-snapshot-bundle-rebuild/scripts'
# The L rows call Enter-BakeLock in this process, as a bake script does.
. $bakeLock
$own = [IO.Path]::GetFullPath(([string](& (Join-Path $scripts 'artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)).Trim()).TrimEnd('\')
$testsRoot = Join-Path $own 'scratch\bakequeue-tests'
$fixture = Join-Path $testsRoot ([guid]::NewGuid().ToString('N').Substring(0, 8))
$utf8 = [Text.UTF8Encoding]::new($false)
$passed = 0
$failures = [Collections.Generic.List[string]]::new()
$deadProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
$savedEnv = @{}
foreach ($name in @('Y4NGZ_BAKE_QUEUE', 'Y4NGZ_BAKE_GH', 'BAKE_TEST_GH_JSON', 'Y4NGZ_BAKE_LOCK_EXTRA_PROJECTS', 'Y4NGZ_FREE_BYTES', 'CLAUDE_PROJECT_DIR')) { $savedEnv[$name] = [Environment]::GetEnvironmentVariable($name) }

function Write-Fixture {
    param([string]$Path, [string]$Content = 'fixture')
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, $Content, $utf8)
}
function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}
# Rows are independent: each reports its own failure and the suite fails once at the end.
function Invoke-Row {
    param([string]$Name, [scriptblock]$Body)
    try {
        # A row that cannot run on this machine returns one 'SKIP: <reason>' string.
        $result = @(& $Body)
        if ($result.Count -eq 1 -and $result[0] -is [string] -and $result[0] -like 'SKIP:*') { Write-Output "$($result[0]) ($Name)"; return }
        $script:passed++
        Write-Output "PASS: $Name"
    }
    catch {
        $script:failures.Add($Name)
        Write-Output "FAIL: $Name -- $($_.Exception.Message)"
    }
}
function Get-GitLine {
    param([string]$Dir, [string[]]$GitArgs)
    $ErrorActionPreference = 'Continue'
    $out = @(& git -C $Dir @GitArgs 2>$null)
    if ($LASTEXITCODE -eq 0 -and $out.Count -gt 0) { return "$($out[0])".Trim() }
    return ''
}
function Invoke-FixtureGit {
    param([string]$Dir, [string[]]$GitArgs)
    $ErrorActionPreference = 'Continue'
    $all = @(& git -C $Dir -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false -c core.safecrlf=false @GitArgs 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Fixture git $($GitArgs -join ' ') failed in ${Dir}: $($all -join ' ')" }
    @($all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { [string]$_ })
}
function Start-BakeHolder {
    # Another process takes the bake lock on $Project with bundle held.bundle, signals a marker file and
    # sleeps; the caller kills it in finally. Returns once the lock is held.
    param([string]$Project, [int]$Seconds)
    $marker = Join-Path $fixture ('holder-' + [guid]::NewGuid().ToString('N') + '.ready')
    $q = { param($s) "'" + $s.Replace("'", "''") + "'" }
    $command = @"
`$ErrorActionPreference = 'Stop'
. $(& $q $bakeLock)
Enter-BakeLock -Project $(& $q $Project) -Bundle 'held.bundle' -TimeoutMinutes 0
[IO.File]::WriteAllText($(& $q $marker), 'ready')
Start-Sleep -Seconds $Seconds
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $holder = Start-Process -FilePath powershell -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-EncodedCommand', $encoded) -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while (-not (Test-Path -LiteralPath $marker)) {
        if ($holder.HasExited) { throw "The bake lock holder exited $($holder.ExitCode) before taking $Project." }
        if ([DateTime]::UtcNow -gt $deadline) { Stop-BakeHolder $holder; throw "The bake lock holder did not take $Project within 20 s." }
        Start-Sleep -Milliseconds 100
    }
    return $holder
}
function Stop-BakeHolder {
    param($Holder)
    if ($Holder -and -not $Holder.HasExited) { $Holder.Kill(); $Holder.WaitForExit(10000) | Out-Null }
}
function Get-DeadPid {
    # A pid that belonged to a process which has exited; the kept handle stops Windows reusing it.
    $gone = Start-Process -FilePath cmd -ArgumentList @('/c', 'exit') -WindowStyle Hidden -PassThru
    $gone.WaitForExit()
    Assert-True (-not (Get-Process -Id $gone.Id -ErrorAction SilentlyContinue)) "PID $($gone.Id) is still running."
    $script:deadProcesses.Add($gone)
    return $gone.Id
}
function Invoke-EnterBake {
    # Enter-BakeLock in this process; returns its Write-Host lines, the error message and the seconds taken.
    param([string]$Project, [double]$TimeoutMinutes, [double]$PollSeconds = 30, [string]$Bundle = '')
    $lines = [Collections.Generic.List[string]]::new()
    $message = $null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try { Enter-BakeLock -Project $Project -Bundle $Bundle -TimeoutMinutes $TimeoutMinutes -PollSeconds $PollSeconds 6>&1 | ForEach-Object { $lines.Add("$_") } }
    catch { $message = $_.Exception.Message }
    return [pscustomobject]@{ Lines = $lines.ToArray(); Text = ($lines -join "`n"); Error = $message; Seconds = $watch.Elapsed.TotalSeconds }
}
function New-QueueRepo {
    # A git repo (main: pipe/a.cs, pipe/b.cs, pipe/c.cs) with worktrees wtA, wtB, wtC on featA, featB,
    # featC; featA changes a.cs and featB changes b.cs. Returns the paths.
    param([string]$Dir)
    $repo = Join-Path $Dir 'repo'
    [IO.Directory]::CreateDirectory($Dir) | Out-Null
    Invoke-FixtureGit $Dir @('init', '--quiet', '-b', 'main', $repo) | Out-Null
    foreach ($name in @('a', 'b', 'c')) { Write-Fixture (Join-Path $repo "pipe\$name.cs") "class $($name.ToUpperInvariant()) {}`r`n" }
    Invoke-FixtureGit $repo @('add', '-A') | Out-Null
    Invoke-FixtureGit $repo @('commit', '--quiet', '-m', 'base') | Out-Null
    $paths = [ordered]@{ Repo = $repo }
    foreach ($name in @('A', 'B', 'C')) {
        $wt = Join-Path $Dir "wt$name"
        Invoke-FixtureGit $repo @('worktree', 'add', '--quiet', '-b', "feat$name", $wt) | Out-Null
        $paths["wt$name"] = $wt
    }
    Write-Fixture (Join-Path $paths.wtA 'pipe\a.cs') "class A { int x; }`r`n"
    Invoke-FixtureGit $paths.wtA @('commit', '--quiet', '-am', 'A') | Out-Null
    Write-Fixture (Join-Path $paths.wtB 'pipe\b.cs') "class B { int y; }`r`n"
    Invoke-FixtureGit $paths.wtB @('commit', '--quiet', '-am', 'B') | Out-Null
    return [pscustomobject]$paths
}
function Invoke-Queue {
    # bake-queue.ps1 as its own process from $Dir, as a session runs it from bash; -QueuePath always,
    # the fake gh as -GhCommand unless -GhFromEnvironment.
    param([string]$Dir, [string]$Queue, [string[]]$Arguments, [switch]$GhFromEnvironment)
    $ErrorActionPreference = 'Continue'
    $callArgs = @($Arguments) + @('-QueuePath', $Queue)
    if (-not $GhFromEnvironment) { $callArgs += @('-GhCommand', $fakeGh) }
    Push-Location -LiteralPath $Dir
    try { $all = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $queueScript @callArgs 2>&1) }
    finally { Pop-Location }
    $code = $LASTEXITCODE
    $out = @($all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" } | Where-Object { $_.Trim() })
    $err = (@($all | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" }) -join "`n")
    return [pscustomobject]@{ Code = $code; Out = $out; Err = $err; Text = (($out + @($err)) -join "`n") }
}
function Read-QueueEntries {
    param([string]$Queue)
    if (-not (Test-Path -LiteralPath $Queue)) { return }
    $doc = [IO.File]::ReadAllText($Queue, [Text.Encoding]::UTF8) | ConvertFrom-Json
    foreach ($entry in @($doc.entries)) { $entry }
}
function Get-QueueEntry {
    param([string]$Queue, [string]$Id)
    $found = @(Read-QueueEntries $Queue | Where-Object { $_.id -eq $Id })
    Assert-True ($found.Count -eq 1) "The queue holds $($found.Count) entries with id $Id."
    return $found[0]
}
function Get-Field($Object, [string]$Name) {
    $property = $Object.PSObject.Properties[$Name]
    if ($property) { return $property.Value }
    return $null
}
function Set-Landings {
    # The merged pull requests the fake gh prints: @(@(branch, mergedAt, merge commit[, headRefOid[, baseRefName]]), ...);
    # headRefOid defaults to '' (no head to contain a request) and baseRefName to main.
    param([object[]]$Landings)
    $prs = @(foreach ($l in $Landings) {
            [ordered]@{
                headRefName = $l[0]
                headRefOid  = $(if ($l.Count -gt 3) { $l[3] } else { '' })
                baseRefName = $(if ($l.Count -gt 4) { $l[4] } else { 'main' })
                mergedAt    = $l[1]
                mergeCommit = [ordered]@{ oid = $l[2] }
            }
        })
    Write-Fixture $env:BAKE_TEST_GH_JSON (ConvertTo-Json -Depth 5 -InputObject $prs)
}
function Get-LandingTime {
    # A whole-second UTC time $Minutes from now: a positive offset merges after every request made so far.
    param([double]$Minutes)
    $t = [DateTime]::UtcNow.AddMinutes($Minutes)
    return [DateTime]::new($t.Year, $t.Month, $t.Day, $t.Hour, $t.Minute, $t.Second, [DateTimeKind]::Utc)
}
function Format-GhTime {
    # mergedAt as gh prints it.
    param([DateTime]$Time)
    return $Time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", [Globalization.CultureInfo]::InvariantCulture)
}
function Get-Sha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Find-Python {
    # py -3 (the launcher), else python; $null when neither runs.
    $ErrorActionPreference = 'Continue'
    foreach ($candidate in @(@('py', '-3'), @('python'))) {
        if (-not (Get-Command $candidate[0] -CommandType Application -ErrorAction SilentlyContinue)) { continue }
        $prefix = @($candidate | Select-Object -Skip 1)
        & $candidate[0] @($prefix + @('-c', 'import ctypes, json')) 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { return , @($candidate) }
    }
    return $null
}
function Invoke-Python {
    # -B: no __pycache__ beside the skill scripts in this checkout.
    param([string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    $prefix = @($python | Select-Object -Skip 1)
    $lines = @(& $python[0] @($prefix + @('-B') + $Arguments) 2>&1 | ForEach-Object { "$_" })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Text = ($lines -join "`n") }
}
function Invoke-Gate {
    # One bash tool call through a harness gate: the .ts gate through the bun driver, the .js gate through
    # node. A refusal is exit 2 with the reason on stderr. Native stderr arrives as error records (no
    # error here); their text is the raw line, where 2>file would add PowerShell's wrapped error format.
    param([string]$Gate, [string]$Command)
    $ErrorActionPreference = 'Continue'
    if ($Gate.EndsWith('.ts')) {
        $payload = @{ hook = $Gate; cwd = $repoRoot; command = $Command; sessionId = 'fixture-session' } | ConvertTo-Json -Compress
        $all = @($payload | & bun $gateDriver 2>&1)
    }
    else {
        $payload = @{ session_id = 'fixture-session'; tool_input = @{ command = $Command } } | ConvertTo-Json -Compress -Depth 4
        $all = @($payload | & node $Gate 2>&1)
    }
    $code = $LASTEXITCODE
    $text = (@($all | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" }) -join "`n")
    return [pscustomobject]@{ Code = $code; Message = $text.Trim() }
}

try {
    [IO.Directory]::CreateDirectory($fixture) | Out-Null
    # Belt and braces: a call that lost its -QueuePath or -GhCommand still stays in the fixture.
    $env:Y4NGZ_BAKE_QUEUE = Join-Path $fixture 'env-queue\queue.json'
    $fakeGh = Join-Path $fixture 'fake-gh.ps1'
    $env:Y4NGZ_BAKE_GH = $fakeGh
    $env:BAKE_TEST_GH_JSON = Join-Path $fixture 'gh-landings.json'
    Write-Fixture $fakeGh "# Fake gh: prints the merged pull requests in BAKE_TEST_GH_JSON, whatever the arguments.`r`nif (`$env:BAKE_TEST_GH_JSON -and (Test-Path -LiteralPath `$env:BAKE_TEST_GH_JSON)) { Get-Content -Raw -LiteralPath `$env:BAKE_TEST_GH_JSON } else { '[]' }`r`n"
    $expectWorktree = Split-Path -Leaf ([IO.Path]::GetFullPath((Get-GitLine $repoRoot @('rev-parse', '--show-toplevel'))))
    $expectBranch = Get-GitLine $repoRoot @('branch', '--show-current')
    $heldBy = "$expectWorktree, $(if ($expectBranch) { $expectBranch } else { '-' }), held.bundle"
    # The fake Unity project every -Request reads (ProjectVersion.txt and the tree hash).
    $project = Join-Path $fixture 'project'
    Write-Fixture (Join-Path $project 'ProjectSettings\ProjectVersion.txt') "m_EditorVersion: 2022.3.62f2`nm_EditorVersionWithRevision: 2022.3.62f2 (fixture)`n"
    Write-Fixture (Join-Path $project 'Assets\Y4NGZ\thing.prefab') 'prefab'
    Write-Fixture (Join-Path $project 'Packages\manifest.json') '{}'
    $staged = Join-Path $fixture 'staged\model.fbx'
    Write-Fixture $staged 'staged source outside the checkout'

    Invoke-Row 'L1 Enter-BakeLock takes <project>\.lock with a {pid, started, checkout, worktree, branch, bundle} record, and a second Enter-BakeLock in this process throws' {
        $p = Join-Path $fixture 'l1'
        [IO.Directory]::CreateDirectory($p) | Out-Null
        $lock = Join-Path $p '.lock'
        try {
            $r = Invoke-EnterBake $p 0 -Bundle 'l1.bundle'
            Assert-True ($null -eq $r.Error) "Enter-BakeLock failed: $($r.Error)"
            $record = Get-FixtureLockRecord $lock
            Assert-True ("$($record.pid)" -eq "$PID") "The record names PID $($record.pid), not $PID."
            Assert-True ([IO.Path]::GetFullPath("$($record.checkout)") -ieq $repoRoot.TrimEnd('\')) "The record names checkout $($record.checkout), not $repoRoot."
            Assert-True ("$($record.worktree)" -eq $expectWorktree) "The record names worktree '$($record.worktree)', not '$expectWorktree'."
            Assert-True ("$($record.branch)" -eq $expectBranch) "The record names branch '$($record.branch)', not '$expectBranch'."
            Assert-True ("$($record.bundle)" -eq 'l1.bundle') "The record names bundle '$($record.bundle)'."
            $started = [DateTime]::MinValue
            Assert-True ([DateTime]::TryParse("$($record.started)", [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind, [ref]$started) -and $started.Kind -eq [DateTimeKind]::Utc) "The record's started '$($record.started)' is no ISO-8601 UTC time."
            $deleted = $true
            try { [IO.File]::Delete($lock) } catch { $deleted = $false }
            Assert-True (-not $deleted) 'A held bake lock was deleted by name.'
            $second = Invoke-EnterBake $p (20 / 60) 1
            Assert-True ($second.Error -eq "bake lock $p is already held by this process (PID $PID); call Exit-BakeLock first") "Second Enter-BakeLock: $($second.Error) $($second.Text)"
            Assert-True ($second.Seconds -lt 5) "The second Enter-BakeLock took $($second.Seconds) s."
        }
        finally { Exit-BakeLock -Project $p }
        Assert-True (-not (Test-Path -LiteralPath $lock)) 'The .lock survived Exit-BakeLock.'
    }

    Invoke-Row 'L2 a bake lock held by another process: -TimeoutMinutes 0 refuses at once naming the holder; a short timeout waits, one line per poll, then gives up' {
        $p = Join-Path $fixture 'l2'
        [IO.Directory]::CreateDirectory($p) | Out-Null
        $holder = Start-BakeHolder $p 120
        try {
            $r = Invoke-EnterBake $p 0
            Assert-True ($null -ne $r.Error) "A held bake lock was taken: $($r.Text)"
            Assert-True ($r.Error -like "bake lock $p is in use by PID $($holder.Id) ($heldBy) since *; wait for it*Exit-BakeLock*") "Refusal: $($r.Error)"
            Assert-True ($r.Error -notlike '*after waiting*') "-TimeoutMinutes 0 reported a wait: $($r.Error)"
            Assert-True ($r.Seconds -lt 5 -and $r.Lines.Count -eq 0) "-TimeoutMinutes 0 took $($r.Seconds) s and printed: $($r.Text)"
            $w = Invoke-EnterBake $p (6 / 60) 1
            Assert-True ($w.Error -like "bake lock $p is in use by PID $($holder.Id) ($heldBy) since *(gave up after waiting $('{0:0.##}' -f (6 / 60)) min)") "Timeout: $($w.Error)"
            Assert-True ($w.Seconds -ge 5 -and $w.Seconds -lt 15) "The wait took $($w.Seconds) s, expected about 6."
            $waits = @($w.Lines | Where-Object { $_ -like "waiting for bake lock ${p}: held by PID $($holder.Id) ($heldBy) since *; * min left" })
            Assert-True ($waits.Count -ge 3 -and $waits.Count -eq $w.Lines.Count) "Waiting lines: $($w.Text)"
            Assert-True ($holder.HasExited -eq $false -and (Test-Path -LiteralPath (Join-Path $p '.lock'))) 'The holder or its lock is gone.'
        }
        finally { Exit-BakeLock -Project $p; Stop-BakeHolder $holder }
    }

    Invoke-Row 'L3 an unheld .lock whose JSON record names an exited pid is stale: it is removed and the lock taken' {
        $p = Join-Path $fixture 'l3'
        $lock = Join-Path $p '.lock'
        $deadPid = Get-DeadPid
        Write-Fixture $lock (ConvertTo-Json -Compress -InputObject ([ordered]@{ pid = $deadPid; started = '2026-01-01T00:00:00.0000000Z'; checkout = 'C:\gone'; worktree = 'dead-wt'; branch = 'dead-branch'; bundle = 'dead.bundle' }))
        try {
            $r = Invoke-EnterBake $p 0
            Assert-True ($null -eq $r.Error) "A stale bake lock was refused: $($r.Error)"
            Assert-True ($r.Text -eq "removed stale bake lock ${lock}: PID $deadPid (dead-wt, dead-branch, dead.bundle) since 2026-01-01T00:00:00.0000000Z is not running") "Stale line: $($r.Text)"
            $record = Get-FixtureLockRecord $lock
            Assert-True ("$($record.pid)" -eq "$PID") "The record names PID $($record.pid), not $PID."
        }
        finally { Exit-BakeLock -Project $p }
        Assert-True (-not (Test-Path -LiteralPath $lock)) 'The .lock survived Exit-BakeLock.'
    }

    Invoke-Row 'L4 a legacy text .lock is never stale, never taken and never changed: refused at once and after a wait, with the coordinate hint' {
        $p = Join-Path $fixture 'l4'
        $lock = Join-Path $p '.lock'
        foreach ($legacy in @("S0123abcd run_other-W9`r`n", '{"session":"S1","pid":"4242"}')) {
            Write-Fixture $lock $legacy
            $before = [IO.File]::ReadAllBytes($lock)
            $r = Invoke-EnterBake $p 0
            Assert-True ($null -ne $r.Error) "A legacy lock was taken: $($r.Text)"
            Assert-True ($r.Error -like "bake lock $p is in use by unknown (legacy text lock: '*'); *legacy*coordinate with the session it names*") "Legacy refusal: $($r.Error)"
            $w = Invoke-EnterBake $p (3 / 60) 1
            Assert-True ($w.Error -like '*legacy text lock*(gave up after waiting*') "Legacy wait: $($w.Error)"
            Assert-True ($w.Text -notlike '*removed stale*' -and @($w.Lines | Where-Object { $_ -like "waiting for bake lock ${p}: held by unknown (legacy text lock: *" }).Count -ge 1) "Legacy wait lines: $($w.Text)"
            Assert-True (Test-Path -LiteralPath $lock) 'The legacy lock is gone.'
            $after = [IO.File]::ReadAllBytes($lock)
            Assert-True ([Convert]::ToBase64String($after) -eq [Convert]::ToBase64String($before)) "The legacy lock changed: $([IO.File]::ReadAllText($lock))"
            Assert-True (-not $global:Y4NGZFixtureLocks.ContainsKey($lock.ToLowerInvariant())) 'A legacy lock left a handle in Y4NGZFixtureLocks.'
        }
        Remove-Item -LiteralPath $lock -Force
    }

    Invoke-Row 'L5 Exit-BakeLock in finally releases the lock when the bake throws: no file, no handle, and the next Enter-BakeLock takes it' {
        $p = Join-Path $fixture 'l5'
        [IO.Directory]::CreateDirectory($p) | Out-Null
        $lock = Join-Path $p '.lock'
        $thrown = $null
        try {
            Enter-BakeLock -Project $p -TimeoutMinutes 0
            try { throw 'bake failed' } finally { Exit-BakeLock -Project $p }
        }
        catch { $thrown = $_.Exception.Message }
        Assert-True ($thrown -eq 'bake failed') "The bake's exception was replaced: $thrown"
        Assert-True (-not (Test-Path -LiteralPath $lock)) 'The .lock survived Exit-BakeLock in finally.'
        Assert-True (-not $global:Y4NGZFixtureLocks.ContainsKey($lock.ToLowerInvariant())) 'Y4NGZFixtureLocks still holds the handle.'
        $again = Invoke-EnterBake $p 0
        try { Assert-True ($null -eq $again.Error) "The released lock was refused: $($again.Error)" }
        finally { Exit-BakeLock -Project $p }
        $missing = Invoke-EnterBake (Join-Path $fixture 'l5-missing') 0
        Assert-True ($missing.Error -like 'bake project * does not exist') "A missing project: $($missing.Error)"
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $fixture 'l5-missing'))) 'Enter-BakeLock created a missing project folder.'
    }

    Invoke-Row 'Q1 -Request prints queued <id>, an identical request prints duplicate of <id> (pending) and adds nothing, other args queue anew, and inputs bind from -File' {
        $paths = New-QueueRepo (Join-Path $fixture 'q1')
        $queue = Join-Path $fixture 'q1\queue.json'
        # PowerShell -File binds only 'pipe/a.cs' to -Inputs; the staged file arrives as a trailing argument.
        $first = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.AlphaBuilder.Build', '-Args', '-quality 2', '-Project', $project, '-Inputs', 'pipe/a.cs', $staged)
        Assert-True ($first.Code -eq 0 -and $first.Out.Count -eq 1 -and $first.Out[0] -match '^queued (b[0-9a-f]{8})$') "First request: exit $($first.Code): $($first.Text)"
        $id = $Matches[1]
        $entry = Get-QueueEntry $queue $id
        Assert-True ($entry.state -eq 'pending' -and $entry.bundle -eq 'alpha' -and $entry.args -eq '-quality 2' -and $entry.builder -eq 'Ns.AlphaBuilder.Build' -and $entry.unityVersion -eq '2022.3.62f2') "Entry fields: $(ConvertTo-Json -Compress $entry)"
        Assert-True ($entry.branch -eq 'featA' -and $entry.worktree -eq 'wtA') "Entry branch/worktree: $($entry.branch) $($entry.worktree)"
        $inputs = @($entry.inputs)
        $tracked = @($inputs | Where-Object { $_.tracked })
        $untracked = @($inputs | Where-Object { -not $_.tracked })
        $blob = Get-GitLine $paths.wtA @('rev-parse', 'featA:pipe/a.cs')
        Assert-True ($inputs.Count -eq 2 -and $tracked.Count -eq 1 -and $tracked[0].path -eq 'pipe/a.cs' -and $tracked[0].hash -eq $blob) "Tracked input: $(ConvertTo-Json -Compress $inputs)"
        Assert-True ($untracked.Count -eq 1 -and $untracked[0].path -ieq $staged -and $untracked[0].hash -eq (Get-Sha256 $staged)) "Untracked input: $(ConvertTo-Json -Compress $inputs)"
        # Same inputs written the other way: one comma-separated -Inputs value.
        $dup = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.AlphaBuilder.Build', '-Args', '-quality 2', '-Project', $project, '-Inputs', "pipe/a.cs,$staged")
        Assert-True ($dup.Code -eq 0 -and $dup.Out.Count -eq 1 -and $dup.Out[0] -eq "duplicate of $id (pending)") "Duplicate request: exit $($dup.Code): $($dup.Text)"
        Assert-True (@(Read-QueueEntries $queue).Count -eq 1) 'A duplicate request added an entry.'
        $other = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.AlphaBuilder.Build', '-Args', '-quality 3', '-Project', $project, '-Inputs', 'pipe/a.cs', $staged)
        Assert-True ($other.Code -eq 0 -and $other.Out.Count -eq 1 -and $other.Out[0] -match '^queued (b[0-9a-f]{8})$' -and $Matches[1] -ne $id) "Different args: exit $($other.Code): $($other.Text)"
        Assert-True (@(Read-QueueEntries $queue).Count -eq 2) 'Different args did not add one entry.'
        $wild = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'wild', '-Builder', 'Ns.AlphaBuilder.Build', '-Project', $project, '-Inputs', 'pipe/*.cs', (Split-Path -Parent $staged))
        Assert-True ($wild.Code -eq 0 -and $wild.Out[0] -match '^queued (b[0-9a-f]{8})$') "Wildcard and directory inputs: $($wild.Text)"
        $wildPaths = @((Get-QueueEntry $queue $Matches[1]).inputs | ForEach-Object { $_.path })
        $expectedPaths = (@('pipe/a.cs', 'pipe/b.cs', 'pipe/c.cs', $staged) | Sort-Object) -join '|'
        Assert-True ((@($wildPaths | Sort-Object) -join '|') -eq $expectedPaths) "Wildcard and directory inputs expanded to: $($wildPaths -join ', ')"
        $missing = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.AlphaBuilder.Build', '-Project', $project, '-Inputs', 'pipe/nope.cs')
        Assert-True ($missing.Code -ne 0 -and $missing.Err -like '*pipe/nope.cs does not exist*' -and $missing.Out.Count -eq 0) "A missing input: exit $($missing.Code): $($missing.Text)"
        Assert-True (@(Read-QueueEntries $queue).Count -eq 3) 'A failed request changed the queue.'
        $mine = Invoke-Queue $paths.wtA $queue @('-Mine')
        Assert-True ($mine.Code -eq 0 -and $mine.Text -like "*$id*" -and $mine.Text -like '*wild*') "-Mine in wtA: $($mine.Text)"
        $notMine = Invoke-Queue $paths.wtB $queue @('-Mine')
        Assert-True ($notMine.Code -eq 0 -and $notMine.Text -like 'no pending or claimed bake entries from *' -and $notMine.Text -notlike "*$id*") "-Mine in wtB: $($notMine.Text)"
        $list = Invoke-Queue $paths.wtB $queue @('-List')
        Assert-True ($list.Code -eq 0 -and $list.Out[0] -match '^id\s+bundle\s+state\s+branch\s+landedAt\s+requestedUtc\s+repo\s*$' -and $list.Text -like "*$id*alpha*pending*featA*") "-List: $($list.Text)"
        # Builder args are trimmed: a leading space written to dodge parameter binding is the same request.
        $spaced = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.AlphaBuilder.Build', '-Args', ' -quality 2 ', '-Project', $project, '-Inputs', 'pipe/a.cs', $staged)
        Assert-True ($spaced.Code -eq 0 -and $spaced.Out.Count -eq 1 -and $spaced.Out[0] -eq "duplicate of $id (pending)") "Spaced args: exit $($spaced.Code): $($spaced.Text)"
        # The colon form binds a value that is itself a parameter name of the script.
        $colon = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'colon', '-Builder', 'Ns.AlphaBuilder.Build', '-Args:-Next', '-Project', $project, '-Inputs', 'pipe/a.cs')
        Assert-True ($colon.Code -eq 0 -and $colon.Out.Count -eq 1 -and $colon.Out[0] -match '^queued (b[0-9a-f]{8})$') "-Args:-Next: exit $($colon.Code): $($colon.Text)"
        Assert-True ((Get-QueueEntry $queue $Matches[1]).args -eq '-Next') "-Args:-Next stored args '$((Get-QueueEntry $queue $Matches[1]).args)'."
    }

    Invoke-Row 'Q2 -Next returns the earliest-landed pending entry whose tracked inputs match the ref, supersedes one that no longer matches, ignores unlanded branches and refuses a ref without the merge commit' {
        $paths = New-QueueRepo (Join-Path $fixture 'q2')
        $queue = Join-Path $fixture 'q2\queue.json'
        $ids = @{}
        foreach ($request in @(@('wtA', 'alpha', 'pipe/a.cs'), @('wtB', 'beta', 'pipe/b.cs'), @('wtC', 'gamma', 'pipe/c.cs'))) {
            $r = Invoke-Queue $paths.($request[0]) $queue @('-Request', '-Bundle', $request[1], '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', $request[2])
            Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request $($request[1]): $($r.Text)"
            $ids[$request[1]] = $Matches[1]
        }
        Remove-Item -LiteralPath $env:BAKE_TEST_GH_JSON -Force -ErrorAction SilentlyContinue
        $none = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', 'main')
        Assert-True ($none.Code -eq 0 -and $none.Out.Count -eq 0 -and $none.Err -like '*no landed pending bake entry*') "-Next before any landing: $($none.Text)"
        # Squash-land A, then B, on main after the requests; gh lists B first so only mergedAt orders them.
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        Write-Fixture (Join-Path $paths.Repo 'pipe\b.cs') "class B { int y; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash B') | Out-Null
        $commitB = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        $atA = Get-LandingTime 5
        $atB = Get-LandingTime 10
        Set-Landings @(@('featB', (Format-GhTime $atB), $commitB), @('featA', (Format-GhTime $atA), $commitA))
        # Y4NGZ_BAKE_GH names the fake gh here (no -GhCommand).
        $next = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', 'main') -GhFromEnvironment
        Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1) "-Next: exit $($next.Code): $($next.Text)"
        $printed = $next.Out[0] | ConvertFrom-Json
        Assert-True ($printed.id -eq $ids.alpha -and $printed.state -eq 'pending' -and $printed.landedAt -eq $atA.ToString('o') -and $printed.mergeCommit -eq $commitA) "-Next printed: $($next.Out[0])"
        $gamma = Get-QueueEntry $queue $ids.gamma
        Assert-True ($gamma.state -eq 'pending' -and $null -eq (Get-Field $gamma 'landedAt')) "The unlanded entry changed: $(ConvertTo-Json -Compress $gamma)"
        # Later work on main changes alpha's tracked input: alpha is superseded and beta, landed next, is returned.
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int z; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'later work') | Out-Null
        $after = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($after.Code -eq 0 -and $after.Out.Count -eq 1 -and ($after.Out[0] | ConvertFrom-Json).id -eq $ids.beta) "-Next after later work: exit $($after.Code): $($after.Text)"
        Assert-True ($after.Err -like "*superseded $($ids.alpha)*") "No superseded note: $($after.Err)"
        $alpha = Get-QueueEntry $queue $ids.alpha
        Assert-True ($alpha.state -eq 'superseded' -and (Get-Field $alpha 'supersededUtc')) "Alpha after later work: $(ConvertTo-Json -Compress $alpha)"
        Assert-True ((Get-QueueEntry $queue $ids.gamma).state -eq 'pending') 'The unlanded entry was superseded.'
        # A ref that lacks the landed merge commit (not fetched yet) supersedes nothing.
        $drop = Invoke-Queue $paths.wtB $queue @('-Drop', $ids.beta)
        Assert-True ($drop.Code -eq 0 -and $drop.Out[0] -eq "dropped $($ids.beta)") "-Drop: $($drop.Text)"
        Set-Landings @(, @('featC', (Format-GhTime (Get-LandingTime 15)), ('1' * 40)))
        $stale = Invoke-Queue $paths.wtC $queue @('-Next', '-Ref', 'main')
        Assert-True ($stale.Code -ne 0 -and $stale.Out.Count -eq 0 -and $stale.Err -like "*lacks merge commit $('1' * 40)*git fetch*") "-Next on a stale ref: exit $($stale.Code): $($stale.Text)"
        Assert-True ((Get-QueueEntry $queue $ids.gamma).state -eq 'pending') 'A stale ref superseded an entry.'
    }

    Invoke-Row 'Q3 -Claim, -Done -Sha256 -Promoted and -Drop move an entry through claimed and baked; a baked entry still dedupes; unknown ids and wrong states are errors' {
        $paths = New-QueueRepo (Join-Path $fixture 'q3')
        $queue = Join-Path $fixture 'q3\queue.json'
        $request = @('-Request', '-Bundle', 'beta', '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', 'pipe/b.cs')
        $r = Invoke-Queue $paths.wtB $queue $request
        Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request: $($r.Text)"
        $id = $Matches[1]
        $done = Invoke-Queue $paths.wtB $queue @('-Done', $id, '-Sha256', 'not-hex')
        Assert-True ($done.Code -ne 0 -and (Get-QueueEntry $queue $id).state -eq 'pending') "-Done with a bad hash: exit $($done.Code): $($done.Text)"
        $claim = Invoke-Queue $paths.wtB $queue @('-Claim', $id)
        Assert-True ($claim.Code -eq 0 -and $claim.Out[0] -eq "claimed $id") "-Claim: $($claim.Text)"
        $entry = Get-QueueEntry $queue $id
        Assert-True ($entry.state -eq 'claimed' -and $entry.claimedBy.worktree -eq 'wtB' -and $entry.claimedBy.pid -is [int] -and (Get-Field $entry 'claimedUtc')) "Claimed entry: $(ConvertTo-Json -Compress $entry)"
        $again = Invoke-Queue $paths.wtA $queue @('-Claim', $id)
        Assert-True ($again.Code -ne 0 -and $again.Err -like "*$id is claimed, not pending*wtB*") "Second -Claim: exit $($again.Code): $($again.Text)"
        $hex = 'AB' * 32
        $baked = Invoke-Queue $paths.wtB $queue @('-Done', $id, '-Sha256', $hex, '-Promoted')
        Assert-True ($baked.Code -eq 0 -and $baked.Out[0] -eq "baked $id (promoted)") "-Done: $($baked.Text)"
        $entry = Get-QueueEntry $queue $id
        Assert-True ($entry.state -eq 'baked' -and $entry.sha256 -eq $hex.ToLowerInvariant() -and $entry.promoted -eq $true -and (Get-Field $entry 'doneUtc')) "Baked entry: $(ConvertTo-Json -Compress $entry)"
        $dup = Invoke-Queue $paths.wtB $queue $request
        Assert-True ($dup.Code -eq 0 -and $dup.Out[0] -eq "duplicate of $id (baked)") "Request after the bake: $($dup.Text)"
        $redo = Invoke-Queue $paths.wtB $queue @('-Done', $id, '-Sha256', $hex)
        Assert-True ($redo.Code -ne 0 -and $redo.Err -like "*$id is baked*") "-Done on a baked entry: exit $($redo.Code): $($redo.Text)"
        $unknown = Invoke-Queue $paths.wtB $queue @('-Claim', 'b00000000')
        Assert-True ($unknown.Code -ne 0 -and $unknown.Err -like '*no bake queue entry b00000000*') "Unknown id: exit $($unknown.Code): $($unknown.Text)"
        $drop = Invoke-Queue $paths.wtB $queue @('-Drop', $id)
        Assert-True ($drop.Code -eq 0 -and $drop.Out[0] -eq "dropped $id" -and @(Read-QueueEntries $queue).Count -eq 0) "-Drop: $($drop.Text)"
        $two = Invoke-Queue $paths.wtB $queue @('-List', '-Next')
        Assert-True ($two.Code -ne 0 -and $two.Err -like '*exactly one of*') "Two actions: exit $($two.Code): $($two.Text)"
        Assert-True (-not (Test-Path -LiteralPath $env:Y4NGZ_BAKE_QUEUE)) "A call wrote the environment queue $env:Y4NGZ_BAKE_QUEUE instead of -QueuePath."
    }

    Invoke-Row 'Q4 a pull request merged before the request with a head that lacks its headSha does not land it, the earliest merge after the request does, and a landing merge without a merge commit is an error' {
        $paths = New-QueueRepo (Join-Path $fixture 'q4')
        $queue = Join-Path $fixture 'q4\queue.json'
        $r = Invoke-Queue $paths.wtA $queue @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', 'pipe/a.cs')
        Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request: $($r.Text)"
        $id = $Matches[1]
        $baseCommit = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        # An earlier pull request from a branch of the same name merged an hour before the request; its
        # head (the base commit) does not contain the request's head.
        $before = Get-LandingTime -60
        Set-Landings @(, @('featA', (Format-GhTime $before), $commitA, $baseCommit))
        $early = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($early.Code -eq 0 -and $early.Out.Count -eq 0 -and $early.Err -like '*no landed pending bake entry*1 not landed*') "-Next with only an earlier merge: exit $($early.Code): $($early.Text)"
        Assert-True ($null -eq (Get-Field (Get-QueueEntry $queue $id) 'landedAt')) 'A merge before the request landed the entry.'
        # Merges after the request land it at the first of them, whatever order gh lists them in.
        $atA = Get-LandingTime 5
        Set-Landings @(@('featA', (Format-GhTime (Get-LandingTime 30)), ('2' * 40)), @('featA', (Format-GhTime $before), $commitA, $baseCommit), @('featA', (Format-GhTime $atA), $commitA))
        $next = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1) "-Next after the merge: exit $($next.Code): $($next.Text)"
        $printed = $next.Out[0] | ConvertFrom-Json
        Assert-True ($printed.id -eq $id -and $printed.landedAt -eq $atA.ToString('o') -and $printed.mergeCommit -eq $commitA) "-Next printed: $($next.Out[0])"
        # gh shows the landing pull request without a merge commit: an error, not a skipped ref check.
        Set-Landings @(, @('featA', (Format-GhTime $atA), ''))
        $bad = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($bad.Code -ne 0 -and $bad.Out.Count -eq 0 -and $bad.Err -like "*bake-queue: *no merge commit (bake entry $id)*") "-Next on a merge without a merge commit: exit $($bad.Code): $($bad.Text)"
        Assert-True ((Get-QueueEntry $queue $id).state -eq 'pending') 'The failed -Next changed the entry.'
    }

    Invoke-Row 'Q5 -Next considers only its own repo: another repo''s landed entry is not printed, superseded or checked against this ref, and -List shows it with its repo' {
        $paths = New-QueueRepo (Join-Path $fixture 'q5')
        $queue = Join-Path $fixture 'q5\queue.json'
        $ids = @{}
        foreach ($request in @(@('wtA', 'alpha', 'pipe/a.cs'), @('wtB', 'beta', 'pipe/b.cs'))) {
            $r = Invoke-Queue $paths.($request[0]) $queue @('-Request', '-Bundle', $request[1], '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', $request[2])
            Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request $($request[1]): $($r.Text)"
            $ids[$request[1]] = $Matches[1]
        }
        # beta was queued from another repository; this origin-less checkout has no slug.
        $doc = [IO.File]::ReadAllText($queue, [Text.Encoding]::UTF8) | ConvertFrom-Json
        foreach ($entry in @($doc.entries)) { if ($entry.id -eq $ids.beta) { $entry.repo = 'other-owner/other-repo' } }
        Write-Fixture $queue (ConvertTo-Json -Depth 10 -InputObject $doc)
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        # beta's merge commit exists only in its own repo: checking it here would fail as an unfetched ref.
        Set-Landings @(@('featA', (Format-GhTime (Get-LandingTime 5)), $commitA), @('featB', (Format-GhTime (Get-LandingTime 10)), ('1' * 40)))
        $next = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1 -and ($next.Out[0] | ConvertFrom-Json).id -eq $ids.alpha) "-Next: exit $($next.Code): $($next.Text)"
        Assert-True ($next.Err -notlike '*lacks merge commit*' -and $next.Err -notlike "*$($ids.beta)*" -and $next.Err -like '*last lander: featA*') "-Next stderr: $($next.Err)"
        $beta = Get-QueueEntry $queue $ids.beta
        Assert-True ($beta.state -eq 'pending' -and $null -eq (Get-Field $beta 'landedAt')) "The other repo's entry changed: $(ConvertTo-Json -Compress $beta)"
        $list = Invoke-Queue $paths.wtA $queue @('-List')
        Assert-True ($list.Code -eq 0 -and $list.Text -like "*$($ids.beta)*beta*pending*featB*other-owner/other-repo*") "-List: $($list.Text)"
    }

    Invoke-Row 'Q6 when A lands before B, -Next prints A in every checkout and names featB the last lander: B''s checkout bakes, A''s and C''s stop, and B goes on to its own entry' {
        $paths = New-QueueRepo (Join-Path $fixture 'q6')
        $queue = Join-Path $fixture 'q6\queue.json'
        $ids = @{}
        foreach ($request in @(@('wtA', 'alpha', 'pipe/a.cs'), @('wtB', 'beta', 'pipe/b.cs'))) {
            $r = Invoke-Queue $paths.($request[0]) $queue @('-Request', '-Bundle', $request[1], '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', $request[2])
            Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request $($request[1]): $($r.Text)"
            $ids[$request[1]] = $Matches[1]
        }
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        Write-Fixture (Join-Path $paths.Repo 'pipe\b.cs') "class B { int y; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash B') | Out-Null
        $commitB = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        $atB = Get-LandingTime 10
        Set-Landings @(@('featA', (Format-GhTime (Get-LandingTime 5)), $commitA), @('featB', (Format-GhTime $atB), $commitB))
        $lastLine = "last lander: featB (entry $($ids.beta), landed $($atB.ToString('o')))"
        $bakes = 'this checkout is the last lander: bake and promote in -Next order, run -Done, then -Next again'
        $stops = "this checkout is not the last lander: stop; featB's session bakes"
        foreach ($wt in @('wtA', 'wtC')) {
            $r = Invoke-Queue $paths.$wt $queue @('-Next', '-Ref', 'main')
            Assert-True ($r.Code -eq 0 -and $r.Out.Count -eq 1 -and ($r.Out[0] | ConvertFrom-Json).id -eq $ids.alpha) "-Next in ${wt}: exit $($r.Code): $($r.Text)"
            Assert-True ($r.Err -like "*$lastLine*" -and $r.Err -like "*$stops*" -and $r.Err -notlike "*$bakes*") "-Next stderr in ${wt}: $($r.Err)"
        }
        $inB = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', 'main')
        Assert-True ($inB.Code -eq 0 -and $inB.Out.Count -eq 1 -and ($inB.Out[0] | ConvertFrom-Json).id -eq $ids.alpha) "-Next in wtB: exit $($inB.Code): $($inB.Text)"
        Assert-True ($inB.Err -like "*$lastLine*" -and $inB.Err -like "*$bakes*" -and $inB.Err -notlike '*not the last lander*') "-Next stderr in wtB: $($inB.Err)"
        $done = Invoke-Queue $paths.wtB $queue @('-Done', $ids.alpha, '-Sha256', ('ab' * 32), '-Promoted')
        Assert-True ($done.Code -eq 0) "-Done alpha: $($done.Text)"
        $then = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', 'main')
        Assert-True ($then.Code -eq 0 -and $then.Out.Count -eq 1 -and ($then.Out[0] | ConvertFrom-Json).id -eq $ids.beta -and $then.Err -like "*$lastLine*" -and $then.Err -like "*$bakes*") "-Next in wtB after alpha: exit $($then.Code): $($then.Text)"
    }

    Invoke-Row 'Q7 a tracked input hashes as the blob git add + commit gives it: the index blob while clean, even a CRLF blob committed before text=auto (where git hash-object differs), and once changed the blob git add stores (CRLF kept), staged into a temporary index' {
        $dir = Join-Path $fixture 'q7'
        $repo = Join-Path $dir 'repo'
        [IO.Directory]::CreateDirectory($dir) | Out-Null
        Invoke-FixtureGit $dir @('init', '--quiet', '-b', 'main', $repo) | Out-Null
        Invoke-FixtureGit $repo @('config', 'core.autocrlf', 'true') | Out-Null
        $file = Join-Path $repo 'pipe\crlf.cs'
        Write-Fixture $file "class A {}`r`nclass B {}`r`n"
        # Older than the index, so git trusts its stat data and never re-reads the file as racily clean.
        [IO.File]::SetLastWriteTimeUtc($file, [DateTime]::UtcNow.AddMinutes(-10))
        Invoke-FixtureGit $repo @('-c', 'core.autocrlf=false', 'add', '--', 'pipe/crlf.cs') | Out-Null
        Invoke-FixtureGit $repo @('commit', '--quiet', '-m', 'crlf blob') | Out-Null
        Write-Fixture (Join-Path $repo '.gitattributes') "* text=auto`n"
        Invoke-FixtureGit $repo @('add', '.gitattributes') | Out-Null
        Invoke-FixtureGit $repo @('commit', '--quiet', '-m', 'text=auto') | Out-Null
        $blob = Get-GitLine $repo @('rev-parse', 'HEAD:pipe/crlf.cs')
        $normalised = Get-GitLine $repo @('hash-object', 'pipe/crlf.cs')
        Assert-True ($blob -and $normalised -and $blob -ne $normalised) "The fixture does not reproduce the CRLF case: HEAD $blob, hash-object $normalised."
        Assert-True ((Get-GitLine $repo @('status', '--porcelain')) -eq '') 'git status calls the CRLF fixture changed.'
        $queue = Join-Path $dir 'queue.json'
        $clean = Invoke-Queue $repo $queue @('-Request', '-Bundle', 'crlf', '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', 'pipe/crlf.cs')
        Assert-True ($clean.Code -eq 0 -and $clean.Out[0] -match '^queued (b[0-9a-f]{8})$') "Clean request: $($clean.Text)"
        $id = $Matches[1]
        $hash = @((Get-QueueEntry $queue $id).inputs)[0].hash
        Assert-True ($hash -eq $blob) "The clean CRLF input hashed as $hash, not its blob $blob."
        # The blob equals the ref's, so the landed entry is returned rather than superseded.
        Set-Landings @(, @('main', (Format-GhTime (Get-LandingTime 5)), (Get-GitLine $repo @('rev-parse', 'HEAD'))))
        $next = Invoke-Queue $repo $queue @('-Next', '-Ref', 'main')
        Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1 -and ($next.Out[0] | ConvertFrom-Json).id -eq $id) "-Next on the CRLF entry: exit $($next.Code): $($next.Text)"
        # Changed, the file keeps CRLF when staged (its index blob has CRLF), where git hash-object normalises to LF.
        Write-Fixture $file "class A { int changed; }`r`n"
        $changed = Invoke-Queue $repo $queue @('-Request', '-Bundle', 'crlf', '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', 'pipe/crlf.cs')
        Assert-True ($changed.Code -eq 0 -and $changed.Out[0] -match '^queued (b[0-9a-f]{8})$') "Changed request: $($changed.Text)"
        $changedHash = @((Get-QueueEntry $queue $Matches[1]).inputs)[0].hash
        Assert-True ((Get-GitLine $repo @('diff', '--cached', '--name-only')) -eq '' -and (Get-GitLine $repo @('diff', '--name-only')) -eq 'pipe/crlf.cs') 'The request changed the checkout''s index.'
        $hashObject = Get-GitLine $repo @('hash-object', 'pipe/crlf.cs')
        Invoke-FixtureGit $repo @('add', '--', 'pipe/crlf.cs') | Out-Null
        Invoke-FixtureGit $repo @('commit', '--quiet', '-m', 'changed') | Out-Null
        $committed = Get-GitLine $repo @('rev-parse', 'HEAD:pipe/crlf.cs')
        Assert-True ($committed -ne $hashObject) "The fixture does not reproduce the modified CRLF case: committed $committed, hash-object $hashObject."
        Assert-True ($changedHash -eq $committed -and $changedHash -ne $blob) "The changed input hashed as $changedHash, not the committed blob $committed."
    }

    Invoke-Row 'Q8 a re-request at a head that a merged pull request is or contains lands through that pull request although it merged before the request (recovery after -Drop of a stuck entry); a commit made after the merge waits for the next pull request' {
        $paths = New-QueueRepo (Join-Path $fixture 'q8')
        $queue = Join-Path $fixture 'q8\queue.json'
        $request = @('-Request', '-Bundle', 'alpha', '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', 'pipe/a.cs')
        $r = Invoke-Queue $paths.wtA $queue $request
        Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request: $($r.Text)"
        $stuck = $Matches[1]
        $headA = Get-GitLine $paths.wtA @('rev-parse', 'HEAD')
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        # A claim that never finished dedupes the same inputs until it is dropped.
        Assert-True ((Invoke-Queue $paths.wtA $queue @('-Claim', $stuck)).Code -eq 0) "-Claim $stuck failed."
        $dup = Invoke-Queue $paths.wtA $queue $request
        Assert-True ($dup.Code -eq 0 -and $dup.Out[0] -eq "duplicate of $stuck (claimed)") "Request over the stuck claim: $($dup.Text)"
        Assert-True ((Invoke-Queue $paths.wtA $queue @('-Drop', $stuck)).Code -eq 0) "-Drop $stuck failed."
        $again = Invoke-Queue $paths.wtA $queue $request
        Assert-True ($again.Code -eq 0 -and $again.Out[0] -match '^queued (b[0-9a-f]{8})$' -and $Matches[1] -ne $stuck) "Re-request: $($again.Text)"
        $id = $Matches[1]
        # featA merged ten minutes before the re-request, with the re-request's head as its head.
        $landedAt = Get-LandingTime -10
        $requested = [DateTime]::Parse([string](Get-QueueEntry $queue $id).requestedUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
        Assert-True ($requested -gt $landedAt) "The re-request ($($requested.ToString('o'))) is not later than the merge ($($landedAt.ToString('o')))."
        Set-Landings @(, @('featA', (Format-GhTime $landedAt), $commitA, $headA))
        $next = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1) "-Next after the re-request: exit $($next.Code): $($next.Text)"
        $printed = $next.Out[0] | ConvertFrom-Json
        Assert-True ($printed.id -eq $id -and $printed.landedAt -eq $landedAt.ToString('o') -and $printed.mergeCommit -eq $commitA) "-Next printed: $($next.Out[0])"
        # The same when the pull request's head has commits on top of the request's head.
        $tree = Get-GitLine $paths.wtA @('rev-parse', 'HEAD^{tree}')
        $beyond = @(Invoke-FixtureGit $paths.wtA @('commit-tree', $tree, '-p', $headA, '-m', 'pushed after the request'))[0]
        Set-Landings @(, @('featA', (Format-GhTime $landedAt), $commitA, $beyond))
        $contained = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($contained.Code -eq 0 -and $contained.Out.Count -eq 1 -and ($contained.Out[0] | ConvertFrom-Json).id -eq $id) "-Next with a pull request head beyond the request's: exit $($contained.Code): $($contained.Text)"
        Assert-True ((Invoke-Queue $paths.wtA $queue @('-Done', $id, '-Sha256', ('cd' * 32), '-Promoted')).Code -eq 0) "-Done $id failed."
        # A commit after the merge: that pull request's head lacks it, so the request waits.
        Write-Fixture (Join-Path $paths.wtA 'pipe\a.cs') "class A { int w; }`r`n"
        Invoke-FixtureGit $paths.wtA @('commit', '--quiet', '-am', 'after landing') | Out-Null
        $headA2 = Get-GitLine $paths.wtA @('rev-parse', 'HEAD')
        $later = Invoke-Queue $paths.wtA $queue $request
        Assert-True ($later.Code -eq 0 -and $later.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request after the merge: $($later.Text)"
        $laterId = $Matches[1]
        Set-Landings @(, @('featA', (Format-GhTime $landedAt), $commitA, $headA))
        $wait = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($wait.Code -eq 0 -and $wait.Out.Count -eq 0 -and $wait.Err -like '*no landed pending bake entry*1 not landed*') "-Next before the next pull request: exit $($wait.Code): $($wait.Text)"
        Assert-True ($null -eq (Get-Field (Get-QueueEntry $queue $laterId) 'landedAt')) 'The earlier pull request landed a later commit.'
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int w; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A again') | Out-Null
        $commitA2 = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        $at2 = Get-LandingTime 5
        Set-Landings @(@('featA', (Format-GhTime $landedAt), $commitA, $headA), @('featA', (Format-GhTime $at2), $commitA2, $headA2))
        $final = Invoke-Queue $paths.wtA $queue @('-Next', '-Ref', 'main')
        Assert-True ($final.Code -eq 0 -and $final.Out.Count -eq 1) "-Next after the next pull request: exit $($final.Code): $($final.Text)"
        $printed = $final.Out[0] | ConvertFrom-Json
        Assert-True ($printed.id -eq $laterId -and $printed.landedAt -eq $at2.ToString('o') -and $printed.mergeCommit -eq $commitA2) "-Next printed: $($final.Out[0])"
    }

    Invoke-Row 'Q9 only pull requests into the -Ref branch land an entry: a child pull request merged into its parent branch is ignored without a fetch error, for -Ref main and -Ref origin/main; a -Ref that names no branch is an error' {
        $paths = New-QueueRepo (Join-Path $fixture 'q9')
        $queue = Join-Path $fixture 'q9\queue.json'
        $ids = @{}
        foreach ($request in @(@('wtA', 'alpha', 'pipe/a.cs'), @('wtB', 'beta', 'pipe/b.cs'))) {
            $r = Invoke-Queue $paths.($request[0]) $queue @('-Request', '-Bundle', $request[1], '-Builder', 'Ns.Builder.Build', '-Project', $project, '-Inputs', $request[2])
            Assert-True ($r.Code -eq 0 -and $r.Out[0] -match '^queued (b[0-9a-f]{8})$') "Request $($request[1]): $($r.Text)"
            $ids[$request[1]] = $Matches[1]
        }
        Write-Fixture (Join-Path $paths.Repo 'pipe\a.cs') "class A { int x; }`r`n"
        Invoke-FixtureGit $paths.Repo @('commit', '--quiet', '-am', 'squash A') | Out-Null
        $commitA = @(Invoke-FixtureGit $paths.Repo @('rev-parse', 'HEAD'))[0]
        # featB merged into featA (a child slice into its parent) after its request; its merge commit is not on main.
        Set-Landings @(@('featA', (Format-GhTime (Get-LandingTime 5)), $commitA), @('featB', (Format-GhTime (Get-LandingTime 10)), ('1' * 40), '', 'featA'))
        Invoke-FixtureGit $paths.Repo @('remote', 'add', 'origin', $paths.Repo) | Out-Null
        Invoke-FixtureGit $paths.Repo @('fetch', '--quiet', 'origin') | Out-Null
        foreach ($ref in @('main', 'origin/main')) {
            $next = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', $ref)
            Assert-True ($next.Code -eq 0 -and $next.Out.Count -eq 1 -and ($next.Out[0] | ConvertFrom-Json).id -eq $ids.alpha) "-Next -Ref ${ref}: exit $($next.Code): $($next.Text)"
            Assert-True ($next.Err -notlike '*lacks merge commit*' -and $next.Err -like '*last lander: featA*') "-Next -Ref $ref stderr: $($next.Err)"
            $beta = Get-QueueEntry $queue $ids.beta
            Assert-True ($beta.state -eq 'pending' -and $null -eq (Get-Field $beta 'landedAt')) "The child pull request landed beta: $(ConvertTo-Json -Compress $beta)"
        }
        $sha = Invoke-Queue $paths.wtB $queue @('-Next', '-Ref', $commitA)
        Assert-True ($sha.Code -ne 0 -and $sha.Out.Count -eq 0 -and $sha.Err -like "*-Ref $commitA names no branch*") "-Next -Ref <sha>: exit $($sha.Code): $($sha.Text)"
    }

    $python = Find-Python
    $snapshotError = $null
    $iso = Join-Path $fixture 'isolated'
    $isoLock = Join-Path $iso '.lock'
    $snapshot = Join-Path $fixture 'isolated-before.json'
    $extra = Join-Path $iso 'Assets\Y4NGZ\Thing\built.asset'
    $restore = {
        # restore_isolated.py --apply on the scratch copy, after a "build" left one extra file in scope.
        Write-Fixture $extra 'built'
        Invoke-Python @((Join-Path $restoreScripts 'restore_isolated.py'), '--snapshot', $snapshot, '--creature', 'Assets/Y4NGZ/Thing', '--root', $iso, '--apply')
    }
    if ($python) {
        Write-Fixture (Join-Path $iso 'Assets\Y4NGZ\Thing\thing.prefab') 'prefab'
        $snap = Invoke-Python @((Join-Path $restoreScripts 'snapshot_isolated.py'), '--creature', 'Assets/Y4NGZ/Thing', '--root', $iso, '--out', $snapshot)
        if ($snap.Code -ne 0) { $snapshotError = "snapshot_isolated.py failed: $($snap.Text)" }
    }

    Invoke-Row 'R1 restore_isolated.py --apply refuses (exit 3) and changes nothing while another live process holds the bake lock' {
        if (-not $python) { return 'SKIP: no Python 3 (py -3 or python)' }
        if ($snapshotError) { throw $snapshotError }
        $holder = Start-BakeHolder $iso 120
        try {
            $r = & $restore
            Assert-True ($r.Code -eq 3 -and $r.Text -like "*REFUSED $isoLock is held by PID $($holder.Id) ($heldBy)*Exit-BakeLock*") "Restore under another holder: exit $($r.Code): $($r.Text)"
            Assert-True ((Test-Path -LiteralPath $extra) -and (Test-Path -LiteralPath $isoLock)) 'The refused restore changed the copy or the lock.'
        }
        finally { Stop-BakeHolder $holder; Remove-Item -LiteralPath $extra -Force -ErrorAction SilentlyContinue }
    }

    Invoke-Row 'R2 restore_isolated.py --apply refuses (exit 3) on a legacy text lock and leaves it byte for byte' {
        if (-not $python) { return 'SKIP: no Python 3 (py -3 or python)' }
        if ($snapshotError) { throw $snapshotError }
        Write-Fixture $isoLock 'S0123abcd run_other-W9'
        try {
            $r = & $restore
            Assert-True ($r.Code -eq 3 -and $r.Text -like '*REFUSED*legacy text lock*coordinate*') "Restore on a legacy lock: exit $($r.Code): $($r.Text)"
            Assert-True ((Test-Path -LiteralPath $extra) -and [IO.File]::ReadAllText($isoLock) -eq 'S0123abcd run_other-W9') 'The refused restore changed the copy or the legacy lock.'
        }
        finally { Remove-Item -LiteralPath $isoLock, $extra -Force -ErrorAction SilentlyContinue }
    }

    Invoke-Row 'R3 restore_isolated.py --apply deletes a stale JSON lock whose pid is not running, restores under a lock of its own and releases it' {
        if (-not $python) { return 'SKIP: no Python 3 (py -3 or python)' }
        if ($snapshotError) { throw $snapshotError }
        $deadPid = Get-DeadPid
        Write-Fixture $isoLock (ConvertTo-Json -Compress -InputObject ([ordered]@{ pid = $deadPid; started = '2026-01-01T00:00:00Z'; checkout = 'C:\gone'; worktree = 'dead-wt'; branch = 'dead-branch'; bundle = 'dead.bundle' }))
        try {
            $r = & $restore
            Assert-True ($r.Code -eq 0 -and $r.Text -like "*LOCK removed stale $isoLock - PID $deadPid*LOCK taken $isoLock - PID *RESTORED PASS*LOCK released $isoLock*") "Restore on a stale lock: exit $($r.Code): $($r.Text)"
            Assert-True (-not (Test-Path -LiteralPath $extra) -and -not (Test-Path -LiteralPath $isoLock)) 'The stale lock, the restore''s own lock or the extra file survived.'
        }
        finally { Remove-Item -LiteralPath $isoLock, $extra -Force -ErrorAction SilentlyContinue }
    }

    Invoke-Row 'R4 restore_isolated.py run by the bake script that holds the lock restores and leaves the lock to its Exit-BakeLock' {
        if (-not $python) { return 'SKIP: no Python 3 (py -3 or python)' }
        if ($snapshotError) { throw $snapshotError }
        Enter-BakeLock -Project $iso -Bundle 'own.bundle' -TimeoutMinutes 0
        try {
            $r = & $restore
            Assert-True ($r.Code -eq 0 -and $r.Text -like '*RESTORED PASS*' -and $r.Text -like "*LOCK kept $isoLock*PID $PID*") "Restore under this process's lock: exit $($r.Code): $($r.Text)"
            Assert-True (-not (Test-Path -LiteralPath $extra) -and (Test-Path -LiteralPath $isoLock)) "The restore did not restore, or deleted this process's lock."
        }
        finally { Exit-BakeLock -Project $iso; Remove-Item -LiteralPath $extra -Force -ErrorAction SilentlyContinue }
        Assert-True (-not (Test-Path -LiteralPath $isoLock)) 'The .lock survived Exit-BakeLock.'
    }

    Invoke-Row 'R5 restore_isolated.py --apply with no lock holds the bake lock while it changes files: Enter-BakeLock elsewhere is refused naming the restore (bundle restore_isolated); it is gone afterwards' {
        if (-not $python) { return 'SKIP: no Python 3 (py -3 or python)' }
        if ($snapshotError) { throw $snapshotError }
        # The restore runs unchanged through runpy; its first file removal first asks another
        # PowerShell for the bake lock and prints the answer.
        $probe = Join-Path $fixture 'restore-probe.py'
        Write-Fixture $probe @'
import os, runpy, subprocess, sys
real_remove, asked = os.remove, []
def remove(path):
    if not asked:
        asked.append(path)
        command = ". $env:BAKE_PROBE_LOCK_SCRIPT; try { Enter-BakeLock -Project $env:BAKE_PROBE_PROJECT -TimeoutMinutes 0; Exit-BakeLock -Project $env:BAKE_PROBE_PROJECT; 'TAKEN' } catch { $_.Exception.Message }"
        out = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", command], capture_output=True, text=True)
        print("PROBE", " ".join(out.stdout.split()), flush=True)
    real_remove(path)
os.remove = remove
sys.argv = sys.argv[1:]
runpy.run_path(sys.argv[0], run_name="__main__")
'@
        $env:BAKE_PROBE_LOCK_SCRIPT = $bakeLock
        $env:BAKE_PROBE_PROJECT = $iso
        Assert-True (-not (Test-Path -LiteralPath $isoLock)) 'A lock is left from an earlier row.'
        Write-Fixture $extra 'built'
        try {
            $r = Invoke-Python @($probe, (Join-Path $restoreScripts 'restore_isolated.py'), '--snapshot', $snapshot, '--creature', 'Assets/Y4NGZ/Thing', '--root', $iso, '--apply')
            Assert-True ($r.Code -eq 0 -and $r.Text -match ('LOCK taken ' + [regex]::Escape($isoLock) + ' - PID (\d+) holds it')) "Restore with no lock: exit $($r.Code): $($r.Text)"
            $restorePid = $Matches[1]
            Assert-True ($r.Text -like "*PROBE bake lock $iso is in use by PID $restorePid (*, restore_isolated) since *") "The restore did not hold the bake lock while it changed files: $($r.Text)"
            Assert-True ($r.Text -like '*RESTORED PASS*' -and $r.Text -like "*LOCK released $isoLock*") "Restore output: $($r.Text)"
            Assert-True (-not (Test-Path -LiteralPath $extra) -and -not (Test-Path -LiteralPath $isoLock)) 'The restore did not restore, or left its lock.'
        }
        finally {
            Remove-Item -LiteralPath $extra -Force -ErrorAction SilentlyContinue
            Remove-Item Env:\BAKE_PROBE_LOCK_SCRIPT, Env:\BAKE_PROBE_PROJECT -ErrorAction SilentlyContinue
        }
    }

    # The bake lock gate of both harnesses, on a scratch copy added to the gated copies.
    $hookCopy = Join-Path $fixture 'hookcopy'
    [IO.Directory]::CreateDirectory($hookCopy) | Out-Null
    $hookLock = Join-Path $hookCopy '.lock'
    $env:Y4NGZ_BAKE_LOCK_EXTRA_PROJECTS = $hookCopy
    $env:Y4NGZ_FREE_BYTES = [string](100GB)
    $env:CLAUDE_PROJECT_DIR = $repoRoot
    $gateDriver = Join-Path $fixture 'omp-gate-driver.ts'
    Write-Fixture $gateDriver @'
import { pathToFileURL } from "node:url";
const input = JSON.parse(await Bun.stdin.text());
const hook = (await import(pathToFileURL(input.hook).href)).default;
let handler: any;
hook({ on: (event: string, fn: any) => { if (event === "tool_call") handler = fn; } });
const ctx = { cwd: input.cwd, sessionManager: { getSessionId: () => input.sessionId } };
const result = await handler({ toolName: "bash", input: { command: input.command } }, ctx);
if (result?.block) { process.stderr.write(`${result.reason}\n`); process.exit(2); }
'@
    $unityExe = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f2\Editor\Unity.exe'
    $unityRun = "`"$unityExe`" -batchmode -quit -projectPath `"$hookCopy`""
    $hookBranch = if ($expectBranch) { $expectBranch } else { 'unknown' }
    $gates = @(
        [pscustomobject]@{ Name = 'git-gates.ts'; Path = (Join-Path $repoRoot '.omp\hooks\pre\git-gates.ts'); Runtime = 'bun' },
        [pscustomobject]@{ Name = 'enforce-git-gates.js'; Path = (Join-Path $repoRoot '.claude\hooks\enforce-git-gates.js'); Runtime = 'node' })
    foreach ($gate in $gates) {
        $runtime = [bool](Get-Command $gate.Runtime -CommandType Application -ErrorAction SilentlyContinue)
        Invoke-Row "H1 $($gate.Name) refuses a Unity batchmode run on a copy whose bake lock another live process holds, naming the holder" {
            if (-not $runtime) { return "SKIP: no $($gate.Runtime)" }
            $holder = Start-BakeHolder $hookCopy 120
            try {
                $v = Invoke-Gate $gate.Path $unityRun
                Assert-True ($v.Code -eq 2 -and $v.Message -like "Bake lock: * is held by PID $($holder.Id) (worktree $expectWorktree, branch $hookBranch, bundle held.bundle) since *Enter-BakeLock*") "exit $($v.Code): $($v.Message)"
            }
            finally { Stop-BakeHolder $holder }
        }
        Invoke-Row "H2 $($gate.Name) refuses it on a legacy text lock, telling the caller to coordinate" {
            if (-not $runtime) { return "SKIP: no $($gate.Runtime)" }
            Write-Fixture $hookLock 'S0123abcd run_other-W9'
            try {
                $v = Invoke-Gate $gate.Path $unityRun
                Assert-True ($v.Code -eq 2 -and $v.Message -like "Bake lock: * has a legacy text lock 'S0123abcd run_other-W9'*Coordinate with the session*") "exit $($v.Code): $($v.Message)"
            }
            finally { Remove-Item -LiteralPath $hookLock -Force -ErrorAction SilentlyContinue }
        }
        Invoke-Row "H3 $($gate.Name) allows it with no lock and with a stale record whose pid is not running" {
            if (-not $runtime) { return "SKIP: no $($gate.Runtime)" }
            Assert-True (-not (Test-Path -LiteralPath $hookLock)) 'A lock is left from an earlier row.'
            $v = Invoke-Gate $gate.Path $unityRun
            Assert-True ($v.Code -eq 0) "No lock: exit $($v.Code): $($v.Message)"
            $deadPid = Get-DeadPid
            Write-Fixture $hookLock (ConvertTo-Json -Compress -InputObject ([ordered]@{ pid = $deadPid; started = '2026-01-01T00:00:00Z'; checkout = 'C:\gone'; worktree = 'dead-wt'; branch = 'dead-branch'; bundle = 'dead.bundle' }))
            try {
                $v = Invoke-Gate $gate.Path $unityRun
                Assert-True ($v.Code -eq 0) "Stale record of PID ${deadPid}: exit $($v.Code): $($v.Message)"
            }
            finally { Remove-Item -LiteralPath $hookLock -Force -ErrorAction SilentlyContinue }
        }
        Invoke-Row "H4 $($gate.Name) with a held lock refuses the PowerShell argument-list form, the backtick-quoted form and a Unity run after Enter-BakeLock in another bash segment, and allows one -Command string that calls Enter-BakeLock before Unity" {
            if (-not $runtime) { return "SKIP: no $($gate.Runtime)" }
            $fill = { param([string]$Template) $Template.Replace('<UNITY>', $unityExe).Replace('<COPY>', $hookCopy).Replace('<LOCKSCRIPT>', $bakeLock) }
            $refused = [ordered]@{
                'argument list'     = & $fill 'powershell -NoProfile -Command "$u=''<UNITY>''; Start-Process $u -ArgumentList ''-batchmode'',''-projectPath'',''<COPY>''"'
                'backtick quotes'   = & $fill 'powershell -NoProfile -Command "& ''<UNITY>'' -batchmode -quit -projectPath `"<COPY>`""'
                'separate segment'  = & $fill 'powershell -NoProfile -Command "Enter-BakeLock -Project ''<COPY>''" && "<UNITY>" -batchmode -projectPath "<COPY>"'
            }
            $allowed = & $fill 'powershell -NoProfile -Command ". ''<LOCKSCRIPT>''; Enter-BakeLock -Project ''<COPY>''; & ''<UNITY>'' -batchmode -projectPath ''<COPY>''"'
            $holder = Start-BakeHolder $hookCopy 120
            try {
                foreach ($form in $refused.Keys) {
                    $v = Invoke-Gate $gate.Path $refused[$form]
                    Assert-True ($v.Code -eq 2 -and $v.Message -like "Bake lock: * is held by PID $($holder.Id) (worktree *bundle held.bundle) since *") "The $form form was not refused: exit $($v.Code): $($v.Message) -- $($refused[$form])"
                }
                $v = Invoke-Gate $gate.Path $allowed
                Assert-True ($v.Code -eq 0) "Enter-BakeLock before Unity in one -Command string was refused: exit $($v.Code): $($v.Message) -- $allowed"
            }
            finally { Stop-BakeHolder $holder }
        }
    }
}
finally {
    foreach ($name in @($savedEnv.Keys)) { [Environment]::SetEnvironmentVariable($name, $savedEnv[$name]) }
    foreach ($key in @($global:Y4NGZFixtureLocks.Keys)) {
        if ($key.StartsWith($fixture.ToLowerInvariant())) { $global:Y4NGZFixtureLocks[$key].Dispose(); $global:Y4NGZFixtureLocks.Remove($key) }
    }
    if (Test-Path -LiteralPath $fixture) {
        & cmd /c "rd /s /q ""$fixture"" >nul 2>&1"
        if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue }
    }
    if ((Test-Path -LiteralPath $testsRoot) -and -not @(Get-ChildItem -LiteralPath $testsRoot -Force).Count) { Remove-Item -LiteralPath $testsRoot -Force -ErrorAction SilentlyContinue }
    foreach ($gone in $deadProcesses) { $gone.Dispose() }
}

if ($failures.Count -gt 0) {
    Write-Output "BakeQueueChecks: $($failures.Count) row(s) failed, $passed passed."
    exit 1
}
Write-Output "BakeQueueChecks: $passed row(s) passed."
exit 0
