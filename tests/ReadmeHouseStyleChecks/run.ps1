[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# .claude/skills/readme-house-style/check-readme-house-style.ps1 against the fixture readmes
# beside it: the formatted fixture passes, and each failing fixture (a recommended-mods
# sentence, a Requirements heading, the old **Name**<br> entry form) is refused with its own
# rule's message and none of the other two. A readme outside the house format (H1 Y4NGZCompany,
# no About block, strips or songs) passes, and one with a second H1 is refused. Each case runs
# the checker in a child process.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$checker = Join-Path $repoRoot '.claude/skills/readme-house-style/check-readme-house-style.ps1'
$fixtureDir = Join-Path $repoRoot '.claude/skills/readme-house-style/fixtures'

$messages = @{
    recommended = 'recommended-mods sentence'
    requirements = 'Requirements heading'
    oldEntry = 'old entry form'
}
$cases = @(
    @{ Name = 'pass.md passes'; File = 'pass.md'; ExitCode = 0; Expect = 'PASS'; Refuse = @() },
    @{ Name = 'recommended-mods sentence is refused'; File = 'fail-recommended-mods.md'; ExitCode = 1; Expect = $messages.recommended; Refuse = @($messages.requirements, $messages.oldEntry) },
    @{ Name = 'Requirements heading is refused'; File = 'fail-requirements-heading.md'; ExitCode = 1; Expect = $messages.requirements; Refuse = @($messages.recommended, $messages.oldEntry) },
    @{ Name = 'old entry form is refused'; File = 'fail-old-entry.md'; ExitCode = 1; Expect = $messages.oldEntry; Refuse = @($messages.recommended, $messages.requirements) },
    @{ Name = 'plain readme passes'; File = 'pass-plain.md'; ExitCode = 0; Expect = 'PASS'; Refuse = @() },
    @{ Name = 'plain readme with a second H1 is refused'; File = 'fail-plain-second-h1.md'; ExitCode = 1; Expect = 'second H1'; Refuse = @() }
)

$passed = 0
$failed = 0
foreach ($case in $cases) {
    $fixture = Join-Path $fixtureDir $case.File
    $output = (& powershell -NoProfile -ExecutionPolicy Bypass -File $checker -Path $fixture 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    $problems = @()
    if ($exitCode -ne $case.ExitCode) { $problems += "exit $exitCode, expected $($case.ExitCode)" }
    if (-not $output.Contains($case.Expect)) { $problems += "output lacks '$($case.Expect)'" }
    foreach ($other in $case.Refuse) {
        if ($output.Contains($other)) { $problems += "output has '$other'" }
    }
    if ($problems.Count -eq 0) {
        $passed++
        Write-Output "PASS $($case.Name)"
    }
    else {
        $failed++
        Write-Output "FAIL $($case.Name): $($problems -join '; ')"
        Write-Output $output
    }
}

Write-Output "Readme house style checks: $passed passed, $failed failed."
if ($failed -gt 0) { exit 1 }
