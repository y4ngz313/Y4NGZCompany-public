<#
.SYNOPSIS
    Stage every Y4NGZ Thunderstore package produced by the #393 assembly split.
.DESCRIPTION
    Since #393 the old single Y4NGZCompany package is five packages:

      Contracted        contracts, escalations, ship systems, terminal/shop, quota
      LethalCCTV        cameras, alarms, mainframe, stashes, ship CCTV terminal
      Y4NGZCore         shared placement/runtime core (library, no gameplay of its own)
      Y4NGZBloodFX      HDRP decal blood and gore
      Y4NGZAtmosphere   ambience, stings, escalation music

    For each selected package this script builds its project in Release (unless
    -SkipBuild), copies the DLL and that package's own payload out of the project's
    Release output, writes Thunderstore metadata at the package root, verifies the
    layout, and optionally zips it into release\dist\.

    Release builds are redirected to release\build-deploy-sink\<Package> with
    /p:DeployTarget so packaging never writes into the live Gale profile.

    Package layout matches the pre-split script: manifest.json / README.md / icon.png
    and every loose payload file sit at the package root, and whole directories go
    under plugins\. Mod managers flatten the root into the package's plugin directory
    and route plugins\ contents with their relative paths intact, so both halves land
    beside the DLL at runtime - which is what the asset loaders expect.
.PARAMETER Package
    One or more package names to stage. Defaults to all five.
.EXAMPLE
    .\stage-all.ps1 -Version 1.0.0
.EXAMPLE
    .\stage-all.ps1 -Version 1.0.0 -Package LethalCCTV -SkipBuild -NoZip -Verify
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [ValidateSet("Contracted", "LethalCCTV", "Y4NGZCore", "Y4NGZBloodFX", "Y4NGZAtmosphere")]
    [string[]]$Package,

    [switch]$SkipBuild,
    [switch]$NoZip,
    [switch]$Verify,

    # Lets a caller stage from a Debug tree (or any other output root) for a dry run.
    # Release remains the default and the only configuration that produces a shippable
    # DLL, because netcode-patch only runs in Release.
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",

    [string]$BundleSourceDir,
    [string]$BundyBundleSourcePath,
    [string]$WebsiteUrl = "https://github.com/y4ngz313"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

# Thunderstore team name — case-sensitive in dependency references. The GitHub
# account is lowercase "y4ngz313", but the Thunderstore team was created as
# "Y4NGZ313", and a manifest dependency on "y4ngz313-Y4NGZCore-1.0.0" fails
# upload validation with "No matching package found" (2026-08-22).
$PackageNamespace = "Y4NGZ313"
$RepoRoot = Split-Path $PSScriptRoot -Parent
$StagingRoot = Join-Path $PSScriptRoot "staging"
$DistDir = Join-Path $PSScriptRoot "dist"
$ReadmeDir = Join-Path $PSScriptRoot "readmes"
$DefaultIconSource = Join-Path $PSScriptRoot "icon.png"
$BuildDeploySinkRoot = Join-Path $PSScriptRoot "build-deploy-sink"

# ---------------------------------------------------------------------------
# Package table. Everything package-specific lives here; the functions below
# are generic. `RootFiles` are copied to the package root, `Directories` are
# copied whole under plugins\.
#
# Dependency lists are the plugin's HARD BepInDependency set, translated to
# Thunderstore package ids. Soft dependencies are deliberately absent; hard
# sibling dependencies are listed so a mod manager installs the complete runtime.
# ---------------------------------------------------------------------------
$CoreDependency = "$PackageNamespace-Y4NGZCore-1.0.0"
$InteractionsDependency = "$PackageNamespace-Y4NGZInteractions-1.0.0"

