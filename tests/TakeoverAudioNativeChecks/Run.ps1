# Monitor Takeover audio, natively.
#
# Runs one compiled Y4NGZMonitorTakeover.dll (and its matching Y4NGZCore.dll) inside a play-mode Unity
# 2022.3 editor and judges each row by what the AudioListener actually renders: generated test tones
# are told apart by frequency (Goertzel), so "the alarm played" means 660 Hz reached the listener, not
# that an AudioSource reported isPlaying. Decoding is the engine's own UnityWebRequest MP3/WAV/OGG path;
# soundtrack video is a real VideoPlayer on generated MP4s with and without an audio track.
#
# Baseline and candidate are two separate runs with explicit DLLs and labels; the rows and their
# names are identical, so the two summaries compare row by row. FULL COVERAGE NEEDS -Interactive:
# in -batchmode (the default) the editor renders no frame, so the takeover's configured picture video
# never reaches its monitor handoff and E5, E6, E8, E10 and M2 are BLOCKED (exit 2), never judged.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests/TakeoverAudioNativeChecks/Run.ps1 `
#     -ProjectDirectory '<artifacts>\native\a01' -Label baseline -Interactive `
#     -MonitorAssembly '<artifacts>\baseline-monitor-9b529e1\Y4NGZMonitorTakeover.dll' `
#     -CoreAssembly '<artifacts>\baseline-monitor-9b529e1\Y4NGZCore.dll'
#
# Writes <ProjectDirectory>\results\<label>-<timestamp>\{results.txt,summary.json,unity.log}. Exit 0
# when every row passes, 1 when a row fails (a baseline run is expected to), 2 for every harness
# failure: bad inputs, staging, a failed H0 capture gate or H1 video-track control, a BLOCKED row,
# a Unity exit other than 0/1, no summary, a stall or the timeout. When
# Unity wrote no summary the runner writes one with harnessError. The project directory must be
# outside the repository; it is reused between runs
# (Library cache) and never holds an authoring Assets tree, only the fixture sources, the installed
# game's libraries and the generated media.
#
# The fixture logs a heartbeat every 15 s and ends with exit 2 when the player loop or the listener
# capture stops advancing; the runner also kills a Unity whose log has not grown for -StallMinutes.
# -Interactive drops -batchmode (the editor window opens for the run). H0 reports whether this editor
# reaches end of frame and which capture backend it uses. H1 is the video-track positive control: a
# fixture-owned VideoPlayer built like the hidden soundtrack player must get clip_audio.mp4's track to
# the listener, or E5 and E10 are BLOCKED.
#
# Boundaries the fixture supplies, not tests: a StartOfRound/TimeOfDay with their vanilla lifecycles
# skipped, a NetworkManager whose named messages are captured instead of sent (host and client are the
# same process with two profile folders; this is NOT connected-peer proof), the monitor/dialogue
# presentation methods skipped, YouTube links pre-seeded in the resolver's cache with no network,
# the game's alarm (StartOfRound.alarmSFX) and the bundled voices replaced by generated tones, and a
# bare HangarShip (StartOfRound.shipAnimator) holding the four RedLight lamps and a generated
# ShipIdle/ShipAlarm controller. Rows that inject a fault say so in their result.
param(
    [Parameter(Mandatory = $true)][string]$MonitorAssembly,
    [Parameter(Mandatory = $true)][string]$CoreAssembly,
    [Parameter(Mandatory = $true)][string]$ProjectDirectory,
    [string]$Label = 'unlabelled',
    [string[]]$Row = @(),
    [string]$UnityEditor,
    [string]$Ffmpeg,
    [string]$GameManagedDirectory = "${env:ProgramFiles(x86)}/Steam/steamapps/common/Lethal Company/Lethal Company_Data/Managed",
    [string]$BepInExCoreDirectory = "$env:APPDATA/com.kesomannen.gale/lethal-company/profiles/Current/BepInEx/core",
    [int]$TimeoutMinutes = 25,
    [int]$StallMinutes = 5,
    [switch]$Interactive
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Only row verdicts use 0 and 1: any terminating error below is a harness failure and exits 2,
# keeping whatever summary Unity wrote and otherwise recording why there is none.
trap {
    $message = $_.Exception.Message
    Write-Host "HARNESS FAILURE: $message"
    $folder = Get-Variable -Name results -ValueOnly -ErrorAction SilentlyContinue
    if ($folder -and (Test-Path -LiteralPath $folder) -and -not (Test-Path -LiteralPath (Join-Path $folder 'summary.json'))) {
        [ordered]@{ label = $Label; harnessError = $message } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'summary.json') -Encoding UTF8
    }
    exit 2
}
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$MediaRecipeVersion = 'takeover-audio-media-v1'

