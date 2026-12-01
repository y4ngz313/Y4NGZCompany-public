[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# tests/run-regressions.ps1, copied into a throwaway git repository with three suites: AlphaChecks (writes one
# stderr line and exits; names tools/alpha.ps1 and holds an existence probe of docs/readme.md, a bare 'src'
# and a Join-Path of "src/$PID", none of which may select it), SlowChecks (sleeps 8 s) and BetaRegression
# (a .csproj linking src/Beta/BetaPolicy.cs and referencing src/Gamma/Gamma.csproj). A fake dotnet.cmd
# first on PATH logs its arguments, so the dotnet suite runs without building. Every row runs the copy as a
# child process and judges its exit code and output.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$runner = Join-Path $repoRoot 'tests/run-regressions.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('regression-runner-checks-' + [guid]::NewGuid().ToString('N'))
$repo = Join-Path $root 'repo'
$dotnetLog = Join-Path $root 'dotnet.log'
$utf8 = [Text.UTF8Encoding]::new($false)
$previousPath = $env:PATH
$failed = 0
$total = 0

function Write-Fixture([string]$Path, [string]$Content) {
    $full = Join-Path $repo $Path
    [IO.Directory]::CreateDirectory((Split-Path -Parent $full)) | Out-Null
    [IO.File]::WriteAllText($full, $Content, $utf8)
}
function Invoke-Git {
    $ErrorActionPreference = 'Continue'
    $out = & git -C $repo @args 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "git $args failed: $out" }
}
function Invoke-Runner {
    $ErrorActionPreference = 'Continue'
    $lines = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tests/run-regressions.ps1') @args 2>&1 | ForEach-Object { "$_" })
    [pscustomobject]@{ Code = $LASTEXITCODE; Output = $lines -join "`n" }
}
# Suites the runner listed (a time or '-' column, then the name) and suites it ran.
function Get-Listed([string]$Output) { @([regex]::Matches($Output, '(?m)^\s*(?:\d+\.\ds|-)  (\w+)') | ForEach-Object { $_.Groups[1].Value }) }
function Get-Ran([string]$Output) { @([regex]::Matches($Output, '(?m)^=== (\w+) ===') | ForEach-Object { $_.Groups[1].Value }) }
function Assert-True([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Invoke-Row([string]$Name, [scriptblock]$Body) {
    $script:total++
    try {
        & $Body
        Write-Output "PASS: $Name"
    }
    catch {
        $script:failed++
        Write-Output "FAIL: $Name -- $($_.Exception.Message)"
    }
}
# One tracked edit, a -Changed -List run, then the edit reverted.
function Invoke-ChangedList([string]$File) {
    Add-Content -LiteralPath (Join-Path $repo $File) -Value 'edit'
    try { Invoke-Runner -Changed -List -Base main }
    finally { Invoke-Git checkout -q -- . }
}

try {
    Write-Fixture 'tests/AlphaChecks/run.ps1' "`$null = 'tools/alpha.ps1'`nif (Test-Path 'docs/readme.md') { }`n`$null = 'src'`n`$null = Join-Path `$PSScriptRoot `"src/`$PID`"`n[Console]::Error.WriteLine('alpha note')`nexit 0`n"
    Write-Fixture 'tests/SlowChecks/run.ps1' "Start-Sleep -Seconds 8`nexit 0`n"
    Write-Fixture 'tests/BetaRegression/BetaRegression.csproj' @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <Compile Include="..\..\src\Beta\BetaPolicy.cs" Link="BetaPolicy.cs" />
    <ProjectReference Include="..\..\src\Gamma\Gamma.csproj" />
  </ItemGroup>
</Project>
'@
    Write-Fixture 'tests/BetaRegression/Program.cs' "public static class Program`n{`n    public static int Main() => 0;`n}`n"
    Write-Fixture 'src/Beta/BetaPolicy.cs' "public static class BetaPolicy { }`n"
    Write-Fixture 'src/Beta/Other.cs' "public static class Other { }`n"
    Write-Fixture 'src/Gamma/Gamma.csproj' "<Project Sdk=`"Microsoft.NET.Sdk`" />`n"
    Write-Fixture 'src/Gamma/G.cs' "public static class G { }`n"
    Write-Fixture 'tools/alpha.ps1' "exit 0`n"
    Write-Fixture 'docs/readme.md' "# Fixture`n"
    Copy-Item -LiteralPath $runner -Destination (Join-Path $repo 'tests/run-regressions.ps1')
    Invoke-Git init -q -b main
    Invoke-Git config user.name 'Runner Checks'
    Invoke-Git config user.email 'runner@example.invalid'
    Invoke-Git config core.autocrlf false
    Invoke-Git config commit.gpgsign false
    Invoke-Git config core.hooksPath (Join-Path $root 'no-hooks')
    [IO.File]::WriteAllText((Join-Path $root 'no-excludes'), '')
    Invoke-Git config core.excludesFile (Join-Path $root 'no-excludes')
    Invoke-Git add -A
    Invoke-Git commit -q -m fixture
    Invoke-Git checkout -q -b work
    $bin = Join-Path $root 'bin'
    [IO.Directory]::CreateDirectory($bin) | Out-Null
    [IO.File]::WriteAllText((Join-Path $bin 'dotnet.cmd'), "@>>`"$dotnetLog`" echo %*`r`n@exit /b 0`r`n", [Text.Encoding]::ASCII)
    $env:PATH = "$bin;$env:PATH"

    Invoke-Row "A bare 'all' and an empty selection are refused, naming -Changed, -Fast and 'all -BeforeLanding'" {
        foreach ($argv in @(@('all'), @())) {
            $run = Invoke-Runner @argv
            $flat = $run.Output -replace '\s', ''
            Assert-True ($run.Code -ne 0) "'$argv' exited 0"
            Assert-True ($flat.Contains('-Changed') -and $flat.Contains('-Fast') -and $flat.Contains("'all-BeforeLanding'")) "'$argv' printed: $($run.Output)"
        }
    }

    Invoke-Row "'all -BeforeLanding' runs AlphaChecks, BetaRegression and SlowChecks, the dotnet suite in Debug by default" {
        $run = Invoke-Runner all -BeforeLanding
        Assert-True ($run.Code -eq 0) "exit $($run.Code): $($run.Output)"
        Assert-True (((Get-Ran $run.Output) -join ',') -eq 'AlphaChecks,BetaRegression,SlowChecks') "ran: $((Get-Ran $run.Output) -join ',')"
        $log = [IO.File]::ReadAllText($dotnetLog)
        Assert-True ($log -match 'BetaRegression\.csproj"? -c Debug') "dotnet was called with: $log"
    }

    Invoke-Row '-List shows the recorded seconds beside each suite after a run' {
        $run = Invoke-Runner -List
        $timed = @([regex]::Matches($run.Output, '(?m)^\s*\d+\.\ds  (\w+)') | ForEach-Object { $_.Groups[1].Value })
        Assert-True ($run.Code -eq 0 -and ($timed -join ',') -eq 'AlphaChecks,BetaRegression,SlowChecks') "listed: $($run.Output)"
    }

    Invoke-Row '-Fast -FastSeconds 5 runs AlphaChecks and leaves out SlowChecks (slow) and BetaRegression (last run failed)' {
        $timingsFile = Join-Path $repo '.git/y4ngz-regression-timings.json'
        $recorded = Get-Content -LiteralPath $timingsFile -Raw | ConvertFrom-Json
        $recorded.BetaRegression.exitCode = 1
        [IO.File]::WriteAllText($timingsFile, (ConvertTo-Json -InputObject $recorded -Depth 3), $utf8)
        $run = Invoke-Runner -Fast -FastSeconds 5
        Assert-True ($run.Code -eq 0) "exit $($run.Code): $($run.Output)"
        Assert-True (((Get-Ran $run.Output) -join ',') -eq 'AlphaChecks') "ran: $((Get-Ran $run.Output) -join ',')"
    }

    Invoke-Row '-Changed -List maps a linked file, a referenced project and a named script to their suites, names uncovered files, and ignores existence probes, bare folder names and one-segment interpolated prefixes' {
        $cases = @(
            @{ File = 'src/Beta/BetaPolicy.cs'; Suites = 'BetaRegression'; Uncovered = $false }
            @{ File = 'src/Gamma/G.cs'; Suites = 'BetaRegression'; Uncovered = $false }
            @{ File = 'tools/alpha.ps1'; Suites = 'AlphaChecks'; Uncovered = $false }
            @{ File = 'docs/readme.md'; Suites = ''; Uncovered = $true }
            @{ File = 'src/Beta/Other.cs'; Suites = ''; Uncovered = $true }
        )
        foreach ($case in $cases) {
            $run = Invoke-ChangedList $case.File
            $listed = (Get-Listed $run.Output) -join ','
            $named = $run.Output -match "(?m)^  $([regex]::Escape($case.File))$"
            Assert-True ($run.Code -eq 0 -and $listed -eq $case.Suites -and $named -eq $case.Uncovered) "$($case.File): exit $($run.Code), listed '$listed', uncovered $named`n$($run.Output)"
        }
    }

    Invoke-Row '-Changed -Fast -FastSeconds 5 runs only the fast suite among those the diff touches' {
        Write-Fixture 'tests/AlphaChecks/note.txt' "edit`n"
        Write-Fixture 'tests/SlowChecks/note.txt' "edit`n"
        try { $run = Invoke-Runner -Changed -Fast -FastSeconds 5 -Base main }
        finally { Invoke-Git clean -q -f -- tests }
        Assert-True ($run.Code -eq 0) "exit $($run.Code): $($run.Output)"
        Assert-True (((Get-Ran $run.Output) -join ',') -eq 'AlphaChecks') "ran: $((Get-Ran $run.Output) -join ',')"
    }

    Invoke-Row '-LintSourceText fails on an added or untracked test line reading a .cs file and passes on a .csproj literal or a comment' {
        $program = Join-Path $repo 'tests/BetaRegression/Program.cs'
        $read = 'var text = File.ReadAllText("src/Beta/BetaPolicy.cs");'
        Add-Content -LiteralPath $program -Value $read
        $run = Invoke-Runner -LintSourceText -Base main
        Assert-True ($run.Code -eq 1 -and $run.Output.Contains('tests/BetaRegression/Program.cs:5:')) "added line: exit $($run.Code)`n$($run.Output)"
        Invoke-Git checkout -q -- .
        $run = Invoke-Runner -LintSourceText -Base main
        Assert-True ($run.Code -eq 0) "reverted: exit $($run.Code)`n$($run.Output)"
        Write-Fixture 'tests/BetaRegression/Extra.cs' "// helper`n$read`n"
        try { $run = Invoke-Runner -LintSourceText -Base main }
        finally { Invoke-Git clean -q -f -- tests }
        Assert-True ($run.Code -eq 1 -and $run.Output.Contains('tests/BetaRegression/Extra.cs:2:')) "untracked file: exit $($run.Code)`n$($run.Output)"
        Add-Content -LiteralPath $program -Value @('var project = "BetaRegression.csproj";', "// $read")
        try { $run = Invoke-Runner -LintSourceText -Base main }
        finally { Invoke-Git checkout -q -- . }
        Assert-True ($run.Code -eq 0) "csproj literal and comment: exit $($run.Code)`n$($run.Output)"
    }

    Invoke-Row 'A suite that writes to stderr passes when the caller redirects every stream' {
        $ErrorActionPreference = 'Continue'
        $null = & powershell -NoProfile -Command "& '$(Join-Path $repo 'tests/run-regressions.ps1')' -Suite AlphaChecks *>&1 | Out-Null; exit `$LASTEXITCODE" 2>&1
        Assert-True ($LASTEXITCODE -eq 0) "exit $LASTEXITCODE"
    }

    Invoke-Row 'A dotnet suite fails when dotnet cannot be found' {
        $saved = $env:PATH
        $env:PATH = @($env:PATH -split ';' | Where-Object { $_ -and -not ([IO.File]::Exists("$_\dotnet.exe") -or [IO.File]::Exists("$_\dotnet.cmd")) }) -join ';'
        try { $run = Invoke-Runner -Suite BetaRegression }
        finally { $env:PATH = $saved }
        Assert-True ($run.Code -ne 0) "exit $($run.Code): $($run.Output)"
    }
}
finally {
    $env:PATH = $previousPath
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "Regression runner checks: $($total - $failed) passed, $failed failed."
if ($failed -gt 0) { exit 1 }
