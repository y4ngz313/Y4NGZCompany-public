# Generates Y4NGZUI-FONT-LICENSES.txt from the per-family OFL texts tracked beside the
# theme font sources (#1523 V2a): <SourceRoot>\<family>\OFL.txt, one folder per font family.
# The Y4NGZUI Release build runs this into its output folder; the stager then picks the file
# up by name. With no OFL files it removes a stale destination and writes nothing.
[CmdletBinding()]
param(
    [string]$SourceRoot = '',
    [Parameter(Mandatory = $true)][string]$Destination
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $SourceRoot) { $SourceRoot = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) '..\runtime-assets\source\ui-themes' }
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$families = @()
if (Test-Path -LiteralPath $SourceRoot -PathType Container) {
    $families = @(Get-ChildItem -LiteralPath $SourceRoot -Directory |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'OFL.txt') -PathType Leaf })
}

if ($families.Count -eq 0) {
    if (Test-Path -LiteralPath $destinationPath -PathType Leaf) { Remove-Item -LiteralPath $destinationPath -Force }
    Write-Host "No OFL.txt files under $SourceRoot; no font licence file written."
    exit 0
}

$names = [string[]]@($families | ForEach-Object { $_.Name })
$byName = @{}
foreach ($family in $families) { $byName[$family.Name] = $family }
[Array]::Sort($names, [System.StringComparer]::Ordinal)

$separator = '=' * 59
$builder = New-Object System.Text.StringBuilder
[void]$builder.Append("Fonts bundled in y4ngz-ui-themes.bundle (Y4NGZUI). Each family is licensed under the SIL Open Font License 1.1; texts follow verbatim.`n")
foreach ($name in $names) {
    $text = [System.IO.File]::ReadAllText((Join-Path $byName[$name].FullName 'OFL.txt'), (New-Object System.Text.UTF8Encoding($false)))
    [void]$builder.Append("`n$separator`nFamily: $name`n$separator`n`n")
    [void]$builder.Append($text)
    if (-not $text.EndsWith("`n")) { [void]$builder.Append("`n") }
}

$directory = Split-Path -Parent $destinationPath
if ($directory -and -not (Test-Path -LiteralPath $directory -PathType Container)) {
    [void](New-Item -ItemType Directory -Path $directory -Force)
}
[System.IO.File]::WriteAllText($destinationPath, $builder.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Wrote $destinationPath ($($names.Count) font families)."
