[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# release/check-release-state.ps1 against synthetic repository trees and recorded
# Thunderstore responses, so the suite never depends on this repo's current versions or
# on the network. Each case asserts the exit code and the output that explains it.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$checker = Join-Path $repoRoot 'release/check-release-state.ps1'
$fixtures = Join-Path $PSScriptRoot 'fixtures'
$tableHeader = '(?m)^Package\s+\| Local\s+\| Live\s+\| Above live \| Pins\s+\| Result\r?$'

$cases = @(
    @{
        Name = '(a) two changelog sections above live fail'
        Tree = 'train'; Live = 'live-stale.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZCore: 2 changelog sections above live 1.0.0 in release/changelogs/Y4NGZCore.md (at most one candidate): '## 1.1.0', '## 1.0.1 - 2026-09-08'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(b) local behind live fails'
        Tree = 'clean'; Live = 'live-behind.json'; ExitCode = 1
        Contains = @('FAIL Contracted: local 1.0.1 is behind live 1.1.0', 'RESULT: FAIL')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(c) pin to an unpublished dependency outside this repo fails'
        Tree = 'clean'; Live = 'live-unpublished-dependency.json'; ExitCode = 1
        Contains = @("FAIL Contracted: pin Y4NGZ313-Y4NGZInteractions-1.0.3 is above Y4NGZInteractions's live version (unpublished)", 'RESULT: FAIL')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(d) pin to a same-repo candidate in the same train warns'
        Tree = 'train'; Live = 'live-train.json'; ExitCode = 0
        Contains = @("WARN Contracted: pin Y4NGZ313-Y4NGZCore-1.1.0 is above Y4NGZCore's live version (live 1.0.1); allowed because it is this repo's Y4NGZCore candidate in the same release train", 'RESULT: OK - 2 package(s), 1 warning(s)')
        Excludes = @('FAIL ')
    },
    @{
        Name = '(e) an API failure is live data unavailable, never OK'
        Tree = 'clean'; Live = 'live-api-error.json'; ExitCode = 2
        Contains = @('LIVE Y4NGZCore: API failure: The remote server returned an error: (503) Server Unavailable.', 'LIVE DATA UNAVAILABLE - result is not OK')
        Excludes = @('RESULT: OK', 'RESULT: FAIL')
    },
    @{
        Name = '(f) clean tree passes: local == live, local above live, and unpublished ShipSystems read from its manifest'
        Tree = 'clean'; Live = 'live-clean.json'; ExitCode = 0
        Matches = @(
            '(?m)^Contracted\s+\| 1\.0\.1\s+\| 1\.0\.0\s+\| 1\s+\|.*\| PASS\s*$',
            '(?m)^Y4NGZShipSystems \(ShipSystems\)\s+\| 1\.0\.0\s+\| unpublished\s+\| 1\s+\| Y4NGZCore-1\.1\.0\s+\| PASS\s*$',
            '(?m)^Y4NGZCore\s+\| 1\.1\.0\s+\| 1\.1\.0\s+\| 0\s+\| -\s+\| PASS\s*$'
        )
        Contains = @('RESULT: OK - 3 package(s), 0 warning(s)')
        Excludes = @('FAIL ', 'WARN ', 'Fixture stager executed')
    },
    @{
        Name = '(g) candidate section naming another version fails'
        Tree = 'mismatch'; Live = 'live-mismatch.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZUI: candidate section '## 1.1.0' in release/changelogs/Y4NGZUI.md names 1.1.0 but local is 1.2.0", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(h) local == live with no section above live passes'
        Tree = 'nothing-pending'; Live = 'live-shapes.json'; ExitCode = 0
        Contains = @('RESULT: OK - 1 package(s), 0 warning(s)')
        Excludes = @('FAIL ', 'RESULT: FAIL')
    },
    @{
        Name = '(i) stager and project versions that disagree fail'
        Tree = 'sources-disagree'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @('FAIL LethalCCTV: local version sources disagree with release/stage-all.ps1=1.2.0: src/LethalCCTV/LethalCCTV.csproj=1.2.1', 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(j) ## Unreleased as the only section while local is above live fails'
        Tree = 'unreleased-above-live'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL BloodVFX: changelog heading '## Unreleased' in release/changelogs/BloodVFX.md is not allowed (a changelog never reads Unreleased): name it '## 1.1.0'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(k) the one section above live not being the top section fails'
        Tree = 'candidate-not-top'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZFixturePackage: candidate section must be the top section: '## 1.0.1' is above live 1.0.0 in release/changelogs/Y4NGZFixturePackage.md but '## 1.0.0 - 2026-08-31' comes first", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(l) ## Unreleased on top while local == live fails'
        Tree = 'unreleased-at-live'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL MonitorTakeover: changelog heading '## Unreleased' in release/changelogs/MonitorTakeover.md is not allowed (a changelog never reads Unreleased): bump the package version above live 1.0.1 and name it '## <new version>'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(m) a version heading with an Unreleased suffix fails'
        Tree = 'suffix-unreleased'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL LethalCCTV: changelog heading '## 1.3.0 - Unreleased' in release/changelogs/LethalCCTV.md is not allowed (a changelog never reads Unreleased): name it '## 1.3.0'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(n) local above live with no section above live fails'
        Tree = 'no-section-above-live'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZFixturePackage: no section above live 1.0.0 in release/changelogs/Y4NGZFixturePackage.md: local 1.0.1 is above live; expected '## 1.0.1' at the top", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(o) ## Unreleased counts as a section above live next to ## <local>'
        Tree = 'unreleased-and-version'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL BloodVFX: changelog heading '## Unreleased' in release/changelogs/BloodVFX.md is not allowed (a changelog never reads Unreleased): name it '## 1.1.0'", "FAIL BloodVFX: 2 changelog sections above live 1.0.0 in release/changelogs/BloodVFX.md (at most one candidate): '## Unreleased', '## 1.1.0'", 'RESULT: FAIL - 2 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(p) a dated ## Unreleased - <date> heading on top while local == live fails'
        Tree = 'unreleased-dated'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL MonitorTakeover: changelog heading '## Unreleased - 2026-10-02' in release/changelogs/MonitorTakeover.md is not allowed (a changelog never reads Unreleased): bump the package version above live 1.0.1 and name it '## <new version>'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK', 'ignored unrecognized heading')
    },
    @{
        Name = '(q) a candidate bullet over 300 characters fails, continuation lines included'
        Tree = 'bullet-too-long'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZFixturePackage: release/changelogs/Y4NGZFixturePackage.md:5 bullet is 301 chars (limit 300)', 'RESULT: FAIL - 1 failure(s), 0 warning(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(r) a candidate section with more than 25 top-level bullets fails; nested bullets do not count'
        Tree = 'too-many-bullets'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZFixturePackage: release/changelogs/Y4NGZFixturePackage.md section '## 1.0.1' has 26 bullets (limit 25)", 'RESULT: FAIL - 1 failure(s), 0 warning(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(s) a candidate bullet over 200 characters warns; the section at live is exempt from both limits'
        Tree = 'bullet-200-299'; Live = 'live-shapes.json'; ExitCode = 0
        Contains = @('WARN Y4NGZFixturePackage: release/changelogs/Y4NGZFixturePackage.md:5 bullet is 250 chars (over 200; the release check fails over 300)', 'RESULT: OK - 1 package(s), 1 warning(s)')
        Excludes = @('FAIL ', 'bullet is 400 chars', 'has 30 bullets')
    },
    @{
        Name = '(t) a candidate section of exactly 25 bullets with bullets of exactly 200 and 300 characters: only 300 warns, nothing fails'
        Tree = 'bullet-limits-boundary'; Live = 'live-shapes.json'; ExitCode = 0
        Contains = @('WARN Y4NGZFixturePackage: release/changelogs/Y4NGZFixturePackage.md:5 bullet is 300 chars (over 200; the release check fails over 300)', 'RESULT: OK - 1 package(s), 1 warning(s)')
        Excludes = @('FAIL ', 'bullet is 200 chars', 'limit 300', 'limit 25')
    },
    @{
        Name = '(u) a line added under the live section fails with file, line, section, version and live version'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.1.0 - 2026-09-01', '', '- Synthetic published change (#3).', '- Another change (#4).', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.') }
        Live = 'live-clean.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZCore: release/changelogs/Y4NGZCore.md:6 adds a line under '## 1.1.0 - 2026-09-01' (1.1.0), which is not above live 1.1.0; bump the version and add the line under a new section", 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 1 changelog(s) with added lines')
        Excludes = @('RESULT: OK', 'Contracted')
    },
    @{
        Name = '(v) a line added under a section above live passes'
        Edits = @{ 'Contracted.md' = @('# Changelog', '', '## 1.0.1', '', '- Synthetic change waiting for the next upload (#1).', '- Another change (#4).', '', '## 1.0.0 - 2026-08-31', '', '### Added', '', '- Initial standalone release.') }
        Live = 'live-clean.json'; ExitCode = 0
        Contains = @('RESULT: OK - 1 changelog(s) with added lines, 0 warning(s)')
        Excludes = @('FAIL ')
    },
    @{
        Name = '(w) a line added under any section of a package not on the store passes'
        Edits = @{ 'Y4NGZShipSystems.md' = @('# Changelog', '', '## 1.0.0', '', '### Added', '', '- Initial standalone release (#2).', '- Another change (#4).') }
        Live = 'live-clean.json'; ExitCode = 0
        Contains = @('RESULT: OK - 1 changelog(s) with added lines, 0 warning(s)')
        Excludes = @('FAIL ', 'LIVE ')
    },
    @{
        Name = '(x) a line moved out of the live section into a new section above live passes'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.2.0', '', '- Synthetic published change (#3).', '', '## 1.1.0 - 2026-09-01', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.') }
        Live = 'live-clean.json'; ExitCode = 0
        Contains = @('RESULT: OK - 1 changelog(s) with added lines, 0 warning(s)')
        Excludes = @('FAIL ')
    },
    @{
        Name = '(y) live data an API failure reports for a changed changelog is unavailable, never OK'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.2.0', '', '- A change (#4).', '', '## 1.1.0 - 2026-09-01', '', '- Synthetic published change (#3).', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.') }
        Live = 'live-api-error.json'; ExitCode = 2
        Contains = @('LIVE Y4NGZCore: API failure: The remote server returned an error: (503) Server Unavailable.', 'LIVE DATA UNAVAILABLE - result is not OK')
        Excludes = @('RESULT: OK', 'RESULT: FAIL')
    },
    @{
        Name = '(z) a changed changelog with no recorded live answer is unavailable, never OK'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.2.0', '', '- A change (#4).', '', '## 1.1.0 - 2026-09-01', '', '- Synthetic published change (#3).', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.') }
        Live = 'live-empty.json'; ExitCode = 2
        Contains = @('LIVE Y4NGZCore: no recorded response in the offline data', 'LIVE DATA UNAVAILABLE - result is not OK')
        Excludes = @('RESULT: OK', 'RESULT: FAIL')
    },
    @{
        Name = '(aa) no changelog changed passes without any live lookup'
        Edits = @{}
        Live = 'live-empty.json'; ExitCode = 0
        Contains = @('RESULT: OK - 0 changelog(s) with added lines, 0 warning(s)')
        Excludes = @('LIVE ', 'FAIL ')
    },
    @{
        Name = '(ab) a base that is not a commit is a usage error'
        Edits = @{}; Base = 'not-a-commit'
        Live = 'live-empty.json'; ExitCode = 3
        Contains = @('LOCAL SOURCES UNREADABLE - ChangelogBase is not a commit')
        Excludes = @('RESULT: ')
    },
    @{
        Name = '(ac) a line added under the modpack changelog live section fails'
        Edits = @{ 'Y4NGZCompanyPack.md' = @('# Changelog', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.', '- Another change (#4).') }
        Live = 'live-clean.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZCompanyPack (Y4NGZCompany): release/changelogs/Y4NGZCompanyPack.md:6 adds a line under '## 1.0.0 - 2026-08-20' (1.0.0), which is not above live 1.0.0; bump the version and add the line under a new section", 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 1 changelog(s) with added lines')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(ad) a changed changelog that no package owns fails'
        Edits = @{ 'Orphan.md' = @('# Changelog', '', '## 1.0.0', '', '- A change (#4).') }
        Live = 'live-clean.json'; ExitCode = 1
        Contains = @('FAIL release/changelogs/Orphan.md: no package owns this changelog', 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(ae) a line added under a live-version section with an Unreleased suffix fails'
        Edits = @{ 'Y4NGZCompanyPack.md' = @('# Changelog', '', '## 1.0.0 - Unreleased', '', '- Initial release.', '- Another change (#4).') }
        Live = 'live-clean.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZCompanyPack (Y4NGZCompany): release/changelogs/Y4NGZCompanyPack.md:6 adds a line under '## 1.0.0 - Unreleased' (1.0.0), which is not above live 1.0.0", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(af) a line added under a section below live fails'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.1.0 - 2026-09-01', '', '- Synthetic published change (#3).', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.', '- Another change (#4).') }
        Live = 'live-clean.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZCore: release/changelogs/Y4NGZCore.md:10 adds a line under '## 1.0.0 - 2026-08-20' (1.0.0), which is not above live 1.1.0", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(ag) a removal-only change under the live section passes'
        Edits = @{ 'Y4NGZCore.md' = @('# Changelog', '', '## 1.1.0 - 2026-09-01', '', '## 1.0.0 - 2026-08-20', '', '- Initial release.') }
        Live = 'live-clean.json'; ExitCode = 0
        Contains = @('RESULT: OK')
        Excludes = @('FAIL ')
    }
)

$scratch = Join-Path ((& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot) | Select-Object -Last 1).Trim() 'ReleaseStateChecks-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }

function Invoke-FixtureGit([string]$root, [string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & git -C $root -c core.autocrlf=false -c user.name=fixture -c user.email=fixture@example.invalid @arguments 2>&1
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($exitCode -ne 0) { throw "git $($arguments -join ' ') failed in ${root}: $(($output | Out-String).Trim())" }
    return ($output | Out-String).Trim()
}

# Copies the clean tree into a git repository with LF changelogs, commits it, rewrites the
# changelogs named in $edits (file name to lines), commits again and returns the first
# commit as the base for -ChangelogBase.
function New-ChangelogFixture([string]$name, [hashtable]$edits) {
    $root = Join-Path $scratch $name
    Copy-Item -LiteralPath (Join-Path $fixtures 'clean') -Destination $root -Recurse
    $changelogs = Join-Path $root 'release/changelogs'
    foreach ($file in Get-ChildItem -LiteralPath $changelogs -File) {
        [IO.File]::WriteAllText($file.FullName, ([IO.File]::ReadAllText($file.FullName) -replace "`r`n", "`n"))
    }
    Invoke-FixtureGit $root @('init', '-q') | Out-Null
    Invoke-FixtureGit $root @('add', '-A') | Out-Null
    Invoke-FixtureGit $root @('commit', '-q', '-m', 'base') | Out-Null
    $base = Invoke-FixtureGit $root @('rev-parse', 'HEAD')
    $edits['notes.txt'] = @('changed')
    foreach ($file in $edits.Keys) {
        $target = if ($file -eq 'notes.txt') { Join-Path $root $file } else { Join-Path $changelogs $file }
        [IO.File]::WriteAllText($target, (($edits[$file] -join "`n") + "`n"))
    }
    Invoke-FixtureGit $root @('add', '-A') | Out-Null
    Invoke-FixtureGit $root @('commit', '-q', '-m', 'edit') | Out-Null
    return [pscustomobject]@{ Root = $root; Base = $base }
}

$failed = 0
foreach ($case in $cases) {
    $arguments = @('-Offline', (Join-Path $fixtures $case.Live))
    if ($case.ContainsKey('Edits')) {
        $fixture = New-ChangelogFixture ($case.Name -replace '^\((\w+)\).*', '$1') $case.Edits
        $base = if ($case.ContainsKey('Base')) { $case.Base } else { $fixture.Base }
        $arguments += @('-RepoRoot', $fixture.Root, '-ChangelogBase', $base)
    }
    else { $arguments += @('-RepoRoot', (Join-Path $fixtures $case.Tree)) }
    $ErrorActionPreference = 'Continue'
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $checker @arguments 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    $problems = [Collections.Generic.List[string]]::new()
    if ($exitCode -ne $case.ExitCode) { $problems.Add("exit $exitCode, expected $($case.ExitCode)") }
    if ($case.ContainsKey('Edits')) {
        if ($output -match $tableHeader) { $problems.Add('printed the release table in -ChangelogBase mode') }
    }
    elseif ($output -notmatch $tableHeader) { $problems.Add('missing the Package | Local | Live | Above live | Pins | Result table header') }
    foreach ($expected in $case.Contains) {
        if (-not $output.Contains($expected)) { $problems.Add("missing output: $expected") }
    }
    if ($case.ContainsKey('Matches')) {
        foreach ($pattern in $case.Matches) {
            if ($output -notmatch $pattern) { $problems.Add("missing output matching: $pattern") }
        }
    }
    foreach ($unexpected in $case.Excludes) {
        if ($output.Contains($unexpected)) { $problems.Add("unexpected output: $unexpected") }
    }

    if ($problems.Count -eq 0) {
        Write-Output "PASS: $($case.Name)"
    }
    else {
        $failed++
        Write-Output "FAIL: $($case.Name)"
        foreach ($problem in $problems) { Write-Output "  - $problem" }
        Write-Output (($output.TrimEnd() -split "`r?`n" | ForEach-Object { "    | $_" }) -join [Environment]::NewLine)
    }
}

if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }
Write-Output "Release state checks: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
