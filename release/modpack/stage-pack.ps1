#requires -Version 5.1
<#
.SYNOPSIS
    Stages the dependency-only Y4NGZ313-Y4NGZCompany modpack from release/modpack/ (pack.json,
    pins.txt, config-values.tsv, config-markers.tsv) plus the authored readme, icon and changelog, verifies
    the staged tree and writes the Thunderstore zip.
#>
param(
    [switch]$NoZip,
    [string]$Readme,
    [string]$Icon,
    [string]$StagingRoot,
    [string]$OutputDir,
    [string]$RepoRoot = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$RepoRoot = [IO.Path]::GetFullPath($RepoRoot)

. (Join-Path $PSScriptRoot 'PackShared.ps1')

$packDir = Join-Path $RepoRoot 'release\modpack'
$pack = Read-Pack -Root $RepoRoot
if (-not $Readme) { $Readme = Join-Path $RepoRoot ([string]$pack.readme) }
if (-not $Icon) { $Icon = Join-Path $RepoRoot ([string]$pack.icon) }
$changelog = Join-Path $RepoRoot ([string]$pack.changelog)
$pinsPath = Join-Path $packDir 'pins.txt'

# Same artifacts-root resolution as release/stage-all.ps1 (honours Y4NGZ_ARTIFACTS_ROOT).
if (-not $StagingRoot -or -not $OutputDir) {
    $artifactsBase = [Environment]::GetEnvironmentVariable('Y4NGZ_ARTIFACTS_ROOT')
    if ($artifactsBase) {
        $artifactsBase = [IO.Path]::GetFullPath($artifactsBase)
    }
    else {
        $commonDir = (& git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir 2>$null | Out-String).Trim()
        if ($LASTEXITCODE -ne 0 -or -not $commonDir) { throw "Not a Git checkout: $RepoRoot" }
        $artifactsBase = Join-Path ([IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $commonDir) '../..'))) 'artifacts'
    }
    if (-not $StagingRoot) { $StagingRoot = Join-Path $artifactsBase 'staging\Y4NGZCompanyPack' }
    if (-not $OutputDir) { $OutputDir = Join-Path $artifactsBase 'releases\Y4NGZCompanyPack' }
}
$StagingRoot = [IO.Path]::GetFullPath($StagingRoot).TrimEnd('\')
$OutputDir = [IO.Path]::GetFullPath($OutputDir)
if ($RepoRoot.StartsWith($StagingRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "StagingRoot is cleared on every run and must not contain the repository: $StagingRoot"
}

foreach ($source in @(@('readme', $Readme), @('icon', $Icon), @('changelog', $changelog), @('pins', $pinsPath))) {
    if (-not (Test-Path -LiteralPath $source[1] -PathType Leaf)) { throw "Missing $($source[0]) file: $($source[1])" }
}
$Readme = (Resolve-Path -LiteralPath $Readme).Path
$Icon = (Resolve-Path -LiteralPath $Icon).Path

$dependencies = @(Read-Pins -Root $RepoRoot | ForEach-Object { $_.Pin })
$shippedValues = @(Read-ConfigValues -Root $RepoRoot)
$markers = @(Read-ConfigMarkers -Root $RepoRoot)
$configFiles = Get-PackConfigFiles -Root $RepoRoot
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)

# --- Stage ---------------------------------------------------------------
if (Test-Path -LiteralPath $StagingRoot) { Remove-Item -LiteralPath $StagingRoot -Recurse -Force }
New-Item -ItemType Directory -Path $StagingRoot | Out-Null

$manifest = [ordered]@{
    name = [string]$pack.name
    version_number = [string]$pack.version_number
    description = [string]$pack.description
    website_url = [string]$pack.website_url
    dependencies = $dependencies
}
# Thunderstore rejects a UTF-8 byte order mark, which Windows PowerShell's Set-Content -Encoding UTF8 writes.
[System.IO.File]::WriteAllText((Join-Path $StagingRoot 'manifest.json'), ($manifest | ConvertTo-Json -Depth 4), $utf8NoBom)
Copy-Item -LiteralPath $Readme -Destination (Join-Path $StagingRoot 'README.md')
Copy-Item -LiteralPath $Icon -Destination (Join-Path $StagingRoot 'icon.png')
Copy-Item -LiteralPath $changelog -Destination (Join-Path $StagingRoot 'CHANGELOG.md')

foreach ($name in $configFiles.Keys) {
    $target = Join-Path (Join-Path $StagingRoot 'config') $name
    New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
    [System.IO.File]::WriteAllText($target, $configFiles[$name], $utf8NoBom)
}
$configFileCount = @($shippedValues | ForEach-Object { $_.File } | Select-Object -Unique).Count
$markerCount = @($markers | Where-Object { $_.Kind -ne 'none' }).Count
Write-Host "Staged $StagingRoot ($($dependencies.Count) dependencies, $configFileCount config files, $($shippedValues.Count) values, $markerCount markers)"

# --- Verify --------------------------------------------------------------
$failures = [System.Collections.Generic.List[string]]::new()
function Assert-Rule([bool]$Ok, [string]$Rule) { if (-not $Ok) { $failures.Add($Rule) } }

function Complete-Verification {
    if ($failures.Count -eq 0) { return }
    $failures | ForEach-Object { Write-Host "FAILED: $_" -ForegroundColor Red }
    exit 1
}

function Get-IconProblem([string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 24) { return 'is too short to be a PNG' }
    if (($bytes[0..7] -join ',') -ne '137,80,78,71,13,10,26,10') { return 'is not a PNG' }
    if ([System.Text.Encoding]::ASCII.GetString($bytes, 12, 4) -cne 'IHDR') { return 'has no PNG IHDR header' }
    $width = ([int]$bytes[16] -shl 24) -bor ([int]$bytes[17] -shl 16) -bor ([int]$bytes[18] -shl 8) -bor [int]$bytes[19]
    $height = ([int]$bytes[20] -shl 24) -bor ([int]$bytes[21] -shl 16) -bor ([int]$bytes[22] -shl 8) -bor [int]$bytes[23]
    if ($width -ne 256 -or $height -ne 256) { return "must be exactly 256x256; found ${width}x${height}" }
}

function Test-SameFile([string]$A, [string]$B) {
    (Get-FileHash -LiteralPath $A -Algorithm SHA256).Hash -ceq (Get-FileHash -LiteralPath $B -Algorithm SHA256).Hash
}

$requiredFiles = @('manifest.json', 'icon.png', 'README.md', 'CHANGELOG.md')
foreach ($name in $requiredFiles) {
    Assert-Rule (Test-Path -LiteralPath (Join-Path $StagingRoot $name) -PathType Leaf) "$name is missing from the staged tree"
}
foreach ($item in (Get-ChildItem -LiteralPath $StagingRoot -Force)) {
    $allowed = if ($item.PSIsContainer) { $item.Name -ceq 'config' } else { $requiredFiles -ccontains $item.Name }
    Assert-Rule $allowed "root allowlist: unexpected item $($item.Name)"
}
Complete-Verification

$manifestPath = Join-Path $StagingRoot 'manifest.json'
$manifestBytes = [System.IO.File]::ReadAllBytes($manifestPath)
Assert-Rule (-not ($manifestBytes.Length -ge 3 -and $manifestBytes[0] -eq 0xEF -and $manifestBytes[1] -eq 0xBB -and $manifestBytes[2] -eq 0xBF)) 'manifest.json must be UTF-8 without a byte order mark'
$staged = $utf8NoBom.GetString($manifestBytes) | ConvertFrom-Json
Assert-Rule (($staged.PSObject.Properties.Name -join ',') -ceq 'name,version_number,description,website_url,dependencies') 'manifest.json fields must be exactly name, version_number, description, website_url, dependencies in that order'
foreach ($field in @('name', 'version_number', 'description', 'website_url')) {
    Assert-Rule ([string]$staged.$field -ceq [string]$pack.$field) "manifest.json $field does not equal pack.json"
}
Assert-Rule ([string]$staged.name -match '^[A-Za-z0-9_]+$') 'manifest.json name may only contain letters, digits and underscores'
Assert-Rule ([string]$staged.version_number -match '^\d+\.\d+\.\d+$') 'manifest.json version_number must be x.y.z'
Assert-Rule (([string]$staged.description).Length -le 250) "manifest.json description is $(([string]$staged.description).Length) chars; Thunderstore's limit is 250"
Assert-Rule ([string]$staged.website_url -match '^https://') 'manifest.json website_url must be a public HTTPS URL'

$stagedDependencies = @($staged.dependencies | ForEach-Object { [string]$_ })
Assert-Rule (($stagedDependencies -join "`n") -ceq ($dependencies -join "`n")) 'manifest.json dependencies do not equal the pins.txt lines in order'
$selfPrefix = "$($pack.namespace)-$($pack.name)-"
$seenFull = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$seenPackage = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($dependency in $stagedDependencies) {
    if ($dependency -notmatch '^(?<id>[A-Za-z0-9_]+-[A-Za-z0-9_]+)-\d+\.\d+\.\d+$') { $failures.Add("dependency is not Namespace-Name-x.y.z: $dependency"); continue }
    Assert-Rule $seenFull.Add($dependency) "duplicate dependency: $dependency"
    if (-not $seenPackage.Add($Matches['id'])) { $failures.Add("two dependencies on one package: $($Matches['id'])") }
    Assert-Rule (-not $dependency.StartsWith($selfPrefix, [StringComparison]::OrdinalIgnoreCase)) "the pack cannot depend on itself: $dependency"
}

$stagedIcon = Join-Path $StagingRoot 'icon.png'
$iconProblem = Get-IconProblem $stagedIcon
Assert-Rule (-not $iconProblem) "icon.png $iconProblem"
Assert-Rule (Test-SameFile $Icon $stagedIcon) 'icon.png does not match the icon source'

$readmeText = Get-Content -LiteralPath (Join-Path $StagingRoot 'README.md') -Raw
Assert-Rule ($readmeText -match '(?m)^#\s+\S') 'README.md has no top-level heading'
Assert-Rule ($readmeText -notmatch '(?i)\b[A-Z]:\\|file://') 'README.md contains a machine-local path'
Assert-Rule ($readmeText.IndexOf('https://raw.githubusercontent.com/y4ngz313/Y4NGZCompany/', [StringComparison]::OrdinalIgnoreCase) -lt 0) 'README.md references private raw GitHub media'
Assert-Rule ($readmeText -notmatch '(?i)https?://(?:www\.)?github\.com/y4ngz313/(?:Y4NGZCompany|Y4NGZUpgrades|Y4NGZMonsters|Y4NGZContent|Y4NGZMoonDirector|Y4NGZPerformance|BetterCompany)(?![A-Za-z0-9-])') 'README.md links a private repository'
Assert-Rule ($readmeText -notmatch '(?i)github\.com/y4ngz313/[^/\s)]+/issues/\d+') 'README.md links a private issue'
foreach ($image in [regex]::Matches($readmeText, '!\[[^\]]*\]\((?<url>[^)\s]+)')) {
    $url = $image.Groups['url'].Value.Trim([char[]]'<>')
    Assert-Rule $url.StartsWith('https://', [StringComparison]::OrdinalIgnoreCase) "README.md has a non-public or relative image URL: $url"
}

$stagedChangelog = Join-Path $StagingRoot 'CHANGELOG.md'
$changelogText = Get-Content -LiteralPath $stagedChangelog -Raw
Assert-Rule ($changelogText -match '(?m)^#\s+\S') 'CHANGELOG.md has no top-level heading'
Assert-Rule ($changelogText -notmatch '(?i)\b[A-Z]:\\|file://') 'CHANGELOG.md contains a machine-local path'
Assert-Rule (Test-SameFile $changelog $stagedChangelog) 'CHANGELOG.md does not match the changelog source'
Assert-Rule ((Get-ChangelogTopVersion $stagedChangelog) -ceq [string]$pack.version_number) "CHANGELOG.md first '## x.y.z' heading must equal pack.json version_number $($pack.version_number)"

$dlls = @(Get-ChildItem -LiteralPath $StagingRoot -Recurse -File -Filter '*.dll')
Assert-Rule ($dlls.Count -eq 0) "a dependency-only pack ships no DLL: $(($dlls | ForEach-Object { $_.FullName }) -join ', ')"
$configStaged = Join-Path $StagingRoot 'config'
$stagedConfig = Read-ConfigTree -Dir $configStaged
Assert-Rule ((@($stagedConfig.Keys | Sort-Object) -join "`n") -ceq (@($configFiles.Keys | Sort-Object) -join "`n")) 'config/ holds exactly the files generated from config-values.tsv and config-markers.tsv'
foreach ($finding in (Get-ConfigMarkerFindings -Root $RepoRoot -Values $shippedValues -Markers $markers -Tree $stagedConfig)) { $failures.Add($finding) }
Complete-Verification
Write-Host "Verification passed: $($stagedDependencies.Count) dependencies." -ForegroundColor Green

# --- Zip -----------------------------------------------------------------
if ($NoZip) { return }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$zipPath = Join-Path $OutputDir "$($pack.namespace)-$($pack.name)-$($pack.version_number).zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
$archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in (Get-ChildItem -LiteralPath $StagingRoot -Recurse -File)) {
        $entry = $file.FullName.Substring($StagingRoot.Length + 1).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, [System.IO.Compression.CompressionLevel]::Optimal)
    }
}
finally { $archive.Dispose() }

$archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    Write-Host "Zip: $zipPath"
    $archive.Entries | ForEach-Object { Write-Host "  $($_.FullName) ($($_.Length) bytes)" }
}
finally { $archive.Dispose() }
