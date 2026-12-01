# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: a Core candidate and a
# consumer that pins it in the same release train. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"
$ContractedCoreDependency = "$PackageNamespace-Y4NGZCore-1.1.0"

$PackageDefinitions = [ordered]@{
    "Contracted" = @{
        Version     = "1.0.1"
        Project     = "src\Y4NGZCompany\Y4NGZCompany.csproj"
        Dependencies = @(
            "BepInEx-BepInExPack-5.4.2305",
            $ContractedCoreDependency
        )
    }

    "Y4NGZCore" = @{
        Version     = "1.1.0"
        Project     = "src\Y4NGZCore\Y4NGZCore.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
