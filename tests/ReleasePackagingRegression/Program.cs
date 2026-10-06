// ReleasePackagingRegression — y4ngz313/Y4NGZCompany#618.
//
// Source-only checks for the independent Contracted, Ship Systems and Monitor
// Takeover packages. The live stager remains the authority for archive contents;
// this executable makes ownership/version/documentation drift fail before a
// Release build needs the two gitignored Contracted bundles.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ReleasePackagingRegression
{
    internal static class Program
    {
        private static int _failures;
        private static string _repoRoot = string.Empty;

        private static int Main()
        {
            _repoRoot = FindRepoRoot();

            StageDefinitionContract();
            VersionContract();
            PayloadOwnershipContract();
            ReadmeAndIconContract();
            RegressionSourceLinksResolveToOwners();
            LivingDocumentationContract();

            if (_failures > 0)
            {
                Console.WriteLine($"FAILED: {_failures} check(s).");
                return 1;
            }

            Console.WriteLine("ReleasePackagingRegression: all checks passed.");
            return 0;
        }

        private static void StageDefinitionContract()
        {
            string stage = Read("release", "stage-all.ps1");
            AssertContains(stage,
                "[ValidateSet(\"Contracted\", \"Y4NGZShipSystems\", \"Y4NGZTerminalUpgrades\", \"MonitorTakeover\", \"LethalCCTV\", \"Y4NGZCore\", \"Y4NGZUI\", \"BloodVFX\", \"Y4NGZAtmosphere\")]",
                "stage-all ValidateSet must expose all nine packages");
            AssertContains(stage, "Optional version override for every selected package",
                "stage-all must document independent default versions");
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
            AssertContains(ship, "$CoreDependency", "Ship Systems must depend on Y4NGZCore");
            AssertContains(takeover, "$CoreDependency", "Monitor Takeover must depend on Y4NGZCore");
            AssertContains(core, "Assembly    = \"Y4NGZCore.dll\"", "Core definition must remain isolated before Y4NGZUI");
            AssertContains(ui, "$CoreDependency", "Y4NGZUI must depend on Y4NGZCore");
            // #731: Y4NGZUI is an optional companion of every package. Neither a shared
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

        private static void VersionContract()
        {
            string stage = Read("release", "stage-all.ps1");
            var packages = new[]
            {
                // Expected is each package's current audited version: 1.0.0 for a first
                // independent candidate, or the bumped version once one has shipped.
                new { Name = "Contracted", Next = "Y4NGZShipSystems", Expected = "1.0.0", Project = new[] { "src", "Y4NGZCompany", "Y4NGZCompany.csproj" }, Plugin = new[] { "src", "Y4NGZCompany", "Plugin.cs" } },
                new { Name = "Y4NGZShipSystems", Next = "MonitorTakeover", Expected = "1.0.1", Project = new[] { "src", "Y4NGZShipSystems", "Y4NGZShipSystems.csproj" }, Plugin = new[] { "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs" } },
                new { Name = "MonitorTakeover", Next = "LethalCCTV", Expected = "1.0.1", Project = new[] { "src", "Y4NGZMonitorTakeover", "Y4NGZMonitorTakeover.csproj" }, Plugin = new[] { "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "MonitorTakeoverPlugin.cs" } },
                new { Name = "Y4NGZUI", Next = "BloodVFX", Expected = "1.0.0", Project = new[] { "src", "Y4NGZUI", "Y4NGZUI.csproj" }, Plugin = new[] { "src", "Y4NGZUI", "UiPlugin.cs" } },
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
                Assert(stageVersion == package.Expected, $"{package.Name} must be at its audited version {package.Expected} (stage={stageVersion})");
            }
        }

        private static void PayloadOwnershipContract()
        {
            string stage = Read("release", "stage-all.ps1");
            string contracted = Definition(stage, "Contracted", "Y4NGZShipSystems");
            string ship = Definition(stage, "Y4NGZShipSystems", "MonitorTakeover");
            string takeover = Definition(stage, "MonitorTakeover", "LethalCCTV");

            AssertContains(contracted, "Directories = @(\"ContractAudio\", \"ContractImages\")",
                "Contracted must stage its remaining loose payload trees");
            foreach (string moved in new[] { "y4ngz-fuel-chute.bundle", "y4ngz-fuel-items.bundle", "y4ngz-oil-refinery.bundle", "monitortakeover.lethalbundle", "Assets", "Joystick" })
                AssertNotContains(contracted, moved, $"Contracted package definition must not own moved payload {moved}");

            foreach (string fuel in new[] { "y4ngz-fuel-chute.bundle", "y4ngz-fuel-items.bundle", "y4ngz-oil-refinery.bundle" })
                AssertContains(ship, fuel, $"Ship Systems must own {fuel}");
            AssertContains(ship, "Directories = @(\"Audio\", \"Assets\")", "Ship Systems must own Audio and Assets trees");
            AssertContains(ship, "Battery_initialShadingGroup_BaseColor.orig.png",
                "Ship Systems stager must explicitly drop the unused original texture");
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
            AssertNotContains(shipProject, "$(OutputPath)*.bundle", "Ship Systems deploy must name its three bundles explicitly");
            AssertContains(shipProject, "cylinder_*.png", "Ship Systems must include the cylinder runtime maps");
            AssertContains(shipProject, "source\\cylinder.obj", "Ship Systems must include the replacement cylinder mesh");
            AssertNotContains(shipProject, "BaseColor.orig.png\" Link=", "Ship Systems must not ship the unused original battery map");

            string takeoverProject = Read("src", "Y4NGZMonitorTakeover", "Y4NGZMonitorTakeover.csproj");
            AssertNotContains(takeoverProject, "$(OutputPath)*.bundle", "Monitor Takeover deploy must name its bundle explicitly");
            AssertNotContains(takeoverProject, "$(OutputPath)Audio\\**", "Monitor Takeover deploy must name its UI clip explicitly");
        }

        private static void ReadmeAndIconContract()
        {
            var packages = new[]
            {
                new { Name = "Contracted", Readme = "Contracted.md", Icon = "Contracted.png", Config = "com.y4ngz.company.cfg", SplitTable = true },
                new { Name = "Y4NGZShipSystems", Readme = "Y4NGZShipSystems.md", Icon = "Y4NGZShipSystems.png", Config = "com.y4ngz.company.shipsystems.cfg", SplitTable = true },
                new { Name = "Y4NGZTerminalUpgrades", Readme = "Y4NGZTerminalUpgrades.md", Icon = "Y4NGZTerminalUpgrades.png", Config = "com.y4ngz.company.terminalupgrades.cfg", SplitTable = true },
                new { Name = "MonitorTakeover", Readme = "MonitorTakeover.md", Icon = "MonitorTakeover.png", Config = "com.y4ngz.company.monitortakeover.cfg", SplitTable = false },
                new { Name = "Y4NGZUI", Readme = "Y4NGZUI.md", Icon = "Y4NGZUI.png", Config = "com.y4ngz.ui.cfg", SplitTable = true },
            };

            foreach (var package in packages)
            {
                string readme = Read("release", "readmes", package.Readme);
                Assert(Regex.IsMatch(readme, @"(?m)^#\s+\S"), $"{package.Name} README must have a top-level heading");
                // #745: Monitor Takeover's readme is a short player-facing description by design and
                // links its public source repository instead of a split-install table.
                if (package.Name == "Y4NGZShipSystems")
                {
                    AssertContains(readme, "## Fuel", "ShipSystems listing must explain fuel gameplay");
                    AssertContains(readme, "## Battery", "ShipSystems listing must explain battery gameplay");
                }
                else if (package.SplitTable)
                {
                    AssertContains(readme, package.Config, $"{package.Name} README must name its config file");
                    AssertContains(readme, "Independent installation", $"{package.Name} README must explain split install combinations");
                }
                else
                {
                    AssertContains(readme, "https://github.com/y4ngz313/MonitorTakeover", $"{package.Name} README must link its public source repository");
                }
                AssertNotContains(readme, "raw.githubusercontent.com/y4ngz313/Y4NGZCompany", $"{package.Name} README must not expose private media URLs");
                Assert(!Regex.IsMatch(readme, @"(?i)\b[A-Z]:\\|file://"), $"{package.Name} README must not contain machine-local paths");
                AssertPng256(Path.Combine(_repoRoot, "release", "icons", package.Icon), package.Name);
            }

            AssertAnimatedPng(
                Path.Combine(_repoRoot, "release", "icons", "Contracted.png"),
                "Contracted",
                expectedFrames: 72,
                expectedPlays: 0,
                expectedDelayNumerator: 2,
                expectedDelayDenominator: 25);

            string contracted = Read("release", "readmes", "Contracted.md");
            AssertNotContains(contracted, "### Ship systems", "Contracted README must not advertise Ship Systems as bundled");
            AssertNotContains(contracted, "### Takeover", "Contracted README must not advertise Monitor Takeover as bundled");
        }

        private static void RegressionSourceLinksResolveToOwners()
        {
            string testsRoot = Path.Combine(_repoRoot, "tests");
            string[] projects = Directory.GetFiles(testsRoot, "*.csproj", SearchOption.AllDirectories);
            int linkedProjects = 0;
            var allLinks = new List<string>();
            int runtimeReadLinks = 0;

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

            foreach (string source in Directory.GetFiles(testsRoot, "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(source);
                MatchCollection calls = Regex.Matches(
                    text,
                    @"ReadSource\((?:root\s*,\s*)?(?<args>(?:""[^""]+""\s*,?\s*)+)\)");
                foreach (Match call in calls)
                {
                    string[] parts = Regex.Matches(call.Groups["args"].Value, @"""(?<part>[^""]+)""")
                        .Cast<Match>()
                        .Select(match => match.Groups["part"].Value)
                        .ToArray();
                    if (parts.Length == 0) continue;
                    runtimeReadLinks++;
                    string resolved = Path.GetFullPath(Path.Combine(new[] { _repoRoot }.Concat(parts).ToArray()));
                    Assert(File.Exists(resolved),
                        $"runtime regression source read must exist: {Path.GetRelativePath(_repoRoot, source)} -> {string.Join("/", parts)}");
                }
            }

            Assert(linkedProjects >= 16, $"expected at least 16 source-linked regression projects, found {linkedProjects}");
            Assert(runtimeReadLinks > 0, "expected runtime ReadSource regression links to be audited");
            Assert(!allLinks.Any(path => path.Contains(@"src\Y4NGZCompany\ShipSystems\", StringComparison.OrdinalIgnoreCase)),
                "no regression may link a Ship Systems source through the Contracted tree");
            // #666: the terminal moved to Y4NGZTerminalUpgrades with its sales math.
            AssertProjectLink("PerformanceReportRegression", @"src\Y4NGZCore\Runtime\Sales\TerminalSalesMath.cs");
            AssertProjectLink("FuelLootRegression", @"src\Y4NGZShipSystems\ShipSystems\Fuel\FuelScrapSyncInvariant.cs");
            AssertProjectLink("QuotaRewardOrderingRegression", @"src\Y4NGZMonitorTakeover\Core\QuotaRewardLedger.cs");
            AssertProjectLink("MonitorRowRegression", @"src\Y4NGZMonitorTakeover\ShipSystems\Takeover\QuotaUnlockAnnouncementPolicy.cs");
        }

        private static void LivingDocumentationContract()
        {
            string release = Read("docs", "WORKFLOW_THUNDERSTORE_RELEASE.md");
            // VersionContract checks the executable stager/project/plugin versions.
            // The living workflow routes to those sources instead of duplicating a
            // version table that becomes stale after every independent release.
            AssertContains(release, "-Package Contracted,Y4NGZShipSystems,MonitorTakeover,Y4NGZUI",
                "release workflow must show the split-and-UI candidate staging command");

            string build = Read("docs", "WORKFLOW_BUILD_AND_DEPLOY.md");
            AssertContains(build, "release/build-deploy-sink", "build workflow must document packaging's isolated deploy sink");
            AssertContains(build, "Joystick", "build workflow must record the retired Joystick payload");

            string config = Read("docs", "CONFIGURATION_SURFACE.md");
            AssertContains(config, "com.y4ngz.company.shipsystems.cfg", "config workflow must name Ship Systems' config");
            AssertContains(config, "com.y4ngz.company.monitortakeover.cfg", "config workflow must name Monitor Takeover's config");
            AssertContains(config, "com.y4ngz.ui.cfg", "config workflow must name Y4NGZUI's config");

            string quota = Read("docs", "QUOTA_PROGRESSION_AND_TAKEOVERS.md");
            AssertContains(quota, "same installed module set", "takeover workflow must document multiplayer module parity");

            string wall = Read("docs", "SHIP_MONITOR_WALL.md");
            AssertContains(wall, "Y4NGZShipSystems", "monitor-wall workflow must name its owning package");
            AssertContains(wall, "Y4NGZMonitorTakeover", "monitor-wall workflow must name the optional takeover package");

            string architecture = Read("docs", "ARCHITECTURE_DLL_SPLIT.md");
            AssertContains(architecture, "Y4NGZUI (`src/Y4NGZUI/`)",
                "architecture workflow must document Y4NGZUI ownership");

            string index = Read("docs", "README.md");
            AssertContains(index, "WORKFLOW_THUNDERSTORE_RELEASE.md", "documentation index must retain the package-release workflow");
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
            int expectedDelayNumerator,
            int expectedDelayDenominator)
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
            Assert(
                delays.All(delay => delay.Numerator == expectedDelayNumerator && delay.Denominator == expectedDelayDenominator),
                $"{package} APNG frame delays must all be {expectedDelayNumerator}/{expectedDelayDenominator} seconds");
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

        private static string FindRepoRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "release", "stage-all.ps1"))) return current.FullName;
                current = current.Parent;
            }
            throw new DirectoryNotFoundException("Could not find repository root from test output.");
        }

        private static void AssertContains(string text, string expected, string message) =>
            Assert(text.Contains(expected, StringComparison.Ordinal), message);

        private static void AssertNotContains(string text, string unexpected, string message) =>
            Assert(!text.Contains(unexpected, StringComparison.OrdinalIgnoreCase), message);

        private static void Assert(bool condition, string message)
        {
            if (condition) return;
            _failures++;
            Console.Error.WriteLine("FAIL: " + message);
        }
    }
}
