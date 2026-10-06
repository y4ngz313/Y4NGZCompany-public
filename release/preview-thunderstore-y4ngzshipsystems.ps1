[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Y4NGZShipSystems.md"
    OutputPath = "preview-thunderstore-y4ngzshipsystems.html"
    PackageName = "ShipSystems"
    PackageDescription = (Get-Content -LiteralPath (Join-Path $PSScriptRoot "manifests\Y4NGZShipSystems.json") -Raw | ConvertFrom-Json).description
    IconPath = "icons\Y4NGZShipSystems.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
