// ReleasePackagingRegression: the release stager's package definitions, versions and payload ownership.
//
// Source checks run without a Release build. With
// Y4NGZ_SHIP_SYSTEMS_STAGE pointing at a staged package root, also verify its
// actual runtime bundle inventory. The stage may be an isolated Debug dry run;
// this does not establish Release weaving or deployment.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static TestRun;

namespace ReleasePackagingRegression
{
    internal static class Program
    {
        private static string _repoRoot = string.Empty;
        private const string ShipSystemsRuntimeBundleList = "src/Y4NGZShipSystems/assets/runtime-bundles.txt";

        private static int Main()
        {
            _repoRoot = RepoRoot.Find();

            StagePackageSelectionContract();
            StagedBuildPathScanContract();
            StageDefinitionContract();
            VersionContract();
            PayloadOwnershipContract();
            UiThemeBundlePayloadContract();
            UiVisorBundlePayloadContract();
            OutlineBundlePayloadContract();
            StrangerSawFxBundlePayloadContract();
            MonitorTakeoverRequiresCore1014Behaviour();
            ShipSystemsRequiresCoreBindingLabel();
            ShipSystemsRequiresInputUtils();
            CctvRequiresCoreBindingLabel();
            UiRequiresCoreRolePalette();
            ContractedRequiresCoreBindingLabel();
            ReadmeAndIconContract();
            RegressionSourceLinksResolveToOwners();
            StagedRuntimeBundlePayloadContract();

            return Exit("ReleasePackagingRegression");
        }

        private static void StagePackageSelectionContract()
        {
            string stagePath = Path.Combine(_repoRoot, "release", "stage-all.ps1");
            // Get-Command reads parameter metadata without executing the stager.
            int exitCode = RunPowerShell(
                "$ErrorActionPreference = 'Stop'; (Get-Command '" + stagePath.Replace("'", "''") +
                "').Parameters['Package'].Attributes.ValidValues", out string output, out string errors);
            Assert(exitCode == 0, "stage-all package metadata must load: " + errors);
            string[] packages = output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Assert(new HashSet<string>(packages, StringComparer.Ordinal).SetEquals(new[]
            {
                "Contracted", "Y4NGZShipSystems", "MonitorTakeover",
                "LethalCCTV", "Y4NGZCore", "Y4NGZUI", "BloodVFX"
            }), "stage-all must accept exactly the seven local packages (found: " + string.Join(", ", packages) + ")");
        }

        // The stager's build-machine path scan rejects a DLL that records a user-profile path and accepts a /_/ mapped one.
        private static void StagedBuildPathScanContract()
        {
            string stagePath = Path.Combine(_repoRoot, "release", "stage-all.ps1");
            string fixtures = Path.Combine(AppContext.BaseDirectory, "build-path-fixtures");
            Directory.CreateDirectory(fixtures);
            string local = Path.Combine(fixtures, "Local.dll");
            string mapped = Path.Combine(fixtures, "Mapped.dll");
            string builderHome = string.Join("\\", "C:", "Users", "builder");
            File.WriteAllBytes(local, Encoding.UTF8.GetBytes("MZ\0" + builderHome + "\\src\\Local\\obj\\Release\\Local.pdb\0"));
            File.WriteAllBytes(mapped, Encoding.UTF8.GetBytes("MZ\0/_/src/Mapped/obj/Release/Mapped.pdb\0"));

            string Script(string fixture) =>
                "$ErrorActionPreference = 'Stop'; " +
                "$ast = [System.Management.Automation.Language.Parser]::ParseFile('" + stagePath.Replace("'", "''") + "', [ref]$null, [ref]$null); " +
                "$fn = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Assert-NoBuildMachinePath' }, $true); " +
                ". ([scriptblock]::Create($fn.Extent.Text)); " +
                "Assert-NoBuildMachinePath -Bytes ([IO.File]::ReadAllBytes('" + fixture.Replace("'", "''") + "')) -Label '" +
                Path.GetFileName(fixture).Replace("'", "''") + "' -RepoRoot '" + _repoRoot.Replace("'", "''") + "'";

            int localExit = RunPowerShell(Script(local), out _, out string localErrors);
            Assert(localExit != 0, "a staged DLL holding a build-machine path must be refused");
            Assert(localErrors.Contains("Local.dll") && localErrors.Contains(builderHome),
                "the refusal must name the file and the path: " + localErrors);

            int mappedExit = RunPowerShell(Script(mapped), out _, out string mappedErrors);
            Assert(mappedExit == 0, "a staged DLL with a /_/ mapped path must pass: " + mappedErrors);
        }

        private static int RunPowerShell(string command, out string output, out string errors)
        {
            var startInfo = new ProcessStartInfo("powershell")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add(command);
            using var process = Process.Start(startInfo);
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            output = outputTask.GetAwaiter().GetResult();
            errors = errorTask.GetAwaiter().GetResult();
            return process.ExitCode;
        }

        private static void StageDefinitionContract()
        {
            string stage = Read("release", "stage-all.ps1");
            AssertContains(stage, "$selectedVersions", "stage-all must report effective per-package versions");
            AssertContains(stage, "Assert-ThunderstoreIcon", "stage-all must validate icon signatures and dimensions");
            AssertContains(stage, "Assert-PublicReadmeMedia", "stage-all must reject private README media");
            AssertContains(stage, "$allowedRootFiles", "stage-all must create a root-file allowlist");
            AssertContains(stage, "$allowedPluginPrefixes", "stage-all must create a routed-directory allowlist");
            AssertContains(stage, "Package allowlist rejected unexpected files",
                "stage-all must reject files outside the definition allowlist");
            AssertContains(stage, "Exactly one DLL, at the root", "stage-all must reject sibling DLL leakage");
            AssertContains(stage, "\"-m:1\"",
                "stage-all must serialize referenced-project deploy stamps in the shared isolated sink");

            string contracted = Definition(stage, "Contracted", "Y4NGZShipSystems");
            string ship = Definition(stage, "Y4NGZShipSystems", "MonitorTakeover");
            string takeover = Definition(stage, "MonitorTakeover", "LethalCCTV");
            string core = Definition(stage, "Y4NGZCore", "Y4NGZUI");
            string ui = Definition(stage, "Y4NGZUI", "BloodVFX");

            AssertContains(contracted, "$ContractedCoreDependency", "Contracted must depend on Y4NGZCore");
            AssertContains(ship, "$ShipSystemsCoreDependency", "Ship Systems must depend on Y4NGZCore");
            AssertContains(takeover, "$CoreDependency", "Monitor Takeover must depend on Y4NGZCore");
            AssertContains(core, "Assembly    = \"Y4NGZCore.dll\"", "Core definition must remain isolated before Y4NGZUI");
            AssertContains(ui, "$UiCoreDependency", "Y4NGZUI must depend on Y4NGZCore");
            // Y4NGZUI is an optional companion of every package. Neither a shared
            // variable nor a literal may put it into any manifest.
            AssertNotContains(stage, "$UiDependency", "stage-all must not define a shared Y4NGZUI dependency");
            AssertNotContains(contracted, "Y4NGZUI-", "Contracted must not hard-depend on Y4NGZUI");
            AssertNotContains(ship, "Y4NGZUI-", "Ship Systems must not hard-depend on Y4NGZUI");
            AssertNotContains(takeover, "Y4NGZUI-", "Monitor Takeover must not hard-depend on Y4NGZUI");
            AssertNotContains(ui, "Contracted-", "Y4NGZUI must not hard-depend on Contracted");
            AssertNotContains(ui, "Y4NGZShipSystems-", "Y4NGZUI must not hard-depend on Ship Systems");
            AssertNotContains(ui, "MonitorTakeover-", "Y4NGZUI must not hard-depend on Monitor Takeover");
            AssertNotContains(contracted, "Y4NGZShipSystems-", "Contracted must not hard-depend on Ship Systems");
            AssertNotContains(contracted, "MonitorTakeover-", "Contracted must not hard-depend on Monitor Takeover");
            AssertNotContains(ship, "Contracted-", "Ship Systems must not hard-depend on Contracted");
            AssertNotContains(ship, "MonitorTakeover-", "Ship Systems must not hard-depend on Monitor Takeover");
            AssertNotContains(takeover, "Contracted-", "Monitor Takeover must not hard-depend on Contracted");
            AssertNotContains(takeover, "Y4NGZShipSystems-", "Monitor Takeover must not hard-depend on Ship Systems");
        }

