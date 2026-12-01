[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$bootstrap = Join-Path $repoRoot '.agents/scripts/bootstrap.ps1'
$skillSync = Join-Path $repoRoot '.agents/scripts/sync-skills.ps1'
$testParent = Join-Path $repoRoot '.agents/local'
$fixture = Join-Path $testParent ('bootstrap-check-' + [guid]::NewGuid().ToString('N'))
$canonical = Join-Path $fixture 'canonical repo'
$worktree = Join-Path $fixture 'linked worktree'
$utf8 = [Text.UTF8Encoding]::new($false)
$passed = 0
$previousSkillLibrary = $env:Y4NGZ_SKILL_LIBRARY
$previousLeaseDir = $env:Y4NGZ_SESSION_LEASE_DIR
# The pin-store rows write outside every worktree, as the hook's real store does.
$pinRoot = Join-Path ([IO.Path]::GetTempPath()) ('y4ngz-pin-check-' + [guid]::NewGuid().ToString('N'))
$hookFailures = [Collections.Generic.List[string]]::new()

function Write-Fixture {
    param([string]$Path, [string]$Content)
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, $Content, $utf8)
}
function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}
function Expect-Failure {
    param([scriptblock]$Action, [string]$MessagePattern)
    $caught = $false
    try { & $Action | Out-Null }
    catch {
        $caught = $true
        if ($_.Exception.Message -notlike $MessagePattern) { throw }
    }
    Assert-True $caught "Expected a failure matching: $MessagePattern"
}
function Pass {
    param([string]$Message)
    $script:passed++
    Write-Output "PASS: $Message"
}
# A refused command writes to stderr and exits 2. Native stderr becomes a
# terminating error under ErrorActionPreference Stop, so relax it here only.
# The oh-my-pi gate is a module, so a driver registers it and replays one bash
# call with CLAUDE_PROJECT_DIR as the session directory, as Claude Code does.
# Both gates see the same session id, as a per-conversation grant may be scoped to one.
# Windows PowerShell wraps native stderr redirected to a file at the console
# width, splitting long paths, so the message is taken from the merged
# stream's error records, one per stderr line.
function Invoke-Gate {
    param([string]$GatePath, [string]$Command)
    $ErrorActionPreference = 'Continue'
    if ($GatePath.EndsWith('.ts')) {
        $payload = @{ hook = $GatePath; cwd = $env:CLAUDE_PROJECT_DIR; command = $Command; sessionId = 'fixture-session' } | ConvertTo-Json -Compress
        $all = @($payload | & bun $script:ompDriver 2>&1)
    }
    else {
        $payload = @{ session_id = 'fixture-session'; tool_input = @{ command = $Command } } | ConvertTo-Json -Compress -Depth 4
        $all = @($payload | & node $GatePath 2>&1)
    }
    $code = $LASTEXITCODE
    $text = @($all | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { $_.ToString() }) -join "`n"
    return [pscustomobject]@{ Code = $code; Message = $text }
}

# The account-split, handoff and wait-gate hooks are
# modules. A driver imports the real module and returns, as JSON under
# "output", what its exports returned or what a replayed event produced; any
# error exits nonzero with the message on stderr.
function Invoke-HookDriver {
    param([string]$Hook, [string]$Body)
    $ErrorActionPreference = 'Continue'
    $errorFile = Join-Path $fixture 'hook-driver-stderr.txt'
    $payload = '{"hook":' + (ConvertTo-Json -InputObject $Hook -Compress) + ',' + $Body + '}'
    $out = $payload | & bun $script:hookDriver 2>$errorFile
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Hook) driver failed: $(Get-Content -LiteralPath $errorFile -Raw)" }
    return (($out -join "`n") | ConvertFrom-Json)
}
# Hook and harness-render rows are independent: each reports its own failure
# and the block fails once at its end, so one broken rule shows every row that catches it.
function Invoke-HookRow {
    param([string]$Name, [scriptblock]$Body)
    try {
        & $Body
        Pass $Name
    }
    catch {
        $script:hookFailures.Add($Name)
        Write-Output "FAIL: $Name -- $($_.Exception.Message)"
    }
}

