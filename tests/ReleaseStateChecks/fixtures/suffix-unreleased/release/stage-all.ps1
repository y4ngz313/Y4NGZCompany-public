# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: local is above live and
# the top heading is `## <local> - Unreleased`. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"

$PackageDefinitions = [ordered]@{
    "LethalCCTV" = @{
        Version     = "1.3.0"
        Project     = "src\LethalCCTV\LethalCCTV.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
