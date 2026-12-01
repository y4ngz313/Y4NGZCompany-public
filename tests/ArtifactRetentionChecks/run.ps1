[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$scripts = Join-Path $repoRoot '.agents/scripts'
$clean = Join-Path $scripts 'clean-artifacts.ps1'
$sweep = Join-Path $scripts 'sweep-orphan-artifacts.ps1'
$fixtureLock = Join-Path $scripts 'fixture-lock.ps1'
# The F rows call Enter-FixtureLock in this process, as a native runner does.
. $fixtureLock
$own = [IO.Path]::GetFullPath(([string](& (Join-Path $scripts 'artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)).Trim()).TrimEnd('\')
$artifactsRoot = Split-Path -Parent (Split-Path -Parent $own)
# Every fixture lives under this checkout's own artifacts folder, never in the worktree.
$fixture = Join-Path $own ('retention-check-' + [guid]::NewGuid().ToString('N'))
$utf8 = [Text.UTF8Encoding]::new($false)
$passed = 0
$failures = [Collections.Generic.List[string]]::new()
$deadProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()

function Write-Fixture {
    param([string]$Path, [string]$Content = 'fixture')
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, $Content, $utf8)
}
function New-SizedFile {
    param([string]$Path, [long]$Bytes)
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    $stream = [IO.File]::Create($Path)
    try { $stream.SetLength($Bytes) } finally { $stream.Dispose() }
}
function Set-Cold {
    # Every file and directory under $Path last written two days ago.
    param([string]$Path)
    $when = (Get-Date).AddDays(-2)
    foreach ($item in @(Get-ChildItem -LiteralPath $Path -Recurse -Force) + @(Get-Item -LiteralPath $Path)) { $item.LastWriteTime = $when }
}
function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}
function Invoke-Script {
    # Runs a cleanup script in its own process, as a session does.
    param([string]$Script, [string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    $lines = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $Script @Arguments 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $nonEmpty = @($lines | Where-Object { $_.Trim() })
    $last = if ($nonEmpty.Count -gt 0) { $nonEmpty[-1].Trim() } else { '' }
    return [pscustomobject]@{ Code = $code; Lines = $lines; Last = $last; Text = ($lines -join "`n") }
}
# Rows are independent: each reports its own failure and the suite fails once
# at the end, so one broken rule shows every row that catches it.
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
function Start-LockHolder {
    # Another process takes the fixture lock (optionally recording a different pid), signals a marker
    # file and sleeps; the caller kills it in finally. Returns once the lock is held.
    param([string]$Path, [int]$Seconds, [int]$RecordPid = 0)
    $marker = Join-Path $fixture ('holder-' + [guid]::NewGuid().ToString('N') + '.ready')
    $q = { param($s) "'" + $s.Replace("'", "''") + "'" }
    $rewrite = if ($RecordPid) {
        @"
`$stream = @(`$global:Y4NGZFixtureLocks.Values)[0]
`$bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject ([ordered]@{ pid = $RecordPid; started = [DateTime]::UtcNow.ToString('o'); checkout = 'retention-check holder' })))
`$stream.SetLength(0); `$stream.Position = 0; `$stream.Write(`$bytes, 0, `$bytes.Length); `$stream.Flush()
"@
    }
    $command = @"
`$ErrorActionPreference = 'Stop'
. $(& $q $fixtureLock)
Enter-FixtureLock -Path $(& $q $Path) -TimeoutMinutes 0
$rewrite
[IO.File]::WriteAllText($(& $q $marker), 'ready')
Start-Sleep -Seconds $Seconds
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $holder = Start-Process -FilePath powershell -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-EncodedCommand', $encoded) -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while (-not (Test-Path -LiteralPath $marker)) {
        if ($holder.HasExited) { throw "The lock holder exited $($holder.ExitCode) before taking $Path." }
        if ([DateTime]::UtcNow -gt $deadline) { Stop-LockHolder $holder; throw "The lock holder did not take $Path within 20 s." }
        Start-Sleep -Milliseconds 100
    }
    return $holder
}
function Stop-LockHolder {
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
function Invoke-EnterLock {
    # Enter-FixtureLock in this process; returns its Write-Host lines, the error message and the seconds taken.
    param([string]$Path, [double]$TimeoutMinutes, [double]$PollSeconds = 15)
    $lines = [Collections.Generic.List[string]]::new()
    $message = $null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try { Enter-FixtureLock -Path $Path -TimeoutMinutes $TimeoutMinutes -PollSeconds $PollSeconds 6>&1 | ForEach-Object { $lines.Add("$_") } }
    catch { $message = $_.Exception.Message }
    return [pscustomobject]@{ Lines = $lines.ToArray(); Text = ($lines -join "`n"); Error = $message; Seconds = $watch.Elapsed.TotalSeconds }
}

try {
    [IO.Directory]::CreateDirectory($fixture) | Out-Null

    Invoke-Row 'A1 clean-artifacts reports every D3 class without deleting, then -Apply deletes them, moves each D4 whitelist file to _retained and spares locked projects, frames without video, Unity project sources and .git' {
        $a1 = Join-Path $fixture 'a1'
        # One directory or file per D3 class.
        $classPaths = @(
            'unityproj\Library', 'unityproj\Temp', 'unityproj\Logs', 'unityproj\obj', 'unityproj\.vs',
            'basered', 'mutexport', 'baseline\abc1234', 'trees', 'scratch', 'head13', 'x-src', 'y-tree', 'proj-a', 'isolate\k\tests',
            'bin', 'obj',
            'native-sweep\projects', 'cctv-spawn-fixture', 'cctv-squad-ping-fixture', 'z-isolated', 'native-project', 'w\project',
            'frames')
        foreach ($p in $classPaths) { Write-Fixture (Join-Path $a1 "$p\fill.bin") }
        Write-Fixture (Join-Path $a1 'a.tar')
        Write-Fixture (Join-Path $a1 'loose.zip')
        $classPaths += @('a.tar', 'loose.zip')
        Write-Fixture (Join-Path $a1 'unityproj\Assets\a.txt')
        Write-Fixture (Join-Path $a1 'unityproj\ProjectSettings\ProjectVersion.txt')
        Write-Fixture (Join-Path $a1 'z-isolated\Assets\b.txt')
        Write-Fixture (Join-Path $a1 'z-isolated\ProjectSettings\ProjectVersion.txt')
        Write-Fixture (Join-Path $a1 'w\project\Assets\x.prefab')
        for ($i = 0; $i -lt 150; $i++) { Write-Fixture (Join-Path $a1 ('frames\f{0:D4}.png' -f $i)) }
        Write-Fixture (Join-Path $a1 'frames.mp4')
        # Survivors: what is not a class, the -results sibling of a baseline
        # export, archives under releases\ and zips\, a locked Unity project, a
        # frame directory with no video beside it, a Unity project's sources
        # (Head matches head*) and a .git directory (heads matches head*).
        $keepers = @(
            'unityproj\Assets\a.txt', 'unityproj\ProjectSettings\ProjectVersion.txt', 'baseline\abc1234-results\result.txt',
            'isolate\k\keep.bin', 'releases\a.zip', 'zips\b.zip', 'native-sweep\keep.bin', 'w\keep.bin', 'frames.mp4',
            'locked-unity\Library\cache.bin', 'locked-unity\.lock', 'locked-unity\Assets\c.txt', 'locked-unity\ProjectSettings\ProjectVersion.txt',
            'rig-proj\Assets\Models\Head\a.fbx', 'rig-proj\ProjectSettings\ProjectVersion.txt', 'clone\.git\refs\heads\main', 'clone\.git\HEAD')
        foreach ($p in $keepers) { if (-not (Test-Path -LiteralPath (Join-Path $a1 $p))) { Write-Fixture (Join-Path $a1 $p) } }
        for ($i = 0; $i -lt 150; $i++) { Write-Fixture (Join-Path $a1 ('gallery\stills\s{0:D4}.png' -f $i)) }
        # One file per D4 rule, each inside a deleted class directory.
        $whitelist = [ordered]@{
            '*.md' = 'basered\artifacts\run\notes.md'
            'summary.*' = 'mutexport\summary.dat'
            'result*.txt|json' = 'scratch\out\result-big.json'
            'report*' = 'trees\report.html'
            'verdict*' = 'head13\verdict.html'
            'receipt*' = 'x-src\receipt.bin'
            'manifest*' = 'y-tree\manifest.yaml'
            'hashes*' = 'proj-a\hashes.dat'
            'placements*' = 'cctv-spawn-fixture\placements.dat'
            'timing*' = 'z-isolated\timing.dat'
            '*.sha256' = 'native-project\x.sha256'
            '*.csv' = 'native-sweep\projects\data.csv'
            'Player*.log' = 'baseline\abc1234\Player-prev.log'
            'LogOutput*.log' = 'cctv-squad-ping-fixture\LogOutput.log'
            'releases/**/*.zip' = 'scratch\releases\pkg.zip'
            'zips/**/*.zip' = 'trees\zips\pkg2.zip'
            '.mp4 <= 50 MB' = 'frames\clip.mp4'
            '.json <= 2 MB' = 'proj-a\small.json'
        }
        foreach ($p in $whitelist.Values) { Write-Fixture (Join-Path $a1 $p) }
        # result*.json is over 2 MB so only its own rule keeps it.
        New-SizedFile (Join-Path $a1 $whitelist['result*.txt|json']) 3MB
        # Deleted, never retained: over the size limits, or under an excluded segment.
        $notRetained = @('mutexport\big.json', 'mutexport\big.mp4', 'basered\src\excluded.md', 'unityproj\Library\Bee\report.json')
        New-SizedFile (Join-Path $a1 'mutexport\big.json') 3MB
        New-SizedFile (Join-Path $a1 'mutexport\big.mp4') 51MB
        Write-Fixture (Join-Path $a1 'basered\src\excluded.md')
        Write-Fixture (Join-Path $a1 'unityproj\Library\Bee\report.json')

        $report = Invoke-Script $clean @('-Root', $a1)
        Assert-True ($report.Code -eq 0) "Report mode exited $($report.Code): $($report.Text)"
        foreach ($p in $classPaths + @($whitelist.Values) + $notRetained) { Assert-True (Test-Path -LiteralPath (Join-Path $a1 $p)) "Report mode deleted $p." }
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $a1 '_retained'))) 'Report mode created _retained.'
        Assert-True ($report.Last -match '^Would free about [\d.,]+ GB; .+ now [\d.,]+ GB; C: free [\d.,]+ GB \(add -Apply\)$') "Report last line: $($report.Last)"
        Assert-True ($report.Text -like "*frames without video: $(Join-Path $a1 'gallery\stills') (150 png)*") "Report did not list the frames without video: $($report.Text)"
        Assert-True ($report.Text -like "*protected: $(Join-Path $a1 'locked-unity') - locked*") "Report did not list the locked project: $($report.Text)"

        $apply = Invoke-Script $clean @('-Root', $a1, '-Apply')
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        $left = @($classPaths | Where-Object { Test-Path -LiteralPath (Join-Path $a1 $_) })
        Assert-True ($left.Count -eq 0) "-Apply left class paths: $($left -join ', ')"
        $lost = @($keepers | Where-Object { -not (Test-Path -LiteralPath (Join-Path $a1 $_)) })
        Assert-True ($lost.Count -eq 0) "-Apply deleted survivors: $($lost -join ', ')"
        $stills = @(Get-ChildItem -LiteralPath (Join-Path $a1 'gallery\stills') -Filter '*.png').Count
        Assert-True ($stills -eq 150) "Frames without video lost files: $stills of 150 left."
        $missing = @($whitelist.Keys | Where-Object { -not (Test-Path -LiteralPath (Join-Path $a1 "_retained\$($whitelist[$_])")) } | ForEach-Object { "$_ ($($whitelist[$_]))" })
        Assert-True ($missing.Count -eq 0) "Whitelisted files missing from _retained: $($missing -join ', ')"
        $flooded = @($notRetained | Where-Object { Test-Path -LiteralPath (Join-Path $a1 "_retained\$_") })
        Assert-True ($flooded.Count -eq 0) "Files outside the whitelist reached _retained: $($flooded -join ', ')"
        Assert-True ($apply.Last -match '^Freed about [\d.,]+ GB; .+ now [\d.,]+ GB; C: free [\d.,]+ GB$') "-Apply last line: $($apply.Last)"
    }

    Invoke-Row 'A3 clean-artifacts -Root <export>\basered -Apply deletes the export whole, retains to its parent''s _retained and never replaces a retained file' {
        $a3 = Join-Path $fixture 'a3'
        $basered = Join-Path $a3 'basered'
        Write-Fixture (Join-Path $basered 'notes.md')
        Write-Fixture (Join-Path $basered 'artifacts\blacksite-native-combat\results.txt')
        Write-Fixture (Join-Path $basered 'src\Thing.cs')
        Write-Fixture (Join-Path $basered 'src\README.md')
        # Already retained by an earlier run: a differing summary.txt and an identical same.md.
        Write-Fixture (Join-Path $a3 '_retained\basered\summary.txt') 'earlier run'
        Write-Fixture (Join-Path $basered 'summary.txt') 'later run'
        Write-Fixture (Join-Path $a3 '_retained\basered\same.md') 'same content'
        Write-Fixture (Join-Path $basered 'same.md') 'same content'
        $apply = Invoke-Script $clean @('-Root', $basered, '-Apply')
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        Assert-True (-not (Test-Path -LiteralPath $basered)) 'basered survived -Root basered -Apply.'
        foreach ($p in @('notes.md', 'artifacts\blacksite-native-combat\results.txt')) {
            Assert-True (Test-Path -LiteralPath (Join-Path $a3 "_retained\basered\$p")) "basered\$p was not retained under $a3\_retained."
        }
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $a3 '_retained\basered\src'))) 'A file under src reached _retained.'
        $retainedDir = Join-Path $a3 '_retained\basered'
        Assert-True ((Get-Content -LiteralPath (Join-Path $retainedDir 'summary.txt') -Raw) -eq 'earlier run') 'An earlier retained summary.txt was replaced.'
        $copies = @(Get-ChildItem -LiteralPath $retainedDir -Filter 'summary~*.txt' | Where-Object { $_.Name -match '^summary~\d{8}-\d{6}(~\d+)?\.txt$' })
        Assert-True ($copies.Count -eq 1 -and (Get-Content -LiteralPath $copies[0].FullName -Raw) -eq 'later run') "The later summary.txt was not stored beside the earlier one: $(@(Get-ChildItem -LiteralPath $retainedDir -Name) -join ', ')"
        Assert-True (@(Get-ChildItem -LiteralPath $retainedDir -Filter 'same*.md').Count -eq 1) "An identical same.md was stored twice: $(@(Get-ChildItem -LiteralPath $retainedDir -Name) -join ', ')"
        Assert-True ($apply.Last -match '^Freed about [\d.,]+ GB; .+ now 0\.0 GB; C: free [\d.,]+ GB$') "-Apply last line: $($apply.Last)"
    }

    Invoke-Row 'R1 clean-artifacts reports loose PNGs over 2 MB, mp4s over 50 MB and old deploy\*backup* folders without ever deleting or moving them, in report mode and with -Apply' {
        $r1 = Join-Path $fixture 'r1'
        # Counted: a lone 3 MB PNG, a 51 MB mp4, deploy\x-backup-1 whose newest file is 20 days old.
        New-SizedFile (Join-Path $r1 'shots\single.png') 3MB
        New-SizedFile (Join-Path $r1 'vid\long.mp4') 51MB
        Write-Fixture (Join-Path $r1 'deploy\x-backup-1\a.dll')
        $old = (Get-Date).AddDays(-20)
        [IO.File]::SetLastWriteTime((Join-Path $r1 'deploy\x-backup-1\a.dll'), $old)
        [IO.Directory]::SetLastWriteTime((Join-Path $r1 'deploy\x-backup-1'), $old)
        # Not counted: a 3 MB PNG among 100 other PNGs, a 3 MB PNG inside a deleted class (basered),
        # and a deploy backup folder written now.
        for ($i = 0; $i -lt 100; $i++) { Write-Fixture (Join-Path $r1 ('many\p{0:D3}.png' -f $i)) }
        New-SizedFile (Join-Path $r1 'many\big.png') 3MB
        New-SizedFile (Join-Path $r1 'basered\huge.png') 3MB
        Write-Fixture (Join-Path $r1 'deploy\y-backup-2\a.dll')
        $counted = @('shots\single.png', 'vid\long.mp4', 'deploy\x-backup-1\a.dll', 'many\big.png', 'deploy\y-backup-2\a.dll')

        foreach ($mode in @('report', 'apply')) {
            $r = if ($mode -eq 'apply') { Invoke-Script $clean @('-Root', $r1, '-Apply') } else { Invoke-Script $clean @('-Root', $r1) }
            Assert-True ($r.Code -eq 0) "$mode mode exited $($r.Code): $($r.Text)"
            Assert-True ($r.Text -match '(?m)^  loose png +[\d.,]+ GB  1 file\(s\)  report only') "$mode mode loose png line: $($r.Text)"
            Assert-True ($r.Text -match '(?m)^  loose mp4 +[\d.,]+ GB  1 file\(s\)  report only') "$mode mode loose mp4 line: $($r.Text)"
            Assert-True ($r.Text -match '(?m)^  deploy backup +[\d.,]+ GB  1 folder\(s\)  report only') "$mode mode deploy backup line: $($r.Text)"
            $gone = @($counted | Where-Object { -not (Test-Path -LiteralPath (Join-Path $r1 $_)) })
            Assert-True ($gone.Count -eq 0) "$mode mode removed loose candidates: $($gone -join ', ')"
            $expectedLast = if ($mode -eq 'apply') { '^Freed about [\d.,]+ GB; .+ now [\d.,]+ GB; C: free [\d.,]+ GB$' } else { '^Would free about [\d.,]+ GB; .+ now [\d.,]+ GB; C: free [\d.,]+ GB \(add -Apply\)$' }
            Assert-True ($r.Last -match $expectedLast) "$mode mode last line: $($r.Last)"
            if ($mode -eq 'report') { Assert-True (Test-Path -LiteralPath (Join-Path $r1 'basered\huge.png')) 'Report mode deleted basered.' }
            else { Assert-True (-not (Test-Path -LiteralPath (Join-Path $r1 'basered'))) '-Apply left the basered class directory.' }
            Assert-True (-not (Test-Path -LiteralPath (Join-Path $r1 '_retained\vid\long.mp4'))) "$mode mode retained a candidate."
        }
    }

    Invoke-Row 'L1 clean-artifacts never classifies or deletes inside an evidence logs directory, from its parent or as the root, while a Unity project''s Logs cache is still deleted' {
        $l1 = Join-Path $fixture 'l1'
        $kept = @('logs\basered\head\unity.log', 'logs\mutexport\m1\unity.log', 'logs\a.tar')
        foreach ($p in $kept) { Write-Fixture (Join-Path $l1 $p) }
        Write-Fixture (Join-Path $l1 'proj\Assets\a.txt')
        Write-Fixture (Join-Path $l1 'proj\ProjectSettings\ProjectVersion.txt')
        Write-Fixture (Join-Path $l1 'proj\Logs\Editor.log')
        $apply = Invoke-Script $clean @('-Root', $l1, '-Apply')
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $l1 'proj\Logs'))) 'A Unity project''s Logs cache survived -Apply.'
        foreach ($root in @($l1, (Join-Path $l1 'logs\basered'), (Join-Path $l1 'logs'))) {
            if ($root -ne $l1) {
                $r = Invoke-Script $clean @('-Root', $root, '-Apply')
                Assert-True ($r.Code -eq 0) "-Root $root -Apply exited $($r.Code): $($r.Text)"
            }
            $lost = @($kept | Where-Object { -not (Test-Path -LiteralPath (Join-Path $l1 $_)) })
            Assert-True ($lost.Count -eq 0) "-Root $root -Apply deleted kept logs: $($lost -join ', ')"
        }
    }

    Invoke-Row 'S1 clean-artifacts -Root <project>\Library -Apply leaves Library alone when the project above holds a .lock' {
        $proj = Join-Path $fixture 's1\proj'
        Write-Fixture (Join-Path $proj 'Assets\a.txt')
        Write-Fixture (Join-Path $proj 'ProjectSettings\ProjectVersion.txt')
        Write-Fixture (Join-Path $proj 'Library\cache.bin')
        Write-Fixture (Join-Path $proj '.lock') 'pid=1'
        $apply = Invoke-Script $clean @('-Root', (Join-Path $proj 'Library'), '-Apply')
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        Assert-True (Test-Path -LiteralPath (Join-Path $proj 'Library\cache.bin')) 'Library under a locked project was deleted.'
        Assert-True ($apply.Text -like "*protected: $(Join-Path $proj 'Library') - locked ($(Join-Path $proj '.lock'))*") "The ancestor lock was not reported: $($apply.Text)"
    }

    Invoke-Row 'S3 a .lock nested anywhere inside a non-Unity class directory protects it from clean-artifacts -Apply and its folder from sweep-orphan-artifacts -Apply' {
        $s3 = Join-Path $fixture 's3'
        Write-Fixture (Join-Path $s3 'baseline\abc12345\run\.lock') 'pid=1'
        Write-Fixture (Join-Path $s3 'baseline\abc12345\fill.bin')
        Write-Fixture (Join-Path $s3 'mutexport\fill.bin')
        $apply = Invoke-Script $clean @('-Root', $s3, '-Apply')
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        Assert-True (Test-Path -LiteralPath (Join-Path $s3 'baseline\abc12345\fill.bin')) 'A class directory with a nested .lock was deleted.'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $s3 'mutexport'))) 'An unlocked class directory beside it survived.'
        Assert-True ($apply.Text -like "*protected: $(Join-Path $s3 'baseline\abc12345') - locked ($(Join-Path $s3 'baseline\abc12345\run\.lock'))*") "The nested lock was not reported: $($apply.Text)"

        $art = Join-Path $s3 'artifacts'
        $orcaJson = Join-Path $s3 'orca.json'
        Write-Fixture $orcaJson '{"result":{"worktrees":[]}}'
        $orphan = Join-Path $art 'Y4NGZCompany\locked-orphan'
        Write-Fixture (Join-Path $orphan 'baseline\abc12345\run\.lock') 'pid=1'
        Write-Fixture (Join-Path $orphan 'notes.md')
        Set-Cold $art
        $sweepRun = Invoke-Script $sweep @('-Apply', '-ArtifactsRoot', $art, '-WorkspacesRoot', (Join-Path $s3 'workspaces'), '-OrcaWorktreeJson', $orcaJson, '-NoGitWorktrees')
        Assert-True ($sweepRun.Code -eq 0) "Sweep -Apply exited $($sweepRun.Code): $($sweepRun.Text)"
        Assert-True ((Test-Path -LiteralPath (Join-Path $orphan 'baseline\abc12345\run\.lock')) -and (Test-Path -LiteralPath (Join-Path $orphan 'notes.md'))) 'The sweep deleted an orphan holding a nested .lock.'
        Assert-True ($sweepRun.Text -like "*SKIP*locked ($(Join-Path $orphan 'baseline\abc12345\run\.lock'))*") "The sweep did not report the nested lock: $($sweepRun.Text)"
    }
    Invoke-Row 'C1 a coordinator''s folder (Orca childWorktreeIds, or named as a parentWorktreeId) gets the 15 GB BLOCKER limit and the sweep -Json marks it; other folders, and every folder when the Orca list is unreadable, get 5 GB' {
        $c1 = Join-Path $fixture 'c1'
        $art = Join-Path $c1 'artifacts'
        $repoArt = Join-Path $art 'Y4NGZCompany'
        $wsRepo = (Join-Path $c1 'workspaces\Y4NGZCompany').Replace('\', '/')
        $orcaJson = Join-Path $c1 'orca.json'
        $orca = @{ result = @{ worktrees = @(
                    @{ id = 'r::coord'; path = "$wsRepo/coord-wt"; displayName = 'coord-wt'; childWorktreeIds = @('r::other'); parentWorktreeId = $null }
                    @{ id = 'r::parent'; path = "$wsRepo/parent-wt"; displayName = 'parent-wt'; childWorktreeIds = @(); parentWorktreeId = $null }
                    @{ id = 'r::child'; path = "$wsRepo/child-wt"; displayName = 'child-wt'; childWorktreeIds = @(); parentWorktreeId = 'r::parent' }
                ) } }
        Write-Fixture $orcaJson ($orca | ConvertTo-Json -Depth 6)
        New-SizedFile (Join-Path $repoArt 'coord-wt\data.bin') 2000
        New-SizedFile (Join-Path $repoArt 'parent-wt\data.bin') 4000
        New-SizedFile (Join-Path $repoArt 'child-wt\data.bin') 2000
        $previousRoot = $env:Y4NGZ_ARTIFACTS_ROOT
        $previousLimit = $env:Y4NGZ_FOLDER_LIMIT_BYTES
        # Tiny limits: 1000 bytes, coordinator 3000 bytes. Report mode only.
        $env:Y4NGZ_ARTIFACTS_ROOT = $art
        $env:Y4NGZ_FOLDER_LIMIT_BYTES = '1000'
        try {
            $blocker = {
                param([string]$Leaf, [string]$Json)
                $r = Invoke-Script $clean @('-Root', (Join-Path $repoArt $Leaf), '-OrcaWorktreeJson', $Json)
                Assert-True ($r.Code -eq 0) "Report on $Leaf exited $($r.Code): $($r.Text)"
                @($r.Lines | Where-Object { $_ -like 'BLOCKER:*' })
            }
            $b = @(& $blocker 'coord-wt' $orcaJson)
            Assert-True ($b.Count -eq 0) "A coordinator under its limit was blocked: $($b -join ' | ')"
            $b = @(& $blocker 'parent-wt' $orcaJson)
            Assert-True ($b.Count -eq 1 -and $b[0] -like "BLOCKER: $(Join-Path $repoArt 'parent-wt') is * GB after cleanup (limit * GB, coordinator folder)") "A coordinator over its limit was not blocked with the coordinator limit: $($b -join ' | ')"
            $b = @(& $blocker 'child-wt' $orcaJson)
            Assert-True ($b.Count -eq 1 -and $b[0] -like "BLOCKER: $(Join-Path $repoArt 'child-wt') is * GB after cleanup (limit * GB)") "A non-coordinator over 5 GB was not blocked with the plain limit: $($b -join ' | ')"
            $b = @(& $blocker 'coord-wt' (Join-Path $c1 'missing.json'))
            Assert-True ($b.Count -eq 1 -and $b[0] -like '*(limit * GB; Orca list unavailable, so coordinator folders are not detected)') "An unreadable Orca list did not fall back to 5 GB: $($b -join ' | ')"
        }
        finally { $env:Y4NGZ_ARTIFACTS_ROOT = $previousRoot; $env:Y4NGZ_FOLDER_LIMIT_BYTES = $previousLimit }
        $j = Invoke-Script $sweep @('-Json', '-ArtifactsRoot', $art, '-WorkspacesRoot', (Join-Path $c1 'workspaces'), '-OrcaWorktreeJson', $orcaJson, '-NoGitWorktrees')
        $doc = ($j.Lines -join "`n") | ConvertFrom-Json
        $flags = @{}
        foreach ($f in @($doc.folders)) { $flags[$f.name] = $f.coordinator }
        Assert-True ($flags['coord-wt'] -eq $true -and $flags['parent-wt'] -eq $true -and $flags['child-wt'] -eq $false) "Sweep -Json coordinator flags wrong: $($j.Text)"
    }


    Invoke-Row 'S2 clean-artifacts refuses a root that is, or lies under, a junction and leaves the target alone' {
        $s2 = Join-Path $fixture 's2'
        $target = Join-Path $s2 'target'
        $link = Join-Path $s2 'link'
        Write-Fixture (Join-Path $target 'basered\notes.md')
        Write-Fixture (Join-Path $target 'basered\fill.bin')
        $ErrorActionPreference = 'Continue'
        & cmd /c "mklink /J ""$link"" ""$target"" >nul 2>&1"
        $ErrorActionPreference = 'Stop'
        if (-not (Test-Path -LiteralPath $link)) { return 'SKIP: mklink /J is unavailable' }
        try {
            foreach ($root in @($link, (Join-Path $link 'basered'))) {
                $r = Invoke-Script $clean @('-Root', $root, '-Apply')
                Assert-True ($r.Code -eq 1 -and $r.Text -like '*Refused:*junction*') "Junction root $root was not refused: $($r.Code) $($r.Text)"
            }
            foreach ($p in @('basered\notes.md', 'basered\fill.bin')) { Assert-True (Test-Path -LiteralPath (Join-Path $target $p)) "The junction target lost $p." }
        }
        finally {
            # Directory.Delete without recursion removes only the junction.
            if (Test-Path -LiteralPath $link) { [IO.Directory]::Delete($link) }
        }
    }

    Invoke-Row 'A5 clean-artifacts -Apply refuses a root outside a Y4NGZ* repo folder and a root in a warm orphan folder' {
        $a5 = Join-Path $fixture 'a5'
        $previousRoot = $env:Y4NGZ_ARTIFACTS_ROOT
        # The cleaner reads its artifacts tree from artifacts-root.ps1, which honours this override.
        $env:Y4NGZ_ARTIFACTS_ROOT = $a5
        try {
            Write-Fixture (Join-Path $a5 'releases\pkg\basered\a.bin')
            $r = Invoke-Script $clean @('-Root', (Join-Path $a5 'releases\pkg'), '-Apply')
            Assert-True ($r.Code -eq 1 -and $r.Text -like '*Refused:*not under a <Repo> folder*') "A root outside a repo folder was not refused: $($r.Code) $($r.Text)"
            $warmFolder = Join-Path $a5 ('Y4NGZCompany\retention-warm-' + [guid]::NewGuid().ToString('N'))
            Write-Fixture (Join-Path $warmFolder 'basered\a.bin')
            $r = Invoke-Script $clean @('-Root', (Join-Path $warmFolder 'basered'), '-Apply')
            Assert-True ($r.Code -eq 1 -and $r.Text -like '*Refused:*warm orphan folder*-IncludeLive*') "A root in a warm orphan folder was not refused: $($r.Code) $($r.Text)"
            foreach ($p in @((Join-Path $a5 'releases\pkg\basered\a.bin'), (Join-Path $warmFolder 'basered\a.bin'))) { Assert-True (Test-Path -LiteralPath $p) "A refused run deleted $p." }
        }
        finally { $env:Y4NGZ_ARTIFACTS_ROOT = $previousRoot }
    }

    Invoke-Row 'A4 clean-artifacts -Apply refuses a root outside the artifacts tree and another live worktree''s folder' {
        $outside = Join-Path (Split-Path -Parent $artifactsRoot) ('retention-outside-' + [guid]::NewGuid().ToString('N'))
        $r = Invoke-Script $clean @('-Root', $outside, '-Apply')
        Assert-True ($r.Code -eq 1 -and $r.Text -like '*Refused:*outside the artifacts tree*') "Outside root was not refused: $($r.Code) $($r.Text)"
        # The canonical checkout's folder is always live (git worktree list); the subfolder does not exist.
        $liveSub = Join-Path $artifactsRoot ("$(Split-Path -Leaf (Split-Path -Parent $own))\$(Split-Path -Leaf (Split-Path -Parent $own))\retention-refusal-" + [guid]::NewGuid().ToString('N'))
        $r = Invoke-Script $clean @('-Root', $liveSub, '-Apply')
        Assert-True ($r.Code -eq 1 -and $r.Text -like '*Refused:*live worktree*-IncludeLive*') "Live folder was not refused: $($r.Code) $($r.Text)"
    }

    Invoke-Row 'A2 sweep-orphan-artifacts classifies own, live (workspaces dir and Orca displayName), warm and cold orphans and _ folders, reports the live set, and -Apply deletes only cold orphans, retaining whitelisted files outside class directories and source-root copies and never replacing retained files' {
        $a2 = Join-Path $fixture 'a2'
        $art = Join-Path $a2 'artifacts'
        $ws = Join-Path $a2 'workspaces'
        $orcaJson = Join-Path $a2 'orca.json'
        $repo = Split-Path -Leaf (Split-Path -Parent $own)
        $ownLeaf = Split-Path -Leaf $own
        [IO.Directory]::CreateDirectory((Join-Path $ws "$repo\live-wt")) | Out-Null
        $orca = @{ result = @{ worktrees = @(@{
                        path = (Join-Path $ws "$repo\orca-leaf").Replace('\', '/')
                        displayName = 'Orca Display'
                        repoId = '00000000-0000-0000-0000-000000000001'
                        projectId = "github:y4ngz313/$($repo.ToLowerInvariant())"
                    }) } }
        Write-Fixture $orcaJson ($orca | ConvertTo-Json -Depth 5)
        $repoArt = Join-Path $art $repo
        Write-Fixture (Join-Path $repoArt 'live-wt\keep.txt')
        Write-Fixture (Join-Path $repoArt 'Orca Display\keep.txt')
        Write-Fixture (Join-Path $repoArt "$ownLeaf\keep.txt")
        # Whitelisted files outside a class directory are retained whatever the
        # directory names above them; inside one, and below a source root (a
        # repo export or a Unity project), the excluded-segment rule applies.
        Write-Fixture (Join-Path $repoArt 'cold-orphan\notes.md') 'this run'
        New-SizedFile (Join-Path $repoArt 'cold-orphan\big.bin') 3MB
        $orphanRetained = @('logs\x\results.txt', 'release\summary.txt', 'docs\notes.md', 'export-abc\artifacts\run\results.txt')
        $orphanDropped = @('basered\src\a.json', 'proj-a\Library\b.json', 'export-abc\src\a.json', 'export-abc\docs\x.md', 'export-abc\Y4NGZCompany.slnx',
            'rig\Assets\InteriorTiles\t.json', 'rig\ProjectSettings\ProjectVersion.txt')
        foreach ($p in $orphanRetained + $orphanDropped) { Write-Fixture (Join-Path $repoArt "cold-orphan\$p") }
        Write-Fixture (Join-Path $repoArt 'release\summary.txt')
        Write-Fixture (Join-Path $repoArt '_fixtures\native\x.bin')
        Write-Fixture (Join-Path $art "_retained\$repo\old\notes.md")
        Write-Fixture (Join-Path $art "_retained\$repo\cold-orphan\notes.md") 'earlier run'
        Set-Cold $art
        Write-Fixture (Join-Path $repoArt 'warm-orphan\fresh.txt')
        $seams = @('-ArtifactsRoot', $art, '-WorkspacesRoot', $ws, '-OrcaWorktreeJson', $orcaJson, '-NoGitWorktrees')
        $both = Invoke-Script $sweep (@('-Json', '-Apply') + $seams)
        Assert-True ($both.Code -eq 1 -and $both.Text -like '*Refused:*-Json*') "-Json -Apply was not refused: $($both.Code) $($both.Text)"
        Assert-True (Test-Path -LiteralPath (Join-Path $repoArt 'cold-orphan\big.bin')) '-Json -Apply deleted the cold orphan.'

        $j = Invoke-Script $sweep (@('-Json') + $seams)
        Assert-True ($j.Code -eq 0) "-Json exited $($j.Code): $($j.Text)"
        $doc = ($j.Lines -join "`n") | ConvertFrom-Json
        Assert-True ($doc.artifactsRoot -eq $art -and $doc.warmHours -eq 6 -and $doc.freeBytes -gt 0) "JSON header wrong: $($j.Text)"
        Assert-True ($doc.liveSetComplete -eq $true -and @($doc.liveSetReasons).Count -eq 0) "JSON live set wrong: $($j.Text)"
        $broken = Invoke-Script $sweep @('-Json', '-ArtifactsRoot', $art, '-WorkspacesRoot', $ws, '-OrcaWorktreeJson', (Join-Path $a2 'missing.json'), '-NoGitWorktrees')
        $brokenDoc = ($broken.Lines -join "`n") | ConvertFrom-Json
        Assert-True ($broken.Code -eq 0 -and $brokenDoc.liveSetComplete -eq $false -and @($brokenDoc.liveSetReasons).Count -eq 1 -and @($brokenDoc.liveSetReasons)[0] -like 'Orca worktree list unavailable*') "An unreadable Orca list was not reported in -Json: $($broken.Text)"
        $refused = Invoke-Script $sweep @('-Apply', '-ArtifactsRoot', $art, '-WorkspacesRoot', $ws, '-OrcaWorktreeJson', (Join-Path $a2 'missing.json'), '-NoGitWorktrees')
        Assert-True ($refused.Code -eq 1 -and $refused.Text -like '*Refused: live worktree set incomplete*') "-Apply with an unreadable Orca list was not refused: $($refused.Code) $($refused.Text)"
        $states = @{}
        foreach ($f in @($doc.folders)) { $states[$f.name] = "$($f.state)/$($f.warm)" }
        $expected = [ordered]@{ 'live-wt' = 'live/False'; 'Orca Display' = 'live/False'; $ownLeaf = 'own/False'; 'warm-orphan' = 'orphan/True'; 'cold-orphan' = 'orphan/False'; 'release' = 'orphan/False'; '_fixtures' = 'protected/False' }
        Assert-True ($states.Count -eq $expected.Count) "JSON lists $($states.Count) folders, expected $($expected.Count): $($states.Keys -join ', ')"
        foreach ($k in $expected.Keys) { Assert-True ($states[$k] -eq $expected[$k]) "Folder $k is $($states[$k]), expected $($expected[$k])." }
        $coldRow = @($doc.folders | Where-Object name -eq 'cold-orphan')[0]
        Assert-True ($coldRow.files -eq 13 -and $coldRow.bytes -gt 3MB -and $coldRow.repo -eq $repo -and $coldRow.newest) "cold-orphan row wrong: $($coldRow | ConvertTo-Json -Compress)"

        $report = Invoke-Script $sweep $seams
        Assert-True ($report.Code -eq 0 -and $report.Last -match '^Orphans: 3 folders, [\d.,]+ GB \(cold 2, [\d.,]+ GB; warm 1\); C: free [\d.,]+ GB$') "Report last line: $($report.Last)"
        Assert-True (Test-Path -LiteralPath (Join-Path $repoArt 'cold-orphan\big.bin')) 'Report mode deleted the cold orphan.'

        $apply = Invoke-Script $sweep (@('-Apply') + $seams)
        Assert-True ($apply.Code -eq 0) "-Apply exited $($apply.Code): $($apply.Text)"
        Assert-True ($apply.Last -match '^Freed about [\d.,]+ GB; retained 6 files; C: free [\d.,]+ GB$') "-Apply last line: $($apply.Last)"
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $repoArt 'cold-orphan'))) 'The cold orphan survived -Apply.'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $repoArt 'release'))) 'The cold orphan named release survived -Apply.'
        $retainedDir = Join-Path $art "_retained\$repo\cold-orphan"
        Assert-True ((Get-Content -LiteralPath (Join-Path $retainedDir 'notes.md') -Raw) -eq 'earlier run') 'An earlier retained notes.md was replaced.'
        $copies = @(Get-ChildItem -LiteralPath $retainedDir -Filter 'notes~*.md')
        Assert-True ($copies.Count -eq 1 -and (Get-Content -LiteralPath $copies[0].FullName -Raw) -eq 'this run') "The cold orphan's notes.md was not stored beside the earlier one: $(@(Get-ChildItem -LiteralPath $retainedDir -Name) -join ', ')"
        $missing = @($orphanRetained | Where-Object { -not (Test-Path -LiteralPath (Join-Path $retainedDir $_)) })
        Assert-True ($missing.Count -eq 0) "Whitelisted files outside class directories were not retained: $($missing -join ', ')"
        $flooded = @($orphanDropped + @('big.bin') | Where-Object { Test-Path -LiteralPath (Join-Path $retainedDir $_) })
        Assert-True ($flooded.Count -eq 0) "Files under an excluded segment of a class directory or a source root, or off the whitelist, were retained: $($flooded -join ', ')"
        Assert-True (Test-Path -LiteralPath (Join-Path $art "_retained\$repo\release\summary.txt")) 'The orphan folder named release kept nothing.'
        foreach ($p in @('live-wt\keep.txt', 'Orca Display\keep.txt', "$ownLeaf\keep.txt", 'warm-orphan\fresh.txt', '_fixtures\native\x.bin')) {
            Assert-True (Test-Path -LiteralPath (Join-Path $repoArt $p)) "-Apply deleted $p."
        }
        Assert-True (Test-Path -LiteralPath (Join-Path $art "_retained\$repo\old\notes.md")) '-Apply touched existing _retained evidence.'
    }

    Invoke-Row 'F1 Enter-FixtureLock -TimeoutMinutes 0 refuses a held lock at once with the plain in-use message' {
        $f1 = Join-Path $fixture 'f1'
        $holder = Start-LockHolder $f1 60
        try {
            $r = Invoke-EnterLock $f1 0
            Assert-True ($null -ne $r.Error) "A held lock was taken: $($r.Text)"
            Assert-True ($r.Error -like "fixture $f1 is in use by PID $($holder.Id) (*) since *; wait or pass -ProjectDirectory <private copy>") "Refusal message: $($r.Error)"
            Assert-True ($r.Error -notlike '*after waiting*') "-TimeoutMinutes 0 reported a wait: $($r.Error)"
            Assert-True ($r.Seconds -lt 5) "-TimeoutMinutes 0 took $($r.Seconds) s."
            Assert-True ($r.Lines.Count -eq 0) "-TimeoutMinutes 0 printed: $($r.Text)"
        }
        finally { Exit-FixtureLock -Path $f1; Stop-LockHolder $holder }
    }

    Invoke-Row 'F2 Enter-FixtureLock waits, one line per poll, until the holder releases, then holds the lock until Exit-FixtureLock' {
        $f2 = Join-Path $fixture 'f2'
        $lock = Join-Path $f2 '.lock'
        $holder = Start-LockHolder $f2 5
        try {
            $r = Invoke-EnterLock $f2 (20 / 60) 1
            Assert-True ($null -eq $r.Error) "The lock was not taken after the holder released it: $($r.Error)"
            $waits = @($r.Lines | Where-Object { $_ -like 'waiting for fixture *' })
            Assert-True ($waits.Count -ge 1 -and $waits.Count -eq $r.Lines.Count) "Expected only waiting lines: $($r.Text)"
            Assert-True ($waits[0] -like "waiting for fixture ${f2}: held by PID $($holder.Id) (*) since *; * min left") "Waiting line: $($waits[0])"
            $record = Get-FixtureLockRecord $lock
            Assert-True ("$($record.pid)" -eq "$PID") "The lock record names PID $($record.pid), not $PID."
            Assert-True ($global:Y4NGZFixtureLocks.ContainsKey($lock.ToLowerInvariant())) 'Y4NGZFixtureLocks does not hold the lock.'
            Exit-FixtureLock -Path $f2
            Assert-True (-not (Test-Path -LiteralPath $lock)) 'The .lock file survived Exit-FixtureLock.'
        }
        finally { Exit-FixtureLock -Path $f2; Stop-LockHolder $holder }
    }

    Invoke-Row 'F3 Enter-FixtureLock gives up after -TimeoutMinutes on a lock that is never released and says how long it waited' {
        $f3 = Join-Path $fixture 'f3'
        $holder = Start-LockHolder $f3 120
        try {
            $r = Invoke-EnterLock $f3 (10 / 60) 1
            Assert-True ($null -ne $r.Error) "A held lock was taken: $($r.Text)"
            Assert-True ($r.Error -like "fixture $f3 is in use by PID $($holder.Id) (*) since *; wait or pass -ProjectDirectory <private copy> (gave up after waiting $('{0:0.##}' -f (10 / 60)) min)") "Timeout message: $($r.Error)"
            Assert-True ($r.Seconds -ge 9 -and $r.Seconds -lt 20) "The wait took $($r.Seconds) s, expected about 10."
            Assert-True (@($r.Lines | Where-Object { $_ -like 'waiting for fixture *' }).Count -ge 5) "Too few waiting lines: $($r.Text)"
        }
        finally { Exit-FixtureLock -Path $f3; Stop-LockHolder $holder }
    }

    Invoke-Row 'F4 Enter-FixtureLock removes an unheld .lock whose recorded pid is not running and takes the lock' {
        $f4 = Join-Path $fixture 'f4'
        $lock = Join-Path $f4 '.lock'
        $deadPid = Get-DeadPid
        Write-Fixture $lock (ConvertTo-Json -Compress -InputObject ([ordered]@{ pid = $deadPid; started = '2026-01-01T00:00:00.0000000Z'; checkout = 'crashed checkout' }))
        try {
            $r = Invoke-EnterLock $f4 0
            Assert-True ($null -eq $r.Error) "A stale lock was refused: $($r.Error)"
            Assert-True ($r.Text -eq "removed stale fixture lock ${lock}: PID $deadPid (crashed checkout) since 2026-01-01T00:00:00.0000000Z is not running") "Stale line: $($r.Text)"
            $record = Get-FixtureLockRecord $lock
            Assert-True ("$($record.pid)" -eq "$PID") "The lock record names PID $($record.pid), not $PID."
        }
        finally { Exit-FixtureLock -Path $f4 }
        Assert-True (-not (Test-Path -LiteralPath $lock)) 'The .lock file survived Exit-FixtureLock.'
    }

    Invoke-Row 'F5 a held .lock cannot be deleted by name' {
        $f5 = Join-Path $fixture 'f5'
        $lock = Join-Path $f5 '.lock'
        $holder = Start-LockHolder $f5 60
        try {
            $deleted = $true
            try { [IO.File]::Delete($lock) } catch { $deleted = $false }
            Assert-True (-not $deleted) 'Deleting a held .lock by name succeeded.'
            Assert-True (Test-Path -LiteralPath $lock) 'The held .lock is gone.'
            Assert-True (-not $holder.HasExited) 'The holder exited.'
        }
        finally { Stop-LockHolder $holder }
    }

    Invoke-Row 'F6 a held .lock whose record names a dead pid is not stale: -TimeoutMinutes 0 refuses it and leaves it' {
        $f6 = Join-Path $fixture 'f6'
        $lock = Join-Path $f6 '.lock'
        $deadPid = Get-DeadPid
        $holder = Start-LockHolder $f6 60 $deadPid
        try {
            $r = Invoke-EnterLock $f6 0
            Assert-True ($null -ne $r.Error) "A held lock was taken: $($r.Text)"
            Assert-True ($r.Error -like "*is in use by PID $deadPid (retention-check holder)*") "Refusal message: $($r.Error)"
            Assert-True ($r.Text -notlike '*removed stale*') "A held lock was reported stale: $($r.Text)"
            Assert-True (Test-Path -LiteralPath $lock) 'The held .lock is gone.'
            Assert-True (-not $holder.HasExited) 'The holder exited.'
        }
        finally { Exit-FixtureLock -Path $f6; Stop-LockHolder $holder }
    }

    Invoke-Row 'F7 Enter-FixtureLock throws at once, without waiting, when .lock cannot be opened for a reason other than a held lock' {
        $f7 = Join-Path $fixture 'f7'
        [IO.Directory]::CreateDirectory((Join-Path $f7 '.lock')) | Out-Null
        try {
            $r = Invoke-EnterLock $f7 (20 / 60) 1
            Assert-True ($null -ne $r.Error) "A .lock directory was taken as a lock: $($r.Text)"
            Assert-True ($r.Error -notlike '*in use by PID*') "A .lock directory was reported as a held lock: $($r.Error)"
            Assert-True ($r.Text -notlike '*waiting for fixture*') "A .lock directory was waited for: $($r.Text)"
            Assert-True ($r.Seconds -lt 5) "The refusal took $($r.Seconds) s."
        }
        finally { Exit-FixtureLock -Path $f7 }
    }

    Invoke-Row 'F8 a second Enter-FixtureLock on a lock this process holds throws at once' {
        $f8 = Join-Path $fixture 'f8'
        try {
            $first = Invoke-EnterLock $f8 0
            Assert-True ($null -eq $first.Error) "The first Enter-FixtureLock failed: $($first.Error)"
            $r = Invoke-EnterLock $f8 (20 / 60) 1
            Assert-True ($r.Error -like "fixture $f8 is already held by this process (PID $PID); call Exit-FixtureLock first") "Second Enter-FixtureLock: $($r.Error) $($r.Text)"
            Assert-True ($r.Text -notlike '*waiting for fixture*') "The second Enter-FixtureLock waited: $($r.Text)"
            Assert-True ($r.Seconds -lt 5) "The second Enter-FixtureLock took $($r.Seconds) s."
        }
        finally { Exit-FixtureLock -Path $f8 }
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $f8 '.lock'))) 'The .lock file survived Exit-FixtureLock.'
    }

    Invoke-Row 'F9 Enter-FixtureLock throws at once, without waiting, when the fixture path cannot be created' {
        $f9 = Join-Path $fixture 'f9-file'
        Write-Fixture $f9
        $r = Invoke-EnterLock $f9 (20 / 60) 1
        Assert-True ($r.Error -like "fixture $f9 cannot be created: *") "A fixture path that is a file: $($r.Error) $($r.Text)"
        Assert-True ($r.Text -notlike '*waiting for fixture*') "A fixture path that is a file was waited for: $($r.Text)"
        Assert-True ($r.Seconds -lt 5) "The refusal took $($r.Seconds) s."
    }
}
finally {
    if (Test-Path -LiteralPath $fixture) {
        & cmd /c "rd /s /q ""$fixture"" >nul 2>&1"
        if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue }
    }
    foreach ($gone in $deadProcesses) { $gone.Dispose() }
}

if ($failures.Count -gt 0) {
    Write-Output "ArtifactRetentionChecks: $($failures.Count) row(s) failed, $passed passed."
    exit 1
}
Write-Output "ArtifactRetentionChecks: $passed row(s) passed."
exit 0
