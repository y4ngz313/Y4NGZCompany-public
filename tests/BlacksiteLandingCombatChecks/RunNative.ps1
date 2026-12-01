# Worktree recipe: every bundle this runner hands Unity lives under runtime-assets/, which is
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
    # -Check SeraphimEye: the authored Seraphim sidecar (seraphim.prefab + seraphim.controller).
    [string]$SeraphimBundlePath,
    # -Check Glance: the congregant sidecar (cultist<role>.prefab + cultist<role>.controller).
    [string]$CongregantsBundlePath,
    [string]$IngotBundlePath,
    # -Check ScanNodes and -Check MainframeClone (required there): the candidate LethalCCTV.dll whose scan nodes or mainframe screen the group builds.
    [string]$CctvAssembly,
    # -Check TurretConsole (default src/Y4NGZShipSystems/bin/Debug/Y4NGZShipSystems.dll): the candidate Y4NGZShipSystems.dll whose turret console template the group builds.
    [string]$ShipSystemsAssembly,
    [ValidateSet('All', 'Waste', 'PestControlAudio', 'PestControlZap', 'Witness', 'Raid', 'Motion', 'Patrol', 'Combat', 'Transport', 'CargoLanding', 'Doors', 'ModdedDoors', 'DoorSaw', 'Entrance', 'Elevator', 'Parity', 'CartRoutes', 'CartRecovery', 'Hit', 'Body', 'Chant', 'SeraphimEye', 'Glance', 'Masked', 'MovingRifle', 'CloseRifle', 'MeleeCadence', 'Continuity', 'Squad', 'Voice', 'Backup', 'Hazard', 'HazardMemory', 'PushGrip', 'PushJitter', 'ScanNodes', 'MainframeClone', 'TurretConsole', 'HullCargo', 'ObjectiveApproach', 'Prewarm', 'LockedRoute', 'ReportUnfilled', 'SecondLobby', 'ContractTable', 'TileGraph', 'ContainerScan')][string]$Check = 'All',
    # -Check Hit only: where the victim-flash peak captures (monster, player) and the
    # 60 fps lit-frame timing are written. Default: <own artifacts>\flash-capture, outside the worktree.
    [string]$FlashCaptureDirectory,
    # -Check PushJitter only: where the per-scenario frame CSVs and the summary are written.
    # Default: <own artifacts>\push-jitter, outside the worktree.
    [string]$PushJitterDirectory,
    # When set, BlacksitePresentationCapture (PresentationCapture.cs) writes review PNGs here
    # and the run keeps a graphics device (no -nographics). Point it under the artifacts root, never
    # inside the worktree. Unset, every capture call is a no-op and the run is unchanged.
    [string]$RenderDirectory,
    # -Check MovingRifle: -F2Baseline records the evidence without the moving-shot
    # assertion (run it with the C baseline's -CompanyAssembly/-CoreAssembly); -F2BaselineEvidence
    # names that record so the candidate's hit rate is compared per fps; -F2EvidencePath is where
    # this run writes its own record (default <ProjectDirectory>/f2-moving-rifle-evidence.txt) and,
    # beside it, the -uat.log trace `blacksite-log-replay`'s gait tally reads.
    [switch]$F2Baseline,
    [string]$F2BaselineEvidence,
    [string]$F2EvidencePath,
    # MovingRifle, CloseRifle, Motion and All load the real MX16A4 model from this bundle.
    [string]$F2WeaponBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/BetterArmory/y4ngz-upgrades-mx16a4.armorybundle",
    # -Check Prewarm only; a focused group, never in All: the real hosted rifle clips (AudioClips S_MX16A4_Fire_*) the
    # preparation lane normalises. Absent, the group falls back to gunshot01/gunshot02 from -ContractsBundlePath and prints which
    # source it used. -PrewarmEvidence is where a BASE-DLL run writes its evidence (variant/material counts, per-clip samples,
    # channels, frequency, SHA-256) and a candidate run reads it back; default <ProjectDirectory>/prewarm-evidence.txt. The candidate
    # run writes <name>-candidate.txt beside it. -Check Prewarm keeps a graphics device (no -nographics).
    [string]$HostedClipBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/BetterArmory/y4ngz-upgrades-mx16a4.armorybundle",
    [string]$PrewarmEvidence,
    # -Check CloseRifle: per-frame CSVs and summary JSON. Default: beside results.txt,
    # so both this runner's retention and native-sweep's top-level copy preserve the evidence.
    [string]$CloseRifleEvidencePath,
    # -Check Parity, and All: the ripped vanilla project the interior tiles are extracted
    # from (read-only; only collision/navigation geometry is copied into the Unity project), and the
    # Toystore interior bundle AtHallwayT and AtHallwayS load from. A missing source, Python or bundle
    # leaves those tiles UNRESOLVED instead of stopping the run.
    [string]$InteriorTileSource = 'C:\Unity\Projects\LethalModAssets_v2\AssetRipperOutput\ExportedProject\Assets',
    [string]$InteriorBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Magic_Wesley-WesleysInteriors/toystoreinterior.lethalbundle",
    # -Check ModdedDoors only: the installed Generic Interiors bunker, Wesley's Interiors sewer,
    # Fractured Complex and Atlantic, and SubSystems bundles whose real lever, crank, sliding-door, vault and
    # hallway-gate prefabs the rows load (read-only). A missing bundle is still passed: its rows print
    # UNRESOLVED, which fails the group.
    [string]$GenericBunkerBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Generic_GMD-Generic_Interiors/generic interiors bunker.lethalbundle",
    [string]$WesleySewersBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Magic_Wesley-WesleysInteriors/sewers.lethalbundle",
    [string]$WesleyFracturedBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Magic_Wesley-WesleysInteriors/fracturedcomplex.lethalbundle",
    [string]$WesleyAtlanticBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Magic_Wesley-WesleysInteriors/atlanticdungeoninterior.lethalbundle",
    [string]$SubSystemsBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/DemonMae-SubSystems_Interior/dungeon_subsystem.lethalbundle",
    # -Check DoorSaw only: RealPrefabSurvey's installed door bundles (read-only): Generic Interiors' dr-and-ss and sh-and-br,
    # Liminal House and Eternal Void from Test 3, Wesley's Interiors from Pilot (Test 3 keeps Wesley's disabled). The bunker
    # door comes from -GenericBunkerBundlePath. A missing bundle is still passed: its doors print UNRESOLVED, and so does the row.
    [string]$GenericDrSsBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Generic_GMD-Generic_Interiors/generic interiors dr and ss.lethalbundle",
    [string]$GenericShBrBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Generic_GMD-Generic_Interiors/generic interiors sh and br.lethalbundle",
    [string]$LiminalHouseBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/Beaniebe-Liminal_House/liminalhouse.lethalbundle",
    [string]$EternalVoidBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Test 3 thunderstore with phones/BepInEx/plugins/LustrousLuna-Eternal_Void/lostedificeflow.lethalbundle",
    [string]$WesleyDreadLabBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/Magic_Wesley-WesleysInteriors/dreadlab.lethalbundle",
    [string]$WesleyCarnivalBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/Magic_Wesley-WesleysInteriors/carnivalinterior.lethalbundle",
    [string]$WesleyGrandArmoryBundlePath = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/plugins/Magic_Wesley-WesleysInteriors/grandarmoryinterior.lethalbundle",
    # -Check DoorSaw only: the Stranger's bundle, passed to Unity as -bundyBundle. Default: <repo root>/runtime-assets/bundy.bundle.
    [string]$BundyBundlePath,
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExCoreDirectory = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/core",
    # Overrides the group's editor deadline (minutes) when a loaded machine stretches script
    # compilation; 0 keeps the per-group default below.
    [int]$TimeoutMinutes = 0
)
$ErrorActionPreference = 'Stop'
$bepInExCoreFiles = @('BepInEx.dll','0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')
if ($BepInExCoreDirectory) {
    $BepInExCoreDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BepInExCoreDirectory)
}
$coreDirectoryExists = $BepInExCoreDirectory -and (Test-Path -LiteralPath $BepInExCoreDirectory -PathType Container)
$missingCoreFiles = @($bepInExCoreFiles | Where-Object {
    -not $coreDirectoryExists -or -not (Test-Path -LiteralPath (Join-Path $BepInExCoreDirectory $_) -PathType Leaf)
})
if (-not $coreDirectoryExists -or $missingCoreFiles.Count -gt 0) {
    throw "-BepInExCoreDirectory '$BepInExCoreDirectory' is missing or incomplete. Missing files: $($missingCoreFiles -join ', '). Pass -BepInExCoreDirectory <Gale profile>\BepInEx\core."
}
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
# Unity Hub folder names sort as text, so a plain Sort-Object Name puts 2022.3.9f1 above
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
# -Check ScanNodes builds LethalCCTV's scan nodes from this candidate only; a deployed profile copy never stands in.
if ($CctvAssembly) {
    $CctvAssembly = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CctvAssembly)
    if (-not (Test-Path -LiteralPath $CctvAssembly -PathType Leaf)) { throw "Candidate LethalCCTV assembly missing: $CctvAssembly." }
} elseif ($Check -eq 'ScanNodes' -or $Check -eq 'MainframeClone') {
    throw "-Check $Check needs -CctvAssembly <candidate LethalCCTV.dll> (e.g. src/LethalCCTV/bin/Debug/LethalCCTV.dll): the group never falls back to a deployed Gale profile copy."
}
# -Check TurretConsole builds the console's template from this candidate only; a deployed profile copy never stands in.
if (-not $ShipSystemsAssembly -and $Check -eq 'TurretConsole') { $ShipSystemsAssembly = Join-Path $repoRoot 'src/Y4NGZShipSystems/bin/Debug/Y4NGZShipSystems.dll' }
if ($ShipSystemsAssembly) {
    $ShipSystemsAssembly = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ShipSystemsAssembly)
    if (-not (Test-Path -LiteralPath $ShipSystemsAssembly -PathType Leaf)) { throw "Candidate Y4NGZShipSystems assembly missing: $ShipSystemsAssembly. Build the owning project or pass -ShipSystemsAssembly." }
}
if (-not $ShipBundlePath) { $ShipBundlePath = Join-Path $repoRoot 'runtime-assets/blacksite-ship.bundle' }
if (-not $BundyBundlePath) { $BundyBundlePath = Join-Path $repoRoot 'runtime-assets/bundy.bundle' }
# Unity's working directory is the generated project, so a relative bundle path that passes the
# Test-Path check below still fails inside the editor with "Unable to open archive file". Resolve
# every supplied path against the caller's location before it reaches the command line.
foreach ($bundleParameter in 'ShipBundlePath', 'ContractsBundlePath', 'EquipmentBundlePath', 'InteriorBundlePath', 'GenericBunkerBundlePath', 'WesleySewersBundlePath', 'WesleyFracturedBundlePath', 'WesleyAtlanticBundlePath', 'SubSystemsBundlePath', 'GenericDrSsBundlePath', 'GenericShBrBundlePath', 'LiminalHouseBundlePath', 'EternalVoidBundlePath', 'WesleyDreadLabBundlePath', 'WesleyCarnivalBundlePath', 'WesleyGrandArmoryBundlePath', 'BundyBundlePath') {
    $suppliedPath = Get-Variable -Name $bundleParameter -ValueOnly
    if ($suppliedPath) {
        Set-Variable -Name $bundleParameter -Value $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($suppliedPath)
    }
}
# Check exactly the bundle paths that reach the Unity command line, before any editor starts.
# The contracts and equipment pair is only passed when both were supplied, so only check it then.
$bundleArguments = @()
if ($ContractsBundlePath -and $EquipmentBundlePath) { $bundleArguments = @('-contractsBundlePath', ('"' + $ContractsBundlePath + '"'), '-equipmentBundlePath', ('"' + $EquipmentBundlePath + '"')) }
# The pair is all-or-nothing: supplying only one would drop both arguments silently, so it is refused here.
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
if ($Check -eq 'Glance') {
    if (-not $CongregantsBundlePath) {
        $CongregantsBundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-congregants.bundle'
    }
    $CongregantsBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CongregantsBundlePath)
    $requiredBundles['-CongregantsBundlePath'] = $CongregantsBundlePath
    $bundleArguments += @('-congregantsBundlePath', ('"' + $CongregantsBundlePath + '"'))
}
if ($Check -eq 'Waste') {
    if (-not $IngotBundlePath) { $IngotBundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-slag-ingot.bundle' }
    $IngotBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($IngotBundlePath)
    $requiredBundles['-IngotBundlePath'] = $IngotBundlePath
    $bundleArguments += @('-ingotBundlePath', ('"' + $IngotBundlePath + '"'))
}
foreach ($bundle in $requiredBundles.GetEnumerator()) {
    if (-not (Test-Path -LiteralPath $bundle.Value -PathType Leaf)) {
        throw "$($bundle.Key) does not exist: $($bundle.Value). runtime-assets bundles are gitignored, so hard-link or copy them into this worktree from the main tree, or pass the path explicitly."
    }
}
# Hit and Body both exercise the production soldier prefab and require the contracts/equipment pair.
# Voice ends with the baton-kill row in MeleeConnectChecks, on the same prefab and baton.
if (($Check -eq 'Hit' -or $Check -eq 'Body' -or $Check -eq 'Voice') -and $bundleArguments.Count -eq 0) {
    throw "-Check $Check needs -ContractsBundlePath and -EquipmentBundlePath: its rows use the production soldier prefab."
}
# PushGrip's row is built on the shipped PayloadCart prefab.
if ($Check -eq 'PushGrip' -and $bundleArguments.Count -eq 0) { throw "-Check PushGrip needs -ContractsBundlePath and -EquipmentBundlePath: its row is built on the shipped PayloadCart prefab." }
# PushJitter pushes the shipped PayloadCart prefab.
if ($Check -eq 'PushJitter' -and $bundleArguments.Count -eq 0) { throw "-Check PushJitter needs -ContractsBundlePath and -EquipmentBundlePath: its row pushes the shipped PayloadCart prefab." }
# The shared fixture is reused by every worktree and branch. Each run replaces the folders it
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
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CloseRifleChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CargoLandingChecks.cs') -Destination $editorRoot
    # The helpers the door, coil/hazard and melee check files share; no group runs it, every group compiles it.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NativeCheckHelpers.cs') -Destination $editorRoot
    # The lease rows, run straight after ObjectiveApproachChecks (the All path and -Check ObjectiveApproach).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ObjectiveLeaseChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WasteDisposalChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'QuotaYieldChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PestControlAudioChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PestControlZapChecks.cs') -Destination $editorRoot
    # A performance report that never filled in: the real round-end state's settle rows (-Check ReportUnfilled, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UnfilledReportChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UnfilledNoContractChecks.cs') -Destination $editorRoot
    # A second lobby's new messaging manager on the same NetworkManager: each class's real named-message registration, and the
    # contract table across a lobby change on ContractTableChecks' fixture (-Check SecondLobby, not in All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SecondLobbyChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LobbyTableChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EffectRollChecks.cs') -Destination $editorRoot
    # The host's contract assignment table on fixed inputs against the expected table (-Check ContractTable, not in All;
    # Y4NGZ_CONTRACT_TABLE_DUMP=1 in this script's environment, which the Unity process inherits, only writes the table).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ContractTableChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ContractTableExpected.cs') -Destination $editorRoot
    # The Blackout breaker zones' and the shared facility graph's tile hops on fixed DunGen tile sets (-Check TileGraph, not in All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BlackoutTileGraphChecks.cs') -Destination $editorRoot
    # Shadow Raid's procedural container search end to end on CartRoutes' tile scenes (-Check ContainerScan, not in All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BreachContainerPlacementChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CongregantChantChecks.cs') -Destination $editorRoot
    # The beam leaves the Seraphim's central eye and the eye looks where it moves (-Check SeraphimEye).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SeraphimEyeBeamChecks.cs') -Destination $editorRoot
    # The congregant head/neck glance on the authored sidecar and the host damage alarm (-Check Glance).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CongregantGlanceChecks.cs') -Destination $editorRoot
    # The navigator routes, the hand actuates - four production members cross an unfamiliar door on real frames.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorRouteChecks.cs') -Destination $editorRoot
    # A production member opens real modded lever, crank and sliding doors from their control (-Check ModdedDoors).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ModdedDoorChecks.cs') -Destination $editorRoot
    # The Stranger's door saw at a locked door on his route: the hinge saw, its fallbacks and the loose leaf copy (-Check DoorSaw).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorSawChecks.cs') -Destination $editorRoot
    # RealPrefabSurvey: production's saw choice for real door prefabs from the installed interior bundles (-Check DoorSaw).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorSawSurveyChecks.cs') -Destination $editorRoot
    # Doors are not walls - a locked vanilla door ending a route is unlocked from any approach angle.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorHandChecks.cs') -Destination $editorRoot
    # A locked door on the only route is an operable gate; a lock off the route is left alone (-Check LockedRoute, and last in -Check All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LockedRouteChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EntranceTransferChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ObjectiveDoorChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadCartRouteChecks.cs') -Destination $editorRoot
    # The one reachability oracle across the mineshaft car (Elevator group) and the salvage it registers (Raid group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MineshaftOracleChecks.cs') -Destination $editorRoot
    # The stuck-cart answer rows, a partial of BlacksiteApproachChecks run from its Transport group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CartRecoveryChecks.cs') -Destination $editorRoot
    # The payload release's Info line row, a partial of BlacksiteApproachChecks run first in its CartRecovery group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ReleaseInfoLineChecks.cs') -Destination $editorRoot
    # Only the motor declares a cart immovable - the door, wrong-leg and reserved-stall rows, a partial of BlacksiteApproachChecks run from its CartRecovery group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MotorLatchChecks.cs') -Destination $editorRoot
    # The coupled portal transaction rows, a partial of BlacksiteApproachChecks run from its Entrance group.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CoupledPortalChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PatrolChecks.cs') -Destination $editorRoot
    # Real ship prefab + hosted rifle clips on real frames: owner per frame, per-frame cost, variant count, clip equivalence, hull hidden until warmed (-Check Prewarm).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PrewarmChecks.cs') -Destination $editorRoot
    # Real-frame door timing/on-change and cold real-bundle audio lookup (Transport/Voice and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DoorApplyChecks.cs') -Destination $editorRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AudioLookupChecks.cs') -Destination $editorRoot
    # Squad radio call/response on the real voice director (-Check Voice, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VoiceChatterChecks.cs') -Destination $editorRoot
    # A baton member's death drops his baton once through DropServer; a rifle member's never does (-Check Voice, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BatonDropChecks.cs') -Destination $editorRoot
    # Native Masked selection, hold/kill, conversion cap and reset purge (-Check Masked, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MaskedVsSoldiersChecks.cs') -Destination $editorRoot
    # The turned soldier's look on the Masked (-Check Masked, and All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MaskedSoldierLookChecks.cs') -Destination $editorRoot
    # The hit-contract rows (resolver, monster damage table, victim flash capture).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HitContractChecks.cs') -Destination $editorRoot
    # The coil watcher still fires and a blocked rifle hands the decision to its duty (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CoilWatchFireChecks.cs') -Destination $editorRoot
    # Hive and watched Coil-Head footprints confront only the member in front of them (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HazardFootprintChecks.cs') -Destination $editorRoot
    # Six production members at 30/60/120 fps: the squad fights, brain cost per frame, two brain events (Combat group).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SquadPerfChecks.cs') -Destination $editorRoot
    # Hands on the grips - the pusher's body and first-person arms on the shipped cart's grips (-Check PushGrip).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadPushGripChecks.cs') -Destination $editorRoot
    # Third-person push jitter - pusher, camera and head per rendered frame on the shipped cart (-Check PushJitter).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PayloadPushJitterChecks.cs') -Destination $editorRoot
    # Every Contracted and LethalCCTV scan node against the policy table (-Check ScanNodes).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ScanNodePolicyChecks.cs') -Destination $editorRoot
    # The facility mainframe screen cloned from a fake ship terminal's canvas (-Check MainframeClone, not in All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MainframeCloneChecks.cs') -Destination $editorRoot
    # The turret console's network prefab template and the copy NGO's client spawn path makes of it (-Check TurretConsole, not in All).
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'TurretConsolePrefabChecks.cs') -Destination $editorRoot
    $actors = Join-Path $ProjectDirectory 'Assets/FixtureActors'
    [void](New-Item -ItemType Directory -Path $actors -Force)
    Clear-OwnedSources $actors
    [IO.File]::WriteAllText((Join-Path $actors 'NativeFixture.Runtime.asmdef'), '{"name":"NativeFixture.Runtime"}')
    [IO.File]::WriteAllText((Join-Path $actors 'BlacksiteSoldierAI.cs'), 'namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { public class BlacksiteSoldierAI : EnemyAI {} }')
    # A stand-in for PathfindingLib's smart elevator. OwnsOffMeshLink matches the interface by full name only.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureSmartElevator.cs'), 'namespace PathfindingLib.API.SmartPathfinding { public interface IElevator { UnityEngine.Transform InsideButtonNavMeshNode { get; } bool DoorsAreOpen { get; } object CurrentFloor { get; } bool IsInsideElevator(UnityEngine.Vector3 point); } } public class FixtureSmartElevator : UnityEngine.MonoBehaviour, PathfindingLib.API.SmartPathfinding.IElevator { public UnityEngine.Transform InsideButtonNavMeshNode { get; set; } public bool DoorsAreOpen { get; set; } public object CurrentFloor { get; set; } public bool IsInsideElevator(UnityEngine.Vector3 point) { return false; } }')
    foreach ($pair in @(@('FixtureCargo','GrabbableObject'),@('FixtureDoor','DoorLock'),@('FixtureAnimatedTrigger','AnimatedObjectTrigger'),@('FixtureInteractTrigger','InteractTrigger'),@('FixtureAutoParent','AutoParentToShip'),@('FixturePlaceable','PlaceableShipObject'),@('FixtureUnlockables','UnlockablesList'),@('FixtureNutcracker','NutcrackerEnemyAI'),@('FixtureShotgun','ShotgunItem'),@('FixtureCollision','EnemyAICollisionDetect'),@('FixturePlayer','GameNetcodeStuff.PlayerControllerB'),@('FixtureBlob','BlobAI'),@('FixtureCrawler','CrawlerAI'),@('FixtureCoil','SpringManAI'),@('FixtureFlea','CentipedeAI'),@('FixtureBracken','FlowermanAI'),@('FixtureButler','ButlerEnemyAI'),@('FixtureSpider','SandSpiderAI'),@('FixtureWeb','SandSpiderWebTrap'),@('FixtureBarber','ClaySurgeonAI'),@('FixtureDog','MouthDogAI'),@('FixtureGiant','ForestGiantAI'),@('FixtureRoundManager','RoundManager'),@('FixtureAnimationStop','AnimationStopPoints'),@('FixtureButlerBees','ButlerBeesEnemyAI'),@('FixtureRound','StartOfRound'),@('FixtureGameNetwork','GameNetworkManager'),@('FixtureScanNode','ScanNodeProperties'),@('FixtureElevator','MineshaftElevatorController'),@('FixtureEntrance','EntranceTeleport'),@('FixtureKiwi','GiantKiwiAI'),@('FixtureKiwiEgg','KiwiBabyItem'),@('FixtureBees','RedLocustBees'),@('FixtureDocileBees','DocileLocustBeesAI'),@('FixtureDoublewing','DoublewingAI'),@('FixturePuffer','PufferAI'),@('FixtureJester','JesterAI'),@('FixtureGhostGirl','DressGirlAI'),@('FixtureUnknownEnemy','EnemyAI'),@('FixtureRadMech','RadMechAI'),@('FixtureTimeOfDay','TimeOfDay'),@('FixtureHud','HUDManager'),@('FixtureTerminal','Terminal'))) { [IO.File]::WriteAllText((Join-Path $actors ($pair[0] + '.cs')), ('public class ' + $pair[0] + ' : ' + $pair[1] + ' {}')) }
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureMasked.cs'), 'public class FixtureMasked : MaskedPlayerEnemy {}')
    # The chant fixture runs vanilla occlusion on an attachable runtime bridge.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureOccludeAudio.cs'), 'public class FixtureOccludeAudio : OccludeAudio {}')
    [IO.File]::WriteAllText((Join-Path $actors 'WasteFixturePhysicsProp.cs'), 'public class WasteFixturePhysicsProp : PhysicsProp {}')
    [IO.File]::WriteAllText((Join-Path $actors 'WasteFixtureScanNode.cs'), 'public class WasteFixtureScanNode : ScanNodeProperties {}')
    # The stun baton's production Register adds a vanilla Shovel (-Check ScanNodes).
    [IO.File]::WriteAllText((Join-Path $actors 'ScanFixtureShovel.cs'), 'public class ScanFixtureShovel : Shovel {}')
    # The outside main door's vanilla TeleportPlayer reads StartOfRound.occlusionCuller.enabled.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureOcclusionCuller.cs'), 'public class FixtureOcclusionCuller : AdjacentRoomCullingModified {}')
    # Hit-contract row (e): an enemy type no other group touches, so its once-per-type fallback=default line
    # cannot already have been spent, and a plain EnemyAI, so it exposes no vanilla damage field.
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureHitContractEnemy.cs'), 'public class FixtureHitContractEnemy : EnemyAI {}')
    [IO.File]::WriteAllText((Join-Path $actors 'FixtureHitContractNativeDamage.cs'), 'public class FixtureHitContractNativeDamage : EnemyAI { public int playerDamage; }')
    Remove-OrphanMeta $editorRoot
    Remove-OrphanMeta $actors
    $plugins = Join-Path $ProjectDirectory 'Assets/Plugins'
    [void](New-Item -ItemType Directory -Path $plugins -Force)
    Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll' | Where-Object Name -NotMatch '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plugins }
    Copy-Item -LiteralPath (Join-Path $GameManagedDirectory 'UnityEngine.UI.dll') -Destination $plugins
    foreach ($name in $bepInExCoreFiles) { Copy-Item -LiteralPath (Join-Path $BepInExCoreDirectory $name) -Destination $plugins }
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
    # The Parity group's interior tiles, extracted per tile from the ripped vanilla project into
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
    if ($Check -eq 'ModdedDoors' -or $Check -eq 'DoorSaw') {
        $controlsFailure = $null
        $surveyBundles = @()
        if ($Check -eq 'DoorSaw') {
            # The bunker row loads the bunker's steel door; the other Stranger rows build their doors. RealPrefabSurvey loads
            # the bunker door and each survey bundle's roots below (DoorSawSurveyChecks.cs names the same roots).
            $bundlePairs = @(, @('-genericBunkerBundlePath', $GenericBunkerBundlePath))
            $controlRoots = @($GenericBunkerBundlePath, 'BunkerHeavyDoorMapModel')
            $surveyBundles = @(
                @('-genericDrSsBundlePath', $GenericDrSsBundlePath, 'Loungedoor'),
                @('-genericShBrBundlePath', $GenericShBrBundlePath, 'Liminaldoor', 'SHBreakroomdoor'),
                @('-liminalHouseBundlePath', $LiminalHouseBundlePath, 'HouseDoorNorm', 'HouseDoorGlass', 'HouseDoorGlassPool', 'DoubleDoorOutsideNormalHouse'),
                @('-eternalVoidBundlePath', $EternalVoidBundlePath, 'YellowMineDoor', '2SteelDoorMapModel 2'),
                @('-wesleyDreadLabBundlePath', $WesleyDreadLabBundlePath, 'SteelDoorMapModelWide', 'JanitorDoorMapModel'),
                @('-wesleyCarnivalBundlePath', $WesleyCarnivalBundlePath, 'WoodFunhouseDoorSmall', 'WoodFunhouseDoorFall'),
                @('-wesleyGrandArmoryBundlePath', $WesleyGrandArmoryBundlePath, 'ShippingContainerDoor', 'NotYellowMineDoor'))
            if (-not (Test-Path -LiteralPath $BundyBundlePath -PathType Leaf)) { Write-Warning "-BundyBundlePath does not exist: $BundyBundlePath." }
            $bundleArguments += @('-bundyBundle', ('"' + $BundyBundlePath + '"'))
        }
        else {
            $bundlePairs = @(@('-genericBunkerBundlePath', $GenericBunkerBundlePath), @('-wesleySewersBundlePath', $WesleySewersBundlePath), @('-wesleyFracturedBundlePath', $WesleyFracturedBundlePath), @('-wesleyAtlanticBundlePath', $WesleyAtlanticBundlePath), @('-subSystemsBundlePath', $SubSystemsBundlePath))
            $controlRoots = @($GenericBunkerBundlePath, 'Entry Room Arrangement A', $WesleySewersBundlePath, 'SludgeObjective', $WesleyFracturedBundlePath, 'SlidingDoorAnimContainer', $WesleyAtlanticBundlePath, 'SecondaryObjective', $SubSystemsBundlePath, 'SUB_GateDoor')
        }
        foreach ($pair in $bundlePairs) {
            if (-not (Test-Path -LiteralPath $pair[1] -PathType Leaf)) {
                Write-Warning "$($pair[0]) does not exist: $($pair[1]); its $Check row reports UNRESOLVED."
                $controlsFailure = "$($pair[0]) does not exist: $($pair[1])"
            }
            $bundleArguments += @($pair[0], ('"' + $pair[1] + '"'))
        }
        # The bundles' AnimatedObjectTrigger and InteractTrigger name the assembly 'Assembly-CSharp', which this editor
        # does not bind (the game's copy is a plugin here): their serialized fields are read from the same bundles with
        # UnityPy and put back on the fixture bridges. Without py -3 and UnityPy every row reports UNRESOLVED.
        $controlsPath = Join-Path $ProjectDirectory 'ModdedDoorControls.txt'
        if (Test-Path -LiteralPath $controlsPath) { Remove-Item -LiteralPath $controlsPath }
        $python = Get-Command py -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        $pythonArguments = @('-3')
        if (-not $python) {
            $python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
            $pythonArguments = @()
        }
        if (-not $controlsFailure -and -not $python) { $controlsFailure = 'no py or python on PATH to run ExtractModdedDoorControls.py' }
        if (-not $controlsFailure) {
            & $python.Source @pythonArguments (Join-Path $PSScriptRoot 'ExtractModdedDoorControls.py') $controlsPath @controlRoots
            if ($LASTEXITCODE -ne 0) { $controlsFailure = "ExtractModdedDoorControls.py exited $LASTEXITCODE (UnityPy installed for $($python.Source) $pythonArguments?)" }
        }
        # RealPrefabSurvey's bundles are all passed; the roots of those that exist are extracted apart and appended, so a
        # missing survey bundle or a root the extraction refuses leaves only the survey's doors UNRESOLVED.
        $surveyRoots = @()
        foreach ($survey in $surveyBundles) {
            $bundleArguments += @($survey[0], ('"' + $survey[1] + '"'))
            if (Test-Path -LiteralPath $survey[1] -PathType Leaf) { foreach ($root in $survey[2..($survey.Count - 1)]) { $surveyRoots += @($survey[1], $root) } }
            else { Write-Warning "$($survey[0]) does not exist: $($survey[1]); its RealPrefabSurvey doors report UNRESOLVED." }
        }
        if (-not $controlsFailure -and $surveyRoots.Count -gt 0) {
            $surveyPath = Join-Path $ProjectDirectory 'DoorSawSurveyControls.txt'
            & $python.Source @pythonArguments (Join-Path $PSScriptRoot 'ExtractModdedDoorControls.py') $surveyPath @surveyRoots
            if ($LASTEXITCODE -eq 0) { [IO.File]::AppendAllText($controlsPath, [IO.File]::ReadAllText($surveyPath)) }
            else { Write-Warning "ExtractModdedDoorControls.py exited $LASTEXITCODE on RealPrefabSurvey's roots; those doors report UNRESOLVED." }
        }
        if ($controlsFailure) {
            Write-Warning "$controlsFailure; every $Check row on a bundle prefab reports UNRESOLVED."
            $bundleArguments += @('-moddedDoorControlsUnavailable', ('"' + $controlsFailure + '"'))
        }
        else { $bundleArguments += @('-moddedDoorControls', ('"' + $controlsPath + '"')) }
    }
    $logPath = Join-Path $ProjectDirectory 'unity.log'
    $resultPath = Join-Path $ProjectDirectory 'results.txt'
    if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
    if ($Check -ne 'All') { $bundleArguments += @('-recoveryCheck', $Check) }
    if ($CctvAssembly) { $bundleArguments += @('-cctvAssembly', ('"' + $CctvAssembly + '"')) }
    if ($ShipSystemsAssembly) { $bundleArguments += @('-shipSystemsAssembly', ('"' + $ShipSystemsAssembly + '"')) }
    if (($Check -eq 'MovingRifle' -or $Check -eq 'CloseRifle' -or $Check -eq 'MeleeCadence') -and -not ($ContractsBundlePath -and $EquipmentBundlePath)) {
        throw "-Check $Check runs the actual soldier prefab and bundled clips: pass -ContractsBundlePath and -EquipmentBundlePath."
    }
    if ($Check -eq 'MovingRifle' -or $Check -eq 'CloseRifle' -or $Check -eq 'Motion' -or $Check -eq 'All') {
        if (-not $F2WeaponBundlePath) { throw "-Check $Check requires -F2WeaponBundlePath for the real MX16A4 model." }
        $F2WeaponBundlePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($F2WeaponBundlePath)
        if (-not (Test-Path -LiteralPath $F2WeaponBundlePath -PathType Leaf)) { throw "-F2WeaponBundlePath does not exist: $F2WeaponBundlePath" }
        $bundleArguments += @('-f2WeaponBundlePath', ('"' + $F2WeaponBundlePath + '"'))
    }
    if ($Check -eq 'MovingRifle') {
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
    if ($Check -eq 'CloseRifle') {
        if (-not $CloseRifleEvidencePath) { $CloseRifleEvidencePath = $ProjectDirectory }
        $CloseRifleEvidencePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CloseRifleEvidencePath)
        [void](New-Item -ItemType Directory -Path $CloseRifleEvidencePath -Force)
        $bundleArguments += @('-closeRifleEvidencePath', ('"' + $CloseRifleEvidencePath + '"'))
    }
    # The victim-flash capture renders real frames, so -Check Hit runs batch mode WITH a
    # graphics device; every other group keeps -nographics.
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
    # -RenderDirectory keeps a graphics device for any group, the same way -Check Hit does.
    if ($RenderDirectory) {
        $RenderDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RenderDirectory)
        [void](New-Item -ItemType Directory -Path $RenderDirectory -Force)
        $graphicsArguments = @()
        $bundleArguments += @('-renderDirectory', ('"' + $RenderDirectory + '"'))
    }
    # Prewarm times real ship shader warm-up and real clip normalisation; ShaderVariantCollection.WarmUp* does nothing
    # without a GPU, so like Hit it runs WITH a graphics device. The hosted rifle bundle is optional (contracts gunshot fallback).
    if ($Check -eq 'Prewarm') {
        $graphicsArguments = @()
        $HostedClipBundlePath = if ($HostedClipBundlePath) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($HostedClipBundlePath) } else { $null }
        if ($HostedClipBundlePath -and (Test-Path -LiteralPath $HostedClipBundlePath -PathType Leaf)) {
            $bundleArguments += @('-hostedClipBundlePath', ('"' + $HostedClipBundlePath + '"'))
        } elseif ($bundleArguments.Count -eq 0) {
            throw "-Check Prewarm: the hosted rifle bundle '$HostedClipBundlePath' is absent and no -ContractsBundlePath/-EquipmentBundlePath pair was passed for the gunshot01/gunshot02 fallback."
        } else {
            Write-Warning "Hosted rifle bundle absent ($HostedClipBundlePath); -Check Prewarm falls back to gunshot01/gunshot02 from the contracts bundle."
        }
        if (-not $PrewarmEvidence) { $PrewarmEvidence = Join-Path $ProjectDirectory 'prewarm-evidence.txt' }
        $PrewarmEvidence = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PrewarmEvidence)
        $bundleArguments += @('-prewarmEvidence', ('"' + $PrewarmEvidence + '"'))
    }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList (@('-batchmode') + $graphicsArguments + @('-projectPath', ('"' + $ProjectDirectory + '"'), '-executeMethod', 'BlacksiteNativeChecks.Run', '-companyAssembly', ('"' + $CompanyAssembly + '"'), '-coreAssembly', ('"' + $CoreAssembly + '"'), '-fixtureDependencies', ('"' + (Split-Path $BepInExCoreDirectory -Parent) + '"'), '-blacksiteBundlePath', ('"' + $ShipBundlePath + '"'), '-logFile', ('"' + $logPath + '"')) + $bundleArguments) -WindowStyle Hidden -PassThru
    # The Parity group steps six tiles x three frame rates x up to twenty targets of real
    # frames (about 80 s wall); All ends with it. Twenty minutes is four times the
    # sweep's budget for All, so a hung editor still surfaces the same session.
    # MovingRifle steps 3 x 30 s of real frames at 30/60/120 fps on the full prefab; ten minutes.
    # ModdedDoors loads five interior bundles (the bunker's preload is ~680k objects) and runs eighteen rows,
    # the Stranger's on budgets of up to 110 simulated seconds (his authored walk is 0.98 m/s); twenty minutes. DoorSaw
    # runs fifteen Stranger rows of up to 45 simulated seconds (the first watches 30 more), loads the bunker and surveys
    # sixteen door prefabs from eight bundles, unloading each survey bundle after its doors; twenty.
    $deadline = [DateTime]::UtcNow.AddMinutes($(if ($TimeoutMinutes -gt 0) { $TimeoutMinutes } elseif ($Check -eq 'Parity' -or $Check -eq 'All' -or $Check -eq 'ModdedDoors' -or $Check -eq 'DoorSaw') { 20 } elseif ($Check -eq 'MovingRifle') { 10 } else { 5 }))
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Blacksite Unity checks timed out. See $logPath" }
    }
    # Keep the group's console lines (timings, PASS/FAIL rows) beside the evidence file, whatever -ProjectDirectory was.
    if ($Check -eq 'Prewarm' -and (Test-Path -LiteralPath $logPath)) {
        $prewarmConsole = Join-Path (Split-Path $PrewarmEvidence -Parent) ([IO.Path]::GetFileNameWithoutExtension($PrewarmEvidence) + '-console.txt')
        [void](New-Item -ItemType Directory -Path (Split-Path $PrewarmEvidence -Parent) -Force)
        Select-String -LiteralPath $logPath -Pattern '\[PrewarmTiming\]|#1788 R5' | ForEach-Object { $_.Line } | Set-Content -LiteralPath $prewarmConsole
        Write-Host "Prewarm console lines: $prewarmConsole"
    }
    if (Test-Path -LiteralPath $resultPath) { Get-Content -LiteralPath $resultPath }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $resultPath)) {
        Get-Content -LiteralPath $logPath -Tail 40
        throw "Blacksite Unity checks failed. See $logPath"
    }
}
finally {
    # Preserve the Unity log beside explicitly routed CloseRifle evidence without stranding the fixture lock.
    try {
        if ($Check -eq 'CloseRifle' -and $CloseRifleEvidencePath -and $logPath -and
            [IO.Path]::GetFullPath($CloseRifleEvidencePath) -ne $ProjectDirectory -and
            (Test-Path -LiteralPath $logPath -PathType Leaf)) {
            Copy-Item -LiteralPath $logPath -Destination (Join-Path $CloseRifleEvidencePath 'unity.log') -Force
        }
    }
    catch { Write-Warning "Could not retain CloseRifle Unity log: $_" }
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
