<#
.SYNOPSIS
    RETIRED. Staged the pre-split, single-package Y4NGZCompany build. Use stage-all.ps1.
.DESCRIPTION
    This script stages the PRE-#393 package layout: one Y4NGZCompany.dll carrying the
    contracts, CCTV, blood FX, atmosphere and core code together, with every asset from
    all five of those areas in one Thunderstore package.

    That layout no longer exists. Since #393 the assembly is five plugins in five
    packages (Contracted, LethalCCTV, Y4NGZCore, Y4NGZBloodFX, Y4NGZAtmosphere), each
    with its own DLL, its own assets, its own manifest and its own dependency list.
    Running this script would build a Y4NGZCompany.dll that no longer contains the CCTV
    or blood FX or audio code, then fail looking for the CCTV and blood FX payloads that
    those projects now own - and if it somehow succeeded it would publish a package that
    silently drops four fifths of the mod.

    Use release\stage-all.ps1 instead. It stages all five packages, or any subset via
    -Package, with the same -Version / -SkipBuild / -NoZip / -Verify switches.

    Kept, rather than deleted, only as the reference for the layout decisions stage-all
    inherits: root-level loose payload plus plugins\ for whole directories, the
    mod-manager routing check, and the manifest validation rules.
.EXAMPLE
    # What to run now:
    .\stage-all.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [switch]$SkipBuild,
    [switch]$NoZip,
    [switch]$Verify,

    [string]$BundleSourceDir,
    [string]$BundyBundleSourcePath,
    [string]$WebsiteUrl = "https://github.com/y4ngz313",

    # Deliberate friction. Nothing in the current tree produces the package this script
    # describes, so a run is far more likely to be a mistake than an intent.
    [switch]$IUnderstandThisStagesThePreSplitLayout
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

if (-not $IUnderstandThisStagesThePreSplitLayout) {
    throw @"
stage-y4ngz-company.ps1 is RETIRED.

It stages the pre-#393 single-package layout, which the source tree no longer builds.
Use release\stage-all.ps1, which stages all five packages:

    .\stage-all.ps1 -Version $Version

Pass -IUnderstandThisStagesThePreSplitLayout only if you are deliberately reproducing
an old release from an old checkout.
"@
}

$PackageName = "Y4NGZCompany"
$PackageNamespace = "y4ngz313"
$PackageId = "$PackageNamespace-$PackageName"
$Description = "Contracts, quota consequences, facility security, ship systems, CCTV, and escalations for Lethal Company."

$RepoRoot = Split-Path $PSScriptRoot -Parent
$ProjectPath = Join-Path $RepoRoot "src\Y4NGZCompany\Y4NGZCompany.csproj"
$OutputDir = Join-Path $RepoRoot "src\Y4NGZCompany\bin\Release"
$StagingRoot = Join-Path $PSScriptRoot "staging"
$DistDir = Join-Path $PSScriptRoot "dist"
$StagePath = Join-Path $StagingRoot $PackageName
$PluginStagePath = Join-Path $StagePath "plugins"
$BuildDeploySink = Join-Path $PSScriptRoot "build-deploy-sink"

$Dependencies = @(
    "BepInEx-BepInExPack-5.4.2305",
    "Evaisa-LethalLib-1.2.0",
    "TeamXiaolan-DawnLib-0.9.25",
    "Sigurd-CSync-5.0.1",
    "xilophor-LethalNetworkAPI-3.4.2",
    "Rune580-LethalCompany_InputUtils-0.7.13"
)

$OptionalIntegrations = @(
    "OpenBodyCams",
    "LethalLevelLoader",
    "TerminalStuff",
    "LethalConstellations",
    "PathfindingLib",
    "FacilityMeltdown",
    "Y4NGZInteractions"
)

