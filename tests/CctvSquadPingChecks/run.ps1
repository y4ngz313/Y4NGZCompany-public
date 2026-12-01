# One reused Unity 2022.3 + HDRP 14.0.8 fixture project with two isolated compilation units:
#   Stub*   - production ping/outline/lease SOURCES compiled against small game/network stubs
#             (host rejection, expiry, identity, feed-profile immutability).
#   Native* - the BUILT LethalCCTV.dll and Y4NGZCore.dll, loaded by reflection against the
#             installed game assemblies. Real Camera.Render, NightVisionBaker, outline composite,
#             CameraRenderProfile leases, FeedGuard and CCTVVanillaMonitorDisplay.Tick.
# The project lives under the worktree's artifacts root, never inside the worktree.
# Bundles are read in place or copied beside the fixture DLL that loads them; nothing is rebuilt or replaced.
param(
    [string]$UnityEditor,
    [string]$ProjectDirectory,
    [string]$CctvAssembly,
    [string]$CoreAssembly,
    [string]$OutlineBundle,
    [string]$NightVisionBundle,
    [ValidateSet('All', 'Logic', 'Native')][string]$Check = 'All',
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExRoot = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Current/BepInEx"
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function Resolve-FullPath([string]$path) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path) }
if (-not $UnityEditor) {
    # Numeric 2022.3.<patch>f<build> ordering; the game's own 2022.3.9f1 wins when present.
    $editors = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $preferred = Join-Path $editors '2022.3.9f1/Editor/Unity.exe'
    if (Test-Path -LiteralPath $preferred) { $UnityEditor = $preferred }
    else {
        $version = Get-ChildItem -LiteralPath $editors -Directory -ErrorAction SilentlyContinue |
            ForEach-Object { if ($_.Name -match '^2022\.3\.(\d+)f(\d+)$') { [pscustomobject]@{ Directory = $_; Patch = [int]$Matches[1]; Build = [int]$Matches[2] } } } |
            Sort-Object Patch, Build -Descending | Select-Object -First 1
        if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
        $UnityEditor = Join-Path $version.Directory.FullName 'Editor/Unity.exe'
    }
}
if (-not $ProjectDirectory) {
    $artifactsRoot = (& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repoRoot '.agents/scripts/artifacts-root.ps1') -RepoRoot $repoRoot | Select-Object -Last 1).Trim()
    $ProjectDirectory = Join-Path $artifactsRoot 'cctv-squad-ping-fixture'
}
$ProjectDirectory = [IO.Path]::GetFullPath($ProjectDirectory)
if ($ProjectDirectory.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "The fixture project must live outside the worktree (got $ProjectDirectory)."
}
if (-not $CctvAssembly) { $CctvAssembly = Join-Path $repoRoot 'src/LethalCCTV/bin/Debug/LethalCCTV.dll' }
if (-not $CoreAssembly) { $CoreAssembly = Join-Path $repoRoot 'src/Y4NGZCore/bin/Debug/Y4NGZCore.dll' }
if (-not $OutlineBundle) { $OutlineBundle = Join-Path $repoRoot 'runtime-assets/y4ngz-outlinehalo.lethalbundle' }
if (-not $NightVisionBundle) { $NightVisionBundle = Join-Path $repoRoot 'runtime-assets/lethalcctv-nightvision.shaderbundle' }
$CctvAssembly = Resolve-FullPath $CctvAssembly; $CoreAssembly = Resolve-FullPath $CoreAssembly
$OutlineBundle = Resolve-FullPath $OutlineBundle; $NightVisionBundle = Resolve-FullPath $NightVisionBundle
$required = [ordered]@{ '-OutlineBundle' = $OutlineBundle }
if ($Check -ne 'Logic') {
    $required['-CctvAssembly'] = $CctvAssembly; $required['-CoreAssembly'] = $CoreAssembly
    $required['-NightVisionBundle'] = $NightVisionBundle
    $required['-GameManagedDirectory'] = (Join-Path $GameManagedDirectory 'Assembly-CSharp.dll')
    $required['-BepInExRoot'] = (Join-Path $BepInExRoot 'core/0Harmony.dll')
}
foreach ($entry in $required.GetEnumerator()) {
    if (-not (Test-Path -LiteralPath $entry.Value -PathType Leaf)) { throw "$($entry.Key) input missing: $($entry.Value). Build the Debug projects or pass the path explicitly; this runner never exports or replaces bundles." }
}

