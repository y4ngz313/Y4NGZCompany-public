# CCTV spawn fixture (#1271 S5). Runs the REAL LethalCCTV camera placement pipeline (DungeonCameraSpawner), its
# CamerasReady follow-ups (registry rebuild, InteriorAlarmSpawner) and the host support pass (InteriorSupportSpawner,
# InteriorSupportCameraInjector) on a real vanilla DunGen interior - the game's DunGen.dll generating the ripped
# Level1Flow tiles at a fixed seed - and reports CCTV main-thread time per frame, per-step timings and a sorted
# placement dump. Any LethalCCTV.dll can be measured: -CctvAssembly/-CoreAssembly are the identity under test.
#
# Two editor runs per invocation, same inputs: 'timing' (frame buckets only, the clean numbers) and 'steps'
# (adds per-step Harmony timers, whose overhead inflates that pass's own SPAWN_TIMING). Their placements must be
# IDENTICAL. -Compare <a.txt>,<b.txt> diffs two placements.txt files without starting Unity; a bare label in
# place of a path reads <own artifacts>\cctv-spawn\evidence\<label>\timing\placements.txt.
#
# The Unity project is the repo's shared fixture <artifacts>\<Repo>\_fixtures\cctv-spawn (artifacts-root.ps1
# -Fixture cctv-spawn), never inside the worktree; when defaulted it is locked (.lock) for the run. Its stamps
# and caches stay so the next run starts warm; the per-run candidate\ folder is deleted when the run ends.
# Evidence goes to this checkout's own folder <own artifacts>\cctv-spawn\evidence\<Label>. Game assets are
# read from the ripped project and the installed game; nothing is written back to either.
param(
    [string]$UnityEditor,
    [string]$ProjectDirectory,
    [string]$CctvAssembly,
    [string]$CoreAssembly,
    # Bundles/json/audio staged beside the candidate DLLs (both runs of a base-vs-change comparison use the same ones).
    [string]$CctvAssetDirectory,
    [string]$CoreAssetDirectory,
    [string]$Label,
    # Optional stills of spawned stash in the timing pass (requires graphics); keep base/change in separate external paths.
    [string]$StashCaptureDirectory,
    [ValidateSet('Both', 'Timing', 'Steps')][string]$Pass = 'Both',
    [int]$Seed = 1271,
    [double]$LengthMultiplier = 1.5,
    [int]$FrameRate = 60,
    [int]$TailFrames = 120,
    [string]$Flow = 'Level1Flow',
    [string]$Scene = 'Level1Experimentation',
    [switch]$NoSupport,
    [switch]$DisableMainframe,
    [switch]$DisableCompanyStashes,
    # Every mainframe player route is refused for the round: no physical mainframe, the hidden alarm owner carries it.
    [switch]$NoMainframeRoute,
    # Equivalence runs: spawn the synced props in the frame before the dungeon event (every other gate unchanged).
    [switch]$SyncedPropsBeforeEvent,
    # #1433: the CCTV terminal counts as purchased, so the support camera injector runs its search (SUPPORT_SEARCH_SLICE).
    [switch]$Purchased,
    # Fixture-only LethalCCTV config values, each 'Section|Key=Value' (e.g. 'Camera Placement|Aim Diversity Weight=0').
    # Applied to the fresh cfg before binding; an unknown key or unparseable value fails the run.
    [string[]]$ConfigOverride,
    [string[]]$Compare,
    [string]$RippedAssets = 'C:\Unity\Projects\LethalModAssets_v2\AssetRipperOutput\ExportedProject\Assets',
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExRoot = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Current/BepInEx"
)
$ErrorActionPreference = 'Stop'
foreach ($item in $ConfigOverride) {
    if ($item -notmatch '^[^|=]+\|[^|=]+=') { throw "-ConfigOverride item '$item' must be Section|Key=Value (e.g. 'Camera Placement|Aim Diversity Weight=0')." }
}
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function Resolve-FullPath([string]$path) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path) }
function Get-ArtifactsPath([string[]]$extra) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $path = [string](& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot @extra 2>$null | Select-Object -Last 1) }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0 -or -not $path.Trim()) {
        throw "Cannot resolve the artifacts folder for $repoRoot (an export, not a Git checkout root?). Run tests/CctvSpawnChecks/run.ps1 from a worktree and pass the export's DLLs with -CctvAssembly/-CoreAssembly."
    }
    return $path.Trim()
}
$evidenceRoot = Join-Path (Get-ArtifactsPath @()) 'cctv-spawn/evidence'

