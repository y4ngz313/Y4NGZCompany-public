[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The living-doc size limit of .agents/scripts/check-docs-hygiene.ps1 is measured in the bytes Git
# stores (BOM included, each CRLF one byte), so a CRLF and an LF checkout of one commit get the
# same verdict, an uncommitted edit still counts, and multi-byte text counts per byte. Each case
# builds a one-doc repository and runs the checker on it.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$checker = Join-Path $repoRoot '.agents/scripts/check-docs-hygiene.ps1'
$scratch = Join-Path ((& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot) | Select-Object -First 1) 'DocsHygieneChecks-scratch'
if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force }

# 10-byte lines: 7900 lines are 77 KB in LF and 85 KB in CRLF; 9000 lines are 88 KB; 1000 lines are 10 KB.
function New-DocText([int]$lines, [string]$eol) { return ('abcdefghi' + $eol) * $lines }

function New-Fixture([string]$name, [string]$text) {
    $root = Join-Path $scratch $name
    [IO.Directory]::CreateDirectory((Join-Path $root 'docs')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $root 'docs/Big.md'), $text)
    [IO.File]::WriteAllText((Join-Path $root 'docs/Small.md'), "small`n")
    $ErrorActionPreference = 'Continue'
    & git -C $root init -q 2>&1 | Out-Null
    & git -C $root -c core.autocrlf=false add -A 2>&1 | Out-Null
    & git -C $root -c user.name=fixture -c user.email=fixture@example.invalid commit -q -m fixture 2>&1 | Out-Null
    $ErrorActionPreference = 'Stop'
    return $root
}

$cases = @(
    @{
        Name = '(1) under the limit in LF but over it in CRLF passes'
        Build = { New-Fixture 'crlf' (New-DocText 7900 "`r`n") }
        ExitCode = 0
        Contains = @('Docs hygiene: clean')
        Excludes = @('living doc over')
    },
    @{
        Name = '(2) over the limit in LF fails and names the doc'
        Build = { New-Fixture 'lf-over' (New-DocText 9000 "`n") }
        ExitCode = 1
        Contains = @('living doc over 80 KB (88 KB): docs/Big.md')
        Excludes = @()
    },
    @{
        Name = '(3) an uncommitted edit that crosses the limit fails'
        Build = {
            $root = New-Fixture 'edited' (New-DocText 1000 "`n")
            [IO.File]::WriteAllText((Join-Path $root 'docs/Big.md'), (New-DocText 9000 "`n"))
            return $root
        }
        ExitCode = 1
        Contains = @('living doc over 80 KB (88 KB): docs/Big.md')
        Excludes = @()
    },
    @{
        Name = '(4) a BOM and multi-byte text over the limit in bytes but under it in characters fails'
        Build = {
            $root = New-Fixture 'multibyte' "small`n"
            # 3-byte BOM + 45,000 two-byte characters (U+00E9) = 90,003 bytes; 45,001 characters.
            $bytes = [byte[]](@(0xEF, 0xBB, 0xBF) + (@(0xC3, 0xA9) * 45000))
            [IO.File]::WriteAllBytes((Join-Path $root 'docs/Big.md'), $bytes)
            return $root
        }
        ExitCode = 1
        Contains = @('living doc over 80 KB (88 KB): docs/Big.md')
        Excludes = @()
    }
)

$failed = 0
foreach ($case in $cases) {
    $root = & $case.Build
    $ErrorActionPreference = 'Continue'
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $checker -RepoRoot $root -SkipIssueState 2>&1 | Out-String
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

Write-Output "Docs hygiene checks: $($cases.Count - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
