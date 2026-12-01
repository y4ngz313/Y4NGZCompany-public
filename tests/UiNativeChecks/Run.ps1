# Y4NGZUI drawn natively: Hairline's XP token strip chrome (TS1, TS2) and an Immersive chat label on the light (CH1).
#
# Loads one compiled Y4NGZUI.dll and its Y4NGZCore.dll by path inside a batch-mode Unity 2022.3 editor
# with a graphics device, with the theme bundle staged beside them as in a profile. It attaches Hairline's
# token strip chrome to a strip built as Y4NGZUpgrades builds it under vanilla's EndgameStats/LevelUp/
# LevelUpBox and judges the drawn rects in canvas units, then renders a chat label through the light's
# stencil writer and judges the read-back pixels (UiNativeChecks.cs says what is real and what the fixture
# supplies). Base and head runs differ only in -UiAssembly/-CoreAssembly:
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests/UiNativeChecks/Run.ps1 `
#     -ProjectDirectory '<artifacts>\native\ui-project' -Label head `
#     -UiAssembly src\Y4NGZUI\bin\Debug\Y4NGZUI.dll -CoreAssembly src\Y4NGZCore\bin\Debug\Y4NGZCore.dll
#
# Writes <ProjectDirectory>\results\<label>-<timestamp>\{results.txt,dump.txt,chat-marks.png,unity.log,inputs.txt}
# and stages the inputs in its inputs\ folder. Exit 0 when every row passes, 1 when a row fails, 2 for
# every harness failure: bad inputs, staging, a Unity exit other than 0/1, no results.txt, a stall
# (unity.log not growing for 5 minutes) or the timeout. The project directory must be outside the
# repository; it is reused between runs (Library cache, the staged game libraries and TMP shaders).
param(
    [Parameter(Mandatory = $true)][string]$UiAssembly,
    [Parameter(Mandatory = $true)][string]$CoreAssembly,
    # Default: <repo>\runtime-assets\y4ngz-ui-themes.bundle.
    [string]$ThemesBundlePath,
    [Parameter(Mandatory = $true)][string]$ProjectDirectory,
    [string]$Label = 'unlabelled',
    [string]$UnityEditor,
    # Default: TMP Essential Resources.unitypackage of the newest TextMesh Pro 3 in Unity's package cache.
    [string]$TextMeshProResources,
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExCoreDirectory = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Pilot/BepInEx/core",
    [int]$TimeoutMinutes = 15
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Only row verdicts use 0 and 1: any terminating error below is a harness failure.
trap {
    Write-Host "HARNESS FAILURE: $($_.Exception.Message)"
    exit 2
}
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$StallMinutes = 5

function Resolve-FullPath([string]$path) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path) }
function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }

$ProjectDirectory = Resolve-FullPath $ProjectDirectory
if ($ProjectDirectory.StartsWith($repoRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or $ProjectDirectory -ieq $repoRoot) {
    throw "-ProjectDirectory must be outside the repository: $ProjectDirectory"
}
if ($Label -notmatch '^[A-Za-z0-9._-]+$') { throw "-Label may only contain letters, digits, '.', '_' and '-': $Label" }
$UiAssembly = Resolve-FullPath $UiAssembly
$CoreAssembly = Resolve-FullPath $CoreAssembly
if (-not $ThemesBundlePath) { $ThemesBundlePath = Join-Path $repoRoot 'runtime-assets/y4ngz-ui-themes.bundle' }
$ThemesBundlePath = Resolve-FullPath $ThemesBundlePath
foreach ($file in @($UiAssembly, $CoreAssembly, $ThemesBundlePath)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Input not found: $file" }
}
$bepInExCoreFiles = @('BepInEx.dll', '0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
foreach ($folder in @($GameManagedDirectory, $BepInExCoreDirectory)) {
    if (-not (Test-Path -LiteralPath $folder -PathType Container)) { throw "Required folder not found: $folder" }
}
foreach ($name in $bepInExCoreFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $BepInExCoreDirectory $name) -PathType Leaf)) { throw "-BepInExCoreDirectory lacks $name" }
}