# Sorted-line diff of two placement dumps: IDENTICAL, or every line only one side has.
function Compare-Placements([string]$left, [string]$right) {
    $a = @(Get-Content -LiteralPath $left); $b = @(Get-Content -LiteralPath $right)
    $difference = @(Compare-Object -ReferenceObject $a -DifferenceObject $b -SyncWindow ([int]::MaxValue) -CaseSensitive)
    if ($difference.Count -eq 0) { return @('IDENTICAL') }
    return @($difference | ForEach-Object { if ($_.SideIndicator -eq '<=') { "- $($_.InputObject)" } else { "+ $($_.InputObject)" } })
}

if ($Compare) {
    $pair = @($Compare | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
    if ($pair.Count -ne 2) { throw '-Compare takes two placements.txt paths or evidence labels: -Compare left.txt,right.txt' }
    $pair = @($pair | ForEach-Object { if ($_ -match '[\\/]' -or $_ -like '*.txt') { Resolve-FullPath $_ } else { Join-Path $evidenceRoot "$_/timing/placements.txt" } })
    $lines = @(Compare-Placements $pair[0] $pair[1])
    $lines | ForEach-Object { Write-Output $_ }
    if ($lines[0] -eq 'IDENTICAL') { exit 0 } else { exit 1 }
}

if (-not $UnityEditor) {
    # Numeric 2022.3.<patch>f<build> ordering: the game's 2022.3.62f2, which the ripped project was exported from.
    $editors = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $version = Get-ChildItem -LiteralPath $editors -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { if ($_.Name -match '^2022\.3\.(\d+)f(\d+)$') { [pscustomobject]@{ Directory = $_; Patch = [int]$Matches[1]; Build = [int]$Matches[2] } } } |
        Sort-Object Patch, Build -Descending | Select-Object -First 1
    if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
    $UnityEditor = Join-Path $version.Directory.FullName 'Editor/Unity.exe'
}
$fixtureDefaulted = -not $ProjectDirectory
if ($fixtureDefaulted) { $ProjectDirectory = Get-ArtifactsPath @('-Fixture', 'cctv-spawn') }
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
if ($ProjectDirectory.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "The fixture project must live outside the worktree (got $ProjectDirectory)."
}
if (-not $CctvAssembly) { $CctvAssembly = Join-Path $repoRoot 'src/LethalCCTV/bin/Debug/LethalCCTV.dll' }
if (-not $CoreAssembly) { $CoreAssembly = Join-Path $repoRoot 'src/Y4NGZCore/bin/Debug/Y4NGZCore.dll' }
if (-not $CctvAssetDirectory) { $CctvAssetDirectory = Join-Path $repoRoot 'src/LethalCCTV/bin/Debug' }
if (-not $CoreAssetDirectory) { $CoreAssetDirectory = Join-Path $repoRoot 'src/Y4NGZCore/bin/Debug' }
$CctvAssembly = Resolve-FullPath $CctvAssembly; $CoreAssembly = Resolve-FullPath $CoreAssembly
$CctvAssetDirectory = Resolve-FullPath $CctvAssetDirectory; $CoreAssetDirectory = Resolve-FullPath $CoreAssetDirectory
if ($StashCaptureDirectory) {
    $StashCaptureDirectory = [IO.Path]::GetFullPath((Resolve-FullPath $StashCaptureDirectory))
    if ($StashCaptureDirectory.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Stash capture directory must live outside the worktree (got $StashCaptureDirectory)."
    }
    if ($Pass -eq 'Steps') { throw '-StashCaptureDirectory requires a timing pass (-Pass Timing or Both).' }
    if (Test-Path -LiteralPath $StashCaptureDirectory) { throw "Stash capture directory already exists: $StashCaptureDirectory (choose a fresh base/change path)." }
}
$RippedAssets = Resolve-FullPath $RippedAssets
$required = [ordered]@{
    '-CctvAssembly' = $CctvAssembly; '-CoreAssembly' = $CoreAssembly
    '-CctvAssetDirectory' = (Join-Path $CctvAssetDirectory 'lethalcctv-camera.meshbundle')
    '-RippedAssets' = (Join-Path $RippedAssets "MonoBehaviour/$Flow.asset")
    '-GameManagedDirectory' = (Join-Path $GameManagedDirectory 'DunGen.dll')
    '-BepInExRoot' = (Join-Path $BepInExRoot 'core/0Harmony.dll')
}
foreach ($entry in $required.GetEnumerator()) {
    if (-not (Test-Path -LiteralPath $entry.Value -PathType Leaf)) { throw "$($entry.Key) input missing: $($entry.Value)" }
}
$python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
$pythonArguments = @()
if (-not $python) { $python = Get-Command py -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1; $pythonArguments = @('-3') }
if (-not $python) { throw 'python (or py) is required on PATH for PrepareInterior.py.' }

function Write-IfChanged([string]$path, [string]$content) {
    if ((Test-Path -LiteralPath $path) -and ([IO.File]::ReadAllText($path) -eq $content)) { return }
    [IO.File]::WriteAllText($path, $content)
}
function Copy-IfChanged([string]$source, [string]$destination) {
    if ((Test-Path -LiteralPath $destination) -and ((Get-FileHash -LiteralPath $source).Hash -eq (Get-FileHash -LiteralPath $destination).Hash)) { return }
    Copy-Item -LiteralPath $source -Destination $destination -Force
}
function Get-TextHash([string]$text) {
    $md5 = [Security.Cryptography.MD5]::Create()
    try { return ([BitConverter]::ToString($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))) -replace '-', '').ToLowerInvariant() } finally { $md5.Dispose() }
}

