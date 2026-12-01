Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Dot-sourced by generate-pins.ps1, stage-pack.ps1, check-pins.ps1, check-moon-config.ps1 and check-config-markers.ps1: the Gale profile
# reader, the readers of the pack's source files (pack.json, pins.txt, first-party.tsv, config-values.tsv, config-markers.tsv), the
# generated config tree (Get-PackConfigFiles) and the marker rules M1-M6 that the stager and check-config-markers.ps1 share.

function Get-GaleProfileMods {
    # Reads Gale's SQLite database through the Windows system library with a read-only handle, so it
    # never writes, checkpoints or locks and works while Gale is running.
    param(
        [Parameter(Mandatory)][string]$DatabasePath,
        [Parameter(Mandatory)][string]$ProfileName
    )

    if (-not ('Y4NGZ.GaleSqlite' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Y4NGZ {
    public static class GaleSqlite {
        const string Dll = "winsqlite3.dll";
        const int OpenReadOnly = 1;
        const int Row = 100;

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int bytes, IntPtr destructor);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text(IntPtr stmt, int column);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_column_bytes(IntPtr stmt, int column);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_errmsg(IntPtr db);

        static byte[] Utf8Z(string text) {
            return Encoding.UTF8.GetBytes(text + "\0");
        }

        static string Message(IntPtr db) {
            return Marshal.PtrToStringAnsi(sqlite3_errmsg(db));
        }

        // First column of the first row of sql with one text parameter; null when no row matches.
        public static string QueryText(string path, string sql, string parameter) {
            IntPtr db;
            int rc = sqlite3_open_v2(Utf8Z(path), out db, OpenReadOnly, IntPtr.Zero);
            try {
                if (rc != 0) throw new InvalidOperationException("sqlite3_open_v2 failed (" + rc + "): " + path);
                IntPtr stmt;
                rc = sqlite3_prepare_v2(db, Utf8Z(sql), -1, out stmt, IntPtr.Zero);
                if (rc != 0) throw new InvalidOperationException("sqlite3_prepare_v2 failed (" + rc + "): " + Message(db));
                try {
                    byte[] value = Encoding.UTF8.GetBytes(parameter);
                    rc = sqlite3_bind_text(stmt, 1, value, value.Length, new IntPtr(-1));
                    if (rc != 0) throw new InvalidOperationException("sqlite3_bind_text failed (" + rc + "): " + Message(db));
                    rc = sqlite3_step(stmt);
                    if (rc != Row) {
                        if (rc == 101) return null;
                        throw new InvalidOperationException("sqlite3_step failed (" + rc + "): " + Message(db));
                    }
                    IntPtr text = sqlite3_column_text(stmt, 0);
                    if (text == IntPtr.Zero) return "";
                    byte[] bytes = new byte[sqlite3_column_bytes(stmt, 0)];
                    Marshal.Copy(text, bytes, 0, bytes.Length);
                    return Encoding.UTF8.GetString(bytes);
                }
                finally { sqlite3_finalize(stmt); }
            }
            finally { if (db != IntPtr.Zero) sqlite3_close(db); }
        }
    }
}
'@
    }

    if (-not (Test-Path -LiteralPath $DatabasePath -PathType Leaf)) {
        throw "Gale database not found: $DatabasePath"
    }
    $json = [Y4NGZ.GaleSqlite]::QueryText((Resolve-Path -LiteralPath $DatabasePath).Path, 'SELECT mods FROM profiles WHERE name = ?1', $ProfileName)
    if ($null -eq $json) { throw "Gale profile '$ProfileName' not found in $DatabasePath" }

    # A Thunderstore entry has FullName and Backend. A locally imported mod has no fullName or backend, only name
    # and version (null for a zip without a manifest); it reads as Backend Local with FullName $null.
    # Windows PowerShell 5.1 emits a JSON array as one object, so foreach (not the pipeline) enumerates it.
    foreach ($mod in (ConvertFrom-Json $json)) {
        if ($null -ne $mod.PSObject.Properties['fullName']) {
            [pscustomobject]@{ FullName = [string]$mod.fullName; Name = $null; Version = $null; Enabled = [bool]$mod.enabled; Backend = [string]$mod.backend }
        }
        else {
            $version = $mod.PSObject.Properties['version']
            [pscustomobject]@{
                FullName = $null; Name = [string]$mod.name; Version = $(if ($null -eq $version -or $null -eq $version.Value) { $null } else { [string]$version.Value })
                Enabled = [bool]$mod.enabled; Backend = 'Local'
            }
        }
    }
}