# Unity 2022.3, newest patch by number (the installed game is 2022.3.62).
if (-not $UnityEditor) {
    $hub = Join-Path $env:ProgramFiles 'Unity/Hub/Editor'
    $version = Get-ChildItem -LiteralPath $hub -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { if ($_.Name -match '^2022\.3\.(\d+)f(\d+)$') { [pscustomobject]@{ Directory = $_; Patch = [int]$Matches[1]; Build = [int]$Matches[2] } } } |
        Sort-Object Patch, Build -Descending | Select-Object -First 1
    if (-not $version) { throw 'Pass -UnityEditor pointing to a Unity 2022.3 editor executable.' }
    $UnityEditor = Join-Path $version.Directory.FullName 'Editor/Unity.exe'
}
if (-not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) { throw "Unity editor not found: $UnityEditor" }
if (-not $TextMeshProResources) {
    $packageCache = Join-Path $env:LOCALAPPDATA 'Unity/cache/packages/packages.unity.com'
    $textMeshPro = Get-ChildItem -LiteralPath $packageCache -Directory -Filter 'com.unity.textmeshpro@3.*' -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Name -replace '^com\.unity\.textmeshpro@', '') } -Descending | Select-Object -First 1
    if (-not $textMeshPro) { throw 'Pass -TextMeshProResources pointing to TextMesh Pro 3''s TMP Essential Resources.unitypackage.' }
    $TextMeshProResources = Join-Path $textMeshPro.FullName 'Package Resources/TMP Essential Resources.unitypackage'
}
$TextMeshProResources = Resolve-FullPath $TextMeshProResources
if (-not (Test-Path -LiteralPath $TextMeshProResources -PathType Leaf)) { throw "Input not found: $TextMeshProResources" }

# ── Project skeleton ────────────────────────────────────────────────────────────────────────────
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
$plugins = Join-Path $ProjectDirectory 'Assets/Plugins'
foreach ($folder in @($editorRoot, $plugins, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
$modules = 'ui', 'imgui', 'uielements', 'animation', 'audio', 'physics', 'physics2d', 'assetbundle', 'imageconversion'
$manifest = '{"dependencies":{' + (($modules | ForEach-Object { '"com.unity.modules.' + $_ + '":"1.0.0"' }) -join ',') + '}}'
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), $manifest)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UiNativeChecks.cs') -Destination $editorRoot -Force

# Installed game libraries, staged once per project, with only their RuntimeInitializeOnLoadMethod
# startup hooks removed (they cannot run in an editor), as the Blacksite runner does.
$stagedMarker = Join-Path $plugins 'staged-from.txt'
$stagedFrom = "$GameManagedDirectory|$BepInExCoreDirectory"
if (-not (Test-Path -LiteralPath $stagedMarker) -or (Get-Content -LiteralPath $stagedMarker -Raw).Trim() -ne $stagedFrom) {
    Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll' |
        Where-Object Name -NotMatch '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)' |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plugins -Force }
    Copy-Item -LiteralPath (Join-Path $GameManagedDirectory 'UnityEngine.UI.dll') -Destination $plugins -Force
    foreach ($name in $bepInExCoreFiles) { Copy-Item -LiteralPath (Join-Path $BepInExCoreDirectory $name) -Destination $plugins -Force }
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
    $resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
    $resolver.AddSearchDirectory($plugins)
    $resolver.AddSearchDirectory($GameManagedDirectory)
    $resolver.AddSearchDirectory((Join-Path (Split-Path $UnityEditor -Parent) 'Data/Managed/UnityEngine'))
    $reader = New-Object Mono.Cecil.ReaderParameters
    $reader.AssemblyResolver = $resolver
    foreach ($library in Get-ChildItem -LiteralPath $plugins -Filter '*.dll') {
        $module = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($library.FullName, $reader)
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
        }
        finally { $module.Dispose() }
    }
    [IO.File]::WriteAllText($stagedMarker, $stagedFrom)
}

# TextMesh Pro's shaders, staged once per project from the package's own resources: the theme bundle's
# fonts are rebound to TextMeshPro/Distance Field, and CH1 draws with it. Only Assets/TextMesh Pro/Shaders.
$shadersMarker = Join-Path $ProjectDirectory 'tmp-shaders-from.txt'
if (-not (Test-Path -LiteralPath $shadersMarker) -or (Get-Content -LiteralPath $shadersMarker -Raw).Trim() -ne $TextMeshProResources) {
    $unpacked = Join-Path $ProjectDirectory 'tmp-essentials'
    [void](New-Item -ItemType Directory -Path $unpacked -Force)
    & (Join-Path $env:SystemRoot 'System32/tar.exe') -xzf $TextMeshProResources -C $unpacked
    if ($LASTEXITCODE -ne 0) { throw "tar could not unpack $TextMeshProResources" }
    $copied = 0
    foreach ($entry in Get-ChildItem -LiteralPath $unpacked -Directory) {
        $pathName = Join-Path $entry.FullName 'pathname'
        $asset = Join-Path $entry.FullName 'asset'
        if (-not (Test-Path -LiteralPath $pathName) -or -not (Test-Path -LiteralPath $asset)) { continue }
        $assetPath = (Get-Content -LiteralPath $pathName -TotalCount 1).Trim()
        if (-not $assetPath.StartsWith('Assets/TextMesh Pro/Shaders/', [StringComparison]::Ordinal)) { continue }
        $destination = Join-Path $ProjectDirectory $assetPath
        [void](New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force)
        Copy-Item -LiteralPath $asset -Destination $destination -Force
        if (Test-Path -LiteralPath "$asset.meta") { Copy-Item -LiteralPath "$asset.meta" -Destination "$destination.meta" -Force }
        $copied++
    }
    if ($copied -eq 0) { throw "$TextMeshProResources holds no Assets/TextMesh Pro/Shaders files" }
    Write-Host "TextMesh Pro shaders staged: $copied files from $TextMeshProResources"
    [IO.File]::WriteAllText($shadersMarker, $TextMeshProResources)
}