if ($fixtureDefaulted) {
    . (Join-Path $repoRoot '.agents/scripts/fixture-lock.ps1')
    Enter-FixtureLock -Path $ProjectDirectory
}
try {
    # ---- project skeleton ----
    $assets = Join-Path $ProjectDirectory 'Assets'
    $plugins = Join-Path $assets 'Plugins'
    $runtimeFolder = Join-Path $assets 'CctvSpawnRuntime'; $editorFolder = Join-Path $assets 'CctvSpawnEditor'
    $interior = Join-Path $assets 'CctvInterior'
    foreach ($folder in @($plugins, $runtimeFolder, $editorFolder, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
        [void](New-Item -ItemType Directory -Path $folder -Force)
    }
    $versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
    Write-IfChanged (Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt') "m_EditorVersion: $versionName`n"
    Write-IfChanged (Join-Path $ProjectDirectory 'Packages/manifest.json') '{"dependencies":{"com.unity.modules.ai":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.director":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.imgui":"1.0.0","com.unity.modules.jsonserialize":"1.0.0","com.unity.modules.particlesystem":"1.0.0","com.unity.modules.physics":"1.0.0","com.unity.modules.physics2d":"1.0.0","com.unity.modules.terrain":"1.0.0","com.unity.modules.terrainphysics":"1.0.0","com.unity.modules.ui":"1.0.0","com.unity.modules.uielements":"1.0.0","com.unity.modules.unitywebrequest":"1.0.0","com.unity.modules.unitywebrequestassetbundle":"1.0.0","com.unity.modules.unitywebrequestaudio":"1.0.0","com.unity.modules.unitywebrequesttexture":"1.0.0","com.unity.modules.video":"1.0.0","com.unity.modules.vr":"1.0.0","com.unity.modules.xr":"1.0.0"}}'
    # The game's layers/tags (PlacementMask resolves layers by name), physics query settings and NavMesh agent types.
    foreach ($setting in @('TagManager.asset', 'DynamicsManager.asset', 'NavMeshAreas.asset')) {
        Copy-IfChanged (Join-Path $RippedAssets "../ProjectSettings/$setting") (Join-Path $ProjectDirectory "ProjectSettings/$setting")
    }

    # ---- game and BepInEx assemblies as plugins ----
    function Get-MetaGuid([string]$metaPath) { ((Get-Content -LiteralPath $metaPath -TotalCount 4) | Where-Object { $_ -match '^guid: ([0-9a-f]{32})' } | ForEach-Object { $Matches[1] } | Select-Object -First 1) }
    # Script GUIDs the extracted prefabs point at: DunGen keeps the ripped project's own GUIDs; ProBuilder and
    # AI.Navigation were source scripts in the ripped project and are re-pointed at these fixed plugin GUIDs.
    $pluginGuids = [ordered]@{
        'DunGen.dll' = Get-MetaGuid (Join-Path $RippedAssets 'Plugins/DunGen.dll.meta')
        'DunGen.Integration.UnityNav.dll' = Get-MetaGuid (Join-Path $RippedAssets 'Plugins/DunGen.Integration.UnityNav.dll.meta')
        'Unity.ProBuilder.dll' = Get-TextHash 'CctvSpawnChecks/Unity.ProBuilder.dll'
        'Unity.AI.Navigation.dll' = Get-TextHash 'CctvSpawnChecks/Unity.AI.Navigation.dll'
    }
    $wanted = @{}
    foreach ($library in Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll') {
        if ($library.Name -match '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)') { continue }
        $wanted[$library.Name] = $library.FullName
    }
    $wanted['UnityEngine.UI.dll'] = Join-Path $GameManagedDirectory 'UnityEngine.UI.dll'
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) { $wanted[$name] = Join-Path $BepInExRoot "core/$name" }
    Get-ChildItem -LiteralPath $plugins -Filter '*.dll' | Where-Object { -not $wanted.ContainsKey($_.Name) } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force; Remove-Item -LiteralPath ($_.FullName + '.meta') -Force -ErrorAction SilentlyContinue }
    foreach ($entry in $pluginGuids.GetEnumerator()) {
        if (-not $entry.Value) { throw "No GUID for $($entry.Key)." }
        Write-IfChanged (Join-Path $plugins ($entry.Key + '.meta')) ("fileFormatVersion: 2`nguid: $($entry.Value)`nPluginImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  iconMap: {}`n  executionOrder: {}`n  defineConstraints: []`n  isPreloaded: 0`n  isOverridable: 0`n  isExplicitlyReferenced: 0`n  validateReferences: 1`n  platformData:`n  - first:`n      Any: `n    second:`n      enabled: 1`n      settings: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n")
    }
    $stampPath = Join-Path $plugins 'staged-from.txt'
    $stamp = ($wanted.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)|$((Get-Item -LiteralPath $_.Value).Length)|$((Get-Item -LiteralPath $_.Value).LastWriteTimeUtc.Ticks)" }) -join "`n"
    if (-not (Test-Path -LiteralPath $stampPath) -or (Get-Content -LiteralPath $stampPath -Raw) -ne $stamp) {
        foreach ($entry in $wanted.GetEnumerator()) { Copy-Item -LiteralPath $entry.Value -Destination (Join-Path $plugins $entry.Name) -Force }
        # Installed game libraries target the game's player; their global startup hooks cannot run in the editor.
        # Remove only RuntimeInitializeOnLoadMethod attributes from the fixture copies.
        [void][Reflection.Assembly]::LoadFrom((Join-Path $BepInExRoot 'core/Mono.Cecil.dll'))
        $resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
        $resolver.AddSearchDirectory($plugins); $resolver.AddSearchDirectory($GameManagedDirectory)
        $resolver.AddSearchDirectory((Join-Path (Split-Path $UnityEditor -Parent) 'Data/Managed/UnityEngine'))
        $reader = New-Object Mono.Cecil.ReaderParameters; $reader.AssemblyResolver = $resolver
        function Remove-StartupHooks($type) {
            $removed = 0
            foreach ($method in $type.Methods) {
                foreach ($attribute in @($method.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'UnityEngine.RuntimeInitializeOnLoadMethodAttribute' })) { [void]$method.CustomAttributes.Remove($attribute); $removed++ }
            }
            foreach ($nested in $type.NestedTypes) { $removed += Remove-StartupHooks $nested }
            return $removed
        }
        foreach ($library in Get-ChildItem -LiteralPath $plugins -Filter '*.dll') {
            $module = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($library.FullName, $reader)
            try {
                $removed = 0; foreach ($type in $module.MainModule.Types) { $removed += Remove-StartupHooks $type }
                if ($removed -gt 0) { $temporary = $library.FullName + '.fixture'; $module.Write($temporary); $module.Dispose(); Move-Item -LiteralPath $temporary -Destination $library.FullName -Force }
            } finally { $module.Dispose() }
        }
        [IO.File]::WriteAllText($stampPath, $stamp)
    }

    # ---- the vanilla interior (extracted once per flow/scene/extractor version) ----
    $extractor = Join-Path $PSScriptRoot 'PrepareInterior.py'
    $remap = @("Unity.ProBuilder=$($pluginGuids['Unity.ProBuilder.dll'])", "Unity.AI.Navigation=$($pluginGuids['Unity.AI.Navigation.dll'])")
    $interiorStamp = Get-TextHash ((Get-FileHash -LiteralPath $extractor).Hash + "|$RippedAssets|$Flow|$Scene|" + ($remap -join '|'))
    $interiorStampPath = Join-Path $interior '.stamp'
    if (-not (Test-Path -LiteralPath $interiorStampPath) -or (Get-Content -LiteralPath $interiorStampPath -Raw).Trim() -ne $interiorStamp) {
        if (Test-Path -LiteralPath $interior) { Remove-Item -LiteralPath $interior -Recurse -Force }
        Remove-Item -LiteralPath ($interior + '.meta') -Force -ErrorAction SilentlyContinue
        $prepareArguments = @($extractor, $RippedAssets, $interior, '--flow', $Flow, '--scene', $Scene, '--cache', (Join-Path $ProjectDirectory 'CctvInteriorCache'))
        foreach ($entry in $remap) { $prepareArguments += @('--remap', $entry) }
        & $python.Source @pythonArguments @prepareArguments
        if ($LASTEXITCODE -ne 0) { throw 'PrepareInterior.py failed.' }
        [IO.File]::WriteAllText($interiorStampPath, $interiorStamp)
    }

    # ---- fixture sources (asmdef-owned: the game's Assembly-CSharp.dll is a plugin here) ----
    Write-IfChanged (Join-Path $runtimeFolder 'CctvSpawn.Runtime.asmdef') '{"name":"CctvSpawn.Runtime","allowUnsafeCode":false}'
    Write-IfChanged (Join-Path $editorFolder 'CctvSpawn.Editor.asmdef') '{"name":"CctvSpawn.Editor","references":["CctvSpawn.Runtime"],"includePlatforms":["Editor"]}'
    $runtimeSources = @('CctvSpawnFixture.cs', 'StashEvidence.cs', 'SpawnInstrumentation.cs', 'CctvSpawnFramePacer.cs', 'FixtureRoundManager.cs', 'FixtureStartOfRound.cs',
        'FixtureEntranceTeleport.cs', 'FixtureKillLocalPlayer.cs', 'FixtureLungProp.cs', 'FixtureScanNode.cs', 'FixtureInteractTrigger.cs',
        'FixtureSpawnSyncedObject.cs')
    $runtimeSources += @('MainframePlacementChecks.cs', 'ExteriorEntranceCameraChecks.cs', 'FeatureOverrides.cs', 'FixtureEnemyAICollisionDetect.cs')
    # Native rows that live with the Unity-free regression rows (excluded from that build) and run here.
    $nativeSources = @('CameraDamageNativeChecks.cs', 'SecurityDroneHitNativeChecks.cs')
    Get-ChildItem -LiteralPath $runtimeFolder -Filter '*.cs' | Where-Object { $runtimeSources -notcontains $_.Name -and $nativeSources -notcontains $_.Name } | Remove-Item -Force
    foreach ($source in $runtimeSources) { Copy-IfChanged (Join-Path $PSScriptRoot $source) (Join-Path $runtimeFolder $source) }
    foreach ($source in $nativeSources) { Copy-IfChanged (Join-Path $PSScriptRoot "../CctvGameplayRegression/$source") (Join-Path $runtimeFolder $source) }
    Copy-IfChanged (Join-Path $PSScriptRoot 'CctvSpawnLaunch.cs') (Join-Path $editorFolder 'CctvSpawnLaunch.cs')
    # TMP's default face in the game (LiberationSans SDF); the fixture builds its font asset from the source .ttf.
    $fontFolder = Join-Path $ProjectDirectory 'Assets/CctvFonts'
    [void](New-Item -ItemType Directory -Path $fontFolder -Force)
    Copy-IfChanged (Join-Path $RippedAssets 'Font/LiberationSans.ttf') (Join-Path $fontFolder 'LiberationSans.ttf')

    # ---- the candidate: DLLs under test plus the same runtime files beside them for every candidate ----
    $candidate = Join-Path $ProjectDirectory 'candidate'
    if (Test-Path -LiteralPath $candidate) { Remove-Item -LiteralPath $candidate -Recurse -Force }
    [void](New-Item -ItemType Directory -Path $candidate -Force)
    foreach ($directory in @($CctvAssetDirectory, $CoreAssetDirectory)) {
        Get-ChildItem -LiteralPath $directory -Force | Where-Object { $_.Name -notmatch '\.(dll|pdb)$' -and $_.Name -notmatch '\.deps\.json$' } | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $candidate $_.Name) -Recurse -Force
        }
    }
    Copy-Item -LiteralPath $CctvAssembly -Destination (Join-Path $candidate 'LethalCCTV.dll') -Force
    Copy-Item -LiteralPath $CoreAssembly -Destination (Join-Path $candidate 'Y4NGZCore.dll') -Force
    $cctvHash = (Get-FileHash -LiteralPath $CctvAssembly -Algorithm SHA256).Hash.ToLowerInvariant()
    $coreHash = (Get-FileHash -LiteralPath $CoreAssembly -Algorithm SHA256).Hash.ToLowerInvariant()
    if (-not $Label) { $Label = $cctvHash.Substring(0, 8) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss') }
    $evidence = Join-Path $evidenceRoot $Label
    if (Test-Path -LiteralPath $evidence) { throw "Evidence directory already exists: $evidence (pick another -Label)." }
    [void](New-Item -ItemType Directory -Path $evidence -Force)
    $manifest = @(
        "cctv $cctvHash  <=  $CctvAssembly"
        "core $coreHash  <=  $CoreAssembly"
        "assets  <=  $CctvAssetDirectory ; $CoreAssetDirectory"
        "interior $Flow (scene settings $Scene) seed=$Seed lengthMultiplier=$LengthMultiplier frameRate=$FrameRate tailFrames=$TailFrames support=$(-not $NoSupport) syncedPropsBeforeEvent=$([bool]$SyncedPropsBeforeEvent) purchased=$(([bool]$Purchased).ToString().ToLowerInvariant())  <=  $RippedAssets"
        "editor $UnityEditor"
        "git $((& git -C $repoRoot rev-parse --short HEAD).Trim()) dirty=$([bool](& git -C $repoRoot status --porcelain))"
    )
    if ($DisableMainframe -or $DisableCompanyStashes) {
        $manifest += "featureOverrides mainframeEnabled=$(-not $DisableMainframe) companyStashesEnabled=$(-not $DisableCompanyStashes) (requested; fixture reports bound values)"
    }
    foreach ($item in $ConfigOverride) { $manifest += "config-override=$item" }
    if ($StashCaptureDirectory) { $manifest += "stashCapture $StashCaptureDirectory (timing pass only; graphics enabled)" }
    Get-ChildItem -LiteralPath $candidate -File | Where-Object { $_.Name -match '\.(bundle|meshbundle|json)$' } | Sort-Object Name | ForEach-Object {
        $manifest += "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
    }
    [IO.File]::WriteAllLines((Join-Path $evidence 'inputs.txt'), [string[]]$manifest)
    $manifest | ForEach-Object { Write-Host "FIXTURE_INPUT $_" }

    $passes = switch ($Pass) { 'Both' { @('timing', 'steps') } 'Timing' { @('timing') } 'Steps' { @('steps') } }
    $summary = New-Object System.Collections.Generic.List[string]
    $failures = New-Object System.Collections.Generic.List[string]
    # A red pass keeps its evidence: the fixture writes results.txt, placements.txt and camera-mounts.txt straight into
    # the pass folder, the summary still collects the pass's lines, and summary.txt is written before the run throws,
    # so a failing run can still be diffed with -Compare.
    function Add-PassFailure([string]$pass, [string]$reason) {
        $message = "CCTV spawn fixture $pass pass $reason. See $(Join-Path $evidence "$pass/unity.log")"
        Write-Host $message
        $summary.Add("[$pass] PASS_FAILED $reason")
        $failures.Add($message)
    }
    foreach ($name in $passes) {
        $passDirectory = Join-Path $evidence $name
        [void](New-Item -ItemType Directory -Path $passDirectory -Force)
        $log = Join-Path $passDirectory 'unity.log'
        $arguments = @('-batchmode', '-projectPath', ('"' + $ProjectDirectory + '"'), '-logFile', ('"' + $log + '"'),
            '-executeMethod', 'CctvSpawnLaunch.Run', '-spawnOutput', ('"' + $passDirectory + '"'), '-spawnMode', $name,
            '-cctvAssembly', ('"' + (Join-Path $candidate 'LethalCCTV.dll') + '"'), '-coreAssembly', ('"' + (Join-Path $candidate 'Y4NGZCore.dll') + '"'),
            '-fixtureDependencies', ('"' + $BepInExRoot + '"'), '-interiorRoot', 'Assets/CctvInterior',
            '-seed', $Seed, '-lengthMultiplier', $LengthMultiplier.ToString([Globalization.CultureInfo]::InvariantCulture),
            '-frameRate', $FrameRate, '-tailFrames', $TailFrames)
        if ($NoSupport) { $arguments += '-noSupport' }
        if ($DisableMainframe) { $arguments += '-disableMainframe' }
        if ($DisableCompanyStashes) { $arguments += '-disableCompanyStashes' }
        if ($NoMainframeRoute) { $arguments += '-noMainframeRoute' }
        if ($SyncedPropsBeforeEvent) { $arguments += '-syncedPropsBeforeEvent' }
        if ($Purchased) { $arguments += '-purchased' }
        foreach ($item in $ConfigOverride) { $arguments += @('-configOverride', ('"' + $item + '"')) }
        if ($StashCaptureDirectory -and $name -eq 'timing') {
            $arguments += @('-stashCaptureDirectory', ('"' + $StashCaptureDirectory + '"'))
        } else {
            $arguments += '-nographics'
        }
        Write-Host "=== CCTV spawn fixture: $name pass ==="
        $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
        # The first run of a fresh project imports the interior and compiles the plugins; later runs start warm.
        $deadline = [DateTime]::UtcNow.AddMinutes(40)
        $timedOut = $false
        while (-not $process.WaitForExit(1000)) {
            if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); $timedOut = $true; break }
        }
        $results = Join-Path $passDirectory 'results.txt'
        $hasResults = Test-Path -LiteralPath $results
        if ($timedOut -or -not $hasResults -or -not (Select-String -LiteralPath $results -SimpleMatch 'CCTV SPAWN FIXTURE COMPLETE' -Quiet)) {
            if ($hasResults) { Get-Content -LiteralPath $results }
            if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 60 }
            Add-PassFailure $name $(if ($timedOut) { 'timed out' } else { "failed (exit $($process.ExitCode))" })
        }
        if ($hasResults) {
            foreach ($line in (Get-Content -LiteralPath $results | Where-Object { $_ -match '^(SPAWN_\w+|SUPPORT_SEARCH_SLICE|CONFIG_OVERRIDE|CAMERA_DAMAGE(?:_NOTE|_DETAIL)?|DRONE_HIT(?:_NOTE|_DETAIL)?|MOUNT_(COUNTS|PROBE|VETO)|ALARM_(SOCKET_SIZES|EVIDENCE)|FIXTURE_(WORLD|SYNCED_MARKERS|EVENT|LOAD_WINDOW|APPARATUS|BOOT|TMP|NAVMESH|INSTRUMENTATION|LOG|NOTE|EXCEPTION|PATCH_FAILURE|FEATURE_OVERRIDES|MAINFRAME_OWNER)|FAIL) ' })) {
                Write-Host $line
                $summary.Add("[$name] $line")
            }
        }
        $metrics = Join-Path $passDirectory 'stash-metrics.txt'
        if (Test-Path -LiteralPath $metrics) { Get-Content -LiteralPath $metrics | ForEach-Object { Write-Host $_; $summary.Add("[$name] $_") } }
        else { Add-PassFailure $name 'omitted stash metrics' }
        if ($StashCaptureDirectory -and $name -eq 'timing' -and
            -not @(Get-ChildItem -LiteralPath $StashCaptureDirectory -Filter 'stash-*.png' -File -ErrorAction SilentlyContinue).Count) {
            Add-PassFailure $name 'omitted requested stash PNGs'
        }
        $mainframes = Join-Path $passDirectory 'mainframe-placement.txt'
        if (Test-Path -LiteralPath $mainframes) { Get-Content -LiteralPath $mainframes | ForEach-Object { Write-Host $_; $summary.Add("[$name] $_") } }
        else { Add-PassFailure $name 'omitted mainframe placement evidence' }
        if ($hasResults) {
            Get-Content -LiteralPath $results | Where-Object { $_ -match '^(MAINFRAME_(NATIVE|LAST_RESORT)|PLACEMENT_NATIVE|EXTERIOR_CAMERA_NATIVE) ' } |
                ForEach-Object { Write-Host $_; $summary.Add("[$name] $_") }
        }
        # A hung editor would hang the next pass too.
        if ($timedOut) { break }
    }
    $determinism = @('IDENTICAL')
    if ($passes.Count -eq 2) {
        $timingPlacements = Join-Path $evidence 'timing/placements.txt'; $stepsPlacements = Join-Path $evidence 'steps/placements.txt'
        if ((Test-Path -LiteralPath $timingPlacements) -and (Test-Path -LiteralPath $stepsPlacements)) {
            $determinism = @(Compare-Placements $timingPlacements $stepsPlacements)
        } else {
            $determinism = @('MISSING (a pass wrote no placements.txt)')
        }
        $summary.Add("PLACEMENTS timing-vs-steps: $($determinism[0])")
        Write-Host "PLACEMENTS timing-vs-steps: $($determinism[0])"
        if ($determinism[0] -ne 'IDENTICAL') { $determinism | Select-Object -Skip 0 -First 40 | ForEach-Object { Write-Host $_ } }
    }
    [IO.File]::WriteAllLines((Join-Path $evidence 'summary.txt'), [string[]]($manifest + $summary))
    if ($failures.Count -gt 0) { throw "CCTV spawn fixture failed; evidence kept in $evidence`n$($failures -join "`n")" }
    Write-Host "CCTV spawn fixture finished. Evidence: $evidence"
    if ($determinism[0] -ne 'IDENTICAL') { exit 1 }
}
finally {
    # Own scratch: the per-run candidate copy. The project's stamps and caches stay for the next run.
    $candidateDirectory = Join-Path $ProjectDirectory 'candidate'
    if (Test-Path -LiteralPath $candidateDirectory) { Remove-Item -LiteralPath $candidateDirectory -Recurse -Force -ErrorAction SilentlyContinue }
    if ($fixtureDefaulted) { Exit-FixtureLock -Path $ProjectDirectory }
}