function Resolve-FullPath([string]$path) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path) }
function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }

$ProjectDirectory = Resolve-FullPath $ProjectDirectory
if ($ProjectDirectory.StartsWith($repoRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or $ProjectDirectory -ieq $repoRoot) {
    throw "-ProjectDirectory must be outside the repository: $ProjectDirectory"
}
if ($Label -notmatch '^[A-Za-z0-9._-]+$') { throw "-Label may only contain letters, digits, '.', '_' and '-': $Label" }
$MonitorAssembly = Resolve-FullPath $MonitorAssembly
$CoreAssembly = Resolve-FullPath $CoreAssembly
foreach ($dll in @($MonitorAssembly, $CoreAssembly)) {
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Assembly not found: $dll" }
}
foreach ($folder in @($GameManagedDirectory, $BepInExCoreDirectory)) {
    if (-not (Test-Path -LiteralPath $folder -PathType Container)) { throw "Required folder not found: $folder" }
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
if (-not $Ffmpeg) {
    $command = Get-Command ffmpeg -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $command) { throw 'ffmpeg (with libmp3lame, libvorbis, libx264 and aac) is required to generate the fixture media; pass -Ffmpeg.' }
    $Ffmpeg = $command.Source
}

# ── Project skeleton ────────────────────────────────────────────────────────────────────────────
$editorRoot = Join-Path $ProjectDirectory 'Assets/Editor'
$runtimeRoot = Join-Path $ProjectDirectory 'Assets/FixtureRuntime'
$plugins = Join-Path $ProjectDirectory 'Assets/Plugins'
foreach ($folder in @($editorRoot, $runtimeRoot, $plugins, (Join-Path $ProjectDirectory 'Packages'), (Join-Path $ProjectDirectory 'ProjectSettings'))) {
    [void](New-Item -ItemType Directory -Path $folder -Force)
}
$versionName = Split-Path (Split-Path (Split-Path $UnityEditor -Parent) -Parent) -Leaf
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'ProjectSettings/ProjectVersion.txt'), "m_EditorVersion: $versionName`n")
$modules = 'audio', 'video', 'unitywebrequest', 'unitywebrequestaudio', 'unitywebrequesttexture', 'ui', 'imgui', 'jsonserialize', 'physics', 'animation', 'ai', 'assetbundle', 'particlesystem', 'terrain', 'terrainphysics', 'uielements'
$manifest = '{"dependencies":{' + (($modules | ForEach-Object { '"com.unity.modules.' + $_ + '":"1.0.0"' }) -join ',') + '}}'
[IO.File]::WriteAllText((Join-Path $ProjectDirectory 'Packages/manifest.json'), $manifest)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'TakeoverAudioNativeChecks.cs') -Destination $editorRoot -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FixtureRuntime.cs') -Destination $runtimeRoot -Force
[IO.File]::WriteAllText((Join-Path $runtimeRoot 'NativeAudioFixture.Runtime.asmdef'), '{"name":"NativeAudioFixture.Runtime"}')

