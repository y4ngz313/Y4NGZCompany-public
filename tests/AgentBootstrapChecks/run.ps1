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
function Invoke-Gate {
    param([string]$GatePath, [string]$Command, [string]$ErrorFile)
    $ErrorActionPreference = 'Continue'
    if (Test-Path -LiteralPath $ErrorFile) { Remove-Item -LiteralPath $ErrorFile -Force }
    if ($GatePath.EndsWith('.ts')) {
        $payload = @{ hook = $GatePath; cwd = $env:CLAUDE_PROJECT_DIR; command = $Command; sessionId = 'fixture-session' } | ConvertTo-Json -Compress
        $payload | & bun $script:ompDriver 2>$ErrorFile | Out-Null
    }
    else {
        $payload = @{ session_id = 'fixture-session'; tool_input = @{ command = $Command } } | ConvertTo-Json -Compress -Depth 4
        $payload | & node $GatePath 2>$ErrorFile | Out-Null
    }
    $code = $LASTEXITCODE
    $text = if (Test-Path -LiteralPath $ErrorFile) { (Get-Content -LiteralPath $ErrorFile -Raw) } else { '' }
    return [pscustomobject]@{ Code = $code; Message = [string]$text }
}

# The account-split, handoff, wait-gate and delegation-counter hooks are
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
    & git init --quiet $canonical
    if ($LASTEXITCODE -ne 0) { throw 'Fixture git init failed.' }
    # An isolated unborn fixture branch; no commits or real project worktree changes.
    & git -C $canonical worktree add --quiet --orphan -b bootstrap-fixture $worktree
    if ($LASTEXITCODE -ne 0) { throw 'Fixture linked worktree creation failed.' }
    Write-Fixture (Join-Path $worktree 'Y4NGZCompany.slnx') '<Solution />'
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
    $auditRun = {
        param($Stub, $OrcaJson, [string]$Root = $landedClone)
        if ($OrcaJson) { & $auditScript -RepoRoot $Root -SkipFetch -SkipDisk -PassThru -PullRequestLookup $Stub -OrcaWorktreeJson $OrcaJson 6>$null 3>$null }
        else { & $auditScript -RepoRoot $Root -SkipFetch -SkipDisk -PassThru -PullRequestLookup $Stub -NoOrca 6>$null 3>$null }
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
    Assert-True ($row.State -eq 'unknown' -and $row.Reason -like 'detached HEAD at*') "A detached worktree was not unknown: $($row.State) '$($row.Reason)'"
    Pass 'A detached worktree is listed by path and is unknown.'

    # Branches in worktrees are in-use to the cleaner, so it runs before any.
    & $fixtureGit $landedClone @('branch', 'ancestor', $c0) | Out-Null
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -NoPullRequestCheck 2>&1 | Out-String
    $cleanVerdict = { param([string]$Branch) if ($clean -match "(?m)^\s+(?<verdict>\S+)\s+$([regex]::Escape($Branch))\s") { $Matches.verdict } else { '' } }
    Assert-True ((& $cleanVerdict 'squash-landed') -eq 'unknown' -and (& $cleanVerdict 'identical-only') -eq 'unknown') "The cleaner offered a branch for deletion without a merged PR:`n$clean"
    Assert-True ($clean -match '(?m)^\s+unknown\s+ancestor\s+no unique commits') "The cleaner did not report a branch with no unique commits as unknown:`n$clean"
    Assert-True ($clean -match '-> 0 landed, \d+ unknown') "The cleaner summary counted a landed branch without a merged PR:`n$clean"
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -PullRequestLookup { param($Slug) @([pscustomobject]@{ headRefName = 'identical-only'; state = 'MERGED' }, [pscustomobject]@{ headRefName = 'ancestor'; state = 'MERGED' }, [pscustomobject]@{ headRefName = 'squash-landed'; state = 'CLOSED' }) } 2>&1 | Out-String
    Assert-True ((& $cleanVerdict 'identical-only') -eq 'landed') "The cleaner did not offer a branch with a merged PR and identical files:`n$clean"
    Assert-True ((& $cleanVerdict 'ancestor') -eq 'unknown') "A merged PR made the cleaner offer a branch with no unique commits:`n$clean"
    Assert-True ((& $cleanVerdict 'squash-landed') -eq 'unknown') "The cleaner treated a CLOSED PR as merged for squash-landed:`n$clean"
    Assert-True ($clean -match '-> 1 landed, ') "The cleaner summary did not count exactly one landed branch:`n$clean"
    $clean = & $cleanScript -RepoRoot $landedClone -SkipFetch -PullRequestLookup { param($Slug) throw 'gh down' } 2>&1 | Out-String
    Assert-True ((& $cleanVerdict 'identical-only') -eq 'unknown' -and $clean -match '(?m)^\s+unknown\s+identical-only\s.*pull-request state unknown') "A failed pull-request lookup did not leave the branch unknown:`n$clean"
    Pass 'The branch cleaner offers a branch for deletion only with a merged PR; closed PRs, failed lookups and no-unique-commit branches never qualify.'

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
    Pass 'A git error is unknown and never landed.'

    $landedWt = Join-Path $fixture 'landed-wt'
    $identicalWt = Join-Path $fixture 'identical-wt'
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', $landedWt, 'squash-landed') | Out-Null
    & $fixtureGit $landedClone @('worktree', 'add', '--quiet', $identicalWt, 'identical-only') | Out-Null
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
    $proposals = @($run.Proposals)
    Assert-True ($proposals.Count -eq 1) "Expected one removal proposal, found $($proposals.Count)."
    Assert-True ((& $norm $proposals[0].Path) -eq (& $norm $landedWt) -and $proposals[0].Branch -eq 'squash-landed' -and $proposals[0].PR -eq 'MERGED #7') "The wrong worktree was proposed: $($proposals[0].Path) $($proposals[0].Branch) $($proposals[0].PR)"
    $row = @($run.Rows | Where-Object { (& $norm $_.Path) -eq (& $norm $identicalWt) })
    Assert-True ($row.Count -eq 1 -and $row[0].OrcaStatus -eq 'in-progress') 'The Orca status was not joined to its worktree by path.'
    Write-Fixture (Join-Path $landedWt 'untracked.txt') 'uncommitted work'
    $run = & $auditRun $mergedStub $orcaJson
    Assert-True (@($run.Proposals).Count -eq 0) 'A worktree with uncommitted work was proposed for removal.'
    Pass 'Removal is proposed only for a clean, landed worktree whose Orca card is finished.'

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
    $gateErr = Join-Path $gateFixture 'stderr.txt'
    try {
        foreach ($blocked in @(
                'orca worktree rm --worktree active --force',
                'git worktree remove ../feature',
                'git worktree prune',
                'git branch -D feature/x',
                'powershell -File .agents/scripts/clean-landed-branches.ps1 -Apply')) {
            $verdict = Invoke-Gate -GatePath $gate -Command $blocked -ErrorFile $gateErr
            Assert-True ($verdict.Code -eq 2) "Destroying work was allowed without a grant: $blocked"
            Assert-True ($verdict.Message -match 'worktree') "Refusal did not name the missing grant: $blocked"
        }
        foreach ($allowed in @(
                'git worktree list --porcelain',
                'orca worktree create --name task --agent omp',
                'orca worktree set --worktree active --comment done',
                'git branch -vv --sort=-committerdate',
                'powershell -File .agents/scripts/clean-landed-branches.ps1 -SkipFetch')) {
            $verdict = Invoke-Gate -GatePath $gate -Command $allowed -ErrorFile $gateErr
            Assert-True ($verdict.Code -eq 0) "An inspection command was refused: $allowed"
        }
        # Reports and messages name these commands constantly. A gate that
        # refuses a command because its heredoc mentions one is unusable.
        $prose = "gh pr create --body-file - <<'BODY'`nWe should run orca worktree rm and git branch -D later.`nBODY"
        $verdict = Invoke-Gate -GatePath $gate -Command $prose -ErrorFile $gateErr
        Assert-True ($verdict.Code -eq 0) 'A heredoc that only mentions a gated command was refused.'
        $real = "git commit -F - <<'MSG'`nremove the stale worktree`nMSG"
        $verdict = Invoke-Gate -GatePath $gate -Command $real -ErrorFile $gateErr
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
    $standingErr = Join-Path $fixture 'standing-stderr.txt'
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
                $verdict = Invoke-Gate -GatePath $gatePath -Command $allowed -ErrorFile $standingErr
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
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked -ErrorFile $standingErr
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
                $verdict = Invoke-Gate -GatePath $gatePath -Command 'git push' -ErrorFile $standingErr
                & git -C $standingRepo config --unset $setting.Key
                Assert-True ($verdict.Code -eq 2) "${harness}: a plain push was allowed with $($setting.Key)=$($setting.Value)"
            }
            # AGENTS.md and CLAUDE.md are never committed, standing grant or not,
            # and a staging check that cannot run refuses rather than passes.
            Write-Fixture (Join-Path $standingRepo 'AGENTS.md') 'local only'
            & git -C $standingRepo add AGENTS.md
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"' -ErrorFile $standingErr
            & git -C $standingRepo rm --cached --quiet AGENTS.md
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'staged') "${harness}: a commit with AGENTS.md staged was allowed. $($verdict.Message)"
            $index = Join-Path $standingRepo '.git/index'
            Write-Fixture $index 'not an index'
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"' -ErrorFile $standingErr
            Remove-Item -LiteralPath $index -Force
            Assert-True ($verdict.Code -eq 2 -and $verdict.Message -match 'staged files') "${harness}: a commit was allowed when the staging check could not run (exit $($verdict.Code)). $($verdict.Message)"
            # A per-conversation grant still covers what the standing one never does.
            $expires = (Get-Date).ToUniversalTime().AddHours(1).ToString('o')
            foreach ($session in @('fixture-session', 'other-session')) {
                Write-Fixture $localGrant "{`"branch`":`"$branch`",`"expiresAt`":`"$expires`",`"evidence`":`"fixture`",`"sessionId`":`"$session`",`"grants`":{`"merge`":true}}"
                $verdict = Invoke-Gate -GatePath $gatePath -Command 'git merge main' -ErrorFile $standingErr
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
                $verdict = Invoke-Gate -GatePath $gatePath -Command $blocked -ErrorFile $standingErr
                Assert-True ($verdict.Code -eq 2) "${harness}: the standing grant allowed on main: $blocked"
            }

            $env:CLAUDE_PROJECT_DIR = $worktree
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"' -ErrorFile $standingErr
            Assert-True ($verdict.Code -eq 0) "${harness}: the canonical checkout's standing grant did not reach its worktree. $($verdict.Message)"

            $env:CLAUDE_PROJECT_DIR = $gateFixture
            $verdict = Invoke-Gate -GatePath $gatePath -Command 'git commit -m "fixture"' -ErrorFile $standingErr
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
const output: unknown[] = [];
if (input.scenario === "session-start") {
  for (const session of input.sessions) {
    const { handlers, logs } = register(input.pinDir);
    const pinned: number[] = [];
    const authStorage = {
      oauth: { accounts: () => session.accounts },
      health: {
        model: async () => {
          if (session.healthError) throw new Error(session.healthError);
          return { state: "healthy", accounts: session.health };
        },
      },
      sessions: { pin: (_provider: string, _sessionId: string, credentialId: number) => pinned.push(credentialId) > 0 },
    };
    const ctx = {
      model: { provider: "anthropic", id: "claude-opus-5-5" },
      modelRegistry: { authStorage },
      sessionManager: { getEntries: () => session.entries, getSessionId: () => session.id },
    };
    if (!handlers.session_start) throw new Error("no session_start handler registered");
    await handlers.session_start({ type: "session_start" }, ctx);
    output.push({ pinned, logs });
  }
} else if (input.scenario === "input") {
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
} else if (input.scenario === "tool-result") {
  // Each run replays [sessionId, toolName] results under one context and
  // reports the results that came back changed. The counter keeps counts for
  // the whole module, so runs use their own session ids. The profile comes
  // only from the run, never from the shell that runs the check.
  const { handlers } = register();
  if (!handlers.tool_result) throw new Error("no tool_result handler registered");
  for (const run of input.runs) {
    for (const name of ["Y4NGZ_OMP_MODE", "OMP_PROFILE", "PI_PROFILE"]) delete process.env[name];
    if (run.profile) process.env.Y4NGZ_OMP_MODE = run.profile;
    const notices: { call: number; session: string; text: string }[] = [];
    let kept = true;
    for (const [index, [sessionId, toolName]] of run.calls.entries()) {
      const ctx = {
        hasUI: run.hasUI ?? true,
        mode: run.mode ?? "tui",
        sessionManager: {
          getSessionId: () => sessionId,
          getEntries: () => (run.subagent ? [{ type: "session_init", id: "s0" }] : []),
        },
      };
      const original = `result ${index + 1}`;
      const event = { type: "tool_result", toolCallId: `call-${index}`, toolName, input: {}, content: [{ type: "text", text: original }], isError: false };
      const result = await handlers.tool_result(event, ctx);
      if (!result) continue;
      const blocks = result.content ?? [];
      kept &&= blocks[0]?.text === original;
      notices.push({ call: index + 1, session: sessionId, text: blocks.at(-1)?.text ?? "" });
    }
    output.push({ notices, kept });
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
        $out = (Invoke-HookDriver $splitHook ('"scenario":"session-start","pinDir":' + (ConvertTo-Json -InputObject $handlerStore -Compress) + ',"sessions":[' + ($sessions -join ',') + ']')).output
        $pins = @($out | ForEach-Object { @($_.pinned) -join '+' })
        Assert-True (($pins -join ',') -eq '1,4,,4,') "Expected pins 1,4,(none),4,(none) for fresh, fresh, resumed, subagent, no health; got $($pins -join ',')."
        $pinLog = @($out[0].logs | Where-Object message -eq 'anthropic-split: pinned top-level session to Claude account')
        Assert-True ($pinLog.Count -eq 1 -and $pinLog[0].data.credentialId -eq 1 -and $pinLog[0].data.account -eq 'csgospam1234' -and $pinLog[0].data.model -eq 'claude-opus-5-5' -and $pinLog[0].data.reason) "The top-level pin was not logged with account, credential, model and reason: $(ConvertTo-Json -InputObject $out[0].logs -Compress -Depth 5)"
        $skipLog = @($out[4].logs | Where-Object message -eq 'anthropic-split: top-level session not pinned')
        Assert-True ($skipLog.Count -eq 1 -and $skipLog[0].data.reason -like '*usage endpoint down*') "A failed health call was not logged with its reason: $(ConvertTo-Json -InputObject $out[4].logs -Compress -Depth 5)"
        $records = @(Get-ChildItem -LiteralPath $handlerStore -Filter '*.json')
        Assert-True ($records.Count -eq 2) "Expected the two fresh top-level pins in the store, found $($records.Count)."
    }

    $hold = {
        param([hashtable]$Change)
        $facts = [ordered]@{ hasUI = $true; interactive = $true; subagent = $false; orcaWorker = $false; provider = 'anthropic'; queuedWork = $false; text = 'pick up the cart fix'; now = 1790000000000; lastActivity = [ordered]@{ at = 1789996340000; promptTokens = 150000 } }
        foreach ($key in $Change.Keys) { $facts[$key] = $Change[$key] }
        '{"fn":"shouldHoldIdlePrompt","args":[' + (ConvertTo-Json -InputObject $facts -Compress -Depth 5) + ']}'
    }
    $activity = { param([long]$At, [int]$Tokens) [ordered]@{ at = $At; promptTokens = $Tokens } }
    $assistant = { param([string]$Id) '{"type":"message","id":"' + $Id + '","message":{"role":"assistant","timestamp":1789992800000,"stopReason":"stop","usage":{"input":10000,"cacheRead":140000,"cacheWrite":0},"content":[]}}' }
    $facts = { param([string]$Entries) '{"fn":"idleSessionFacts","args":[' + $Entries + ',' + $Entries + ']}' }

    Invoke-HookRow 'An idle return is held only after more than 60 min since the latest activity on a last-turn prompt of at least 100k tokens, and a compaction since then ends the hold.' {
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $hold @{}),
                    (& $hold @{ lastActivity = (& $activity 1789996400000 150000) }),
                    (& $hold @{ lastActivity = (& $activity 1789996460000 150000) }),
                    (& $hold @{ lastActivity = (& $activity 1789996340000 99999) }),
                    (& $hold @{ lastActivity = (& $activity 1789996340000 100000) }),
                    (& $hold @{ lastActivity = $null }),
                    (& $facts ('[{"type":"message","id":"u1","message":{"role":"user","content":"go"}},' + (& $assistant 'a1') + ',{"type":"compaction","id":"k1"}]'))))).output
        & $expectBools $out @($true, $false, $false, $false, $true, $false) 'shouldHoldIdlePrompt'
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
                    (& $hold @{ hasUI = $false }),
                    (& $hold @{ interactive = $false }),
                    (& $hold @{ provider = 'openai-codex' }),
                    (& $hold @{ queuedWork = $true }),
                    (& $hold @{ text = '/handoff' }),
                    (& $hold @{ text = '!git status' }),
                    (& $hold @{ text = '$ print(1)' }),
                    (& $hold @{ text = '$HOME is set, carry on' })))).output
        & $expectBools $out @($false, $false, $false, $false, $false, $false, $false, $true) 'shouldHoldIdlePrompt'
    }

    Invoke-HookRow 'A subagent session never has an idle prompt held.' {
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $facts ('[{"type":"session_init","id":"s0"},{"type":"message","id":"u1","message":{"role":"user","content":"go"}},' + (& $assistant 'a1') + ']')),
                    (& $hold @{ subagent = $true })))).output
        Assert-True ($out[0].subagent -eq $true -and $out[0].orcaWorker -eq $false -and $out[0].lastActivity.promptTokens -eq 150000) "A session_init entry did not mark a subagent: $(ConvertTo-Json -InputObject $out[0] -Compress)"
        & $expectBools @($out[1]) @($false) 'shouldHoldIdlePrompt'
    }

    Invoke-HookRow 'An Orca-dispatched worker is recognised by the dispatch preamble and never has an idle prompt held; a coordinator in an Orca terminal still does.' {
        $preamble = "You are working inside Orca, a multi-agent IDE. You are a dispatched worker.`nYour task ID is: task_1`n  orca orchestration send --from term_w --dispatch-capability cap_1 --type worker_done --subject `"<short status>`" --task-id task_1 --dispatch-id d_1 --outcome succeeded"
        $worker = '[{"type":"message","id":"w1","message":{"role":"user","content":[{"type":"text","text":' + (ConvertTo-Json -InputObject $preamble -Compress) + '}]}},' + (& $assistant 'w2') + ']'
        $coordinator = '[{"type":"message","id":"c1","message":{"role":"user","content":"Coordinate #1268 from this Orca terminal; workers report with orca orchestration send --type worker_done."}},' + (& $assistant 'c2') + ']'
        $out = (Invoke-HookDriver $handoffHook (& $calls @(
                    (& $facts $worker),
                    (& $facts $coordinator),
                    (& $hold @{ orcaWorker = $true }),
                    (& $hold @{ text = $preamble }),
                    (& $hold @{})))).output
        Assert-True ($out[0].orcaWorker -eq $true -and $out[0].subagent -eq $false -and $out[0].lastActivity.promptTokens -eq 150000) "The dispatch preamble did not mark an Orca worker: $(ConvertTo-Json -InputObject $out[0] -Compress)"
        Assert-True ($out[1].orcaWorker -eq $false) 'A coordinator session was taken for an Orca worker.'
        & $expectBools @($out[2], $out[3], $out[4]) @($false, $false, $true) 'shouldHoldIdlePrompt'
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

    $gateHook = Join-Path $repoRoot '.omp/hooks/pre/orchestration-gate.ts'
    Invoke-HookRow 'The wait gate refuses a bare orca orchestration check in any segment or redirected, sleep, Start-Sleep and timeout /t, pointing at the wait; it allows waits, peeks, acks, --all, text that only names the command, a coreutils timeout, a later sleep, a longer subcommand, other tools and a call without input.' {
        $refuse = @('orca orchestration check --json', 'orca orchestration check>out.txt', 'sleep 30', 'Start-Sleep 5', 'timeout /t 5', 'cd x && orca orchestration check --terminal t --json')
        $allow = @('orca orchestration check --wait --timeout-ms 60000', 'orca orchestration check --peek', 'orca orchestration check --ack d_1 --wait --timeout-ms 1000', 'orca orchestration check --ack d_1', 'orca orchestration check --all', 'grep -n "orca orchestration check" f', 'git commit -m "orca orchestration check --json"', 'timeout 30 bun test', 'echo hi && sleep 1', 'orca orchestration check-foo')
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
            if ($expected -eq 'refused') { Assert-True ($result.reason -like 'Wait gate (#497):*orca orchestration check --wait*') "The refusal of '$($named[$i])' did not point at the wait: $($result.reason)" }
        }
    }

    $counterHook = Join-Path $repoRoot '.omp/hooks/pre/delegation-counter.ts'
    Invoke-HookRow 'The delegation counter appends one notice at the 40th bash or eval call since the last task dispatch, keeping the result, and counts each session apart; subagents, sessions without UI, print mode and the visual profile get none.' {
        $results = { param([string]$Session, [string]$Tool, [int]$Count) @(1..$Count | ForEach-Object { '["' + $Session + '","' + $Tool + '"]' }) }
        $run = { param([string]$Options, [string[]]$Results) '{' + $Options + '"calls":[' + ($Results -join ',') + ']}' }
        $interleaved = @(1..40 | ForEach-Object { '["pair-p","bash"]'; '["pair-q","bash"]' })
        $runs = @(
            (& $run '' @(& $results 'count-a' 'bash' 41)),
            (& $run '' (@(& $results 'reset-b' 'bash' 30) + @(& $results 'reset-b' 'task' 1) + @(& $results 'reset-b' 'bash' 40))),
            (& $run '' (@(& $results 'eval-c' 'bash' 20) + @(& $results 'eval-c' 'eval' 20))),
            (& $run '"subagent":true,' @(& $results 'sub-d' 'bash' 40)),
            (& $run '"hasUI":false,' @(& $results 'noui-e' 'bash' 40)),
            (& $run '"mode":"print",' @(& $results 'print-f' 'bash' 40)),
            (& $run '"profile":"visual",' @(& $results 'visual-g' 'bash' 40)),
            (& $run '' $interleaved))
        $out = @((Invoke-HookDriver $counterHook ('"scenario":"tool-result","runs":[' + ($runs -join ',') + ']')).output)
        $seen = @($out | ForEach-Object { @($_.notices | ForEach-Object { "$($_.session)@$($_.call)" }) -join '+' }) -join ','
        Assert-True ($seen -eq 'count-a@40,reset-b@71,eval-c@40,,,,,pair-p@79+pair-q@80') "Expected notices count-a@40, reset-b@71 (the 40th after the dispatch), eval-c@40, none for a subagent, no UI, print mode or the visual profile, and pair-p@79+pair-q@80; got $seen."
        $notice = @($out[0].notices)[0]
        Assert-True ($notice.text -like '*40 bash/eval calls since the last dispatch*') "The notice did not name the count: $($notice.text)"
        Assert-True (@($out | Where-Object { -not $_.kept }).Count -eq 0) 'A notice replaced the tool result instead of being appended to it.'
    }

    # The harness renderer, against a throwaway repo whose .agents/omp holds one
    # role template, its Company variables and the common session block.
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
    $ompRole = Join-Path $renderRepo '.omp/agents/fixture-role.md'
    $claudeRole = Join-Path $renderRepo '.claude/agents/fixture-role.md'
    $ompExpected = "---`nname: fixture-role`ndescription: Fixture role for Y4NGZCompany`ntools: read, grep, bash`n---`nBuild Y4NGZCompany with dotnet build.`n"
    $claudeExpected = "---`nname: fixture-role`ndescription: Fixture role for Y4NGZCompany`ntools: Read, Grep, Bash`nmodel: inherit`n---`nBuild Y4NGZCompany with dotnet build.`n"
    $renderRun = { param([switch]$Check) @(& $render -RepoRoot $renderRepo -Check:$Check) }

    Invoke-HookRow 'The harness render writes each role template to .omp/agents with its variables and to .claude/agents with model: inherit and capitalised tools.' {
        $out = (& $renderRun) -join ' | '
        Assert-True ($out -eq 'Harness: 2 file(s) rendered, 0 unchanged.') "The first render reported: $out"
        Assert-True ((Test-Path -LiteralPath $ompRole) -and [IO.File]::ReadAllText($ompRole) -ceq $ompExpected) 'The .omp role was not the substituted template.'
        Assert-True ((Test-Path -LiteralPath $claudeRole) -and [IO.File]::ReadAllText($claudeRole) -ceq $claudeExpected) 'The .claude role lacks model: inherit, capitalised tools or the substituted body.'
    }

    Invoke-HookRow 'A second harness render with nothing changed writes nothing.' {
        $before = @($ompRole, $claudeRole | ForEach-Object { (Get-Item -LiteralPath $_).LastWriteTimeUtc.Ticks }) -join ','
        $out = (& $renderRun) -join ' | '
        Assert-True ($out -eq 'Harness: 0 file(s) rendered, 2 unchanged.') "The second render reported: $out"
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
        Assert-True ($out -eq 'Harness: 1 file(s) rendered, 1 unchanged.' -and [IO.File]::ReadAllText($ompRole) -ceq $ompExpected) "The render did not restore the edited role: $out"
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
    Assert-True ($hookFailures.Count -eq 0) "Independent rows failed: $($hookFailures -join ' | ')"
}
finally {
    if ($null -eq $previousSkillLibrary) { Remove-Item -LiteralPath Env:Y4NGZ_SKILL_LIBRARY -ErrorAction SilentlyContinue }
    else { $env:Y4NGZ_SKILL_LIBRARY = $previousSkillLibrary }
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