$PackageDefinitions = [ordered]@{
    "Contracted" = @{
        ProjectDir  = "src\Y4NGZCompany"
        Project     = "src\Y4NGZCompany\Y4NGZCompany.csproj"
        Assembly    = "Y4NGZCompany.dll"
        Description = "Contracts, escalations including Bundy, ship systems, a custom terminal and shop, the monitor takeover, and quota progression for Lethal Company."
        Dependencies = @(
            "BepInEx-BepInExPack-5.4.2305",
            "Evaisa-LethalLib-1.2.0",
            "TeamXiaolan-DawnLib-0.9.25",
            "WhiteSpike-Interactive_Terminal_API-1.3.3",
            "Sigurd-CSync-5.0.1",
            "xilophor-LethalNetworkAPI-3.4.2",
            "Rune580-LethalCompany_InputUtils-0.7.13",
            $CoreDependency
        )
        RootFiles = @(
            "lgucontracts.bundle",
            "bundy.bundle",
            "bundy_paired_actions.json",
            "y4ngz-bundy-victim-finishers.animationbundle",
            "y4ngz-bundy-victim-finishers.manifest.json",
            "y4ngz-pestlever.animationbundle",
            "y4ngz-pestlever.manifest.json",
            "y4ngz-fuel-chute.bundle",
            "y4ngz-fuel-items.bundle",
            "y4ngz-oil-refinery.bundle",
            "monitortakeover.lethalbundle"
        )
        Directories = @("Audio", "bundy-audio", "ContractAudio", "ContractImages", "Assets")
        # Assets\Audio moved to Y4NGZAtmosphere in #393. This project's Release output can
        # still carry the folder as an empty shell left over from a pre-split build, and
        # Copy-Item -Recurse would faithfully ship the empty shell. Drop it after the copy
        # so Contracted never publishes a directory it does not own - and so a stale build
        # tree cannot smuggle real clips into two packages at once.
        #
        # The two endgame files are the same hazard with far more weight: #416 de-shipped
        # the stadium map, but a build tree from before that still holds ~362 MB of it
        # under Assets\, which is most of the package.
        DirectoryExcludes = @("Assets\Audio", "Assets\y4ngz_endgame_definition", "Assets\y4ngz_endgame_scene")
    }

    "LethalCCTV" = @{
        ProjectDir  = "src\LethalCCTV"
        Project     = "src\LethalCCTV\LethalCCTV.csproj"
        Assembly    = "LethalCCTV.dll"
        Description = "Facility CCTV cameras, security alarms, a hackable mainframe, code-locked company stashes, and a ship CCTV terminal for Lethal Company."
        Dependencies = @(
            "BepInEx-BepInExPack-5.4.2305",
            "Evaisa-LethalLib-1.2.0",
            "TeamXiaolan-DawnLib-0.9.25",
            "Sigurd-CSync-5.0.1",
            "xilophor-LethalNetworkAPI-3.4.2",
            "Rune580-LethalCompany_InputUtils-0.7.13",
            $InteractionsDependency,
            $CoreDependency
        )
        Icon = "release\icons\LethalCCTV.png"
        RootFiles = @(
            "lethalcctv-camera.meshbundle",
            "lethalcctv-fixtures.bundle",
            "lethalcctv-nightvision.shaderbundle",
            "shipturret.turretbundle",
            "y4ngz-cctv-stationprops.stationbundle",
            "y4ngz-cctv-playeranimations.lethalbundle",
            "y4ngz-cctv-viewmodel.animationbundle",
            "y4ngz-cctv-operator.manifest.json",
            "y4ngz-cctv-operator-viewmodel.manifest.json",
            "y4ngz-outlineeffect.bundle",
            "camera-placement-reviews.json"
        )
        # ContractAudio\Mainframe rides along since #561: the mainframe is owned by
        # LethalCCTV and MainframeAudio probes this assembly's folder for its clips
        # before falling back to Contracted's.
        Directories = @("Audio", "ContractAudio")
    }

    "Y4NGZCore" = @{
        ProjectDir  = "src\Y4NGZCore"
        Project     = "src\Y4NGZCore\Y4NGZCore.csproj"
        Assembly    = "Y4NGZCore.dll"
        Description = "Shared placement and runtime core for Y4NGZ mods: interior fixture placement, authored placement tables, and common runtime services. A library - it adds no gameplay on its own."
        Dependencies = @(
            "BepInEx-BepInExPack-5.4.2305",
            # Y4NGZCore.dll hard-references com.github.teamxiaolan.dawnlib
            # (DawnLibCompat); without this a Core-only install throws
            # TypeLoadException the moment a caller touches that path.
            "TeamXiaolan-DawnLib-0.9.25"
        )
        Icon = "release\icons\Y4NGZCore.png"
        RootFiles = @("interior-authored-placements.json")
        Directories = @()
    }

    "Y4NGZBloodFX" = @{
        ProjectDir  = "src\Y4NGZBloodFX"
        Project     = "src\Y4NGZBloodFX\Y4NGZBloodFX.csproj"
        Assembly    = "Y4NGZBloodFX.dll"
        Description = "HDRP decal-based blood and gore for Lethal Company. Persistent wound decals, pooling, and splatter, driven by a small public API so other mods can use it too."
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
        Icon = "release\icons\Y4NGZBloodFX.png"
        RootFiles = @("y4ngz-bloodfx.bundle", "y4ngz-bloodfx.manifest.json")
        Directories = @()
    }

    "Y4NGZAtmosphere" = @{
        ProjectDir  = "src\Y4NGZAtmosphere"
        Project     = "src\Y4NGZAtmosphere\Y4NGZAtmosphere.csproj"
        Assembly    = "Y4NGZAtmosphere.dll"
        Description = "Dynamic atmospheric audio for Lethal Company: ambient machine beds inside the facility, one-shot stings, and escalation music that reacts to what is hunting you."
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
        RootFiles = @()
        Directories = @("Assets")
    }
}

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host "--- $Message ---" -ForegroundColor Cyan
}