# Installed game libraries, staged once per project. Same isolation as the Blacksite runner: only the
# RuntimeInitializeOnLoadMethod startup hooks are removed from the fixture copies.
$stagedMarker = Join-Path $plugins 'staged-from.txt'
$stagedFrom = "$GameManagedDirectory|$BepInExCoreDirectory"
if (-not (Test-Path -LiteralPath $stagedMarker) -or (Get-Content -LiteralPath $stagedMarker -Raw).Trim() -ne $stagedFrom) {
    Get-ChildItem -LiteralPath $GameManagedDirectory -Filter '*.dll' |
        Where-Object Name -NotMatch '^(System|UnityEngine|mscorlib|netstandard|Mono\.|Microsoft\.|Boo\.|nunit)' |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $plugins -Force }
    Copy-Item -LiteralPath (Join-Path $GameManagedDirectory 'UnityEngine.UI.dll') -Destination $plugins -Force
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $BepInExCoreDirectory $name) -Destination $plugins -Force
    }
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

# ── Generated media ─────────────────────────────────────────────────────────────────────────────
# Every tone has its own frequency so the listener capture can tell the layers apart:
#   1000 Hz soundtrack, 1100 Hz replacement soundtrack, 1250 Hz video track,
#   660/770 Hz configured alarm (old/new), 880 Hz the "different real file" of the overlong-name row,
#   1500/1800/1200 Hz configured voices. The fixture itself makes 440 Hz (the game's alarm,
#   StartOfRound.alarmSFX) and 700 Hz (built-in voice) clips; the drone is production's own 55 Hz
#   synthesis.
$media = Join-Path $ProjectDirectory 'FixtureMedia'
$recipeFile = Join-Path $media 'recipe.txt'
if (-not (Test-Path -LiteralPath $recipeFile) -or (Get-Content -LiteralPath $recipeFile -Raw).Trim() -ne $MediaRecipeVersion) {
    if (Test-Path -LiteralPath $media) { Remove-Item -LiteralPath $media -Recurse -Force }
    [void](New-Item -ItemType Directory -Path $media -Force)
    $exact = @('-fflags', '+bitexact', '-flags:a', '+bitexact', '-map_metadata', '-1')
    function Invoke-Ffmpeg([string[]]$arguments) {
        & $Ffmpeg -hide_banner -loglevel error -y @arguments
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed: $($arguments -join ' ')" }
    }
    function New-Tone([string]$name, [double]$hz, [double]$seconds, [string[]]$codec) {
        Invoke-Ffmpeg (@('-f', 'lavfi', '-i', "sine=frequency=$($hz):sample_rate=44100:duration=$seconds", '-af', 'volume=4.0') + $codec + $exact + @((Join-Path $media $name)))
    }
    $wav = @('-c:a', 'pcm_s16le', '-ac', '1')
    $mp3 = @('-c:a', 'libmp3lame', '-b:a', '128k', '-ac', '1')
    $ogg = @('-c:a', 'libvorbis', '-q:a', '4', '-ac', '1')
    New-Tone 'theme.wav' 1000 2.0 $wav
    New-Tone 'theme.mp3' 1000 2.0 $mp3
    New-Tone 'theme.ogg' 1000 2.0 $ogg
    New-Tone 'theme_v2.wav' 1100 2.25 $wav
    New-Tone 'alarm.wav' 660 1.5 $wav
    New-Tone 'alarm.mp3' 660 1.5 $mp3
    New-Tone 'alarm_v2.wav' 770 1.75 $wav
    New-Tone 'foreign.wav' 880 1.25 $wav
    New-Tone 'voice_a.mp3' 1500 0.8 $mp3
    New-Tone 'voice_b.ogg' 1800 0.9 $ogg
    New-Tone 'voice_c.wav' 1200 1.1 $wav
    # A real, valid MP3 just under the 32 MiB cap: 780 s at 320 kbit/s stereo is about 31.2 MB, so its
    # decode takes measurably long without any injected delay.
    New-Tone 'slow.mp3' 1000 780 @('-c:a', 'libmp3lame', '-b:a', '320k', '-ac', '2')
    # Video: 4 s of high-entropy picture so the file clears the resolver's 64 KiB cached-video floor.
    $picture = @('-f', 'lavfi', '-i', 'testsrc2=size=320x180:rate=30:duration=4')
    $tone = @('-f', 'lavfi', '-i', 'sine=frequency=1250:sample_rate=48000:duration=4')
    $h264 = @('-vf', 'noise=alls=60:allf=t', '-c:v', 'libx264', '-profile:v', 'baseline', '-pix_fmt', 'yuv420p', '-b:v', '800k', '-flags:v', '+bitexact', '-movflags', '+faststart')
    Invoke-Ffmpeg ($picture + $tone + $h264 + @('-af', 'volume=4.0', '-c:a', 'aac', '-b:a', '128k', '-ac', '2', '-shortest') + $exact + @((Join-Path $media 'clip_audio.mp4')))
    Invoke-Ffmpeg ($picture + $h264 + @('-an') + $exact + @((Join-Path $media 'clip_silent.mp4')))
    # Deterministic corrupt inputs: text named as audio, and an MP4 whose ftyp header survives (so the
    # resolver's cache check accepts it) followed by bytes no decoder can read.
    $text = [Text.Encoding]::ASCII.GetBytes(('Y4NGZ takeover audio fixture: this file is not audio.' + "`n") * 300)
    [IO.File]::WriteAllBytes((Join-Path $media 'corrupt.mp3'), $text)
    [IO.File]::WriteAllBytes((Join-Path $media 'corrupt.ogg'), $text)
    $head = [IO.File]::ReadAllBytes((Join-Path $media 'clip_audio.mp4'))[0..63]
    $noise = New-Object byte[] (128KB)
    (New-Object Random 861).NextBytes($noise)
    [IO.File]::WriteAllBytes((Join-Path $media 'clip_corrupt.mp4'), [byte[]]($head + $noise))
    foreach ($video in 'clip_audio.mp4', 'clip_silent.mp4', 'clip_corrupt.mp4') {
        if ((Get-Item -LiteralPath (Join-Path $media $video)).Length -lt 64KB) { throw "$video is under the resolver's 64 KiB cached-video floor." }
    }
    [IO.File]::WriteAllText($recipeFile, $MediaRecipeVersion)
}