function Read-JsonFile {
    param([string]$Path, [string]$Label)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Label not found" }
    try { return [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
    catch { throw "$Label is not valid JSON: $($_.Exception.Message)" }
}

function Read-Pack {
    param([string]$Root)
    Read-JsonFile -Path (Join-Path $Root 'release/modpack/pack.json') -Label 'release/modpack/pack.json'
}

# A Namespace-Name-x.y.z dependency string as {Pin, Key, Namespace, Name, VersionText, Version}; $null when it is not one.
function ConvertTo-Pin {
    param([string]$Text)
    if ($Text -notmatch '^(?<ns>[A-Za-z0-9_]+)-(?<name>[A-Za-z0-9_]+)-(?<ver>\d+\.\d+\.\d+)$') { return $null }
    [pscustomobject]@{
        Pin = $Text; Key = "$($Matches['ns'])-$($Matches['name'])"; Namespace = $Matches['ns']
        Name = $Matches['name']; VersionText = $Matches['ver']; Version = [version]$Matches['ver']
    }
}

# The dependency lines of release/modpack/pins.txt (blank lines and # comments skipped), in file order.
function Read-Pins {
    param([string]$Root)
    $path = Join-Path $Root 'release/modpack/pins.txt'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw 'release/modpack/pins.txt not found' }
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadAllLines($path)) {
        $lineNumber++
        $text = $line.Trim()
        if ($text -eq '' -or $text.StartsWith('#')) { continue }
        $pin = ConvertTo-Pin $text
        if ($null -eq $pin) { throw "release/modpack/pins.txt line ${lineNumber}: not a Namespace-Name-x.y.z dependency string: $text" }
        $pin
    }
}

# The rows of release/modpack/first-party.tsv as {Package, Key, Repo, SameRepo, VersionText, Version}; the version is
# the literal x.y.z of the VersionSource column or the first '## x.y.z' heading of the changelog it names.
function Read-FirstParty {
    param([string]$Root)
    $path = Join-Path $Root 'release/modpack/first-party.tsv'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw 'release/modpack/first-party.tsv not found' }
    $lines = @([IO.File]::ReadAllLines($path) | Where-Object { $_.Trim() -ne '' })
    if ($lines.Count -eq 0 -or $lines[0] -ne "Package`tThunderstore`tRepo`tVersionSource") {
        throw 'release/modpack/first-party.tsv needs the header Package, Thunderstore, Repo, VersionSource (tab separated)'
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($line in ($lines | Select-Object -Skip 1)) {
        $columns = $line.Split("`t")
        if ($columns.Count -ne 4 -or @($columns | Where-Object { $_.Trim() -eq '' }).Count -gt 0 -or $columns[1] -notmatch '^[A-Za-z0-9_]+-[A-Za-z0-9_]+$') {
            throw "release/modpack/first-party.tsv row is not Package, Namespace-Name, Repo, VersionSource: $line"
        }
        if (-not $seen.Add($columns[1])) { throw "release/modpack/first-party.tsv lists $($columns[1]) twice" }
        $source = $columns[3]
        if ($source -match '^\d+\.\d+\.\d+$') { $versionText = $source }
        elseif ($source -match '^release/changelogs/[A-Za-z0-9_]+\.md$') {
            $changelog = Join-Path $Root $source
            if (-not (Test-Path -LiteralPath $changelog -PathType Leaf)) { throw "$source not found" }
            $versionText = Get-ChangelogTopVersion $changelog
            if ($null -eq $versionText) { throw "$source has no '## x.y.z' heading" }
        }
        else { throw "release/modpack/first-party.tsv VersionSource for $($columns[0]) is neither a changelog path nor x.y.z: $source" }
        [pscustomobject]@{
            Package = $columns[0]; Key = $columns[1]; Repo = $columns[2]; SameRepo = ($columns[2] -eq 'Y4NGZCompany')
            VersionText = $versionText; Version = [version]$versionText
        }
    }
}

