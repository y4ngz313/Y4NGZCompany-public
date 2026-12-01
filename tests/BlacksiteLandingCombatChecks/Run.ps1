param(
    [string]$UnityEditor,
    [string]$ProjectDirectory,
    [string]$MoonAssetRoot,
    [string]$BundlePath,
    [string]$ContractsBundlePath,
    [string]$NavigationSettingsPath,
    [ValidateSet('All', 'Cargo', 'Rappel', 'Landing')][string]$Check = 'All'
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
# #1027: Unity Hub folder names sort as text, so a plain Sort-Object Name puts 2022.3.9f1 above
# 2022.3.62f2. Parse the 2022.3.<patch>f<build> pair and order it numerically instead.
function Resolve-BlacksiteUnityEditor {
    param([string]$EditorRoot = (Join-Path $env:ProgramFiles 'Unity/Hub/Editor'))
    if (-not (Test-Path -LiteralPath $EditorRoot)) { return $null }
    return Get-ChildItem -LiteralPath $EditorRoot -Directory |
        ForEach-Object { if ($_.Name -match '^2022\.3\.(\d+)f(\d+)$') { [pscustomobject]@{ Directory = $_; Patch = [int]$Matches[1]; Build = [int]$Matches[2] } } } |
        Sort-Object Patch, Build -Descending |
        Select-Object -First 1
}
if (-not $UnityEditor) {
    $version = Resolve-BlacksiteUnityEditor
    if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
    $UnityEditor = Join-Path $version.Directory.FullName 'Editor/Unity.exe'
}
Write-Host "Unity editor: $UnityEditor"
if (-not $ProjectDirectory) { $ProjectDirectory = Join-Path $repoRoot 'artifacts/blacksite-landing-combat-physics' }
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
if (-not $BundlePath) { $BundlePath = Join-Path $repoRoot 'runtime-assets/blacksite-ship.bundle' }
# #874: the cargo layout checks measure the real crate footprint from the contracts bundle.
if (-not $ContractsBundlePath) { $ContractsBundlePath = Join-Path $repoRoot 'runtime-assets/lgucontracts.bundle' }
# Unity resolves a relative path against the project, not this shell, so pass it absolute.
$BundlePath = (Resolve-Path -LiteralPath $BundlePath).Path
$ContractsBundlePath = (Resolve-Path -LiteralPath $ContractsBundlePath).Path
# #1342: the shared fixture is reused by every worktree and branch. Each run replaces Assets/Editor with
# exactly this tree's sources, so a check file another branch added (or this branch deleted) never
# compiles here. A file copied back keeps its .meta (GUID).
function Clear-OwnedSources([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Force | Where-Object { $_.PSIsContainer -or $_.Extension -ne '.meta' } | Remove-Item -Recurse -Force
}
function Remove-OrphanMeta([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Filter '*.meta' -File -Force |
        Where-Object { -not (Test-Path -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 5)) } | Remove-Item -Force
}
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
foreach ($folder in @($editorRoot, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
Clear-OwnedSources $editorRoot
if ($NavigationSettingsPath) {
    Copy-Item -LiteralPath $NavigationSettingsPath -Destination (Join-Path $ProjectDirectory 'ProjectSettings/NavMeshAreas.asset')
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.physics":"1.0.0","com.unity.modules.ai":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.terrain":"1.0.0","com.unity.modules.terrainphysics":"1.0.0"}}')
# #1233 S7: BlacksiteFlightCorridor.cs is the corridor sweep every accepted pose carries.
foreach ($source in @('BlacksiteRappelGeometry.cs','BlacksiteWorldLadder.cs','BlacksiteWorldLadderMotor.cs','BlacksiteWorldLadderColumn.cs','BlacksiteBodyCollision.cs','BlacksiteLandingGeometry.cs','BlacksiteFlightCorridor.cs','BlacksiteLandingSearch.cs','BlacksiteLandingApproach.cs','BlacksiteEntrancePolicy.cs','BlacksiteBoardingGeometry.cs','BlacksitePhysicalStep.cs','BlacksiteShipNavigation.cs','BlacksitePassageQueue.cs','BlacksiteHullBlockers.cs','BlacksiteShotgunTrace.cs','BlacksiteLandingGearPolicy.cs','BlacksiteLandingAccess.cs','BlacksiteTraversalPresentation.cs','BlacksiteCargoLayout.cs','BlacksiteCargoLayout.Lanes.cs','BlacksiteDeploymentPolicy.cs','BlacksiteRaidJob.cs','BlacksiteGroundRouteFollower.cs','BlacksiteArrivalPolicy.cs','BlacksiteMotionPolicy.cs','BlacksiteRecoveryLadder.cs','BlacksiteMotionResult.cs','BlacksiteResourceLease.cs','BlacksiteResourceLane.cs','BlacksiteResourceBroker.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/$source") -Destination $editorRoot
}
# #1788 S2: the search's cached candidate and repeat-visit job share the dependency-free JSON store.
foreach ($source in @('BlacksiteLandingPlacementCache.cs','BlacksiteLandingPlacementJob.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/$source") -Destination $editorRoot
}
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCore/Core/Y4NGZJson.cs') -Destination $editorRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/_Shared/EnemyBodyCollision.cs') -Destination $editorRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/_Shared/MoonContractTimingScope.cs') -Destination $editorRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/_Shared/PlanGeometry.cs') -Destination $editorRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/BlacksiteRetrieval/BlacksiteObjectivePolicy.cs') -Destination $editorRoot
# #1305 K2: the policy's release decision reads the cart refusal's blocker kind (PayloadCartBlockerKind).
Copy-Item -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Contracts/Payload/PayloadCartBlocker.cs') -Destination $editorRoot
# #1271 S2: the objective policy's stand and counter predicates read the route reach and the close cause (both Unity-free).
# #1305 G1: the reach is the route service's verdict (BlacksiteReachability.Verdict.cs).
foreach ($source in @('BlacksiteReachability.Verdict.cs','BlacksiteObjectiveCloseCause.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/$source") -Destination $editorRoot
}
# #1305 G1: the landing, ship and cargo proofs ask the route service's Walk. This project has no game assemblies, so the
# walk is the navmesh's own answer judged by the production verdict; the refused-link, car and flood rules it adds read
# a member, the round's car and the weather, none of which exist here.
[IO.File]::WriteAllText((Join-Path $editorRoot 'FixtureReachability.cs'), 'using UnityEngine; using UnityEngine.AI; namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { internal readonly struct BlacksiteTraveller { internal readonly int AreaMask; internal readonly bool Outside; private BlacksiteTraveller(bool outside, int areaMask) { Outside = outside; AreaMask = areaMask; } internal static BlacksiteTraveller Soldier(bool outside, int areaMask = BlacksiteReachability.SoldierAreaMask) => new BlacksiteTraveller(outside, areaMask); } internal static partial class BlacksiteReachability { private static readonly Vector3[] Corners = new Vector3[MaxJudgedCorners]; private static readonly BlacksiteRouteLeg[] Legs = new BlacksiteRouteLeg[MaxJudgedCorners]; internal static BlacksiteRouteVerdict Walk(in BlacksiteTraveller traveller, Vector3 from, Vector3 to, NavMeshPath path = null) { if (path == null) path = new NavMeshPath(); path.ClearCorners(); if (!NavMesh.CalculatePath(from, to, traveller.AreaMask, path) || path.status == NavMeshPathStatus.PathInvalid) return BlacksiteRouteVerdict.Unsupported(BlacksiteRouteGap.NoPath); int count = path.GetCornersNonAlloc(Corners), legs = 0; for (int i = count > 1 ? 1 : 0; i < count; i++) { Vector3 a = Corners[i > 0 ? i - 1 : 0], b = Corners[i]; Legs[legs++] = new BlacksiteRouteLeg(a.x, a.y, a.z, b.x, b.y, b.z); } return BlacksiteRouteVerdict.Judge(Legs, legs, JudgedWhole(path.status == NavMeshPathStatus.PathComplete, count), to.x, to.y, to.z); } } }')
# #874 Q6: BlacksiteDeploymentPolicy.GuardLeash forwards to the Unity-free patrol policy.
# #874 S5: whose pace reads the stroll from the Unity-free locomotion speed table.
foreach ($source in @('BlacksitePatrolPolicy.cs','BlacksitePatrolPolicy.Duty.cs','BlacksiteLocomotionSpeedTable.cs')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/$source") -Destination $editorRoot
}
# #990: BlacksitePhysicalStep.IsSquadBody (added by 0076b398 for #978) asks a collider whether it
# belongs to a Blacksite soldier, and this extracted project carries no game assemblies, so the
# real actor cannot be copied in. Only the TYPE is needed - GetComponentInParent<T>() requires a
# Component and nothing here reads a member - so the fixture supplies the smallest one that
# compiles, exactly as RunNative.ps1 supplies its own FixtureActors stubs.
[IO.File]::WriteAllText((Join-Path $editorRoot 'FixtureBlacksiteSoldierAI.cs'), 'namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { public class BlacksiteSoldierAI : UnityEngine.MonoBehaviour {} }')
# #874 S1 added BlacksitePhysicalStep.IsCartPushedBy, which asks a collider for the cart controller
# and whether this soldier pushes it; the same smallest-type rule applies (nothing here reads a cart).
[IO.File]::WriteAllText((Join-Path $editorRoot 'FixturePayloadCartController.cs'), 'namespace Y4NGZCompany.Contracts.Payload { public class PayloadCartController : UnityEngine.MonoBehaviour { public bool IsPushedBy(Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI soldier) => false; } }')
[IO.File]::WriteAllText((Join-Path $editorRoot 'FixtureHitchTracer.cs'), '/* #1305: physical-step queries count into the hitch tracer; nothing here traces. */ namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { internal static class BlacksiteHitchTracer { internal static void CountPhysicsQuery() {} } }')
# The physical-step gate uses this production predicate, not the dynamic carving component.
# Supply only the two game-owned marker types absent from the extracted geometry project.
$clutterSource = Get-Content -LiteralPath (Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/BlacksiteRetrieval/BlacksiteClutterObstacle.cs') -Raw
$staticGeometry = [regex]::Match($clutterSource, 'internal static bool IsStaticLevelGeometry\(Collider source\)[\s\S]+?;').Value
if (-not $staticGeometry) { throw 'Production static-geometry predicate was not found.' }
[IO.File]::WriteAllText((Join-Path $editorRoot 'FixtureStaticGeometry.cs'), "using UnityEngine; public class GrabbableObject : MonoBehaviour {} namespace DunGen { public class Tile : MonoBehaviour {} } namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { internal static class BlacksiteClutterObstacle { $staticGeometry } }")
foreach ($source in @('RappelChecks.cs','EditorChecks.cs','WorldLadderChecks.cs','LandingSearchChecks.cs','LandingJudgeChecks.cs','MoonChecks.cs','TouchdownChecks.cs','VowTouchdownChecks.cs','CargoLayoutChecks.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $editorRoot
}
Remove-OrphanMeta $editorRoot
if ($MoonAssetRoot) {
    python (Join-Path $PSScriptRoot 'PrepareMoonScenes.py') $MoonAssetRoot (Join-Path $ProjectDirectory 'Assets/Moons')
    if ($LASTEXITCODE -ne 0) { throw 'Moon fixture preparation failed.' }
}
$logPath = Join-Path $ProjectDirectory 'unity.log'
$resultPath = Join-Path $ProjectDirectory 'results.txt'
foreach($oldResult in @($resultPath,(Join-Path $ProjectDirectory 'moon-results.txt'))) { if(Test-Path -LiteralPath $oldResult){Remove-Item -LiteralPath $oldResult} }
$process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteLandingCombatChecks.Run', '-blacksiteCheck', $Check, '-blacksiteBundlePath', ('"' + $BundlePath + '"'), '-blacksiteContractsBundlePath', ('"' + $ContractsBundlePath + '"'), '-logFile', ('"' + $logPath + '"')) -WindowStyle Hidden -PassThru
$deadline = [DateTime]::UtcNow.AddMinutes(10)
while (-not $process.WaitForExit(1000)) {
    if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Blacksite Unity checks timed out. See $logPath" }
}
if (Test-Path -LiteralPath $resultPath) { Get-Content -LiteralPath $resultPath }
Select-String -LiteralPath $logPath -Pattern '^UNRESOLVED' | ForEach-Object { Write-Warning $_.Line }
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $resultPath)) {
    Get-Content -LiteralPath $logPath -Tail 40
    throw "Blacksite Unity checks failed. See $logPath"
}
if ($Check -eq 'Cargo') {
    if (-not (Select-String -LiteralPath $resultPath -SimpleMatch 'PASS Blacksite cargo layout checks:' -Quiet)) {
        throw "Focused cargo checks returned no cargo result marker. See $logPath"
    }
    exit 0
}
if ($Check -eq 'Rappel') {
    if (-not (Select-String -LiteralPath $resultPath -SimpleMatch 'PASS Blacksite cable geometry checks' -Quiet)) {
        throw "Focused rappel checks returned no cable result marker. See $logPath"
    }
    exit 0
}
if ($Check -eq 'Landing' -and -not (Select-String -LiteralPath $resultPath -SimpleMatch 'PASS Blacksite landing judge rows:' -Quiet)) {
    throw "Focused landing checks returned no landing judge marker. See $logPath"
}


# The accepted-before-landing route must survive actual player-loop obstacle carving. Not part of
# -Check Landing, which runs the landing judge rows and the two per-moon loops only.
if ($Check -ne 'Landing') {
    $touchdownLog = Join-Path $ProjectDirectory 'touchdown.log'
    $touchdownResult = Join-Path $ProjectDirectory 'touchdown-results.txt'
    if (Test-Path -LiteralPath $touchdownResult) { Remove-Item -LiteralPath $touchdownResult }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteTouchdownChecks.Run', '-blacksiteBundlePath', ('"' + $BundlePath + '"'), '-logFile', ('"' + $touchdownLog + '"')) -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddMinutes(2)
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Touchdown carving checks timed out. See $touchdownLog" }
    }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $touchdownResult)) {
        Get-Content -LiteralPath $touchdownLog -Tail 40
        throw "Touchdown carving checks failed. See $touchdownLog"
    }
    Get-Content -LiteralPath $touchdownResult
}


# #1305: the landing judge, per cached moon (Titan and Landslide need the _fixtures\landing-moons scenes; a
# moon whose scene is absent is skipped). Every moon must seal a plan, so each also runs the
# touchdown loop below. Both loops report every moon and fail the run at the end.
$moons = @('Level2Assurance','Level1Experimentation','Level3Vow','Level10Adamance','Level5Rend','Level8Titan','Landslide')
$moonFailures = @()
foreach ($moon in $moons) {
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectDirectory "Assets/Moons/$moon.unity"))) { continue }
    $moonLog = Join-Path $ProjectDirectory "$moon-judge.log"
    $moonResult = Join-Path $ProjectDirectory "$moon-judge-results.txt"
    if (Test-Path -LiteralPath $moonResult) { Remove-Item -LiteralPath $moonResult }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteLandingJudgeChecks.Run', '-blacksiteMoon', $moon, '-blacksiteBundlePath', ('"' + $BundlePath + '"'), '-logFile', ('"' + $moonLog + '"')) -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddMinutes(20); $timedOut = $false
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); $timedOut = $true; break }
    }
    Select-String -LiteralPath $moonLog -Pattern '^(JUDGE|ASYNC SEARCH|BUDGET|ENTRANCE|CORRIDOR|HANDOFF|REPLAY|\[UAT\]\[Landing\])' | ForEach-Object { $_.Line }
    if ($timedOut -or $process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $moonResult)) { $moonFailures += "$moon landing judge checks failed$(if ($timedOut) { ' (timed out)' }). See $moonLog"; continue }
    Get-Content -LiteralPath $moonResult
}


foreach ($moon in $moons) {
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectDirectory "Assets/Moons/$moon.unity"))) { continue }
    $moonLog = Join-Path $ProjectDirectory "$moon-touchdown.log"
    $moonResult = Join-Path $ProjectDirectory "$moon-touchdown-results.txt"
    if (Test-Path -LiteralPath $moonResult) { Remove-Item -LiteralPath $moonResult }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode', '-nographics', '-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteVowTouchdownChecks.Run', '-blacksiteMoon', $moon, '-blacksiteBundlePath', ('"' + $BundlePath + '"'), '-logFile', ('"' + $moonLog + '"')) -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddMinutes(10); $timedOut = $false
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); $timedOut = $true; break }
    }
    Select-String -LiteralPath $moonLog -Pattern '^(ASYNC SEARCH|TOUCHDOWN PROOF|PASS )' | ForEach-Object { $_.Line }
    if ($timedOut -or $process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $moonResult)) { $moonFailures += "$moon touchdown checks failed$(if ($timedOut) { ' (timed out)' }). See $moonLog"; continue }
    Get-Content -LiteralPath $moonResult
}
if ($moonFailures.Count -gt 0) { throw ($moonFailures -join [Environment]::NewLine) }
