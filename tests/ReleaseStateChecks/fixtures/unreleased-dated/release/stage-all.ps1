# Synthetic release/stage-all.ps1 for tests/ReleaseStateChecks: local == live but the
# changelog has a `## Unreleased - <date>` section on top. Read through the AST only.
[CmdletBinding()]
param([string]$Version)

$ErrorActionPreference = "Stop"
throw "Fixture stager executed: check-release-state.ps1 must read it through the AST only."

$PackageNamespace = "Y4NGZ313"

$PackageDefinitions = [ordered]@{
    "MonitorTakeover" = @{
        Version     = "1.0.1"
        Project     = "src\Y4NGZMonitorTakeover\Y4NGZMonitorTakeover.csproj"
        Dependencies = @("BepInEx-BepInExPack-5.4.2305")
    }
}