$RequiredPayloadFiles = @(
    "bundy.bundle",
    "bundy_paired_actions.json",
    "lgucontracts.bundle",
    "monitortakeover.lethalbundle",
    "lethalcctv-camera.meshbundle",
    "lethalcctv-nightvision.shaderbundle",
    "y4ngz-cctv-stationprops.stationbundle",
    "y4ngz-cctv-playeranimations.lethalbundle",
    "y4ngz-cctv-operator.manifest.json",
    "y4ngz-cctv-viewmodel.animationbundle",
    "y4ngz-cctv-operator-viewmodel.manifest.json",
    "y4ngz-outlineeffect.bundle",
    "y4ngz-bloodfx.bundle",
    "y4ngz-bloodfx.manifest.json",
    "y4ngz-bundy-victim-finishers.animationbundle",
    "y4ngz-bundy-victim-finishers.manifest.json",
    "y4ngz-bundy-sack.bundle",
    "y4ngz-shadow-raid-surfaces.bundle",
    "y4ngz-fuel-chute.bundle",
    "y4ngz-fuel-items.bundle",
    "y4ngz-oil-refinery.bundle",
    "shipturret.turretbundle",
    "camera-placement-reviews.json",
    "interior-authored-placements.json"
)

$OptionalPayloadFiles = @()

$PayloadSearchDirs = @()
if ($BundleSourceDir) { $PayloadSearchDirs += $BundleSourceDir }
$PayloadSearchDirs += $OutputDir
$PayloadSearchDirs += (Join-Path $RepoRoot "runtime-assets")
$PayloadSearchDirs += (Join-Path $RepoRoot "src\LethalCCTV")
$PayloadSearchDirs += (Join-Path $RepoRoot "release\payload")
$PayloadSearchDirs = @($PayloadSearchDirs | Where-Object { $_ -and $_.Trim() -ne "" } | Select-Object -Unique)

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host "--- $Message ---" -ForegroundColor Cyan
}

function Get-SizeLabel([long]$Bytes) {
    if ($Bytes -ge 1MB) { return ("{0} MB" -f [math]::Round($Bytes / 1MB, 2)) }
    return ("{0} KB" -f [math]::Round($Bytes / 1KB, 1))
}

function Initialize-Stage {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') {
        throw "Version '$Version' must use Thunderstore's numeric x.y.z format, such as 1.0.0."
    }

    New-Item -ItemType Directory -Path $StagingRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

    $resolvedRoot = [System.IO.Path]::GetFullPath($StagingRoot)
    $resolvedStage = [System.IO.Path]::GetFullPath($StagePath)
    if (-not $resolvedStage.StartsWith($resolvedRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clear unexpected staging path: $resolvedStage"
    }

    if (Test-Path -LiteralPath $StagePath) {
        Remove-Item -LiteralPath $StagePath -Recurse -Force
    }
    New-Item -ItemType Directory -Path $StagePath -Force | Out-Null
    New-Item -ItemType Directory -Path $PluginStagePath -Force | Out-Null
}

