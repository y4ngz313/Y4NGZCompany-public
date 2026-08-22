[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\LethalCCTV.md"
    OutputPath = "preview-thunderstore-lethalcctv.html"
    PackageName = "LethalCCTV"
    PackageDescription = "Facility CCTV cameras, security alarms, a hackable mainframe, code-locked company stashes, and a ship CCTV terminal for Lethal Company."
    IconPath = "icons\LethalCCTV.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