        // Each package's stager, csproj and plugin versions agree, and a package whose stage block uses the shared
        // $CoreDependency pin (Monitor Takeover today) requires that same Core in its plugin's BepInDependency.
        private static void VersionContract()
        {
            string stage = Read("release", "stage-all.ps1");
            Version sharedCore = ParseVersion(stage, SharedCoreDependencyPattern, "stage-all.ps1 $CoreDependency");
            var packages = new[]
            {
                new { Name = "Contracted", Next = "Y4NGZShipSystems", Project = new[] { "src", "Y4NGZCompany", "Y4NGZCompany.csproj" }, Plugin = new[] { "src", "Y4NGZCompany", "Plugin.cs" } },
                new { Name = "Y4NGZShipSystems", Next = "MonitorTakeover", Project = new[] { "src", "Y4NGZShipSystems", "Y4NGZShipSystems.csproj" }, Plugin = new[] { "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs" } },
                new { Name = "MonitorTakeover", Next = "LethalCCTV", Project = new[] { "src", "Y4NGZMonitorTakeover", "Y4NGZMonitorTakeover.csproj" }, Plugin = new[] { "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "MonitorTakeoverPlugin.cs" } },
                new { Name = "Y4NGZUI", Next = "BloodVFX", Project = new[] { "src", "Y4NGZUI", "Y4NGZUI.csproj" }, Plugin = new[] { "src", "Y4NGZUI", "UiPlugin.cs" } },
            };

            foreach (var package in packages)
            {
                string block = Definition(stage, package.Name, package.Next);
                string project = Read(package.Project);
                string plugin = Read(package.Plugin);
                string stageVersion = Capture(block, @"Version\s*=\s*""(?<value>\d+\.\d+\.\d+)""");
                string projectVersion = Capture(project, @"<Version>(?<value>[^<]+)</Version>");
                string pluginVersion = Capture(plugin, @"public const string Version\s*=\s*""(?<value>[^""]+)"";");
                Assert(stageVersion == projectVersion && projectVersion == pluginVersion,
                    $"{package.Name} stager/csproj/plugin versions must match (stage={stageVersion}, project={projectVersion}, plugin={pluginVersion})");

                if (!block.Contains("$CoreDependency"))
                    continue;
                Version pluginCore = ParseVersion(plugin, CoreBepInDependencyPattern,
                    $"{package.Name} plugin BepInDependency on com.y4ngz.core");
                if (sharedCore != null && pluginCore != null)
                    Assert(pluginCore == sharedCore,
                        $"{package.Name} plugin requires Core {pluginCore} but its stage-all.ps1 pin $CoreDependency is {sharedCore}");
            }
        }

        private static void PayloadOwnershipContract()
        {
            string stage = Read("release", "stage-all.ps1");
            string contracted = Definition(stage, "Contracted", "Y4NGZShipSystems");
            string ship = Definition(stage, "Y4NGZShipSystems", "MonitorTakeover");
            string takeover = Definition(stage, "MonitorTakeover", "LethalCCTV");

            AssertContains(contracted, "Directories = @(\"ContractAudio\")",
                "Contracted must stage its one loose payload tree, ContractAudio; the report arrows are embedded in the DLL");
            foreach (string moved in new[] { "y4ngz-fuel-chute.bundle", "y4ngz-fuel-items.bundle", "monitortakeover.lethalbundle", "Assets", "Joystick" })
                AssertNotContains(contracted, moved, $"Contracted package definition must not own moved payload {moved}");

            AssertContains(ship, "y4ngz-fuel-chute.bundle", "Ship Systems must own the root fuel chute bundle");
            AssertContains(ship, ShipSystemsRuntimeBundleList.Replace('/', '\\'),
                "Ship Systems staging must use its tracked runtime bundle list");
            AssertContains(ship, "Directories = @(\"Audio\", \"Assets\")", "Ship Systems must own Audio and Assets trees");
            AssertContains(takeover, "monitortakeover.lethalbundle", "Monitor Takeover must own its bundle");
            AssertContains(takeover, "Directories = @(\"Audio\")", "Monitor Takeover must own its UI audio tree");

            string contractedProject = Read("src", "Y4NGZCompany", "Y4NGZCompany.csproj");
            AssertNotContains(contractedProject, "<Content Include=\"..\\..\\..\\Assets\\Joystick",
                "Contracted must not consume the absent machine-local Joystick tree");
            AssertContains(contractedProject, "$(DeployTarget)\\Audio\\**\\*.*;$(DeployTarget)\\Assets\\Joystick\\**\\*.*",
                "Contracted Release deploy must retire obsolete Audio and Joystick trees");
            foreach (string moved in new[] { "y4ngz-fuel-chute.bundle", "y4ngz-oil-refinery.bundle", "y4ngz-fuel-items.bundle", "monitortakeover.lethalbundle" })
                AssertContains(contractedProject, moved, $"Contracted output wildcard must exclude/retire {moved}");
            AssertNotContains(contractedProject, "<CompanyOutputAudio", "Contracted must not deploy Ship Systems audio");
            AssertNotContains(contractedProject, "<CompanyNestedAssets", "Contracted must not broadly deploy moved nested assets");

            string shipProject = Read("src", "Y4NGZShipSystems", "Y4NGZShipSystems.csproj");
            AssertNotContains(shipProject, "assets\\battery\\**\\*.*", "Ship Systems must not package the whole battery authoring tree");
            AssertContains(shipProject, "assets\\runtime-bundles.txt",
                "Ship Systems build must use its tracked runtime bundle list");
            foreach (string relative in ShipSystemsRuntimeBundles())
            {
                string fileName = Path.GetFileName(relative);
                AssertNotContains(ship, fileName, $"Ship Systems staging must get {fileName} from the runtime bundle list");
                AssertNotContains(shipProject, fileName, $"Ship Systems build must get {fileName} from the runtime bundle list");
            }
            AssertNotContains(shipProject, "$(OutputPath)*.bundle",
                "Ship Systems deploy must not copy unlisted root bundles with a wildcard");

            string takeoverProject = Read("src", "Y4NGZMonitorTakeover", "Y4NGZMonitorTakeover.csproj");
            AssertNotContains(takeoverProject, "$(OutputPath)*.bundle", "Monitor Takeover deploy must name its bundle explicitly");
            AssertNotContains(takeoverProject, "$(OutputPath)Audio\\**", "Monitor Takeover deploy must name its UI clip explicitly");
        }

        // The theme bundle and its font licences are Y4NGZUI's own payload.
        private static void UiThemeBundlePayloadContract()
        {
            const string bundleName = "y4ngz-ui-themes.bundle";
            const string licenceName = "Y4NGZUI-FONT-LICENSES.txt";
            string stage = Read("release", "stage-all.ps1");
            string ui = Definition(stage, "Y4NGZUI", "BloodVFX");

            AssertContains(ui, "\"" + bundleName + "\"", "Y4NGZUI must stage the theme bundle as a root file");
            AssertContains(ui, "\"" + licenceName + "\"", "Y4NGZUI must stage the font licence file as a root file");

            // Derive the package keys from the table so a new package cannot slip past the check.
            foreach (KeyValuePair<string, string> package in PackageDefinitionBlocks(stage))
            {
                if (package.Key == "Y4NGZUI") continue;
                AssertNotContains(package.Value, bundleName, $"{package.Key} must not list the Y4NGZUI theme bundle");
                AssertNotContains(package.Value, licenceName, $"{package.Key} must not list the Y4NGZUI font licences");
            }

            string project = Read("src", "Y4NGZUI", "Y4NGZUI.csproj");
            AssertContains(project, "Link=\"" + bundleName + "\"",
                "Y4NGZUI build must copy the theme bundle flat into the output");
            AssertNotContains(project, "<Content Include=\"" + licenceName + "\"",
                "the font licence file is generated at build time, not a checked-in Content item");
            int generateStart = project.IndexOf("<Target Name=\"WriteUiFontLicenses\"", StringComparison.Ordinal);
            int generateEnd = generateStart < 0 ? -1 : project.IndexOf("</Target>", generateStart, StringComparison.Ordinal);
            Assert(generateEnd > generateStart, "Y4NGZUI csproj must define the WriteUiFontLicenses target");
            string generate = generateEnd > generateStart ? project.Substring(generateStart, generateEnd - generateStart) : string.Empty;
            AssertContains(generate, "release\\write-ui-font-licenses.ps1",
                "the WriteUiFontLicenses target must run the licence generator script");
            AssertContains(generate, "-Destination &quot;$(OutputPath)" + licenceName,
                "the WriteUiFontLicenses target must write the licence file into the output folder");
            AssertContains(generate, "AfterTargets=\"CopyFilesToOutputDirectory\"",
                "the licence file must be generated after the output copy");
            int deployStart = project.IndexOf("<Target Name=\"DeployY4NGZUI\"", StringComparison.Ordinal);
            int deployEnd = deployStart < 0 ? -1 : project.IndexOf("</Target>", deployStart, StringComparison.Ordinal);
            Assert(deployEnd > deployStart, "Y4NGZUI csproj must define the DeployY4NGZUI target");
            string deploy = deployEnd > deployStart ? project.Substring(deployStart, deployEnd - deployStart) : string.Empty;
            AssertContains(deploy, "$(OutputPath)" + bundleName, "Y4NGZUI Release deploy must copy the theme bundle");
            AssertContains(deploy, "$(OutputPath)" + licenceName, "Y4NGZUI Release deploy must copy the font licences");
            AssertContains(deploy, "<Copy ", "Y4NGZUI Release deploy must copy the theme files to the deploy target");

            string loaderPath = Path.Combine(_repoRoot, "src", "Y4NGZUI", "Theme", "UiThemeBundle.cs");
            Assert(File.Exists(loaderPath), "src/Y4NGZUI/Theme/UiThemeBundle.cs must exist");
            if (File.Exists(loaderPath))
                AssertContains(File.ReadAllText(loaderPath), "\"" + bundleName + "\"",
                    "the loader and the stager must agree on the theme bundle file name");

            // Every font file must sit under a top-level family folder that tracks OFL.txt directly:
            // the generator reads only <ui-themes>/<family>/OFL.txt.
            string themeSources = Path.Combine(_repoRoot, "runtime-assets", "source", "ui-themes");
            if (Directory.Exists(themeSources))
            {
                foreach (string font in Directory.EnumerateFiles(themeSources, "*", SearchOption.AllDirectories)
                    .Where(file => file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                        || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)))
                {
                    string relativeFont = Path.GetRelativePath(themeSources, font).Replace('\\', '/');
                    int slash = relativeFont.IndexOf('/');
                    if (slash < 0)
                    {
                        Assert(false, $"font file runtime-assets/source/ui-themes/{relativeFont} must sit in a family folder with an OFL.txt");
                        continue;
                    }
                    string family = relativeFont.Substring(0, slash);
                    Assert(File.Exists(Path.Combine(themeSources, family, "OFL.txt")),
                        $"font family folder runtime-assets/source/ui-themes/{family} must have OFL.txt directly in it (font {relativeFont})");
                }
            }

            WriteUiFontLicensesScriptContract();
        }

        // The visor overlay texture bundle is Y4NGZUI's own payload, staged beside the DLL
        // like the theme bundle; no other package may list it.
        private static void UiVisorBundlePayloadContract()
        {
            const string bundleName = "y4ngz-ui-visor.bundle";
            string stage = Read("release", "stage-all.ps1");
            string ui = Definition(stage, "Y4NGZUI", "BloodVFX");

            AssertContains(ui, "\"" + bundleName + "\"", "Y4NGZUI must stage the visor bundle as a root file");
            foreach (KeyValuePair<string, string> package in PackageDefinitionBlocks(stage))
            {
                if (package.Key == "Y4NGZUI") continue;
                AssertNotContains(package.Value, bundleName, $"{package.Key} must not list the Y4NGZUI visor bundle");
            }

            string project = Read("src", "Y4NGZUI", "Y4NGZUI.csproj");
            AssertContains(project, "Link=\"" + bundleName + "\"",
                "Y4NGZUI build must copy the visor bundle flat into the output");
            int deployStart = project.IndexOf("<Target Name=\"DeployY4NGZUI\"", StringComparison.Ordinal);
            int deployEnd = deployStart < 0 ? -1 : project.IndexOf("</Target>", deployStart, StringComparison.Ordinal);
            Assert(deployEnd > deployStart, "Y4NGZUI csproj must define the DeployY4NGZUI target");
            string deploy = deployEnd > deployStart ? project.Substring(deployStart, deployEnd - deployStart) : string.Empty;
            AssertContains(deploy, "$(OutputPath)" + bundleName, "Y4NGZUI Release deploy must copy the visor bundle");
        }

        // The outline shaders' bundle is Y4NGZCore's payload. Core's OutlineRuntimeAssets
        // loads it from beside Y4NGZCore.dll; LethalCCTV, Ship Systems and Contracted draw through Core's copy.
        // The halo bundle ships under its own names, never the pre-halo outline bundle's, and Contracted's old
        // copy name is retired from deployed profiles.
        private static void OutlineBundlePayloadContract()
        {
            const string bundleName = "y4ngz-outlinehalo.bundle";
            const string sourceName = "y4ngz-outlinehalo.lethalbundle";
            const string retiredBundleName = "contracted-outlinehalo.bundle";
            const string rule = "#1560 U3: the outline halo bundle ships only with Y4NGZCore";
            string stage = Read("release", "stage-all.ps1");
            string core = Definition(stage, "Y4NGZCore", "Y4NGZUI");
            string coreRootFiles = Capture(core, @"RootFiles\s*=\s*@\((?<value>[\s\S]*?)\)");
            AssertContains(coreRootFiles, "\"" + bundleName + "\"", $"{rule}: Y4NGZCore must stage {bundleName} as a root file");
            Assert(File.Exists(Path.Combine(_repoRoot, "runtime-assets", sourceName)),
                $"{rule}: the tracked source runtime-assets/{sourceName} must exist");

            // Derive the package keys from the table so a new package cannot slip past the check.
            foreach (KeyValuePair<string, string> package in PackageDefinitionBlocks(stage))
            {
                // A .lethalbundle copy anywhere would be auto-loaded by LethalLevelLoader and double-load the bundle.
                AssertNotContains(package.Value, sourceName, $"{rule}: {package.Key} must not stage the {sourceName} source name");
                // No package stages a pre-halo outline bundle (y4ngz-outlineeffect.bundle, contracted-outlineeffect.bundle).
                AssertNotContains(package.Value, "outlineeffect", $"{rule}: {package.Key} must not stage a pre-halo outline bundle");
                AssertNotContains(package.Value, retiredBundleName, $"{rule}: {package.Key} must not list the retired {retiredBundleName}");
                if (package.Key == "Y4NGZCore") continue;
                AssertNotContains(package.Value, bundleName, $"{rule}: {package.Key} must not list {bundleName}");
            }

            // Contracted ships no copy: its build neither copies the bundle nor keeps the name, and it retires
            // the old name from deployed profiles.
            string contractedProject = Read("src", "Y4NGZCompany", "Y4NGZCompany.csproj");
            AssertNotContains(contractedProject, "Link=\"" + retiredBundleName + "\"",
                $"{rule}: the Contracted build must not copy {retiredBundleName}");
            Assert(Regex.IsMatch(contractedProject,
                    @"<SplitOutModuleAssets\s+Include=""[^""]*\$\(DeployTarget\)\\" + Regex.Escape(retiredBundleName)),
                $"{rule}: the Contracted Release deploy must retire a stale {retiredBundleName} from the profile");
            Assert(Regex.IsMatch(contractedProject,
                    @"Exclude=""[^""]*\$\(OutputPath\)" + Regex.Escape(retiredBundleName)),
                $"{rule}: the Contracted output wildcard must exclude a stale bin copy of {retiredBundleName}");

            string coreProject = Read("src", "Y4NGZCore", "Y4NGZCore.csproj");
            AssertContains(coreProject, "Link=\"" + bundleName + "\"",
                $"{rule}: the Y4NGZCore build must copy {bundleName} flat into its output");
            AssertContains(coreProject.Replace('/', '\\'), "runtime-assets\\" + sourceName,
                $"{rule}: the Y4NGZCore build must take the bundle from the tracked runtime-assets/{sourceName}");
            int deployStart = coreProject.IndexOf("<Target Name=\"DeployY4NGZCore\"", StringComparison.Ordinal);
            int deployEnd = deployStart < 0 ? -1 : coreProject.IndexOf("</Target>", deployStart, StringComparison.Ordinal);
            Assert(deployEnd > deployStart, $"{rule}: Y4NGZCore csproj must define the DeployY4NGZCore target");
            string coreDeploy = deployEnd > deployStart ? coreProject.Substring(deployStart, deployEnd - deployStart) : string.Empty;
            AssertContains(coreDeploy, "$(OutputPath)" + bundleName,
                $"{rule}: the Y4NGZCore Release deploy must copy {bundleName} beside Y4NGZCore.dll");
            AssertContains(coreDeploy, "<Copy ", $"{rule}: the Y4NGZCore Release deploy must copy its payload to the deploy target");

            // LethalCCTV keeps the name only to retire the copy an earlier build left behind.
            string cctvProject = Read("src", "LethalCCTV", "LethalCCTV.csproj");
            AssertNotContains(cctvProject, "Link=\"" + bundleName + "\"", $"{rule}: the LethalCCTV build must not copy {bundleName}");
            AssertNotContains(cctvProject, sourceName, $"{rule}: the LethalCCTV build must not reference the {sourceName} source");
            int cctvDeployStart = cctvProject.IndexOf("<Target Name=\"NetcodePatchAndDeploy\"", StringComparison.Ordinal);
            int cctvDeployEnd = cctvDeployStart < 0 ? -1 : cctvProject.IndexOf("</Target>", cctvDeployStart, StringComparison.Ordinal);
            Assert(cctvDeployEnd > cctvDeployStart, "LethalCCTV csproj must define the NetcodePatchAndDeploy target");
            string cctvDeploy = cctvDeployEnd > cctvDeployStart ? cctvProject.Substring(cctvDeployStart, cctvDeployEnd - cctvDeployStart) : string.Empty;
            AssertContains(cctvDeploy, "$(DeployTarget)\\" + bundleName,
                $"{rule}: the LethalCCTV Release deploy must retire a stale {bundleName} from its plugin folder");
            AssertContains(cctvDeploy, "$(OutputPath)" + bundleName,
                $"{rule}: the LethalCCTV output wildcard must exclude a stale bin copy of {bundleName}");

            string loaderPath = Path.Combine(_repoRoot, "src", "Y4NGZCore", "ShipSystems", "Rendering", "Outlines", "OutlineRuntimeAssets.cs");
            Assert(File.Exists(loaderPath), $"{rule}: src/Y4NGZCore/ShipSystems/Rendering/Outlines/OutlineRuntimeAssets.cs must exist");
            if (File.Exists(loaderPath))
            {
                string loaderName = Capture(File.ReadAllText(loaderPath), @"BundleName\s*=\s*""(?<value>[^""]+)""");
                Assert(loaderName == bundleName,
                    $"{rule}: Core's OutlineRuntimeAssets.BundleName ({loaderName}) and the stager ({bundleName}) must agree");
            }
        }

        // The Stranger's saw effects sidecar is Contracted's optional payload: staged flat beside
        // Y4NGZCompany.dll, copied from the tracked source, and pinned by a build-time SHA-256.
        private static void StrangerSawFxBundlePayloadContract()
        {
            const string bundleName = "y4ngz-stranger-saw-fx.bundle";
            const string shaKey = "BundySawFxBundleSha256";
            const string rule = "The Stranger's saw effects bundle ships with Contracted";
            string stage = Read("release", "stage-all.ps1");
            foreach (KeyValuePair<string, string> package in PackageDefinitionBlocks(stage))
            {
                if (package.Key == "Contracted") continue;
                AssertNotContains(package.Value, bundleName, $"{rule}: {package.Key} must not stage {bundleName}");
            }

            string contracted = Definition(stage, "Contracted", "Y4NGZShipSystems");
            string rootFiles = Capture(contracted, @"RootFiles\s*=\s*@\((?<value>[\s\S]*?)\)");
            AssertContains(rootFiles, "\"" + bundleName + "\"", $"{rule}: Contracted must stage {bundleName} as a root file");

            string project = Read("src", "Y4NGZCompany", "Y4NGZCompany.csproj");
            AssertContains(project, "<BundySawFxBundleSourcePath>..\\..\\runtime-assets\\" + bundleName + "</BundySawFxBundleSourcePath>",
                $"{rule}: the Contracted build must take the bundle from the tracked runtime-assets/{bundleName}");
            AssertContains(project, "<Content Include=\"$(BundySawFxBundleSourcePath)\" Link=\"" + bundleName + "\"",
                $"{rule}: the Contracted build must copy {bundleName} flat into its output");
            AssertContains(project, "<AssemblyMetadata Include=\"" + shaKey + "\"",
                $"{rule}: the Contracted build must embed the bundle's SHA-256 as {shaKey}");
        }

        private const string SharedCoreDependencyPattern = @"\$CoreDependency\s*=\s*""[^""]*-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""";
        private const string CoreBepInDependencyPattern = @"\[BepInDependency\(""com\.y4ngz\.core"",\s*""(?<value>\d+\.\d+\.\d+)""\)\]";

        // Monitor Takeover relies on Core writing its tick-registry warnings to its own log (first in Core 1.0.14); it
        // ships with the shared $CoreDependency pin checked here, which VersionContract holds its plugin's
        // BepInDependency to.
        private static void MonitorTakeoverRequiresCore1014Behaviour()
        {
            const string rule = "Monitor Takeover requires Core 1.0.14";
            var minimum = new Version(1, 0, 14);

            Version sharedStage = ParseVersion(Read("release", "stage-all.ps1"), SharedCoreDependencyPattern, $"{rule}: stage-all.ps1 $CoreDependency");

            if (sharedStage != null)
                Assert(sharedStage >= minimum, $"{rule}: stage-all.ps1 $CoreDependency, Monitor Takeover's pin, is {sharedStage}, below {minimum}");
        }

        // Ship Systems names the player's bound keys through Core's BindingLabel, first in Core 1.0.16, so its manifest
        // pin and its staging pin must require at least 1.0.16 and agree.
        private static void ShipSystemsRequiresCoreBindingLabel()
        {
            const string rule = "Ship Systems prints bound keys through Core's BindingLabel, first in Core 1.0.16";
            var minimum = new Version(1, 0, 16);

            Version manifest = ParseVersion(Read("release", "manifests", "Y4NGZShipSystems.json"),
                @"""Y4NGZ313-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""", $"{rule}: Y4NGZShipSystems.json Y4NGZCore pin");
            Version stage = ParseVersion(Read("release", "stage-all.ps1"),
                @"\$ShipSystemsCoreDependency\s*=\s*""[^""]*-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""", $"{rule}: stage-all.ps1 $ShipSystemsCoreDependency");

            if (manifest != null)
                Assert(manifest >= minimum, $"{rule}: Y4NGZShipSystems.json pins Core {manifest}, below {minimum}");
            if (stage != null)
                Assert(stage >= minimum, $"{rule}: stage-all.ps1 $ShipSystemsCoreDependency is {stage}, below {minimum}");
            if (manifest != null && stage != null)
                Assert(manifest == stage, $"{rule}: the manifest pins Core {manifest} but stage-all.ps1 pins {stage}");
            AssertContains(Definition(Read("release", "stage-all.ps1"), "Y4NGZShipSystems", "MonitorTakeover"), "$ShipSystemsCoreDependency",
                $"{rule}: the Ship Systems definition must use $ShipSystemsCoreDependency");
        }

        // The turret's gun switch is two InputUtils actions, so Ship Systems hard-depends on InputUtils: the manifest and
        // the staged package list it and the project compiles against it.
        private static void ShipSystemsRequiresInputUtils()
        {
            const string rule = "Ship Systems requires InputUtils 0.7.13 for the turret gun switch";
            const string package = "Rune580-LethalCompany_InputUtils-0.7.13";

            AssertContains(Read("release", "manifests", "Y4NGZShipSystems.json"), "\"" + package + "\"", $"{rule}: Y4NGZShipSystems.json must list {package}");
            AssertContains(Definition(Read("release", "stage-all.ps1"), "Y4NGZShipSystems", "MonitorTakeover"), "\"" + package + "\"",
                $"{rule}: the Ship Systems stage definition must list {package}");
            AssertContains(Read("src", "Y4NGZShipSystems", "Y4NGZShipSystems.csproj"),
                "<PackageReference Include=\"Rune580.Mods.LethalCompany.InputUtils\" Version=\"0.7.13\"",
                $"{rule}: Y4NGZShipSystems.csproj must reference InputUtils 0.7.13");
        }

        // LethalCCTV names the player's bound keys through Core's BindingLabel, first in Core 1.0.16, and keeps its station
        // focus off the round-end card through HudRoundEndCard.Encloses, first in Core 1.0.17, so its staging pin must
        // require at least 1.0.17.
        private static void CctvRequiresCoreBindingLabel()
        {
            const string rule = "LethalCCTV requires Core 1.0.17 for BindingLabel and HudRoundEndCard.Encloses";
            var minimum = new Version(1, 0, 17);

            Version cctvStage = ParseVersion(Read("release", "stage-all.ps1"),
                @"\$CctvCoreDependency\s*=\s*""[^""]*-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""", $"{rule}: stage-all.ps1 $CctvCoreDependency");

            if (cctvStage != null)
                Assert(cctvStage >= minimum, $"{rule}: stage-all.ps1 $CctvCoreDependency is {cctvStage}, below {minimum}");
        }

        // Core 1.0.15 (this release train's candidate; live Core is 1.0.14) adds the round-end wipe stamp members
        // Y4NGZUI follows, so its staging pin and its BepInDependency must require at least 1.0.15, and the two
        // must agree.
        private static void UiRequiresCoreRolePalette()
        {
            const string rule = "#1882: Y4NGZUI requires Core 1.0.15";
            var minimum = new Version(1, 0, 15);

            Version uiStage = ParseVersion(Read("release", "stage-all.ps1"),
                @"\$UiCoreDependency\s*=\s*""[^""]*-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""", $"{rule}: stage-all.ps1 $UiCoreDependency");
            Version uiPlugin = ParseVersion(Read("src", "Y4NGZUI", "UiPlugin.cs"),
                @"\[BepInDependency\(""com\.y4ngz\.core"",\s*""(?<value>\d+\.\d+\.\d+)""\)\]", $"{rule}: UiPlugin.cs BepInDependency on com.y4ngz.core");

            if (uiStage != null)
                Assert(uiStage >= minimum, $"{rule}: stage-all.ps1 $UiCoreDependency is {uiStage}, below {minimum}");
            if (uiPlugin != null)
                Assert(uiPlugin >= minimum, $"{rule}: UiPlugin.cs requires Core {uiPlugin}, below {minimum}");
            if (uiStage != null && uiPlugin != null)
                Assert(uiPlugin == uiStage, $"{rule}: UiPlugin.cs requires Core {uiPlugin} but stage-all.ps1 pins {uiStage}");
        }

        // Contracted names the player's bound keys through Core's BindingLabel, first in Core 1.0.16 (which also carries
        // the round-end wipe stamp and hand-back members Contracted calls), so its staging pin and its BepInDependency
        // must require at least 1.0.16, and the two must agree.
        private static void ContractedRequiresCoreBindingLabel()
        {
            const string rule = "Contracted requires Core 1.0.16 for BindingLabel";
            var minimum = new Version(1, 0, 16);

            Version contractedStage = ParseVersion(Read("release", "stage-all.ps1"),
                @"\$ContractedCoreDependency\s*=\s*""[^""]*-Y4NGZCore-(?<value>\d+\.\d+\.\d+)""", $"{rule}: stage-all.ps1 $ContractedCoreDependency");
            Version contractedPlugin = ParseVersion(Read("src", "Y4NGZCompany", "Plugin.cs"),
                @"\[BepInDependency\(""com\.y4ngz\.core"",\s*""(?<value>\d+\.\d+\.\d+)""\)\]", $"{rule}: Plugin.cs BepInDependency on com.y4ngz.core");

            if (contractedStage != null)
                Assert(contractedStage >= minimum, $"{rule}: stage-all.ps1 $ContractedCoreDependency is {contractedStage}, below {minimum}");
            if (contractedPlugin != null)
                Assert(contractedPlugin >= minimum, $"{rule}: Plugin.cs requires Core {contractedPlugin}, below {minimum}");
            if (contractedStage != null && contractedPlugin != null)
                Assert(contractedPlugin == contractedStage, $"{rule}: Plugin.cs requires Core {contractedPlugin} but stage-all.ps1 pins {contractedStage}");
        }

        private static Version ParseVersion(string text, string pattern, string label)
        {
            Match match = Regex.Match(text, pattern);
            Assert(match.Success, $"{label} was not found");
            return match.Success ? Version.Parse(match.Groups["value"].Value) : null;
        }

        // Runs release/write-ui-font-licenses.ps1 against throw-away family folders.
        private static void WriteUiFontLicensesScriptContract()
        {
            string script = Path.Combine(_repoRoot, "release", "write-ui-font-licenses.ps1");
            Assert(File.Exists(script), "release/write-ui-font-licenses.ps1 must exist");
            if (!File.Exists(script)) return;

            string root = Path.Combine(Path.GetTempPath(), "ui-font-licenses-" + Guid.NewGuid().ToString("N"));
            try
            {
                string sources = Path.Combine(root, "sources");
                // Created out of order: the script must sort families ordinally by folder name.
                foreach (string family in new[] { "zeta-mono", "alpha-mono" })
                {
                    Directory.CreateDirectory(Path.Combine(sources, family));
                    File.WriteAllText(Path.Combine(sources, family, "OFL.txt"), $"Licence text of {family}.\nSecond line.\n");
                }
                // A family folder with no OFL.txt contributes nothing.
                Directory.CreateDirectory(Path.Combine(sources, "no-licence"));

                string output = Path.Combine(root, "out", "Y4NGZUI-FONT-LICENSES.txt");
                int exitCode = RunLicenceScript(script, sources, output, out string log);
                Assert(exitCode == 0, "the licence script must succeed with two families: " + log);
                Assert(File.Exists(output), "the licence script must write the destination file");
                if (File.Exists(output))
                {
                    string text = File.ReadAllText(output);
                    int alpha = text.IndexOf("Family: alpha-mono", StringComparison.Ordinal);
                    int zeta = text.IndexOf("Family: zeta-mono", StringComparison.Ordinal);
                    Assert(alpha >= 0 && zeta > alpha, "the licence file must list both Family headers, sorted by folder name");
                    AssertContains(text, "Licence text of alpha-mono.\nSecond line.\n", "the licence file must carry the first family text verbatim");
                    AssertContains(text, "Licence text of zeta-mono.\nSecond line.\n", "the licence file must carry the second family text verbatim");
                    Assert(text.IndexOf("Licence text of alpha-mono.", StringComparison.Ordinal) > alpha
                        && text.IndexOf("Licence text of zeta-mono.", StringComparison.Ordinal) > zeta,
                        "each licence text must follow its own Family header");
                    AssertNotContains(text, "no-licence", "a family folder without OFL.txt must not appear in the licence file");
                }

                // An empty root removes a stale destination and writes nothing.
                string emptySources = Path.Combine(root, "empty");
                Directory.CreateDirectory(emptySources);
                exitCode = RunLicenceScript(script, emptySources, output, out log);
                Assert(exitCode == 0, "the licence script must exit 0 with no OFL files: " + log);
                Assert(!File.Exists(output), "the licence script must not leave a licence file when no OFL.txt exists");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        private static int RunLicenceScript(string script, string sourceRoot, string destination, out string log)
        {
            var startInfo = new ProcessStartInfo("powershell")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string argument in new[]
            {
                "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
                "-SourceRoot", sourceRoot, "-Destination", destination
            })
                startInfo.ArgumentList.Add(argument);
            using var process = Process.Start(startInfo);
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            log = output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult();
            return process.ExitCode;
        }

        // Package definition blocks of $PackageDefinitions, keyed by package name.
        private static Dictionary<string, string> PackageDefinitionBlocks(string stage)
        {
            var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
            int tableStart = stage.IndexOf("$PackageDefinitions = [ordered]@{", StringComparison.Ordinal);
            int tableEnd = tableStart < 0 ? -1 : stage.IndexOf("\n}", tableStart, StringComparison.Ordinal);
            Assert(tableEnd > tableStart, "stage-all must define the $PackageDefinitions table");
            if (tableEnd <= tableStart) return blocks;
            string table = stage.Substring(tableStart, tableEnd - tableStart);
            MatchCollection starts = Regex.Matches(table, @"(?m)^    ""(?<name>[A-Za-z0-9_]+)"" = @\{");
            for (int i = 0; i < starts.Count; i++)
            {
                int end = i + 1 < starts.Count ? starts[i + 1].Index : table.Length;
                blocks[starts[i].Groups["name"].Value] = table.Substring(starts[i].Index, end - starts[i].Index);
            }
            Assert(blocks.Count >= 2, "stage-all must define more than one package");
            return blocks;
        }

        private static void StagedRuntimeBundlePayloadContract()
        {
            string stage = Environment.GetEnvironmentVariable("Y4NGZ_SHIP_SYSTEMS_STAGE");
            if (string.IsNullOrEmpty(stage))
            {
                Console.WriteLine("SKIP: staged runtime bundle inventory (set Y4NGZ_SHIP_SYSTEMS_STAGE to a staged package root).");
                return;
            }

            string definition = Definition(Read("release", "stage-all.ps1"), "Y4NGZShipSystems", "MonitorTakeover");
            string assemblyName = Capture(definition, @"Assembly\s*=\s*""(?<value>[^""]+)""");
            string bundleList = Capture(definition, @"RuntimeBundleList\s*=\s*""(?<value>[^""]+)""").Replace('\\', '/');
            string assetsRoot = Path.Combine(stage, "plugins", "Assets");
            var listedBundles = new HashSet<string>(ShipSystemsRuntimeBundles(bundleList), StringComparer.OrdinalIgnoreCase);
            foreach (string relative in listedBundles)
                Assert(File.Exists(Path.Combine(assetsRoot, relative)),
                    $"Ship Systems staged payload is missing listed bundle plugins/Assets/{relative}");

            var shippedBundleNames = new HashSet<string>(listedBundles.Select(Path.GetFileName), StringComparer.Ordinal);
            string rootFiles = Capture(definition, @"RootFiles\s*=\s*@\((?<value>[\s\S]*?)\)");
            foreach (Match rootFile in Regex.Matches(rootFiles, @"""(?<value>[^""]+)"""))
                shippedBundleNames.Add(rootFile.Groups["value"].Value);

            // A list omission must fail even when a clean build also omits that bundle.
            // Scan both alignments because CLI user strings need not begin at an even byte.
            byte[] assemblyBytes = File.ReadAllBytes(Path.Combine(stage, assemblyName));
            for (int offset = 0; offset < 2; offset++)
            {
                string strings = Encoding.Unicode.GetString(assemblyBytes, offset, assemblyBytes.Length - offset);
                foreach (Match bundle in Regex.Matches(strings, @"(?<![A-Za-z0-9_\-.])[a-z0-9][a-z0-9_\-]*\.[a-z]*bundle"))
                    Assert(shippedBundleNames.Contains(bundle.Value),
                        $"{assemblyName} loads {bundle.Value} but neither RootFiles nor {bundleList} ships it");
            }

            if (!Directory.Exists(assetsRoot)) return;
            foreach (string bundle in Directory.EnumerateFiles(assetsRoot, "*.bundle", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(assetsRoot, bundle).Replace('\\', '/');
                Assert(listedBundles.Contains(relative),
                    $"Ship Systems staged payload has unlisted bundle plugins/Assets/{relative}");
            }
        }

        private static IEnumerable<string> ShipSystemsRuntimeBundles(string bundleList = ShipSystemsRuntimeBundleList) =>
            File.ReadLines(Path.Combine(_repoRoot, bundleList))
                .Select(line => line.Trim().Replace('\\', '/'))
                .Where(line => line.Length > 0);

        private static void ReadmeAndIconContract()
        {
            var packages = new[]
            {
                new { Name = "Contracted", Readme = "Contracted.md", Icon = "Contracted.png" },
                new { Name = "Y4NGZShipSystems", Readme = "Y4NGZShipSystems.md", Icon = "Y4NGZShipSystems.png" },
                new { Name = "MonitorTakeover", Readme = "MonitorTakeover.md", Icon = "MonitorTakeover.png" },
                new { Name = "Y4NGZUI", Readme = "Y4NGZUI.md", Icon = "Y4NGZUI.png" },
            };

            foreach (var package in packages)
            {
                string readme = Read("release", "readmes", package.Readme);
                AssertNotContains(readme, "raw.githubusercontent.com/y4ngz313/Y4NGZCompany", $"{package.Name} README must not expose private media URLs");
                Assert(!Regex.IsMatch(readme, @"(?i)\b[A-Z]:\\|file://"), $"{package.Name} README must not contain machine-local paths");
                AssertPng256(Path.Combine(_repoRoot, "release", "icons", package.Icon), package.Name);
            }

            AssertAnimatedPng(
                Path.Combine(_repoRoot, "release", "icons", "Contracted.png"),
                "Contracted",
                expectedFrames: 72,
                expectedPlays: 0,
                expectedDelays: Enumerable.Repeat((2, 25), 72).ToList());

            AssertAnimatedPng(
                Path.Combine(_repoRoot, "release", "icons", "Y4NGZShipSystems.png"),
                "Y4NGZShipSystems",
                expectedFrames: 2,
                expectedPlays: 0,
                expectedDelays: new[] { (9, 10), (1, 4) });
        }

        private static void RegressionSourceLinksResolveToOwners()
        {
            string testsRoot = Path.Combine(_repoRoot, "tests");
            string[] projects = Directory.GetFiles(testsRoot, "*.csproj", SearchOption.AllDirectories);
            int linkedProjects = 0;
            var allLinks = new List<string>();

            foreach (string project in projects)
            {
                string text = File.ReadAllText(project);
                MatchCollection links = Regex.Matches(text, @"<Compile\s+Include=""(?<path>[^""]+)""");
                if (links.Count > 0) linkedProjects++;
                foreach (Match link in links)
                {
                    string include = link.Groups["path"].Value;
                    allLinks.Add(include);
                    if (include.IndexOf('*') >= 0) continue;
                    string projectDirectory = Path.GetDirectoryName(project) ?? testsRoot;
                    if (include.StartsWith("$(UpgradesRepo)", StringComparison.Ordinal))
                    {
                        // The integration suite accepts an explicit sibling checkout in worktrees.
                        string upgrades = Environment.GetEnvironmentVariable("UpgradesRepo");
                        if (string.IsNullOrWhiteSpace(upgrades))
                            upgrades = Path.GetFullPath(Path.Combine(_repoRoot, "..", "..", "Upgrades", "Y4NGZUpgrades"));
                        include = include.Replace("$(UpgradesRepo)", upgrades, StringComparison.Ordinal);
                    }
                    string resolved = Path.GetFullPath(Path.Combine(projectDirectory, include));
                    Assert(File.Exists(resolved), $"regression source link must exist: {Path.GetRelativePath(_repoRoot, project)} -> {include}");
                }
            }

            Assert(linkedProjects >= 16, $"expected at least 16 source-linked regression projects, found {linkedProjects}");
            Assert(!allLinks.Any(path => path.Contains(@"src\Y4NGZCompany\ShipSystems\", StringComparison.OrdinalIgnoreCase)),
                "no regression may link a Ship Systems source through the Contracted tree");
            // The sales math is Core's, not any feature plugin's.
            AssertProjectLink("PerformanceReportRegression", @"src\Y4NGZCore\Runtime\Sales\TerminalSalesMath.cs");
            AssertProjectLink("FuelLootRegression", @"src\Y4NGZShipSystems\ShipSystems\Fuel\FuelScrapSyncInvariant.cs");
            AssertProjectLink("QuotaRewardOrderingRegression", @"src\Y4NGZMonitorTakeover\Core\QuotaRewardLedger.cs");
        }


        private static string Definition(string stage, string name, string next)
        {
            string marker = $"    \"{name}\" = @{{";
            string nextMarker = $"    \"{next}\" = @{{";
            int start = stage.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0)
            {
                Assert(false, $"stage definition must exist for {name}");
                return string.Empty;
            }
            int end = stage.IndexOf(nextMarker, start + marker.Length, StringComparison.Ordinal);
            Assert(end > start, $"stage definition must end before {next}");
            return end > start ? stage.Substring(start, end - start) : string.Empty;
        }

        private static void AssertProjectLink(string projectName, string expectedSuffix)
        {
            string project = Path.Combine(_repoRoot, "tests", projectName, projectName + ".csproj");
            string normalized = File.ReadAllText(project).Replace('/', '\\');
            Assert(normalized.Contains(expectedSuffix, StringComparison.OrdinalIgnoreCase),
                $"{projectName} must link its moved source from {expectedSuffix}");
        }

        private static void AssertPng256(string path, string package)
        {
            byte[] bytes = File.ReadAllBytes(path);
            byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
            Assert(bytes.Length >= 24 && signature.SequenceEqual(bytes.Take(8)), $"{package} icon must be a PNG");
            if (bytes.Length < 24) return;
            int width = ReadBigEndianInt32(bytes, 16);
            int height = ReadBigEndianInt32(bytes, 20);
            Assert(width == 256 && height == 256, $"{package} icon must be 256x256 (found {width}x{height})");
        }

        private static void AssertAnimatedPng(
            string path,
            string package,
            int expectedFrames,
            int expectedPlays,
            IReadOnlyList<(int Numerator, int Denominator)> expectedDelays)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 8)
            {
                Assert(false, $"{package} icon must contain a valid APNG chunk stream");
                return;
            }

            int? actualFrames = null;
            int? actualPlays = null;
            int frameControlChunks = 0;
            var delays = new List<(int Numerator, int Denominator)>();
            int position = 8;

            while (position + 12 <= bytes.Length)
            {
                int chunkLength = ReadBigEndianInt32(bytes, position);
                long nextPosition = position + 12L + chunkLength;
                if (chunkLength < 0 || nextPosition > bytes.LongLength)
                {
                    Assert(false, $"{package} icon contains a truncated PNG chunk");
                    return;
                }

                string chunkType = System.Text.Encoding.ASCII.GetString(bytes, position + 4, 4);
                int dataOffset = position + 8;

                if (chunkType == "acTL")
                {
                    Assert(chunkLength == 8, $"{package} APNG acTL chunk must be 8 bytes");
                    if (chunkLength >= 8)
                    {
                        actualFrames = ReadBigEndianInt32(bytes, dataOffset);
                        actualPlays = ReadBigEndianInt32(bytes, dataOffset + 4);
                    }
                }
                else if (chunkType == "fcTL")
                {
                    Assert(chunkLength == 26, $"{package} APNG fcTL chunk must be 26 bytes");
                    if (chunkLength >= 24)
                    {
                        frameControlChunks++;
                        delays.Add((
                            ReadBigEndianUInt16(bytes, dataOffset + 20),
                            ReadBigEndianUInt16(bytes, dataOffset + 22)));
                    }
                }

                position = (int)nextPosition;
                if (chunkType == "IEND") break;
            }

            Assert(actualFrames.HasValue, $"{package} icon must contain an APNG acTL chunk");
            Assert(actualFrames == expectedFrames, $"{package} APNG must declare {expectedFrames} frames (found {actualFrames?.ToString() ?? "none"})");
            Assert(actualPlays == expectedPlays, $"{package} APNG must declare {expectedPlays} plays for infinite looping (found {actualPlays?.ToString() ?? "none"})");
            Assert(frameControlChunks == expectedFrames, $"{package} APNG must contain {expectedFrames} fcTL chunks (found {frameControlChunks})");
            Assert(delays.Count == expectedFrames, $"{package} APNG must list {expectedFrames} frame delays (found {delays.Count})");
            for (int i = 0; i < Math.Min(delays.Count, expectedDelays.Count); i++)
            {
                Assert(
                    delays[i] == expectedDelays[i],
                    $"{package} APNG frame {i} delay must be {expectedDelays[i].Numerator}/{expectedDelays[i].Denominator} seconds (found {delays[i].Numerator}/{delays[i].Denominator})");
            }
        }

        private static int ReadBigEndianInt32(byte[] bytes, int offset) =>
            (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

        private static int ReadBigEndianUInt16(byte[] bytes, int offset) =>
            (bytes[offset] << 8) | bytes[offset + 1];

        private static string Capture(string text, string pattern)
        {
            Match match = Regex.Match(text, pattern);
            Assert(match.Success, $"pattern must match: {pattern}");
            return match.Success ? match.Groups["value"].Value : string.Empty;
        }

        private static string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(new[] { _repoRoot }.Concat(parts).ToArray()));

        private static void AssertContains(string text, string expected, string message) =>
            Assert(text.Contains(expected, StringComparison.Ordinal), message);

        private static void AssertNotContains(string text, string unexpected, string message) =>
            Assert(!text.Contains(unexpected, StringComparison.OrdinalIgnoreCase), message);
    }
}
