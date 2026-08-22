[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Y4NGZCore.md"
    OutputPath = "preview-thunderstore-y4ngzcore.html"
    PackageName = "Y4NGZCore"
    PackageDescription = "Shared placement and runtime core for Y4NGZ mods: interior fixture placement, authored placement tables, and common runtime services. A library - it adds no gameplay on its own."
    IconPath = "icon.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
