[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# .claude/skills/slice-coordinator/land-slice.sh against scratch repositories: bare origins under a
# file:// remote (LAND_SLICE_REMOTE), clones and PR worktrees made with real Git, the real
# run-pr-checks.ps1 / run-logged.ps1 / artifacts-root.ps1 copied into each repo with a trivial step
# list, and a fake gh and orca first on PATH that log every call and answer from state files. A check
# step moves main of a scratch origin after the runner fixed its base, which is how main moves between
# the checks and the merge. No network, no GitHub; everything lands under the scratch folder.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$scriptsDir = Join-Path $repoRoot '.agents/scripts'
$landScript = (Join-Path $repoRoot '.claude/skills/slice-coordinator/land-slice.sh').Replace('\', '/')
$bash = 'C:/Program Files/Git/bin/bash.exe'
$artifactsRoot = (& (Join-Path $scriptsDir 'artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)
$scratch = Join-Path $artifactsRoot 'LandSliceChecks-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
[IO.Directory]::CreateDirectory($scratch) | Out-Null
$remoteDir = Join-Path $scratch 'remote'
$ghState = Join-Path $scratch 'gh'
$fakeBin = Join-Path $scratch 'bin'
$coord = Join-Path $scratch 'coord'
foreach ($dir in $remoteDir, $ghState, $fakeBin, $coord) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
$saved = @{ Root = $env:Y4NGZ_ARTIFACTS_ROOT; Remote = $env:LAND_SLICE_REMOTE; State = $env:GH_STATE; Path = $env:PATH }
$env:Y4NGZ_ARTIFACTS_ROOT = Join-Path $scratch 'artifacts'
$env:LAND_SLICE_REMOTE = 'file:///' + $remoteDir.Replace('\', '/')
$env:GH_STATE = $ghState.Replace('\', '/')
$env:PATH = "$fakeBin;$($env:PATH)"

# The --clean folder of land-slice.sh: the real artifacts-root.ps1 and a clean-artifacts.ps1 that only logs
# its call (the real one reads every live worktree of this machine, minutes per merged PR).
$landScripts = Join-Path $scratch 'scripts'
[IO.Directory]::CreateDirectory($landScripts) | Out-Null
Copy-Item -LiteralPath (Join-Path $scriptsDir 'artifacts-root.ps1') -Destination $landScripts
[IO.File]::WriteAllText((Join-Path $landScripts 'clean-artifacts.ps1'), "param([string]`$Root, [switch]`$IncludeLive, [switch]`$Apply)`nAdd-Content -LiteralPath (Join-Path `$env:GH_STATE 'calls.log') `"clean-artifacts `$Root`"`n")

function Invoke-Git {
    param([string]$Dir)
    $ErrorActionPreference = 'Continue'
    $lines = @(& git -C $Dir @args 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed in ${Dir}: $($lines -join '; ')" }
    $lines
}

function Write-Lf {
    param([string]$Path, [string]$Text)
    [IO.File]::WriteAllText($Path, $Text.Replace("`r`n", "`n"))
}

# Answers from $GH_STATE: pr_<owner>_<repo>_<n>/{head,state,origin,merge,closing,refuse-head,head-moves-to}
# per PR, issue_state and issue_body for the parent issue. A merge honours --match-head-commit and makes a
# squash commit (the PR head's tree) on the bare origin's main.
Write-Lf (Join-Path $fakeBin 'gh') @'
#!/usr/bin/env bash
echo "gh $*" >> "$GH_STATE/calls.log"
repo=''; json=''; match=''; subject=''; body=''; pos=()
while [ $# -gt 0 ]; do
  case $1 in
    --repo) repo=$2; shift 2 ;;
    --json) json=$2; shift 2 ;;
    --match-head-commit) match=$2; shift 2 ;;
    --subject) subject=$2; shift 2 ;;
    --body) body=$2; shift 2 ;;
    -f) body=${2#body=}; shift 2 ;;
    -q|--jq|-X) shift 2 ;;
    *) pos+=("$1"); shift ;;
  esac
done
d="$GH_STATE/pr_${repo//\//_}_${pos[2]:-}"
case "${pos[0]} ${pos[1]:-}" in
  "pr view")
    case $json in
      headRefOid) echo "$(cat "$d/head")" ;;
      state) echo "$(cat "$d/state")" ;;
      mergeCommit) echo "$(cat "$d/merge")" ;;
      closingIssuesReferences) [ -f "$d/closing" ] && echo "$(cat "$d/closing")" ;;
    esac ;;
  "pr ready") ;;
  "pr merge")
    if [ -f "$d/head-moves-to" ]; then cp "$d/head-moves-to" "$d/head"; echo "merge failed" >&2; exit 1; fi
    if [ -f "$d/refuse-head" ] || { [ -n "$match" ] && [ "$match" != "$(cat "$d/head")" ]; }; then
      [ -f "$d/merged-after-refuse" ] && { echo MERGED > "$d/state"; echo cafecafecafecafecafecafecafecafecafecafe > "$d/merge"; }
      echo "Head branch was modified. Review the changes and try again." >&2; exit 1
    fi
    origin=$(cat "$d/origin"); head=$(cat "$d/head"); main=$(git -C "$origin" rev-parse refs/heads/main)
    new=$(GIT_AUTHOR_NAME=fake GIT_AUTHOR_EMAIL=fake@example.invalid GIT_COMMITTER_NAME=fake GIT_COMMITTER_EMAIL=fake@example.invalid \
      git -C "$origin" commit-tree "$head^{tree}" -p "$main" -m "$subject")
    git -C "$origin" update-ref refs/heads/main "$new"
    echo MERGED > "$d/state"; echo "$new" > "$d/merge"
    echo "merged" >&2 ;;
  "issue view")
    case $json in
      state) echo "$(cat "$GH_STATE/issue_state")" ;;
      body) cat "$GH_STATE/issue_body" ;;
    esac ;;
  "issue edit") printf '%s\n' "$body" > "$GH_STATE/issue_body" ;;
  "api "*)
    if [ -n "$body" ]; then printf '%s\n' "$body" > "$GH_STATE/issue_body"; else cat "$GH_STATE/issue_body"; fi ;;