# Why a BepInEx section or key name is not allowed (ConfigDefinition: non-empty here, no edge whitespace, none of = \n \t \ " ' [ ]); $null when fine.
function Get-ConfigNameProblem {
    param([string]$Name)
    if ($Name -eq '') { return 'must be non-empty' }
    if ($Name -cne $Name.Trim()) { return 'must not start or end with whitespace' }
    if ($Name.IndexOfAny([char[]]@('=', "`n", "`r", "`t", '\', '"', "'", '[', ']')) -ge 0) { return "must not hold any of = newline tab \ `" ' [ ]" }
}

# The rows of release/modpack/config-values.tsv (or of the file at -Path) as {Line, File, Section, Key, Value, Note}; Line is the
# 1-based line of the file (the header is line 1). Throws, naming the line, on any malformed row.
function Read-ConfigValues {
    param([string]$Root, [string]$Path)
    if (-not $Path) { $Path = Join-Path $Root 'release/modpack/config-values.tsv' }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw 'release/modpack/config-values.tsv not found' }
    $header = "file`tsection`tkey`tvalue`tnote"
    $lines = [IO.File]::ReadAllLines($Path)   # splits on LF, CRLF and CR, so no cell holds a line break
    if ($lines.Count -eq 0 -or $lines[0] -cne $header) {
        throw 'release/modpack/config-values.tsv needs the header file, section, key, value, note (tab separated)'
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $fileCase = @{}
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $line = $i + 1
        $columns = $lines[$i].Split("`t")
        if ($columns.Count -ne 5) { throw "release/modpack/config-values.tsv line ${line}: expected 5 tab-separated columns, found $($columns.Count)" }
        $file, $section, $key, $value, $note = $columns
        if ($value -cne $value.Trim()) { throw "release/modpack/config-values.tsv line ${line}: value must not start or end with whitespace (BepInEx trims it): '$value'" }
        if ($file -notlike '*.cfg' -or -not (Test-PackRelativePath $file) -or $file.Split('/')[-1] -ceq '.cfg') {
            throw "release/modpack/config-values.tsv line ${line}: file must be a relative name ending .cfg, with no '..', drive or backslash: '$file'"
        }
        foreach ($part in @(@('section', $section), @('key', $key))) {
            $problem = Get-ConfigNameProblem $part[1]
            if ($problem) { throw "release/modpack/config-values.tsv line ${line}: $($part[0]) ${problem}: '$($part[1])'" }
        }
        if ($key.StartsWith('#')) { throw "release/modpack/config-values.tsv line ${line}: key must not start with '#' (BepInEx reads the line as a comment): '$key'" }
        $lower = $file.ToLowerInvariant()
        if ($fileCase.ContainsKey($lower) -and $fileCase[$lower] -cne $file) { throw "release/modpack/config-values.tsv line ${line}: file '$file' differs only by case from '$($fileCase[$lower])'" }
        $fileCase[$lower] = $file
        if (-not $seen.Add("$file`t$section`t$key")) { throw "release/modpack/config-values.tsv line ${line}: duplicate row for $file [$section] $key" }
        [pscustomobject]@{ Line = $line; File = $file; Section = $section; Key = $key; Value = $value; Note = $note }
    }
}

# True when a path under config/ is relative, with forward slashes only and no '..', '.', empty segment or drive.
function Test-PackRelativePath {
    param([string]$Path)
    if ($Path.Contains('\') -or $Path.Contains(':') -or $Path.StartsWith('/')) { return $false }
    @($Path.Split('/') | Where-Object { $_ -eq '' -or $_ -eq '.' -or $_ -eq '..' }).Count -eq 0
}

# The rows of release/modpack/config-markers.tsv (or of the file at -Path) as {Line, Package, Version, File, Marker, Kind, Section, Key,
# Path, Value, Source}; Kind is 'key' ([Section] Key, written into File), 'side' (a side file Path under config/) or 'none' (marker '-').
# Throws, naming the line, on any malformed row.
function Read-ConfigMarkers {
    param([string]$Root, [string]$Path)
    if (-not $Path) { $Path = Join-Path $Root 'release/modpack/config-markers.tsv' }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw 'release/modpack/config-markers.tsv not found' }
    $header = "package`tversion`tfile`tmarker`tvalue`tsource"
    $lines = [IO.File]::ReadAllLines($Path)
    if ($lines.Count -eq 0 -or $lines[0] -cne $header) {
        throw 'release/modpack/config-markers.tsv needs the header package, version, file, marker, value, source (tab separated)'
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $seenSide = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $line = $i + 1
        $columns = $lines[$i].Split("`t")
        if ($columns.Count -ne 6) { throw "release/modpack/config-markers.tsv line ${line}: expected 6 tab-separated columns, found $($columns.Count)" }
        $package, $version, $file, $marker, $value, $source = $columns
        if ($package -cnotmatch '^[A-Za-z0-9_]+$') { throw "release/modpack/config-markers.tsv line ${line}: package must be letters, digits and underscores: '$package'" }
        if ($version -cnotmatch '^\d+\.\d+\.\d+$') { throw "release/modpack/config-markers.tsv line ${line}: version must be x.y.z: '$version'" }
        if ($file -notlike '*.cfg' -or -not (Test-PackRelativePath $file) -or $file.Split('/')[-1] -ceq '.cfg') {
            throw "release/modpack/config-markers.tsv line ${line}: file must be a relative name ending .cfg, with no '..', drive or backslash: '$file'"
        }
        if ($value -cne $value.Trim()) { throw "release/modpack/config-markers.tsv line ${line}: value must not start or end with whitespace: '$value'" }
        if ($source.Trim() -eq '') { throw "release/modpack/config-markers.tsv line ${line}: source must say where the value was read" }
        $kind = 'none'; $section = $null; $key = $null; $side = $null
        if ($marker -cne '-') {
            if ($marker.StartsWith('[')) {
                if ($marker -cnotmatch '^\[(?<section>[^\]]*)\] (?<key>.*)$') { throw "release/modpack/config-markers.tsv line ${line}: marker must be '[Section] Key', a side-file path or '-': '$marker'" }
                $kind = 'key'; $section = $Matches['section']; $key = $Matches['key']
                foreach ($part in @(@('section', $section), @('key', $key))) {
                    $problem = Get-ConfigNameProblem $part[1]
                    if ($problem) { throw "release/modpack/config-markers.tsv line ${line}: marker $($part[0]) ${problem}: '$($part[1])'" }
                }
                if ($key.StartsWith('#')) { throw "release/modpack/config-markers.tsv line ${line}: marker key must not start with '#' (BepInEx reads the line as a comment): '$key'" }
            }
            else {
                if (-not (Test-PackRelativePath $marker) -or $marker -like '*.cfg') {
                    throw "release/modpack/config-markers.tsv line ${line}: a side-file marker must be a relative path not ending .cfg, with no '..', drive or backslash: '$marker'"
                }
                $kind = 'side'; $side = $marker
                if (-not $seenSide.Add($side)) { throw "release/modpack/config-markers.tsv line ${line}: side file $side is listed twice" }
            }
        }
        if (($kind -eq 'none') -ne ($value -eq '')) { throw "release/modpack/config-markers.tsv line ${line}: value must be empty exactly when the marker is '-'" }
        if (-not $seen.Add("$file`t$marker")) { throw "release/modpack/config-markers.tsv line ${line}: duplicate row for $file $marker" }
        [pscustomobject]@{
            Line = $line; Package = $package; Version = $version; File = $file; Marker = $marker; Kind = $kind
            Section = $section; Key = $key; Path = $side; Value = $value; Source = $source
        }
    }
}

# The config tree the pack ships, as an ordered map of relative path under config/ (forward slashes) to file text: every
# config-values.tsv file with its key markers first, then its rows, sections in first-appearance order, and every side-file
# marker as its value plus LF. File and section names group ordinally (BepInEx names are case-sensitive; PowerShell's [ordered]
# is not). CRLF is what BepInEx itself writes on Windows; there is no byte order mark and the file ends with one CRLF.
function Get-PackConfigFiles {
    param([string]$Root, [string]$ConfigValuesPath, [string]$MarkersPath)
    $values = @(Read-ConfigValues -Root $Root -Path $ConfigValuesPath)
    $markers = @(Read-ConfigMarkers -Root $Root -Path $MarkersPath)
    $entries = [System.Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
    foreach ($row in $values) { if (-not $entries.Contains($row.File)) { $entries[$row.File] = [System.Collections.Generic.List[object]]::new() } }
    foreach ($row in @($markers | Where-Object { $_.Kind -eq 'key' })) {
        if (-not $entries.Contains($row.File)) { $entries[$row.File] = [System.Collections.Generic.List[object]]::new() }
        $entries[$row.File].Add($row)
    }
    foreach ($row in $values) { $entries[$row.File].Add($row) }
    $files = [System.Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
    foreach ($name in $entries.Keys) {
        $sections = [System.Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
        foreach ($row in $entries[$name]) {
            if (-not $sections.Contains($row.Section)) { $sections[$row.Section] = [System.Collections.Generic.List[string]]::new() }
            $sections[$row.Section].Add("$($row.Key) = $($row.Value)")
        }
        $blocks = foreach ($section in $sections.Keys) { (@("[$section]") + $sections[$section]) -join "`r`n" }
        $files[$name] = ($blocks -join "`r`n`r`n") + "`r`n"
    }
    foreach ($row in @($markers | Where-Object { $_.Kind -eq 'side' })) { $files[$row.Path] = $row.Value + "`n" }
    return , $files
}

# The files under a staged config/ folder as an ordered map of relative path (forward slashes) to text; empty when the folder is missing.
function Read-ConfigTree {
    param([string]$Dir)
    $tree = [System.Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
    if (Test-Path -LiteralPath $Dir -PathType Container) {
        $base = [IO.Path]::GetFullPath($Dir).TrimEnd('\')
        foreach ($file in (Get-ChildItem -LiteralPath $base -Recurse -File)) {
            $tree[$file.FullName.Substring($base.Length + 1).Replace('\', '/')] = [IO.File]::ReadAllText($file.FullName)
        }
    }
    return , $tree
}

# The value of every key a cfg text holds, as an ordinal map of "section TAB key" to the first value (BepInEx's 'Key = Value' lines).
function Read-CfgText {
    param([string]$Text)
    $cells = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    $section = $null
    foreach ($line in ($Text -split "`r?`n")) {
        $trimmed = $line.Trim()
        if ($trimmed -eq '' -or $trimmed.StartsWith('#')) { continue }
        if ($trimmed -match '^\[(?<name>.*)\]$') { $section = $Matches['name']; continue }
        $at = $trimmed.IndexOf('=')
        if ($null -eq $section -or $at -lt 1) { continue }
        $id = "$section`t$($trimmed.Substring(0, $at).Trim())"
        if (-not $cells.ContainsKey($id)) { $cells[$id] = $trimmed.Substring($at + 1).Trim() }
    }
    return , $cells
}

# Rules M1-M6 over the parsed tables ($Values, $Markers) and a config tree ($Tree: relative path to text): the findings as
# "RULE M<n>: <text>" strings, none when the tables and the tree agree. check-config-markers.ps1 and stage-pack.ps1 both call this.
function Get-ConfigMarkerFindings {
    param([string]$Root, $Values, $Markers, $Tree)
    $findings = [Collections.Generic.List[string]]::new()
    $firstParty = @{}
    foreach ($row in @(Read-FirstParty -Root $Root)) { $firstParty[$row.Package] = $row }
    $pins = @{}
    foreach ($pin in @(Read-Pins -Root $Root)) { $pins[$pin.Key] = $pin }
    $shipped = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $valueIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($row in @($Values)) { [void]$shipped.Add($row.File); [void]$valueIds.Add("$($row.File)`t$($row.Section)`t$($row.Key)") }
    $markerFiles = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($row in @($Markers)) { [void]$markerFiles.Add($row.File) }

    # M1 every shipped first-party file has a marker row.
    foreach ($file in $shipped) {
        if ($file -like '*y4ngz*' -and -not $markerFiles.Contains($file)) { $findings.Add("RULE M1: $file is a shipped first-party file with no row in config-markers.tsv") }
    }

    # M2 the table agrees with first-party.tsv and config-values.tsv.
    $packageOfFile = @{}
    $mixed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $markedNone = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $markedSome = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($row in @($Markers)) {
        $where = "config-markers.tsv line $($row.Line)"
        if (-not $firstParty.ContainsKey($row.Package)) { $findings.Add("RULE M2: $where names $($row.Package), which is not a package in first-party.tsv") }
        if (-not $shipped.Contains($row.File)) { $findings.Add("RULE M2: $where guards $($row.File), which config-values.tsv does not ship") }
        if (-not $packageOfFile.ContainsKey($row.File)) { $packageOfFile[$row.File] = $row.Package }
        elseif ($packageOfFile[$row.File] -cne $row.Package -and $mixed.Add($row.File)) { $findings.Add("RULE M2: $($row.File) has marker rows from $($packageOfFile[$row.File]) and $($row.Package)") }
        if ($row.Kind -eq 'key' -and $valueIds.Contains("$($row.File)`t$($row.Section)`t$($row.Key)")) {
            $findings.Add("RULE M2: $where marker [$($row.Section)] $($row.Key) is also a row of config-values.tsv")
        }
        if ($row.Kind -eq 'none') { [void]$markedNone.Add($row.File) } else { [void]$markedSome.Add($row.File) }
    }
    foreach ($file in $markedNone) {
        if ($markedSome.Contains($file)) { $findings.Add("RULE M2: $file has a '-' row next to marker rows") }
    }

    # M3 the markers were read from the pinned version.
    $versionsSeen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($row in @($Markers)) {
        if (-not $firstParty.ContainsKey($row.Package) -or -not $versionsSeen.Add("$($row.Package)`t$($row.Version)")) { continue }
        $pin = $pins[$firstParty[$row.Package].Key]
        if ($null -eq $pin) { $findings.Add("RULE M3: $($row.Package) markers were read from $($row.Version); pins.txt has no pin for $($firstParty[$row.Package].Key)") }
        elseif ($pin.VersionText -cne $row.Version) { $findings.Add("RULE M3: $($row.Package) markers were read from $($row.Version); pins.txt pins $($pin.VersionText); re-read them from the pinned version") }
    }

    # M4 a same-repo marker is not older than the constant it was read from.
    foreach ($row in @($Markers | Where-Object { $_.Kind -ne 'none' })) {
        if (-not $firstParty.ContainsKey($row.Package) -or -not $firstParty[$row.Package].SameRepo) { continue }
        if ($row.Source -cnotmatch '^(?<path>[^#\s]+)#(?<name>[A-Za-z_]\w*)$') { continue }
        $path = $Matches['path']; $name = $Matches['name']
        $label = if ($row.Kind -eq 'key') { $row.Marker } else { $row.Path }
        $sourcePath = Join-Path $Root $path
        $current = $null
        if (Test-Path -LiteralPath $sourcePath -PathType Leaf) {
            $found = [regex]::Match([IO.File]::ReadAllText($sourcePath), '\b' + [regex]::Escape($name) + '\s*=\s*(\d+)\s*;')
            if ($found.Success) { $current = [int]$found.Groups[1].Value }
        }
        if ($null -eq $current) { $findings.Add("RULE M4: $($row.Package) $label = $($row.Value) cannot be compared; $name is not an integer constant in $path") }
        else {
            $number = 0
            if (-not [int]::TryParse($row.Value, [ref]$number) -or $number -lt $current) { $findings.Add("RULE M4: $($row.Package) $label = $($row.Value) is older than $name = $current in $path") }
        }
    }

    # M5 the tree holds every marker; M6 and none of them is older than the table's value.
    $cfgCells = @{}
    foreach ($row in @($Markers | Where-Object { $_.Kind -ne 'none' })) {
        $needs = "$($row.Package) $($row.Version)"
        if ($row.Kind -eq 'side') {
            if (-not $Tree.Contains($row.Path)) { $findings.Add("RULE M5: config/$($row.Path) is missing; $needs needs it"); continue }
            $name = "config/$($row.Path)"
            $found = ($Tree[$row.Path] -split "`r?`n")[0].Trim()
        }
        else {
            if ($Tree.Contains($row.File) -and -not $cfgCells.ContainsKey($row.File)) { $cfgCells[$row.File] = Read-CfgText $Tree[$row.File] }
            $id = "$($row.Section)`t$($row.Key)"
            if (-not $cfgCells.ContainsKey($row.File) -or -not $cfgCells[$row.File].ContainsKey($id)) {
                $findings.Add("RULE M5: config/$($row.File) lacks $($row.Marker), which $needs needs ($($row.Value))"); continue
            }
            $name = "config/$($row.File) $($row.Marker)"
            $found = $cfgCells[$row.File][$id]
        }
        $wanted = 0; $have = 0
        $older = if ([int]::TryParse($row.Value, [ref]$wanted) -and [int]::TryParse($found, [ref]$have)) { $have -lt $wanted } else { $found -cne $row.Value }
        if ($older) { $findings.Add("RULE M6: $name is $found, older than the $($row.Value) $needs needs") }
    }
    return $findings
}

# The x.y.z of the first '## x.y.z' heading of a changelog file; $null without one.
function Get-ChangelogTopVersion {
    param([string]$Path)
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if ($line -match '^##\s+(\d+\.\d+\.\d+)(\s|$)') { return $Matches[1] }
    }
    return $null
}