# ── Frozen inputs and provenance ────────────────────────────────────────────────────────────────
$inputs = Join-Path $ProjectDirectory "inputs/$Label"
[void](New-Item -ItemType Directory -Path $inputs -Force)
$frozen = @{}
foreach ($source in @($MonitorAssembly, $CoreAssembly)) {
    $target = Join-Path $inputs (Split-Path $source -Leaf)
    if (-not (Test-Path -LiteralPath $target) -or (Get-Sha256 $target) -ne (Get-Sha256 $source)) { Copy-Item -LiteralPath $source -Destination $target -Force }
    $pdb = [IO.Path]::ChangeExtension($source, '.pdb')
    if (Test-Path -LiteralPath $pdb) { Copy-Item -LiteralPath $pdb -Destination $inputs -Force }
    $frozen[(Split-Path $source -Leaf)] = $target
}
$monitorFrozen = $frozen[(Split-Path $MonitorAssembly -Leaf)]
$coreFrozen = $frozen[(Split-Path $CoreAssembly -Leaf)]
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = Join-Path $ProjectDirectory "results/$Label-$stamp"
[void](New-Item -ItemType Directory -Path $results -Force)
# Provenance only: a frozen copy of this runner outside a checkout records no git state.
function Get-GitOutput([string[]]$arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& git -C $repoRoot @arguments 2>$null)
        if ($LASTEXITCODE -eq 0) { return $output }
        return $null
    }
    catch { return $null }
    finally { $ErrorActionPreference = $previous }
}
$gitHead = Get-GitOutput @('rev-parse', 'HEAD') | Select-Object -First 1
$gitStatus = Get-GitOutput @('status', '--porcelain')
$gitDirty = if ($null -eq $gitHead) { $null } else { @($gitStatus | Where-Object { $_ }).Count -gt 0 }
$provenance = [ordered]@{
    label = $Label
    monitorAssembly = [ordered]@{ source = $MonitorAssembly; frozen = $monitorFrozen; sha256 = (Get-Sha256 $monitorFrozen) }
    coreAssembly = [ordered]@{ source = $CoreAssembly; frozen = $coreFrozen; sha256 = (Get-Sha256 $coreFrozen) }
    fixtureSources = [ordered]@{
        'TakeoverAudioNativeChecks.cs' = (Get-Sha256 (Join-Path $editorRoot 'TakeoverAudioNativeChecks.cs'))
        'FixtureRuntime.cs' = (Get-Sha256 (Join-Path $runtimeRoot 'FixtureRuntime.cs'))
    }
    media = [ordered]@{}
    unityEditor = $UnityEditor
    fixtureRoot = $PSScriptRoot
    worktree = $repoRoot
    worktreeHead = $gitHead
    worktreeDirty = $gitDirty
    startedAt = (Get-Date).ToUniversalTime().ToString('o')
}
foreach ($file in Get-ChildItem -LiteralPath $media -File | Where-Object Name -ne 'recipe.txt' | Sort-Object Name) {
    $provenance.media[$file.Name] = Get-Sha256 $file.FullName
}
$provenance | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $results 'inputs.json') -Encoding UTF8