esac
exit 0
'@
Write-Lf (Join-Path $fakeBin 'orca') @'
#!/usr/bin/env bash
echo "orca $*" >> "$GH_STATE/calls.log"
if [ "$1 $2" = "terminal list" ]; then echo '{"ok":true,"result":{"terminals":[]}}'; else echo '{"ok":true}'; fi
'@

$okSteps = '[ { "label": "ok", "command": "cmd /c exit 0" } ]'
$redSteps = '[ { "label": "boom", "command": "cmd /c exit 3" } ]'
$advanceSteps = '[ { "label": "advance", "command": ".agents/advance-main.ps1" } ]'
# Makes a commit on main of the bare origin: the step that moves main after the runner printed its base.
$advanceScript = @'
$o = '@BARE@'
$m = (& git -C $o rev-parse refs/heads/main)
$t = (& git -C $o rev-parse "$m^{tree}")
$c = (& git -C $o -c user.name=mover -c user.email=mover@example.invalid commit-tree $t -p $m -m moved)
& git -C $o update-ref refs/heads/main $c
'@

# The coordinator checkout land-slice.sh runs in.
$null = Invoke-Git $coord -c init.defaultBranch=main init
$null = Invoke-Git $coord config user.name fixture
$null = Invoke-Git $coord config user.email fixture@example.invalid

# A bare origin acme/<Name>.git plus its canonical clone on main holding the runner and the step list.
function New-Repo {
    param([string]$Name, [string]$Steps = $okSteps, [switch]$Advance)
    $bare = Join-Path $remoteDir "acme/$Name.git"
    $work = Join-Path $scratch $Name
    [IO.Directory]::CreateDirectory($bare) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $work '.agents/scripts')) | Out-Null
    $null = Invoke-Git $bare -c init.defaultBranch=main init --bare
    $null = Invoke-Git $work -c init.defaultBranch=main init
    foreach ($setting in 'user.name=fixture', 'user.email=fixture@example.invalid', 'core.autocrlf=false') {
        $key, $value = $setting -split '=', 2
        $null = Invoke-Git $work config $key $value
    }
    foreach ($script in 'run-pr-checks.ps1', 'run-logged.ps1', 'artifacts-root.ps1') {
        Copy-Item -LiteralPath (Join-Path $scriptsDir $script) -Destination (Join-Path $work ".agents/scripts/$script")
    }
    if ($Advance) {
        Write-Lf (Join-Path $work '.agents/advance-main.ps1') $advanceScript.Replace('@BARE@', $bare)
        $Steps = $advanceSteps
    }
    Write-Lf (Join-Path $work '.agents/pr-checks.json') $Steps
    $null = Invoke-Git $work add -A
    $null = Invoke-Git $work commit -m 'fixture'
    $null = Invoke-Git $work remote add origin $bare
    $null = Invoke-Git $work push -q origin main
    [pscustomobject]@{ Name = $Name; Repo = "acme/$Name"; Bare = $bare; Work = $work }
}

