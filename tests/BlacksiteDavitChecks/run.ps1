param(
    [Parameter(Mandatory=$true)][string]$UnityEditor,
    [string]$ShipBundle,
    [string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (-not $ShipBundle) { $ShipBundle=Join-Path $repoRoot 'runtime-assets/blacksite-ship.bundle' }
if (-not $OutputDirectory) { $OutputDirectory=Join-Path $repoRoot 'artifacts/blacksite-davit-1002' }
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
$ShipBundle=[IO.Path]::GetFullPath($ShipBundle)
if (-not (Test-Path -LiteralPath $UnityEditor)) { throw 'Supply the Unity 2022.3 editor executable.' }
if (-not (Test-Path -LiteralPath $ShipBundle)) { throw 'The actual local ship bundle is required.' }
$project=Join-Path $OutputDirectory 'unity'
$editor=Join-Path $project 'Assets/Editor'
New-Item -ItemType Directory -Force $editor,(Join-Path $project 'Packages'),(Join-Path $project 'ProjectSettings') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DavitChecks.cs') -Destination $editor
$source=Join-Path $repoRoot 'src/Y4NGZCompany/Escalations/BlacksiteRetrieval'
foreach($file in @('BlacksiteRappelDavit.cs','BlacksiteRopeVisual.cs')) {
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination (Join-Path $project 'Assets')
}
# Geometry checks pin the unchanged external traversal contract, using the current DropZ constant.
$policy=Get-Content -LiteralPath (Join-Path $source 'BlacksiteLandingGearPolicy.cs') -Raw
$drop=[regex]::Match($policy,'DropZ\s*=\s*([0-9.]+f)').Groups[1].Value
if (-not $drop) { throw 'Cannot read the production cable-column constant.' }
Set-Content -LiteralPath (Join-Path $project 'Assets/GeometryAnchor.cs') -Value "namespace Y4NGZCompany.Escalations.BlacksiteRetrieval { internal static class BlacksiteRappelGeometry { internal static readonly UnityEngine.Vector3 CableTopLocal = new UnityEngine.Vector3(0,0,$drop); } }"
Set-Content -LiteralPath (Join-Path $project 'Assets/AssemblyInfo.cs') -Value '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]'
Set-Content -LiteralPath (Join-Path $project 'Packages/manifest.json') -Value '{"dependencies":{"com.unity.modules.physics":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.audio":"1.0.0","com.unity.modules.assetbundle":"1.0.0","com.unity.modules.particlesystem":"1.0.0","com.unity.modules.imageconversion":"1.0.0"}}'
Set-Content -LiteralPath (Join-Path $project 'ProjectSettings/ProjectVersion.txt') -Value 'm_EditorVersion: 2022.3.62f2'
$log=Join-Path $OutputDirectory 'checks.log'
$arguments=@('-batchmode','-projectPath',('"'+$project+'"'),'-executeMethod','DavitChecks.Run',
    '-blacksiteBundlePath',('"'+$ShipBundle+'"'),'-davitOutput',('"'+$OutputDirectory+'"'),'-logFile',('"'+$log+'"'))
$process=Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Davit checks failed; see $log" }
Write-Output "Davit geometry and rendered previews passed: $OutputDirectory"
