[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# .omp/hooks/pre/changelog-lint.ts: the exported lintChangelog against synthetic changelog
# text, run through bun so the suite exercises the shipped hook file and never the network
# or this repo's real changelogs. Each case asserts the exact warnings for the top section.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$hook = Join-Path $repoRoot '.omp/hooks/pre/changelog-lint.ts'
if (-not (Get-Command bun -ErrorAction SilentlyContinue)) { throw 'bun is required to run the changelog lint suite.' }

$path = 'release/changelogs/Fixture.md'
$nl = "`n"
function New-Changelog([string[]]$Lines) { ($Lines -join "`n") + "`n" }

$long = ('a' * 246) + ' #12'
$wrapFirst = '- ' + ('b' * 120)
$wrapSecond = '  ' + ('c' * 97) + ' #5'
$at200 = ('a' * 197) + ' #1'
$at201 = ('a' * 198) + ' #1'
if ($at200.Length -ne 200 -or $at201.Length -ne 201) { throw 'boundary bullet lengths are wrong.' }
$cases = @(
    @{
        Name = '(a) a 250-char bullet in the top section yields one length warning naming the line and 250'
        Text = New-Changelog @('## 1.1.0', '', "- $long")
        Expect = @("${path}:3 bullet is 250 chars (over 200)")
    },
    @{
        Name = '(b) a 150-char bullet ending in #12 yields no warnings'
        Text = New-Changelog @('## 1.1.0', '', ('- ' + ('a' * 146) + ' #12'))
        Expect = @()
    },
    @{
        Name = '(c) a long bullet in the second section is ignored'
        Text = New-Changelog @('## 1.1.0', '', '- Short fix #1', '', '## 1.0.0', '', "- $long")
        Expect = @()
    },
    @{
        Name = '(d) a backtick span naming code yields the code warning'
        Text = New-Changelog @('## 1.1.0', '', '- Fixes `Foo.Bar()` for players #7')
        Expect = @("${path}:3 bullet names code ``Foo.Bar()``")
    },
    @{
        Name = '(e) a bullet without #N yields the missing-reference warning'
        Text = New-Changelog @('## 1.1.0', '', '- Players keep their loot after a wipe')
        Expect = @("${path}:3 bullet has no #N reference")
    },
    @{
        Name = "(f) a bullet wrapped over two lines is one bullet measured joined, at the first line's number"
        Text = New-Changelog @('## 1.1.0', '', '- Short fix #2', $wrapFirst, $wrapSecond)
        Expect = @("${path}:4 bullet is 221 chars (over 200)")
    },
    @{
        Name = '(f2) a bullet of exactly 200 chars yields no warning'
        Text = New-Changelog @('## 1.1.0', '', "- $at200")
        Expect = @()
    },
    @{
        Name = '(f3) a bullet of exactly 201 chars yields the length warning'
        Text = New-Changelog @('## 1.1.0', '', "- $at201")
        Expect = @("${path}:3 bullet is 201 chars (over 200)")
    },
    @{
        Name = '(f4) a ### sub-heading is not a section boundary: a long bullet after it is still in the top section'
        Text = New-Changelog @('## 1.1.0', '', '- Short fix #2', '### Notes', "- $long", '## 1.0.0', '', "- $long")
        Expect = @("${path}:5 bullet is 250 chars (over 200)")
    }
)

$workDir = Join-Path ([IO.Path]::GetTempPath()) ("changelog-lint-checks-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workDir | Out-Null
try {
    $runner = Join-Path $workDir 'runner.ts'
    @"
import { pathToFileURL } from "node:url";
const { lintChangelog } = await import(pathToFileURL(process.argv[2]).href);
const input = JSON.parse(await Bun.stdin.text()) as { path: string; text: string }[];
for (const c of input) console.log(JSON.stringify(lintChangelog(c.path, c.text).join("\n")));
"@ | Set-Content -LiteralPath $runner -Encoding UTF8

    $payload = ConvertTo-Json -Compress -InputObject @($cases | ForEach-Object { @{ path = $path; text = $_.Text } })
    $ErrorActionPreference = 'Continue'
    $output = $payload | & bun $runner $hook 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($exitCode -ne 0) { throw "bun runner failed (exit ${exitCode}): $output" }
    $results = @($output -split "`r?`n" | Where-Object { $_ } | ForEach-Object { ConvertFrom-Json -InputObject $_ })
    if ($results.Count -ne $cases.Count) { throw "runner returned $($results.Count) result(s) for $($cases.Count) case(s): $output" }
}
finally {
    Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
}

$failed = 0
for ($i = 0; $i -lt $cases.Count; $i++) {
    $case = $cases[$i]
    $actual = @($results[$i] -split "`n" | Where-Object { $_ })
    $expected = @($case.Expect)
    if (($actual -join $nl) -ceq ($expected -join $nl)) {
        Write-Output "PASS: $($case.Name)"
    }
    else {
        $failed++
        Write-Output "FAIL: $($case.Name)"
        Write-Output "  - expected: $($expected -join ' | ')"
        Write-Output "  - actual:   $($actual -join ' | ')"
    }
}

# (g)/(h): the handlers themselves in a temp git repo. The command is a real `git add && git
# commit` in one bash call, so tool_call sees an empty index and tool_result sees an empty
# index too; only the HEAD comparison finds the committed changelog.
function Invoke-HandlerFlow([string]$Bullet) {
    $repo = Join-Path ([IO.Path]::GetTempPath()) ("changelog-lint-repo-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path (Join-Path $repo 'release/changelogs') -Force | Out-Null
    try {
        $ErrorActionPreference = 'Continue'
        & git -C $repo init -q
        & git -C $repo config user.name 'Lint Checks'
        & git -C $repo config user.email 'lint@example.invalid'
        & git -C $repo config core.autocrlf false
        & git -C $repo config commit.gpgsign false
        & git -C $repo config core.hooksPath (Join-Path $repo '.no-hooks')
        Set-Content -LiteralPath (Join-Path $repo 'seed.txt') -Value 'seed'
        & git -C $repo add seed.txt
        & git -C $repo commit -q -m seed
        $ErrorActionPreference = 'Stop'
        if ($LASTEXITCODE -ne 0) { throw 'could not create the temp repository' }
        [IO.File]::WriteAllText((Join-Path $repo 'release/changelogs/X.md'), ((@('## 1.1.0', '', '- Short fix #1', '', "- $Bullet") -join "`n") + "`n"))
        $handlerRunner = "$repo-runner.ts"
        @"
import { execSync } from "node:child_process";
import { pathToFileURL } from "node:url";
const hook = (await import(pathToFileURL(process.argv[3]).href)).default;
const handlers: Record<string, (event: any, ctx: any) => Promise<any>> = {};
hook({ on: (name: string, fn: any) => { handlers[name] = fn; } } as any);
const repo = process.argv[2];
const input = { command: "git add release/changelogs/X.md && git commit -m x", cwd: repo };
const ctx = { cwd: repo, hasUI: false };
const call = await handlers.tool_call({ toolName: "bash", toolCallId: "t1", input }, ctx);
execSync(input.command, { cwd: repo, stdio: "ignore" });
const result = await handlers.tool_result({ toolName: "bash", toolCallId: "t1", input, content: [{ type: "text", text: "ok" }] }, ctx);
const last = result?.additionalContext ?? null;
console.log(JSON.stringify({ call: call === undefined ? "undefined" : "blocked", last, content: result?.content === undefined ? "none" : "set" }));
"@ | Set-Content -LiteralPath $handlerRunner -Encoding UTF8
        $ErrorActionPreference = 'Continue'
        $out = & bun $handlerRunner $repo $hook 2>&1 | Out-String
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($code -ne 0) { throw "bun handler runner failed (exit ${code}): $out" }
        return (($out -split "`r?`n" | Where-Object { $_ } | Select-Object -Last 1) | ConvertFrom-Json)
    }
    finally {
        Remove-Item -LiteralPath $repo, "$repo-runner.ts" -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$handlerRows = @(
    @{
        Name = '(g) git add && git commit in one call: the committed 250-char bullet is linted and the warning is posted as additionalContext, non-blocking'
        Bullet = ('a' * 246) + ' #12'
        Check = { param($r) $r.call -eq 'undefined' -and $r.content -eq 'none' -and $r.last -and $r.last.StartsWith("[changelog-lint] Committer: fix these changelog bullets on this branch before you push (a warning; nothing was blocked):`n") -and $r.last.Contains('X.md:5 bullet is 250 chars') }
    },
    @{
        Name = '(h) git add && git commit in one call: a 150-char bullet with #1 posts nothing'
        Bullet = ('a' * 146) + ' #1'
        Check = { param($r) $r.call -eq 'undefined' -and $r.content -eq 'none' -and $null -eq $r.last }
    }
)
$total = $cases.Count + $handlerRows.Count
foreach ($row in $handlerRows) {
    $flow = Invoke-HandlerFlow $row.Bullet
    if (& $row.Check $flow) {
        Write-Output "PASS: $($row.Name)"
    }
    else {
        $failed++
        Write-Output "FAIL: $($row.Name)"
        Write-Output "  - actual: call=$($flow.call) content=$($flow.content) last=$($flow.last)"
    }
}

Write-Output "Changelog lint checks: $($total - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
