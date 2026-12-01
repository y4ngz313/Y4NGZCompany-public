# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks. check-release-state.ps1
# reads the package table through the PowerShell AST; the throw below proves nothing else
# in this file runs.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"
$RepoRoot = Split-Path $PSScriptRoot -Parent

$CoreDependency = "$PackageNamespace-Y4NGZCore-1.1.0"
$InteractionsDependency = "$PackageNamespace-Y4NGZInteractions-1.0.3"

$PackageDefinitions = [ordered]@{
    "Contracted" = @{
        Version     = "1.0.1"
        ProjectDir  = "src\Y4NGZCompany"
        Project     = "src\Y4NGZCompany\Y4NGZCompany.csproj"
        Dependencies = @(
            "BepInEx-BepInExPack-5.4.2305",
            $InteractionsDependency,
            $CoreDependency
        )
    }

    "Y4NGZShipSystems" = @{
        PackageName = "ShipSystems"
        Version     = "1.0.0"
        ProjectDir  = "src\Y4NGZShipSystems"
        Project     = "src\Y4NGZShipSystems\Y4NGZShipSystems.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }

    "Y4NGZCore" = @{
        Version     = "1.1.0"
        ProjectDir  = "src\Y4NGZCore"
        Project     = "src\Y4NGZCore\Y4NGZCore.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}

$ShipSystemsManifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot "manifests\Y4NGZShipSystems.json") -Raw | ConvertFrom-Json
$PackageDefinitions["Y4NGZShipSystems"].Version = [string]$ShipSystemsManifest.version_number
$PackageDefinitions["Y4NGZShipSystems"].Dependencies = @($ShipSystemsManifest.dependencies)
