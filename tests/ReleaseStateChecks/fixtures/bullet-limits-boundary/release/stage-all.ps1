# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: the candidate section
# above live sits exactly on the limits (25 top-level bullets, one of 300 characters, one
# of 200) and the published section below it breaks both. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"

$PackageDefinitions = [ordered]@{
    "Y4NGZFixturePackage" = @{
        Version     = "1.0.1"
        Project     = "src\Y4NGZFixturePackage\Y4NGZFixturePackage.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
