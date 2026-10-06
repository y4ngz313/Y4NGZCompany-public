# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: a candidate changelog
# section that names a different version than the package. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"

$PackageDefinitions = [ordered]@{
    "Y4NGZUI" = @{
        Version     = "1.2.0"
        Project     = "src\Y4NGZUI\Y4NGZUI.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
