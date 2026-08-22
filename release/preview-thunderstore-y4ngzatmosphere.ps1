[CmdletBinding()]
param([switch]$NoOpen)

Import-Module (Join-Path $PSScriptRoot "ThunderstorePreview.psm1") -Force

$preview = @{
    ReadmePath = "readmes\Y4NGZAtmosphere.md"
    OutputPath = "preview-thunderstore-y4ngzatmosphere.html"
    PackageName = "Y4NGZAtmosphere"
    PackageDescription = "Dynamic atmospheric audio for Lethal Company: ambient machine beds inside the facility, one-shot stings, and escalation music that reacts to what is hunting you."
    IconPath = "icon.png"
    RepositorySlug = "y4ngz313/Y4NGZCompany"
    Open = -not $NoOpen
}

New-ThunderstorePreview @preview | Out-Null
