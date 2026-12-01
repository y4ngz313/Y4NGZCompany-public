[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\BloodVFX.md"
    OutputPath = "preview-thunderstore-y4ngzbloodfx.html"
    PackageName = "BloodVFX"
    PackageDescription = "Improved blood effects and gore for player deaths."
    IconPath = "icons\BloodVFX.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
