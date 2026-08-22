[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Contracted.md"
    OutputPath = "preview-thunderstore-contracted.html"
    PackageName = "Contracted"
    PackageDescription = "Contracts, escalations including Bundy, ship systems, a custom terminal and shop, the monitor takeover, and quota progression for Lethal Company."
    IconPath = "icon.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
