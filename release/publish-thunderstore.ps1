<#
.SYNOPSIS
    Re-package one Y4NGZCompany package and upload it to Thunderstore.
.DESCRIPTION
    One command for the whole upload path of a package. Each step refuses with exit 1
    before anything is staged:

      1. The working tree is clean. Paths under .claude/skills/ are ignored: bootstrap
         rewrites them in every worktree and no package ships them.
      2. `git fetch origin`, then HEAD is an ancestor of origin/main.
      3. release/check-release-state.ps1 passes (exit 1 or 3 refuses; exit 2 means live
         data was unavailable, which is never a pass), the package is one of its rows, and
         the row has no `pin ... above live` warning (upload that dependency first).

    Then it stages the package through release/stage-all.ps1 into the `releases` folder
    of the session's artifacts root, calls .agents/scripts/thunderstore-upload.ps1 on the
    zip and, only after a real upload exits 0, stages the public mirror in report mode
    (release/sync-public-mirrors.ps1 without -Commit or -Push) and prints the commands
    that record and publish it. -Push needs a push grant and Lawson's approval on the
    release issue; this script never passes -Commit or -Push. With -DryRun the uploader
    runs its checks without a write request and the mirror command is printed, not run.
    A real upload needs the publish grant for this package and version and the token
    file; see the thunderstore-upload skill.
.PARAMETER Package
    The Thunderstore package name, for example Y4NGZCore or ShipSystems. The stage name
    that release/stage-all.ps1 uses (Y4NGZShipSystems for ShipSystems) is read from the
    release-state table.
.PARAMETER DryRun
    Passed to the uploader: every check runs and no write request is sent.
.PARAMETER ApiBaseUri
    Passed to the uploader when given.
.PARAMETER TokenPath
    Passed to the uploader when given.
.PARAMETER PollTimeoutSec
    Passed to the uploader when given.
.PARAMETER PollIntervalSec
    Passed to the uploader when given.
.NOTES
    Exit codes: 0 uploaded and the mirror staged (or a dry run that passed), 1 refused
    or staging failed before any upload, 2 live data or origin unavailable, the upload
    failed, or the mirror stage failed after a successful upload.
.EXAMPLE
    powershell -NoProfile -File release/publish-thunderstore.ps1 -Package Y4NGZCore -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [switch]$DryRun,
    [string]$ApiBaseUri,
    [string]$TokenPath,
    [int]$PollTimeoutSec,
    [int]$PollIntervalSec
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

# Public mirror target (release/sync-public-mirrors.ps1 $mirrors) by stage name
# (release/stage-all.ps1 $PackageDefinitions). Y4NGZCore and Y4NGZUI have no mirror of
# their own: their projects sit under src/, which the Company mirror exports whole.
$mirrorTargets = @{
    Contracted       = 'Contracted'
    Y4NGZShipSystems = 'ShipSystems'
    MonitorTakeover  = 'MonitorTakeover'
    LethalCCTV       = 'LethalCCTV'
    BloodVFX         = 'BloodVFX'
    Y4NGZCore        = 'Company'
    Y4NGZUI          = 'Company'
}

function Stop-Chain([int]$Code, [string]$Message) {
    Write-Host $Message
    exit $Code
}