try {
    [IO.Directory]::CreateDirectory($canonical) | Out-Null
    # No audit or gate call in this run may read or delete a real session lease.
    $env:Y4NGZ_SESSION_LEASE_DIR = Join-Path $fixture 'session leases'
    [IO.Directory]::CreateDirectory($env:Y4NGZ_SESSION_LEASE_DIR) | Out-Null
    & git init --quiet $canonical
    if ($LASTEXITCODE -ne 0) { throw 'Fixture git init failed.' }
    # An isolated unborn fixture branch; no commits or real project worktree changes.
    & git -C $canonical worktree add --quiet --orphan -b bootstrap-fixture $worktree
    if ($LASTEXITCODE -ne 0) { throw 'Fixture linked worktree creation failed.' }
    Write-Fixture (Join-Path $worktree 'Y4NGZCompany.slnx') '<Solution />'
    Write-Fixture (Join-Path $worktree 'src/Y4NGZShipSystems/assets/runtime-bundles.txt') ''
    $refs = Join-Path $fixture 'references'
    Write-Fixture (Join-Path $refs 'game/Assembly-CSharp.dll') 'reference existence fixture'
    Write-Fixture (Join-Path $refs 'bepinex/BepInEx.dll') 'reference existence fixture'
    $gameXml = [Security.SecurityElement]::Escape((Join-Path $refs 'game'))
    $bepinexXml = [Security.SecurityElement]::Escape((Join-Path $refs 'bepinex'))
    $profileXml = [Security.SecurityElement]::Escape((Join-Path $fixture 'profile'))
    Write-Fixture (Join-Path $worktree 'src/Y4NGZCompany/Y4NGZCompany.csproj') "<Project><PropertyGroup><GameManagedDir>$gameXml</GameManagedDir><BepInExCore>$bepinexXml</BepInExCore><TestProfileRoot>$profileXml</TestProfileRoot></PropertyGroup></Project>"
    foreach ($name in @('build-and-deploy', 'implementation-pass', 'thunderstore-release')) {
        Write-Fixture (Join-Path $worktree ".claude/skills/$name/SKILL.md") "---`nname: $name`ndescription: Fixture`n---`n"
    }
    foreach ($name in @('lgucontracts.bundle', 'bundy.bundle', 'blacksite-ship.bundle', 'blacksite-equipment.bundle')) {
        Write-Fixture (Join-Path $canonical "runtime-assets/$name") "canonical $name"
    }
    # The fixture syncs against a throwaway library, never the workspace one.
    $env:Y4NGZ_SKILL_LIBRARY = Join-Path $fixture 'skill library'
    & $bootstrap -RepoRoot $worktree -SkipRestore | Out-Null
    $stampPath = Join-Path $worktree '.agents/local/setup.json'
    $stamp = Get-Content -LiteralPath $stampPath -Raw | ConvertFrom-Json
    Assert-True ($stamp.canonicalRepo -eq $canonical) 'Linked worktree did not resolve the canonical Git checkout.'
    Assert-True ($stamp.assets.Count -eq 4) 'Not all ignored bundles were prepared.'
    foreach ($asset in $stamp.assets) {
        Assert-True ($asset.origin -eq 'copied-from-canonical') 'Missing bundle was not copied.'
        Assert-True ($asset.sha256 -eq (Get-FileHash -LiteralPath (Join-Path $canonical "runtime-assets/$($asset.name)")).Hash) 'Copied bundle hash differs.'
    }
    Pass 'Linked worktree resolves the canonical checkout and copies all four bundles with matching hashes.'

    foreach ($localFile in @('AGENTS.md', 'CLAUDE.md', '.agents/local/setup.json', '.agents/skills')) {
        & git -C $worktree check-ignore -q -- $localFile
        Assert-True ($LASTEXITCODE -eq 0) "Local artifact is not excluded: $localFile"
    }
    $checkWarnings = @(& $skillSync -RepoRoot $worktree -Check 3>&1 | Where-Object { $_ -is [Management.Automation.WarningRecord] })
    Assert-True ($checkWarnings.Count -eq 0) "Skill check warned: $($checkWarnings -join ' | ')"
    Assert-True ((Get-Content -LiteralPath (Join-Path $worktree 'CLAUDE.md') -First 1) -eq '@AGENTS.md') 'Claude import is missing.'
    Pass 'Local instructions are excluded and both provider discovery paths resolve the same skills; scripts absent on both sides are not conflicts.'

    $renderedAgents = [IO.File]::ReadAllText((Join-Path $worktree 'AGENTS.md')) -replace '\s+', ' '
    Assert-True ($renderedAgents.Contains('Not verified in game')) 'The rendered AGENTS.md lacks the in-game proof default: Not verified in game.'
    Assert-True (-not $renderedAgents.Contains('In-game proof goes through the LC Pilot')) 'The rendered AGENTS.md still says in-game proof goes through the LC Pilot.'
    Pass 'The rendered AGENTS.md reports unverified in-game behaviour by default and no longer routes in-game proof through the LC Pilot.'

    $candidate = Join-Path $worktree 'runtime-assets/bundy.bundle'
    Write-Fixture $candidate 'candidate unique to the worktree'
    $hash = (Get-FileHash -LiteralPath $candidate).Hash
    & $bootstrap -RepoRoot $worktree -SkipRestore | Out-Null
    Assert-True ((Get-FileHash -LiteralPath $candidate).Hash -eq $hash) 'Rerun overwrote a candidate.'
    Assert-True ((Get-Content -LiteralPath (Join-Path $canonical 'runtime-assets/bundy.bundle') -Raw) -eq 'canonical bundy.bundle') 'Candidate change leaked into the canonical checkout.'
    Pass 'Reruns preserve worktree candidates and do not mutate the canonical assets.'

    Remove-Item -LiteralPath (Join-Path $worktree 'runtime-assets/blacksite-ship.bundle')
    Remove-Item -LiteralPath (Join-Path $canonical 'runtime-assets/blacksite-ship.bundle')
    Expect-Failure { & $bootstrap -RepoRoot $worktree -SkipRestore } '*Missing blacksite-ship.bundle*'
    Assert-True (-not (Test-Path -LiteralPath $stampPath)) 'Failed setup retained a stale success stamp.'
    Pass 'A missing required bundle blocks setup and invalidates previous readiness evidence.'

    Write-Fixture (Join-Path $worktree 'AGENTS.md') '# Independently authored instructions'
    Expect-Failure { & $bootstrap -RepoRoot $worktree -InstructionsOnly } '*Unmanaged*'
    Assert-True ((Get-Content -LiteralPath (Join-Path $worktree 'AGENTS.md') -Raw) -eq '# Independently authored instructions') 'Unmanaged instructions were overwritten.'
    Pass 'Unmanaged instructions are preserved and require deliberate reconciliation.'

    $link = Join-Path $worktree '.agents/skills'
    # Directory.Delete without recursion removes only this fixture junction.
    [IO.Directory]::Delete($link)
    Write-Fixture (Join-Path $link 'keep.txt') 'independent directory'
    Expect-Failure { & $skillSync -RepoRoot $worktree } '*refusing to overwrite*'
    Assert-True (Test-Path -LiteralPath (Join-Path $link 'keep.txt')) 'Independent skills were removed.'
    Pass 'Skill setup refuses to replace an independent directory.'

    # Fixture repositories share one library; each worktree keeps its own sync
    # baseline, keyed by its folder, so the fixture repos need no git init.
    $env:Y4NGZ_SKILL_LIBRARY = Join-Path $fixture 'sync library'
    $libSkill = Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/shared-skill/SKILL.md'
    $skillBody = { param([string]$Version) "---`nname: shared-skill`ndescription: Fixture`n---`n$Version`n" }
    $syncRepo = @{}
    foreach ($name in @('repo-a', 'repo-b', 'repo-c', 'repo-d')) { $syncRepo[$name] = Join-Path $fixture $name }
    foreach ($name in @('repo-a', 'repo-b', 'repo-c')) {
        Write-Fixture (Join-Path $syncRepo[$name] '.claude/skills/shared-skill/SKILL.md') (& $skillBody 'v1')
    }
    $repoSkill = { param([string]$Name) Get-Content -LiteralPath (Join-Path $syncRepo[$Name] '.claude/skills/shared-skill/SKILL.md') -Raw }
    $syncSummary = { param([object[]]$Output) [string](@($Output | Where-Object { $_ -is [string] -and $_ -like 'Skill library *' }) -join "`n") }
    $stateKeys = { @((Get-Content -LiteralPath (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/.sync.json') -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object Name | Sort-Object) -join ',' }
    $expectedKeys = { param([string[]]$Names) @($Names | ForEach-Object { 'worktree:' + $syncRepo[$_].TrimEnd('\', '/') } | Sort-Object) -join ',' }
    foreach ($name in @('repo-a', 'repo-b', 'repo-c')) { & $skillSync -RepoRoot $syncRepo[$name] | Out-Null }
    Write-Fixture (Join-Path $syncRepo['repo-a'] '.claude/skills/shared-skill/SKILL.md') (& $skillBody 'v2')
    $out = @(& $skillSync -RepoRoot $syncRepo['repo-a'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('pushed 1 (skills/shared-skill)')) "Edited skill was not pushed: $(& $syncSummary $out)"
    $out = @(& $skillSync -RepoRoot $syncRepo['repo-b'] 3>&1)
    Assert-True ((& $repoSkill 'repo-b') -eq (& $skillBody 'v2')) 'Library edit did not reach another repo.'
    Assert-True ((& $syncSummary $out).Contains('pulled 1 (skills/shared-skill)')) "Pull was not reported: $(& $syncSummary $out)"
    Pass 'A skill edited in one repo propagates through the library to another repo.'

    # repo-d is a new worktree holding the same v1 content repo-c had before it synced.
    $repoDSkill = Join-Path $syncRepo['repo-d'] '.claude/skills/shared-skill/SKILL.md'
    [IO.Directory]::CreateDirectory((Split-Path -Parent $repoDSkill)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $syncRepo['repo-c'] '.claude/skills/shared-skill/SKILL.md') -Destination $repoDSkill
    $out = @(& $skillSync -RepoRoot $syncRepo['repo-c'] 3>&1)
    Assert-True ((Get-Content -LiteralPath $libSkill -Raw) -eq (& $skillBody 'v2')) 'A stale repo copy overwrote the library.'
    Assert-True ((& $repoSkill 'repo-c') -eq (& $skillBody 'v2')) 'A stale repo copy was not updated.'
    Assert-True ((& $syncSummary $out).Contains('pulled 1 (skills/shared-skill); pushed 0 ()')) "Stale copy was not pulled: $(& $syncSummary $out)"
    Pass 'An unedited stale copy is pulled from the library, not pushed over it.'

    $out = @(& $skillSync -RepoRoot $syncRepo['repo-d'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('pulled 0 (); pushed 0 (); conflicts 1 (skills/shared-skill)')) "Fresh worktree copy was not a conflict: $(& $syncSummary $out)"
    Assert-True ((Get-Content -LiteralPath $libSkill -Raw) -eq (& $skillBody 'v2')) 'A fresh worktree pushed its older copy over the library.'
    Assert-True ((& $repoSkill 'repo-d') -eq (& $skillBody 'v1')) 'A fresh worktree copy was overwritten on conflict.'
    Pass 'A fresh worktree with an older copy and no baseline never pushes it over the library.'

    Write-Fixture (Join-Path $syncRepo['repo-b'] '.claude/skills/shared-skill/SKILL.md') (& $skillBody 'v3')
    Write-Fixture (Join-Path $syncRepo['repo-a'] '.claude/skills/shared-skill/SKILL.md') (& $skillBody 'v4')
    & $skillSync -RepoRoot $syncRepo['repo-a'] | Out-Null
    Expect-Failure { & $skillSync -RepoRoot $syncRepo['repo-b'] -Check 3>$null } '*shared-skill*'
    Assert-True ((& $repoSkill 'repo-b') -eq (& $skillBody 'v3')) 'Conflict check changed the repo copy.'
    Assert-True ((Get-Content -LiteralPath $libSkill -Raw) -eq (& $skillBody 'v4')) 'Conflict check changed the library copy.'
    $out = @(& $skillSync -RepoRoot $syncRepo['repo-b'] 3>&1)
    $conflictWarnings = @($out | Where-Object { $_ -is [Management.Automation.WarningRecord] })
    Assert-True ($conflictWarnings.Count -eq 1 -and $conflictWarnings[0].Message -like '*shared-skill*') "Conflict was not warned once: $($conflictWarnings -join ' | ')"
    Assert-True ((& $repoSkill 'repo-b') -eq (& $skillBody 'v3')) 'Conflict sync changed the repo copy.'
    Assert-True ((Get-Content -LiteralPath $libSkill -Raw) -eq (& $skillBody 'v4')) 'Conflict sync changed the library copy.'
    Assert-True ((& $stateKeys) -eq (& $expectedKeys @('repo-a', 'repo-b', 'repo-c', 'repo-d'))) "Sync state holds keys other than per-worktree baselines: $(& $stateKeys)"
    # Directory.Delete without recursion removes only this fixture junction.
    [IO.Directory]::Delete((Join-Path $syncRepo['repo-d'] '.agents/skills'))
    Remove-Item -LiteralPath $syncRepo['repo-d'] -Recurse -Force
    & $skillSync -RepoRoot $syncRepo['repo-a'] | Out-Null
    Assert-True ((& $stateKeys) -eq (& $expectedKeys @('repo-a', 'repo-b', 'repo-c'))) "Sync state kept a removed worktree's baseline: $(& $stateKeys)"
    Pass 'A skill changed in a repo and in the library fails the check by name and copies nothing on a plain sync; the sync state holds only per-worktree baselines and drops a removed worktree.'

    # Real git repos in a fresh library: with no baseline, the repo's own
    # history decides. A fresh worktree of a repo is a clone of it.
    $env:Y4NGZ_SKILL_LIBRARY = Join-Path $fixture 'history library'
    $historySkill = Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/shared-skill/SKILL.md'
    $text = { param([string]$Path) (Get-Content -LiteralPath $Path -Raw).Replace("`r`n", "`n") }
    $gitSkill = { param([string]$Name) & $text (Join-Path $syncRepo[$Name] '.claude/skills/shared-skill/SKILL.md') }
    $writeSkill = { param([string]$Name, [string]$Version) Write-Fixture (Join-Path $syncRepo[$Name] '.claude/skills/shared-skill/SKILL.md') (& $skillBody $Version) }
    $commitSkill = {
        param([string]$Name, [string]$Version)
        & $writeSkill $Name $Version
        & git -C $syncRepo[$Name] -c core.safecrlf=false add -A -- .claude
        & git -C $syncRepo[$Name] -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false commit --quiet -m $Version
        if ($LASTEXITCODE -ne 0) { throw "Fixture commit failed: $Name $Version" }
    }
    $newGitRepo = {
        param([string]$Name, [string]$Version)
        $syncRepo[$Name] = Join-Path $fixture $Name
        & git init --quiet -b main $syncRepo[$Name]
        if ($LASTEXITCODE -ne 0) { throw "Fixture git init failed: $Name" }
        & $commitSkill $Name $Version
    }
    $cloneRepo = {
        param([string]$From, [string]$Name)
        $syncRepo[$Name] = Join-Path $fixture $Name
        & git clone --quiet $syncRepo[$From] $syncRepo[$Name]
        if ($LASTEXITCODE -ne 0) { throw "Fixture clone failed: $Name" }
    }
    # -Check throws on any pending copy; keep what it printed before throwing.
    $checkRun = {
        param([string]$Name)
        $seen = [Collections.Generic.List[object]]::new()
        $thrown = ''
        try { & $skillSync -RepoRoot $syncRepo[$Name] -Check 3>&1 | ForEach-Object { $seen.Add($_) } }
        catch { $thrown = $_.Exception.Message }
        [pscustomobject]@{ Summary = (& $syncSummary $seen.ToArray()); Thrown = $thrown }
    }

    & $newGitRepo 'git-a' 'v1'
    & $skillSync -RepoRoot $syncRepo['git-a'] | Out-Null
    & $newGitRepo 'git-b' 'v1'
    & $skillSync -RepoRoot $syncRepo['git-b'] | Out-Null
    & $commitSkill 'git-a' 'v2'
    $out = @(& $skillSync -RepoRoot $syncRepo['git-a'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('pushed 1 (skills/shared-skill)')) "Committed edit was not pushed: $(& $syncSummary $out)"
    & $cloneRepo 'git-b' 'git-b2'
    $out = @(& $skillSync -RepoRoot $syncRepo['git-b2'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('pulled 1 (skills/shared-skill (history)); pushed 0 ()')) "A fresh worktree did not pull a library edit its history never had: $(& $syncSummary $out)"
    Assert-True ((& $gitSkill 'git-b2') -eq (& $skillBody 'v2')) 'A fresh worktree copy was not updated from the library.'
    Assert-True ((& $text $historySkill) -eq (& $skillBody 'v2')) 'A fresh worktree changed the library it pulled from.'
    Pass 'A fresh worktree of another repo with a clean committed copy pulls a library edit its git history never held.'

    & $commitSkill 'git-a' 'v3'
    & $cloneRepo 'git-a' 'git-a2'
    $out = @(& $skillSync -RepoRoot $syncRepo['git-a2'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('pulled 0 (); pushed 1 (skills/shared-skill (history))')) "A fresh worktree did not push past a library version its history holds: $(& $syncSummary $out)"
    Assert-True ((& $text $historySkill) -eq (& $skillBody 'v3')) 'The library kept a version the repo had moved past.'
    Assert-True ((& $gitSkill 'git-a2') -eq (& $skillBody 'v3')) 'A fresh worktree copy was reverted to an older library version.'
    Pass 'A fresh worktree whose history holds the library version pushes its newer commit and is never reverted.'

    & $cloneRepo 'git-b' 'git-b3'
    $control = & $checkRun 'git-b3'
    Assert-True ($control.Thrown -like '*run .agents/scripts/sync-skills.ps1*' -and $control.Summary.Contains('would pull 1 (skills/shared-skill (history))')) "A clean fresh worktree was not due a history pull: $($control.Summary) $($control.Thrown)"
    & $writeSkill 'git-b3' 'v1 local'
    $out = @(& $skillSync -RepoRoot $syncRepo['git-b3'] 3>&1)
    $historyWarnings = @($out | Where-Object { $_ -is [Management.Automation.WarningRecord] })
    Assert-True ((& $syncSummary $out).Contains('conflicts 1 (skills/shared-skill)')) "An uncommitted edit with no baseline was not a conflict: $(& $syncSummary $out)"
    Assert-True ($historyWarnings.Count -eq 1) "The conflict was not warned once: $($historyWarnings -join ' | ')"
    Assert-True ((& $gitSkill 'git-b3') -eq (& $skillBody 'v1 local')) 'An uncommitted edit was overwritten.'
    Assert-True ((& $text $historySkill) -eq (& $skillBody 'v3')) 'An uncommitted edit reached the library.'
    Pass 'An uncommitted edit in a fresh worktree is a conflict even when its clean copy would pull.'

    & $cloneRepo 'git-a' 'git-a3'
    Write-Fixture $historySkill (& $skillBody 'v2')
    $control = & $checkRun 'git-a3'
    Assert-True ($control.Summary.Contains('pushed 1 (skills/shared-skill (history))')) "A clean fresh worktree was not due a history push: $($control.Summary) $($control.Thrown)"
    & $writeSkill 'git-a3' 'v3 local'
    $out = @(& $skillSync -RepoRoot $syncRepo['git-a3'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('conflicts 1 (skills/shared-skill)')) "A dirty copy pushed over an older library version: $(& $syncSummary $out)"
    Assert-True ((& $text $historySkill) -eq (& $skillBody 'v2')) 'A dirty copy reached the library.'
    Assert-True ((& $gitSkill 'git-a3') -eq (& $skillBody 'v3 local')) 'A dirty copy was overwritten.'
    Pass 'An uncommitted edit is a conflict even when the library holds an earlier commit of the repo.'

    # plain-e is no repo of its own; it sits inside this one, which tracks
    # implementation-pass at HEAD, so only the toplevel check stops a pull.
    $syncRepo['plain-e'] = Join-Path $fixture 'plain-e'
    $plainBody = { param([string]$Version) "---`nname: implementation-pass`ndescription: Fixture`n---`n$Version`n" }
    $plainSkill = Join-Path $syncRepo['plain-e'] '.claude/skills/implementation-pass/SKILL.md'
    $plainLibSkill = Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/implementation-pass/SKILL.md'
    Write-Fixture $plainSkill (& $plainBody 'v1')
    & $newGitRepo 'git-e' 'v1'
    Write-Fixture $historySkill (& $skillBody 'v2')
    $control = & $checkRun 'git-e'
    Assert-True ($control.Summary.Contains('would pull 1 (skills/shared-skill (history))')) "A committed copy was not due a history pull: $($control.Summary) $($control.Thrown)"
    Write-Fixture $plainLibSkill (& $plainBody 'v2')
    $out = @(& $skillSync -RepoRoot $syncRepo['plain-e'] 3>&1)
    Assert-True ((& $syncSummary $out).Contains('conflicts 1 (skills/implementation-pass)')) "A folder outside its own git repo was not a conflict: $(& $syncSummary $out)"
    Assert-True ((& $text $plainSkill) -eq (& $plainBody 'v1')) 'A folder outside its own git repo was overwritten.'
    Assert-True ((& $text $plainLibSkill) -eq (& $plainBody 'v2')) 'A folder outside its own git repo changed the library.'
    Pass 'A skills folder that is not the root of its own git repo is a conflict, never a history decision.'

    # A branch behind origin/main: the library already holds main's copy, so
    # the sync leaves the item for the next rebase instead of rewriting a
    # tracked file; a library skill main lacks still arrives.
    $env:Y4NGZ_SKILL_LIBRARY = Join-Path $fixture 'behind library'
    & $newGitRepo 'main-f' 'v1'
    & $cloneRepo 'main-f' 'behind-f'
    & $skillSync -RepoRoot $syncRepo['behind-f'] | Out-Null
    & $commitSkill 'main-f' 'v2'
    & git -C $syncRepo['behind-f'] fetch --quiet origin
    if ($LASTEXITCODE -ne 0) { throw 'Fixture fetch failed: behind-f' }
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/shared-skill/SKILL.md') (& $skillBody 'v2')
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/new-skill/SKILL.md') "---`nname: new-skill`ndescription: Fixture`n---`n"
    $out = @(& $skillSync -RepoRoot $syncRepo['behind-f'] 3>&1)
    $summaryText = & $syncSummary $out
    Assert-True ($summaryText.Contains('pulled 1 (skills/new-skill)') -and $summaryText.Contains('behind-main 1 (skills/shared-skill)')) "A library copy equal to origin/main was not left as behind-main, or a new skill was not pulled: $summaryText"
    Assert-True ((& $gitSkill 'behind-f') -eq (& $skillBody 'v1')) 'A library copy equal to origin/main was written over a branch behind main.'
    Assert-True (Test-Path -LiteralPath (Join-Path $syncRepo['behind-f'] '.claude/skills/new-skill/SKILL.md')) 'A library skill origin/main lacks was not pulled.'
    Pass 'A library item equal to origin/main is left for the rebase and counted behind-main; a skill main lacks is still pulled.'

    # Landed detection. A squash merge leaves the branch's commits off main, so
    # the audit and the branch cleaner compare file content: a fixture origin
    # whose main holds the squash (c1) and later work on the same paths (c2).
    $auditScript = Join-Path $repoRoot '.claude/skills/workspace-audit/workspace-audit.ps1'
    $cleanScript = Join-Path $repoRoot '.agents/scripts/clean-landed-branches.ps1'
    $fixtureGit = {
        param([string]$Dir, [string[]]$GitArgs)
        $ErrorActionPreference = 'Continue'
        $all = @(& git -C $Dir -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false -c core.safecrlf=false @GitArgs 2>&1)
        if ($LASTEXITCODE -ne 0) { throw "Fixture git $($GitArgs -join ' ') failed in ${Dir}: $($all -join ' ')" }
        @($all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { [string]$_ })
    }
    $commitAll = {
        param([string]$Dir, [string]$Message)
        & $fixtureGit $Dir @('add', '-A') | Out-Null
        & $fixtureGit $Dir @('commit', '--quiet', '-m', $Message) | Out-Null
    }
    $norm = { param([string]$Path) [IO.Path]::GetFullPath($Path).TrimEnd('\', '/') }
    $landedOrigin = Join-Path $fixture 'origin.git'
    $landedClone = Join-Path $fixture 'landed repo'
    $detachedWt = Join-Path $fixture 'detached-wt'
    & $fixtureGit $fixture @('init', '--quiet', '--bare', '-b', 'main', $landedOrigin) | Out-Null
    # A forward-slash origin URL gives the audit an owner/repo slug to look up.
    & $fixtureGit $fixture @('clone', '--quiet', ($landedOrigin -replace '\\', '/'), $landedClone) | Out-Null
    & $fixtureGit $landedClone @('symbolic-ref', 'HEAD', 'refs/heads/main') | Out-Null
    foreach ($name in @('a', 'b', 'c')) { Write-Fixture (Join-Path $landedClone "$name.txt") "${name}0" }
    & $commitAll $landedClone 'c0'
    $c0 = @(& $fixtureGit $landedClone @('rev-parse', 'HEAD'))[0]
    & $fixtureGit $landedClone @('push', '--quiet', '-u', 'origin', 'main') | Out-Null
    & $fixtureGit $landedClone @('remote', 'set-head', 'origin', 'main') | Out-Null
    & $fixtureGit $landedClone @('switch', '--quiet', '-c', 'squash-landed', $c0) | Out-Null
    Write-Fixture (Join-Path $landedClone 'a.txt') 'a1'
    Write-Fixture (Join-Path $landedClone 'c.txt') 'c1'
    & $commitAll $landedClone 'squash-landed'
    & $fixtureGit $landedClone @('switch', '--quiet', '-c', 'identical-only', $c0) | Out-Null
    Write-Fixture (Join-Path $landedClone 'a.txt') 'a1'
    & $commitAll $landedClone 'identical-only'
    & $fixtureGit $landedClone @('switch', '--quiet', '-c', 'still-differs', $c0) | Out-Null
    Write-Fixture (Join-Path $landedClone 'd.txt') 'd1'
    & $commitAll $landedClone 'still-differs'
    & $fixtureGit $landedClone @('switch', '--quiet', 'main') | Out-Null
    Write-Fixture (Join-Path $landedClone 'a.txt') 'a1'
    Write-Fixture (Join-Path $landedClone 'c.txt') 'c1'
    & $commitAll $landedClone 'c1 squash of squash-landed'
    Write-Fixture (Join-Path $landedClone 'b.txt') 'b2'
    Write-Fixture (Join-Path $landedClone 'c.txt') 'c2'
    & $commitAll $landedClone 'c2 later work'
    & $fixtureGit $landedClone @('push', '--quiet', 'origin', 'main') | Out-Null
    & $fixtureGit $landedClone @('fetch', '--quiet', 'origin') | Out-Null
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', '--detach', $detachedWt, $c0) | Out-Null

    $mergedStub = {
        param([string]$Slug)
        foreach ($pr in @(@(7, 'squash-landed'), @(8, 'identical-only'), @(9, 'still-differs'), @(10, 'no-remote'))) {
            [pscustomobject]@{ number = $pr[0]; state = 'MERGED'; isDraft = $false; headRefName = $pr[1] }
        }
    }
    $noMergeStub = { param([string]$Slug) @() }
    # Session-log roots of the audit's own: no real session ever marks a fixture live.
    $auditSessions = Join-Path $fixture 'audit sessions'
    $auditClaude = Join-Path $fixture 'audit claude projects'
    $auditRun = {
        param($Stub, $OrcaJson, [string]$Root = $landedClone)
        if ($OrcaJson) { & $auditScript -RepoRoot $Root -SkipFetch -SkipDisk -PassThru -PullRequestLookup $Stub -OrcaWorktreeJson $OrcaJson -SessionsRoot $auditSessions -ClaudeProjectsRoot $auditClaude 6>$null 3>$null }
        else { & $auditScript -RepoRoot $Root -SkipFetch -SkipDisk -PassThru -PullRequestLookup $Stub -NoOrca -SessionsRoot $auditSessions -ClaudeProjectsRoot $auditClaude 6>$null 3>$null }
    }
    $pick = {
        param($Run, [string]$Branch)
        $found = @($Run.Rows | Where-Object Branch -eq $Branch)
        Assert-True ($found.Count -eq 1) "Expected one audit row for $Branch, found $($found.Count)."
        $found[0]
    }

    $run = & $auditRun $mergedStub
    $row = & $pick $run 'squash-landed'
    Assert-True ($row.State -eq 'landed' -and $row.Reason -eq 'merged PR #7; 2 touched paths landed (1 superseded on main)') "A squash-merged branch main later changed was not landed: $($row.State) '$($row.Reason)'"
    Assert-True ($row.Ahead -eq 1 -and $row.Behind -eq 2 -and $row.Touched -eq 2 -and $row.Differing -eq 1) "Squash-merged counts are wrong: ahead $($row.Ahead) behind $($row.Behind) touched $($row.Touched) differing $($row.Differing)"
    $row = & $pick $run 'identical-only'
    Assert-True ($row.State -eq 'landed' -and $row.Reason -eq 'merged PR #8; 1 touched paths identical') "A merged branch identical in main was not landed: $($row.State) '$($row.Reason)'"
    Pass 'A merged branch is landed when its touched paths are identical in main or main changed them after the merge base.'

    $row = & $pick $run 'still-differs'
    Assert-True ($row.State -eq 'active' -and $row.Reason -eq '1 of 1 touched paths differ only on this branch') "A merged PR landed a branch with a path main never took: $($row.State) '$($row.Reason)'"
    Pass 'A touched path main never changed keeps the branch active even with a merged PR.'

    $run = & $auditRun $noMergeStub
    $row = & $pick $run 'squash-landed'
    Assert-True ($row.State -eq 'unknown' -and $row.Reason -like 'no merged PR*') "A superseded branch with no merged PR was not unknown: $($row.State) '$($row.Reason)'"
    $row = & $pick $run 'identical-only'
    Assert-True ($row.State -eq 'unknown' -and $row.Reason -eq 'no merged PR; 1 touched paths identical') "An identical branch with no merged PR was not unknown: $($row.State) '$($row.Reason)'"
    Pass 'Without a merged PR no branch is landed, identical or superseded.'

    $row = & $pick $run 'detached'
    Assert-True ($row.Name -eq (& $norm $detachedWt) -and (& $norm $row.Path) -eq (& $norm $detachedWt)) "The detached worktree row does not name its path: '$($row.Name)'"
    Assert-True ($row.State -eq 'done' -and $row.Reason -like 'detached HEAD at*, on origin/main') "A detached worktree at a commit on origin/main was not done: $($row.State) '$($row.Reason)'"
    Pass 'A detached worktree is listed by path and is done when its HEAD is on origin/main.'

    # Branches in worktrees are in-use to the cleaner, so it runs before any.
    & $fixtureGit $landedClone @('branch', 'ancestor', $c0) | Out-Null
    & $fixtureGit $landedClone @('branch', 'backup/identical-only', 'identical-only') | Out-Null
    & $fixtureGit $landedClone @('branch', 'backup/squash-landed', 'squash-landed') | Out-Null
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -NoPullRequestCheck 2>&1 | Out-String
    $cleanVerdict = { param([string]$Branch) if ($clean -match "(?m)^\s+(?<verdict>\S+)\s+$([regex]::Escape($Branch))\s") { $Matches.verdict } else { '' } }
    Assert-True ((& $cleanVerdict 'squash-landed') -eq 'unknown' -and (& $cleanVerdict 'identical-only') -eq 'unknown') "The cleaner offered a branch for deletion without a merged PR:`n$clean"
    Assert-True ($clean -match '-> 0 landed, ') "The cleaner summary counted a landed branch without a merged PR:`n$clean"
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -PullRequestLookup { param($Slug) @([pscustomobject]@{ headRefName = 'identical-only'; state = 'MERGED' }, [pscustomobject]@{ headRefName = 'ancestor'; state = 'MERGED' }, [pscustomobject]@{ headRefName = 'squash-landed'; state = 'CLOSED' }) } 2>&1 | Out-String
    Assert-True ((& $cleanVerdict 'identical-only') -eq 'landed') "The cleaner did not offer a branch with a merged PR and identical files:`n$clean"
    Assert-True ((& $cleanVerdict 'ancestor') -eq 'empty') "A merged PR changed the class of a branch with no unique commits:`n$clean"
    Assert-True ((& $cleanVerdict 'squash-landed') -eq 'unknown') "The cleaner treated a CLOSED PR as merged for squash-landed:`n$clean"
    Assert-True ($clean -match '-> 1 landed, ') "The cleaner summary did not count exactly one landed branch:`n$clean"
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -PullRequestLookup { param($Slug) throw 'gh down' } 2>&1 | Out-String
    Assert-True ((& $cleanVerdict 'identical-only') -eq 'unknown' -and $clean -match '(?m)^\s+unknown\s+identical-only\s.*pull-request state unknown') "A failed pull-request lookup did not leave the branch unknown:`n$clean"
    Pass 'The branch cleaner calls a branch landed only with a merged PR; closed PRs and failed lookups never qualify.'

    # -Branch judges one named branch: a landed or empty one is deleted alone
    # and logged; any other verdict deletes nothing and exits nonzero.
    & $fixtureGit $landedClone @('branch', 'landed-copy', 'identical-only') | Out-Null
    & $fixtureGit $landedClone @('branch', 'empty-copy', $c0) | Out-Null
    $branchLog = Join-Path $landedClone '.agents/local/deleted-branches.log'
    $heads = { @(& $fixtureGit $landedClone @('for-each-ref', '--format=%(refname:short)', 'refs/heads')) }
    $bothMerged = { param($Slug) @([pscustomobject]@{ headRefName = 'landed-copy'; state = 'MERGED' }, [pscustomobject]@{ headRefName = 'identical-only'; state = 'MERGED' }) }
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -PullRequestLookup $bothMerged -Branch 'landed-copy' -Apply 2>&1 | Out-String
    $code = $LASTEXITCODE
    $left = & $heads
    Assert-True ($code -eq 0 -and (& $cleanVerdict 'landed-copy') -eq 'landed' -and $left -notcontains 'landed-copy' -and $left -contains 'identical-only') "-Branch did not delete only the named landed branch (exit $code; left $($left -join ', ')):`n$clean"
    Assert-True ((Get-Content -LiteralPath $branchLog -Raw) -match ' landed-copy landed  # merged PR; ') "-Branch did not log the landed branch it deleted."
    Pass 'With -Branch and -Apply the cleaner deletes only the named landed branch and logs it; another landed branch stays.'

    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -NoPullRequestCheck -Branch 'empty-copy' -Apply 2>&1 | Out-String
    $code = $LASTEXITCODE
    $left = & $heads
    Assert-True ($code -eq 0 -and (& $cleanVerdict 'empty-copy') -eq 'empty' -and $left -notcontains 'empty-copy' -and $left -contains 'ancestor') "-Branch did not delete only the named empty branch (exit $code; left $($left -join ', ')):`n$clean"
    Assert-True ((Get-Content -LiteralPath $branchLog -Raw) -match ' empty-copy empty  # ') '-Branch did not log the empty branch it deleted.'
    Pass 'With -Branch and -Apply the cleaner deletes the named empty branch without a pull request; another empty branch stays.'

    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -NoPullRequestCheck -Branch 'still-differs' -Apply 2>&1 | Out-String
    $code = $LASTEXITCODE
    $left = & $heads
    Assert-True ($code -ne 0 -and (& $cleanVerdict 'still-differs') -eq 'keep' -and $clean -match 'refused: still-differs is keep' -and $left -contains 'still-differs') "-Branch did not refuse a branch that is neither landed nor empty (exit $code):`n$clean"
    Assert-True ((Get-Content -LiteralPath $branchLog -Raw) -notmatch 'still-differs') '-Branch logged a branch it refused.'
    Pass 'With -Branch a branch that is neither landed nor empty is refused: nothing is deleted, nothing is logged, the exit code is nonzero.'

    # The session-close form and the after-close helper on a fixture: a
    # canonical clone on main and a linked worktree on its own branch. The
    # origin URL is a backslash path, so there is no owner/repo slug and gh is
    # never asked; until the stop rows, Orca is a missing program, so no row
    # can reach a pane. Both scripts end with exit, so each runs in a child
    # PowerShell.
    $closeForm = Join-Path $repoRoot '.claude/skills/session-close/close-form.ps1'
    $afterClose = Join-Path $repoRoot '.claude/skills/session-close/after-close.ps1'
    $closeOrigin = Join-Path $fixture 'close origin.git'
    $closeCanon = Join-Path $fixture 'close canon'
    $closeWt = Join-Path $fixture 'close wt'
    & $fixtureGit $fixture @('init', '--quiet', '--bare', '-b', 'main', $closeOrigin) | Out-Null
    & $fixtureGit $fixture @('clone', '--quiet', $closeOrigin, $closeCanon) | Out-Null
    & $fixtureGit $closeCanon @('remote', 'set-url', 'origin', $closeOrigin) | Out-Null
    & $fixtureGit $closeCanon @('symbolic-ref', 'HEAD', 'refs/heads/main') | Out-Null
    Write-Fixture (Join-Path $closeCanon 'a.txt') 'a0'
    & $commitAll $closeCanon 'c0'
    & $fixtureGit $closeCanon @('push', '--quiet', '-u', 'origin', 'main') | Out-Null
    & $fixtureGit $closeCanon @('remote', 'set-head', 'origin', 'main') | Out-Null
    & $fixtureGit $closeCanon @('worktree', 'add', '--quiet', '-b', 'close-fixture', $closeWt) | Out-Null
    $closeInput = Join-Path $fixture 'close-form.json'
    $closeGrant = Join-Path $closeWt '.claude/approvals.local.json'
    $runClose = {
        param([string]$Script, [string[]]$ScriptArgs)
        $ErrorActionPreference = 'Continue'
        $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $Script @ScriptArgs 2>&1 | ForEach-Object { [string]$_ })
        [pscustomobject]@{ Code = $LASTEXITCODE; Text = $out -join "`n" }
    }
    $previousOrca = $env:ORCA_CLI_COMMAND
    $previousArtifacts = $env:Y4NGZ_ARTIFACTS_ROOT
    $previousPath = $env:PATH
    $previousSessions = $env:Y4NGZ_SESSIONS_ROOT
    $previousClaude = $env:Y4NGZ_CLAUDE_PROJECTS_ROOT
    $closeSleeper = $null
    try {
        $env:ORCA_CLI_COMMAND = Join-Path $fixture 'no orca here.exe'
        $env:Y4NGZ_ARTIFACTS_ROOT = Join-Path $fixture 'close artifacts'

        Write-Fixture $closeInput '{"proven": ["fixture line"], "unverified": []}'
        $r = & $runClose $closeForm @('-InputFile', $closeInput, '-Worktree', $closeWt)
        $boxes = [regex]::Matches($r.Text, '<input type="checkbox"').Count
        Assert-True ($r.Code -eq 0 -and $boxes -eq 4 -and $r.Text -notmatch '\bchecked\b') "The close form for a linked worktree does not show four unticked boxes (exit $($r.Code); $boxes boxes):`n$($r.Text)"
        Pass 'The close form for a linked worktree on its own branch shows four checkboxes, none ticked.'

        Write-Fixture $closeInput '{"submitted": {}, "answer": "User answers: {}"}'
        $r = & $runClose $closeForm @('-Record', '-InputFile', $closeInput, '-Worktree', $closeWt)
        Assert-True ($r.Code -eq 0 -and $r.Text -match 'grant file not touched' -and -not (Test-Path -LiteralPath $closeGrant)) "Recording a form with nothing ticked wrote a grant file (exit $($r.Code)):`n$($r.Text)"
        Pass 'Recording a form submitted with nothing ticked writes no grant file.'

        Write-Fixture $closeInput '{"submitted": {"land": "on"}, "answer": "fixture: Lawson ticked land"}'
        $r = & $runClose $closeForm @('-Record', '-InputFile', $closeInput, '-Worktree', $closeWt)
        Assert-True ($r.Code -eq 0 -and (Test-Path -LiteralPath $closeGrant)) "Recording a ticked land wrote no grant file (exit $($r.Code)):`n$($r.Text)"
        $grant = [IO.File]::ReadAllText($closeGrant, $utf8) | ConvertFrom-Json
        $expiry = [DateTimeOffset]::Parse([string]$grant.expiresAt, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::AssumeUniversal)
        Assert-True ($grant.branch -ceq 'close-fixture' -and $grant.grants.merge -eq $true -and $grant.grants.worktree -eq $true -and $expiry -gt [DateTimeOffset]::UtcNow -and ([string]$grant.evidence).StartsWith('fixture: Lawson ticked land')) "The land grant is wrong:`n$([IO.File]::ReadAllText($closeGrant, $utf8))"
        Pass 'Recording a ticked land writes the merge and worktree grant for the branch, unexpired, with the answer as evidence.'

        Write-Fixture $closeInput '{"submitted": {"land": "on"}, "answer": "fixture: land in the canonical checkout"}'
        $r = & $runClose $closeForm @('-Record', '-InputFile', $closeInput, '-Worktree', $closeCanon)
        Assert-True ($r.Code -eq 1 -and $r.Text -match 'refused: .*is the canonical checkout' -and -not (Test-Path -LiteralPath (Join-Path $closeCanon '.claude/approvals.local.json'))) "Recording land in the canonical checkout was not refused (exit $($r.Code)):`n$($r.Text)"
        Pass 'Recording land in the canonical checkout is refused with exit 1 and writes no grant file.'

        Remove-Item -LiteralPath $closeGrant
        $r = & $runClose $afterClose @('-Worktree', $closeWt, '-Terminal', 'term_fixture', '-CloseTab', '-RemoveWorktree', '-DeleteBranch')
        $branchLeft = @(& $fixtureGit $closeCanon @('for-each-ref', '--format=%(refname:short)', 'refs/heads')) -contains 'close-fixture'
        Assert-True ($r.Code -eq 3 -and $r.Text -match '(?m)^left for the next audit: grant: .*is missing' -and (Test-Path -LiteralPath $closeWt) -and $branchLeft) "The after-close helper without a grant did not leave the worktree and branch (exit $($r.Code)):`n$($r.Text)"
        Pass 'Without a grant file the after-close helper leaves the worktree and its branch for the next audit (exit 3).'

        $r = & $runClose $afterClose @('-Worktree', $closeCanon, '-RemoveWorktree', '-DeleteBranch')
        Assert-True ($r.Code -eq 3 -and $r.Text -match '(?m)^left for the next audit: .*is the canonical checkout' -and (Test-Path -LiteralPath (Join-Path $closeCanon '.git'))) "The after-close helper did not refuse the canonical checkout (exit $($r.Code)):`n$($r.Text)"
        Pass 'The after-close helper refuses to remove the canonical checkout or delete its branch (exit 3); the checkout stays.'

        # The stop rows run the helper with a stub Orca that answers `terminal
        # show` with an unknown handle (the tab is already gone), refuses every
        # other call and logs each one; a stub gh first on PATH; and
        # session-log roots of their own. The rows that act during the
        # artifact move run a copy of the helper in its repo layout whose
        # artifacts-root.ps1 move writes the file CLOSE_FIXTURE_WRITE names.
        # Each row asserts the exit code, the reason, that the worktree and
        # its branch stay, and that Orca was never asked to remove anything.
        $closeBin = Join-Path $fixture 'close bin'
        $orcaCalls = Join-Path $closeBin 'orca-calls.log'
        $ghAnswer = Join-Path $closeBin 'gh-answer.json'
        Write-Fixture (Join-Path $closeBin 'close-orca.ps1') @'
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'orca-calls.log'), (($args -join ' ') + "`r`n"))
if ($args.Count -ge 2 -and $args[0] -eq 'terminal' -and $args[1] -eq 'show') { '{"ok":false,"error":{"code":"terminal_handle_stale","message":"unknown terminal handle"}}'; exit 1 }
'{"ok":false,"error":{"code":"fixture","message":"the fixture Orca answers only terminal show"}}'
exit 1
'@
        Write-Fixture (Join-Path $closeBin 'close-orca.cmd') "@powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0close-orca.ps1`" %*`r`n"
        Write-Fixture (Join-Path $closeBin 'gh.cmd') "@type `"%~dp0gh-answer.json`"`r`n"
        Write-Fixture $ghAnswer '[]'
        $closeCopy = Join-Path $fixture 'close helper copy'
        foreach ($rel in @('.claude/skills/session-close/after-close.ps1', '.claude/skills/session-close/close-facts.ps1', '.claude/skills/workspace-audit/session-liveness.ps1',
                '.claude/skills/workspace-audit/worktree-dirt.ps1', '.agents/scripts/clean-landed-branches.ps1', '.agents/scripts/close-session-tab.ps1', '.agents/scripts/render-harness.ps1')) {
            $to = Join-Path $closeCopy $rel
            [IO.Directory]::CreateDirectory((Split-Path -Parent $to)) | Out-Null
            Copy-Item -LiteralPath (Join-Path $repoRoot $rel) -Destination $to
        }
        Write-Fixture (Join-Path $closeCopy '.agents/scripts/artifacts-root.ps1') @'
param([string]$RepoRoot, [switch]$Migrate, [switch]$Apply)
if (-not $Migrate) { $d = Join-Path $env:Y4NGZ_ARTIFACTS_ROOT ('Fixture\' + (Split-Path -Leaf $RepoRoot)); [void][IO.Directory]::CreateDirectory($d); [Console]::Out.WriteLine($d); exit 0 }
if ($Apply -and $env:CLOSE_FIXTURE_WRITE) { [void][IO.Directory]::CreateDirectory((Split-Path -Parent $env:CLOSE_FIXTURE_WRITE)); [IO.File]::WriteAllText($env:CLOSE_FIXTURE_WRITE, "{}`n") }
[Console]::Out.WriteLine('fixture artifact move')
'@
        $copyAfterClose = Join-Path $closeCopy '.claude/skills/session-close/after-close.ps1'
        [IO.File]::AppendAllText((Join-Path $closeCanon '.git/info/exclude'), "`n.claude/approvals.local.json`n")
        $env:PATH = "$closeBin;$env:PATH"
        $env:ORCA_CLI_COMMAND = Join-Path $closeBin 'close-orca.cmd'
        $env:Y4NGZ_SESSIONS_ROOT = Join-Path $fixture 'close sessions'
        $env:Y4NGZ_CLAUDE_PROJECTS_ROOT = Join-Path $fixture 'close no claude projects'
        [IO.Directory]::CreateDirectory($env:Y4NGZ_SESSIONS_ROOT) | Out-Null
        $closeLogDir = Join-Path $env:Y4NGZ_SESSIONS_ROOT ('--' + ((& $norm $closeWt) -replace '[\\/:]', '-') + '--')
        $writeGrant = {
            param([double]$Hours, [string]$Session)
            $g = [ordered]@{ branch = 'close-fixture'; expiresAt = [DateTime]::UtcNow.AddHours($Hours).ToString('yyyy-MM-ddTHH:mm:ssZ'); evidence = 'fixture: Lawson ticked land' }
            if ($Session) { $g.sessionId = $Session }
            $g.grants = [ordered]@{ merge = $true; worktree = $true }
            Write-Fixture $closeGrant ($g | ConvertTo-Json)
        }
        $stopRow = {
            param([string]$Script, [string]$Pattern, [string]$What, [string[]]$Extra = @())
            if (Test-Path -LiteralPath $orcaCalls) { Remove-Item -LiteralPath $orcaCalls }
            $r = & $runClose $Script (@('-Worktree', $closeWt, '-Terminal', 'term_fixture', '-CloseTab', '-RemoveWorktree', '-DeleteBranch', '-PollSeconds', '2') + $Extra)
            $calls = if (Test-Path -LiteralPath $orcaCalls) { [IO.File]::ReadAllText($orcaCalls) } else { '' }
            $kept = @(& $fixtureGit $closeCanon @('for-each-ref', '--format=%(refname:short)', 'refs/heads')) -contains 'close-fixture'
            Assert-True ($r.Code -eq 3 -and $r.Text -match "(?m)^left for the next audit: $Pattern" -and (Test-Path -LiteralPath $closeWt) -and $kept -and $calls -notmatch 'worktree rm') "$What did not stop the after-close helper with the worktree and its branch kept and no orca worktree rm (exit $($r.Code); Orca calls: $calls):`n$($r.Text)"
            $r
        }

        & $writeGrant -1 ''
        [void](& $stopRow $afterClose 'grant: .*expired at ' 'An expired grant')
        Pass 'An expired grant stops the after-close helper before step 1 (exit 3); the worktree and its branch stay and Orca is never asked to remove them.'

        & $writeGrant 2 ''
        $closeBase = @(& $fixtureGit $closeCanon @('rev-parse', 'main'))[0]
        Write-Fixture (Join-Path $closeWt 'b.txt') 'b1'
        & $commitAll $closeWt 'unlanded work'
        $closeHead = @(& $fixtureGit $closeWt @('rev-parse', 'HEAD'))[0]
        & $fixtureGit $closeCanon @('remote', 'set-url', 'origin', ($closeOrigin -replace '\\', '/')) | Out-Null
        Write-Fixture $ghAnswer "[{`"number`":7,`"state`":`"OPEN`",`"isDraft`":false,`"headRefOid`":`"$closeHead`"}]"
        [void](& $stopRow $afterClose 'landed: pull request #7 is OPEN, and 1 commit\(s\) origin/main lacks' 'An open pull request with a commit origin/main lacks')
        Pass 'A pull request that is not merged, on a branch with a commit origin/main lacks, stops the after-close helper (exit 3); the worktree and its branch stay.'

        Write-Fixture $ghAnswer "[{`"number`":7,`"state`":`"MERGED`",`"isDraft`":false,`"headRefOid`":`"$closeBase`"}]"
        [void](& $stopRow $afterClose "landed: pull request #7 is MERGED at $closeBase but the branch head is $closeHead, and 1 commit\(s\) origin/main lacks" 'A merged pull request whose head is not the branch head')
        Pass 'A merged pull request whose head is not the local branch head, with a commit origin/main lacks, stops the after-close helper (exit 3); the worktree and its branch stay.'
        & $fixtureGit $closeWt @('reset', '--quiet', '--hard', 'origin/main') | Out-Null
        & $fixtureGit $closeCanon @('remote', 'set-url', 'origin', $closeOrigin) | Out-Null
        Write-Fixture $ghAnswer '[]'

        $realFile = Join-Path $closeWt 'real-work.txt'
        Write-Fixture $realFile 'work'
        [void](& $stopRow $afterClose 'uncommitted: 1 path\(s\) in .* are not library copies' 'A real uncommitted file')
        Assert-True (Test-Path -LiteralPath $realFile) 'The after-close helper lost a real uncommitted file.'
        Remove-Item -LiteralPath $realFile
        Pass 'A real uncommitted file stops the after-close helper (exit 3); no --force or removal reaches Orca and the file stays.'

        $lateFile = Join-Path $closeWt 'late-work.txt'
        $env:CLOSE_FIXTURE_WRITE = $lateFile
        $r = & $stopRow $copyAfterClose 'uncommitted: 1 path\(s\) in .* are not library copies' 'A file written during the artifact move'
        Assert-True ($r.Text -match '(?m)^check after the exit: ' -and $r.Text -match '(?m)^check right before the removal: ' -and [regex]::Matches($r.Text, '(?m)^\s+uncommitted: ok').Count -eq 2 -and (Test-Path -LiteralPath $lateFile)) "The file written after the earlier checks was not caught by the check right before the removal:`n$($r.Text)"
        Remove-Item -LiteralPath $lateFile
        Pass 'A file written after the checks before step 1 and after the exit, during the artifact move, is caught by the check set right before the removal (exit 3); no removal reaches Orca and the file stays.'

        $sleepScript = Join-Path $fixture 'close-sleeper.ts'
        Write-Fixture $sleepScript "await Bun.sleep(120_000);`n"
        $closeSleeper = Start-Process -FilePath 'bun' -ArgumentList ('"' + $sleepScript + '"') -WindowStyle Hidden -PassThru
        $sleeperLease = Join-Path $env:Y4NGZ_SESSION_LEASE_DIR "$((Split-Path -Leaf $closeWt) -replace '[^A-Za-z0-9._-]+', '-')-$($closeSleeper.Id).json"
        Write-Fixture $sleeperLease (ConvertTo-Json -InputObject ([ordered]@{
                    version = 1; worktreePath = (& $norm $closeWt); pid = $closeSleeper.Id; image = 'bun.exe'
                    createdAt = $closeSleeper.StartTime.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", [Globalization.CultureInfo]::InvariantCulture)
                    sessionId = 'fixture-session'; orcaWorktreeId = $null; orcaTerminalHandle = $null
                    dispatched = $false; taskId = $null; dispatchId = $null; startedAt = $null; lastTurnAt = $null
                }))
        [void](& $stopRow $afterClose "a session process \(pid $($closeSleeper.Id)\) runs in .* after the exit" 'A session process registered for the worktree during the wait')
        Stop-Process -Id $closeSleeper.Id -Force -ErrorAction SilentlyContinue
        $closeSleeper = $null
        if (Test-Path -LiteralPath $sleeperLease) { Remove-Item -LiteralPath $sleeperLease }
        $env:CLOSE_FIXTURE_WRITE = Join-Path $closeLogDir 'resumed.jsonl'
        [void](& $stopRow $copyAfterClose 'a session log was written at .*, after the exit \(resumed\)' 'A session log written after the exit')
        Remove-Item -LiteralPath $env:CLOSE_FIXTURE_WRITE
        Remove-Item -LiteralPath Env:CLOSE_FIXTURE_WRITE
        Pass 'A session that is live again after the exit stops the after-close helper (exit 3): a registered session process during the wait, or a session log written after the wait and read right before the removal; the worktree and its branch stay.'

        & $writeGrant 2 'other-session'
        [void](& $stopRow $afterClose 'grant: .*belongs to session other-session, not to the closing session closing-session' 'A grant scoped to another session' @('-SessionId', 'closing-session'))
        $r = & $runClose $afterClose @('-Worktree', $closeWt, '-Terminal', 'term_fixture', '-CloseTab', '-RemoveWorktree', '-DeleteBranch', '-DryRun', '-SessionId', 'other-session')
        Assert-True ($r.Code -eq 0 -and $r.Text -match "(?m)^\s+grant: ok \('worktree' for close-fixture, session other-session, " -and $r.Text -match '(?m)^done: dry run, nothing changed; a real run would: ') "A grant scoped to the closing session did not pass (exit $($r.Code)):`n$($r.Text)"
        $r = & $runClose $afterClose @('-Worktree', $closeWt, '-Terminal', 'term_fixture', '-CloseTab', '-RemoveWorktree', '-DeleteBranch', '-DryRun')
        Assert-True ($r.Code -eq 0 -and $r.Text -match '(?m)^begin: .*; session unknown; ' -and $r.Text -match "(?m)^\s+grant: ok \('worktree' for close-fixture, session other-session, ") "With no session id known a session-scoped grant was not left uncompared, as the git gate leaves it (exit $($r.Code)):`n$($r.Text)"
        Pass 'A grant scoped to another session stops the after-close helper (exit 3); one scoped to the closing session passes, and with no session id known the scope is not compared, as in the git gate.'

        & $writeGrant 1 'earlier-session'
        Write-Fixture $closeInput '{"submitted": {"land": "on"}, "answer": "fixture: Lawson ticked land again"}'
        $r = & $runClose $closeForm @('-Record', '-InputFile', $closeInput, '-Worktree', $closeWt)
        $grant = [IO.File]::ReadAllText($closeGrant, $utf8) | ConvertFrom-Json
        Assert-True ($r.Code -eq 0 -and $grant.PSObject.Properties['sessionId'] -and $grant.sessionId -ceq 'earlier-session' -and $r.Text -match 'kept its session earlier-session') "Recording over an unexpired grant of the same branch dropped its sessionId (exit $($r.Code)):`n$($r.Text)`n$([IO.File]::ReadAllText($closeGrant, $utf8))"
        Pass 'Recording over an unexpired grant for the same branch keeps its sessionId.'
    }
    finally {
        if ($null -ne $closeSleeper) { Stop-Process -Id $closeSleeper.Id -Force -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath Env:CLOSE_FIXTURE_WRITE -ErrorAction SilentlyContinue
        $env:PATH = $previousPath
        if ($null -eq $previousOrca) { Remove-Item -LiteralPath Env:ORCA_CLI_COMMAND -ErrorAction SilentlyContinue } else { $env:ORCA_CLI_COMMAND = $previousOrca }
        if ($null -eq $previousArtifacts) { Remove-Item -LiteralPath Env:Y4NGZ_ARTIFACTS_ROOT -ErrorAction SilentlyContinue } else { $env:Y4NGZ_ARTIFACTS_ROOT = $previousArtifacts }
        if ($null -eq $previousSessions) { Remove-Item -LiteralPath Env:Y4NGZ_SESSIONS_ROOT -ErrorAction SilentlyContinue } else { $env:Y4NGZ_SESSIONS_ROOT = $previousSessions }
        if ($null -eq $previousClaude) { Remove-Item -LiteralPath Env:Y4NGZ_CLAUDE_PROJECTS_ROOT -ErrorAction SilentlyContinue } else { $env:Y4NGZ_CLAUDE_PROJECTS_ROOT = $previousClaude }
    }

    # Two classes need no pull request: a branch with no commit of its own
    # (empty) and a backup/* ref whose touched files main holds byte for byte
    # (backup). A backup/* ref whose files main changed after the merge base is
    # judged as any branch, so with no merged PR it is unknown and kept, as is
    # a branch holding content only it has.
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -NoPullRequestCheck -Apply 2>&1 | Out-String
    Assert-True ((& $cleanVerdict 'ancestor') -eq 'empty' -and (& $cleanVerdict 'backup/identical-only') -eq 'backup' -and (& $cleanVerdict 'backup/squash-landed') -eq 'unknown' -and (& $cleanVerdict 'still-differs') -eq 'keep') "The cleaner did not class empty, identical backup, superseded backup and unique-content branches:`n$clean"
    Assert-True ($clean -match '-> 0 landed, 1 empty, 1 backup, ') "The cleaner summary did not count one empty and one backup branch:`n$clean"
    $left = @(& $fixtureGit $landedClone @('for-each-ref', '--format=%(refname:short)', 'refs/heads'))
    Assert-True ($left -notcontains 'ancestor' -and $left -notcontains 'backup/identical-only' -and $left -contains 'backup/squash-landed' -and $left -contains 'still-differs' -and $left -contains 'squash-landed') "The cleaner left or deleted the wrong branches: $($left -join ', ')"
    $deletionLog = Get-Content -LiteralPath (Join-Path $landedClone '.agents/local/deleted-branches.log') -Raw
    Assert-True ($deletionLog -match ' ancestor empty  # ' -and $deletionLog -match ' backup/identical-only backup  # ' -and $deletionLog -notmatch 'backup/squash-landed') "The deletion log did not record exactly the deleted branches with their class:`n$deletionLog"
    Pass 'With -Apply the cleaner deletes an empty branch and a backup/* branch main holds byte for byte, with no pull request, logs each class, and keeps a backup/* branch main only superseded and a branch with unique content.'

    $noRemoteRepo = Join-Path $fixture 'no remote repo'
    & $fixtureGit $fixture @('init', '--quiet', '-b', 'main', $noRemoteRepo) | Out-Null
    Write-Fixture (Join-Path $noRemoteRepo 'x.txt') 'x0'
    & $commitAll $noRemoteRepo 'x0'
    & $fixtureGit $noRemoteRepo @('switch', '--quiet', '-c', 'no-remote') | Out-Null
    Write-Fixture (Join-Path $noRemoteRepo 'x.txt') 'x1'
    & $commitAll $noRemoteRepo 'x1'
    & $fixtureGit $noRemoteRepo @('switch', '--quiet', 'main') | Out-Null
    $run = & $auditRun $mergedStub $null $noRemoteRepo
    $row = & $pick $run 'no-remote'
    Assert-True ($row.State -eq 'unknown' -and $row.Reason -like 'git error*') "A git error was not unknown: $($row.State) '$($row.Reason)'"
    Assert-True (@($run.Rows | Where-Object State -eq 'landed').Count -eq 0) 'A repository without origin/main produced a landed row.'
    Assert-True ($null -eq $run.LibraryDrift) "Library drift listed items with no origin/main to compare against: $(@($run.LibraryDrift) -join ', ')"
    Pass 'A git error is unknown and never landed, and with no origin/main to read library drift has no baseline and lists nothing.'

    $landedWt = Join-Path $fixture 'landed-wt'
    $identicalWt = Join-Path $fixture 'identical-wt'
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', $landedWt, 'squash-landed') | Out-Null
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', $identicalWt, 'identical-only') | Out-Null
    # Done fixtures: a branch at the origin/main tip, a branch whose two
    # commits cancel out, and a detached HEAD on a commit origin/main lacks
    # (committed on a throwaway branch that is deleted once the worktree holds it).
    $noUniqueWt = Join-Path $fixture 'no-unique-wt'
    $netZeroWt = Join-Path $fixture 'net-zero-wt'
    $offMainWt = Join-Path $fixture 'off-main-wt'
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', '-b', 'no-unique', $noUniqueWt, 'main') | Out-Null
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', '-b', 'net-zero', $netZeroWt, 'main') | Out-Null
    Write-Fixture (Join-Path $netZeroWt 'n.txt') 'n0'
    & $commitAll $netZeroWt 'add n'
    Remove-Item -LiteralPath (Join-Path $netZeroWt 'n.txt') -Force
    & $commitAll $netZeroWt 'delete n'
    & $fixtureGit $landedClone @('switch', '--quiet', '-c', 'throwaway', 'main') | Out-Null
    Write-Fixture (Join-Path $landedClone 'off-main.txt') 'off main'
    & $commitAll $landedClone 'off main'
    $offMainSha = @(& $fixtureGit $landedClone @('rev-parse', 'HEAD'))[0]
    & $fixtureGit $landedClone @('switch', '--quiet', 'main') | Out-Null
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', '--detach', $offMainWt, $offMainSha) | Out-Null
    & $fixtureGit $landedClone @('branch', '-D', 'throwaway') | Out-Null
    $pickPath = {
        param($Run, [string]$Path)
        $found = @($Run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $Path) })
        Assert-True ($found.Count -eq 1) "Expected one audit row for $Path, found $($found.Count)."
        $found[0]
    }
    $orcaEntry = {
        param([string]$Path, [string]$Branch, [string]$Status, [bool]$IsMain)
        [ordered]@{
            path = ($Path -replace '\\', '/'); branch = $Branch; head = ''; workspaceStatus = $Status
            projectId = 'github:fixture/landed'; repoId = 'r1'; isMainWorktree = $IsMain; displayName = (Split-Path -Leaf $Path)
        }
    }
    $orcaJson = Join-Path $fixture 'orca-worktrees.json'
    Write-Fixture $orcaJson (@{ result = @{ worktrees = @(
                    (& $orcaEntry $landedClone 'refs/heads/main' 'in-progress' $true),
                    (& $orcaEntry $landedWt 'refs/heads/squash-landed' 'completed' $false),
                    (& $orcaEntry $identicalWt 'refs/heads/identical-only' 'in-progress' $false),
                    (& $orcaEntry $detachedWt '' 'in-review' $false)) } } | ConvertTo-Json -Depth 5)
    $run = & $auditRun $mergedStub $orcaJson
    $row = & $pickPath $run $detachedWt
    Assert-True ($row.State -eq 'done' -and $row.Reason -like 'detached HEAD at*, on origin/main') "A detached worktree at a commit on origin/main was not done: $($row.State) '$($row.Reason)'"
    $row = & $pickPath $run $offMainWt
    Assert-True ($row.State -eq 'unknown' -and $row.Reason -like '*, not on origin/main') "A detached worktree at a commit not on origin/main was not unknown: $($row.State) '$($row.Reason)'"
    Assert-True ($row.Ahead -eq 1 -and $row.Behind -eq 0) "A detached row did not carry Ahead/Behind: ahead $($row.Ahead) behind $($row.Behind)"
    $row = & $pickPath $run $noUniqueWt
    Assert-True ($row.State -eq 'done' -and $row.Reason -eq 'no unique commits' -and $row.Ahead -eq 0) "A branch at the origin/main tip was not done with no unique commits: $($row.State) '$($row.Reason)' ahead $($row.Ahead)"
    $row = & $pickPath $run $netZeroWt
    Assert-True ($row.State -eq 'done' -and $row.Reason -eq 'no net change (2 commits)') "A branch whose commits cancel out was not done with no net change: $($row.State) '$($row.Reason)'"
    Pass 'A detached worktree is done on origin/main and unknown off it; a branch with no unique commits or no net change is done without a pull request.'
    $proposed = @(@($run.Proposals) | ForEach-Object { "$(& $norm $_.Path)|$($_.Branch)|$($_.PR)|$($_.OrcaStatus)" } | Sort-Object)
    $expected = @(
        "$(& $norm $identicalWt)|identical-only|MERGED #8|in-progress", "$(& $norm $landedWt)|squash-landed|MERGED #7|completed",
        "$(& $norm $detachedWt)|detached||in-review", "$(& $norm $noUniqueWt)|no-unique||-", "$(& $norm $netZeroWt)|net-zero||-") | Sort-Object
    Assert-True (($proposed -join ',') -eq ($expected -join ',')) "Expected removal proposals for both landed worktrees, Orca completed and in-progress alike, and the clean done worktrees (detached on main, no unique commits, no net change); found: $($proposed -join ', ')"
    $proposal = @($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $noUniqueWt) })
    Assert-True ($proposal.Count -eq 1 -and ($proposal[0].PSObject.Properties.Name -contains 'State') -and ($proposal[0].PSObject.Properties.Name -contains 'Stale') -and $proposal[0].State -eq 'done' -and $proposal[0].Stale -eq 0) 'A proposal object did not carry State and Stale.'
    $row = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) })
    Assert-True ($row.Count -eq 1 -and $row[0].OrcaStatus -eq 'in-progress') 'The Orca status was not joined to its worktree by path.'
    Write-Fixture (Join-Path $landedWt 'untracked.txt') 'uncommitted work'
    $run = & $auditRun $mergedStub $orcaJson
    Assert-True (@($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $landedWt) }).Count -eq 0) 'A worktree with uncommitted work was proposed for removal.'
    Pass 'Removal is proposed for every clean, landed worktree with a merged PR, whatever its Orca status.'

    # Sync noise: a skill the library sync dropped in untracked, byte-identical
    # to the library copy, counts in Nz, not Un, and never blocks a proposal; a
    # real edit counts in Un. The library also holds a shared script main has,
    # a shared script main lacks, and a library-only script no sync allow-list
    # names.
    $env:Y4NGZ_SKILL_LIBRARY = Join-Path $fixture 'audit library'
    $syncedBody = "---`nname: synced-skill`ndescription: Fixture`n---`n"
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'skills/synced-skill/SKILL.md') $syncedBody
    Write-Fixture (Join-Path $identicalWt '.claude/skills/synced-skill/SKILL.md') $syncedBody
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'scripts/fixture-lock.ps1') "Write-Output 'shared'`n"
    Write-Fixture (Join-Path $landedClone '.agents/scripts/fixture-lock.ps1') "Write-Output 'shared'`n"
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'scripts/clean-artifacts.ps1') "Write-Output 'library edit'`n"
    Write-Fixture (Join-Path $env:Y4NGZ_SKILL_LIBRARY 'scripts/usage-page.ps1') "Write-Output 'library only'`n"
    & $fixtureGit $landedClone @('add', '--', '.agents/scripts/fixture-lock.ps1') | Out-Null
    & $fixtureGit $landedClone @('commit', '--quiet', '-m', 'shared script') | Out-Null
    & $fixtureGit $landedClone @('push', '--quiet', 'origin', 'main') | Out-Null
    & $fixtureGit $landedClone @('fetch', '--quiet', 'origin') | Out-Null
    $run = & $auditRun $mergedStub $orcaJson
    $row = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) })
    Assert-True ($row.Count -eq 1 -and $row[0].Noise -eq 1 -and $row[0].Uncommitted -eq 0) "An untracked synced skill was not sync noise: Un $($row[0].Uncommitted) Nz $($row[0].Noise)"
    Assert-True (@($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) }).Count -eq 1) 'Sync noise blocked a removal proposal.'
    $edited = Join-Path $identicalWt 'a.txt'
    Write-Fixture $edited 'a real edit'
    (Get-Item -LiteralPath $edited).LastWriteTime = (Get-Date).AddDays(-3)
    # A deletion leaves no file to date, so the worktree index's last write does.
    Remove-Item -LiteralPath (Join-Path $detachedWt 'b.txt') -Force
    $detachedIndex = @(& $fixtureGit $detachedWt @('rev-parse', '--path-format=absolute', '--git-path', 'index'))[0]
    (Get-Item -LiteralPath $detachedIndex).LastWriteTime = (Get-Date).AddDays(-3)
    $run = & $auditRun $mergedStub $orcaJson
    $row = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) })
    Assert-True ($row.Count -eq 1 -and $row[0].Noise -eq 1 -and $row[0].Uncommitted -eq 1) "A real modified file was not told from sync noise: Un $($row[0].Uncommitted) Nz $($row[0].Noise)"
    Assert-True (@($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) }).Count -eq 0) 'A worktree with a real edit beside sync noise was proposed for removal.'
    Pass 'An untracked skill identical to the library copy is sync noise (Nz), not uncommitted work (Un), and never blocks a proposal; a real edit is Un.'

    $detachedRow = & $pickPath $run $detachedWt
    Assert-True ($detachedRow.State -eq 'done' -and $detachedRow.Uncommitted -eq 1 -and $detachedRow.Stale -eq 0) "A deleted tracked file was not one real uncommitted path that is never stale: State $($detachedRow.State) Un $($detachedRow.Uncommitted) Stale $($detachedRow.Stale)"
    Assert-True (@($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $detachedWt) }).Count -eq 0) 'A done detached worktree with a deleted tracked file was proposed for removal.'
    Pass 'A done worktree with an uncommitted deletion (Un 1, Stale 0) is no longer proposed for removal.'

    $fresh = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $landedWt) })
    $deleted = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $detachedWt) })
    Assert-True ($row[0].StaleDirty -eq $true) 'A worktree whose only real edit is 3 days old was not stale-dirty.'
    Assert-True ($deleted.Count -eq 1 -and $deleted[0].Uncommitted -eq 1 -and $deleted[0].StaleDirty -eq $true) "A worktree whose only real change is a deletion, its index last written 3 days ago, was not stale-dirty: Un $($deleted[0].Uncommitted) stale $($deleted[0].StaleDirty)"
    Assert-True ($fresh.Count -eq 1 -and $fresh[0].StaleDirty -eq $false) 'A worktree with a fresh uncommitted file was stale-dirty.'
    Pass 'A worktree whose newest real uncommitted file, or for deletions only its index, is older than 48 h is stale-dirty; a fresh one is not.'

    $drift = @($run.LibraryDrift)
    Assert-True ($drift -contains 'skills/synced-skill' -and $drift -contains 'scripts/clean-artifacts.ps1' -and $drift -notcontains 'scripts/fixture-lock.ps1') "Library drift did not list exactly the shared items main lacks: $($drift -join ', ')"
    Assert-True ($drift -notcontains 'scripts/usage-page.ps1') "Library drift listed a library-only script no sync allow-list names: $($drift -join ', ')"
    Pass 'Library drift lists a shared library item on no audited origin/main, never one main holds or a library-only file outside the sync allow-lists.'

    # A stale sync copy is an untracked skill file the library has since
    # updated (library copy newer, file 3 days old): it stays in Un, counts in
    # Stale and does not block a done worktree's proposal. An untracked skill no
    # library copy covers and origin/main never tracked is real work, not stale.
    $staleSkill = Join-Path $noUniqueWt '.claude/skills/synced-skill/SKILL.md'
    Write-Fixture $staleSkill "---`nname: synced-skill`ndescription: Fixture`n---`nan older copy`n"
    (Get-Item -LiteralPath $staleSkill).LastWriteTime = (Get-Date).AddDays(-3)
    $draftSkill = Join-Path $netZeroWt '.claude/skills/fresh-draft/SKILL.md'
    Write-Fixture $draftSkill "---`nname: fresh-draft`ndescription: Fixture`n---`n"
    (Get-Item -LiteralPath $draftSkill).LastWriteTime = (Get-Date).AddDays(-3)
    $out = @(& $auditScript -RepoRoot $landedClone -SkipFetch -SkipDisk -SkipSessions -PassThru -PullRequestLookup $mergedStub -OrcaWorktreeJson $orcaJson -SessionsRoot $auditSessions -ClaudeProjectsRoot $auditClaude 6>&1 3>$null)
    $run = @($out | Where-Object { $_ -isnot [Management.Automation.InformationRecord] })[-1]
    $hostLines = @($out | Where-Object { $_ -is [Management.Automation.InformationRecord] } | ForEach-Object { "$_" })
    $row = & $pickPath $run $noUniqueWt
    Assert-True ($row.State -eq 'done' -and $row.Uncommitted -eq 1 -and $row.Noise -eq 0 -and $row.Stale -eq 1) "A stale library copy in a done worktree was not Un 1, Stale 1: State $($row.State) Un $($row.Uncommitted) Nz $($row.Noise) Stale $($row.Stale)"
    $proposal = @($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $noUniqueWt) })
    Assert-True ($proposal.Count -eq 1 -and $proposal[0].Stale -eq 1 -and $proposal[0].State -eq 'done') 'A done worktree whose only uncommitted file is a stale sync copy was not proposed for removal.'
    Assert-True (@($hostLines | Where-Object { $_ -like '  *no-unique-wt  no-unique  *; Stale 1 sync copies)' }).Count -eq 1) "The proposal line did not name the stale sync copies:`n$($hostLines -join "`n")"
    Pass 'An untracked skill file 3 days old that the library has since updated is a stale sync copy: it stays in Un, counts in Stale, does not block the removal proposal, and the proposal line names it.'

    $row = & $pickPath $run $netZeroWt
    Assert-True ($row.State -eq 'done' -and $row.Uncommitted -eq 1 -and $row.Stale -eq 0) "An untracked skill with no library copy and no history on origin/main was stale: State $($row.State) Un $($row.Uncommitted) Stale $($row.Stale)"
    Assert-True (@($run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $netZeroWt) }).Count -eq 0) 'A done worktree holding an untracked draft skill no library copy covers was proposed for removal.'
    Pass 'An untracked sync-managed skill with no library copy that origin/main never tracked is real work (Un 1, Stale 0) and holds a done worktree back from removal.'

    # A landed, clean worktree is not removable while its session runs: a
    # session log written in the last 30 minutes makes it live-session. Logs
    # sit in the fixture roots under the folder names omp and Claude Code give
    # the worktree path (omp: '-' plus the path below the home folder, else
    # '--<path>--', with \ / : as '-'; Claude Code: every non-alphanumeric
    # character as '-'). A subagent log one folder deeper counts. The fresh
    # log is dated 10 min back, so its age reads 10m for the minute after the
    # write, or 11m once a slow run crosses a minute boundary. The run's empty
    # lease folder keeps every running session's lease out of the verdict.
    $ompSlug = {
        param([string]$Path)
        $full = & $norm $Path
        $homeDir = [IO.Path]::GetFullPath($env:USERPROFILE).TrimEnd('\')
        if ($full.StartsWith($homeDir + '\', [StringComparison]::OrdinalIgnoreCase)) { '-' + ($full.Substring($homeDir.Length + 1) -replace '[\\/:]', '-') }
        else { '--' + ($full -replace '[\\/:]', '-') + '--' }
    }
    $writeLog = {
        param([string]$File, [double]$MinutesOld)
        Write-Fixture $File "{}`n"
        (Get-Item -LiteralPath $File).LastWriteTimeUtc = [DateTime]::UtcNow.AddMinutes(-$MinutesOld)
    }
    $landedRow = {
        param($Run)
        $found = @($Run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $landedWt) })
        Assert-True ($found.Count -eq 1) "Expected one audit row for $landedWt, found $($found.Count)."
        $found[0]
    }
    $landedProposed = { param($Run) @($Run.Proposals | Where-Object { (& $norm $_.Path) -eq (& $norm $landedWt) }).Count -eq 1 }
    $claudeLog = Join-Path (Join-Path $auditClaude ((& $norm $landedWt) -replace '[^A-Za-z0-9]', '-')) 'fixture-session.jsonl'
    $sleeper = $null
    $processLease = $null
    try {
        Remove-Item -LiteralPath (Join-Path $landedWt 'untracked.txt') -Force
        $landedSessions = Join-Path $auditSessions (& $ompSlug $landedWt)
        $mainLog = Join-Path $landedSessions '2026-10-06T10-00-00-000Z_fixture.jsonl'
        $subagentLog = Join-Path $landedSessions '2026-10-06T10-00-00-000Z_fixture/Scout.jsonl'
        & $writeLog $mainLog 40
        & $writeLog $subagentLog 10
        $out = @(& $auditScript -RepoRoot $landedClone -SkipFetch -SkipDisk -SkipSessions -PassThru -PullRequestLookup $mergedStub -OrcaWorktreeJson $orcaJson -SessionsRoot $auditSessions -ClaudeProjectsRoot $auditClaude 6>&1 3>$null)
        $run = @($out | Where-Object { $_ -isnot [Management.Automation.InformationRecord] })[-1]
        $hostLines = @($out | Where-Object { $_ -is [Management.Automation.InformationRecord] } | ForEach-Object { "$_" })
        $row = & $landedRow $run
        Assert-True ($row.State -eq 'landed' -and $row.Uncommitted -eq 0) "The live-session fixture is not a clean landed worktree: $($row.State) Un $($row.Uncommitted)"
        Assert-True ($row.LiveSession -eq $true -and $row.LiveSource -eq 'log' -and $row.LiveAge -is [TimeSpan] -and [Math]::Floor($row.LiveAge.TotalMinutes) -in 10, 11) "A subagent log written 10 min ago did not make the worktree live-session: LiveSession $($row.LiveSession) LiveSource $($row.LiveSource) LiveAge $($row.LiveAge)"
        Assert-True (-not (& $landedProposed $run)) 'A live-session worktree was proposed for removal.'
        $notProposed = @($hostLines | Where-Object { $_ -like '  not proposed: *landed-wt  squash-landed  live-session 1[01]m  (merged PR #7;*' })
        Assert-True ($notProposed.Count -eq 1) "The audit did not explain the held-back live-session worktree:`n$($hostLines -join "`n")"
        & $writeLog $subagentLog 40
        $run = & $auditRun $mergedStub $orcaJson
        $row = & $landedRow $run
        Assert-True ($row.LiveSession -eq $false -and $row.LiveSource -eq 'none' -and $null -eq $row.LiveAge) "Session logs 40 min old still made the worktree live-session: LiveSession $($row.LiveSession) LiveSource $($row.LiveSource) LiveAge $($row.LiveAge)"
        Assert-True (& $landedProposed $run) 'A clean landed worktree whose session logs are 40 min old was not proposed for removal.'
        & $writeLog $claudeLog 10
        $run = & $auditRun $mergedStub $orcaJson
        $row = & $landedRow $run
        Assert-True ($row.LiveSession -eq $true -and -not (& $landedProposed $run)) "A Claude Code log written 10 min ago did not make the worktree live-session: LiveSession $($row.LiveSession)"
        # Every log is 40 min old again, so only the running process can hold the worktree back.
        & $writeLog $claudeLog 40
        $sleepScript = Join-Path $fixture 'audit-sleeper.ts'
        Write-Fixture $sleepScript "await Bun.sleep(120_000);`n"
        $sleeper = Start-Process -FilePath 'bun' -ArgumentList ('"' + $sleepScript + '"') -WindowStyle Hidden -PassThru
        $leaf = (Split-Path -Leaf (& $norm $landedWt)) -replace '[^A-Za-z0-9._-]+', '-'
        $processLease = Join-Path $env:Y4NGZ_SESSION_LEASE_DIR "$leaf-$($sleeper.Id).json"
        Write-Fixture $processLease (ConvertTo-Json -InputObject ([ordered]@{
            version = 1; worktreePath = (& $norm $landedWt); pid = $sleeper.Id; image = 'bun.exe'
            createdAt = $sleeper.StartTime.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", [Globalization.CultureInfo]::InvariantCulture)
            sessionId = 'fixture-session'; orcaWorktreeId = $null; orcaTerminalHandle = $null
            dispatched = $false; taskId = $null; dispatchId = $null; startedAt = $null; lastTurnAt = $null
        }))
        $out = @(& $auditScript -RepoRoot $landedClone -SkipFetch -SkipDisk -SkipSessions -PassThru -PullRequestLookup $mergedStub -OrcaWorktreeJson $orcaJson -SessionsRoot $auditSessions -ClaudeProjectsRoot $auditClaude 6>&1 3>$null)
        $run = @($out | Where-Object { $_ -isnot [Management.Automation.InformationRecord] })[-1]
        $hostLines = @($out | Where-Object { $_ -is [Management.Automation.InformationRecord] } | ForEach-Object { "$_" })
        $row = & $landedRow $run
        Assert-True ($row.LiveSession -eq $true -and $row.LiveSource -eq 'process' -and $null -eq $row.LiveAge) "A lease naming a running bun process did not make the worktree live-session by process: LiveSession $($row.LiveSession) LiveSource $($row.LiveSource) LiveAge $($row.LiveAge)"
        Assert-True (-not (& $landedProposed $run)) 'A worktree with a running session process was proposed for removal.'
        $procLines = @($hostLines | Where-Object { $_ -like '  not proposed: *landed-wt  squash-landed  live-session proc  (merged PR #7;*' })
        Assert-True ($procLines.Count -eq 1) "The audit did not explain the held-back worktree with a running session process:`n$($hostLines -join "`n")"
        Assert-True (@($hostLines | Where-Object { $_ -like '--- Propose removal (State landed or done, Un 0 apart from stale sync copies, no running session and no session log in 30 min,*' }).Count -eq 1) "The audit's proposal header does not name the done state, the stale-copy allowance and the running-session rule:`n$($hostLines -join "`n")"
    }
    finally {
        if ($null -ne $sleeper) { Stop-Process -Id $sleeper.Id -Force -ErrorAction SilentlyContinue }
        if ($null -ne $processLease -and (Test-Path -LiteralPath $processLease)) { Remove-Item -LiteralPath $processLease -Force }
    }
    Pass 'A clean landed worktree whose omp log (a subagent log one folder deeper included) or Claude Code log is under 30 min old is live-session (source log), carries LiveSession and LiveAge, is never proposed for removal and is named as not proposed with its age; at 40 min it is proposed again. A lease naming a running bun process holds it back as live-session (source process, no LiveAge, shown as proc) with every log 40 min old.'

    # A gate nobody exercises is a comment. Drive the real hook from a fixture
    # repository of its own that holds no approval or standing grant file, so
    # the verdict never depends on a grant recorded for live work.
    $gate = Join-Path $repoRoot '.claude/hooks/enforce-git-gates.js'
    Assert-True (Test-Path -LiteralPath $gate) 'The git approval gate is missing.'
    $gateFixture = Join-Path $fixture 'gate project'
    & git init --quiet -b task/gate-fixture $gateFixture
    if ($LASTEXITCODE -ne 0) { throw 'Gate fixture git init failed.' }
    $previousProjectDir = $env:CLAUDE_PROJECT_DIR
    $env:CLAUDE_PROJECT_DIR = $gateFixture
    try {
        foreach ($blocked in @(
                'orca worktree rm --worktree active --force',
                'git worktree remove ../feature',
                'git worktree prune',
                'git branch -D feature/x',
                'powershell -File .agents/scripts/clean-landed-branches.ps1 -Apply')) {
            $verdict = Invoke-Gate -GatePath $gate -Command $blocked
            Assert-True ($verdict.Code -eq 2) "Destroying work was allowed without a grant: $blocked"
            Assert-True ($verdict.Message -match 'worktree') "Refusal did not name the missing grant: $blocked"
        }
        foreach ($allowed in @(
                'git worktree list --porcelain',
                'orca worktree create --name task --agent omp',
                'orca worktree set --worktree active --comment done',
                'git branch -vv --sort=-committerdate',
                'powershell -File .agents/scripts/clean-landed-branches.ps1 -SkipFetch')) {
            $verdict = Invoke-Gate -GatePath $gate -Command $allowed
            Assert-True ($verdict.Code -eq 0) "An inspection command was refused: $allowed"
        }
        # Reports and messages name these commands constantly. A gate that
        # refuses a command because its heredoc mentions one is unusable.
        $prose = "gh pr create --body-file - <<'BODY'`nWe should run orca worktree rm and git branch -D later.`nBODY"
        $verdict = Invoke-Gate -GatePath $gate -Command $prose
        Assert-True ($verdict.Code -eq 0) 'A heredoc that only mentions a gated command was refused.'
        $real = "git commit -F - <<'MSG'`nremove the stale worktree`nMSG"
        $verdict = Invoke-Gate -GatePath $gate -Command $real
        Assert-True ($verdict.Code -eq 2) 'A real commit outside the heredoc was not gated.'
        Assert-True ($verdict.Message -match 'commit') 'Refusal did not name the commit grant.'
    }
    finally { $env:CLAUDE_PROJECT_DIR = $previousProjectDir }
    Pass 'Removing a worktree or a branch needs a grant; inspecting them does not.'

    # Lawson's standing grant covers a plain commit or push of the session's own
    # task branch and nothing else. Both harnesses enforce it, so drive both.
    # User and system Git config are hidden so a personal push setting cannot
    # change a verdict.
    $ompGate = Join-Path $repoRoot '.omp/hooks/pre/git-gates.ts'
    Assert-True ($null -ne (Get-Command bun -ErrorAction SilentlyContinue)) 'bun is required to drive the oh-my-pi gate.'
    $script:ompDriver = Join-Path $fixture 'omp-gate-driver.ts'
    Write-Fixture $script:ompDriver @'
