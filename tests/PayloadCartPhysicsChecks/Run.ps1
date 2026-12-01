param(
    [string]$UnityEditor,
    [string]$ProjectDirectory
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (-not $UnityEditor) {
    $editors = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $version = Get-ChildItem -LiteralPath $editors -Directory | Where-Object Name -Like '2022.3.*' | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
    $UnityEditor = Join-Path $version.FullName 'Editor/Unity.exe'
}
if ([IO.Path]::GetFileName($UnityEditor) -ne 'Unity.exe' -or -not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) { throw "-UnityEditor must be an existing Unity 2022.3 Unity.exe, got '$UnityEditor'. This suite takes no assembly argument: run it without -Arguments." }
if (-not $ProjectDirectory) { $ProjectDirectory = Join-Path $repoRoot 'artifacts/payload-cart-physics' }
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
foreach ($folder in @($editorRoot, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.physics":"1.0.0"}}')
foreach ($source in @('PayloadCartController.Motion.cs', 'PayloadCartController.MagnetDock.cs', 'PayloadCartMotionMath.cs', 'PayloadCartGroundSampler.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Contracts/Payload/$source") -Destination $editorRoot
}
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/BlacksiteRetrieval/BlacksiteDiagnosticFormat.cs') -Destination $editorRoot
foreach ($source in @('GameStubs.cs', 'EditorChecks.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $editorRoot
}
$logPath = Join-Path $ProjectDirectory 'unity.log'
$resultPath = Join-Path $ProjectDirectory 'results.txt'
if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
$process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'PayloadCartPhysicsChecks.Run', '-logFile', ('"' + $logPath + '"')) -WindowStyle Hidden -PassThru
$deadline = [DateTime]::UtcNow.AddMinutes(5)
while (-not $process.WaitForExit(1000)) {
    if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Unity physics checks timed out. See $logPath" }
}
if (Test-Path -LiteralPath $resultPath) { Get-Content -LiteralPath $resultPath }
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $resultPath)) {
    Get-Content -LiteralPath $logPath -Tail 40
    throw "Unity physics checks failed. See $logPath"
}
