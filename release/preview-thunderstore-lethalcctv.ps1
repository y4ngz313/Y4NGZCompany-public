[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\LethalCCTV.md"
    OutputPath = "preview-thunderstore-lethalcctv.html"
    PackageName = "LethalCCTV"
    PackageDescription = "Viewable security cameras, alarms, and locked stashes all controlled by a mainframe in the facility."
    IconPath = "icons\LethalCCTV.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