function Get-SizeLabel([long]$Bytes) {
    if ($Bytes -ge 1MB) { return ("{0} MB" -f [math]::Round($Bytes / 1MB, 2)) }
    return ("{0} KB" -f [math]::Round($Bytes / 1KB, 1))
}

function Get-OutputDir([hashtable]$Definition) {
    return (Join-Path $RepoRoot (Join-Path $Definition.ProjectDir "bin\$Configuration"))
}

function Get-PayloadSearchDirs([hashtable]$Definition) {
    # The project's own Release output first: that is the only place where the
    # csproj's Link names (which are the runtime file names) are guaranteed correct.
    # runtime-assets is the fallback for the gitignored local bundles.
    $dirs = @()
    if ($BundleSourceDir) { $dirs += $BundleSourceDir }
    $dirs += (Get-OutputDir $Definition)
    $dirs += (Join-Path $RepoRoot "runtime-assets")
    $dirs += (Join-Path $PSScriptRoot "payload")
    return @($dirs | Where-Object { $_ -and $_.Trim() -ne "" } | Select-Object -Unique)
}

function Initialize-Stage([string]$Name) {
    New-Item -ItemType Directory -Path $StagingRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

    $stagePath = Join-Path $StagingRoot $Name
    $resolvedRoot = [System.IO.Path]::GetFullPath($StagingRoot)
    $resolvedStage = [System.IO.Path]::GetFullPath($stagePath)
    if (-not $resolvedStage.StartsWith($resolvedRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clear unexpected staging path: $resolvedStage"
    }

    if (Test-Path -LiteralPath $stagePath) {
        Remove-Item -LiteralPath $stagePath -Recurse -Force
    }
    New-Item -ItemType Directory -Path $stagePath -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $stagePath "plugins") -Force | Out-Null
    return $stagePath
}

function Invoke-ReleaseBuild([string]$Name, [hashtable]$Definition) {
    if ($SkipBuild) {
        Write-Host "Build skipped for $Name (-SkipBuild); staging from existing $Configuration output." -ForegroundColor Yellow
        return
    }
    if ($Configuration -ne "Release") {
        throw "Refusing to build configuration '$Configuration'. Only Release produces a netcode-patched, shippable DLL. Use -SkipBuild to stage an existing $Configuration tree for a dry run."
    }

    Write-Step "Building $Name ($Configuration)"
    $projectPath = Join-Path $RepoRoot $Definition.Project
    if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
        throw "Missing project file: $projectPath"
    }

    # Every project's Release deploy target writes into the live Gale profile by
    # default. Redirect it per package so a packaging run can never clobber the
    # profile a play session is using.
    $sink = Join-Path $BuildDeploySinkRoot $Name
    $buildArgs = @("build", $projectPath, "-c", "Release", "/p:DeployTarget=$sink")

    if ($Name -eq "Contracted") {
        $assetRoot = if ($BundleSourceDir) {
            (Resolve-Path -LiteralPath $BundleSourceDir).Path
        }
        else {
            Join-Path $RepoRoot "runtime-assets"
        }
        $contractsBundle = Join-Path $assetRoot "lgucontracts.bundle"
        $bundyBundle = if ($BundyBundleSourcePath) {
            (Resolve-Path -LiteralPath $BundyBundleSourcePath).Path
        }
        else {
            Join-Path $assetRoot "bundy.bundle"
        }
        # The stadium/ending map was de-shipped in #416. Its bundles are still on disk
        # locally but are neither required nor passed to the build any more.
        foreach ($requiredAsset in @($contractsBundle, $bundyBundle)) {
            if (-not (Test-Path -LiteralPath $requiredAsset -PathType Leaf)) {
                throw "Missing required local Release asset: $requiredAsset"
            }
        }

        $buildArgs += "/p:ContractsBundleSourcePath=$contractsBundle"
        $buildArgs += "/p:BundyBundleSourcePath=$bundyBundle"
    }

    $output = & dotnet @buildArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($output | Out-String) -ForegroundColor DarkRed
        throw "Build failed for $projectPath"
    }
    Write-Host "Build succeeded." -ForegroundColor Green
}