function Invoke-Git([string[]]$Arguments) {
    # Windows PowerShell 5.1 turns redirected native stderr into error records that
    # terminate under Stop; run git under Continue and judge $script:GitExit.
    $ErrorActionPreference = 'Continue'
    $output = @(& git -C $repoRoot -c core.quotepath=off @Arguments 2>&1)
    $script:GitExit = $LASTEXITCODE
    return @($output | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" })
}

function Invoke-Child([string]$Script, [string[]]$Arguments) {
    # Runs a script in its own PowerShell, echoes its output and returns its exit code;
    # the lines stay in $script:ChildOutput.
    $ErrorActionPreference = 'Continue'
    $script:ChildOutput = @(& powershell -NoProfile -ExecutionPolicy Bypass -File $Script @Arguments 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    foreach ($line in $script:ChildOutput) { Write-Host $line }
    return $code
}

# 1. Clean tree.
$status = Invoke-Git @('status', '--porcelain', '--untracked-files=all')
if ($script:GitExit -ne 0) { Stop-Chain 1 'REFUSED: git status failed.' }
$dirty = @($status | Where-Object {
        $line = $_
        @($line.Substring(3) -split ' -> ' | ForEach-Object { $_.Trim('"') } | Where-Object { -not $_.StartsWith('.claude/skills/') }).Count -gt 0
    })
if ($dirty.Count -gt 0) {
    Stop-Chain 1 ("REFUSED: the working tree is not clean ($($dirty.Count) path(s) outside .claude/skills/):`n" + (($dirty | Select-Object -First 20 | ForEach-Object { "  $_" }) -join "`n"))
}

# 2. HEAD is on origin/main.
Invoke-Git @('fetch', '--quiet', 'origin') | Out-Null
if ($script:GitExit -ne 0) { Stop-Chain 2 'UNAVAILABLE: git fetch origin failed; cannot prove HEAD is on origin/main.' }
Invoke-Git @('merge-base', '--is-ancestor', 'HEAD', 'origin/main') | Out-Null
if ($script:GitExit -ne 0) { Stop-Chain 1 'REFUSED: HEAD is not an ancestor of origin/main; merge the release PR and upload from the merged commit.' }
$head = @(Invoke-Git @('rev-parse', 'HEAD'))[0].Trim()

# 3. Release state.
$stateCode = Invoke-Child (Join-Path $repoRoot 'release/check-release-state.ps1') @()
if ($stateCode -eq 2) { Stop-Chain 2 'UNAVAILABLE: release/check-release-state.ps1 exited 2: live data unavailable is never a pass.' }
if ($stateCode -ne 0) { Stop-Chain 1 "REFUSED: release/check-release-state.ps1 exited $stateCode." }
$rowPattern = '^(?<label>\S.*?)\s+\|\s+(?<local>\d+\.\d+\.\d+)\s+\|\s+\S+\s+\|\s+\S+\s+\|\s+.+?\s+\|\s+(?:PASS|WARN|FAIL|UNKNOWN)\s*$'
$row = $null
$known = @()
foreach ($line in $script:ChildOutput) {
    $match = [regex]::Match($line, $rowPattern)
    if (-not $match.Success) { continue }
    $label = $match.Groups['label'].Value
    $labelMatch = [regex]::Match($label, '^(?<key>\S+)(?: \((?<name>[^)]+)\))?$')
    if (-not $labelMatch.Success) { continue }
    $name = if ($labelMatch.Groups['name'].Success) { $labelMatch.Groups['name'].Value } else { $labelMatch.Groups['key'].Value }
    $known += $name
    if (-not $row -and $name -ceq $Package) {
        $row = [pscustomobject]@{ Label = $label; Key = $labelMatch.Groups['key'].Value; Local = $match.Groups['local'].Value }
    }
}
if (-not $row) { Stop-Chain 1 "REFUSED: '$Package' is not a package of this repository's release state (known: $($known -join ', '))." }
$pinWarning = @($script:ChildOutput | Where-Object { $_.StartsWith("WARN $($row.Label): pin ") })
if ($pinWarning.Count -gt 0) { Stop-Chain 1 "REFUSED: upload the pinned dependency first. $($pinWarning[0])" }
$version = $row.Local
Write-Host "chain: $Package $version (stage name $($row.Key)) at $head"

# 4. Stage.
$artifactsRoot = ([string](& (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1)).Trim()
$outputDir = Join-Path $artifactsRoot 'releases'
$zipPath = Join-Path (Join-Path $outputDir $row.Key) "Y4NGZ313-$Package-$version.zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
$stageCode = Invoke-Child (Join-Path $repoRoot 'release/stage-all.ps1') @('-Package', $row.Key, '-OutputDir', $outputDir)
if ($stageCode -ne 0) { Stop-Chain 1 "REFUSED: release/stage-all.ps1 exited $stageCode; nothing was uploaded." }
if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) { Stop-Chain 1 "REFUSED: staging produced no $zipPath; nothing was uploaded." }

# 5. Upload.
$uploadArguments = @('-ZipPath', $zipPath, '-Name', $Package, '-Version', $version, '-Commit', $head, '-RepoRoot', $repoRoot)
if ($DryRun) { $uploadArguments += '-DryRun' }
foreach ($name in 'ApiBaseUri', 'TokenPath', 'PollTimeoutSec', 'PollIntervalSec') {
    if ($PSBoundParameters.ContainsKey($name)) { $uploadArguments += @("-$name", [string]$PSBoundParameters[$name]) }
}
$uploadCode = Invoke-Child (Join-Path $repoRoot '.agents/scripts/thunderstore-upload.ps1') $uploadArguments
if ($uploadCode -ne 0) { exit $uploadCode }

# 6. Mirror.
if (-not $mirrorTargets.ContainsKey($row.Key)) {
    Write-Host "chain: no public mirror for $Package."
    exit 0
}
$target = $mirrorTargets[$row.Key]
$mirrorArguments = @('-Package', $target, '-Ref', $head, '-Version', $version)
$mirrorCommand = "powershell -NoProfile -File release/sync-public-mirrors.ps1 -Package $target -Ref $head -Version $version"
if ($DryRun) {
    Write-Host "chain: dry run; after a real upload the mirror step runs: $mirrorCommand"
    exit 0
}
$mirrorCode = Invoke-Child (Join-Path $repoRoot 'release/sync-public-mirrors.ps1') $mirrorArguments
if ($mirrorCode -ne 0) { Stop-Chain 2 "UNAVAILABLE: the upload succeeded, but release/sync-public-mirrors.ps1 exited $mirrorCode; rerun it by hand: $mirrorCommand" }
Write-Host 'chain: uploaded; the mirror is staged only. Next, each on Lawson''s approval:'
Write-Host "  record: $mirrorCommand -Commit"
Write-Host "  publish: $mirrorCommand -Push   (needs a push grant and Lawson's approval on the release issue)"
exit 0
