param(
    [string]$UnityEditor,
    [string]$ProjectDirectory
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (-not $UnityEditor) {
    $editors = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $version = Get-ChildItem -LiteralPath $editors -Directory | Where-Object Name -Like '2022.3.*' | Sort-Object { [version]($_.Name -replace '[a-z]', '.') } -Descending | Select-Object -First 1
    if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
    $UnityEditor = Join-Path $version.FullName 'Editor/Unity.exe'
}
if ([IO.Path]::GetFileName($UnityEditor) -ne 'Unity.exe' -or -not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) { throw "-UnityEditor must be an existing Unity 2022.3 Unity.exe, got '$UnityEditor'." }
if (-not $ProjectDirectory) {
    $artifactsRoot = (& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $artifactsRoot) { throw 'Could not resolve the external artifacts root.' }
    $ProjectDirectory = Join-Path $artifactsRoot 'pest-control-volume/project'
}
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
if ($ProjectDirectory -ieq $repoRoot -or $ProjectDirectory.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The Unity project must be outside the worktree. Pass an external -ProjectDirectory.'
}
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
foreach ($folder in @($editorRoot, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.physics":"1.0.0","com.unity.modules.ai":"1.0.0"}}')
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Contracts/PestControl/PestControlCageSite.cs') -Destination $editorRoot
foreach ($source in @('GameStubs.cs', 'EditorChecks.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $editorRoot
}
$logPath = [IO.Path]::GetFullPath((Join-Path $ProjectDirectory '../unity.log'))
$resultPath = Join-Path $ProjectDirectory 'results.txt'
if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
$process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'PestControlVolumeChecks.Run', '-logFile', ('"' + $logPath + '"')) -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(600000)) {
    $process.Kill()
    throw "Unity pest control volume checks timed out after 10 minutes. See $logPath"
}
if (-not (Test-Path -LiteralPath $resultPath)) { throw "Unity pest control volume checks produced no results.txt. See $logPath" }
$results = [IO.File]::ReadAllLines($resultPath)
$results | Write-Output
if ($process.ExitCode -ne 0 -or $results -notcontains 'PEST CONTROL VOLUME CHECKS COMPLETE' -or $results -notcontains 'Failures: 0') {
    throw "Unity pest control volume checks failed or did not finish. See $logPath"
}
exit 0