# PR number $Num of the repo: a worktree on its own branch one commit ahead of main, pushed, with fake gh state.
function New-Pr {
    param($Fx, [int]$Num)
    $wt = Join-Path $scratch "$($Fx.Name)-pr$Num"
    $null = Invoke-Git $Fx.Work worktree add -q $wt -b "feat$Num"
    Write-Lf (Join-Path $wt "f$Num.txt") "pr $Num`n"
    $null = Invoke-Git $wt add -A
    $null = Invoke-Git $wt commit -m "pr $Num"
    $null = Invoke-Git $wt push -q origin "feat$Num"
    $head = (Invoke-Git $wt rev-parse HEAD) -join ''
    $dir = Join-Path $ghState "pr_acme_$($Fx.Name)_$Num"
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    Write-Lf (Join-Path $dir 'head') $head
    Write-Lf (Join-Path $dir 'state') 'OPEN'
    Write-Lf (Join-Path $dir 'origin') $Fx.Bare.Replace('\', '/')
    [pscustomobject]@{ Ref = "acme/$($Fx.Name)#$Num"; Repo = "acme/$($Fx.Name)"; Wt = $wt; Head = $head; Dir = $dir; Num = $Num }
}

function Get-OriginMain {
    param($Fx)
    (Invoke-Git $Fx.Bare rev-parse refs/heads/main) -join ''
}

function Get-LockDir {
    param($Pr)
    Join-Path (Split-Path -Parent (& (Join-Path $scriptsDir 'artifacts-root.ps1') -RepoRoot $Pr.Wt | Select-Object -Last 1)) 'land-slice.lock'
}

# A lock folder as a land-slice.sh run of process $OwnerPid would hold it.
function New-Lock {
    param([string]$Dir, [int]$OwnerPid)
    [IO.Directory]::CreateDirectory($Dir) | Out-Null
    Write-Lf (Join-Path $Dir 'owner') "pid=$OwnerPid`nstarted=2026-01-01T00:00:00Z`nhost=test`nprs=planted#1`n"
}

# One land-slice.sh call from the coordinator checkout; $Prs are New-Pr results.
function Invoke-Land {
    param([object[]]$Prs, [switch]$DryRun)
    Remove-Item -LiteralPath (Join-Path $ghState 'calls.log') -Force -ErrorAction SilentlyContinue
    Write-Lf (Join-Path $ghState 'issue_state') 'OPEN'
    Write-Lf (Join-Path $ghState 'issue_body') "- [ ] S1 Test`n"
    $argv = @($landScript, '--parent', 'acme/parent#1', '--slice', 'S1 Test', '--report', 'report.md', '--clean', $landScripts)
    foreach ($pr in $Prs) { $argv += '--pr'; $argv += "$($pr.Ref):$($pr.Wt.Replace('\', '/'))" }
    if ($DryRun) { $argv += '--dry-run' }
    $ErrorActionPreference = 'Continue'
    Push-Location $coord
    try { $out = @(& $bash @argv 2>&1 | ForEach-Object { "$_" }); $code = $LASTEXITCODE }
    finally { Pop-Location; $ErrorActionPreference = 'Stop' }
    $calls = Join-Path $ghState 'calls.log'
    [pscustomobject]@{
        Code  = $code
        Out   = $out -join "`n"
        Calls = @(if (Test-Path -LiteralPath $calls) { Get-Content -LiteralPath $calls })
        Body  = [IO.File]::ReadAllText((Join-Path $ghState 'issue_body'))
    }
}

function Get-Merges { param($R) , @($R.Calls | Where-Object { $_ -match '^gh pr merge ' }) }

# Problems common to a refused run: exit 1, nothing ticked, no card, no comment; -NoMerge also wants no
# ready or merge call.
function Test-Refused {
    param($R, [switch]$NoMerge)
    if ($R.Code -ne 1) { "exit $($R.Code), expected 1" }
    $pattern = if ($NoMerge) { '^gh pr (ready|merge) |^orca worktree set |^gh issue (edit|comment) ' } else { '^orca worktree set |^gh issue (edit|comment) ' }
    if (@($R.Calls | Where-Object { $_ -match $pattern }).Count -gt 0) { "a forbidden call was made: $($R.Calls -join ' | ')" }
    if ($R.Body -notmatch '- \[ \] S1 Test') { "the checklist changed: $($R.Body)" }
}

$state = @{}
$cases = @(
    @{
        Name = '(a) main unchanged: merged, and the merge call carries --match-head-commit with the checked head'
        Run = {
            $fx = New-Repo 'ra'; $pr = New-Pr $fx 1; $before = Get-OriginMain $fx
            $r = Invoke-Land @($pr)
            $merges = Get-Merges $r
            if ($r.Code -ne 0) { "exit $($r.Code), expected 0: $($r.Out)" }
            if ($merges.Count -ne 1) { "$($merges.Count) merge calls, expected 1" }
            elseif (-not $merges[0].EndsWith("--match-head-commit $($pr.Head)")) { "merge call lacks --match-head-commit $($pr.Head): $($merges[0])" }
            if ((Get-OriginMain $fx) -eq $before) { 'main of the origin did not move' }
            if ($r.Out -notmatch 'acme/ra #1 MERGED main') { "no MERGED line: $($r.Out)" }
            if ($r.Body -notmatch '- \[x\] S1 Test') { "checklist not ticked: $($r.Body)" }
            if (Test-Path -LiteralPath (Get-LockDir $pr)) { 'a lock folder was left' }
        }
    },
    @{
        Name = '(b) main moves after the runner RESULT: no merge call, the refusal names both SHAs, exit 1, nothing ticked'
        Run = {
            $fx = New-Repo 'rb' -Advance; $pr = New-Pr $fx 1; $before = Get-OriginMain $fx
            $r = Invoke-Land @($pr)
            $after = Get-OriginMain $fx
            Test-Refused $r -NoMerge
            if ($after -eq $before) { 'the check step did not move main' }
            $want = "refusing to merge acme/rb#1: main moved from $($before.Substring(0, 12)) to $($after.Substring(0, 12)) after the checks; merge origin/main into the branch and land again"
            if (-not $r.Out.Contains($want)) { "no refusal '$want' in: $($r.Out)" }
            if ($r.Out -notmatch 'checks acme/rb#1: pass') { "the checks did not pass first: $($r.Out)" }
            $state.LockAfterB = Test-Path -LiteralPath (Get-LockDir $pr)
        }
    },
    @{
        Name = '(c) two repositories, main moves in one: the other merges, the moved one is refused, exit 1, nothing ticked'
        Run = {
            $moved = New-Repo 'rc1' -Advance; $movedPr = New-Pr $moved 1
            $quiet = New-Repo 'rc2'; $quietPr = New-Pr $quiet 2; $quietBefore = Get-OriginMain $quiet
            $r = Invoke-Land @($movedPr, $quietPr)
            $merges = Get-Merges $r
            if ($r.Code -ne 1) { "exit $($r.Code), expected 1" }
            if ($merges.Count -ne 1 -or $merges[0] -notmatch '^gh pr merge 2 --repo acme/rc2 ') { "merge calls: $($merges -join ' | ')" }
            if ((Get-OriginMain $quiet) -eq $quietBefore) { 'the unmoved repo did not merge' }
            if ($r.Out -notmatch 'refusing to merge acme/rc1#1: main moved from [0-9a-f]{12} to [0-9a-f]{12} after the checks') { "no refusal of rc1: $($r.Out)" }
            if ($r.Body -notmatch '- \[ \] S1 Test') { "the checklist was ticked: $($r.Body)" }
            if (@($r.Calls | Where-Object { $_ -match '^gh issue (edit|comment) ' }).Count -gt 0) { 'tick or comment call made' }
            if (@($r.Calls | Where-Object { $_ -match '^orca worktree set .*rc1-pr1' }).Count -gt 0) { 'the refused repo got a card update' }
            if (-not (@($r.Calls | Where-Object { $_ -match '^orca worktree set .*rc2-pr2' }).Count)) { 'the merged repo got no card update' }
        }
    },
    @{
        Name = '(d) two PRs of one repository: both merge, the first merge of the call is not "moved"'
        Run = {
            $fx = New-Repo 'rd'; $pr1 = New-Pr $fx 1; $pr2 = New-Pr $fx 2
            $r = Invoke-Land @($pr1, $pr2)
            $merges = Get-Merges $r
            if ($r.Code -ne 0) { "exit $($r.Code), expected 0: $($r.Out)" }
            if ($merges.Count -ne 2) { "$($merges.Count) merge calls, expected 2" }
            if ($r.Out -match 'main moved') { "a refusal appeared: $($r.Out)" }
            $tip = Get-OriginMain $fx
            $parent = (Invoke-Git $fx.Bare rev-parse "$tip^") -join ''
            if ($parent -ne [IO.File]::ReadAllText((Join-Path $pr1.Dir 'merge')).Trim()) { 'the second merge is not on top of the first' }
            if ($r.Body -notmatch '- \[x\] S1 Test') { "checklist not ticked: $($r.Body)" }
            if (Test-Path -LiteralPath (Get-LockDir $pr1)) { 'a lock folder was left' }
        }
    },
    @{
        Name = '(e) a live process holds the lock of a named repo: refused before any check, the holder pid is named, the other lock is released'
        Run = {
            $free = New-Repo 'ref'; $freePr = New-Pr $free 1
            $held = New-Repo 'reh'; $heldPr = New-Pr $held 1
            $lock = Get-LockDir $heldPr
            New-Lock $lock $PID
            $r = Invoke-Land @($freePr, $heldPr)
            if ($r.Code -ne 1) { "exit $($r.Code), expected 1" }
            if ($r.Out -notmatch "another landing holds acme/reh \(pid $PID, ") { "the holder pid is not named: $($r.Out)" }
            if ($r.Calls.Count -ne 0) { "gh or orca was called: $($r.Calls -join ' | ')" }
            foreach ($p in $freePr, $heldPr) {
                $art = Split-Path -Parent (& (Join-Path $scriptsDir 'artifacts-root.ps1') -RepoRoot $p.Wt | Select-Object -Last 1)
                foreach ($name in 'pr-checks-results', 'test-runner') {
                    if (Get-ChildItem -LiteralPath $art -Recurse -Directory -Filter $name -ErrorAction SilentlyContinue) { "the runner ran for $($p.Ref): $name exists" }
                }
            }
            $state.LockAfterE = [pscustomobject]@{
                FreeGone = -not (Test-Path -LiteralPath (Get-LockDir $freePr))
                Planted = (Test-Path -LiteralPath (Join-Path $lock 'owner')) -and ([IO.File]::ReadAllText((Join-Path $lock 'owner')) -match "pid=$PID`n")
                Entries = @(Get-ChildItem -LiteralPath (Split-Path -Parent $lock) -Filter 'land-slice.lock*').Count
            }
        }
    },
    @{
        Name = '(f) a lock left by a dead process is taken over: the landing proceeds and the output says so'
        Run = {
            $fx = New-Repo 'rf'; $pr = New-Pr $fx 1
            $dead = Start-Process cmd -ArgumentList '/c', 'exit' -PassThru -WindowStyle Hidden
            $dead.WaitForExit()
            New-Lock (Get-LockDir $pr) $dead.Id
            $r = Invoke-Land @($pr)
            if ($r.Code -ne 0) { "exit $($r.Code), expected 0: $($r.Out)" }
            if ($r.Out -notmatch "took over the stale landing lock of acme/rf \(pid $($dead.Id) is gone\)") { "no takeover line: $($r.Out)" }
            if ((Get-Merges $r).Count -ne 1) { 'the PR was not merged' }
            if (Test-Path -LiteralPath (Get-LockDir $pr)) { 'a lock folder was left' }
            if (@(Get-ChildItem -LiteralPath (Split-Path -Parent (Get-LockDir $pr)) -Filter 'land-slice.lock*').Count -gt 0) { 'the stale folder was not removed' }
        }
    },
    @{
        Name = '(g) no lock folder is left after a refusal (b), a refused lock (e) or a red check'
        Run = {
            if ($state.LockAfterB -ne $false) { 'row b left a lock folder' }
            if (-not $state.LockAfterE.FreeGone) { 'row e left the lock it had taken' }
            if (-not $state.LockAfterE.Planted -or $state.LockAfterE.Entries -ne 1) { "row e did not leave exactly the planted lock: $($state.LockAfterE | Out-String)" }
            $fx = New-Repo 'rg' -Steps $redSteps; $pr = New-Pr $fx 1
            $r = Invoke-Land @($pr)
            Test-Refused $r -NoMerge
            if ($r.Out -notmatch 'refusing to merge acme/rg#1: RESULT: FAIL') { "no red-check refusal: $($r.Out)" }
            if (Test-Path -LiteralPath (Get-LockDir $pr)) { 'the red check left a lock folder' }
        }
    },
    @{
        Name = '(h) --dry-run takes no lock, makes no merge call and prints the re-check line, with a lock held and with none'
        Run = {
            $fx = New-Repo 'rh'; $pr = New-Pr $fx 1
            $lock = Get-LockDir $pr
            New-Lock $lock $PID
            $r = Invoke-Land @($pr) -DryRun
            if ($r.Code -ne 0) { "held: exit $($r.Code), expected 0: $($r.Out)" }
            if ($r.Out -notmatch "lock of acme/rh held by pid $PID, .* \(dry run goes on\)") { "held: no lock line: $($r.Out)" }
            if ((Get-Merges $r).Count -ne 0) { 'held: a merge call was made' }
            $main12 = (Get-OriginMain $fx).Substring(0, 12)
            if ($r.Out -notmatch "DRY: main of acme/rh is $main12, checks ran on ${main12}: would merge") { "held: no re-check line: $($r.Out)" }
            if (@(Get-ChildItem -LiteralPath (Split-Path -Parent $lock) -Filter 'land-slice.lock*').Count -ne 1) { 'held: the dry run changed the lock folders' }
            Remove-Item -LiteralPath (Join-Path $lock 'owner'); Remove-Item -LiteralPath $lock
            $moving = New-Repo 'rh2' -Advance; $movingPr = New-Pr $moving 1; $before = (Get-OriginMain $moving).Substring(0, 12)
            $r = Invoke-Land @($movingPr) -DryRun
            if ($r.Code -ne 0) { "free: exit $($r.Code), expected 0: $($r.Out)" }
            if (Test-Path -LiteralPath (Get-LockDir $movingPr)) { 'free: the dry run created a lock' }
            if ((Get-Merges $r).Count -ne 0) { 'free: a merge call was made' }
            if ($r.Out -notmatch "DRY: main of acme/rh2 is [0-9a-f]{12}, checks ran on ${before}: would refuse") { "free: no would-refuse line: $($r.Out)" }
        }
    },
    @{
        Name = '(i) gh refusing the merge because the head moved is reported as a moved head, exit 1, nothing ticked'
        Run = {
            $fx = New-Repo 'ri1'; $pr = New-Pr $fx 1
            Write-Lf (Join-Path $pr.Dir 'refuse-head') 'x'
            $r = Invoke-Land @($pr)
            Test-Refused $r | ForEach-Object { "message variant: $_" }
            if (@($r.Calls | Where-Object { $_ -match '^gh pr merge ' }).Count -ne 1) { 'message variant: no merge call' }
            if (-not $r.Out.Contains("refusing to merge acme/ri1#1: the PR head moved from $($pr.Head.Substring(0, 12)) to a newer commit after the checks; land again")) { "message variant: no moved-head line: $($r.Out)" }
            if (Test-Path -LiteralPath (Get-LockDir $pr)) { 'message variant: a lock folder was left' }
            $fx = New-Repo 'ri2'; $pr = New-Pr $fx 1
            Write-Lf (Join-Path $pr.Dir 'head-moves-to') ('b' * 40)
            $r = Invoke-Land @($pr)
            Test-Refused $r | ForEach-Object { "head variant: $_" }
            if (-not $r.Out.Contains("refusing to merge acme/ri2#1: the PR head moved from $($pr.Head.Substring(0, 12)) to bbbbbbbbbbbb after the checks; land again")) { "head variant: no moved-head line: $($r.Out)" }
            $fx = New-Repo 'ri3'; $pr = New-Pr $fx 1
            Write-Lf (Join-Path $pr.Dir 'refuse-head') 'x'
            Write-Lf (Join-Path $pr.Dir 'merged-after-refuse') 'x'
            $r = Invoke-Land @($pr)
            Test-Refused $r | ForEach-Object { "merged-by-someone-else variant: $_" }
            if (@($r.Calls | Where-Object { $_ -match '^clean-artifacts ' }).Count -gt 0) { 'merged-by-someone-else variant: the PR was cleaned up' }
            if (-not $r.Out.Contains("refusing to merge acme/ri3#1: the PR head moved")) { "merged-by-someone-else variant: no moved-head line: $($r.Out)" }
            if (Test-Path -LiteralPath (Get-LockDir $pr)) { 'merged-by-someone-else variant: a lock folder was left' }
        }
    },
    @{
        Name = '(j) a lock folder without a readable owner is stale: an empty folder is replaced, one with an empty owner file is taken over and the output says so'
        Run = {
            $fx = New-Repo 'rj1'; $pr = New-Pr $fx 1
            [IO.Directory]::CreateDirectory((Get-LockDir $pr)) | Out-Null
            $r = Invoke-Land @($pr)
            if ($r.Code -ne 0) { "empty folder: exit $($r.Code), expected 0: $($r.Out)" }
            if ((Get-Merges $r).Count -ne 1) { 'empty folder: the PR was not merged' }
            if (@(Get-ChildItem -LiteralPath (Split-Path -Parent (Get-LockDir $pr)) -Filter 'land-slice.lock*').Count -gt 0) { 'empty folder: a lock folder was left' }
            $fx = New-Repo 'rj2'; $pr = New-Pr $fx 1
            [IO.Directory]::CreateDirectory((Get-LockDir $pr)) | Out-Null
            Write-Lf (Join-Path (Get-LockDir $pr) 'owner') ''
            $r = Invoke-Land @($pr)
            if ($r.Code -ne 0) { "empty owner: exit $($r.Code), expected 0: $($r.Out)" }
            if ($r.Out -notmatch 'took over the stale landing lock of acme/rj2 \(its owner file was missing or unreadable\)') { "empty owner: no takeover line: $($r.Out)" }
            if ((Get-Merges $r).Count -ne 1) { 'empty owner: the PR was not merged' }
            if (@(Get-ChildItem -LiteralPath (Split-Path -Parent (Get-LockDir $pr)) -Filter 'land-slice.lock*').Count -gt 0) { 'empty owner: a lock folder was left' }
        }
    },
    @{
        Name = '(k) a takeover mutex older than a minute whose owner is alive is not expired: the stale lock stays, the run refuses before any check'
        Run = {
            $fx = New-Repo 'rk'; $pr = New-Pr $fx 1
            $lock = Get-LockDir $pr
            $dead = Start-Process cmd -ArgumentList '/c', 'exit' -PassThru -WindowStyle Hidden
            $dead.WaitForExit()
            New-Lock $lock $dead.Id
            New-Lock "$lock.takeover" $PID
            (Get-Item -LiteralPath "$lock.takeover").LastWriteTime = (Get-Date).AddMinutes(-5)
            $r = Invoke-Land @($pr)
            if ($r.Code -ne 1) { "exit $($r.Code), expected 1: $($r.Out)" }
            if ($r.Out -notmatch 'refusing to land: another landing holds acme/rk') { "no refusal: $($r.Out)" }
            if ($r.Out -match 'took over') { "the stale lock was taken over: $($r.Out)" }
            if ($r.Calls.Count -ne 0) { "gh or orca was called: $($r.Calls -join ' | ')" }
            $owner = Join-Path $lock 'owner'
            if (-not (Test-Path -LiteralPath $owner) -or [IO.File]::ReadAllText($owner) -notmatch "pid=$($dead.Id)`n") { 'the stale lock was removed or changed' }
            $mutexOwner = Join-Path "$lock.takeover" 'owner'
            if (-not (Test-Path -LiteralPath $mutexOwner) -or [IO.File]::ReadAllText($mutexOwner) -notmatch "pid=$PID`n") { 'the live takeover mutex was removed or changed' }
            $entries = @(Get-ChildItem -LiteralPath (Split-Path -Parent $lock) -Filter 'land-slice.lock*')
            if ($entries.Count -ne 2) { "expected the planted lock and mutex only: $($entries.Name -join ', ')" }
        }
    }
)

$failed = 0
$watch = [Diagnostics.Stopwatch]::StartNew()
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
finally {
    $env:Y4NGZ_ARTIFACTS_ROOT = $saved.Root
    $env:LAND_SLICE_REMOTE = $saved.Remote
    $env:GH_STATE = $saved.State
    $env:PATH = $saved.Path
}

Write-Output "Land slice: $($cases.Count - $failed) passed, $failed failed in $([int]$watch.Elapsed.TotalSeconds) s."
if ($failed -gt 0) { exit 1 }
