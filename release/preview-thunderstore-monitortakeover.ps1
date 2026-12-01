[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\MonitorTakeover.md"
    OutputPath = "preview-thunderstore-monitortakeover.html"
    PackageName = "MonitorTakeover"
    PackageDescription = "Quota rewards delivered by an in-ship broadcast displayed on the monitors."
    IconPath = "icons\MonitorTakeover.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