function Invoke-ReleaseBuild {
    if ($SkipBuild) { return }

    Write-Step "Building Release DLL"
    if (-not (Test-Path -LiteralPath $ProjectPath -PathType Leaf)) {
        throw "Missing project file: $ProjectPath"
    }

    $releaseAssetRoot = if ($BundleSourceDir) {
        (Resolve-Path -LiteralPath $BundleSourceDir).Path
    }
    else {
        Join-Path $RepoRoot "runtime-assets"
    }
    $contractsBundle = Join-Path $releaseAssetRoot "lgucontracts.bundle"
    $bundyBundle = if ($BundyBundleSourcePath) {
        (Resolve-Path -LiteralPath $BundyBundleSourcePath).Path
    }
    else {
        Join-Path $releaseAssetRoot "bundy.bundle"
    }
    # The stadium/ending map was de-shipped in #416; it is neither required nor built.
    foreach ($requiredAsset in @($contractsBundle, $bundyBundle)) {
        if (-not (Test-Path -LiteralPath $requiredAsset -PathType Leaf)) {
            throw "Missing required local Release asset: $requiredAsset"
        }
    }

    $output = & dotnet build $ProjectPath -c Release `
        /p:DeployTarget="$BuildDeploySink" `
        /p:ContractsBundleSourcePath="$contractsBundle" `
        /p:BundyBundleSourcePath="$bundyBundle" 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($output | Out-String) -ForegroundColor DarkRed
        throw "Build failed for $ProjectPath"
    }
    Write-Host "Build succeeded." -ForegroundColor Green
}

function Copy-RequiredFile([string]$SourcePath, [string]$DestinationName) {
    if (-not (Test-Path -LiteralPath $SourcePath -PathType Leaf)) {
        throw "Missing required file: $SourcePath"
    }

    $destination = Join-Path $StagePath $DestinationName
    Copy-Item -LiteralPath $SourcePath -Destination $destination -Force
    $item = Get-Item -LiteralPath $destination
    Write-Host ("  {0} ({1})" -f $DestinationName, (Get-SizeLabel $item.Length))
}

function Find-PayloadFile([string]$FileName) {
    if ($FileName -ieq "bundy.bundle" -and $BundyBundleSourcePath) {
        if (-not (Test-Path -LiteralPath $BundyBundleSourcePath -PathType Leaf)) {
            throw "Explicit Bundy bundle does not exist: $BundyBundleSourcePath"
        }
        return (Resolve-Path -LiteralPath $BundyBundleSourcePath).Path
    }

    foreach ($dir in $PayloadSearchDirs) {
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) { continue }

        $direct = Join-Path $dir $FileName
        if (Test-Path -LiteralPath $direct -PathType Leaf) {
            return (Resolve-Path -LiteralPath $direct).Path
        }

        $nested = Get-ChildItem -Path $dir -Recurse -Filter $FileName -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($null -ne $nested) {
            return $nested.FullName
        }
    }

    throw "Could not find payload '$FileName'. Rebuild or pass -BundleSourceDir."
}

function Find-OptionalPayloadFile([string]$FileName) {
    foreach ($dir in $PayloadSearchDirs) {
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) { continue }

        $direct = Join-Path $dir $FileName
        if (Test-Path -LiteralPath $direct -PathType Leaf) {
            return (Resolve-Path -LiteralPath $direct).Path
        }

        $nested = Get-ChildItem -Path $dir -Recurse -Filter $FileName -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($null -ne $nested) {
            return $nested.FullName
        }
    }

    return $null
}

function Copy-DirectoryPayload([string]$Name) {
    $source = Join-Path $OutputDir $Name
    if (-not (Test-Path -LiteralPath $source -PathType Container)) {
        throw "Missing required output folder: $source"
    }

    # BepInEx mod managers intentionally flatten unrecognized package folders.
    # The plugins/ route is stripped during install while everything below it
    # retains its relative path inside this package's plugin directory.
    $destination = Join-Path $PluginStagePath $Name
    Copy-Item -LiteralPath $source -Destination $destination -Recurse -Force
    $fileCount = @(Get-ChildItem -Path $destination -Recurse -File).Count
    if ($fileCount -eq 0) {
        throw "Staged folder is empty: $Name"
    }

    Write-Host "  $Name ($fileCount files)"
}

function Copy-RuntimeFiles {
    Write-Step "Copying runtime files"

    $dllPath = Join-Path $OutputDir "Y4NGZCompany.dll"
    Copy-RequiredFile -SourcePath $dllPath -DestinationName "Y4NGZCompany.dll"

    foreach ($fileName in $RequiredPayloadFiles) {
        $source = Find-PayloadFile -FileName $fileName
        Copy-RequiredFile -SourcePath $source -DestinationName $fileName
    }

    foreach ($fileName in $OptionalPayloadFiles) {
        $source = Find-OptionalPayloadFile -FileName $fileName
        if ($null -ne $source) {
            Copy-RequiredFile -SourcePath $source -DestinationName $fileName
        }
    }

    Copy-DirectoryPayload -Name "Audio"
    Copy-DirectoryPayload -Name "bundy-audio"
    Copy-DirectoryPayload -Name "ContractAudio"
    Copy-DirectoryPayload -Name "ContractImages"
    Copy-DirectoryPayload -Name "Assets"
}

function Write-Metadata {
    Write-Step "Writing Thunderstore metadata"

    $manifest = [ordered]@{
        name = $PackageName
        version_number = $Version
        description = $Description
        website_url = $WebsiteUrl
        dependencies = @($Dependencies)
    }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $StagePath "manifest.json") -Encoding UTF8

    $iconSource = Join-Path $PSScriptRoot "icon.png"
    Copy-RequiredFile -SourcePath $iconSource -DestinationName "icon.png"

    $authoredReadme = Join-Path $PSScriptRoot "THUNDERSTORE_README.md"
    if (Test-Path -LiteralPath $authoredReadme -PathType Leaf) {
        Copy-Item -LiteralPath $authoredReadme -Destination (Join-Path $StagePath "README.md") -Force
        Write-Host "  manifest.json"
        Write-Host "  README.md (authored: release/THUNDERSTORE_README.md)"
        return
    }

    $readme = [System.Collections.Generic.List[string]]::new()
    $readme.Add("# $PackageName")
    $readme.Add("")
    $readme.Add($Description)
    $readme.Add("")
    $readme.Add("## Included files")
    $readme.Add("- Y4NGZCompany.dll")
    foreach ($fileName in $RequiredPayloadFiles) {
        $readme.Add("- $fileName")
    }
    foreach ($fileName in $OptionalPayloadFiles) {
        if (Test-Path -LiteralPath (Join-Path $StagePath $fileName) -PathType Leaf) {
            $readme.Add("- $fileName")
        }
    }
    $readme.Add("- Audio/")
    $readme.Add("- bundy-audio/")
    $readme.Add("- ContractAudio/")
    $readme.Add("- ContractImages/")
    $readme.Add("- Assets/Battery/")
    $readme.Add("")
    $readme.Add("## Optional integrations")
    foreach ($integration in $OptionalIntegrations) {
        $readme.Add("- $integration")
    }
    $readme.Add("")
    $readme.Add("Generated by release/stage-y4ngz-company.ps1.")
    $readme | Set-Content -Path (Join-Path $StagePath "README.md") -Encoding UTF8

    Write-Host "  manifest.json"
    Write-Host "  README.md"
}

function Test-ModManagerRouting {
    $allowedRouteRoots = @("plugins", "patchers", "monomod", "core", "config")
    $stagePrefix = "$StagePath\"
    $unrouted = @(
        Get-ChildItem -LiteralPath $StagePath -Recurse -File |
            Where-Object { $_.DirectoryName -ne $StagePath } |
            Where-Object {
                $relative = $_.FullName.Substring($stagePrefix.Length)
                $firstComponent = ($relative -split '[\\/]', 2)[0]
                $allowedRouteRoots -notcontains $firstComponent
            }
    )

    if ($unrouted.Count -gt 0) {
        $relativePaths = @($unrouted | ForEach-Object { $_.FullName.Substring($stagePrefix.Length) })
        throw "Nested package files are outside a recognized mod-manager route and would be flattened: $($relativePaths -join ', ')"
    }

    Write-Host "Mod-manager routing check passed (nested runtime files are under plugins/)." -ForegroundColor Green
}

function Test-PackageMetadata {
    $manifestPath = Join-Path $StagePath "manifest.json"
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

    if ([string]$manifest.name -cne $PackageName) {
        throw "Manifest name '$($manifest.name)' does not match '$PackageName'."
    }
    if ([string]$manifest.version_number -cne $Version) {
        throw "Manifest version '$($manifest.version_number)' does not match '$Version'."
    }
    if ([string]$manifest.description -cne $Description -or $Description.Length -gt 250) {
        throw "Manifest description is stale or exceeds Thunderstore's 250-character limit."
    }
    if ([string]$manifest.website_url -cne $WebsiteUrl -or $WebsiteUrl -notmatch '^https://') {
        throw "Manifest website_url must match the public HTTPS package website."
    }

    $actualDependencies = @($manifest.dependencies | ForEach-Object { [string]$_ })
    if (($actualDependencies -join "`n") -cne (@($Dependencies) -join "`n")) {
        throw "Manifest dependencies do not match the audited Company dependency list."
    }
    if (@($actualDependencies | Sort-Object -Unique).Count -ne $actualDependencies.Count) {
        throw "Manifest dependencies contain duplicates."
    }
    foreach ($dependency in $actualDependencies) {
        if ($dependency -notmatch '^[A-Za-z0-9_]+-[A-Za-z0-9_]+-\d+\.\d+\.\d+$') {
            throw "Invalid Thunderstore dependency string: $dependency"
        }
        if ($dependency.StartsWith("$PackageId-", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "A package cannot depend on itself: $dependency"
        }
    }

    $authoredReadme = Join-Path $PSScriptRoot "THUNDERSTORE_README.md"
    $stagedReadme = Join-Path $StagePath "README.md"
    if (-not (Test-Path -LiteralPath $authoredReadme -PathType Leaf)) {
        throw "Missing authored Thunderstore README: $authoredReadme"
    }
    if ((Get-FileHash -LiteralPath $authoredReadme -Algorithm SHA256).Hash -cne
        (Get-FileHash -LiteralPath $stagedReadme -Algorithm SHA256).Hash) {
        throw "Staged README.md does not match release/THUNDERSTORE_README.md."
    }

    $readmeText = Get-Content -LiteralPath $stagedReadme -Raw
    if ($readmeText -notmatch '(?m)^#\s+\S' -or $readmeText -match '(?m)^#{1,6}(?!#)\S') {
        throw "Thunderstore README headings are missing or malformed."
    }
    if ($readmeText -match '(?i)\b[A-Z]:\\|file://') {
        throw "Thunderstore README contains a machine-local path."
    }
}

function Test-StageLayout {
    Write-Step "Verifying staged layout"

    foreach ($required in @("manifest.json", "icon.png", "README.md", "Y4NGZCompany.dll")) {
        if (-not (Test-Path -LiteralPath (Join-Path $StagePath $required) -PathType Leaf)) {
            throw "Missing staged file: $required"
        }
    }

    Test-PackageMetadata

    foreach ($fileName in $RequiredPayloadFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $StagePath $fileName) -PathType Leaf)) {
            throw "Missing staged payload: $fileName"
        }
    }

    foreach ($requiredDir in @("Audio", "bundy-audio", "ContractAudio", "ContractImages", "Assets")) {
        $dir = Join-Path $PluginStagePath $requiredDir
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
            throw "Missing staged folder: $requiredDir"
        }
        if (@(Get-ChildItem -Path $dir -Recurse -File).Count -eq 0) {
            throw "Staged folder is empty: $requiredDir"
        }
    }

    $batteryObj = Join-Path $PluginStagePath "Assets\Battery\source\Battery.obj"
    if (-not (Test-Path -LiteralPath $batteryObj -PathType Leaf)) {
        throw "Missing staged battery mesh: Assets/Battery/source/Battery.obj"
    }

    Test-ModManagerRouting

    $dlls = @(Get-ChildItem -Path $StagePath -Recurse -Filter "*.dll" -File)
    $unexpectedDlls = @($dlls | Where-Object { $_.Name -ne "Y4NGZCompany.dll" -or $_.DirectoryName -ne $StagePath })
    if ($unexpectedDlls.Count -gt 0) {
        throw "Unexpected DLL layout: $($unexpectedDlls.FullName -join ', ')"
    }

    if (Test-Path -LiteralPath (Join-Path $StagePath "Y4NGZCompany_original.dll")) {
        throw "Netcode backup DLL should not be staged."
    }

    Write-Host "Verification passed for $PackageName." -ForegroundColor Green
}

function New-PackageZip {
    if ($NoZip -or $Verify) {
        Write-Host "Zip skipped. Staged files are in $StagePath" -ForegroundColor Cyan
        return
    }

    Write-Step "Creating zip"
    $zipPath = Join-Path $DistDir "$PackageId-$Version.zip"
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }

    Compress-Archive -Path (Join-Path $StagePath "*") -DestinationPath $zipPath -CompressionLevel Optimal
    $zip = Get-Item -LiteralPath $zipPath
    Write-Host "Created: $zipPath" -ForegroundColor Green
    Write-Host ("Size:    {0}" -f (Get-SizeLabel $zip.Length))
}

Write-Step "Staging $PackageId $Version"
Initialize-Stage
Invoke-ReleaseBuild
Copy-RuntimeFiles
Write-Metadata
Test-StageLayout
New-PackageZip