# ── Run ─────────────────────────────────────────────────────────────────────────────────────────
$logPath = Join-Path $results 'unity.log'
$rowArgument = if ($Row.Count -gt 0) { ($Row | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }) -join ',' } else { 'all' }
function Quote([string]$value) { '"' + $value + '"' }
# A graphics device is required either way: VideoPlayer and the takeover's RenderTextures need one.
$arguments = @()
if (-not $Interactive) { $arguments += '-batchmode' }
$arguments += @(
    '-accept-apiupdate', '-projectPath', (Quote $ProjectDirectory),
    '-executeMethod', 'TakeoverAudioNativeChecks.Run',
    '-logFile', (Quote $logPath),
    '-monitorAssembly', (Quote $monitorFrozen), '-monitorSha256', $provenance.monitorAssembly.sha256,
    '-coreAssembly', (Quote $coreFrozen), '-coreSha256', $provenance.coreAssembly.sha256,
    '-bepinexCore', (Quote ([IO.Path]::GetFullPath($BepInExCoreDirectory))),
    '-mediaSource', (Quote $media),
    '-resultsDirectory', (Quote $results),
    '-fixtureLabel', $Label,
    '-rows', $rowArgument
)
Write-Host "Unity: $UnityEditor ($(if ($Interactive) { 'interactive' } else { 'batch mode' }))"
if (-not $Interactive) { Write-Warning 'Batch mode renders no frame: the rows that need rendered frames, E5, E6, E8, E10 and M2, will be BLOCKED (exit 2). Pass -Interactive for full coverage.' }
Write-Host "Monitor Takeover: $monitorFrozen ($($provenance.monitorAssembly.sha256))"
Write-Host "Core: $coreFrozen ($($provenance.coreAssembly.sha256))"
Write-Host "Results: $results"
$process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle $(if ($Interactive) { 'Normal' } else { 'Hidden' }) -PassThru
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
    elseif (($now - $logGrewAt).TotalMinutes -ge $StallMinutes) { $reason = "stalled: unity.log did not grow for $StallMinutes minutes despite the 15 s heartbeat" }
    if ($reason) {
        $process.Kill()
        $last = @()
        if (Test-Path -LiteralPath $logPath) {
            $last = @(Select-String -LiteralPath $logPath -Pattern '^\[TakeoverAudioFixture\]' | Select-Object -Last 3 | ForEach-Object { $_.Line })
        }
        throw "Takeover audio checks $reason. Last fixture lines: $($last -join ' || '). See $logPath"
    }
}
$resultText = Join-Path $results 'results.txt'
$summary = Join-Path $results 'summary.json'
if (Test-Path -LiteralPath $resultText) { Get-Content -LiteralPath $resultText }
if (-not (Test-Path -LiteralPath $summary)) {
    if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Tail 60 }
    throw "Takeover audio checks produced no summary (Unity exit $($process.ExitCode)). See $logPath"
}
if ($process.ExitCode -ne 0 -and $process.ExitCode -ne 1) {
    if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Tail 60 }
    throw "Takeover audio harness failure (Unity exit $($process.ExitCode)). See $summary"
}
exit $process.ExitCode