$assets = Join-Path $ProjectDirectory 'Assets'
$stubRuntime = Join-Path $assets 'StubRuntime'; $stubEditor = Join-Path $assets 'StubEditor'
$nativeRuntime = Join-Path $assets 'NativeRuntime'; $nativeEditor = Join-Path $assets 'NativeEditor'
$plugins = Join-Path $assets 'Plugins'; $fixture = Join-Path $ProjectDirectory 'fixture'
# Older layouts compiled loose scripts into Assembly-CSharp, which would collide with the game's
# Assembly-CSharp.dll plugin. Only asmdef-owned folders remain.
foreach ($legacy in @('Runtime', 'Editor')) { $old = Join-Path $assets $legacy; if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force; Remove-Item -LiteralPath ($old + '.meta') -Force -ErrorAction SilentlyContinue } }
foreach ($native in @($nativeRuntime, $nativeEditor)) {
    if (Test-Path -LiteralPath $native) { Remove-Item -LiteralPath $native -Recurse -Force }
}
foreach ($folder in @($stubRuntime, $stubEditor, $fixture, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), '{"dependencies":{"com.unity.render-pipelines.high-definition":"14.0.8","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.physics":"1.0.0","com.unity.modules.particlesystem":"1.0.0","com.unity.modules.ai":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.video":"1.0.0","com.unity.modules.ui":"1.0.0","com.unity.modules.uielements":"1.0.0","com.unity.modules.terrain":"1.0.0","com.unity.modules.terrainphysics":"1.0.0","com.unity.modules.vr":"1.0.0","com.unity.modules.xr":"1.0.0"}}')
$hdrpReferences = '"Unity.RenderPipelines.HighDefinition.Runtime","Unity.RenderPipelines.Core.Runtime"'
[IO.File]::WriteAllText((Join-Path $stubRuntime 'CctvPingStubs.Runtime.asmdef'), "{`"name`":`"CctvPingStubs.Runtime`",`"references`":[$hdrpReferences],`"overrideReferences`":true,`"precompiledReferences`":[],`"autoReferenced`":false,`"allowUnsafeCode`":true}")
[IO.File]::WriteAllText((Join-Path $stubEditor 'CctvPingStubs.Editor.asmdef'), "{`"name`":`"CctvPingStubs.Editor`",`"references`":[`"CctvPingStubs.Runtime`",$hdrpReferences],`"includePlatforms`":[`"Editor`"],`"overrideReferences`":true,`"precompiledReferences`":[],`"autoReferenced`":false}")
[IO.File]::WriteAllText((Join-Path $stubRuntime 'AssemblyInfo.cs'), '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CctvPingStubs.Editor")]')

# Stub unit: production sources, copied verbatim. The outline module is Core's; the CCTV
# bridge that drives it stays in LethalCCTV.
$sourceRoot = Join-Path $repoRoot 'src/LethalCCTV/ShipSystems/Surveillance'
$renderingRoot = Join-Path $repoRoot 'src/Y4NGZCore/ShipSystems/Rendering'
$stubSources = @((Join-Path $sourceRoot 'CctvSquadPing.cs'), (Join-Path $sourceRoot 'CctvPingTargetPath.cs'), (Join-Path $sourceRoot 'CctvOutlineEffectBridge.cs'))
# OffscreenTextRig.cs needs TextMeshPro, which this stub project does not reference, and no copied source uses it.
$stubSources += @(Get-ChildItem -LiteralPath $renderingRoot -Filter '*.cs' -File | Where-Object Name -ne 'OffscreenTextRig.cs' | ForEach-Object FullName)
$stubSources += @(Get-ChildItem -LiteralPath (Join-Path $renderingRoot 'Outlines') -Filter '*.cs' -File | ForEach-Object FullName)
# The stub folder is flat, so two sources with one file name would silently overwrite each other.
$collision = @($stubSources | Group-Object { [IO.Path]::GetFileName($_) } | Where-Object Count -GT 1 | Select-Object -First 1)
if ($collision.Count -gt 0) { throw "Stub sources share the file name $($collision[0].Name): $($collision[0].Group -join ', ')" }
Get-ChildItem -LiteralPath $stubRuntime -Filter '*.cs' -File | Where-Object Name -NE 'AssemblyInfo.cs' | Remove-Item -Force
foreach ($source in $stubSources) { Copy-Item -LiteralPath $source -Destination $stubRuntime -Force }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GameStubs.cs') -Destination $stubRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EditorChecks.cs') -Destination $stubEditor -Force

function Invoke-FixtureUnity([string]$name, [string[]]$arguments, [int]$minutes) {
    $log = Join-Path $ProjectDirectory ($name + '.log')
    $all = @('-batchmode', '-projectPath', ('"' + $ProjectDirectory + '"'), '-logFile', ('"' + $log + '"')) + $arguments
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $all -WindowStyle Hidden -PassThru
    $deadline = [DateTime]::UtcNow.AddMinutes($minutes)
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Unity $name timed out. See $log" }
    }
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Log = $log }
}
function Assert-FixtureRun($run, [string]$marker) {
    if ($run.ExitCode -ne 0 -or -not (Select-String -LiteralPath $run.Log -SimpleMatch $marker -Quiet)) {
        Get-Content -LiteralPath $run.Log -Tail 60
        throw "CCTV squad ping checks failed. See $($run.Log)"
    }
    Select-String -LiteralPath $run.Log -Pattern '^(PASS|FAIL|HDRP_\w+|FRAME_BUDGET|TICK_TIMING|FIXTURE_\w+) |^CCTV_LOG .*\[FeedGuard\]|^CCTV .*CHECKS PASSED' | ForEach-Object { $_.Line }
}

if ($Check -ne 'Native') {
    $run = Invoke-FixtureUnity 'logic-and-buffer' @('-executeMethod', 'CctvSquadPingChecks.Run', '-reviewOutput', ('"' + $ProjectDirectory + '"'), '-outlineBundle', ('"' + $OutlineBundle + '"'), '-quit') 15
    Assert-FixtureRun $run 'CCTV SQUAD PING CHECKS PASSED'
}
if ($Check -eq 'Logic') { Write-Host "CCTV squad ping logic checks passed. Evidence: $ProjectDirectory"; return }

# Native unit. Game assemblies go into Assets/Plugins; every assembly an installed package already
# provides (HDRP, Core RP, Burst, Mathematics, ugui, ...) is left out so the editor sees one copy.
if (-not (Test-Path -LiteralPath (Join-Path $ProjectDirectory 'Library/PackageCache'))) {
    $resolve = Invoke-FixtureUnity 'package-resolve' @('-quit') 20
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectDirectory 'Library/PackageCache'))) { throw "Package resolution failed. See $($resolve.Log)" }
}
$packageAssemblies = @{}
Get-ChildItem -LiteralPath (Join-Path $ProjectDirectory 'Library/PackageCache') -Recurse -File -Include '*.asmdef', '*.dll' | ForEach-Object {
    if ($_.Extension -eq '.dll') { $packageAssemblies[$_.BaseName] = $true }
    else { try { $packageAssemblies[(Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).name] = $true } catch {} }
}
[void](New-Item -ItemType Directory -Path $plugins -Force)
$wanted = @{}
foreach ($library in Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll') {
    if ($library.Name -match '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)' -or $packageAssemblies.ContainsKey($library.BaseName)) { continue }
    $wanted[$library.Name] = $library.FullName
}
foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) { $wanted[$name] = Join-Path $BepInExRoot "core/$name" }
Get-ChildItem -LiteralPath $plugins -Filter '*.dll' | Where-Object { -not $wanted.ContainsKey($_.Name) } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force; Remove-Item -LiteralPath ($_.FullName + '.meta') -Force -ErrorAction SilentlyContinue }
$stampPath = Join-Path $plugins 'staged-from.txt'
$stamp = ($wanted.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)|$((Get-Item -LiteralPath $_.Value).Length)|$((Get-Item -LiteralPath $_.Value).LastWriteTimeUtc.Ticks)" }) -join "`n"
if (-not (Test-Path -LiteralPath $stampPath) -or (Get-Content -LiteralPath $stampPath -Raw) -ne $stamp) {
    foreach ($entry in $wanted.GetEnumerator()) { Copy-Item -LiteralPath $entry.Value -Destination (Join-Path $plugins $entry.Name) -Force }
    # Installed game libraries target a newer player; their global startup hooks cannot run in the
    # editor. Remove only RuntimeInitializeOnLoadMethod attributes from the fixture copies.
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

# Compile the native unit only after its Harmony/game dependencies have been staged.
foreach ($folder in @($nativeRuntime, $nativeEditor)) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
[IO.File]::WriteAllText((Join-Path $nativeRuntime 'CctvNative.Runtime.asmdef'), "{`"name`":`"CctvNative.Runtime`",`"references`":[$hdrpReferences],`"overrideReferences`":true,`"precompiledReferences`":[`"0Harmony.dll`",`"Assembly-CSharp.dll`",`"Unity.Netcode.Runtime.dll`"],`"autoReferenced`":false}")
[IO.File]::WriteAllText((Join-Path $nativeEditor 'CctvNative.Editor.asmdef'), "{`"name`":`"CctvNative.Editor`",`"references`":[`"CctvNative.Runtime`",$hdrpReferences],`"includePlatforms`":[`"Editor`"],`"overrideReferences`":true,`"precompiledReferences`":[],`"autoReferenced`":false}")
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CctvSquadPingHdrpChecks.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RegistryChecks.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RegistryFixtureItem.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FixtureScanNode.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SchedulerChecks.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HintHostChecks.cs') -Destination $nativeRuntime -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'HdrpLaunch.cs') -Destination $nativeEditor -Force

# Candidate DLLs and bundles sit outside Assets/ in one folder per package, exactly as the profile's
# plugin folders lay them out. Each loader resolves beside its own assembly: the outline bundle
# (deployed as .bundle) beside Y4NGZCore.dll, the night-vision bundle beside LethalCCTV.dll.
# fixture/ is the shipped layout (night-vision bake); fixture-raw/ omits the night-vision bundle, so
# the baker copies raw source to a separate display before compositing the outline.
$fixtureRaw = Join-Path $ProjectDirectory 'fixture-raw'
foreach ($directory in @($fixture, $fixtureRaw)) {
    # Drop inputs staged flat in one folder and the outline bundle under its former y4ngz-outlineeffect name, so
    # only the per-package layout of the current inputs remains.
    foreach ($stale in @('LethalCCTV.dll', 'Y4NGZCore.dll', 'y4ngz-outlineeffect.bundle', 'lethalcctv-nightvision.shaderbundle', 'Y4NGZCore\y4ngz-outlineeffect.bundle')) {
        Remove-Item -LiteralPath (Join-Path $directory $stale) -Force -ErrorAction SilentlyContinue
    }
    foreach ($package in @('LethalCCTV', 'Y4NGZCore')) { [void](New-Item -ItemType Directory -Path (Join-Path $directory $package) -Force) }
}
Remove-Item -LiteralPath (Join-Path $fixtureRaw 'LethalCCTV\lethalcctv-nightvision.shaderbundle') -Force -ErrorAction SilentlyContinue
$inputs = [ordered]@{
    'LethalCCTV\LethalCCTV.dll' = $CctvAssembly
    'LethalCCTV\lethalcctv-nightvision.shaderbundle' = $NightVisionBundle
    'Y4NGZCore\Y4NGZCore.dll' = $CoreAssembly
    'Y4NGZCore\y4ngz-outlinehalo.bundle' = $OutlineBundle
}
$manifest = foreach ($entry in $inputs.GetEnumerator()) {
    $hash = (Get-FileHash -LiteralPath $entry.Value -Algorithm SHA256).Hash
    foreach ($directory in @($fixture, $fixtureRaw)) {
        if ($directory -eq $fixtureRaw -and $entry.Key -eq 'LethalCCTV\lethalcctv-nightvision.shaderbundle') { continue }
        $destination = Join-Path $directory $entry.Key
        Copy-Item -LiteralPath $entry.Value -Destination $destination -Force
        if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $hash) { throw "Fixture copy of $($entry.Key) does not match its source." }
    }
    "$hash  $($entry.Key)  <=  $($entry.Value)"
}
$pinned = Join-Path $repoRoot 'runtime-assets/lgucontracts.bundle'
if (Test-Path -LiteralPath $pinned) { $manifest += "$((Get-FileHash -LiteralPath $pinned -Algorithm SHA256).Hash)  lgucontracts.bundle (pinned, not loaded by this suite)  <=  $pinned" }
$manifest += "git $((& git -C $repoRoot rev-parse --short HEAD).Trim()) dirty=$([bool](& git -C $repoRoot status --porcelain))"
[IO.File]::WriteAllLines((Join-Path $fixture 'inputs.sha256'), [string[]]$manifest)
$manifest | ForEach-Object { Write-Host "FIXTURE_INPUT $_" }

foreach ($mode in @(@{ Name = 'baked'; Directory = $fixture }, @{ Name = 'raw'; Directory = $fixtureRaw })) {
    $evidence = Join-Path $ProjectDirectory ('evidence/' + $mode.Name)
    [void](New-Item -ItemType Directory -Path $evidence -Force)
    Get-ChildItem -LiteralPath $evidence -File | Remove-Item -Force
    Write-Host "=== native HDRP run: $($mode.Name) feed path ==="
    $run = Invoke-FixtureUnity ('hdrp-' + $mode.Name) @('-executeMethod', 'CctvSquadPingHdrpLaunch.Run', '-reviewOutput', ('"' + $evidence + '"'),
        '-feedPath', $mode.Name,
        '-cctvAssembly', ('"' + (Join-Path $mode.Directory 'LethalCCTV\LethalCCTV.dll') + '"'), '-coreAssembly', ('"' + (Join-Path $mode.Directory 'Y4NGZCore\Y4NGZCore.dll') + '"'),
        '-fixtureDependencies', ('"' + $BepInExRoot + '"')) 20
    Assert-FixtureRun $run 'CCTV HDRP OUTLINE CHECKS PASSED'
}
Write-Host "CCTV squad ping checks passed. Evidence: $(Join-Path $ProjectDirectory 'evidence') (baked/ and raw/: screenshots, results.txt); logs: $ProjectDirectory"
