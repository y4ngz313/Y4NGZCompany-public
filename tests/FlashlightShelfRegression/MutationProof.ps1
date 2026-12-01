# Runs each one-rule shelf mutation in a private scratch export. Never edits shared source.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ArtifactsRoot,
    [string]$Only
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$ArtifactsRoot = [IO.Path]::GetFullPath($ArtifactsRoot)
if ($ArtifactsRoot.StartsWith($repo + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Mutation artifacts must stay outside the worktree.'
}
$table = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'Mutations.psd1')
$cases = @($table.Mutations)
if ($Only) {
    $cases = @($cases | Where-Object { $_.Name -eq $Only })
    if ($cases.Count -ne 1) { throw "Unknown mutation '$Only'." }
}
$run = Join-Path $ArtifactsRoot ('scratch/flashlight-shelf-mutations-' + [guid]::NewGuid().ToString('N'))
$logs = Join-Path $ArtifactsRoot ('logs/flashlight-shelf-mutations-' + [IO.Path]::GetFileName($run))
$target = 'tests/FlashlightShelfRegression/FlashlightShelfRegression.csproj'
$utf8 = [Text.UTF8Encoding]::new($false, $true)

function Copy-Source([string]$destination) {
    $fixture = Join-Path $destination 'tests/FlashlightShelfRegression'
    $shelf = Join-Path $destination 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf'
    $layout = Join-Path $destination 'src/Y4NGZShipSystems/ShipSystems/Layout'
    New-Item -ItemType Directory $fixture, $shelf, $layout -Force | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repo 'tests/FlashlightShelfRegression') -File |
        Where-Object { $_.Extension -eq '.cs' -or $_.Extension -eq '.csproj' } |
        Copy-Item -Destination $fixture
    Get-ChildItem -LiteralPath (Join-Path $repo 'src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf') -File -Filter '*.cs' |
        Copy-Item -Destination $shelf
    foreach ($name in 'ShipUpgradeId', 'ShipLayoutType', 'WiderShipSide', 'RefitEffects', 'RefitEffectLifecycle', 'RefitLedger') {
        Copy-Item -LiteralPath (Join-Path $repo "src/Y4NGZShipSystems/ShipSystems/Layout/$name.cs") -Destination $layout
    }
}
function Run-Row([string]$destination, [string]$row, [string]$tag) {
    $previousPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & dotnet run --project (Join-Path $destination $target) -c Debug -- --row $row 2>&1 |
            ForEach-Object { $_.ToString() }
        $code = $LASTEXITCODE
        $output = $lines -join [Environment]::NewLine
    }
    finally { $ErrorActionPreference = $previousPreference }
    [IO.File]::WriteAllText((Join-Path $logs "$tag.log"), $output, $utf8)
    return @{ Exit = $code; Output = $output }
}
try {
    New-Item -ItemType Directory $run, $logs -Force | Out-Null
    foreach ($case in $cases) {
        $name = $case.Name
        $row = $case.Row
        $source = $case.File
        if (-not $source.StartsWith('src/Y4NGZShipSystems/ShipSystems/Upgrades/FlashlightShelf/', [StringComparison]::Ordinal)) {
            throw "${name}: source mutation must target production shelf code."
        }
        $original = Join-Path $repo $source
        $sourceHash = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
        $export = Join-Path $run $name
        Copy-Source $export
        $clean = Run-Row $export $row "$name-clean"
        if ($clean.Exit -ne 0 -or -not $clean.Output.Contains("PASS: $row")) {
            throw "${name}: clean row did not pass (exit $($clean.Exit)); see $logs."
        }
        $file = Join-Path $export $source
        $text = [IO.File]::ReadAllText($file, $utf8)
        $at = $text.IndexOf($case.Find, [StringComparison]::Ordinal)
        if ($at -lt 0 -or $text.IndexOf($case.Find, $at + 1, [StringComparison]::Ordinal) -ge 0) {
            throw "${name}: expected exactly one source-rule match."
        }
        $mutated = $text.Substring(0, $at) + $case.Replace + $text.Substring($at + $case.Find.Length)
        [IO.File]::WriteAllText($file, $mutated, $utf8)
        $failed = Run-Row $export $row "$name-mutant"
        if ($failed.Exit -eq 0 -or -not $failed.Output.Contains("FAIL: ${row}: $($case.Expect)")) {
            throw "${name}: mutation did not fail its own expected assertion (exit $($failed.Exit)); see $logs."
        }
        if ((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -ne $sourceHash) {
            throw "${name}: shared production source changed during scratch mutation."
        }
        Write-Output "PASS mutation ${name}: $row (clean exit 0, mutant exit $($failed.Exit), source SHA256 $sourceHash, expected: $($case.Expect))"
    }
}
finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force }
}
Write-Output "Mutation logs: $logs"
