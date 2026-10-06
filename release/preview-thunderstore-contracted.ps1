[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Contracted.md"
    OutputPath = "preview-thunderstore-contracted.html"
    PackageName = "Contracted"
    PackageDescription = "Contracts on every moon, with rewards, penalties and mid-round escalations."
    IconPath = "icons\Contracted.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
