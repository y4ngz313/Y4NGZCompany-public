# Worktree recipe (#1028): every bundle this runner hands Unity lives under runtime-assets/, which is
# gitignored, so a freshly created worktree under .worktrees/ has none of them. Before the first run
# either hard-link or copy the bundles in from the main tree
# (e.g. cmd /c mklink /H "<worktree>\runtime-assets\blacksite-ship.bundle" "<main>\runtime-assets\blacksite-ship.bundle"),
# or pass -ShipBundlePath / -ContractsBundlePath / -EquipmentBundlePath explicitly. Note that
# runtime-assets/blacksite-equipment.bundle in the main tree may be stale: the shipped equipment
# bundle is sha256 8c1cb036 (release/staging/Contracted/blacksite-equipment.bundle), so prefer
# pointing -EquipmentBundlePath at the shipped copy rather than assuming runtime-assets/ matches it.
param(
    [string]$UnityEditor,
    [string]$ProjectDirectory,
    [string]$CoreAssembly,
    [string]$CompanyAssembly,
    [string]$ShipBundlePath,
    [string]$ContractsBundlePath,
    [string]$EquipmentBundlePath,
    [string]$CongregationPropsBundlePath,
    # #1336 S6 (-Check SeraphimEye): the authored Seraphim sidecar (seraphim.prefab + seraphim.controller).
    [string]$SeraphimBundlePath,
    [ValidateSet('All', 'Witness', 'Raid', 'Motion', 'Patrol', 'Combat', 'Transport', 'CargoLanding', 'Doors', 'Entrance', 'Elevator', 'Parity', 'CartRoutes', 'CartRecovery', 'Hit', 'Body', 'Chant', 'SeraphimEye', 'MovingRifle', 'MeleeCadence', 'Continuity', 'Squad', 'Voice', 'Backup', 'Hazard', 'HazardMemory', 'PushGrip', 'PushJitter')][string]$Check = 'All',
    # #1219 F1 (-Check Hit only): where the victim-flash peak captures (monster, player) and the
    # 60 fps lit-frame timing are written. Default: <own artifacts>\flash-capture, outside the worktree.
    [string]$FlashCaptureDirectory,
    # #1305 E6 (-Check PushJitter only): where the per-scenario frame CSVs and the summary are written.
    # Default: <own artifacts>\push-jitter, outside the worktree.
    [string]$PushJitterDirectory,
    # #1271 S6: when set, BlacksitePresentationCapture (PresentationCapture.cs) writes review PNGs here
    # and the run keeps a graphics device (no -nographics). Point it under the artifacts root, never
    # inside the worktree. Unset, every capture call is a no-op and the run is unchanged.
    [string]$RenderDirectory,
    # #1219 F2 (-Check MovingRifle): -F2Baseline records the evidence without the moving-shot
    # assertion (run it with the C baseline's -CompanyAssembly/-CoreAssembly); -F2BaselineEvidence
    # names that record so the candidate's hit rate is compared per fps; -F2EvidencePath is where
    # this run writes its own record (default <ProjectDirectory>/f2-moving-rifle-evidence.txt) and,
    # beside it, the -uat.log trace blacksite-gait-tally reads.
    [switch]$F2Baseline,
    [string]$F2BaselineEvidence,
    [string]$F2EvidencePath,
    [string]$F2WeaponBundlePath,
    # #874 S0 (-Check Parity, and All): the ripped vanilla project the interior tiles are extracted
    # from (read-only; only collision/navigation geometry is copied into the Unity project), and the
    # Toystore interior bundle AtHallwayT and AtHallwayS load from. A missing source, Python or bundle
    # leaves those tiles UNRESOLVED instead of stopping the run.
    [string]$InteriorTileSource = 'C:\Unity\Projects\LethalModAssets_v2\AssetRipperOutput\ExportedProject\Assets',
    [string]$InteriorBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Magic_Wesley-WesleysInteriors/toystoreinterior.lethalbundle",
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExCoreDirectory = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Current/BepInEx/core"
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
# This checkout's artifacts folders: the own folder is the default home of every output this run writes
# outside the project, and -Fixture native the default project. From an export (not a Git checkout root)
# neither resolves, so the caller must pass the paths.
function Get-OwnArtifacts([string[]]$Extra = @()) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $path = [string](& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot @Extra 2>$null | Select-Object -Last 1) }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0 -or -not $path.Trim()) {
        throw "Cannot resolve the artifacts folder for $repoRoot (an export, not a Git checkout root?). Pass -ProjectDirectory, -FlashCaptureDirectory (-Check Hit) and -PushJitterDirectory (-Check PushJitter) explicitly."
    }
    return $path.Trim()
}
# Default project: the repo's shared native fixture (<artifacts>\<Repo>\_fixtures\native), locked below
# for this run. An explicit -ProjectDirectory is the caller's to lock (native-sweep locks its own).
$fixtureDefaulted = -not $ProjectDirectory
if ($fixtureDefaulted) { $ProjectDirectory = Get-OwnArtifacts @('-Fixture', 'native') }
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
# Files a run writes at the shared fixture's top level (results.txt, unity.log, evidence and -uat.log
# traces) are overwritten by the next run; when this script chose the fixture it also copies every
# top-level file written during the run into this checkout's own artifacts folder (native\<UTC>).
# A caller that passes -ProjectDirectory keeps its own evidence (native-sweep copies each runner's
# top-level files). The run's start time is taken once the lock is held, below.
if (-not $CoreAssembly) { $CoreAssembly = Join-Path $repoRoot 'src/Y4NGZCore/bin/Release/Y4NGZCore.dll' }
$CoreAssembly = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CoreAssembly)
if (-not (Test-Path -LiteralPath $CoreAssembly -PathType Leaf)) {
    throw "Matching Core dependency missing: $CoreAssembly. Build the owning project or pass -CoreAssembly from the candidate build."
}
if (-not $CompanyAssembly) { $CompanyAssembly = Join-Path $repoRoot 'src/Y4NGZCompany/bin/Release/Y4NGZCompany.dll' }
$CompanyAssembly = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CompanyAssembly)
if (-not (Test-Path -LiteralPath $CompanyAssembly -PathType Leaf)) {
    throw "Candidate Company assembly missing: $CompanyAssembly."
}
if (-not $ShipBundlePath) { $ShipBundlePath = Join-Path $repoRoot 'runtime-assets/blacksite-ship.bundle' }
# #1101: Unity's working directory is the generated project, so a relative bundle path that passes the
# Test-Path check below still fails inside the editor with "Unable to open archive file" and the run
# stops at 4 PASS. Resolve every supplied path against the caller's location before it reaches the
# command line.
foreach ($bundleParameter in 'ShipBundlePath', 'ContractsBundlePath', 'EquipmentBundlePath', 'InteriorBundlePath') {
    $suppliedPath = Get-Variable -Name $bundleParameter -ValueOnly
    if ($suppliedPath) {
        Set-Variable -Name $bundleParameter -Value $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($suppliedPath)
    }
}
# #1028: check exactly the bundle paths that reach the Unity command line, before any editor starts.
# The contracts and equipment pair is only passed when both were supplied, so only check it then.
$bundleArguments = @()
if ($ContractsBundlePath -and $EquipmentBundlePath) { $bundleArguments = @('-contractsBundlePath', ('"' + $ContractsBundlePath + '"'), '-equipmentBundlePath', ('"' + $EquipmentBundlePath + '"')) }
# #1028: the pair is all-or-nothing. Supplying only one used to drop both arguments silently and the
# run aborted later in the cargo-deck checks at 39 PASS with nothing saying why. Say it here instead.
elseif ($ContractsBundlePath -or $EquipmentBundlePath) {
    throw "-ContractsBundlePath and -EquipmentBundlePath must be supplied together: the equipment checks need both, and neither is passed to Unity unless both are set. Supplied -ContractsBundlePath: '$ContractsBundlePath'; supplied -EquipmentBundlePath: '$EquipmentBundlePath'."
}
$requiredBundles = [ordered]@{ '-ShipBundlePath' = $ShipBundlePath }
if ($bundleArguments.Count -gt 0) {
    $requiredBundles['-ContractsBundlePath'] = $ContractsBundlePath
    $requiredBundles['-EquipmentBundlePath'] = $EquipmentBundlePath
}
if ($Check -eq 'Chant') {
    if (-not $CongregationPropsBundlePath) {
        $CongregationPropsBundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-congregation-props.bundle'
    }
    $CongregationPropsBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CongregationPropsBundlePath)
    $requiredBundles['-CongregationPropsBundlePath'] = $CongregationPropsBundlePath
    $bundleArguments += @('-congregationPropsBundlePath', ('"' + $CongregationPropsBundlePath + '"'))
}
if ($Check -eq 'SeraphimEye') {
    if (-not $SeraphimBundlePath) {
        $SeraphimBundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-seraphim.bundle'
    }
    $SeraphimBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SeraphimBundlePath)
    $requiredBundles['-SeraphimBundlePath'] = $SeraphimBundlePath
    $bundleArguments += @('-seraphimBundlePath', ('"' + $SeraphimBundlePath + '"'))
}
foreach ($bundle in $requiredBundles.GetEnumerator()) {
    if (-not (Test-Path -LiteralPath $bundle.Value -PathType Leaf)) {
        throw "$($bundle.Key) does not exist: $($bundle.Value). runtime-assets bundles are gitignored, so hard-link or copy them into this worktree from the main tree, or pass the path explicitly."
    }
}
# Hit and Body both exercise the production soldier prefab and require the contracts/equipment pair.
# #1271 S8: Voice ends with the baton-kill row in MeleeConnectChecks, on the same prefab and baton.
if (($Check -eq 'Hit' -or $Check -eq 'Body' -or $Check -eq 'Voice') -and $bundleArguments.Count -eq 0) {
    throw "-Check $Check needs -ContractsBundlePath and -EquipmentBundlePath: its rows use the production soldier prefab."
}
# #1305 E5: PushGrip's row is built on the shipped PayloadCart prefab.
if ($Check -eq 'PushGrip' -and $bundleArguments.Count -eq 0) { throw "-Check PushGrip needs -ContractsBundlePath and -EquipmentBundlePath: its row is built on the shipped PayloadCart prefab." }
# #1305 E6: PushJitter pushes the shipped PayloadCart prefab.
if ($Check -eq 'PushJitter' -and $bundleArguments.Count -eq 0) { throw "-Check PushJitter needs -ContractsBundlePath and -EquipmentBundlePath: its row pushes the shipped PayloadCart prefab." }
# #1342: the shared fixture is reused by every worktree and branch. Each run replaces the folders it
# owns (Assets/Editor, Assets/FixtureActors) with exactly this tree's sources, so a check file another
# branch added (or this branch deleted) never compiles here. A file copied back keeps its .meta (GUID).
function Clear-OwnedSources([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Force | Where-Object { $_.PSIsContainer -or $_.Extension -ne '.meta' } | Remove-Item -Recurse -Force
}
function Remove-OrphanMeta([string]$Folder) {
    Get-ChildItem -LiteralPath $Folder -Filter '*.meta' -File -Force |
        Where-Object { -not (Test-Path -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 5)) } | Remove-Item -Force
}
if ($fixtureDefaulted) {
    . (Join-Path $repoRoot '.agents/scripts/fixture-lock.ps1')
    Enter-FixtureLock -Path $ProjectDirectory
}
$runStarted = [DateTime]::UtcNow
try {
    $editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
    foreach ($folder in @($editorRoot, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
        [void](New-Item -ItemType Directory -Path $folder -Force)
    }
    Clear-OwnedSources $editorRoot
    $versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
    [IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
    [IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.modules.physics":"1.0.0","com.unity.modules.ai":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.terrain":"1.0.0","com.unity.modules.terrainphysics":"1.0.0"}}')
    foreach ($source in @('BlacksiteNativeShotgun.cs','BlacksiteShotgunTrace.cs')) {
        Copy-Item -LiteralPath (Join-Path $repoRoot "src/Y4NGZCompany/Escalations/BlacksiteRetrieval/$source") -Destination $editorRoot
    }
    foreach ($source in @('NativeChecks.cs','HandoffChecks.cs','CombatContinuityChecks.cs','FirePoseChecks.cs','EquipmentLifecycleChecks.cs','NavigatorChecks.cs','ElevatorBoardingChecks.cs','ElevatorFloorChoiceChecks.cs','ElevatorLinkChecks.cs','ElevatorGroupChecks.cs','ObjectiveApproachChecks.cs','BehaviourChecks.cs','DutyChecks.cs','ClaimChecks.cs','ApproachChecks.cs','PlayerKnowledgeChecks.cs','BackupChecks.cs','ReactiveChecks.cs','MonsterReciprocityChecks.cs','HazardMemoryChecks.cs','VanillaRosterChecks.cs','RifleGuardChecks.cs','ThreatTableChecks.cs','BodySeparationChecks.cs','MeleeApproachChecks.cs','MeleeCadenceChecks.cs','MeleeConnectChecks.cs','LifecycleChecks.cs','MeleeReachChecks.cs','RiflePoseProbeChecks.cs','LadderPresentationChecks.cs','AlertPropagationChecks.cs','CombatArbitrationChecks.cs','WeaponAudioChecks.cs','CargoDeckChecks.cs','PathGateChecks.cs','SightChecks.cs','RifleTargetChecks.cs','CombatVetoChecks.cs','SquadRegressionChecks.cs','KiwiThreatChecks.cs','KiwiSightChecks.cs','CombatRecoveryChecks.cs','KiwiAvoidanceChecks.cs','ObjectiveReachabilityChecks.cs','MotionPacingChecks.cs','SquadRouteChecks.cs','WitnessEscortChecks.cs','WitnessCaptureChecks.cs','RaidRetrievalChecks.cs','ParityChecks.cs','ShipCrossingChecks.cs','DepartureProbeChecks.cs','MovingRifleChecks.cs','PresentationCapture.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $editorRoot
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CargoLandingChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CongregantChantChecks.cs') -Destination $editorRoot
    # #1336 S6: the beam leaves the Seraphim's central eye and the eye looks where it moves (-Check SeraphimEye).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SeraphimEyeBeamChecks.cs') -Destination $editorRoot
    # #1233 S5: the navigator routes, the hand actuates - four production members cross an unfamiliar door on real frames.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorRouteChecks.cs') -Destination $editorRoot
    # #1305 E3: doors are not walls - a locked vanilla door ending a route is unlocked from any approach angle.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorHandChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EntranceTransferChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ObjectiveDoorChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadCartRouteChecks.cs') -Destination $editorRoot
    # #1262 P1: the one reachability oracle across the mineshaft car (Elevator group) and the salvage it registers (Raid group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MineshaftOracleChecks.cs') -Destination $editorRoot
    # #1219 D3: the stuck-cart answer rows, a partial of BlacksiteApproachChecks run from its Transport group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CartRecoveryChecks.cs') -Destination $editorRoot
    # #1233 S1: the coupled portal transaction rows, a partial of BlacksiteApproachChecks run from its Entrance group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CoupledPortalChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PatrolChecks.cs') -Destination $editorRoot
    # #1271 S8: squad radio call/response on the real voice director (-Check Voice, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VoiceChatterChecks.cs') -Destination $editorRoot
    # #1219 F1: the hit-contract rows (resolver, monster damage table, victim flash capture).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HitContractChecks.cs') -Destination $editorRoot
    # #1271 S3a: the coil watcher still fires and a blocked rifle hands the decision to its duty (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CoilWatchFireChecks.cs') -Destination $editorRoot
    # #1283 S5: hive and watched Coil-Head footprints confront only the member in front of them (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HazardFootprintChecks.cs') -Destination $editorRoot
    # #1293 R3: six production members at 30/60/120 fps: the squad fights, brain cost per frame, two brain events (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SquadPerfChecks.cs') -Destination $editorRoot
    # #1305 E5: hands on the grips - the pusher's body and first-person arms on the shipped cart's grips (-Check PushGrip).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadPushGripChecks.cs') -Destination $editorRoot
    # #1305 E6: third-person push jitter - pusher, camera and head per rendered frame on the shipped cart (-Check PushJitter).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadPushJitterChecks.cs') -Destination $editorRoot
    $actors = Join-Path $ProjectDirectory 'Assets/FixtureActors'
    [void](New-Item -ItemType Directory -Path $actors -Force)
    Clear-OwnedSources $actors
    [IO.File]::WriteAllText((Join-Path $actors 'NativeFixture.Runtime.asmdef'), '{"name":"NativeFixture.Runtime"}')
    [IO.File]::WriteAllText((Join-Path $actors 'BlacksiteSoldierAI.cs'), 'namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { public class BlacksiteSoldierAI : EnemyAI {} }')
    # #874 N5 / #1293 R4: a stand-in for PathfindingLib's smart elevator. OwnsOffMeshLink matches the interface by full name only.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureSmartElevator.cs'), 'namespace PathfindingLib.API.SmartPathfinding { public interface IElevator { UnityEngine.Transform InsideButtonNavMeshNode { get; } bool DoorsAreOpen { get; } object CurrentFloor { get; } bool IsInsideElevator(UnityEngine.Vector3 point); } } public class FixtureSmartElevator : UnityEngine.MonoBehaviour, PathfindingLib.API.SmartPathfinding.IElevator { public UnityEngine.Transform InsideButtonNavMeshNode { get; set; } public bool DoorsAreOpen { get; set; } public object CurrentFloor { get; set; } public bool IsInsideElevator(UnityEngine.Vector3 point) { return false; } }')
    foreach ($pair in @(@('FixtureCargo','GrabbableObject'),@('FixtureDoor','DoorLock'),@('FixtureAnimatedTrigger','AnimatedObjectTrigger'),@('FixtureInteractTrigger','InteractTrigger'),@('FixtureNutcracker','NutcrackerEnemyAI'),@('FixtureShotgun','ShotgunItem'),@('FixtureCollision','EnemyAICollisionDetect'),@('FixturePlayer','GameNetcodeStuff.PlayerControllerB'),@('FixtureBlob','BlobAI'),@('FixtureCrawler','CrawlerAI'),@('FixtureCoil','SpringManAI'),@('FixtureFlea','CentipedeAI'),@('FixtureBracken','FlowermanAI'),@('FixtureButler','ButlerEnemyAI'),@('FixtureSpider','SandSpiderAI'),@('FixtureWeb','SandSpiderWebTrap'),@('FixtureBarber','ClaySurgeonAI'),@('FixtureDog','MouthDogAI'),@('FixtureGiant','ForestGiantAI'),@('FixtureRoundManager','RoundManager'),@('FixtureAnimationStop','AnimationStopPoints'),@('FixtureButlerBees','ButlerBeesEnemyAI'),@('FixtureRound','StartOfRound'),@('FixtureGameNetwork','GameNetworkManager'),@('FixtureScanNode','ScanNodeProperties'),@('FixtureElevator','MineshaftElevatorController'),@('FixtureEntrance','EntranceTeleport'),@('FixtureKiwi','GiantKiwiAI'),@('FixtureKiwiEgg','KiwiBabyItem'),@('FixtureBees','RedLocustBees'),@('FixtureDocileBees','DocileLocustBeesAI'),@('FixtureDoublewing','DoublewingAI'),@('FixturePuffer','PufferAI'),@('FixtureJester','JesterAI'),@('FixtureGhostGirl','DressGirlAI'),@('FixtureUnknownEnemy','EnemyAI'),@('FixtureRadMech','RadMechAI'),@('FixtureTimeOfDay','TimeOfDay'))) { [IO.File]::WriteAllText((Join-Path $actors ($pair[0] + '.cs')), ('public class ' + $pair[0] + ' : ' + $pair[1] + ' {}')) }
    # The chant fixture runs vanilla occlusion on an attachable runtime bridge.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureOccludeAudio.cs'), 'public class FixtureOccludeAudio : OccludeAudio {}')
    # #1305 C2: the outside main door's vanilla TeleportPlayer reads StartOfRound.occlusionCuller.enabled.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureOcclusionCuller.cs'), 'public class FixtureOcclusionCuller : AdjacentRoomCullingModified {}')
    # #1219 F1 row (e): an enemy type no other group touches, so its once-per-type fallback=default line
    # cannot already have been spent, and a plain EnemyAI, so it exposes no vanilla damage field.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureHitContractEnemy.cs'), 'public class FixtureHitContractEnemy : EnemyAI {}')
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureHitContractNativeDamage.cs'), 'public class FixtureHitContractNativeDamage : EnemyAI { public int playerDamage; }')
    Remove-OrphanMeta $editorRoot
    Remove-OrphanMeta $actors
    $plugins = Join-Path $ProjectDirectory 'Assets/Plugins'
    [void](New-Item -ItemType Directory -Path $plugins -Force)
    Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll' | Where-Object Name -NotMatch '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plugins }
    Copy-Item -LiteralPath (Join-Path $GameManagedDirectory 'UnityEngine.UI.dll') -Destination $plugins
    foreach ($name in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) { Copy-Item -LiteralPath (Join-Path $BepInExCoreDirectory $name) -Destination $plugins }
    # Installed game libraries target a newer Unity player. Their global startup hooks (including
    # Burst direct-call registration) cannot run in this older editor. Remove only those attributes
    # from fixture copies; native enemy, navigation and production method bodies stay untouched.
    [void][Reflection.Assembly]::LoadFrom((Join-Path $BepInExCoreDirectory 'Mono.Cecil.dll'))
    function Remove-FixtureStartupAttributes($type) {
        $removed = 0
        foreach ($method in $type.Methods) {
            foreach ($attribute in @($method.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'UnityEngine.RuntimeInitializeOnLoadMethodAttribute' })) {
                [void]$method.CustomAttributes.Remove($attribute)
                $removed++
            }
        }
        foreach ($nested in $type.NestedTypes) { $removed += Remove-FixtureStartupAttributes $nested }
        return $removed
    }
    $fixtureResolver = New-Object Mono.Cecil.DefaultAssemblyResolver
    $fixtureResolver.AddSearchDirectory($plugins)
    $fixtureResolver.AddSearchDirectory($GameManagedDirectory)
    $fixtureResolver.AddSearchDirectory((Join-Path (Split-Path $UnityEditor -Parent) 'Data/Managed/UnityEngine'))
    $fixtureReader = New-Object Mono.Cecil.ReaderParameters
    $fixtureReader.AssemblyResolver = $fixtureResolver
    foreach ($library in Get-ChildItem -LiteralPath $plugins -Filter '*.dll') {
        $module = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($library.FullName, $fixtureReader)
        try {
            $removed = 0
            foreach ($type in $module.MainModule.Types) { $removed += Remove-FixtureStartupAttributes $type }
            if ($removed -gt 0) {
                $temporary = $library.FullName + '.fixture'
                $module.Write($temporary)
                $module.Dispose()
                Move-Item -LiteralPath $temporary -Destination $library.FullName -Force
                Write-Host "Fixture startup isolated: $($library.Name), $removed hooks"
            }
        } finally { $module.Dispose() }
    }
    # #874 S0: the Parity group's interior tiles, extracted per tile from the ripped vanilla project into
    # this Unity project before the editor imports its assets. The default project is the shared native
    # fixture outside the worktree, so they never land in the worktree unless -ProjectDirectory points there.
    if ($Check -eq 'Parity' -or $Check -eq 'All' -or $Check -eq 'CartRoutes') {
        $tileFailure = $null
        $python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        $pythonArguments = @()
        if (-not $python) {
            $python = Get-Command py -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
            $pythonArguments = @('-3')
        }
        if (-not (Test-Path -LiteralPath (Join-Path $InteriorTileSource 'GameObject'))) {
            $tileFailure = "no ripped tile prefabs under $InteriorTileSource"
        } elseif (-not $python) {
            $tileFailure = 'no python or py on PATH to run PrepareInteriorTiles.py'
        } else {
            & $python.Source @pythonArguments (Join-Path $PSScriptRoot 'PrepareInteriorTiles.py') $InteriorTileSource (Join-Path $ProjectDirectory 'Assets/InteriorTiles') HallwayCorner LargeForkTileB KitchenTile MineshaftStartTile
            if ($LASTEXITCODE -ne 0) { throw 'Interior tile fixture preparation failed.' }
        }
        if ($tileFailure) {
            Write-Warning "$tileFailure; the Parity group reports its ripped tiles UNRESOLVED."
            $bundleArguments += @('-interiorTilesUnavailable', ('"' + $tileFailure + '"'))
        }
        $bundleArguments += @('-interiorBundlePath', ('"' + $InteriorBundlePath + '"'))
    }
    $logPath = Join-Path $ProjectDirectory 'unity.log'
    $resultPath = Join-Path $ProjectDirectory 'results.txt'
    if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
    if ($Check -ne 'All') { $bundleArguments += @('-recoveryCheck', $Check) }
    if (($Check -eq 'MovingRifle' -or $Check -eq 'MeleeCadence') -and -not ($ContractsBundlePath -and $EquipmentBundlePath)) {
        throw "-Check $Check runs the actual soldier prefab and bundled clips: pass -ContractsBundlePath and -EquipmentBundlePath."
    }
    if ($Check -eq 'MovingRifle') {
        if (-not $F2WeaponBundlePath) { throw '-Check MovingRifle requires -F2WeaponBundlePath for the real MX16A4 model.' }
        $F2WeaponBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($F2WeaponBundlePath)
        if (-not (Test-Path -LiteralPath $F2WeaponBundlePath -PathType Leaf)) { throw "-F2WeaponBundlePath does not exist: $F2WeaponBundlePath" }
        $bundleArguments += @('-f2WeaponBundlePath', ('"' + $F2WeaponBundlePath + '"'))
        if ($F2Baseline) { $bundleArguments += @('-f2Baseline') }
        if ($F2BaselineEvidence) {
            $F2BaselineEvidence = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($F2BaselineEvidence)
            if (-not (Test-Path -LiteralPath $F2BaselineEvidence -PathType Leaf)) { throw "-F2BaselineEvidence does not exist: $F2BaselineEvidence" }
            $bundleArguments += @('-f2BaselineEvidence', ('"' + $F2BaselineEvidence + '"'))
        }
        if ($F2EvidencePath) {
            $F2EvidencePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($F2EvidencePath)
            $bundleArguments += @('-f2EvidencePath', ('"' + $F2EvidencePath + '"'))
        }
    }
    # #1219 F1: the victim-flash capture renders real frames, so -Check Hit runs batch mode WITH a
    # graphics device; every other group keeps -nographics exactly as before.
    $graphicsArguments = @('-nographics')
    if ($Check -eq 'Hit') {
        if (-not $FlashCaptureDirectory) { $FlashCaptureDirectory = Join-Path (Get-OwnArtifacts) 'flash-capture' }
        $FlashCaptureDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($FlashCaptureDirectory)
        [void](New-Item -ItemType Directory -Path $FlashCaptureDirectory -Force)
        $graphicsArguments = @()
        $bundleArguments += @('-flashCaptureDirectory', ('"' + $FlashCaptureDirectory + '"'))
    }
    if ($Check -eq 'PushJitter') {
        if (-not $PushJitterDirectory) { $PushJitterDirectory = Join-Path (Get-OwnArtifacts) 'push-jitter' }
        $PushJitterDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PushJitterDirectory)
        [void](New-Item -ItemType Directory -Path $PushJitterDirectory -Force)
        $bundleArguments += @('-pushJitterDirectory', ('"' + $PushJitterDirectory + '"'))
    }
    # #1271 S6: -RenderDirectory keeps a graphics device for any group, the same way -Check Hit does.
    if ($RenderDirectory) {
        $RenderDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RenderDirectory)
        [void](New-Item -ItemType Directory -Path $RenderDirectory -Force)
        $graphicsArguments = @()
        $bundleArguments += @('-renderDirectory', ('"' + $RenderDirectory + '"'))
    }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList (@('-batchmode') + $graphicsArguments + @('-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteNativeChecks.Run', '-companyAssembly', ('"' + $CompanyAssembly + '"'), '-coreAssembly', ('"' + $CoreAssembly + '"'), '-fixtureDependencies', ('"' + (Split-Path $BepInExCoreDirectory -Parent) + '"'), '-blacksiteBundlePath', ('"' + $ShipBundlePath + '"'), '-logFile', ('"' + $logPath + '"')) + $bundleArguments) -WindowStyle Hidden -PassThru
    # #874 S0: the Parity group steps six tiles x three frame rates x up to twenty targets of real
    # frames (about 80 s wall on 2026-09-25); All now ends with it. Twenty minutes is four times the
    # sweep's budget for All, so a hung editor still surfaces the same session.
    # #1219 F2: MovingRifle steps 3 x 30 s of real frames at 30/60/120 fps on the full prefab; ten minutes.
    $deadline = [DateTime]::UtcNow.AddMinutes($(if ($Check -eq 'Parity' -or $Check -eq 'All') { 20 } elseif ($Check -eq 'MovingRifle') { 10 } else { 5 }))
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Blacksite Unity checks timed out. See $logPath" }
    }
    if (Test-Path -LiteralPath $resultPath) { Get-Content -LiteralPath $resultPath }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $resultPath)) {
        Get-Content -LiteralPath $logPath -Tail 40
        throw "Blacksite Unity checks failed. See $logPath"
    }
}
finally {
    # No scratch: the fixture project stays for the next run. Keep every top-level file this run wrote
    # (results.txt, unity.log, and each group's evidence and -uat.log traces) in the own folder.
    if ($fixtureDefaulted) {
        try {
            $kept = $null
            $written = @(Get-ChildItem -LiteralPath $ProjectDirectory -File -Force -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -ne '.lock' -and $_.LastWriteTimeUtc -ge $runStarted })
            foreach ($item in $written) {
                $file = $item.FullName
                if (-not $kept) {
                    $kept = Join-Path (Get-OwnArtifacts) ('native/' + $runStarted.ToString('yyyyMMdd-HHmmss'))
                    [void](New-Item -ItemType Directory -Path $kept -Force)
                }
                Copy-Item -LiteralPath $file -Destination $kept -Force
            }
            if ($kept) { Write-Host "Kept this run's results, log and evidence in $kept" }
        }
        finally { Exit-FixtureLock -Path $ProjectDirectory }
    }
}
