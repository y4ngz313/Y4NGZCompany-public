[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# release/modpack/check-pins.ps1 against synthetic repository trees and recorded Thunderstore
# data, so the suite never depends on the real pins, the network or a Gale database. Each case
# asserts the exit code and the findings that explain it.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$modpackRoot = Join-Path $repoRoot 'release/modpack'
$checker = Join-Path $modpackRoot 'check-pins.ps1'
$fixtures = Join-Path $PSScriptRoot 'fixtures'

$cases = @(
    @{
        Name = 'clean pins pass'
        Tree = 'base'; Data = 'clean.json'; ExitCode = 0
        Contains = @('RESULT: OK - 5 pin(s), 0 warning(s)')
        Excludes = @('FAIL ', 'WARN ', 'LIVE ')
    },
    @{
        Name = '(a) pinned version missing from Thunderstore fails'
        Tree = 'base'; Data = 'missing-version.json'; ExitCode = 1
        Contains = @('FAIL TeamXiaolan-DawnLib-0.9.27: pinned version 0.9.27 does not exist on Thunderstore', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'LIVE ')
    },
    @{
        Name = '(a) pinned version removed from Thunderstore fails'
        Tree = 'base'; Data = 'removed-version.json'; ExitCode = 1
        Contains = @('FAIL BepInEx-BepInExPack-5.4.2100: pinned version 5.4.2100 was removed from Thunderstore (is_active is false)', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ')
    },
    @{
        Name = "(a') unpublished first-party package that is not a release candidate fails"
        Tree = 'base'; Data = 'unpublished-first-party.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZUI-2.0.0: pinned version 2.0.0 does not exist: Y4NGZ313-Y4NGZUI is unpublished', 'FAIL Y4NGZ313-Y4NGZUI-2.0.0: first-party package is unpublished', 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'upload ')
    },
    @{
        Name = '(b) deprecated package fails'
        Tree = 'base'; Data = 'deprecated.json'; ExitCode = 1
        Contains = @('FAIL TeamXiaolan-DawnLib-0.9.27: package is deprecated on Thunderstore', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'does not exist')
    },
    @{
        Name = '(c) one package pinned twice fails'
        Tree = 'duplicate'; Data = 'duplicate.json'; ExitCode = 1
        Contains = @(
            'FAIL TeamXiaolan-DawnLib-0.9.26: package pinned more than once (TeamXiaolan-DawnLib-0.9.26, TeamXiaolan-DawnLib-0.9.27)',
            'FAIL TeamXiaolan-DawnLib-0.9.27: package pinned more than once (TeamXiaolan-DawnLib-0.9.26, TeamXiaolan-DawnLib-0.9.27)',
            'WARN TeamXiaolan-DawnLib-0.9.26: pin 0.9.26 is below live latest 0.9.27',
            'RESULT: FAIL - 2 failure(s), 1 warning(s) across 2 pin(s)')
        Excludes = @('RESULT: OK', 'does not exist', 'conflicting')
    },
    @{
        Name = '(d) DawnLib and DawnLibExperimental pinned together fail'
        Tree = 'conflict'; Data = 'conflict.json'; ExitCode = 1
        Contains = @('FAIL TeamXiaolan-DawnLib-0.9.27: conflicting packages pinned together: TeamXiaolan-DawnLib-0.9.27, TeamXiaolan-DawnLibExperimental-0.9.27', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 2 pin(s)')
        Excludes = @('RESULT: OK', 'more than once', 'FAIL TeamXiaolan-DawnLibExperimental')
    },
    @{
        Name = '(e) pin the profile holds disabled fails'
        Tree = 'base'; Data = 'disabled-in-profile.json'; ExitCode = 1
        Contains = @("FAIL TeamXiaolan-DawnLib-0.9.27: profile 'Y4NGZCompany' has TeamXiaolan-DawnLib-0.9.27 disabled", 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'GeneralImprovements')
    },
    @{
        Name = '(e2) local entry named like a pin fails, name case ignored'
        Tree = 'base'; Data = 'local-shadows-pin.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZUI-2.0.0: local mod y4ngzui 2.0.0 (enabled) shadows or duplicates this pin', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'disabled', 'not pinned')
    },
    @{
        Name = '(e3) disabled local copy of a pin fails as shadow and as disabled'
        Tree = 'base'; Data = 'local-disabled-pin.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore 1.2.0 (disabled) shadows or duplicates this pin', "FAIL Y4NGZ313-Y4NGZCore-1.2.0: profile 'Y4NGZCompany' has Y4NGZCore-1.2.0 disabled", 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'not pinned')
    },
    @{
        Name = 'local copy without a version fails, version field absent or null'
        Tree = 'base'; Data = 'local-no-version.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore no version (enabled) shadows or duplicates this pin', 'FAIL Y4NGZ313-Y4NGZUI-2.0.0: local mod Y4NGZUI no version (enabled) shadows or duplicates this pin', 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'disabled', 'not pinned')
    },
    @{
        Name = 'disabled local copy with an empty version fails as shadow and as disabled'
        Tree = 'base'; Data = 'local-empty-version-disabled.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore no version (disabled) shadows or duplicates this pin', "FAIL Y4NGZ313-Y4NGZCore-1.2.0: profile 'Y4NGZCompany' has Y4NGZCore disabled", 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'not pinned')
    },
    @{
        Name = 'local copy with a prerelease version fails'
        Tree = 'base'; Data = 'local-prerelease.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore 1.2.0-dev (enabled) shadows or duplicates this pin', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'disabled', 'not pinned')
    },
    @{
        Name = 'local copy named with the namespace fails, with and without a version tail'
        Tree = 'base'; Data = 'local-namespaced.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZ313-Y4NGZCore no version (enabled) shadows or duplicates this pin', 'FAIL Y4NGZ313-Y4NGZUI-2.0.0: local mod Y4NGZ313-Y4NGZUI-2.0.0 no version (enabled) shadows or duplicates this pin', 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'disabled', 'not pinned')
    },
    @{
        Name = 'local mods that only contain a pin name or add a non-version tail warn and do not fail'
        Tree = 'base'; Data = 'local-substring.json'; ExitCode = 0
        Contains = @('WARN local mod Y4NGZCoreExtras 1.0.0 is in the profile but not pinned', 'WARN local mod Y4NGZCore-Extras no version is in the profile but not pinned', 'WARN local mod MyY4NGZCore no version is in the profile but not pinned', 'WARN local mod Y4NGZCore_2PlayerSupport 1.0.0 is in the profile but not pinned', 'WARN local mod Y4NGZCore-2ndTry no version is in the profile but not pinned', 'WARN local mod Y4NGZCore 64bit no version is in the profile but not pinned', 'RESULT: OK - 5 pin(s), 6 warning(s)')
        Excludes = @('FAIL ', 'LIVE ', 'shadows')
    },
    @{
        Name = 'local copies with a version tail fail, one shadow line per name'
        Tree = 'base'; Data = 'local-version-tails.json'; ExitCode = 1
        Contains = @(
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore-1.2.0 no version (enabled) shadows or duplicates this pin',
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore-1.2.0-dev 1.2.0-dev (enabled) shadows or duplicates this pin',
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore_v1.2 no version (enabled) shadows or duplicates this pin',
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore 1.2.0 1.2.0 (enabled) shadows or duplicates this pin',
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZCore-2 no version (enabled) shadows or duplicates this pin',
            'FAIL Y4NGZ313-Y4NGZCore-1.2.0: local mod Y4NGZ313-Y4NGZCore-1.2.0+build.5 no version (enabled) shadows or duplicates this pin',
            'RESULT: FAIL - 6 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'disabled', 'not pinned')
    },
    @{
        Name = 'unpinned local entry warns and does not fail'
        Tree = 'base'; Data = 'local-unpinned.json'; ExitCode = 0
        Contains = @('WARN local mod Y4NGZCompany 1.0.0 is in the profile but not pinned', 'RESULT: OK - 5 pin(s), 1 warning(s)')
        Excludes = @('FAIL ', 'LIVE ', 'shadows')
    },
    @{
        Name = '(f) excluded first-party packages fail, namespace case ignored'
        Tree = 'excluded'; Data = 'excluded.json'; ExitCode = 1
        Contains = @('FAIL y4ngz313-y4ngzdebugtools-1.0.0: excluded from the pack by pack.json (excluded)', 'FAIL Y4NGZ313-Y4NGZDiagnostics-1.0.0: excluded from the pack by pack.json (excluded)', 'FAIL Y4NGZ313-Y4NGZPerformance-1.0.0: excluded from the pack by pack.json (excluded)', 'RESULT: FAIL - 3 failure(s), 0 warning(s) across 3 pin(s)')
        Excludes = @('RESULT: OK', 'does not exist', 'unpublished')
    },
    @{
        Name = '(g) first-party pin above live from another repo fails'
        Tree = 'base'; Data = 'first-party-above-live.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZInteractions-1.0.7: pinned version 1.0.7 does not exist on Thunderstore', 'FAIL Y4NGZ313-Y4NGZInteractions-1.0.7: first-party pin 1.0.7 is above live latest 1.0.6', 'RESULT: FAIL - 2 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'WARN ', 'upload ')
    },
    @{
        Name = 'pin below the live latest warns and names the latest'
        Tree = 'base'; Data = 'below-latest.json'; ExitCode = 0
        Contains = @('WARN TeamXiaolan-DawnLib-0.9.27: pin 0.9.27 is below live latest 0.9.30', 'RESULT: OK - 5 pin(s), 1 warning(s)')
        Excludes = @('FAIL ', 'LIVE ')
    },
    @{
        Name = 'same-repo release candidate above live warns to upload first'
        Tree = 'base'; Data = 'rc-above-live.json'; ExitCode = 0
        Contains = @('WARN Y4NGZ313-Y4NGZCore-1.2.0: upload Y4NGZCore 1.2.0 first', 'RESULT: OK - 5 pin(s), 1 warning(s)')
        Excludes = @('FAIL ', 'LIVE ', 'below live latest')
    },
    @{
        Name = 'same-repo release candidate unpublished warns to upload first'
        Tree = 'base'; Data = 'rc-unpublished.json'; ExitCode = 0
        Contains = @('WARN Y4NGZ313-Y4NGZCore-1.2.0: upload Y4NGZCore 1.2.0 first', 'RESULT: OK - 5 pin(s), 1 warning(s)')
        Excludes = @('FAIL ', 'LIVE ', 'unpublished')
    },
    @{
        Name = 'same-repo release candidate with an inactive version fails'
        Tree = 'base'; Data = 'rc-inactive.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: pinned version 1.2.0 was removed from Thunderstore (is_active is false)', 'RESULT: FAIL - 1 failure(s), 0 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'upload ', 'LIVE ')
    },
    @{
        Name = 'same-repo release candidate below live latest and missing from versions fails'
        Tree = 'base'; Data = 'rc-below-live.json'; ExitCode = 1
        Contains = @('FAIL Y4NGZ313-Y4NGZCore-1.2.0: pinned version 1.2.0 does not exist on Thunderstore', 'WARN Y4NGZ313-Y4NGZCore-1.2.0: pin 1.2.0 is below live latest 1.3.0', 'RESULT: FAIL - 1 failure(s), 1 warning(s) across 5 pin(s)')
        Excludes = @('RESULT: OK', 'upload ', 'LIVE ')
    },
    @{
        Name = 'unavailable live data exits 2'
        Tree = 'base'; Data = 'unavailable-error.json'; ExitCode = 2
        Contains = @('LIVE Y4NGZ313-Y4NGZUI-2.0.0: API failure: 503 unavailable', 'LIVE DATA UNAVAILABLE - result is not OK (1 pin(s) unreachable; 0 failure(s), 0 warning(s) from the data that was available)')
        Excludes = @('RESULT:', 'FAIL ')
    },
    @{
        Name = 'a pin missing from the recorded data exits 2'
        Tree = 'base'; Data = 'unavailable-missing-key.json'; ExitCode = 2
        Contains = @('LIVE BepInEx-BepInExPack-5.4.2100: no recorded response in the offline data', 'LIVE DATA UNAVAILABLE - result is not OK (1 pin(s) unreachable;')
        Excludes = @('RESULT:', 'FAIL ')
    },
    @{
        Name = 'unavailable live data takes precedence over a failure'
        Tree = 'base'; Data = 'unavailable-with-failure.json'; ExitCode = 2
        Contains = @('FAIL TeamXiaolan-DawnLib-0.9.27: package is deprecated on Thunderstore', 'LIVE Y4NGZ313-Y4NGZUI-2.0.0: API failure: 503 unavailable', 'LIVE DATA UNAVAILABLE - result is not OK (1 pin(s) unreachable; 1 failure(s), 0 warning(s) from the data that was available)')
        Excludes = @('RESULT:')
    },
    @{
        Name = 'a malformed pins line exits 3'
        Tree = 'malformed-pin'; Data = 'clean.json'; ExitCode = 3
        Contains = @('LOCAL SOURCES UNREADABLE - release/modpack/pins.txt line 4: not a Namespace-Name-x.y.z dependency string: TeamXiaolan-DawnLib')
        Excludes = @('RESULT:', 'LIVE ')
    },
    @{
        Name = 'a missing pins.txt exits 3'
        Tree = 'no-pins'; Data = 'clean.json'; ExitCode = 3
        Contains = @('LOCAL SOURCES UNREADABLE - release/modpack/pins.txt not found')
        Excludes = @('RESULT:', 'LIVE ')
    },
    @{
        Name = 'offline data without a profile exits 3'
        Tree = 'base'; Data = 'no-profile.json'; ExitCode = 3
        Contains = @("LOCAL SOURCES UNREADABLE - Offline data needs a 'profile' object with a 'mods' array")
        Excludes = @('RESULT:', 'LIVE ')
    }
)

$failed = 0
foreach ($case in $cases) {
    $ErrorActionPreference = 'Continue'
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $checker -RepoRoot (Join-Path $fixtures $case.Tree) -Offline (Join-Path $fixtures $case.Data) 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    $problems = [Collections.Generic.List[string]]::new()
    if ($exitCode -ne $case.ExitCode) { $problems.Add("exit $exitCode, expected $($case.ExitCode)") }
    foreach ($expected in $case.Contains) {
        if (-not $output.Contains($expected)) { $problems.Add("missing output: $expected") }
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

Write-Output "Modpack pin checks: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
