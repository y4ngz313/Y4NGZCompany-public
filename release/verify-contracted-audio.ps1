[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$RepoRoot)
$ErrorActionPreference = 'Stop'
$manifestPath = Join-Path $RepoRoot 'runtime-assets\y4ngz-contracted-audio.manifest.json'
$bundlePath = Join-Path $RepoRoot 'runtime-assets\y4ngz-contracted-audio.bundle'
if (!(Test-Path -LiteralPath $manifestPath) -or !(Test-Path -LiteralPath $bundlePath)) { throw 'Build the compressed Contracted audio bundle and manifest before Release.' }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath $bundlePath -Algorithm SHA256).Hash -ine $manifest.bundleSha256) { throw 'Compressed audio bundle does not match its verified manifest.' }
$expected = @{}
foreach ($clip in $manifest.clips) {
    $path = Join-Path $RepoRoot $clip.source
    if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $clip.sourceSha256) { throw "Audio master changed; rebuild compressed audio: $($clip.source)" }
    $expected[[IO.Path]::GetFullPath($path)] = $true
}
$actual = @('bundy', 'contracts\WasteDisposal', 'contracts\Payload', 'contracts\Survey', 'contracts\PestControl') | ForEach-Object {
    Get-ChildItem -LiteralPath (Join-Path $RepoRoot "src\Y4NGZCompany\assets\audio\$_") -Filter '*.wav' -File
}
if (@($actual).Count -ne $expected.Count) { throw 'Audio master inventory changed; regenerate the compressed audio manifest.' }
foreach ($file in $actual) { if (!$expected.ContainsKey($file.FullName)) { throw "Unbundled audio master: $($file.Name)" } }
Write-Host "Compressed Contracted audio verified: $($expected.Count) clips."
