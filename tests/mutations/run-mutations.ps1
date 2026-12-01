# Batch mutation proof: a table of single-rule mutations, each built and run against the native group
# (tests/BlacksiteLandingCombatChecks/RunNative.ps1 -Check) or regression suite (tests/run-regressions.ps1
# -Suite) that owns its row. Generalised from the #1271 S6 runner. Procedure and gates:
# .claude/skills/mutation-proof/SKILL.md (Batch section); a single mutation follows its Steps section.
#
# Per batch: refuse unless every touched file is tracked and equals HEAD; save every original under
# -OutDir\orig; apply the optional Isolate edits (e.g. cut a native group's case down to the new check class);
# build Debug and run each named group/suite unmodified, which must pass; then per mutation apply ONE literal
# Find -> Replace, build, run, judge, and write the isolated bytes back (SHA-256 checked). A finally block
# restores every original (SHA-256 and git diff checked), then the clean tree is rebuilt.
# PROOF = the run exits non-zero AND one of the row's Expect texts is in its logs.
#
# Table (.psd1, kept outside the worktree; multi-line text in single-quoted here-strings):
#   @{
#       Isolate   = @( @{ File = 'tests/BlacksiteLandingCombatChecks/NativeChecks.cs'; Find = '...'; Replace = '...' } )
#       Mutations = @(
#           @{ Name = 'A1-gate'; File = 'src/Y4NGZCompany/.../BlacksiteRiflePose.cs'; Check = 'Motion'
#              Find = 'if (!releaseSupport)'; Replace = 'if (aim && !releaseSupport)'; Expect = @('FAIL #1271 S6 (a) A1') }
#           @{ Name = 'B1'; File = 'src/...'; Suite = 'BlacksiteChurnChecks'; Find = '...'; Replace = '...'; Expect = @('...') }
#       )
#   }
# Isolate is optional. Each Find must match exactly once; line breaks follow the target file's.
#
# Windows PowerShell 5.1:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests/mutations/run-mutations.ps1 `
#     -Table <out>\mutations.psd1 -OutDir <out> [-Only A1-gate,B1] [-BepInExCoreDirectory <profile>\BepInEx\core] [-F2WeaponBundlePath <bundle>] [-DryRun]
param(
    [Parameter(Mandatory = $true)][string]$Table,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$Worktree,
    [string]$ProjectDirectory,
    [string]$ShipBundlePath,
    [string]$ContractsBundlePath,
    [string]$EquipmentBundlePath,
    [string[]]$Only,
    [switch]$DryRun,
    [string]$BepInExCoreDirectory,
    [string]$F2WeaponBundlePath
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

$BuildMinutes = 15
$RunMinutes = 30
if (-not $Worktree) { $Worktree = Join-Path $PSScriptRoot '..\..' }
$Worktree = [IO.Path]::GetFullPath($Worktree).TrimEnd('\')
$OutDir = [IO.Path]::GetFullPath($OutDir)
if ($OutDir.StartsWith($Worktree + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "-OutDir must be outside the worktree (got $OutDir)." }
if (-not $ProjectDirectory) { $ProjectDirectory = Join-Path $OutDir 'native-project' }
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
if (-not $ShipBundlePath) { $ShipBundlePath = Join-Path $Worktree 'runtime-assets\blacksite-ship.bundle' }
if (-not $ContractsBundlePath) { $ContractsBundlePath = Join-Path $Worktree 'runtime-assets\lgucontracts.bundle' }
if (-not $EquipmentBundlePath) { $EquipmentBundlePath = Join-Path $Worktree 'runtime-assets\blacksite-equipment.bundle' }
$OrigDir = Join-Path $OutDir 'orig'
$LogDir = Join-Path $OutDir 'logs'
$VerdictPath = Join-Path $OutDir 'verdicts.txt'
$Solution = Join-Path $Worktree 'Y4NGZCompany.slnx'
$RunNative = Join-Path $Worktree 'tests\BlacksiteLandingCombatChecks\RunNative.ps1'
$RunRegressions = Join-Path $Worktree 'tests\run-regressions.ps1'
# Debug outputs: src/Directory.Build.props sets AppendTargetFrameworkToOutputPath=false, so bin\Debug\<name>.dll.
$CompanyDll = Join-Path $Worktree 'src\Y4NGZCompany\bin\Debug\Y4NGZCompany.dll'
$CoreDll = Join-Path $Worktree 'src\Y4NGZCore\bin\Debug\Y4NGZCore.dll'
$Utf8 = New-Object Text.UTF8Encoding($false, $true)

# ---- table ----
$Table = [IO.Path]::GetFullPath($Table)
$data = Import-PowerShellDataFile -LiteralPath $Table
$isolate = @()
if ($data.ContainsKey('Isolate') -and $data['Isolate']) { $isolate = @($data['Isolate']) }
$mutations = @()
if ($data.ContainsKey('Mutations') -and $data['Mutations']) { $mutations = @($data['Mutations']) }
if ($mutations.Count -eq 0) { throw "$Table has no Mutations." }
$problems = New-Object Collections.Generic.List[string]
foreach ($e in $isolate) {
    foreach ($key in 'File', 'Find', 'Replace') { if (-not $e.ContainsKey($key)) { $problems.Add("Isolate entry without $key") } }
}
foreach ($m in $mutations) {
    foreach ($key in 'Name', 'File', 'Find', 'Replace', 'Expect') { if (-not $m.ContainsKey($key)) { $problems.Add("Mutation '$($m['Name'])' has no $key") } }
    if ($m.ContainsKey('Check') -eq $m.ContainsKey('Suite')) { $problems.Add("Mutation '$($m['Name'])' needs exactly one of Check (native group) or Suite (regression suite)") }
    if ($m.ContainsKey('Expect') -and @($m['Expect'] | Where-Object { $_ }).Count -eq 0) { $problems.Add("Mutation '$($m['Name'])' has an empty Expect") }
}
if ($problems.Count -gt 0) { throw ("Table errors:`n  " + ($problems -join "`n  ")) }
$names = @($mutations | ForEach-Object { $_['Name'] })
$duplicates = @($names | Group-Object | Where-Object { $_.Count -gt 1 } | ForEach-Object Name)
if ($duplicates.Count -gt 0) { throw "Duplicate mutation name(s): $($duplicates -join ', ')" }
if ($Only) {
    $picked = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($picked | Where-Object { $names -notcontains $_ })
    if ($unknown.Count -gt 0) { throw "Unknown mutation name(s): $($unknown -join ', '). Known: $($names -join ', ')" }
    $mutations = @($mutations | Where-Object { $picked -contains $_['Name'] })
}
foreach ($m in $mutations) {
    if ($m.ContainsKey('Check')) { $m['Kind'] = 'Check'; $m['Target'] = $m['Check'] } else { $m['Kind'] = 'Suite'; $m['Target'] = $m['Suite'] }
}
$targets = @($mutations | ForEach-Object { "$($_['Kind']):$($_['Target'])" } | Select-Object -Unique)
$files = @(@($isolate | ForEach-Object { $_['File'] }) + @($mutations | ForEach-Object { $_['File'] }) | Select-Object -Unique)

function Get-Sha256([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') } finally { $sha.Dispose() }
}
function Get-FullPath([string]$relative) { return Join-Path $Worktree ($relative -replace '/', '\') }
function Test-GitClean([string]$relative) {
    & git -C $Worktree diff --quiet HEAD -- $relative
    return $LASTEXITCODE -eq 0
}
function Test-GitTracked([string]$relative) { return [bool](& git -C $Worktree ls-files -- $relative) }
function Quote([string]$s) { return '"' + $s + '"' }
# One literal replacement that must match exactly once; the table's line breaks become the file's.
function Edit-Text([string]$text, [string]$find, [string]$replace, [string]$what) {
    $find = $find.Replace("`r`n", "`n"); $replace = $replace.Replace("`r`n", "`n")
    if ($text.Contains("`r`n")) { $find = $find.Replace("`n", "`r`n"); $replace = $replace.Replace("`n", "`r`n") }
    $at = $text.IndexOf($find, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "${what}: Find text not found" }
    if ($text.IndexOf($find, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "${what}: Find text matches more than once" }
    return $text.Substring(0, $at) + $replace + $text.Substring($at + $find.Length)
}
# Start-Process + WaitForExit (not -Wait: that waits on MSBuild's lingering node processes too).
function Invoke-Logged([string]$exe, [string]$arguments, [string]$stdout, [string]$stderr, [int]$timeoutMinutes) {
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $Worktree -NoNewWindow -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $null = $p.Handle
    if (-not $p.WaitForExit($timeoutMinutes * 60000)) {
        try { $p.Kill() } catch { }
        return -999
    }
    $p.WaitForExit()
    return $p.ExitCode
}
function Invoke-Build([string]$tag) {
    $exit = Invoke-Logged 'dotnet' ('build ' + (Quote $Solution) + ' -c Debug -nologo -nodeReuse:false') `
        (Join-Path $LogDir "$tag.build.log") (Join-Path $LogDir "$tag.build.err.log") $BuildMinutes
    if ($exit -eq 0) { foreach ($p in @($CompanyDll, $CoreDll)) { if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "Debug output missing after build: $p" } } }
    return $exit
}
function Invoke-Target([string]$kind, [string]$target, [string]$tag) {
    $out = Join-Path $LogDir "$tag.runner.log"; $err = Join-Path $LogDir "$tag.runner.err.log"
    $logs = New-Object Collections.Generic.List[string]
    if ($kind -eq 'Check') {
        $unityLog = Join-Path $ProjectDirectory 'unity.log'; $resultsTxt = Join-Path $ProjectDirectory 'results.txt'
        foreach ($stale in @($unityLog, $resultsTxt)) { if (Test-Path -LiteralPath $stale) { Remove-Item -LiteralPath $stale -Force } }
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File ' + (Quote $RunNative) + ' -Check ' + $target +
            ' -ProjectDirectory ' + (Quote $ProjectDirectory) + ' -CompanyAssembly ' + (Quote $CompanyDll) + ' -CoreAssembly ' + (Quote $CoreDll) +
            ' -ShipBundlePath ' + (Quote $ShipBundlePath) + ' -ContractsBundlePath ' + (Quote $ContractsBundlePath) + ' -EquipmentBundlePath ' + (Quote $EquipmentBundlePath)
        if ($BepInExCoreDirectory) { $arguments += ' -BepInExCoreDirectory ' + (Quote $BepInExCoreDirectory) }
        if ($F2WeaponBundlePath) { $arguments += ' -F2WeaponBundlePath ' + (Quote $F2WeaponBundlePath) }
        $exit = Invoke-Logged 'powershell.exe' $arguments $out $err $RunMinutes
        if (Test-Path -LiteralPath $unityLog) { $saved = Join-Path $LogDir "$tag.unity.log"; Copy-Item -LiteralPath $unityLog -Destination $saved -Force; $logs.Add($saved) }
        if (Test-Path -LiteralPath $resultsTxt) { $saved = Join-Path $LogDir "$tag.results.txt"; Copy-Item -LiteralPath $resultsTxt -Destination $saved -Force; $logs.Add($saved) }
    }
    else {
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File ' + (Quote $RunRegressions) + ' -Suite ' + $target + ' -Configuration Debug'
        $exit = Invoke-Logged 'powershell.exe' $arguments $out $err $RunMinutes
    }
    $logs.Add($out); $logs.Add($err)
    return [pscustomobject]@{ Exit = $exit; Logs = $logs.ToArray() }
}
function Get-Snippet([string]$line, [int]$at, [int]$length) {
    $start = [Math]::Max(0, $at - 120)
    $end = [Math]::Min($line.Length, $at + $length + 280)
    return ($line.Substring($start, $end - $start)) -replace '\s+', ' '
}
function Find-Line([string[]]$files, [string[]]$expect) {
    foreach ($f in $files) {
        if (-not (Test-Path -LiteralPath $f -PathType Leaf)) { continue }
        foreach ($line in [IO.File]::ReadAllLines($f)) {
            if ($expect) {
                foreach ($e in $expect) {
                    $i = $line.IndexOf($e, [StringComparison]::Ordinal)
                    if ($i -ge 0) { return "[$([IO.Path]::GetFileName($f))] " + (Get-Snippet $line $i $e.Length) }
                }
            }
            else {
                $m = [regex]::Match($line, '\bFAIL\b|Exception|error CS\d+')
                if ($m.Success) { return "[$([IO.Path]::GetFileName($f))] " + (Get-Snippet $line $m.Index $m.Length) }
            }
        }
    }
    if ($expect) { return $null }
    return '(no FAIL/Exception line found)'
}

# ---- preflight: tracked, equal to HEAD, every Find unique on the text it will meet ----
$prerequisites = @($Solution)
if ($targets | Where-Object { $_ -like 'Check:*' }) {
    $prerequisites += @($RunNative, $ShipBundlePath, $ContractsBundlePath, $EquipmentBundlePath)
    if ($BepInExCoreDirectory -and -not (Test-Path -LiteralPath $BepInExCoreDirectory -PathType Container)) {
        $problems.Add("Missing BepInEx core directory: $BepInExCoreDirectory")
    }
}
if ($targets | Where-Object { $_ -like 'Suite:*' }) { $prerequisites += $RunRegressions }
foreach ($p in $prerequisites) { if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { $problems.Add("Missing prerequisite: $p") } }
$original = @{}; $isolated = @{}
foreach ($relative in $files) {
    $path = Get-FullPath $relative
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $problems.Add("Missing file: $relative"); continue }
    if (-not (Test-GitTracked $relative)) { $problems.Add("Not tracked by Git: $relative"); continue }
    if (-not (Test-GitClean $relative)) { $problems.Add("Differs from HEAD (another session's work?): $relative"); continue }
    $original[$relative] = [IO.File]::ReadAllBytes($path)
    $isolated[$relative] = $Utf8.GetString($original[$relative])
}
foreach ($e in $isolate) {
    if (-not $isolated.ContainsKey($e['File'])) { continue }
    try { $isolated[$e['File']] = Edit-Text $isolated[$e['File']] $e['Find'] $e['Replace'] "Isolate $($e['File'])" } catch { $problems.Add($_.Exception.Message) }
}
foreach ($m in $mutations) {
    if (-not $isolated.ContainsKey($m['File'])) { continue }
    try { [void](Edit-Text $isolated[$m['File']] $m['Find'] $m['Replace'] $m['Name']) } catch { $problems.Add($_.Exception.Message) }
}
Write-Host "Worktree: $Worktree @ $((& git -C $Worktree rev-parse --short HEAD))"
Write-Host "Table: $Table"
Write-Host "Isolate: $(@($isolate | ForEach-Object { $_['File'] }) -join ', ')"
Write-Host "Mutations: $($names -join ', ')$(if ($Only) { ' (running ' + (@($mutations | ForEach-Object { $_['Name'] }) -join ', ') + ')' })"
Write-Host "Targets: $($targets -join ', ')"
if ($problems.Count -gt 0) { throw ("Preflight failed, nothing was changed:`n  " + ($problems -join "`n  ")) }
if ($DryRun) { Write-Host 'DRY RUN OK: every file is tracked and clean, every Find matches once. Nothing was changed.'; exit 0 }

foreach ($d in @($OutDir, $OrigDir, $LogDir)) { [void](New-Item -ItemType Directory -Path $d -Force) }
$originalHash = @{}
foreach ($relative in $files) {
    $originalHash[$relative] = Get-Sha256 $original[$relative]
    [IO.File]::WriteAllBytes((Join-Path $OrigDir ($relative -replace '[/\\]', '__')), $original[$relative])
}

$lines = New-Object Collections.Generic.List[string]
$lines.Add("# mutation verdicts, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), worktree $Worktree @ $((& git -C $Worktree rev-parse --short HEAD)), table $Table")
$lines.Add('# PROOF = the unmodified baseline passed, and the mutant run exits non-zero with one Expect text in its logs.')
$restoreBroken = $false
$baselineOk = $true
$verdicts = New-Object Collections.Generic.List[object]
try {
    foreach ($relative in @($isolate | ForEach-Object { $_['File'] } | Select-Object -Unique)) {
        [IO.File]::WriteAllBytes((Get-FullPath $relative), $Utf8.GetBytes($isolated[$relative]))
        Write-Host "Isolated $relative"
    }
    Write-Host ''
    Write-Host '=== baseline (unmodified rules) ==='
    $buildExit = Invoke-Build 'baseline'
    if ($buildExit -ne 0) {
        $baselineOk = $false
        $lines.Add("baseline`tbuild`texit $buildExit`tFAIL`t" + (Find-Line @((Join-Path $LogDir 'baseline.build.log'), (Join-Path $LogDir 'baseline.build.err.log')) $null))
    }
    else {
        foreach ($t in $targets) {
            $kind, $target = $t.Split(':')
            $run = Invoke-Target $kind $target "baseline-$target"
            $state = 'PASS'; $failure = ''
            if ($run.Exit -ne 0) { $baselineOk = $false; $state = 'FAIL'; $failure = Find-Line $run.Logs $null }
            $lines.Add("baseline`t$t`texit $($run.Exit)`t$state`t$failure")
            Write-Host "baseline $t exit $($run.Exit) $state $failure"
        }
    }
    if (-not $baselineOk) { Write-Host 'Baseline failed: no mutation can prove anything. Use baseline-compare.' -ForegroundColor Red }
    else {
        foreach ($m in $mutations) {
            $r = [pscustomobject]@{ Name = $m['Name']; File = $m['File']; Target = "$($m['Kind']):$($m['Target'])"; Exit = ''; Verdict = ''; Line = ''; Seconds = 0 }
            $verdicts.Add($r)
            $clock = [Diagnostics.Stopwatch]::StartNew()
            Write-Host ''
            Write-Host "=== $($r.Name): $($r.File) [$($r.Target)] ==="
            $path = Get-FullPath $m['File']
            $before = $Utf8.GetBytes($isolated[$m['File']])
            $beforeHash = Get-Sha256 $before
            try {
                [IO.File]::WriteAllBytes($path, $Utf8.GetBytes((Edit-Text $isolated[$m['File']] $m['Find'] $m['Replace'] $m['Name'])))
                $buildExit = Invoke-Build $r.Name
                if ($buildExit -ne 0) {
                    $r.Exit = "build=$buildExit"; $r.Verdict = 'NOT A PROOF: build failed'
                    $r.Line = Find-Line @((Join-Path $LogDir "$($r.Name).build.log"), (Join-Path $LogDir "$($r.Name).build.err.log")) $null
                }
                else {
                    $run = Invoke-Target $m['Kind'] $m['Target'] $r.Name
                    $r.Exit = "$($run.Exit)"
                    $hit = Find-Line $run.Logs @($m['Expect'])
                    if ($run.Exit -ne 0 -and $hit) { $r.Verdict = 'PROOF'; $r.Line = $hit }
                    elseif ($run.Exit -eq 0) { $r.Verdict = 'NOT A PROOF: run passed'; $r.Line = Find-Line $run.Logs $null }
                    else { $r.Verdict = 'NOT A PROOF: failed without the expected text'; $r.Line = Find-Line $run.Logs $null }
                }
            }
            catch { $r.Verdict = "ERROR: $($_.Exception.Message)" }
            finally {
                [IO.File]::WriteAllBytes($path, $before)
                $restoredHash = Get-Sha256 ([IO.File]::ReadAllBytes($path))
                if ($restoredHash -ne $beforeHash) { $restoreBroken = $true; $r.Verdict = "RESTORE FAILED (sha=$restoredHash expected=$beforeHash) / " + $r.Verdict }
                $clock.Stop(); $r.Seconds = [int]$clock.Elapsed.TotalSeconds
                Write-Host "$($r.Verdict) (exit $($r.Exit)): $($r.Line)"
            }
            if ($restoreBroken) { Write-Host 'Stopping: a restore failed.' -ForegroundColor Red; break }
        }
    }
}
finally {
    foreach ($relative in $files) {
        $path = Get-FullPath $relative
        [IO.File]::WriteAllBytes($path, $original[$relative])
        $hash = Get-Sha256 ([IO.File]::ReadAllBytes($path))
        $clean = Test-GitClean $relative
        if ($hash -ne $originalHash[$relative] -or -not $clean) {
            $restoreBroken = $true
            Write-Host "RESTORE FAILED: $relative sha=$hash expected=$($originalHash[$relative]) gitClean=$clean; original bytes in $OrigDir" -ForegroundColor Red
        }
        $lines.Add("restore`t$relative`tsha256 $hash`tgit clean $clean")
    }
}

$lines.Add("M`tfile`ttarget`texit`tverdict`tseconds`tmatched line")
foreach ($r in $verdicts) { $lines.Add("$($r.Name)`t$($r.File)`t$($r.Target)`t$($r.Exit)`t$($r.Verdict)`t$($r.Seconds)`t$($r.Line)") }
# Leave bin\Debug holding the unmutated build.
$cleanBuild = 'skipped (restore failed)'
if (-not $restoreBroken) {
    Write-Host ''
    Write-Host 'Rebuilding the clean tree...'
    $e = Invoke-Build 'clean-rebuild'
    $cleanBuild = if ($e -eq 0) { 'PASS' } else { "FAIL exit=$e (see logs\clean-rebuild.build.log)" }
}
$lines.Add("clean rebuild: $cleanBuild")
[IO.File]::WriteAllLines($VerdictPath, $lines)
Write-Host ''
$lines | ForEach-Object { Write-Host $_ }
if ($restoreBroken) { exit 2 }
if (-not $baselineOk -or @($verdicts | Where-Object { $_.Verdict -ne 'PROOF' }).Count -gt 0) { exit 1 }
exit 0