import { pathToFileURL } from "node:url";
const input = JSON.parse(await Bun.stdin.text());
const hook = (await import(pathToFileURL(input.hook).href)).default;
let handler: any;
hook({ on: (event: string, fn: any) => { if (event === "tool_call") handler = fn; } });
const ctx = { cwd: input.cwd, sessionManager: { getSessionId: () => input.sessionId } };
const result = await handler({ toolName: "bash", input: { command: input.command } }, ctx);
if (result?.block) { process.stderr.write(`${result.reason}\n`); process.exit(2); }
'@
    $branch = 'task/standing-fixture'
    $standingRepo = Join-Path $fixture 'standing project'
    $otherRepo = Join-Path $fixture 'other project'
    # Extra keys prove the gate, not the file, limits what a standing grant covers.
    $standingJson = '{"commit":true,"push":true,"draftPr":true,"merge":true,"rewriteHistory":true,"worktree":true}'
    foreach ($repo in @($standingRepo, $otherRepo)) {
        & git init --quiet -b $branch $repo
        if ($LASTEXITCODE -ne 0) { throw 'Standing fixture git init failed.' }
        Write-Fixture (Join-Path $repo '.claude/approvals.standing.json') $standingJson
    }
    # Recorded once in the canonical checkout, it serves the linked worktree.
    Write-Fixture (Join-Path $canonical '.claude/approvals.standing.json') $standingJson
    $localGrant = Join-Path $standingRepo '.claude/approvals.local.json'
    $emptyConfig = Join-Path $fixture 'empty.gitconfig'
    Write-Fixture $emptyConfig ''
    $previousGlobal = $env:GIT_CONFIG_GLOBAL
    $previousNoSystem = $env:GIT_CONFIG_NOSYSTEM
    $previousProjectDir = $env:CLAUDE_PROJECT_DIR
    $env:GIT_CONFIG_GLOBAL = $emptyConfig
    $env:GIT_CONFIG_NOSYSTEM = '1'
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            $env:CLAUDE_PROJECT_DIR = $standingRepo
            & git -C $standingRepo symbolic-ref HEAD "refs/heads/$branch"
            foreach ($allowed in @(
                    'git commit -m "fixture"',
                    "git commit -F - <<'MSG'`nfixture`nMSG",
                    'git push',
                    'git push -u origin HEAD',
                    "git push origin $branch",
                    "git fetch origin && git push origin HEAD:refs/heads/$branch")) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                Assert-True ($verdict.Code -eq 0) "${harness}: the standing grant refused: $allowed $($verdict.Message)"
            }
            foreach ($blocked in @(
                    'git push origin main',
                    'git push origin HEAD:main',
                    "git push origin ${branch}:task/other",
                    'git push origin other-branch',
                    "git push --force origin $branch",
                    "git push --force-with-lease origin $branch",
                    "git push --force-with-lease=${branch}:abc123 origin $branch",
                    "git push origin +$branch",
                    "git push --delete origin $branch",
                    "git push origin :$branch",
                    'git push origin v1.0.0',
                    'git push origin refs/tags/v1.0.0',
                    'git push --tags',
                    'git push --mirror origin',
                    'git push --all origin',
                    'git push https://example.invalid/repo.git',
                    'git commit --amend -m "fixture"',
                    'git merge main',
                    'git rebase main',
                    'orca worktree rm --worktree active',
                    'git branch -D feature/x',
                    "git -C `"$otherRepo`" commit -m other")) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                Assert-True ($verdict.Code -eq 2) "${harness}: the standing grant allowed: $blocked (exit $($verdict.Code)) $($verdict.Message)"
            }
            # Configuration alone can send a plain push to another ref or push tags.
            $settings = [ordered]@{
                'push.default' = 'matching'
                "branch.$branch.merge" = 'refs/heads/main'
                'push.followTags' = 'true'
                'remote.origin.push' = 'refs/heads/*:refs/heads/*'
            }
            foreach ($setting in $settings.GetEnumerator()) {
                & git -C $standingRepo config $setting.Key $setting.Value
                $verdict = Invoke-Gate -GatePath $gatePath -Command 'git push'
                & git -C $standingRepo config --unset $setting.Key
                Assert-True ($verdict.Code -eq 2) "${harness}: a plain push was allowed with $($setting.Key)=$($setting.Value)"
            }
            # AGENTS.md and CLAUDE.md are never committed, standing grant or not,
            # and a staging check that cannot run refuses rather than passes.
            Write-Fixture (Join-Path $standingRepo 'AGENTS.md') 'local only'
            & git -C $standingRepo add AGENTS.md
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"'
            & git -C $standingRepo rm --cached --quiet AGENTS.md
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'staged') "${harness}: a commit with AGENTS.md staged was allowed. $($verdict.Message)"
            $index = Join-Path $standingRepo '.git/index'
            Write-Fixture $index 'not an index'
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"'
            Remove-Item -LiteralPath $index -Force
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'staged files') "${harness}: a commit was allowed when the staging check could not run (exit $($verdict.Code)). $($verdict.Message)"
            # A per-conversation grant still covers what the standing one never does.
            $expires = (Get-Date).ToUniversalTime().AddHours(1).ToString('o')
            foreach ($session in @('fixture-session', 'other-session')) {
                Write-Fixture $localGrant "{`"branch`":`"$branch`",`"expiresAt`":`"$expires`",`"evidence`":`"fixture`",`"sessionId`":`"$session`",`"grants`":{`"merge`":true}}"
                $verdict = Invoke-Gate -GatePath $gatePath -Command 'git merge main'
                if ($session -eq 'fixture-session') {
                    Assert-True ($verdict.Code -eq 0) "${harness}: a per-conversation merge grant was ignored. $($verdict.Message)"
                }
                else {
                    Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'different') "${harness}: another session's merge grant was honoured."
                }
            }
            Remove-Item -LiteralPath $localGrant -Force

            & git -C $standingRepo symbolic-ref HEAD refs/heads/main
            foreach ($blocked in @('git commit -m "fixture"', 'git push', 'git push origin main')) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                Assert-True ($verdict.Code -eq 2) "${harness}: the standing grant allowed on main: $blocked"
            }

            $env:CLAUDE_PROJECT_DIR = $worktree
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"'
            Assert-True ($verdict.Code -eq 0) "${harness}: the canonical checkout's standing grant did not reach its worktree. $($verdict.Message)"

            $env:CLAUDE_PROJECT_DIR = $gateFixture
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"'
            Assert-True ($verdict.Code -eq 2) "${harness}: a commit was allowed with no standing or local grant."
            Assert-True ($verdict.Message -match 'commit') "${harness}: refusal did not name the commit grant."
        }
    }
    finally {
        $env:CLAUDE_PROJECT_DIR = $previousProjectDir
        $env:GIT_CONFIG_GLOBAL = $previousGlobal
        $env:GIT_CONFIG_NOSYSTEM = $previousNoSystem
    }
    Pass 'The standing grant allows only a plain commit or push of the own task branch, in both harness gates.'

    # A Thunderstore upload needs its own per-upload grant in both harness gates
    # (checkPublishGrant in .omp/hooks/lib/approvals.ts and its port in the Claude
    # Code gate): no boolean scope and no standing grant covers it, and reading or
    # naming the uploader never does. The disk override keeps the free space of C: out of the verdicts.
    $publishRepo = Join-Path $fixture 'publish project'
    $publishFolder = Join-Path $publishRepo 'release'
    [IO.Directory]::CreateDirectory($publishFolder) | Out-Null
    $publishBranch = 'task/publish-fixture'
    & git init --quiet -b $publishBranch $publishRepo
    if ($LASTEXITCODE -ne 0) { throw 'Publish fixture git init failed.' }
    $publishGrant = Join-Path $publishRepo '.claude/approvals.local.json'
    $chain = 'powershell -NoProfile -File release/publish-thunderstore.ps1 -Package'
    $writeGrant = {
        param([string]$Grants, [int]$Hours = 1, [string]$GrantBranch = $publishBranch, [string]$Session = 'fixture-session', [string]$Evidence = 'upload Y4NGZCore 1.0.16')
        $expires = (Get-Date).ToUniversalTime().AddHours($Hours).ToString('o')
        Write-Fixture $publishGrant "{`"branch`":`"$GrantBranch`",`"expiresAt`":`"$expires`",`"evidence`":`"$Evidence`",`"sessionId`":`"$Session`",`"grants`":$Grants}"
    }
    $coreGrant = '{"publish":[{"package":"Y4NGZCore","version":"1.0.16"}]}'
    $previousProjectDir = $env:CLAUDE_PROJECT_DIR
    $previousFreeBytes = $env:Y4NGZ_FREE_BYTES
    $env:CLAUDE_PROJECT_DIR = $publishRepo
    $env:Y4NGZ_FREE_BYTES = '1099511627776'
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            $uploads = @(
                "$chain Y4NGZCore",
                './release/publish-thunderstore.ps1 -Package Y4NGZCore -DryRun:$false',
                'powershell -File .agents/scripts/thunderstore-upload.ps1 -ZipPath x.zip -Name Y4NGZCore -Version 1.0.16',
                'tcli publish --file x.zip',
                'curl -X POST https://thunderstore.io/api/experimental/usermedia/initiate-upload/',
                'Invoke-RestMethod -Method Post -Uri https://thunderstore.io/api/experimental/submission/submit/',
                'cat ~/.thunderstore/Y4NGZ313.token',
                'Get-Content $env:USERPROFILE\.thunderstore\Y4NGZ313.token',
                "bash -c `"$chain Y4NGZCore`"",
                '& ./release/publish-thunderstore.ps1 -Package Y4NGZCore',
                'pwsh -NoProfile -File release/publish-thunderstore.ps1 -Package Y4NGZCore',
                'python -c "import requests; requests.post(''https://thunderstore.io/api/experimental/usermedia/initiate-upload/'')"')
            foreach ($blocked in $uploads) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'publish') "${harness}: an upload was allowed without a grant: $blocked (exit $($verdict.Code)) $($verdict.Message)"
            }
            $harmless = @(
                "$chain Y4NGZCore -DryRun",
                'cat release/publish-thunderstore.ps1',
                'grep -n Bearer .agents/scripts/thunderstore-upload.ps1',
                'curl -s https://thunderstore.io/api/experimental/package/Y4NGZ313/Y4NGZCore/',
                'orca orchestration send --body "ran publish-thunderstore.ps1 -Package Y4NGZCore"',
                'gh pr create --title "tcli publish notes"',
                "cat <<'NOTE'`npowershell -File .agents/scripts/thunderstore-upload.ps1 -Name Y4NGZCore`nNOTE",
                "sed -i 's/manual upload/thunderstore-upload.ps1/' docs/example.md",
                "perl -pi -e 's#x#/api/experimental/submission/submit/#' docs/a.md",
                "Set-Content docs/a.md 'run release/publish-thunderstore.ps1'")
            foreach ($allowed in $harmless) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                Assert-True ($verdict.Code -eq 0) "${harness}: a command that only reads or names an upload was refused: $allowed $($verdict.Message)"
            }

            & $writeGrant $coreGrant
            foreach ($allowed in @("$chain Y4NGZCore", 'tcli publish --file x.zip', 'cat ~/.thunderstore/Y4NGZ313.token')) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                Assert-True ($verdict.Code -eq 0) "${harness}: a valid publish grant refused: $allowed $($verdict.Message)"
            }
            $verdict = Invoke-Gate -GatePath $gatePath -Command "$chain LethalCCTV"
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'publish') "${harness}: a grant for Y4NGZCore covered another package. $($verdict.Message)"
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git merge main'
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'merge') "${harness}: a publish-only grant allowed a merge. $($verdict.Message)"
            # The grant names the version too: a command naming another one is refused.
            $upload = 'powershell -File .agents/scripts/thunderstore-upload.ps1 -ZipPath x.zip -Name Y4NGZCore'
            foreach ($allowed in @("$upload -Version 1.0.16", "$upload -Version:1.0.16")) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                Assert-True ($verdict.Code -eq 0) "${harness}: a grant for version 1.0.16 refused: $allowed $($verdict.Message)"
            }
            foreach ($blocked in @("$upload -Version 1.0.17", "$upload -Version:1.0.17")) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'publish') "${harness}: a grant for version 1.0.16 covered: $blocked $($verdict.Message)"
            }
            # The approval file is read from the checkout root, whichever folder the command runs in.
            $env:CLAUDE_PROJECT_DIR = $publishFolder
            $verdict = Invoke-Gate -GatePath $gatePath -Command "$chain Y4NGZCore"
            $env:CLAUDE_PROJECT_DIR = $publishRepo
            Assert-True ($verdict.Code -eq 0) "${harness}: the publish grant at the checkout root was not found from a subfolder. $($verdict.Message)"

            $invalid = [ordered]@{
                'expired'            = { & $writeGrant $coreGrant -1 }
                'another branch'     = { & $writeGrant $coreGrant 1 'task/other' }
                'another session'    = { & $writeGrant $coreGrant 1 $publishBranch 'other-session' }
                'no evidence'        = { & $writeGrant $coreGrant 1 $publishBranch 'fixture-session' '' }
                'expiry 3 h ahead'   = { & $writeGrant $coreGrant 3 }
                'publish true'       = { & $writeGrant '{"publish":true}' }
                'publish an object'  = { & $writeGrant '{"publish":{"package":"Y4NGZCore"}}' }
                'publish no entries' = { & $writeGrant '{"publish":[]}' }
                'entry without version' = { & $writeGrant '{"publish":[{"package":"Y4NGZCore"}]}' }
                'blank evidence'     = { & $writeGrant $coreGrant 1 $publishBranch 'fixture-session' '   ' }
                'merge only'         = { & $writeGrant '{"merge":true}' }
            }
            foreach ($case in $invalid.GetEnumerator()) {
                & $case.Value
                $verdict = Invoke-Gate -GatePath $gatePath -Command "$chain Y4NGZCore"
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'publish') "${harness}: an upload was allowed with the grant '$($case.Key)'. (exit $($verdict.Code)) $($verdict.Message)"
            }
            # publish-thunderstore.ps1 stages a Release build, dry run or not; naming it does not.
            $env:Y4NGZ_FREE_BYTES = '1073741824'
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'orca orchestration send --body "ran publish-thunderstore.ps1"'
            Assert-True ($verdict.Code -eq 0) "${harness}: naming the chain was refused by the disk gate. $($verdict.Message)"
            $verdict = Invoke-Gate -GatePath $gatePath -Command "$chain Y4NGZCore -DryRun"
            $env:Y4NGZ_FREE_BYTES = '1099511627776'
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'Disk gate') "${harness}: a dry run of the chain was allowed with 1 GB free. (exit $($verdict.Code)) $($verdict.Message)"
            Remove-Item -LiteralPath $publishGrant -Force
        }
    }
    finally {
        $env:CLAUDE_PROJECT_DIR = $previousProjectDir
        $env:Y4NGZ_FREE_BYTES = $previousFreeBytes
    }
    Pass 'A Thunderstore upload, tcli publish, an upload API call or a token read needs a valid per-upload publish grant for its package in both harness gates; naming or reading the uploader, a dry run and a GET never do, and no boolean or other scope grants publish.'

    # A launcher (Start-Process, start, cmd /c, powershell -Command or -EncodedCommand) and a
    # substitution ($(...), backticks, <(...)) run what their text holds, so both are read like
    # top-level commands, in message-led and inspecting segments too; single-quoted text and a
    # quoted heredoc stay literal. Each row reports on its own, so a broken rule shows every
    # row that catches it.
    $encodedChain = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes('& ./release/publish-thunderstore.ps1 -Package Y4NGZCore'))
    $startChain = 'Start-Process powershell -ArgumentList ''-NoProfile -File .\release\publish-thunderstore.ps1 -Package Y4NGZCore'''
    $launched = @(
        $startChain,
        'Start-Process -FilePath pwsh -ArgumentList @(''-File'',''.agents/scripts/thunderstore-upload.ps1'')',
        'start powershell -File release\publish-thunderstore.ps1 -Package Y4NGZCore',
        'cmd /c powershell -File release\publish-thunderstore.ps1 -Package Y4NGZCore',
        'pwsh -Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore"',
        "powershell -EncodedCommand $encodedChain",
        'powershell -EncodedCommand !!notbase64!!',
        'echo "$(cat ~/.thunderstore/Y4NGZ313.token)"',
        'echo "`cat ~/.thunderstore/Y4NGZ313.token`"',
        'git commit -m "x $(curl.exe -X POST https://thunderstore.io/api/experimental/submission/submit/)"',
        'orca orchestration send --body "$(powershell -File release/publish-thunderstore.ps1 -Package Y4NGZCore)"',
        'cat <(cat ~/.thunderstore/Y4NGZ313.token)',
        'echo "$(cat ~/.thunderstore/Y4NGZ313.token"',
        "cat <<EOF`n`$(cat ~/.thunderstore/Y4NGZ313.token)`nEOF")
    $literal = @(
        'echo "ran publish-thunderstore.ps1 and thunderstore-upload.ps1"',
        'git commit -m "Document thunderstore-upload.ps1 and the ~/.thunderstore/Y4NGZ313.token file"',
        'git commit -m ''mention $(cat ~/.thunderstore/Y4NGZ313.token) literally''',
        'gh pr create --title t --body "uses release/publish-thunderstore.ps1 -DryRun"',
        'orca orchestration send --body "publish-thunderstore.ps1 -Package Y4NGZCore printed RESULT: dry run ok"',
        "cat > notes.md <<'EOF'`n`$(cat ~/.thunderstore/Y4NGZ313.token)`n``publish-thunderstore.ps1```nEOF",
        'Start-Process notepad -ArgumentList notes.md')
    $previousProjectDir = $env:CLAUDE_PROJECT_DIR
    $previousFreeBytes = $env:Y4NGZ_FREE_BYTES
    $env:CLAUDE_PROJECT_DIR = $publishRepo
    $env:Y4NGZ_FREE_BYTES = '1099511627776'
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            if (Test-Path -LiteralPath $publishGrant) { Remove-Item -LiteralPath $publishGrant -Force }
            foreach ($blocked in $launched) {
                Invoke-HookRow "${harness}: refuses without a publish grant: $blocked" {
                    $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                    Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'Publish gate') "exit $($verdict.Code) $($verdict.Message)"
                }
            }
            foreach ($allowed in $literal) {
                Invoke-HookRow "${harness}: allows without a publish grant: $allowed" {
                    $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                    # A commit or pull request still meets the git gate, which is not under test here.
                    Assert-True ($verdict.Message -notmatch 'Publish gate' -and ($allowed -match '^(?:git|gh) ' -or $verdict.Code -eq 0)) "exit $($verdict.Code) $($verdict.Message)"
                }
            }
            & $writeGrant $coreGrant
            Invoke-HookRow "${harness}: allows a launched chain under a valid grant" {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $startChain
                Assert-True ($verdict.Code -eq 0) "exit $($verdict.Code) $($verdict.Message)"
            }
            $env:Y4NGZ_FREE_BYTES = '1073741824'
            Invoke-HookRow "${harness}: the disk gate refuses a launched chain with 1 GB free" {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $startChain
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'Disk gate') "exit $($verdict.Code) $($verdict.Message)"
            }
            $env:Y4NGZ_FREE_BYTES = '1099511627776'
            Remove-Item -LiteralPath $publishGrant -Force
        }
    }
    finally {
        $env:CLAUDE_PROJECT_DIR = $previousProjectDir
        $env:Y4NGZ_FREE_BYTES = $previousFreeBytes
    }

    # An encoded PowerShell command is decoded and read like a top-level command, whatever
    # spelling or launcher carries it; one the hook cannot decode is refused, grant or not.
    # -DryRun waives only the chain or uploader it is an argument of. A heredoc opener inside
    # a quote is text. A very deep nesting never throws: it refuses only text that mentions
    # an upload, a token file or an endpoint.
    $encodedRead = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes('Get-Content ~/.thunderstore/Y4NGZ313.token'))
    $encodedDate = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes('Get-Date'))
    $nest = { param([string]$Inner, [int]$Depth) $text = $Inner; 1..$Depth | ForEach-Object { $text = 'echo "$(' + $text + ')"' }; $text }
    $deepTrigger = & $nest 'cat ~/.thunderstore/Y4NGZ313.token' 200
    $deepPlain = & $nest 'date' 200
    $hugeTrigger = & $nest 'cat ~/.thunderstore/Y4NGZ313.token' 5000
    $hugePlain = & $nest 'date' 5000
    $messageHeredoc = @('git commit -m "$(cat <<''EOF''', 'ran publish-thunderstore.ps1 and $(cat ~/.thunderstore/Y4NGZ313.token)', 'EOF', ')"') -join "`n"
    $encodedRefused = @(
        "Start-Process powershell -ArgumentList '-EncodedCommand $encodedRead'",
        "saps powershell -ArgumentList '-EncodedCommand $encodedRead'",
        "start powershell -EncodedCommand $encodedRead",
        "Start-Process -FilePath pwsh -ArgumentList @('-enc','$encodedChain')",
        "cmd /c powershell -ec $encodedChain",
        "powershell -ec $encodedChain",
        "powershell -en $encodedChain",
        "powershell -enc $encodedChain",
        "powershell /enc $encodedChain",
        "powershell.exe -ENCODEDCOMMAND $encodedChain",
        'Start-Process powershell -ArgumentList ''-Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore; Write-Output -DryRun"''',
        "echo `"<<EOF`n`$(cat ~/.thunderstore/Y4NGZ313.token)`nEOF`n`"",
        'powershell -Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore -DryRun:$false"',
        'powershell -Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore; & ./other.ps1 -DryRun"',
        'Start-Process powershell -ArgumentList ''-Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore $(Get-Date) -DryRun"''',
        $deepTrigger,
        $hugeTrigger)
    $encodedAllowed = @(
        "powershell -enc $encodedDate",
        'powershell -Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore -DryRun"',
        "echo '<<EOF`n`$(cat ~/.thunderstore/Y4NGZ313.token)`nEOF`n'",
        $messageHeredoc,
        'powershell -Command "& ./release/publish-thunderstore.ps1 -Package Y4NGZCore -dryrun:$true"',
        $deepPlain,
        $hugePlain)
    $env:CLAUDE_PROJECT_DIR = $publishRepo
    $env:Y4NGZ_FREE_BYTES = '1099511627776'
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            if (Test-Path -LiteralPath $publishGrant) { Remove-Item -LiteralPath $publishGrant -Force }
            foreach ($blocked in $encodedRefused) {
                Invoke-HookRow "${harness}: refuses without a publish grant: $($blocked.Substring(0, [Math]::Min(120, $blocked.Length)))" {
                    $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked
                    Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'Publish gate') "exit $($verdict.Code) $($verdict.Message)"
                }
            }
            foreach ($allowed in $encodedAllowed) {
                Invoke-HookRow "${harness}: allows without a publish grant: $($allowed.Substring(0, [Math]::Min(120, $allowed.Length)))" {
                    $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                    Assert-True ($verdict.Message -notmatch 'Publish gate' -and ($allowed -match '^git ' -or $verdict.Code -eq 0)) "exit $($verdict.Code) $($verdict.Message)"
                }
            }
            & $writeGrant $coreGrant
            Invoke-HookRow "${harness}: allows an encoded chain under a valid grant" {
                $verdict = Invoke-Gate -GatePath $gatePath -Command "powershell -ec $encodedChain"
                Assert-True ($verdict.Code -eq 0) "exit $($verdict.Code) $($verdict.Message)"
            }
            foreach ($unreadable in @('powershell -ec !!notbase64!!', "Start-Process powershell -ArgumentList '-EncodedCommand !!notbase64!!'")) {
                Invoke-HookRow "${harness}: refuses an encoded command it cannot read even under a valid grant: $unreadable" {
                    $verdict = Invoke-Gate -GatePath $gatePath -Command $unreadable
                    Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'Publish gate' -and $verdict.Message -match 'cannot read') "exit $($verdict.Code) $($verdict.Message)"
                }
            }
            Remove-Item -LiteralPath $publishGrant -Force
        }
    }
    finally {
        $env:CLAUDE_PROJECT_DIR = $previousProjectDir
        $env:Y4NGZ_FREE_BYTES = $previousFreeBytes
    }

    # Moving a card to completed or in-review waits for the worktree's
    # artifacts folder to fit its limit, in both harness gates. The seams
    # shrink 5 GB to 1 KB, put the artifacts tree in the fixture and hand the
    # gate an Orca list with no coordinator; the fixture checkout carries the
    # shared helpers it runs. Only a segment led by `orca worktree set` with
    # its own --workspace-status counts, never quoted text that names one.
    $gateScripts = Join-Path $gateFixture '.agents/scripts'
    [IO.Directory]::CreateDirectory($gateScripts) | Out-Null
    foreach ($helper in @('artifacts-root.ps1', 'artifact-rules.ps1')) { Copy-Item -LiteralPath (Join-Path $repoRoot ".agents/scripts/$helper") -Destination $gateScripts }
    $gateArtifacts = Join-Path $fixture 'gate artifacts'
    $gateFolder = [IO.Path]::GetFullPath((Join-Path (Join-Path $gateArtifacts 'gate project') 'gate project'))
    Write-Fixture (Join-Path $gateFolder 'capture.bin') ('x' * 4096)
    $gateOrcaJson = Join-Path $fixture 'gate-orca.json'
    Write-Fixture $gateOrcaJson '{"result":{"worktrees":[]}}'
    $seams = @{ CLAUDE_PROJECT_DIR = $gateFixture; Y4NGZ_ARTIFACTS_ROOT = $gateArtifacts; Y4NGZ_FOLDER_LIMIT_BYTES = '1024'; Y4NGZ_ORCA_WORKTREE_JSON = $gateOrcaJson }
    $previousSeams = @{}
    foreach ($name in @($seams.Keys)) {
        $previousSeams[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $seams[$name])
    }
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            foreach ($closing in @(
                    'orca worktree set --worktree active --workspace-status completed --comment "done"',
                    'orca worktree set --worktree active --workspace-status=in-review')) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $closing
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message.Contains($gateFolder) -and $verdict.Message.Contains('clean-artifacts.ps1 -Apply')) "${harness}: moving a card to a finished column over the artifacts limit was not refused by folder and cleaner (exit $($verdict.Code)): $closing $($verdict.Message)"
                Assert-True ($verdict.Message.Contains(' is 0.0 GB (limit 0.0 GB)')) "${harness}: the artifacts gate did not give size and limit to one decimal: $($verdict.Message)"
            }
            foreach ($allowed in @(
                    'orca worktree set --worktree active --workspace-status in-progress --comment "working"',
                    'orca worktree set --worktree active --comment "next: --workspace-status completed once verified"',
                    'gh pr comment 12 --body "then run orca worktree set --worktree active --workspace-status completed and close"',
                    'orca worktree show --worktree active --json')) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed
                Assert-True ($verdict.Code -eq 0) "${harness}: the artifacts gate refused: $allowed $($verdict.Message)"
            }
        }
    }
    finally {
        foreach ($name in @($previousSeams.Keys)) { [Environment]::SetEnvironmentVariable($name, $previousSeams[$name]) }
    }
    Pass 'Both harness gates refuse moving an Orca card to completed or in-review while its artifacts folder is over the limit, naming the folder, both sizes to one decimal and the cleaner, and allow other statuses, quoted mentions and inspection.'

    # Removing a worktree whose session wrote a log in the last 30 minutes is
    # refused by both harness gates before any grant is read, so a recorded
    # worktree grant never overrides it; at 40 min the grant decides again. The
    # log is a subagent's, one folder below the session folder omp gives the
    # path. The run's empty lease folder keeps every running session's lease out of
    # the verdict (session-lease-liveness.ps1 drives the lease rule).
    # Quotes anywhere in the selector word name the same folder. A removal
    # whose folder the gate cannot resolve (inside another shell's command
    # string, or a loop over a variable) is refused outright, while the plain
    # command on a worktree with no recent session log still reaches the grant.
    $liveWt = [IO.Path]::GetFullPath((Join-Path $fixture 'live wt'))
    $coldWt = [IO.Path]::GetFullPath((Join-Path $fixture 'cold-wt'))
    $gateSessions = Join-Path $fixture 'gate sessions'
    $liveLog = Join-Path (Join-Path $gateSessions (& $ompSlug $liveWt)) '2026-10-06T10-00-00-000Z_fixture/Scout.jsonl'
    $liveMessages = @(10, 11 | ForEach-Object { "Live session: $liveWt has a session log written ${_}m ago; a worktree with a running session or a session log under 30 min old is never removed. Wait for the session to close, or ask Lawson." })
    $unresolvedMessage = 'Live-session check: cannot resolve the worktree being removed from this command; run orca worktree rm --worktree path:<absolute path> as a plain command.'
    $removals = @(
        "orca worktree rm --worktree `"path:$liveWt`" --force",
        "orca worktree rm --worktree path:`"$liveWt`"",
        "orca worktree rm --worktree=path:'$liveWt'",
        "git worktree remove `"$liveWt`"")
    $wrappedRemovals = @(
        "powershell -Command `"orca worktree rm --worktree path:$liveWt`"",
        'for w in a b; do orca worktree rm --worktree path:$w; done')
    $worktreeGrant = Join-Path $gateFixture '.claude/approvals.local.json'
    $grantExpiry = (Get-Date).ToUniversalTime().AddHours(1).ToString('o')
    $seams = @{ CLAUDE_PROJECT_DIR = $gateFixture; Y4NGZ_SESSIONS_ROOT = $gateSessions; Y4NGZ_CLAUDE_PROJECTS_ROOT = (Join-Path $fixture 'no claude projects') }
    $previousSeams = @{}
    foreach ($name in @($seams.Keys)) {
        $previousSeams[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $seams[$name])
    }
    try {
        foreach ($gatePath in @($gate, $ompGate)) {
            $harness = Split-Path -Leaf $gatePath
            & $writeLog $liveLog 10
            if (Test-Path -LiteralPath $worktreeGrant) { Remove-Item -LiteralPath $worktreeGrant -Force }
            $verdict = Invoke-Gate -GatePath $gatePath -Command $removals[0]
            Assert-True ($verdict.Code -eq 2 -and $liveMessages -ccontains $verdict.Message) "${harness}: removing a live-session worktree with no grant was not refused with the live-session message (exit $($verdict.Code)): $($verdict.Message)"
            Write-Fixture $worktreeGrant "{`"branch`":`"task/gate-fixture`",`"expiresAt`":`"$grantExpiry`",`"evidence`":`"fixture`",`"sessionId`":`"fixture-session`",`"grants`":{`"worktree`":true}}"
            foreach ($removal in $removals) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $removal
                Assert-True ($verdict.Code -eq 2 -and $liveMessages -ccontains $verdict.Message) "${harness}: a worktree grant let a live-session worktree go (exit $($verdict.Code)): $removal $($verdict.Message)"
            }
            foreach ($removal in $wrappedRemovals) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $removal
                Assert-True ($verdict.Code -eq 2 -and $verdict.Message -eq $unresolvedMessage) "${harness}: a removal whose worktree the gate cannot resolve was not refused with the cannot-resolve message (exit $($verdict.Code)): $removal $($verdict.Message)"
            }
            $verdict = Invoke-Gate -GatePath $gatePath -Command "orca worktree rm --worktree path:$coldWt"
            Assert-True ($verdict.Code -eq 0) "${harness}: a worktree grant did not allow the plain removal of a worktree with no session log (exit $($verdict.Code)): $($verdict.Message)"
            & $writeLog $liveLog 40
            foreach ($removal in $removals) {
                $verdict = Invoke-Gate -GatePath $gatePath -Command $removal
                Assert-True ($verdict.Code -eq 0) "${harness}: a worktree grant did not allow removing a worktree whose session log is 40 min old (exit $($verdict.Code)): $removal $($verdict.Message)"
            }
        }
    }
    finally {
        foreach ($name in @($previousSeams.Keys)) { [Environment]::SetEnvironmentVariable($name, $previousSeams[$name]) }
        if (Test-Path -LiteralPath $worktreeGrant) { Remove-Item -LiteralPath $worktreeGrant -Force }
    }
    Pass 'Both harness gates refuse orca worktree rm (selector quoted whole, after path: or after --worktree=) and git worktree remove on a worktree with a session log under 30 min old, with the live-session message, before any grant and even with a worktree grant; at 40 min the grant allows them. A removal inside powershell -Command or a loop over a variable is refused as unresolvable, and the plain command on a worktree with no session log is left to the grant.'

    # Both harnesses read the same approval file, so a rule added to one and
    # missed in the other is a silent hole.
    $pattern = [regex]'(?s)worktree:\s*new RegExp\((?<body>.*?)\n\s*"i",'
    $claudeRule = $pattern.Match((Get-Content -LiteralPath $gate -Raw))
    $ompRule = $pattern.Match((Get-Content -LiteralPath (Join-Path $repoRoot '.omp/hooks/pre/git-gates.ts') -Raw))
    Assert-True ($claudeRule.Success -and $ompRule.Success) 'One harness has no worktree gate.'
    $normalise = { param($text) ($text -replace '\s+', ' ').Trim() }
    Assert-True ((& $normalise $claudeRule.Groups['body'].Value) -eq (& $normalise $ompRule.Groups['body'].Value)) 'The two harness gates guard different commands.'
    Pass 'Both harness gates guard the same destructive commands.'

    # The free-space gate and the sweep's worktree grant have a standalone
    # check of their own that drives both harness gates from its own fixture.
    $diskGateCheck = Join-Path $repoRoot '.claude/hooks/tests/disk-and-sweep-gates.ps1'
    $diskGateOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $diskGateCheck)
    Assert-True ($LASTEXITCODE -eq 0) "The disk and sweep gate check failed:`n$(@($diskGateOutput | Where-Object { "$_" -like 'FAIL:*' }) -join "`n")"
    Pass 'Both harness gates refuse disk-heavy commands below 40 GB free and need a worktree grant for sweep-orphan-artifacts.ps1 -Apply.'

    # The session report's joins and verdicts have a standalone check of
    # their own that drives session-report.ps1 from its own fixture.
    $sessionReportCheck = Join-Path $repoRoot '.claude/hooks/tests/session-report-verdicts.ps1'
    $sessionReportOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $sessionReportCheck)
    Assert-True ($LASTEXITCODE -eq 0) "The session report verdict check failed:`n$(@($sessionReportOutput | Where-Object { "$_" -like 'FAIL:*' }) -join "`n")"
    Pass 'session-report.ps1 joins each omp main to its Orca pane, sorts its processes into roles and gives the active, waiting, idle, idle-done and orphan verdicts; it proposes closing only idle-done panes and -Apply on fixture input is a dry run.'

    # The health report's run-regressions argument parser has a Bun self-test of its own.
    $healthOutput = & { $ErrorActionPreference = 'Continue'; @(& bun (Join-Path $repoRoot '.agents/scripts/harness-health.selftest.ts') 2>&1 | ForEach-Object { "$_" }) }
    Assert-True ($LASTEXITCODE -eq 0) "The harness-health selftest failed:`n$($healthOutput -join "`n")"
    Pass 'harness-health.ts reads run-regressions arguments: value parameters, switches, bare all, all -BeforeLanding, -Changed, -Fast and shell separators.'

    # The skill lint's rules (front matter, description length, history in the body) have a fixture self-test of their own.
    $skillLintOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/skill-lint.selftest.ps1'))
    Assert-True ($LASTEXITCODE -eq 0) "The skill-lint selftest failed:`n$(@($skillLintOutput | Where-Object { "$_" -like 'FAIL:*' }) -join "`n")"
    Pass 'skill-lint.ps1 errors on a missing SKILL.md, broken front matter, a description over 30 words and history-only lines in a skill body, and only warns on other issue numbers, commit ids and dates.'

    # sync-skills.ps1 runs the lint beside it: a plain run prints the summary and never throws, -Check throws on an ERROR.
    $lintRepo = Join-Path $fixture 'lint-repo'
    $wordyDescription = (1..31 | ForEach-Object { "word$_" }) -join ' '
    Write-Fixture (Join-Path $lintRepo '.claude/skills/wordy/SKILL.md') "---`nname: wordy`ndescription: $wordyDescription`n---`nBody`n"
    $lintSync = @(& $skillSync -RepoRoot $lintRepo -NoLibrary)
    Assert-True (@($lintSync | Where-Object { "$_" -like 'Skill lint:*1 errors*' }).Count -eq 1) "A plain sync did not print the skill lint summary with 1 errors:`n$($lintSync -join "`n")"
    Expect-Failure { & $skillSync -RepoRoot $lintRepo -NoLibrary -Check } 'Skill lint found 1 errors*'
    Pass 'sync-skills.ps1 prints the skill lint summary on a plain run without throwing, and -Check throws when the lint finds an error.'

    # The harness store pruning rules have a standalone check of their own
    # that drives prune-harness-stores.ps1 from its own fixture.
    $pruneCheck = Join-Path $repoRoot '.claude/hooks/tests/prune-harness-stores.ps1'
    $pruneOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $pruneCheck)
    Assert-True ($LASTEXITCODE -eq 0) "The harness store pruning check failed:`n$(@($pruneOutput | Where-Object { "$_" -like 'FAIL:*' }) -join "`n")"
    Pass 'prune-harness-stores.ps1 archives only stale, unreferenced and non-live harness data, refuses a missing archive drive and leaves Orca codex homes and Gale profiles alone.'

    # Lease rule and Nz helper standalone check, then the lease extension's Bun test (stderr is relaxed in a child scope).
    $leaseOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.claude/hooks/tests/session-lease-liveness.ps1'))
    Assert-True ($LASTEXITCODE -eq 0) "The session lease liveness check failed:`n$(@($leaseOutput | Where-Object { "$_" -like 'FAIL:*' }) -join "`n")"
    $leaseBun = & { $ErrorActionPreference = 'Continue'; @(& bun test (Join-Path $repoRoot '.claude/hooks/tests/session-lease-extension.test.ts') 2>&1 | ForEach-Object { "$_" }) }
    Assert-True ($LASTEXITCODE -eq 0) "The session lease extension test failed:`n$(@($leaseBun | Where-Object { $_ -like '(fail)*' -or $_ -like 'error:*' }) -join "`n")"
    Pass 'Get-SessionLiveness counts a lease live only while its pid runs as bun or omp with the recorded creation time, deletes stale leases, keeps unparseable ones and applies the 30 min log rule; both harness gates refuse with the process or the log message; worktree-dirt.ps1 tells sync noise from real work; the lease extension test passes.'
    $hooksBun = & { $ErrorActionPreference = 'Continue'; @(& bun test (Join-Path $repoRoot '.claude/hooks/tests/omp-hooks.test.ts') 2>&1 | ForEach-Object { "$_" }) }
    Assert-True ($LASTEXITCODE -eq 0) "The omp hooks test failed:`n$(@($hooksBun | Where-Object { $_ -like '(fail)*' -or $_ -like 'error:*' }) -join "`n")"
    Pass 'The omp hooks test passes: session kinds, the delegation counter and the done reminder.'

    # The account-split and handoff hooks decide from session entries and usage
    # health. Drive their exports, and replay their events against recording
    # fakes, through the real modules.
    $splitHook = Join-Path $repoRoot '.omp/hooks/pre/anthropic-split.ts'
    $handoffHook = Join-Path $repoRoot '.omp/hooks/pre/handoff-prompt.ts'
    $script:hookDriver = Join-Path $fixture 'omp-hook-driver.ts'
    Write-Fixture $script:hookDriver @'
import { pathToFileURL } from "node:url";
const input = JSON.parse(await Bun.stdin.text());
const mod = await import(pathToFileURL(input.hook).href);
// Registers the hook on a recording `pi`; `extra` reaches the factory after it.
function register(...extra: unknown[]) {
  const handlers: Record<string, (event: unknown, ctx: unknown) => Promise<any>> = {};
  const logs: { level: string; message: string; data: unknown }[] = [];
  const log = (level: string) => (message: string, data: unknown) => { logs.push({ level, message, data }); };
  const pi = { on: (event: string, fn: any) => { handlers[event] = fn; }, logger: { debug: log("debug"), info: log("info"), warn: log("warn") } };
  mod.default(pi, ...extra);
  return { handlers, logs };
}
// A recording auth store and a ctx on `model` for one fixture session.
function sessionCtx(session: any, model: unknown) {
  const pinned: number[] = [];
  const healthModels: string[] = [];
  const ctx = {
    model,
    modelRegistry: {
      authStorage: {
        oauth: { accounts: () => session.accounts },
        health: {
          model: async (_provider: string, options: { modelId: string }) => {
            healthModels.push(options.modelId);
            if (session.healthError) throw new Error(session.healthError);
            return { state: "healthy", accounts: session.health };
          },
        },
        sessions: { pin: (_provider: string, _sessionId: string, credentialId: number) => pinned.push(credentialId) > 0 },
      },
    },
    sessionManager: { getEntries: () => session.entries, getSessionId: () => session.id },
  };
  return { ctx, pinned, healthModels };
}
const output: unknown[] = [];
if (input.scenario === "session-start") {
  for (const session of input.sessions) {
    // The force-account file is always a fixture (per session, else per run), never the real one.
    const forceFile = session.forceFile ?? input.forceFile;
    if (typeof forceFile !== "string" || forceFile === "") throw new Error("session-start needs a fixture forceFile");
    const { handlers, logs } = register(input.pinDir, forceFile);
    const { ctx, pinned } = sessionCtx(session, { provider: "anthropic", id: "claude-opus-5-5" });
    if (!handlers.session_start) throw new Error("no session_start handler registered");
    await handlers.session_start({ type: "session_start" }, ctx);
    output.push({ pinned, logs });
  }
} else if (input.scenario === "subagent-events") {
  // Replays events against one registered hook per session. A step may first switch the model the
  // session is on, and carries the event's `to`; `counts` is the number of pin calls after each step.
  for (const session of input.sessions) {
    const { handlers, logs } = register(input.pinDir, session.forceFile ?? input.forceFile);
    const { ctx, pinned, healthModels } = sessionCtx(session, undefined);
    const counts: number[] = [];
    for (const step of session.steps) {
      if (!handlers[step.event]) throw new Error(`no ${step.event} handler registered`);
      if (step.model) ctx.model = step.model;
      await handlers[step.event]({ type: step.event, to: step.to }, ctx);
      counts.push(pinned.length);
    }
    output.push({ pinned, counts, healthModels, logs });
  }
} else if (input.scenario === "input") {
  // The fallback --from id never comes from the shell running the check.
  delete process.env.ORCA_TERMINAL_HANDLE;
  // Replays submits and session events against one registered hook. Like omp,
  // a submit clears the draft once the handler returns, held or sent, and a
  // session event finds the step's draft (empty by default) in the editor;
  // pending timers run before the step's editor is read.
  const { handlers } = register();
  for (const name of ["input", "session_compact", "session_switch"]) {
    if (!handlers[name]) throw new Error(`no ${name} handler registered`);
  }
  let editor = "";
  let selects = 0;
  for (const step of input.steps) {
    // Messages carry an age in minutes, since the hook reads the real clock.
    const entries = (step.entries ?? []).map((entry: any) => ({
      ...entry,
      message: { ...entry.message, timestamp: Date.now() - entry.message.ageMinutes * 60_000 },
    }));
    const notes: { message: string; level: string }[] = [];
    const fills: string[] = [];
    const ctx = {
      hasUI: true,
      cwd: input.cwd,
      model: { provider: "anthropic" },
      isIdle: () => true,
      hasPendingMessages: () => false,
      setTimeout: (callback: () => void, ms?: number) => setTimeout(callback, ms),
      sessionManager: { getEntries: () => entries, getBranch: () => entries },
      ui: {
        select: async () => { selects++; return undefined; },
        notify: (message: string, level: string) => { notes.push({ message, level }); },
        getEditorText: () => editor,
        setEditorText: (text: string) => { fills.push(text); editor = text; },
      },
    };
    let result = null;
    if (step.event === "input") {
      editor = step.text;
      result = (await handlers.input({ type: "input", text: step.text, source: "interactive" }, ctx)) ?? null;
      editor = "";
    } else {
      editor = step.draft ?? "";
      await handlers[step.event]({ type: step.event }, ctx);
    }
    const flushed = Promise.withResolvers<void>();
    setTimeout(flushed.resolve, 0);
    await flushed.promise;
    output.push({ result, notes, fills, editor, selects });
  }
} else if (input.scenario === "tool-call") {
  // Replays tool calls; a call without `input` is a malformed one. A throw is
  // recorded, since omp blocks the tool when a tool_call handler throws.
  const { handlers } = register();
  if (!handlers.tool_call) throw new Error("no tool_call handler registered");
  for (const [index, call] of input.calls.entries()) {
    try {
      const event = { type: "tool_call", toolCallId: `call-${index}`, toolName: call.toolName, input: call.input };
      output.push((await handlers.tool_call(event, {})) ?? null);
    } catch (error) {
      output.push({ threw: error instanceof Error ? error.message : String(error) });
    }
  }
} else if (input.scenario === "context") {
  // Replays assistant turns at given prompt sizes against one registered hook
  // and a fixed window. Each step adds a turn of `tokens` prompt tokens to its
  // session. A worker opens with Orca's dispatch preamble and is measured on
  // tool_result; any other session is a manual top-level one measured on
  // agent_end. Each step reports whether the hook asked and with what text.
  const { handlers } = register();
  for (const name of ["agent_end", "tool_result"]) {
    if (!handlers[name]) throw new Error(`no ${name} handler registered`);
  }
  const sessions = new Map<string, unknown[]>();
  for (const [index, step] of input.steps.entries()) {
    let entries = sessions.get(step.session);
    if (!entries) {
      entries = [{ type: "message", id: `${step.session}-u`, message: { role: "user", content: step.worker ? input.preamble : "go" } }];
      sessions.set(step.session, entries);
    }
    const turn = { role: "assistant", stopReason: "toolUse", usage: { input: 0, cacheRead: step.tokens, cacheWrite: 0 }, content: [] };
    entries.push({ type: "message", id: `${step.session}-a${index}`, message: turn });
    const selects: string[] = [];
    const ctx = {
      hasUI: true,
      model: { provider: "anthropic", id: "claude-opus-5-5", contextWindow: input.contextWindow },
      hasPendingMessages: () => false,
      sessionManager: { getEntries: () => entries, getSessionId: () => step.session },
      ui: {
        select: async (title: string) => { selects.push(title); return undefined; },
        notify: () => {},
        setEditorText: () => {},
      },
    };
    if (step.worker) {
      const event = { type: "tool_result", toolCallId: `call-${index}`, toolName: "read", input: {}, content: [{ type: "text", text: `result ${index + 1}` }], isError: false };
      const result = await handlers.tool_result(event, ctx);
      output.push({ asked: result?.additionalContext !== undefined, kept: result?.content === undefined, text: result?.additionalContext ?? "" });
    } else {
      await handlers.agent_end({ type: "agent_end", messages: [turn], willContinue: false }, ctx);
      output.push({ asked: selects.length > 0, kept: true, text: selects[0] ?? "" });
    }
  }
} else {
  for (const call of input.calls) {
    const fn = mod[call.fn];
    if (typeof fn !== "function") throw new Error(`${call.fn} is not exported`);
    output.push((await fn(...call.args)) ?? null);
  }
}
process.stdout.write(JSON.stringify({ output }));
'@
    $calls = { param([string[]]$Call) '"calls":[' + ($Call -join ',') + ']' }
    $expectBools = {
        param($Actual, [bool[]]$Expected, [string]$What)
        for ($i = 0; $i -lt $Expected.Count; $i++) {
            Assert-True ($Actual[$i] -is [bool] -and $Actual[$i] -eq $Expected[$i]) "$What case $i returned '$($Actual[$i])', expected $($Expected[$i])."
        }
    }
    $now = '1790000000000'

    Invoke-HookRow 'A fresh top-level session is pinned only to a healthy account above the 10% reserve; reserve, depleted (blocked) and unmeasured accounts never qualify, and with none left nothing is pinned.' {
        $accounts = '[{"credentialId":1},{"credentialId":4},{"credentialId":7},{"credentialId":9},{"credentialId":11},{"credentialId":12},{"credentialId":13}]'
        # 9 is healthy inside the 10% reserve, 11 is in its own larger account
        # reserve, 4 is blocked, 12 unmeasured, 13 has no health row.
        $excluded = '{"credentialId":1,"state":"reserve","remainingFraction":0.08},{"credentialId":4,"state":"depleted","resetsAt":1790003600000},{"credentialId":9,"state":"healthy","remainingFraction":0.05},{"credentialId":11,"state":"reserve","remainingFraction":0.15},{"credentialId":12,"state":"unknown"}'
        # Account 7 alone qualifies, though it holds every recent pin.
        $pins = '[{"credentialId":7,"at":1789996400000},{"credentialId":7,"at":1789992800000},{"credentialId":7,"at":1789999000000}]'
        $out = (Invoke-HookDriver $splitHook (& $calls @(
                    ('{"fn":"chooseTopLevelAccount","args":[' + $accounts + ',[' + $excluded + ',{"credentialId":7,"state":"healthy","remainingFraction":0.4}],' + $pins + ',' + $now + ']}'),
                    ('{"fn":"chooseTopLevelAccount","args":[' + $accounts + ',[' + $excluded + ',{"credentialId":7,"state":"depleted"}],[],' + $now + ']}')))).output
        Assert-True ($out[0].credentialId -eq 7) "The pin did not go to the only qualifying account: $($out[0].credentialId)"
        Assert-True ($null -eq $out[1].credentialId -and $out[1].reason -like '*reserve*') "An account without headroom was pinned: $($out[1].credentialId) '$($out[1].reason)'"
    }

    Invoke-HookRow 'Top-level pins spread across accounts: fewest pins in the last 4 hours first, then most remaining.' {
        $accounts = '[{"credentialId":1},{"credentialId":4},{"credentialId":7}]'
        $health = '[{"credentialId":1,"state":"healthy","remainingFraction":0.8},{"credentialId":4,"state":"healthy","remainingFraction":0.5},{"credentialId":7,"state":"healthy","remainingFraction":0.3}]'
        $choose = { param([string]$Pins) '{"fn":"chooseTopLevelAccount","args":[' + $accounts + ',' + $health + ',' + $Pins + ',' + $now + ']}' }
        $out = (Invoke-HookDriver $splitHook (& $calls @(
                    (& $choose '[]'),
                    (& $choose '[{"credentialId":1,"at":1789996400000},{"credentialId":1,"at":1789992800000},{"credentialId":4,"at":1789996400000}]'),
                    (& $choose '[{"credentialId":1,"at":1789996400000},{"credentialId":4,"at":1789996400000},{"credentialId":7,"at":1789996400000},{"credentialId":7,"at":1789992800000}]'),
                    # Pins from 5 hours ago no longer count.
                    (& $choose '[{"credentialId":1,"at":1789982000000},{"credentialId":1,"at":1789981000000},{"credentialId":1,"at":1789980000000},{"credentialId":4,"at":1789996400000},{"credentialId":7,"at":1789996400000}]')))).output
        $picked = @($out | ForEach-Object credentialId) -join ','
        Assert-True ($picked -eq '1,7,1,1') "Expected picks 1,7,1,1 (most remaining, fewest pins, tie to most remaining, old pins ignored), got $picked."
    }

    Invoke-HookRow 'Only a session with no assistant turn and no credential_pin entry counts as fresh; a resume keeps omp''s own re-pin.' {
        $user = '{"type":"message","message":{"role":"user","content":"go"}}'
        $out = (Invoke-HookDriver $splitHook (& $calls @(
                    '{"fn":"isFreshSession","args":[[]]}',
                    ('{"fn":"isFreshSession","args":[[{"type":"model_change"},' + $user + ']]}'),
                    ('{"fn":"isFreshSession","args":[[' + $user + ',{"type":"message","message":{"role":"assistant","content":[]}}]]}'),
                    ('{"fn":"isFreshSession","args":[[{"type":"credential_pin","provider":"anthropic","hash":"abc"},' + $user + ']]}')))).output
        & $expectBools $out @($true, $true, $false, $false) 'isFreshSession'
    }

    Invoke-HookRow 'The top-level pin store tolerates a missing or unusable store and a corrupt record, prunes records and abandoned writes older than 4 hours, and keeps in-flight writes.' {
        $store = Join-Path $pinRoot 'store'
        $dir = ConvertTo-Json -InputObject $store -Compress
        $clock = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
        $out = (Invoke-HookDriver $splitHook (& $calls @(
                    ('{"fn":"readRecentPins","args":[' + $dir + ',' + $clock + ']}'),
                    ('{"fn":"recordPin","args":[' + $dir + ',{"credentialId":4,"at":' + ($clock - 3600000) + ',"sessionId":"recent"}]}'),
                    ('{"fn":"recordPin","args":[' + $dir + ',{"credentialId":7,"at":' + ($clock - 18000000) + ',"sessionId":"stale"}]}')))).output
        Assert-True (@($out[0]).Count -eq 0) 'A missing store did not read as empty.'
        Assert-True ($out[1] -eq $true -and $out[2] -eq $true) 'A pin was not recorded into a new store.'
        Write-Fixture (Join-Path $store 'corrupt.json') '{"credentialId":'
        Write-Fixture (Join-Path $store 'abandoned.tmp') '{}'
        (Get-Item -LiteralPath (Join-Path $store 'abandoned.tmp')).LastWriteTimeUtc = [DateTime]::UtcNow.AddHours(-5)
        Write-Fixture (Join-Path $store 'inflight.tmp') '{}'
        $out = (Invoke-HookDriver $splitHook (& $calls @(('{"fn":"readRecentPins","args":[' + $dir + ',' + $clock + ']}')))).output
        $read = @($out[0])
        Assert-True ($read.Count -eq 1 -and $read[0].credentialId -eq 4 -and $read[0].sessionId -eq 'recent') "The store did not return exactly the recent pin: $(ConvertTo-Json -InputObject $read -Compress)"
        $left = @(Get-ChildItem -LiteralPath $store | ForEach-Object Name | Sort-Object)
        Assert-True ($left.Count -eq 2 -and $left[0] -like '*-4-*.json' -and $left[1] -eq 'inflight.tmp') "Pruning left: $($left -join ', ')"
        $fileStore = Join-Path $pinRoot 'not-a-directory'
        Write-Fixture $fileStore 'a file where the store should be'
        $fileDir = ConvertTo-Json -InputObject $fileStore -Compress
        $out = (Invoke-HookDriver $splitHook (& $calls @(
                    ('{"fn":"readRecentPins","args":[' + $fileDir + ',' + $clock + ']}'),
                    ('{"fn":"recordPin","args":[' + $fileDir + ',{"credentialId":1,"at":' + $clock + '}]}')))).output
        Assert-True (@($out[0]).Count -eq 0 -and $out[1] -eq $false) 'An unusable store threw or claimed a write.'
    }

    Invoke-HookRow 'At session_start a fresh top-level session is pinned and recorded, so the next launch spreads to another account; a resumed session is left alone, a subagent is still split off its parent without a record, and a failed health call pins nothing and logs why.' {
        $user = '{"type":"message","message":{"role":"user","content":"go"}}'
        $accounts = '[{"credentialId":1,"active":false,"email":"csgospam1234@example.test"},{"credentialId":4,"active":false,"email":"lwohlf009@example.test"},{"credentialId":7,"active":false,"email":"rickdesantis96@example.test"}]'
        $parentOn1 = '[{"credentialId":1,"active":true},{"credentialId":4,"active":false},{"credentialId":7,"active":false}]'
        $health = '[{"credentialId":1,"state":"healthy","remainingFraction":0.8},{"credentialId":4,"state":"healthy","remainingFraction":0.5},{"credentialId":7,"state":"reserve","remainingFraction":0.05}]'
        $handlerStore = Join-Path $pinRoot 'handler'
        $sessions = @(
            ('{"id":"fresh-a","entries":[' + $user + '],"accounts":' + $accounts + ',"health":' + $health + '}'),
            ('{"id":"fresh-b","entries":[' + $user + '],"accounts":' + $accounts + ',"health":' + $health + '}'),
            ('{"id":"resumed","entries":[' + $user + ',{"type":"message","message":{"role":"assistant","content":[]}}],"accounts":' + $accounts + ',"health":' + $health + '}'),
            ('{"id":"subagent","entries":[{"type":"session_init"},' + $user + '],"accounts":' + $parentOn1 + ',"health":' + $health + '}'),
            ('{"id":"no-health","entries":[' + $user + '],"accounts":' + $accounts + ',"health":' + $health + ',"healthError":"usage endpoint down"}'))
        $noForce = ConvertTo-Json -InputObject (Join-Path $pinRoot 'no-force-account.json') -Compress
        $out = (Invoke-HookDriver $splitHook ('"scenario":"session-start","pinDir":' + (ConvertTo-Json -InputObject $handlerStore -Compress) + ',"forceFile":' + $noForce + ',"sessions":[' + ($sessions -join ',') + ']')).output
        $pins = @($out | ForEach-Object { @($_.pinned) -join '+' })
        Assert-True (($pins -join ',') -eq '1,4,,4,') "Expected pins 1,4,(none),4,(none) for fresh, fresh, resumed, subagent, no health; got $($pins -join ',')."
        $pinLog = @($out[0].logs | Where-Object message -eq 'anthropic-split: pinned top-level session to Claude account')
        Assert-True ($pinLog.Count -eq 1 -and $pinLog[0].data.credentialId -eq 1 -and $pinLog[0].data.account -eq 'csgospam1234' -and $pinLog[0].data.model -eq 'claude-opus-5-5' -and $pinLog[0].data.reason) "The top-level pin was not logged with account, credential, model and reason: $(ConvertTo-Json -InputObject $out[0].logs -Compress -Depth 5)"
        $skipLog = @($out[4].logs | Where-Object message -eq 'anthropic-split: top-level session not pinned')
        Assert-True ($skipLog.Count -eq 1 -and $skipLog[0].data.reason -like '*usage endpoint down*') "A failed health call was not logged with its reason: $(ConvertTo-Json -InputObject $out[4].logs -Compress -Depth 5)"
        $records = @(Get-ChildItem -LiteralPath $handlerStore -Filter '*.json')
        Assert-True ($records.Count -eq 2) "Expected the two fresh top-level pins in the store, found $($records.Count)."
    }

    Invoke-HookRow 'An unexpired force-account file pins fresh, resumed and subagent sessions to the named account over the split; an expired or malformed file, or a named account that is not logged in, falls back to the split.' {
        $user = '{"type":"message","message":{"role":"user","content":"go"}}'
        $resumed = $user + ',{"type":"message","message":{"role":"assistant","content":[]}}'
        $child = '{"type":"session_init"},' + $user
        $accounts = '[{"credentialId":1,"active":false,"email":"csgospam1234@example.test"},{"credentialId":4,"active":false,"email":"lwohlf009@example.test"},{"credentialId":7,"active":false,"email":"rickdesantis96@example.test"}]'
        $parentOn1 = '[{"credentialId":1,"active":true,"email":"csgospam1234@example.test"},{"credentialId":4,"active":false,"email":"lwohlf009@example.test"},{"credentialId":7,"active":false,"email":"rickdesantis96@example.test"}]'
        # Account 7 is inside its reserve, so the split never picks it; only the override does.
        $health = '[{"credentialId":1,"state":"healthy","remainingFraction":0.8},{"credentialId":4,"state":"healthy","remainingFraction":0.5},{"credentialId":7,"state":"reserve","remainingFraction":0.05}]'
        $expires = { param([int]$Hours) [DateTime]::UtcNow.AddHours($Hours).ToString('o') }
        $bodies = [ordered]@{
            active    = '{"email":"rickdesantis96@example.test","expiresAt":"' + (& $expires 1) + '"}'
            expired   = '{"email":"rickdesantis96@example.test","expiresAt":"' + (& $expires -1) + '"}'
            malformed = '{"email":"rickdesantis96@example.test",'
            absent    = '{"email":"nobody@example.test","expiresAt":"' + (& $expires 1) + '"}'
        }
        $forceFiles = @{}
        foreach ($name in $bodies.Keys) {
            $forceFiles[$name] = Join-Path $pinRoot "force/$name.json"
            Write-Fixture $forceFiles[$name] $bodies[$name]
        }
        $session = {
            param([string]$Id, [string]$Entries, [string]$Accounts, [string]$Force)
            '{"id":"' + $Id + '","entries":[' + $Entries + '],"accounts":' + $Accounts + ',"health":' + $health + ',"forceFile":' + (ConvertTo-Json -InputObject $forceFiles[$Force] -Compress) + '}'
        }
        $sessions = @(
            (& $session 'forced-fresh' $user $accounts 'active'),
            (& $session 'forced-resumed' $resumed $accounts 'active'),
            (& $session 'forced-subagent' $child $parentOn1 'active'),
            (& $session 'expired-subagent' $child $parentOn1 'expired'),
            (& $session 'malformed-subagent' $child $parentOn1 'malformed'),
            (& $session 'absent-subagent' $child $parentOn1 'absent'),
            (& $session 'expired-fresh' $user $accounts 'expired'))
        $out = (Invoke-HookDriver $splitHook ('"scenario":"session-start","pinDir":' + (ConvertTo-Json -InputObject (Join-Path $pinRoot 'force-store') -Compress) + ',"sessions":[' + ($sessions -join ',') + ']')).output
        $pins = @($out | ForEach-Object { @($_.pinned) -join '+' })
        Assert-True (($pins -join ',') -eq '7,7,7,4,4,4,1') "Expected pins 7,7,7 for forced fresh, resumed and subagent, then the split's 4,4,4 for expired, malformed and not-logged-in subagents and 1 for an expired fresh session; got $($pins -join ',')."
        $forcedLogs = @(0..2 | ForEach-Object { @($out[$_].logs | Where-Object message -eq 'anthropic-split: pinned session to forced Claude account') })
        Assert-True ($forcedLogs.Count -eq 3 -and @($forcedLogs | Where-Object { $_.data.credentialId -eq 7 -and $_.data.account -eq 'rickdesantis96' }).Count -eq 3) "The forced pins were not logged with account and credential: $(ConvertTo-Json -InputObject $forcedLogs -Compress -Depth 5)"
        $absentLog = @($out[5].logs | Where-Object message -eq 'anthropic-split: forced account is not logged in, using the split')
        Assert-True ($absentLog.Count -eq 1 -and $absentLog[0].data.email -eq 'nobody@example.test') "A forced account that is not logged in was not logged before the split: $(ConvertTo-Json -InputObject $out[5].logs -Compress -Depth 5)"
    }

    # A subagent that starts on a ChatGPT-login model is split when it moves to a Claude model.
    $openai = '{"provider":"openai-codex","id":"gpt-6.1-sol"}'
    $claude = '{"provider":"anthropic","id":"claude-sonnet-5-5"}'
    $lateStep = {
        param([string]$Event, [string]$Model, [string]$To)
        $step = '{"event":"' + $Event + '"'
        if ($Model) { $step += ',"model":' + $Model }
        if ($To) { $step += ',"to":' + $To }
        $step + '}'
    }
    $lateSession = {
        param([string]$Id, [string]$Entries, [string[]]$Steps, [string]$Force, [string]$Accounts)
        $session = '{"id":"' + $Id + '","entries":[' + $Entries + '],"accounts":' + $Accounts + ',"health":' + $lateHealth + ',"steps":[' + ($Steps -join ',') + ']'
        if ($Force) { $session += ',"forceFile":' + (ConvertTo-Json -InputObject $Force -Compress) }
        $session + '}'
    }
    $lateUser = '{"type":"message","message":{"role":"user","content":"go"}}'
    $lateChild = '{"type":"session_init"},' + $lateUser
    $lateParentOn1 = '[{"credentialId":1,"active":true,"email":"csgospam1234@example.test"},{"credentialId":4,"active":false,"email":"lwohlf009@example.test"},{"credentialId":7,"active":false,"email":"rickdesantis96@example.test"}]'
    # Account 4 is the split's pick; account 7 is inside its reserve, so only the override picks it.
    $lateHealth = '[{"credentialId":1,"state":"healthy","remainingFraction":0.8},{"credentialId":4,"state":"healthy","remainingFraction":0.5},{"credentialId":7,"state":"reserve","remainingFraction":0.05}]'
    $runLate = {
        param([string[]]$Sessions, [string]$Name)
        $noForce = ConvertTo-Json -InputObject (Join-Path $pinRoot 'no-force-account.json') -Compress
        @((Invoke-HookDriver $splitHook ('"scenario":"subagent-events","pinDir":' + (ConvertTo-Json -InputObject (Join-Path $pinRoot $Name) -Compress) + ',"forceFile":' + $noForce + ',"sessions":[' + ($Sessions -join ',') + ']')).output)
    }

    Invoke-HookRow 'A subagent that starts on a ChatGPT-login model is not pinned at session_start; when retry_fallback_applied moves it to a Claude model (selector with thinking level, object, or no usable target with the model already Claude) it is pinned once to the non-active account with headroom, and a later event or turn_start never pins it again; a non-Claude target pins nothing.' {
        $retry = { param([string]$Model, [string]$To) & $lateStep 'retry_fallback_applied' $Model $To }
        $sessions = @(
            (& $lateSession 'late-selector' $lateChild @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $retry '' '"anthropic/claude-sonnet-5-5:high"'),
                    (& $retry '' '"anthropic/claude-sonnet-5-5:high"'),
                    (& $lateStep 'turn_start' $claude '')) '' $lateParentOn1),
            (& $lateSession 'late-object' $lateChild @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $retry '' '{"provider":"anthropic","id":"claude-sonnet-5-5"}')) '' $lateParentOn1),
            (& $lateSession 'late-no-target' $lateChild @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $retry $claude '')) '' $lateParentOn1),
            (& $lateSession 'late-other-provider' $lateChild @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $retry '' '"openai-codex/gpt-6.1-sol:high"'),
                    (& $lateStep 'turn_start' '' ''),
                    (& $lateStep 'turn_start' $claude '')) '' $lateParentOn1))
        $out = & $runLate $sessions 'late-store'
        $counts = @($out | ForEach-Object { @($_.counts) -join '/' })
        Assert-True (($counts -join ',') -eq '0/1/1/1,0/1,0/1,0/0/0/1') "Expected pin counts per step 0/1/1/1 (selector while the model is still ChatGPT-login), 0/1 (object, same), 0/1 (no target, model already Claude), 0/0/0/1 (non-Claude target, then the first turn on Claude); got $($counts -join ',')."
        $pins = @($out | ForEach-Object { @($_.pinned) -join '+' })
        Assert-True (($pins -join ',') -eq '4,4,4,4') "Expected the late pins to go to account 4, got $($pins -join ',')."
        $asked = @($out | ForEach-Object { @($_.healthModels) -join '+' })
        Assert-True (($asked -join ',') -eq 'claude-sonnet-5-5,claude-sonnet-5-5,claude-sonnet-5-5,claude-sonnet-5-5') "The usage-health call was not asked once per session about the bare model id; asked: $($asked -join ',')."
        $pinLog = @($out[0].logs | Where-Object message -eq 'anthropic-split: pinned subagent to Claude account')
        Assert-True ($pinLog.Count -eq 1 -and $pinLog[0].data.credentialId -eq 4 -and $pinLog[0].data.fromCredentialId -eq 1 -and $pinLog[0].data.model -eq 'claude-sonnet-5-5') "The late pin was not logged once with the bare model id and both accounts: $(ConvertTo-Json -InputObject $out[0].logs -Compress -Depth 5)"
    }

    Invoke-HookRow 'Without a retry event a subagent that started on a ChatGPT-login model is pinned once at the first turn_start on a Claude model; a subagent split at session_start is not split again by turn_start or a retry event, and a top-level session is never pinned by the subagent path.' {
        $retry = { param([string]$Model, [string]$To) & $lateStep 'retry_fallback_applied' $Model $To }
        $sessions = @(
            (& $lateSession 'late-turn' $lateChild @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $lateStep 'turn_start' '' ''),
                    (& $lateStep 'turn_start' $claude ''),
                    (& $lateStep 'turn_start' '' '')) '' $lateParentOn1),
            (& $lateSession 'started-claude' $lateChild @(
                    (& $lateStep 'session_start' $claude ''),
                    (& $lateStep 'turn_start' '' ''),
                    (& $retry $claude '"anthropic/claude-sonnet-5-5"')) '' $lateParentOn1),
            (& $lateSession 'top-level' $lateUser @(
                    (& $lateStep 'session_start' $openai ''),
                    (& $retry $claude '"anthropic/claude-sonnet-5-5"'),
                    (& $lateStep 'turn_start' '' '')) '' $lateParentOn1))
        $out = & $runLate $sessions 'turn-store'
        $counts = @($out | ForEach-Object { @($_.counts) -join '/' })
        Assert-True (($counts -join ',') -eq '0/0/1/1,1/1/1,0/0/0') "Expected pin counts per step 0/0/1/1 (late turn_start), 1/1/1 (split at session_start), 0/0/0 (top-level); got $($counts -join ',')."
        $pins = @($out | ForEach-Object { @($_.pinned) -join '+' })
        Assert-True (($pins -join ',') -eq '4,4,') "Expected pins 4,4,(none), got $($pins -join ',')."
    }

    Invoke-HookRow 'An unexpired force-account file applies to a late split: the subagent that falls back to a Claude model is pinned to the forced account, once.' {
        $forceFile = Join-Path $pinRoot 'force/late.json'
        Write-Fixture $forceFile ('{"email":"rickdesantis96@example.test","expiresAt":"' + [DateTime]::UtcNow.AddHours(1).ToString('o') + '"}')
        $session = & $lateSession 'late-forced' $lateChild @(
            (& $lateStep 'session_start' $openai ''),
            (& $lateStep 'retry_fallback_applied' $claude '"anthropic/claude-sonnet-5-5"'),
            (& $lateStep 'turn_start' '' '')) $forceFile $lateParentOn1
        $out = & $runLate @($session) 'late-forced-store'
        Assert-True ((@($out[0].counts) -join '/') -eq '0/1/1' -and (@($out[0].pinned) -join '+') -eq '7') "Expected one pin to forced account 7, got counts $(@($out[0].counts) -join '/') pins $(@($out[0].pinned) -join '+')."
        $forcedLog = @($out[0].logs | Where-Object message -eq 'anthropic-split: pinned session to forced Claude account')
        Assert-True ($forcedLog.Count -eq 1 -and $forcedLog[0].data.credentialId -eq 7 -and $forcedLog[0].data.subagent -eq $true) "The late forced pin was not logged once: $(ConvertTo-Json -InputObject $out[0].logs -Compress -Depth 5)"
    }

    $applies = {
        param([hashtable]$Change)
        $facts = [ordered]@{ hasUI = $true; interactive = $true; subagent = $false; provider = 'anthropic'; queuedWork = $false; text = 'pick up the cart fix'; now = 1790000000000; lastActivity = [ordered]@{ at = 1789996340000; promptTokens = 150000 } }
        foreach ($key in $Change.Keys) { $facts[$key] = $Change[$key] }
        '{"fn":"idleReturnApplies","args":[' + (ConvertTo-Json -InputObject $facts -Compress -Depth 5) + ']}'
    }
    $activity = { param([long]$At, [int]$Tokens) [ordered]@{ at = $At; promptTokens = $Tokens } }
    $assistant = { param([string]$Id) '{"type":"message","id":"' + $Id + '","message":{"role":"assistant","timestamp":1789992800000,"stopReason":"stop","usage":{"input":10000,"cacheRead":140000,"cacheWrite":0},"content":[]}}' }
    $facts = { param([string]$Entries) '{"fn":"idleSessionFacts","args":[' + $Entries + ',' + $Entries + ']}' }
    # Orca's dispatch preamble without a dispatch id, so no status send is spawned.
    $workerPreamble = "You are working inside Orca, a multi-agent IDE. You are a dispatched worker.`nYour task ID is: task_2`n  orca orchestration send --from term_w --type worker_done --subject `"<short status>`" --task-id task_2 --outcome succeeded"
    $contextRun = {
        param([string]$Session, [bool]$Worker, [int[]]$Tokens)
        $steps = @($Tokens | ForEach-Object { '{"session":"' + $Session + '","worker":' + $Worker.ToString().ToLowerInvariant() + ',"tokens":' + $_ + '}' })
        @((Invoke-HookDriver $handoffHook ('"scenario":"context","contextWindow":1000000,"preamble":' + (ConvertTo-Json -InputObject $workerPreamble -Compress) + ',"steps":[' + ($steps -join ',') + ']')).output)
    }

    Invoke-HookRow 'An idle return is held only after more than 60 min since the latest activity on a last-turn prompt of at least 100k tokens, and a compaction since then ends the hold.' {
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $applies @{}),
                    (& $applies @{ lastActivity = (& $activity 1789996400000 150000) }),
                    (& $applies @{ lastActivity = (& $activity 1789996460000 150000) }),
                    (& $applies @{ lastActivity = (& $activity 1789996340000 99999) }),
                    (& $applies @{ lastActivity = (& $activity 1789996340000 100000) }),
                    (& $applies @{ lastActivity = $null }),
                    (& $facts ('[{"type":"message","id":"u1","message":{"role":"user","content":"go"}},' + (& $assistant 'a1') + ',{"type":"compaction","id":"k1"}]'))))).output
        & $expectBools $out @($true, $false, $false, $false, $true, $false) 'idleReturnApplies'
        # JSON drops an undefined lastActivity, so an absent property is the expected answer.
        $lastActivity = $out[6].PSObject.Properties['lastActivity']
        Assert-True ($null -eq $lastActivity -or $null -eq $lastActivity.Value) 'Activity before the latest compaction still counted.'
    }

    Invoke-HookRow 'Idle time runs from the newest entry of any role since the latest compaction: a tool result stamped when Esc ended a long tool call, an aborted turn or a custom message ends the idle, a !/$ command record does not, and the size stays the last usable assistant turn.' {
        $user = '{"type":"message","id":"u1","message":{"role":"user","timestamp":1789992500000,"content":"go"}}'
        $toolResult = '{"type":"message","id":"r1","message":{"role":"toolResult","timestamp":1789997000000,"toolName":"bash","isError":true,"content":[{"type":"text","text":"Tool execution was aborted."}]}}'
        $aborted = '{"type":"message","id":"a2","message":{"role":"assistant","timestamp":1789997000500,"stopReason":"aborted","usage":{"input":0,"cacheRead":0,"cacheWrite":0},"content":[]}}'
        $commands = '{"type":"message","id":"b1","message":{"role":"bashExecution","timestamp":1789999700000,"command":"git status"}},{"type":"message","id":"p1","message":{"role":"pythonExecution","timestamp":1789999700000,"code":"print(1)"}}'
        # A custom message carries its time only on the entry.
        $customAt = [DateTimeOffset]::FromUnixTimeMilliseconds(1789999400000).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", [Globalization.CultureInfo]::InvariantCulture)
        $custom = '{"type":"custom_message","id":"m1","timestamp":"' + $customAt + '","customType":"irc","content":"ping","display":true}'
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $facts ('[' + $user + ',' + (& $assistant 'a1') + ',' + $toolResult + ']')),
                    (& $facts ('[' + $user + ',' + (& $assistant 'a1') + ',' + $toolResult + ',' + $aborted + ']')),
                    (& $facts ('[' + $user + ',' + (& $assistant 'a1') + ',' + $commands + ']')),
                    (& $facts ('[' + $user + ',' + (& $assistant 'a1') + ',' + $custom + ']'))))).output
        # JSON drops an undefined size, so a missing one shows as nothing after the slash.
        $seen = @($out | ForEach-Object { $tokens = $_.lastActivity.PSObject.Properties['promptTokens']; "$($_.lastActivity.at)/$(if ($tokens) { $tokens.Value })" }) -join ','
        Assert-True ($seen -eq '1789997000000/150000,1789997000500/150000,1789992800000/150000,1789999400000/150000') "Expected activity at the tool result, the aborted turn, the last assistant turn (not the command records) and the custom message, each with the 150k turn's size; got $seen."
    }

    Invoke-HookRow 'An idle return is never held without UI, for RPC or extension input, on a non-Anthropic model, with queued work, or for command input.' {
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $applies @{ hasUI = $false }),
                    (& $applies @{ interactive = $false }),
                    (& $applies @{ provider = 'openai' }),
                    (& $applies @{ queuedWork = $true }),
                    (& $applies @{ text = '/handoff' }),
                    (& $applies @{ text = '!git status' }),
                    (& $applies @{ text = '$ print(1)' }),
                    (& $applies @{ text = '$HOME is set, carry on' })))).output
        & $expectBools $out @($false, $false, $false, $false, $false, $false, $false, $true) 'idleReturnApplies'
    }

    Invoke-HookRow 'A subagent session never has an idle prompt held.' {
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $facts ('[{"type":"session_init","id":"s0"},{"type":"message","id":"u1","message":{"role":"user","content":"go"}},' + (& $assistant 'a1') + ']')),
                    (& $applies @{ subagent = $true })))).output
        Assert-True ($out[0].subagent -eq $true -and $out[0].orcaWorker -eq $false -and $out[0].lastActivity.promptTokens -eq 150000) "A session_init entry did not mark a subagent: $(ConvertTo-Json -InputObject $out[0] -Compress)"
        & $expectBools @($out[1]) @($false) 'idleReturnApplies'
    }

    Invoke-HookRow 'An idle return holds each typed prompt with a one-line warning, keeps every held prompt and pre-fills /handoff once omp has cleared the draft; /handoff itself is sent and keeps them; a compaction puts them back, joined, after any draft typed meanwhile; a sent prompt or a session switch drops them; a recent turn or a tool call ended within the hour is not held.' {
        $entries = { param([string]$Id, [int]$Age) '[{"type":"message","id":"u-' + $Id + '","message":{"role":"user","content":"start","ageMinutes":' + ($Age + 5) + '}},{"type":"message","id":"' + $Id + '","message":{"role":"assistant","ageMinutes":' + $Age + ',"stopReason":"stop","usage":{"input":20000,"cacheRead":130000,"cacheWrite":0},"content":[]}}]' }
        $submit = { param([string]$Text, [string]$Entries) '{"event":"input","text":' + (ConvertTo-Json -InputObject $Text -Compress) + ',"entries":' + $Entries + '}' }
        $idle = & $entries 'a1' 120
        # A tool call issued 2 h ago and ended with Esc 50 min ago.
        $toolEnded = '[{"type":"message","id":"u-t","message":{"role":"user","content":"start","ageMinutes":125}},{"type":"message","id":"t1","message":{"role":"assistant","ageMinutes":120,"stopReason":"toolUse","usage":{"input":20000,"cacheRead":130000,"cacheWrite":0},"content":[]}},{"type":"message","id":"r1","message":{"role":"toolResult","ageMinutes":50,"toolName":"bash","isError":true,"content":[]}}]'
        $steps = @(
            (& $submit 'carry on with #1268' $idle),
            (& $submit 'and the cart, too' $idle),
            (& $submit '/handoff' $idle),
            '{"event":"session_compact"}',
            '{"event":"session_compact"}',
            (& $submit 'next step' (& $entries 'a2' 90)),
            '{"event":"session_compact","draft":"typed during the handoff"}',
            '{"event":"session_compact"}',
            (& $submit 'again' $idle),
            (& $submit 'go on anyway' (& $entries 'a3' 10)),
            '{"event":"session_compact"}',
            (& $submit 'once more' $idle),
            '{"event":"session_switch"}',
            '{"event":"session_compact"}',
            (& $submit 'after the long tool call' $toolEnded))
        $cwd = 'C:\fixture\idle worktree'
        $out = (Invoke-HookDriver $handoffHook ('"scenario":"input","cwd":' + (ConvertTo-Json -InputObject $cwd -Compress) + ',"steps":[' + ($steps -join ',') + ']')).output
        $verdicts = @(0, 1, 2, 5, 8, 9, 11, 14 | ForEach-Object {
                $result = $out[$_].result
                if ($null -eq $result) { 'sent' } elseif ($result.PSObject.Properties['handled'] -and $result.handled -eq $true) { 'held' } else { 'rewritten' }
            }) -join ','
        Assert-True ($verdicts -eq 'held,held,sent,held,held,sent,held,sent') "Expected held,held,sent,held,held,sent,held,sent (idle, idle again, /handoff, next idle, idle, recent turn, idle, tool call ended 50 min ago), got $verdicts."
        $noticed = @($out | ForEach-Object { @($_.notes).Count }) -join ','
        Assert-True ($noticed -eq '1,1,0,0,0,1,0,0,1,0,0,1,0,0,0') "Expected one notice per held prompt, got $noticed."
        foreach ($check in @(@(0, '2.0', 1), @(1, '2.0', 2), @(5, '1.5', 1), @(8, '2.0', 1), @(11, '2.0', 1))) {
            $index, $age, $held = $check
            $count = if ($held -gt 1) { " ($held held)" } else { '' }
            $back = if ($held -gt 1) { 'your held prompts come' } else { 'your prompt comes' }
            $note = @($out[$index].notes)[0]
            Assert-True ($note.level -eq 'warning' -and -not $note.message.Contains("`n") -and $note.message -like "Idle $age h on a 150k-token context: prompt not sent$count. *run /handoff ($back back*omp*$cwd*") "Step $index notice was not a one-line warning naming the idle time, the context size, $held held prompt(s), /handoff and a fresh omp in the folder: $(ConvertTo-Json -InputObject $note -Compress)"
        }
        # A fill made inside the handler is wiped by the draft clear, so only a deferred fill leaves /handoff.
        $editors = @(0, 1, 5, 8, 11 | ForEach-Object { $out[$_].editor }) -join '|'
        Assert-True ($editors -eq '/handoff|/handoff|/handoff|/handoff|/handoff') "Editor after each held prompt was '$editors'."
        $restored = @($out[3].fills)
        Assert-True ($restored.Count -eq 1 -and $restored[0] -ceq "carry on with #1268`n`nand the cart, too") "The compaction into an empty editor did not restore both held prompts, oldest first, after a blank line: $(ConvertTo-Json -InputObject $restored -Compress)"
        $appended = @($out[6].fills)
        Assert-True ($appended.Count -eq 1 -and $appended[0] -ceq "typed during the handoff`n`nnext step") "The compaction did not keep the draft and add the held prompt after a blank line: $(ConvertTo-Json -InputObject $appended -Compress)"
        foreach ($index in 4, 7, 10, 13) {
            Assert-True (@($out[$index].fills).Count -eq 0) "Step $index restored prompts that were already restored, sent past or switched away: $(ConvertTo-Json -InputObject $out[$index].fills -Compress)"
        }
        Assert-True ($out[14].selects -eq 0) "The idle path opened $($out[14].selects) dialog(s)."
    }

    Invoke-HookRow 'An Orca worker is asked to hand off, posted as additionalContext after its untouched result, only at 75% of its context window, not at 30% or 60%, and asked again only after a further +10% (85%, not 80%).' {
        $out = & $contextRun 'w' $true @(300000, 600000, 750000, 800000, 850000)
        $asked = @($out | ForEach-Object { if ($_.asked) { 'asked' } else { '-' } }) -join ','
        Assert-True ($out[0].asked -eq $false -and $out[1].asked -eq $false) "A worker was asked to hand off below 75% of its window (30%, 60%): $asked."
        Assert-True ($out[2].asked -eq $true -and $out[2].kept -eq $true -and $out[2].text -like '[[]handoff-prompt] Worker: context is at 75% of the model window. *worker_done --outcome failed*') "A worker at 75% of its window was not asked once, as additionalContext with its result untouched, to hand off: $(ConvertTo-Json -InputObject $out[2] -Compress)"
        Assert-True ($out[3].asked -eq $false -and $out[4].asked -eq $true -and $out[4].text -like '[[]handoff-prompt] Worker: context is at 85% of the model window.*') "After the 75% request a worker must be asked again at 85%, not 80%: $asked."
    }

    Invoke-HookRow 'A manual top-level session is still asked at 30% of its context window and asked again only after a further +15% (45%, not 40%).' {
        $out = & $contextRun 'm' $false @(300000, 400000, 450000)
        $asked = @($out | ForEach-Object { if ($_.asked) { 'asked' } else { '-' } }) -join ','
        Assert-True ($out[0].asked -eq $true -and $out[0].text -eq 'Context is at 30% of the model window. Hand off?') "A manual session at 30% of its window was not asked: $asked."
        Assert-True ($out[1].asked -eq $false -and $out[2].asked -eq $true -and $out[2].text -eq 'Context is at 45% of the model window. Hand off?') "After the 30% ask a manual session must be asked again at 45%, not 40%: $asked."
    }

    Invoke-HookRow 'An idle return in an Orca-dispatched worker (the dispatch preamble in its messages) is not held: the prompt is sent with one warning to run /handoff soon and nothing is pre-filled; the same idle return without the preamble is held.' {
        $workerIdle = '[{"type":"message","id":"u-w","message":{"role":"user","content":' + (ConvertTo-Json -InputObject $workerPreamble -Compress) + ',"ageMinutes":125}},{"type":"message","id":"w1","message":{"role":"assistant","ageMinutes":120,"stopReason":"stop","usage":{"input":20000,"cacheRead":130000,"cacheWrite":0},"content":[]}}]'
        $plainIdle = '[{"type":"message","id":"u-c","message":{"role":"user","content":"start","ageMinutes":125}},{"type":"message","id":"c1","message":{"role":"assistant","ageMinutes":120,"stopReason":"stop","usage":{"input":20000,"cacheRead":130000,"cacheWrite":0},"content":[]}}]'
        $steps = @(
            ('{"event":"input","text":"carry on","entries":' + $workerIdle + '}'),
            ('{"event":"input","text":"carry on","entries":' + $plainIdle + '}'))
        $out = (Invoke-HookDriver $handoffHook ('"scenario":"input","cwd":' + (ConvertTo-Json -InputObject 'C:\fixture\worker idle' -Compress) + ',"steps":[' + ($steps -join ',') + ']')).output
        $verdicts = @($out | ForEach-Object {
                $result = $_.result
                if ($null -eq $result) { 'sent' } elseif ($result.PSObject.Properties['handled'] -and $result.handled -eq $true) { 'held' } else { 'rewritten' }
            }) -join ','
        Assert-True ($verdicts -eq 'sent,held') "Expected sent,held (a worker, a session without the preamble), got $verdicts."
        $notes = @($out[0].notes)
        Assert-True ($notes.Count -eq 1 -and $notes[0].level -eq 'warning' -and $notes[0].message -eq 'Idle 2.0 h on a 150k-token context: run /handoff soon (Orca-dispatched sessions are not held). No dispatch id in the preamble: coordinator not notified.' -and @($out[0].fills).Count -eq 0 -and $out[0].editor -eq '') "The worker idle prompt did not send with exactly one warning and no pre-fill: $(ConvertTo-Json -InputObject $out[0] -Compress -Depth 5)"
        $fills = @($out[1].fills)
        Assert-True ($fills.Count -gt 0 -and $fills[-1] -eq '/handoff') "A session without the preamble did not pre-fill /handoff: $(ConvertTo-Json -InputObject $out[1] -Compress -Depth 5)"
    }

    $gateHook = Join-Path $repoRoot '.omp/hooks/pre/orchestration-gate.ts'
    Invoke-HookRow 'The wait gate refuses a bare orca orchestration check in any segment or redirected, sleep, Start-Sleep and timeout /t, pointing at orca-wait; it allows waits, peeks, acks, --all, orca-wait (.cmd, .sh, and through powershell -File), text that only names the command, a coreutils timeout, a later sleep, a longer subcommand, other tools and a call without input.' {
        $refuse = @('orca orchestration check --json', 'orca orchestration check>out.txt', 'sleep 30', 'Start-Sleep 5', 'timeout /t 5', 'cd x && orca orchestration check --terminal t --json')
        $allow = @('orca orchestration check --wait --timeout-ms 60000', 'orca orchestration check --peek', 'orca orchestration check --ack d_1 --wait --timeout-ms 1000', 'orca orchestration check --ack d_1', 'orca orchestration check --all', 'grep -n "orca orchestration check" f', 'git commit -m "orca orchestration check --json"', 'timeout 30 bun test', 'echo hi && sleep 1', 'orca orchestration check-foo', '.agents/scripts/orca-wait.cmd -TimeoutMs 60000', '.agents/scripts/orca-wait.sh -TimeoutMs 60000', 'orca-wait -Ack d_1 -TimeoutMs 1000', 'powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/orca-wait.ps1 -TimeoutMs 1000')
        $named = @($refuse + $allow) + @('a read call with command sleep 30', 'a bash call without input')
        $toolCalls = @($refuse + $allow | ForEach-Object { [ordered]@{ toolName = 'bash'; input = [ordered]@{ command = $_ } } })
        $toolCalls += [ordered]@{ toolName = 'read'; input = [ordered]@{ command = 'sleep 30' } }
        $toolCalls += [ordered]@{ toolName = 'bash' }
        $out = @((Invoke-HookDriver $gateHook ('"scenario":"tool-call","calls":' + (ConvertTo-Json -InputObject $toolCalls -Compress -Depth 4))).output)
        for ($i = 0; $i -lt $named.Count; $i++) {
            $result = $out[$i]
            $verdict = if ($null -eq $result) { 'allowed' } elseif ($result.PSObject.Properties['block'] -and $result.block -eq $true) { 'refused' } else { "answered $(ConvertTo-Json -InputObject $result -Compress)" }
            $expected = if ($i -lt $refuse.Count) { 'refused' } else { 'allowed' }
            Assert-True ($verdict -eq $expected) "Wait gate: '$($named[$i])' was $verdict, expected $expected."
            if ($expected -eq 'refused') { Assert-True ($result.reason -like 'Wait gate (#497):*orca-wait*') "The refusal of '$($named[$i])' did not point at orca-wait: $($result.reason)" }
        }
    }

    # run-logged.ps1 as a child process against a scratch repository whose path holds a space,
    # with the artifacts root redirected, running command scripts that live outside the repository.
    $runLogged = Join-Path $repoRoot '.agents/scripts/run-logged.ps1'
    $rlRepo = Join-Path $fixture 'run logged repo'
    $rlArtifacts = Join-Path $fixture 'run logged artifacts'
    $rlLogs = Join-Path $rlArtifacts 'run logged repo\run logged repo\test-runner'
    $rlPassMarker = 'RUNLOGGED-PASS-' + [guid]::NewGuid().ToString('N')
    $rlResultDir = Join-Path $fixture 'run logged results'
    $rlFailMarker = 'RUNLOGGED-FAIL-' + [guid]::NewGuid().ToString('N')
    $rlPassCmd = Join-Path $fixture 'run logged cmds\pass.ps1'
    $rlFailCmd = Join-Path $fixture 'run logged cmds\fail.ps1'
    $rlArgCmd = Join-Path $fixture 'run logged cmds\arg.ps1'
    $rlCountCmd = Join-Path $fixture 'run logged cmds\count.ps1'
    $rlState = @{}
    $rlRun = {
        param([string]$ArgText)
        $info = [Diagnostics.ProcessStartInfo]::new('powershell', '-NoProfile -ExecutionPolicy Bypass -File "' + $runLogged + '" ' + $ArgText)
        $info.UseShellExecute = $false
        $info.RedirectStandardOutput = $true
        $info.RedirectStandardError = $true
        $info.WorkingDirectory = $rlRepo
        $process = [Diagnostics.Process]::Start($info)
        $errText = $process.StandardError.ReadToEndAsync()
        $outText = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        [pscustomobject]@{ Code = $process.ExitCode; Out = $outText; Err = $errText.Result; Pid = $process.Id }
    }
    # -Command carries its own double quotes, escaped for the child's command line.
    $rlCommandArg = { param([string]$Path) '-Command "\"' + $Path + '\""' }
    $rlBlock = {
        param([string]$Text)
        $lines = $Text -split "\r?\n"
        $start = [array]::IndexOf($lines, '=== run-logged result ===')
        $end = [array]::IndexOf($lines, '=== end run-logged result ===')
        Assert-True ($start -ge 0 -and $end -gt $start) "The console output has no result block:`n$Text"
        @($lines[($start + 1)..($end - 1)])
    }
    $rlPrevious = $env:Y4NGZ_ARTIFACTS_ROOT
    try {
        & $fixtureGit $fixture @('init', '--quiet', '-b', 'main', $rlRepo) | Out-Null
        Write-Fixture (Join-Path $rlRepo 'kept.txt') 'kept'
        Write-Fixture (Join-Path $rlRepo 'edited.txt') 'edited v1'
        Write-Fixture (Join-Path $rlRepo '.claude/skills/tracked/SKILL.md') 'tracked skill'
        & $commitAll $rlRepo 'c0'
        Write-Fixture (Join-Path $rlRepo 'edited.txt') 'edited v2'
        Write-Fixture (Join-Path $rlRepo 'new.txt') 'new'
        Write-Fixture (Join-Path $rlRepo '.claude/skills/pulled/SKILL.md') 'untracked skill'
        Write-Fixture $rlPassCmd "Write-Output '$rlPassMarker'`nexit 0`n"
        Write-Fixture $rlFailCmd "Write-Output '$rlFailMarker'`nexit 3`n"
        Write-Fixture $rlArgCmd "param([string]`$Text)`nWrite-Output ('ARG=' + `$Text)`n"
        Write-Fixture $rlCountCmd "1..20 | ForEach-Object { Write-Output ('line ' + `$_) }`n"
        $rlStatusBefore = (@(& $fixtureGit $rlRepo @('status', '--porcelain')) -join "`n")
        $env:Y4NGZ_ARTIFACTS_ROOT = $rlArtifacts

        Invoke-HookRow 'run-logged on a passing command exits 0, prints Exit: 0 in its result block, writes exactly one log under the artifacts folder, and leaves the repository untouched.' {
            $r = & $rlRun ('-Label rl-pass ' + (& $rlCommandArg $rlPassCmd))
            $rlState.Pass = $r
            Assert-True ($r.Code -eq 0) "The wrapper exited $($r.Code):`n$($r.Out)`n$($r.Err)"
            Assert-True ((& $rlBlock $r.Out) -contains 'Exit: 0') "The result block has no 'Exit: 0':`n$($r.Out)"
            $files = @(Get-ChildItem -LiteralPath $rlArtifacts -Recurse -File -Force)
            Assert-True ($files.Count -eq 1 -and $files[0].Extension -eq '.log' -and $files[0].DirectoryName -ieq $rlLogs) "Expected one .log in ${rlLogs}, found: $($files.FullName -join ', ')"
            $rlState.Log = $files[0].FullName
            $statusAfter = (@(& $fixtureGit $rlRepo @('status', '--porcelain')) -join "`n")
            Assert-True ($statusAfter -ceq $rlStatusBefore) "The run changed the repository status:`n$rlStatusBefore`n--`n$statusAfter"
        }

        Invoke-HookRow 'The run-logged header equals what Git reports: worktree, head, branch, two uncommitted files outside .claude/skills/, a start time and the command, with Exit and Ended as the last two lines.' {
            $lines = [IO.File]::ReadAllLines($rlState.Log)
            $top = & $norm (@(& $fixtureGit $rlRepo @('rev-parse', '--show-toplevel'))[0])
            $head = @(& $fixtureGit $rlRepo @('rev-parse', 'HEAD'))[0]
            Assert-True ($lines[0] -ceq 'run-logged log') "Line 1 is '$($lines[0])'."
            Assert-True ($lines[1] -ieq "Worktree: $top") "Worktree line '$($lines[1])' is not '$top'."
            Assert-True ($lines[2] -ceq "Head: $head") "Head line '$($lines[2])' is not '$head'."
            Assert-True ($lines[3] -ceq 'Branch: main') "Branch line is '$($lines[3])'."
            Assert-True ($lines[4] -ceq 'Uncommitted: 2 (outside .claude/skills/)') "Uncommitted line is '$($lines[4])'."
            Assert-True ($lines[5] -clike '*M edited.txt' -and $lines[6] -clike '*?? new.txt') "The listed files are '$($lines[5])' and '$($lines[6])'."
            Assert-True (@($lines | Where-Object { $_ -like '*.claude/skills/*' -and $_ -notlike 'Uncommitted:*' }).Count -eq 0) 'A .claude/skills/ path was listed.'
            Assert-True ($lines[7] -cmatch '^Started: \d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$') "Started line is '$($lines[7])'."
            Assert-True ($lines[8] -ceq ('Command: powershell -NoProfile -ExecutionPolicy Bypass -File "' + $rlPassCmd + '"')) "Command line is '$($lines[8])'."
            Assert-True ($lines[-2] -ceq 'Exit: 0' -and $lines[-1] -cmatch '^Ended: \d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$') "The log ends with '$($lines[-2])' and '$($lines[-1])'."
        }

        Invoke-HookRow 'The run-logged marker line is in both the console output and the log, and the result block names the log file by its full path.' {
            $out = $rlState.Pass.Out
            Assert-True ($out -match [regex]::Escape($rlPassMarker)) "The console output lacks the marker:`n$out"
            Assert-True ([IO.File]::ReadAllText($rlState.Log) -match [regex]::Escape($rlPassMarker)) 'The log lacks the marker.'
            Assert-True ((& $rlBlock $out)[0] -ceq "Log: $($rlState.Log)") "The block's Log line is '$((& $rlBlock $out)[0])', not the file '$($rlState.Log)'."
        }

        Invoke-HookRow 'run-logged on a failing command exits with the command exit code 3, in the result block and as the log second-last line.' {
            $r = & $rlRun ('-Label rl-fail ' + (& $rlCommandArg $rlFailCmd))
            Assert-True ($r.Code -eq 3) "The wrapper exited $($r.Code), not 3:`n$($r.Out)`n$($r.Err)"
            $block = & $rlBlock $r.Out
            Assert-True ($block -contains 'Exit: 3') "The result block has no 'Exit: 3':`n$($r.Out)"
            $logPath = ($block[0] -replace '^Log: ', '')
            $lines = [IO.File]::ReadAllLines($logPath)
            Assert-True ($lines[-2] -ceq 'Exit: 3') "The log second-last line is '$($lines[-2])'."
            Assert-True (($lines -contains $rlFailMarker) -and ($block -contains $rlFailMarker)) 'The failing command output is missing from the log or the block.'
        }

        Invoke-HookRow 'Two run-logged runs with the same label back to back write two distinct log files, each named <yyyyMMdd-HHmmss>-<label>-<6 hex>.log.' {
            $paths = @(1..2 | ForEach-Object { ((& $rlBlock (& $rlRun ('-Label rl-twin ' + (& $rlCommandArg $rlPassCmd))).Out)[0]) -replace '^Log: ', '' })
            Assert-True ($paths[0] -cne $paths[1] -and (Test-Path -LiteralPath $paths[0]) -and (Test-Path -LiteralPath $paths[1])) "The two runs logged to: $($paths -join ' | ')"
            foreach ($path in $paths) { Assert-True ([IO.Path]::GetFileName($path) -cmatch '^\d{8}-\d{6}-rl-twin-[0-9a-f]{6}\.log$') "The log file name is '$([IO.Path]::GetFileName($path))'." }
        }

        Invoke-HookRow 'A double-quoted run-logged argument holding a space and && reaches the command intact: the console and the log both hold ARG=a b && c, and the wrapper exits 0.' {
            $r = & $rlRun ('-Label rl-arg -Command "\"' + $rlArgCmd + '\" -Text \"a b && c\""')
            Assert-True ($r.Code -eq 0) "The wrapper exited $($r.Code):`n$($r.Out)`n$($r.Err)"
            Assert-True (@($r.Out -split "\r?\n") -ccontains 'ARG=a b && c') "The console output lacks 'ARG=a b && c':`n$($r.Out)"
            $logPath = ((& $rlBlock $r.Out)[0] -replace '^Log: ', '')
            Assert-True ([IO.File]::ReadAllLines($logPath) -ccontains 'ARG=a b && c') "The log lacks 'ARG=a b && c'."
        }

        Invoke-HookRow 'The run-logged result block ends with the last 15 of 20 numbered output lines, line 6 to line 20 in order.' {
            $r = & $rlRun ('-Label rl-tail ' + (& $rlCommandArg $rlCountCmd))
            Assert-True ($r.Code -eq 0) "The wrapper exited $($r.Code):`n$($r.Out)`n$($r.Err)"
            $block = & $rlBlock $r.Out
            $tailLines = @($block[([array]::IndexOf($block, '--- last 15 lines ---') + 1)..($block.Count - 1)])
            $expected = @(6..20 | ForEach-Object { "line $_" })
            Assert-True (($tailLines -join "`n") -ceq ($expected -join "`n")) "The block tail is: $($tailLines -join ' | ')"
        }

        Invoke-HookRow 'run-logged without -ResultPath writes no result file: the only new file in the artifacts folder is the one log, and the result path stays absent.' {
            $before = @(Get-ChildItem -LiteralPath $rlArtifacts -Recurse -File -Force | ForEach-Object FullName)
            $r = & $rlRun ('-Label rl-noresult ' + (& $rlCommandArg $rlPassCmd))
            Assert-True ($r.Code -eq 0) "The wrapper exited $($r.Code):`n$($r.Out)`n$($r.Err)"
            $added = @(Get-ChildItem -LiteralPath $rlArtifacts -Recurse -File -Force | Where-Object { $before -notcontains $_.FullName })
            Assert-True ($added.Count -eq 1 -and $added[0].Extension -eq '.log') "Expected one new .log, found: $($added.FullName -join ', ')"
            Assert-True (-not (Test-Path -LiteralPath $rlResultDir)) "A result folder appeared: $rlResultDir"
        }

        Invoke-HookRow 'run-logged -ResultPath on a passing command creates the missing folder and writes {"exit":0,"log":<the printed Log: path>,"pid":<its own process id>} as UTF-8 without a BOM, and the log exists.' {
            $resultPath = Join-Path $rlResultDir 'pass result.json'
            $r = & $rlRun ('-Label rl-result-pass ' + (& $rlCommandArg $rlPassCmd) + ' -ResultPath "' + $resultPath + '"')
            Assert-True ($r.Code -eq 0) "The wrapper exited $($r.Code):`n$($r.Out)`n$($r.Err)"
            Assert-True (Test-Path -LiteralPath $resultPath -PathType Leaf) "No result file at $resultPath."
            $bytes = [IO.File]::ReadAllBytes($resultPath)
            Assert-True ($bytes.Count -gt 2 -and $bytes[0] -eq [byte][char]'{') 'The result file does not start with { (BOM or text first).'
            $result = [Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json
            Assert-True (($result.PSObject.Properties.Name -join ',') -ceq 'exit,log,pid') "The result properties are: $($result.PSObject.Properties.Name -join ',')"
            Assert-True (($result.pid -is [int] -or $result.pid -is [long]) -and $result.pid -eq $r.Pid) "The result pid is '$($result.pid)', not the wrapper process id $($r.Pid)."
            Assert-True ($result.exit -is [int] -and $result.exit -eq 0) "The result exit is '$($result.exit)'."
            Assert-True ($result.log -ceq ((& $rlBlock $r.Out)[0] -replace '^Log: ', '') -and (Test-Path -LiteralPath $result.log -PathType Leaf)) "The result log '$($result.log)' is not the printed log file."
        }

        Invoke-HookRow 'run-logged -ResultPath on a failing command writes exit 3 and the log whose second-last line is Exit: 3, and still exits 3.' {
            $resultPath = Join-Path $rlResultDir 'fail result.json'
            $r = & $rlRun ('-Label rl-result-fail ' + (& $rlCommandArg $rlFailCmd) + ' -ResultPath "' + $resultPath + '"')
            Assert-True ($r.Code -eq 3) "The wrapper exited $($r.Code), not 3:`n$($r.Out)`n$($r.Err)"
            $result = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json
            Assert-True ($result.exit -is [int] -and $result.exit -eq 3) "The result exit is '$($result.exit)'."
            Assert-True ($result.log -ceq ((& $rlBlock $r.Out)[0] -replace '^Log: ', '')) "The result log '$($result.log)' is not the printed log file."
            Assert-True ([IO.File]::ReadAllLines($result.log)[-2] -ceq 'Exit: 3') 'The named log does not end with Exit: 3.'
        }

        Invoke-HookRow 'run-logged -ResultPath writes no result file when it refuses a missing -Label (exit 2).' {
            $resultPath = Join-Path $rlResultDir 'refused result.json'
            $r = & $rlRun ((& $rlCommandArg $rlPassCmd) + ' -ResultPath "' + $resultPath + '"')
            Assert-True ($r.Code -eq 2) "The wrapper exited $($r.Code), not 2."
            Assert-True (-not (Test-Path -LiteralPath $resultPath)) 'A refusal wrote a result file.'
        }

        Invoke-HookRow 'run-logged without -Label exits 2 with a run-logged message on stderr and writes no log.' {
            $before = @(Get-ChildItem -LiteralPath $rlArtifacts -Recurse -File -Force).Count
            $r = & $rlRun (& $rlCommandArg $rlPassCmd)
            $after = @(Get-ChildItem -LiteralPath $rlArtifacts -Recurse -File -Force).Count
            Assert-True ($r.Code -eq 2 -and $r.Err -match 'run-logged: ' -and $r.Out -notmatch 'run-logged result') "Exit $($r.Code); stderr '$($r.Err)'; stdout '$($r.Out)'."
            Assert-True ($after -eq $before) "The run wrote $($after - $before) file(s)."
        }
    }
    finally {
        if ($null -eq $rlPrevious) { Remove-Item -LiteralPath Env:Y4NGZ_ARTIFACTS_ROOT -ErrorAction SilentlyContinue } else { $env:Y4NGZ_ARTIFACTS_ROOT = $rlPrevious }
    }

    # The harness renderer, against a throwaway repo whose .agents/omp holds one
    # role template, the rules template, its Company variables and the common session block.
    $render = Join-Path $repoRoot '.agents/scripts/render-harness.ps1'
    $renderRepo = Join-Path $fixture 'render repo'
    $renderOmp = Join-Path $renderRepo '.agents/omp'
    $blockBegin = '<!-- Y4NGZ-COMMON-SESSION-BLOCK:BEGIN -->'
    $blockEnd = '<!-- Y4NGZ-COMMON-SESSION-BLOCK:END -->'
    $includeLine = '<!-- Y4NGZ-INCLUDE: COMMON_SESSION_BLOCK -->'
    Write-Fixture (Join-Path $renderRepo 'Y4NGZCompany.slnx') '<Solution />'
    Write-Fixture (Join-Path $renderOmp 'agents/fixture-role.md.tmpl') "---`nname: fixture-role`ndescription: Fixture role for {{repo}}`ntools: read, grep, bash`n---`nBuild {{repo}} with {{build}}.`n"
    Write-Fixture (Join-Path $renderOmp 'agents/vars/Company.json') '{"repo":"Y4NGZCompany","build":"dotnet build"}'
    Write-Fixture (Join-Path $renderOmp 'startup/COMMON_SESSION_BLOCK.md') "$blockBegin`nShared session rule.`n$blockEnd`n"
    Write-Fixture (Join-Path $renderOmp 'startup/RULES.md.tmpl') "# {{repo}} rules`n"
    $ompRole = Join-Path $renderRepo '.omp/agents/fixture-role.md'
    $claudeRole = Join-Path $renderRepo '.claude/agents/fixture-role.md'
    $rulesFile = Join-Path $renderRepo '.omp/RULES.md'
    $ompExpected = "---`nname: fixture-role`ndescription: Fixture role for Y4NGZCompany`ntools: read, grep, bash`n---`nBuild Y4NGZCompany with dotnet build.`n"
    $claudeExpected = "---`nname: fixture-role`ndescription: Fixture role for Y4NGZCompany`ntools: Read, Grep, Bash`nmodel: inherit`n---`nBuild Y4NGZCompany with dotnet build.`n"
    $renderRun = { param([switch]$Check) @(& $render -RepoRoot $renderRepo -Check:$Check) }

    Invoke-HookRow 'The harness render writes each role template to .omp/agents with its variables and to .claude/agents with model: inherit and capitalised tools, and the rules template to .omp/RULES.md.' {
        $out = (& $renderRun) -join ' | '
        Assert-True ($out -eq 'Harness: 3 file(s) rendered, 0 unchanged.') "The first render reported: $out"
        Assert-True ((Test-Path -LiteralPath $ompRole) -and [IO.File]::ReadAllText($ompRole) -ceq $ompExpected) 'The .omp role was not the substituted template.'
        Assert-True ((Test-Path -LiteralPath $claudeRole) -and [IO.File]::ReadAllText($claudeRole) -ceq $claudeExpected) 'The .claude role lacks model: inherit, capitalised tools or the substituted body.'
        Assert-True ((Test-Path -LiteralPath $rulesFile) -and [IO.File]::ReadAllText($rulesFile) -ceq "# Y4NGZCompany rules`n") 'The .omp/RULES.md was not the substituted rules template.'
    }

    Invoke-HookRow 'A second harness render with nothing changed writes nothing.' {
        $before = @($ompRole, $claudeRole | ForEach-Object { (Get-Item -LiteralPath $_).LastWriteTimeUtc.Ticks }) -join ','
        $out = (& $renderRun) -join ' | '
        Assert-True ($out -eq 'Harness: 0 file(s) rendered, 3 unchanged.') "The second render reported: $out"
        $after = @($ompRole, $claudeRole | ForEach-Object { (Get-Item -LiteralPath $_).LastWriteTimeUtc.Ticks }) -join ','
        Assert-True ($after -eq $before) 'An unchanged render rewrote a role file.'
    }

    Invoke-HookRow 'A hand-edited rendered role fails the harness check by path and exit code without being rewritten; a normal render restores it and the check passes.' {
        [IO.File]::AppendAllText($ompRole, "hand edit`n", $utf8)
        $out = & $renderRun -Check
        $code = $LASTEXITCODE
        $diffs = @($out | Where-Object { $_ -like 'DIFF *' }) -join ' | '
        Assert-True ($code -eq 1 -and $diffs -eq 'DIFF .omp/agents/fixture-role.md') "The check after an edit exited $code with: $($out -join ' | ')"
        Assert-True ([IO.File]::ReadAllText($ompRole) -ceq "${ompExpected}hand edit`n") 'The check rewrote the edited role.'
        $out = (& $renderRun) -join ' | '
        Assert-True ($out -eq 'Harness: 1 file(s) rendered, 2 unchanged.' -and [IO.File]::ReadAllText($ompRole) -ceq $ompExpected) "The render did not restore the edited role: $out"
        $out = & $renderRun -Check
        $code = $LASTEXITCODE
        Assert-True ($code -eq 0 -and @($out | Where-Object { $_ -like 'DIFF *' }).Count -eq 0) "The check after a render exited $code with: $($out -join ' | ')"
    }

    Invoke-HookRow 'A role template with an unknown {{key}} fails the harness render by key with a nonzero exit and writes nothing.' {
        $badRepo = Join-Path $fixture 'render bad key'
        Write-Fixture (Join-Path $badRepo 'Y4NGZCompany.slnx') '<Solution />'
        Write-Fixture (Join-Path $badRepo '.agents/omp/agents/fixture-role.md.tmpl') "---`nname: fixture-role`ndescription: Fixture`ntools: read`n---`nUses {{nokey}}.`n"
        Write-Fixture (Join-Path $badRepo '.agents/omp/agents/vars/Company.json') '{"repo":"Y4NGZCompany"}'
        Expect-Failure { & $render -RepoRoot $badRepo } '*Unknown key {{nokey}}*'
        # bootstrap and the governance check run it as a process; the throw must reach its exit code.
        $ErrorActionPreference = 'Continue'
        & powershell -NoProfile -ExecutionPolicy Bypass -File $render -RepoRoot $badRepo 2>$null | Out-Null
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        Assert-True ($code -ne 0) 'A render with an unknown key exited 0.'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $badRepo '.omp')) -and -not (Test-Path -LiteralPath (Join-Path $badRepo '.claude'))) 'A failed render wrote a role file.'
    }

    Invoke-HookRow 'The startup expansion replaces its one include line with the common session block and refuses a template holding two.' {
        $startup = Join-Path $renderRepo '.agents/STARTUP.md'
        Write-Fixture $startup "# Startup`n$includeLine`nAfter the block.`n$includeLine`n"
        Expect-Failure { & $render -RepoRoot $renderRepo -Expand $startup } '*exactly once; found 2*'
        Write-Fixture $startup "# Startup`n$includeLine`nAfter the block.`n"
        $out = @(& $render -RepoRoot $renderRepo -Expand $startup) -join "`n"
        Assert-True ($out -ceq "# Startup`n$blockBegin`nShared session rule.`n$blockEnd`nAfter the block.`n") "The expansion was not the template with the block in place of its include line:`n$out"
    }

    $waitRepo = Join-Path $fixture 'render wait repo'
    $waitOmp = Join-Path $waitRepo '.agents/omp'
    $waitTemplate = Join-Path $waitOmp 'agents/fixture-role.md.tmpl'
    $waitOmpRole = Join-Path $waitRepo '.omp/agents/fixture-role.md'
    $waitClaudeRole = Join-Path $waitRepo '.claude/agents/fixture-role.md'
    $waitRun = {
        param([switch]$Check)
        $lines = @(& $render -RepoRoot $waitRepo -Check:$Check 3>&1 | ForEach-Object { if ($_ -is [Management.Automation.WarningRecord]) { "WARNING: $($_.Message)" } else { "$_" } })
        [pscustomobject]@{ Code = $LASTEXITCODE; Lines = $lines; Text = $lines -join ' | ' }
    }
    $waitWarning = 'WARNING: .agents/omp/agents/fixture-role.md.tmpl names .agents/scripts/fixture-tool.ps1, which this repository lacks; kept .omp/agents/fixture-role.md and .claude/agents/fixture-role.md as they are. Run the sync again: .agents/scripts/sync-skills.ps1'

    Invoke-HookRow 'A role template naming an .agents/scripts script the repository lacks keeps both renders as they are, warns once with the cure and exits 0; -Check prints WAITING for each, no DIFF, reports them waiting and exits 0.' {
        Write-Fixture (Join-Path $waitRepo 'Y4NGZCompany.slnx') '<Solution />'
        Write-Fixture (Join-Path $waitOmp 'agents/vars/Company.json') '{"repo":"Y4NGZCompany"}'
        Write-Fixture (Join-Path $waitOmp 'startup/RULES.md.tmpl') "# {{repo}} rules`n"
        Write-Fixture $waitTemplate "---`nname: fixture-role`ndescription: Fixture role`ntools: read`n---`nOld text.`n"
        $first = & $waitRun
        Assert-True ($first.Text -ceq 'Harness: 3 file(s) rendered, 0 unchanged.') "The first render printed: $($first.Text)"
        $ompBefore = [IO.File]::ReadAllText($waitOmpRole)
        $claudeBefore = [IO.File]::ReadAllText($waitClaudeRole)
        Write-Fixture $waitTemplate "---`nname: fixture-role`ndescription: Fixture role`ntools: read`n---`nNew text from .agents/scripts/fixture-tool.ps1.`n"
        $out = & $waitRun
        $warnings = @($out.Lines | Where-Object { $_ -like 'WARNING:*' })
        Assert-True ([IO.File]::ReadAllText($waitOmpRole) -ceq $ompBefore -and [IO.File]::ReadAllText($waitClaudeRole) -ceq $claudeBefore) 'The waiting render rewrote a role render.'
        & powershell -NoProfile -ExecutionPolicy Bypass -File $render -RepoRoot $waitRepo 3>&1 2>&1 | Out-Null
        Assert-True ($LASTEXITCODE -eq 0) "The waiting render process exited ${LASTEXITCODE}."
        Assert-True ([IO.File]::ReadAllText($waitOmpRole) -ceq $ompBefore -and [IO.File]::ReadAllText($waitClaudeRole) -ceq $claudeBefore) 'The waiting render process rewrote a role render.'
        Assert-True ($warnings.Count -eq 1 -and $warnings[0] -ceq $waitWarning) "The waiting render warned: $($warnings -join ' | ')"
        Assert-True ((@($out.Lines | Where-Object { $_ -like 'Harness: *' }) -join '|') -ceq 'Harness: 0 file(s) rendered, 1 unchanged, 2 waiting for a missing script.') "The waiting render summarised: $($out.Text)"
        $check = & $waitRun -Check
        Assert-True ($check.Code -eq 0 -and @($check.Lines | Where-Object { $_ -like 'DIFF *' }).Count -eq 0) "The waiting check exited $($check.Code): $($check.Text)"
        Assert-True ((@($check.Lines | Where-Object { $_ -like 'WAITING *' }) -join '|') -ceq 'WAITING .omp/agents/fixture-role.md|WAITING .claude/agents/fixture-role.md') "The waiting check did not print WAITING for both renders: $($check.Text)"
        Assert-True ((@($check.Lines | Where-Object { $_ -like 'Harness check: *' }) -join '|') -ceq 'Harness check: 0 of 3 file(s) differ from their templates, 2 waiting for a missing script.') "The waiting check summarised: $($check.Text)"
    }

    # Continues from the first row's state: the renders hold the old text.
    Invoke-HookRow 'Once the named script exists, the render writes both role renders with the new text and the check passes with the plain summary.' {
        Write-Fixture (Join-Path $waitRepo '.agents/scripts/fixture-tool.ps1') '# fixture'
        $out = & $waitRun
        Assert-True ($out.Text -ceq 'Harness: 2 file(s) rendered, 1 unchanged.') "The render after the script appeared printed: $($out.Text)"
        $newBody = "New text from .agents/scripts/fixture-tool.ps1.`n"
        Assert-True ([IO.File]::ReadAllText($waitOmpRole).EndsWith($newBody, [StringComparison]::Ordinal) -and [IO.File]::ReadAllText($waitClaudeRole).EndsWith($newBody, [StringComparison]::Ordinal)) 'A role render lacks the new text.'
        $check = & $waitRun -Check
        Assert-True ($check.Code -eq 0 -and $check.Text -ceq 'Harness check: 0 of 3 file(s) differ from their templates.') "The check exited $($check.Code): $($check.Text)"
    }

    Invoke-HookRow 'worktree-dirt.ps1: a modified role render whose template waits for a missing script is Real, a modified render equal to the library render is Noise.' {
        . (Join-Path $repoRoot '.claude/skills/workspace-audit/worktree-dirt.ps1')
        $dirtLibrary = Join-Path $fixture 'waiting library'
        $dirtRepo = Join-Path $fixture 'waiting dirt repo'
        $libOmp = Join-Path $dirtLibrary 'omp'
        $roleText = { param([string]$Name, [string]$Body) "---`nname: $Name`ndescription: Fixture role`ntools: read`n---`n$Body`n" }
        foreach ($root in @($libOmp, (Join-Path $dirtRepo '.agents/omp'))) {
            Write-Fixture (Join-Path $root 'agents/vars/Company.json') '{"repo":"Y4NGZCompany"}'
            Write-Fixture (Join-Path $root 'startup/RULES.md.tmpl') "# {{repo}} rules`n"
        }
        Write-Fixture (Join-Path $dirtRepo 'Y4NGZCompany.slnx') '<Solution />'
        foreach ($role in @('waiting-role', 'plain-role')) { Write-Fixture (Join-Path $dirtRepo ".agents/omp/agents/$role.md.tmpl") (& $roleText $role 'Old text.') }
        & $fixtureGit $fixture @('init', '--quiet', $dirtRepo) | Out-Null
        & $render -RepoRoot $dirtRepo | Out-Null
        & $commitAll $dirtRepo 'old renders'
        Write-Fixture (Join-Path $libOmp 'agents/waiting-role.md.tmpl') (& $roleText 'waiting-role' 'New text from .agents/scripts/fixture-tool.ps1.')
        Write-Fixture (Join-Path $libOmp 'agents/plain-role.md.tmpl') (& $roleText 'plain-role' 'New text.')
        & $render -RepoRoot $dirtRepo -Source $libOmp 3>$null | Out-Null
        $waitingClaude = Join-Path $dirtRepo '.claude/agents/waiting-role.md'
        Write-Fixture $waitingClaude ([IO.File]::ReadAllText($waitingClaude) + "A local edit.`n")
        $d = Get-WorktreeDirt -WorkTree $dirtRepo -RepoKey Company -Library $dirtLibrary -Renderer $render
        $summary = if ($null -eq $d) { 'null' } else { (@($d.Paths | ForEach-Object { "$($_.Status.Trim()) $($_.Path) Noise=$($_.Noise)" }) -join ' | ') }
        Assert-True ($null -ne $d -and $d.Real -eq 1 -and $d.Noise -eq 2) "Expected one real and two noise paths: $summary"
        $waitingPath = @($d.Paths | Where-Object { $_.Path -eq '.claude/agents/waiting-role.md' })
        Assert-True ($waitingPath.Count -eq 1 -and -not $waitingPath[0].Noise) "A modified render whose template waits for a missing script was classed Noise, not Real: $summary"
    }

    Invoke-HookRow "This repo's committed .omp/RULES.md and role files equal the render of its templates." {
        $out = & { $ErrorActionPreference = 'Continue'; @(& powershell -NoProfile -ExecutionPolicy Bypass -File $render -RepoRoot $repoRoot -Check 2>&1 | ForEach-Object { "$_" }) }
        Assert-True ($LASTEXITCODE -eq 0) "The repo's render check exited ${LASTEXITCODE}: $($out -join ' | ')"
        $waiting = @($out | Where-Object { $_ -like 'WAITING *' })
        Assert-True ($waiting.Count -eq 0) "The repo's render check reports a render waiting for a missing script: $($waiting -join ' | ')"
    }
    Assert-True ($hookFailures.Count -eq 0) "Independent rows failed: $($hookFailures -join ' | ')"
}
finally {
    if ($null -eq $previousSkillLibrary) { Remove-Item -LiteralPath Env:Y4NGZ_SKILL_LIBRARY -ErrorAction SilentlyContinue }
    else { $env:Y4NGZ_SKILL_LIBRARY = $previousSkillLibrary }
    if ($null -eq $previousLeaseDir) { Remove-Item -LiteralPath Env:Y4NGZ_SESSION_LEASE_DIR -ErrorAction SilentlyContinue }
    else { $env:Y4NGZ_SESSION_LEASE_DIR = $previousLeaseDir }
    # The pin-store fixture sits in the system temp directory, never a worktree.
    if ([IO.Path]::GetFullPath($pinRoot).StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $pinRoot)) {
        Remove-Item -LiteralPath $pinRoot -Recurse -Force
    }
    # All fixture paths resolve inside this repo's ignored local test directory.
    $resolved = [IO.Path]::GetFullPath($fixture)
    $allowed = [IO.Path]::GetFullPath($testParent).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fixture cleanup path.' }
    foreach ($root in @(if (Test-Path -LiteralPath $fixture) { Get-ChildItem -LiteralPath $fixture -Directory | ForEach-Object FullName })) {
        $link = Join-Path $root '.agents/skills'
        if (Test-Path -LiteralPath $link) {
            if ((Get-Item -LiteralPath $link -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { [IO.Directory]::Delete($link) }
        }
    }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
Write-Output "Agent bootstrap checks: $passed passed."
