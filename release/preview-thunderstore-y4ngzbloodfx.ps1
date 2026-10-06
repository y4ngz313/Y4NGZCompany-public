[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Y4NGZBloodFX.md"
    OutputPath = "preview-thunderstore-y4ngzbloodfx.html"
    PackageName = "BloodVFX"
    PackageDescription = "Blood and gore that stays on bodies and walls."
    IconPath = "icon.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
