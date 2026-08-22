[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Y4NGZBloodFX.md"
    OutputPath = "preview-thunderstore-y4ngzbloodfx.html"
    PackageName = "Y4NGZBloodFX"
    PackageDescription = "HDRP decal-based blood and gore for Lethal Company. Persistent wound decals, pooling, and splatter, driven by a small public API so other mods can use it too."
    IconPath = "icon.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
