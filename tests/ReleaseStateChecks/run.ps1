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
        Contains = @("FAIL Y4NGZCore: 2 changelog sections above live 1.0.0 in release/changelogs/Y4NGZCore.md (at most one candidate): '## 1.1.0 - Unreleased', '## 1.0.1 - 2026-09-08'", 'RESULT: FAIL')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(b) local behind live fails'
        Tree = 'clean'; Live = 'live-behind.json'; ExitCode = 1
        Contains = @('FAIL Contracted: local 1.0.0 is behind live 1.1.0', 'RESULT: FAIL')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(c) pin to an unpublished dependency outside this repo fails'
        Tree = 'clean'; Live = 'live-unpublished-dependency.json'; ExitCode = 1
        Contains = @("FAIL Contracted: pin Y4NGZ313-Y4NGZInteractions-1.0.2 is above Y4NGZInteractions's live version (unpublished)", 'RESULT: FAIL')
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
        Name = '(f) clean tree passes, ShipSystems read from its manifest'
        Tree = 'clean'; Live = 'live-clean.json'; ExitCode = 0
        Contains = @('Y4NGZShipSystems (ShipSystems) | 1.0.0', 'RESULT: OK - 3 package(s), 0 warning(s)')
        Excludes = @('FAIL ', 'WARN ', 'Fixture stager executed')
    },
    @{
        Name = '(g) candidate section naming another version fails'
        Tree = 'mismatch'; Live = 'live-mismatch.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZUI: candidate section '## 1.1.0 - Unreleased' in release/changelogs/Y4NGZUI.md names 1.1.0 but local is 1.2.0", 'RESULT: FAIL')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(h) local == live without a ## Unreleased candidate fails'
        Tree = 'no-candidate'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL MonitorTakeover: no candidate section above live 1.0.1 in release/changelogs/MonitorTakeover.md: expected '## Unreleased' at the top", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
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
        Contains = @("FAIL BloodVFX: candidate section in release/changelogs/BloodVFX.md is '## Unreleased' but local 1.1.0 is above live 1.0.0: name it '## 1.1.0'", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    },
    @{
        Name = '(k) the one section above live not being the top section fails'
        Tree = 'candidate-not-top'; Live = 'live-shapes.json'; ExitCode = 1
        Contains = @("FAIL Y4NGZAtmosphere: candidate section must be the top section: '## Unreleased' is above live 1.0.0 in release/changelogs/Y4NGZAtmosphere.md but '## 1.0.0 - 2026-08-31' comes first", 'RESULT: FAIL - 1 failure(s)')
        Excludes = @('RESULT: OK')
    }
)

$failed = 0
foreach ($case in $cases) {
    $ErrorActionPreference = 'Continue'
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $checker -RepoRoot (Join-Path $fixtures $case.Tree) -Offline (Join-Path $fixtures $case.Live) 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    $problems = [Collections.Generic.List[string]]::new()
    if ($exitCode -ne $case.ExitCode) { $problems.Add("exit $exitCode, expected $($case.ExitCode)") }
    if ($output -notmatch $tableHeader) { $problems.Add('missing the Package | Local | Live | Above live | Pins | Result table header') }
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

Write-Output "Release state checks: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