# ── Inputs, staged per run: Y4NGZUI loads the theme bundle from the folder of Y4NGZUI.dll ──────────
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $ProjectDirectory "results/$Label-$stamp"
$inputs = Join-Path $results 'inputs'
[void](New-Item -ItemType Directory -Path $inputs -Force)
$staged = [ordered]@{}
foreach ($source in @($UiAssembly, $CoreAssembly)) {
    Copy-Item -LiteralPath $source -Destination $inputs
    $pdb = [IO.Path]::ChangeExtension($source, '.pdb')
    if (Test-Path -LiteralPath $pdb) { Copy-Item -LiteralPath $pdb -Destination $inputs }
    $staged[$source] = Join-Path $inputs (Split-Path $source -Leaf)
}
$staged[$ThemesBundlePath] = Join-Path $inputs 'y4ngz-ui-themes.bundle'
Copy-Item -LiteralPath $ThemesBundlePath -Destination $staged[$ThemesBundlePath]
$uiStaged = $staged[$UiAssembly]
$coreStaged = $staged[$CoreAssembly]

# Provenance only: a copy of this runner outside a checkout records no git state.
$gitState = 'no git state'
$previous = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $gitHead = @(& git -C $repoRoot rev-parse HEAD 2>$null) | Select-Object -First 1
    $gitDirty = @(& git -C $repoRoot status --porcelain 2>$null | Where-Object { $_ }).Count
    if ($LASTEXITCODE -eq 0 -and $gitHead) { $gitState = "head $gitHead, $gitDirty uncommitted" }
}
catch { }
finally { $ErrorActionPreference = $previous }
$provenance = @("label $Label", "runner $PSScriptRoot ($gitState)", "unity $UnityEditor", "textmeshpro $TextMeshProResources sha256 $(Get-Sha256 $TextMeshProResources)")
foreach ($entry in $staged.GetEnumerator()) { $provenance += "$($entry.Value) <- $($entry.Key) sha256 $(Get-Sha256 $entry.Value)" }
$provenance | Set-Content -LiteralPath (Join-Path $results 'inputs.txt') -Encoding UTF8

# ── Run ─────────────────────────────────────────────────────────────────────────────────────────
$logPath = Join-Path $results 'unity.log'
function Quote([string]$value) { '"' + $value + '"' }
$arguments = @(
    '-batchmode', '-projectPath', (Quote $ProjectDirectory),
    '-executeMethod', 'UiNativeChecks.Run',
    '-logFile', (Quote $logPath),
    '-uiAssembly', (Quote $uiStaged),
    '-coreAssembly', (Quote $coreStaged),
    '-resultsDirectory', (Quote $results),
    '-fixtureLabel', $Label
)
$provenance | ForEach-Object { Write-Host $_ }
Write-Host "Results: $results"
$process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
# Touching Handle keeps ExitCode readable after the process exits.
$null = $process.Handle
$deadline = [DateTime]::UtcNow.AddMinutes($TimeoutMinutes)
$logLength = -1L
$logGrewAt = [DateTime]::UtcNow
while (-not $process.WaitForExit(1000)) {
    $now = [DateTime]::UtcNow
    $length = if (Test-Path -LiteralPath $logPath) { (Get-Item -LiteralPath $logPath).Length } else { 0L }
    if ($length -ne $logLength) { $logLength = $length; $logGrewAt = $now }
    $reason = $null
    if ($now -gt $deadline) { $reason = "timed out after $TimeoutMinutes minutes" }
    elseif (($now - $logGrewAt).TotalMinutes -ge $StallMinutes) { $reason = "stalled: unity.log did not grow for $StallMinutes minutes" }
    if ($reason) {
        $process.Kill()
        throw "UI native checks $reason. See $logPath"
    }
}
$resultText = Join-Path $results 'results.txt'
if (($process.ExitCode -ne 0 -and $process.ExitCode -ne 1) -or -not (Test-Path -LiteralPath $resultText)) {
    if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Tail 60 }
    throw "UI native checks harness failure (Unity exit $($process.ExitCode)). See $logPath"
}
Get-Content -LiteralPath $resultText
Write-Host "Dump: $(Join-Path $results 'dump.txt')"
exit $process.ExitCode
