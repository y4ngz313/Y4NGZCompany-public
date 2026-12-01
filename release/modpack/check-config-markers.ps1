<#
.SYNOPSIS
    Checks release/modpack/config-markers.tsv against first-party.tsv, config-values.tsv, pins.txt and the source constants it was
    read from, and checks a config tree for every marker the pinned first-party plugins need to treat their shipped file as current.
.DESCRIPTION
    Prints one line per finding as "RULE M<n>: <text>", then "RESULT: OK - ..." and exits 0, or "RESULT: FAIL - <k> finding(s)" and
    exits 1; exits 3 when a table is malformed or the config folder is missing. M1: a shipped first-party file has no marker row.
    M2: the table disagrees with first-party.tsv or config-values.tsv. M3: a row was read from another version than pins.txt pins.
    M4: a same-repo marker is older than the constant it was read from. M5: the tree lacks a marker. M6: the tree holds an older marker.
.PARAMETER Root
    The repository root. Default: the repository holding this script.
.PARAMETER ConfigValuesPath
    The shipped values file. Default: release/modpack/config-values.tsv under Root.
.PARAMETER MarkersPath
    The marker table. Default: release/modpack/config-markers.tsv under Root.
.PARAMETER ConfigDir
    A staged config/ folder to check. Default: the tree Get-PackConfigFiles generates in memory.
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$ConfigValuesPath,
    [string]$MarkersPath,
    [string]$ConfigDir
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent }
$Root = [IO.Path]::GetFullPath($Root)

. (Join-Path $PSScriptRoot 'PackShared.ps1')

try {
    $values = @(Read-ConfigValues -Root $Root -Path $ConfigValuesPath)
    $markers = @(Read-ConfigMarkers -Root $Root -Path $MarkersPath)
    if ($ConfigDir) {
        if (-not (Test-Path -LiteralPath $ConfigDir -PathType Container)) { throw "config folder not found: $ConfigDir" }
        $tree = Read-ConfigTree -Dir $ConfigDir
    }
    else { $tree = Get-PackConfigFiles -Root $Root -ConfigValuesPath $ConfigValuesPath -MarkersPath $MarkersPath }
    $findings = @(Get-ConfigMarkerFindings -Root $Root -Values $values -Markers $markers -Tree $tree)
}
catch {
    Write-Output "ERROR: $($_.Exception.Message)"
    exit 3
}

foreach ($finding in $findings) { Write-Output $finding }
if ($findings.Count -gt 0) {
    Write-Output "RESULT: FAIL - $($findings.Count) finding(s)"
    exit 1
}
$files = @($markers | ForEach-Object { $_.File } | Select-Object -Unique)
Write-Output "RESULT: OK - $(@($markers | Where-Object { $_.Kind -ne 'none' }).Count) marker(s) for $($files.Count) first-party file(s)"
