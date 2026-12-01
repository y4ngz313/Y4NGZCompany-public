# #1702 S14: the production Whistleblower driver, loader, rig asset names and fugitive policy, compiled alone in an
# isolated Unity 2022.3.9f1 project and run in play mode WITH graphics against the real y4ngz-whistleblower.bundle
# (WhistleblowerDriverChecks.cs, rows R1-R11). Passes only when Unity exits 0 and results.txt ends with
# "WhistleblowerDriverChecks PASS". The project and the evidence live under the external artifacts root.
param(
    [string]$UnityEditor,
    [string]$ProjectDirectory,
    [string]$BundlePath,
    [string]$EvidenceDirectory,
    [int]$TimeoutMinutes = 20
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$requiredVersion = '2022.3.9f1'

# The bundle was built by 2022.3.9f1; a newer 2022.3 editor is not this proof.
if (-not $UnityEditor) { $UnityEditor = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$requiredVersion/Editor/Unity.exe" }
if ([IO.Path]::GetFileName($UnityEditor) -ne 'Unity.exe' -or -not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) {
    throw "Pass -UnityEditor pointing to the Unity $requiredVersion Unity.exe (not found: '$UnityEditor')."
}
$folderVersion = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
$productVersion = (Get-Item -LiteralPath $UnityEditor).VersionInfo.ProductVersion
if ($folderVersion -ne $requiredVersion -and -not ("$productVersion".StartsWith($requiredVersion))) {
    throw "-UnityEditor must be Unity $requiredVersion, got '$UnityEditor' (product version '$productVersion')."
}
Write-Host "Unity editor: $UnityEditor"

function Test-InsideWorktree([string]$Path) {
    return $Path -ieq $repoRoot -or $Path.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}
if (-not $ProjectDirectory -or -not $EvidenceDirectory) {
    $artifactsRoot = (& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $artifactsRoot) { throw 'Could not resolve the external artifacts root.' }
    if (-not $ProjectDirectory) { $ProjectDirectory = Join-Path $artifactsRoot 'scratch/whistleblower-driver-checks' }
    if (-not $EvidenceDirectory) { $EvidenceDirectory = Join-Path $artifactsRoot 'evidence/whistleblower-driver' }
}
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
if (Test-InsideWorktree $ProjectDirectory) { throw 'The Unity project must be outside the worktree. Pass an external -ProjectDirectory.' }
if (Test-InsideWorktree $EvidenceDirectory) { throw 'The evidence must be outside the worktree. Pass an external -EvidenceDirectory.' }

if (-not $BundlePath) { $BundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-whistleblower.bundle' }
# Unity resolves a relative path against the project, not this shell, so pass every input absolute.
$BundlePath = (Resolve-Path -LiteralPath $BundlePath).Path
$shaPath = (Resolve-Path -LiteralPath (Join-Path $repoRoot 'runtime-assets/y4ngz-whistleblower.bundle.sha256')).Path
$posesPath = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'review-poses.json')).Path

# Fresh sources every run: a file this tree deleted never compiles here. A file copied back keeps its .meta (GUID).
function Clear-OwnedSources([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Force | Where-Object { $_.PSIsContainer -or $_.Extension -ne '.meta' } | Remove-Item -Recurse -Force
}
function Remove-OrphanMeta([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Filter '*.meta' -File -Force |
        Where-Object { -not (Test-Path -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 5)) } | Remove-Item -Force
}
$productionRoot = Join-Path $ProjectDirectory 'Assets/Production'
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
foreach ($folder in @($productionRoot, $editorRoot, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'), $EvidenceDirectory)) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
Clear-OwnedSources $productionRoot
Clear-OwnedSources $editorRoot
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $requiredVersion`n")
# The prefab carries only Transform, Animator, SkinnedMeshRenderer, MeshFilter and MeshRenderer; the fixture needs
# AssetBundle, EncodeToPNG and JsonUtility.
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.animation":"1.0.0","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.jsonserialize":"1.0.0"}}')
# No ContractAssetLoader: a driver still reading the Mixamo clips does not compile (FAIL COMPILE below).
foreach ($source in @('WhistleblowerAnimationDriver.cs', 'WhistleblowerVisualAssets.cs', 'WhistleblowerVanillaRigAssets.cs', 'WhistleblowerFugitivePolicy.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Contracts/Whistleblower/$source") -Destination $productionRoot
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FixtureStubs.cs') -Destination $productionRoot
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WhistleblowerDriverChecks.cs') -Destination $editorRoot
Remove-OrphanMeta $productionRoot
Remove-OrphanMeta $editorRoot

$logPath = Join-Path $EvidenceDirectory 'unity.log'
$resultPath = Join-Path $EvidenceDirectory 'results.txt'
foreach ($old in @($logPath, $resultPath, (Join-Path $EvidenceDirectory 'fidelity-summary.json'))) {
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
}
$framesFolder = Join-Path $EvidenceDirectory 'frames'
if (Test-Path -LiteralPath $framesFolder) { Get-ChildItem -LiteralPath $framesFolder -Filter '*_driver.png' -File | Remove-Item -Force }

# With graphics (the grabs render) and without -quit (it can exit before the play-mode rows run).
$arguments = @(
    '-batchmode', '-projectPath', ('"' + $ProjectDirectory + '"'),
    '-executeMethod', 'WhistleblowerDriverChecks.Start',
    '-wbBundle', ('"' + $BundlePath + '"'),
    '-wbSha', ('"' + $shaPath + '"'),
    '-wbPoses', ('"' + $posesPath + '"'),
    '-wbEvidence', ('"' + $EvidenceDirectory + '"'),
    '-logFile', ('"' + $logPath + '"')
)
$process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
# Cache the handle so ExitCode is readable after the process ends.
$null = $process.Handle
$deadline = [DateTime]::UtcNow.AddMinutes($TimeoutMinutes)
$timedOut = $false
while (-not $process.WaitForExit(1000)) {
    if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); $timedOut = $true; break }
}

$compileErrors = @()
if (Test-Path -LiteralPath $logPath) {
    $compileErrors = @(Select-String -LiteralPath $logPath -Pattern 'error CS\d{4}' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
}
if ($compileErrors.Count -gt 0) {
    $first = $compileErrors | Select-Object -First 10
    $first | ForEach-Object { Write-Host $_ }
    throw "FAIL COMPILE: $($first -join ' | '). See $logPath"
}
if (Test-Path -LiteralPath $resultPath) { Get-Content -LiteralPath $resultPath }
if ($timedOut) { throw "WhistleblowerDriverChecks timed out after $TimeoutMinutes minutes. See $logPath" }
$last = if (Test-Path -LiteralPath $resultPath) { @(Get-Content -LiteralPath $resultPath | Where-Object { $_.Trim() }) | Select-Object -Last 1 } else { $null }
if ($process.ExitCode -ne 0 -or -not $last -or -not $last.StartsWith('WhistleblowerDriverChecks PASS')) {
    if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Tail 40 }
    throw "WhistleblowerDriverChecks failed (exit $($process.ExitCode)). Evidence: $EvidenceDirectory; log: $logPath"
}
Write-Host "Evidence: $EvidenceDirectory"
exit 0