function Find-PayloadFile([hashtable]$Definition, [string]$FileName) {
    if ($FileName -ieq "bundy.bundle" -and $BundyBundleSourcePath) {
        if (-not (Test-Path -LiteralPath $BundyBundleSourcePath -PathType Leaf)) {
            throw "Explicit Bundy bundle does not exist: $BundyBundleSourcePath"
        }
        return (Resolve-Path -LiteralPath $BundyBundleSourcePath).Path
    }

    foreach ($dir in (Get-PayloadSearchDirs $Definition)) {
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

    throw "Could not find payload '$FileName'. Rebuild the owning project, or pass -BundleSourceDir."
}

function Copy-RuntimeFiles([string]$Name, [hashtable]$Definition, [string]$StagePath) {
    Write-Step "Copying $Name runtime files"

    $outputDir = Get-OutputDir $Definition
    if (-not (Test-Path -LiteralPath $outputDir -PathType Container)) {
        throw "Missing $Configuration output for ${Name}: $outputDir"
    }

    $dllSource = Join-Path $outputDir $Definition.Assembly
    if (-not (Test-Path -LiteralPath $dllSource -PathType Leaf)) {
        throw "Missing built assembly: $dllSource"
    }
    Copy-Item -LiteralPath $dllSource -Destination (Join-Path $StagePath $Definition.Assembly) -Force
    Write-Host ("  {0} ({1})" -f $Definition.Assembly, (Get-SizeLabel (Get-Item -LiteralPath $dllSource).Length))

    foreach ($fileName in $Definition.RootFiles) {
        $source = Find-PayloadFile -Definition $Definition -FileName $fileName
        Copy-Item -LiteralPath $source -Destination (Join-Path $StagePath $fileName) -Force
        Write-Host ("  {0} ({1})" -f $fileName, (Get-SizeLabel (Get-Item -LiteralPath $source).Length))
    }

    $directoryExcludes = if ($Definition.ContainsKey("DirectoryExcludes")) { @($Definition.DirectoryExcludes) } else { @() }

    foreach ($dirName in $Definition.Directories) {
        $source = Join-Path $outputDir $dirName
        if (-not (Test-Path -LiteralPath $source -PathType Container)) {
            throw "Missing required output folder: $source"
        }
        $destination = Join-Path (Join-Path $StagePath "plugins") $dirName
        Copy-Item -LiteralPath $source -Destination $destination -Recurse -Force

        foreach ($excluded in $directoryExcludes) {
            if (-not $excluded.StartsWith("$dirName\", [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            $excludedPath = Join-Path (Join-Path $StagePath "plugins") $excluded
            if (Test-Path -LiteralPath $excludedPath) {
                Remove-Item -LiteralPath $excludedPath -Recurse -Force
                Write-Host "  (dropped plugins/$excluded - not shipped by this package)" -ForegroundColor Yellow
            }
        }

        $fileCount = @(Get-ChildItem -Path $destination -Recurse -File).Count
        if ($fileCount -eq 0) {
            throw "Staged folder is empty: $dirName"
        }
        Write-Host "  plugins/$dirName ($fileCount files)"
    }
}

function Get-PackageIconSource([string]$Name, [hashtable]$Definition) {
    $source = if ($Definition.ContainsKey("Icon")) {
        Join-Path $RepoRoot ([string]$Definition.Icon)
    }
    else {
        $DefaultIconSource
    }

    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        throw "Missing icon for ${Name}: $source"
    }
    return (Resolve-Path -LiteralPath $source).Path
}

function Assert-ThunderstoreIcon([string]$Name, [string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $signature = [byte[]](137, 80, 78, 71, 13, 10, 26, 10)

    if ($bytes.Length -lt 24) {
        throw "Thunderstore icon for $Name is too short to be a valid PNG: $Path"
    }
    for ($index = 0; $index -lt $signature.Length; $index++) {
        if ($bytes[$index] -ne $signature[$index]) {
            throw "Thunderstore icon for $Name must be a PNG: $Path"
        }
    }
    if ([System.Text.Encoding]::ASCII.GetString($bytes, 12, 4) -cne "IHDR") {
        throw "Thunderstore icon for $Name has no PNG IHDR header: $Path"
    }

    $width = ([int]$bytes[16] -shl 24) -bor
        ([int]$bytes[17] -shl 16) -bor
        ([int]$bytes[18] -shl 8) -bor
        [int]$bytes[19]
    $height = ([int]$bytes[20] -shl 24) -bor
        ([int]$bytes[21] -shl 16) -bor
        ([int]$bytes[22] -shl 8) -bor
        [int]$bytes[23]

    if ($width -ne 256 -or $height -ne 256) {
        throw "Thunderstore icon for $Name must be exactly 256x256; found ${width}x${height}: $Path"
    }
}

function Assert-PublicReadmeMedia([string]$Name, [string]$ReadmeText) {
    $privateRepoPrefix = "https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/"
    if ($ReadmeText.IndexOf($privateRepoPrefix, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "Thunderstore README for $Name references private raw GitHub media. Use a public HTTPS media host."
    }

    $imagePattern = '!\[[^\]]*\]\((?<url>[^)\s]+)'
    foreach ($match in [regex]::Matches($ReadmeText, $imagePattern)) {
        $url = $match.Groups["url"].Value.Trim([char[]]"<>")
        if (-not $url.StartsWith("https://", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Thunderstore README for $Name has a non-public or relative image URL: $url"
        }
    }
}

function Write-Metadata([string]$Name, [hashtable]$Definition, [string]$StagePath) {
    Write-Step "Writing $Name Thunderstore metadata"

    $manifest = [ordered]@{
        name = $Name
        version_number = $Version
        description = $Definition.Description
        website_url = $WebsiteUrl
        dependencies = @($Definition.Dependencies)
    }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $StagePath "manifest.json") -Encoding UTF8
    Write-Host "  manifest.json"

    $authoredReadme = Join-Path $ReadmeDir "$Name.md"
    if (-not (Test-Path -LiteralPath $authoredReadme -PathType Leaf)) {
        throw "Missing authored Thunderstore README: $authoredReadme"
    }
    Copy-Item -LiteralPath $authoredReadme -Destination (Join-Path $StagePath "README.md") -Force
    Write-Host "  README.md (authored: release/readmes/$Name.md)"

    $iconSource = Get-PackageIconSource -Name $Name -Definition $Definition
    Copy-Item -LiteralPath $iconSource -Destination (Join-Path $StagePath "icon.png") -Force
    $iconLabel = if ($Definition.ContainsKey("Icon")) { [string]$Definition.Icon } else { "release\icon.png" }
    Write-Host "  icon.png ($iconLabel)"
    if (-not $Definition.ContainsKey("Icon")) {
        Write-Warning "$Name is still using the shared pre-split icon. Add release/icons/$Name.png before publishing that package."
    }
}

function Test-Package([string]$Name, [hashtable]$Definition, [string]$StagePath) {
    Write-Step "Verifying $Name"

    foreach ($required in @("manifest.json", "icon.png", "README.md", $Definition.Assembly)) {
        if (-not (Test-Path -LiteralPath (Join-Path $StagePath $required) -PathType Leaf)) {
            throw "Missing staged file: $required"
        }
    }

    $stagedDll = Join-Path $StagePath $Definition.Assembly
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($stagedDll).FileVersion
    if (-not ($fileVersion -eq $Version -or $fileVersion.StartsWith($Version + "."))) {
        throw "Staged DLL version '$fileVersion' does not match package version '$Version' for $Name."
    }

    $iconSource = Get-PackageIconSource -Name $Name -Definition $Definition
    $stagedIcon = Join-Path $StagePath "icon.png"
    if ((Get-FileHash -LiteralPath $iconSource -Algorithm SHA256).Hash -cne
        (Get-FileHash -LiteralPath $stagedIcon -Algorithm SHA256).Hash) {
        throw "Staged icon.png does not match the canonical icon for $Name."
    }
    Assert-ThunderstoreIcon -Name $Name -Path $stagedIcon

    $manifest = Get-Content -LiteralPath (Join-Path $StagePath "manifest.json") -Raw | ConvertFrom-Json
    if ([string]$manifest.name -cne $Name) {
        throw "Manifest name '$($manifest.name)' does not match '$Name'."
    }
    if ($Name -notmatch '^[A-Za-z0-9_]+$') {
        throw "Thunderstore package names may only contain letters, digits and underscores: $Name"
    }
    if ([string]$manifest.version_number -cne $Version) {
        throw "Manifest version '$($manifest.version_number)' does not match '$Version'."
    }
    if ([string]$manifest.description -cne [string]$Definition.Description) {
        throw "Manifest description is stale for $Name."
    }
    if ($Definition.Description.Length -gt 250) {
        throw "Manifest description for $Name is $($Definition.Description.Length) chars; Thunderstore's limit is 250."
    }
    if ([string]$manifest.website_url -cne $WebsiteUrl -or $WebsiteUrl -notmatch '^https://') {
        throw "Manifest website_url must match the public HTTPS package website."
    }

    $actualDependencies = @($manifest.dependencies | ForEach-Object { [string]$_ })
    if (($actualDependencies -join "`n") -cne (@($Definition.Dependencies) -join "`n")) {
        throw "Manifest dependencies do not match the audited $Name dependency list."
    }
    if (@($actualDependencies | Sort-Object -Unique).Count -ne $actualDependencies.Count) {
        throw "Manifest dependencies contain duplicates."
    }
    foreach ($dependency in $actualDependencies) {
        if ($dependency -notmatch '^[A-Za-z0-9_]+-[A-Za-z0-9_]+-\d+\.\d+\.\d+$') {
            throw "Invalid Thunderstore dependency string: $dependency"
        }
        if ($dependency -ieq "$PackageNamespace-$Name-$Version" -or
            $dependency.StartsWith("$PackageNamespace-$Name-", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "A package cannot depend on itself: $dependency"
        }
    }

    $readmeText = Get-Content -LiteralPath (Join-Path $StagePath "README.md") -Raw
    if ($readmeText -notmatch '(?m)^#\s+\S') {
        throw "Thunderstore README for $Name has no top-level heading."
    }
    if ($readmeText -match '(?i)\b[A-Z]:\\|file://') {
        throw "Thunderstore README for $Name contains a machine-local path."
    }
    Assert-PublicReadmeMedia -Name $Name -ReadmeText $readmeText

    foreach ($fileName in $Definition.RootFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $StagePath $fileName) -PathType Leaf)) {
            throw "Missing staged payload: $fileName"
        }
    }
    foreach ($dirName in $Definition.Directories) {
        $dir = Join-Path (Join-Path $StagePath "plugins") $dirName
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
            throw "Missing staged folder: $dirName"
        }
        if (@(Get-ChildItem -Path $dir -Recurse -File).Count -eq 0) {
            throw "Staged folder is empty: $dirName"
        }
    }

    # BepInEx mod managers flatten unrecognized package folders, so a nested file
    # outside a recognized route silently loses its relative path on install.
    $allowedRouteRoots = @("plugins", "patchers", "monomod", "core", "config")
    $stagePrefix = "$StagePath\"
    $unrouted = @(
        Get-ChildItem -LiteralPath $StagePath -Recurse -File |
            Where-Object { $_.DirectoryName -ne $StagePath } |
            Where-Object {
                $relative = $_.FullName.Substring($stagePrefix.Length)
                $allowedRouteRoots -notcontains ($relative -split '[\\/]', 2)[0]
            }
    )
    if ($unrouted.Count -gt 0) {
        $relativePaths = @($unrouted | ForEach-Object { $_.FullName.Substring($stagePrefix.Length) })
        throw "Nested package files are outside a recognized mod-manager route and would be flattened: $($relativePaths -join ', ')"
    }

    # Exactly one DLL, at the root. A sibling assembly leaking in here would put a
    # second copy of that plugin in the profile and BepInEx would refuse one of them.
    $dlls = @(Get-ChildItem -Path $StagePath -Recurse -Filter "*.dll" -File)
    $unexpectedDlls = @($dlls | Where-Object { $_.Name -ne $Definition.Assembly -or $_.DirectoryName -ne $StagePath })
    if ($unexpectedDlls.Count -gt 0) {
        throw "Unexpected DLL layout in ${Name}: $($unexpectedDlls.FullName -join ', ')"
    }

    # netcode-patch leaves <assembly>_original.dll beside its output; shipping it
    # would load an unpatched duplicate.
    $backupName = [System.IO.Path]::GetFileNameWithoutExtension($Definition.Assembly) + "_original.dll"
    if (Test-Path -LiteralPath (Join-Path $StagePath $backupName)) {
        throw "Netcode backup DLL should not be staged: $backupName"
    }

    Write-Host "Verification passed for $Name." -ForegroundColor Green
}

function New-PackageZip([string]$Name, [string]$StagePath) {
    if ($NoZip -or $Verify) {
        Write-Host "Zip skipped for $Name. Staged files are in $StagePath" -ForegroundColor Cyan
        return
    }

    Write-Step "Creating $Name zip"
    $zipPath = Join-Path $DistDir "$PackageNamespace-$Name-$Version.zip"
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    Compress-Archive -Path (Join-Path $StagePath "*") -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "Created: $zipPath" -ForegroundColor Green
    Write-Host ("Size:    {0}" -f (Get-SizeLabel (Get-Item -LiteralPath $zipPath).Length))
}

# ---------------------------------------------------------------------------

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version '$Version' must use Thunderstore's numeric x.y.z format, such as 1.0.0."
}

