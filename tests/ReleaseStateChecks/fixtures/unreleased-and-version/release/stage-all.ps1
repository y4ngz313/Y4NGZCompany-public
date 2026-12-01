# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: local is above live and
# the changelog has both `## Unreleased` and `## <local>`. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"

$PackageDefinitions = [ordered]@{
    "BloodVFX" = @{
        Version     = "1.1.0"
        Project     = "src\Y4NGZBloodFX\Y4NGZBloodFX.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