# The @() must wrap the whole `if`, not each branch: PowerShell unwraps a single-element
# array returned from a script block, so -Package with one name would otherwise leave
# $selected a bare string and .Count would fail under StrictMode.
$selected = @(if ($Package) { $Package } else { $PackageDefinitions.Keys })

Write-Step "Staging $($selected.Count) package(s) at $Version from $Configuration output"
Write-Host ("Packages: {0}" -f ($selected -join ", "))

$failures = [System.Collections.Generic.List[string]]::new()
$staged = [System.Collections.Generic.List[string]]::new()

foreach ($name in $selected) {
    $definition = $PackageDefinitions[$name]
    try {
        $stagePath = Initialize-Stage -Name $name
        Invoke-ReleaseBuild -Name $name -Definition $definition
        Copy-RuntimeFiles -Name $name -Definition $definition -StagePath $stagePath
        Write-Metadata -Name $name -Definition $definition -StagePath $stagePath
        Test-Package -Name $name -Definition $definition -StagePath $stagePath
        New-PackageZip -Name $name -StagePath $stagePath
        $staged.Add($name)
    }
    catch {
        # Keep going: one package missing a gitignored local bundle should not hide
        # the state of the other four.
        Write-Host ("FAILED {0}: {1}" -f $name, $_.Exception.Message) -ForegroundColor Red
        $failures.Add("${name}: $($_.Exception.Message)")
    }
}

Write-Step "Summary"
foreach ($name in $staged) { Write-Host "  OK      $name" -ForegroundColor Green }
foreach ($failure in $failures) { Write-Host "  FAILED  $failure" -ForegroundColor Red }

if ($staged.Count -gt 0) {
    Write-Host ""
    $defaultIconPackages = @($staged | Where-Object { -not $PackageDefinitions[$_].ContainsKey("Icon") })
    if ($defaultIconPackages.Count -gt 0) {
        Write-Warning "Packages still using release/icon.png: $($defaultIconPackages -join ', ')."
    }
    else {
        Write-Host "Verified canonical per-package icons for all staged packages." -ForegroundColor Green
    }
}

if ($failures.Count -gt 0) {
    throw "$($failures.Count) of $($selected.Count) package(s) failed to stage."
}
