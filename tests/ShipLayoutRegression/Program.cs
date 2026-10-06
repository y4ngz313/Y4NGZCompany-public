using System;
using System.IO;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class Program
    {
        private static int Main()
        {
            string repositoryRoot = FindRepositoryRoot();
            // #666: the ship layout system moved to the Y4NGZTerminalUpgrades plugin
            // (namespaces unchanged); the CustomPosters attribute and bootstrap install
            // call moved with it.
            string layoutManagerSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "ShipLayoutManager.cs"));
            string integrationSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "ShipLayoutModIntegration.cs"));
            string bootstrapSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZTerminalUpgrades",
                "Bootstrap",
                "TerminalUpgradesBootstrap.cs"));
            // #613 task 2.1: the plugin that declares the CustomPosters soft dependency is now
            // the split ship plugin's own, not Contracted's. The attribute moved with
            // ShipLayoutModIntegration, which is the only code that acts on it - Contracted no
            // longer names those GUID constants at all, and could not: they are in another
            // assembly it does not reference. #666 moved both to Y4NGZTerminalUpgrades.
            string pluginSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZTerminalUpgrades",
                "TerminalUpgrades",
                "TerminalUpgradesPlugin.cs"));

            string applyPoster = Slice(
                layoutManagerSource,
                "private static void ApplyPoster(",
                "private static Transform FindDirectChild(");

            Assert(layoutManagerSource.Contains("internal Vector3 LocalPosition;", StringComparison.Ordinal),
                "Poster placements must name their position as ship-local data.");
            Assert(layoutManagerSource.Contains("internal Vector3 LocalEulerAngles;", StringComparison.Ordinal),
                "Poster placements must name their rotation as ship-local data.");
            Assert(Count(layoutManagerSource, "ApplyPoster(ship, customPosters") == 6,
                "Every custom poster placement must receive the active ship transform.");
            Assert(applyPoster.Contains("ship.TransformPoint(placement.LocalPosition)", StringComparison.Ordinal),
                "Poster positions must be composed with the active ship transform.");
            Assert(applyPoster.Contains("ship.rotation * Quaternion.Euler(placement.LocalEulerAngles)", StringComparison.Ordinal),
                "Poster rotations must be composed with the active ship rotation.");
            Assert(!applyPoster.Contains("poster.position = placement.Position", StringComparison.Ordinal)
                   && !applyPoster.Contains("poster.rotation = Quaternion.Euler(placement.Rotation)", StringComparison.Ordinal),
                "Poster placement still treats authored ship-local values as absolute world coordinates.");
            Assert(applyPoster.Contains("shipLocal=", StringComparison.Ordinal)
                   && applyPoster.Contains("world=", StringComparison.Ordinal),
                "Poster diagnostics must report both the authored ship-local and resolved world positions.");

            Assert(pluginSource.Contains(
                    "BepInDependency(ShipSystems.Layout.ShipLayoutModIntegration.CustomPostersModGuid, BepInDependency.DependencyFlags.SoftDependency)",
                    StringComparison.Ordinal),
                "Terminal Upgrades must load after CustomPosters when the optional mod is installed.");
            // The whole point of moving the attribute is that Contracted stops carrying it, so
            // assert the negative too - a copy left behind would be a compile error today, but
            // would silently return if anyone re-added a Ship Systems reference to Contracted.
            // Matched on the attribute, not the bare type name: the note explaining WHY the
            // three attributes left Contracted names the type in prose, and a test that
            // forbade the word would forbid its own explanation.
            Assert(!File.ReadAllText(Path.Combine(repositoryRoot, "src", "Y4NGZCompany", "Plugin.cs"))
                    .Contains("BepInDependency(Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration", StringComparison.Ordinal),
                "Contracted must not declare a Ship Systems soft dependency; those attributes belong to the Terminal Upgrades plugin.");
            // #666: the attribute left Ship Systems along with ShipLayoutModIntegration, so
            // the same negative now holds for the staying fuel/power plugin.
            Assert(!File.ReadAllText(Path.Combine(
                        repositoryRoot, "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs"))
                    .Contains("ShipLayoutModIntegration.CustomPostersModGuid", StringComparison.Ordinal),
                "Ship Systems must not declare the CustomPosters soft dependency; it moved to the Terminal Upgrades plugin with the layout bridge.");
            Assert(integrationSource.Contains(
                    "internal const string CustomPostersModGuid",
                    StringComparison.Ordinal),
                "The compatibility bridge must identify CustomPosters without a hard assembly reference.");
            Assert(bootstrapSource.Contains(
                    "ShipLayoutModIntegration.InstallCustomPostersLayoutBridge(_harmony);",
                    StringComparison.Ordinal),
                "Ship systems startup must install the CustomPosters layout bridge.");
            Assert(integrationSource.Contains(
                    "CustomPosters.Data.PosterLayoutProvider",
                    StringComparison.Ordinal)
                   && integrationSource.Contains(
                       "harmony.Patch(layoutResolver, prefix:",
                       StringComparison.Ordinal),
                "The bridge must correct CustomPosters before it chooses a layout.");
            Assert(integrationSource.Contains(
                    "ShipLayoutManager.CurrentLayout",
                    StringComparison.Ordinal)
                   && integrationSource.Contains(
                       "layout == ShipLayoutType.Wider || layout == ShipLayoutType.WiderAndTwoStory",
                       StringComparison.Ordinal)
                   && integrationSource.Contains(
                       "layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory",
                       StringComparison.Ordinal),
                "CustomPosters compatibility flags must derive from the active Company layout.");
            Assert(integrationSource.Contains(
                    "<IsWiderShipModInstalled>k__BackingField",
                    StringComparison.Ordinal)
                   && integrationSource.Contains(
                       "<Is2StoryShipModInstalled>k__BackingField",
                       StringComparison.Ordinal)
                   && integrationSource.Contains(
                       "<WiderShipExtendedSide>k__BackingField",
                       StringComparison.Ordinal),
                "The bridge must replace CustomPosters' installed-mod snapshot before layout selection.");
            Assert(integrationSource.Contains(
                    "_customPostersWiderSideField.SetValue(service",
                    StringComparison.Ordinal),
                "Company's Wider upgrade always uses the both-sides layout.");
            Assert(!integrationSource.Contains("using CustomPosters;", StringComparison.Ordinal),
                "CustomPosters integration must remain a soft dependency.");

            Console.WriteLine("Ship layout regression checks passed.");
            return 0;
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (Directory.Exists(Path.Combine(current.FullName, "src"))
                    && Directory.Exists(Path.Combine(current.FullName, "tests")))
                    return current.FullName;

                current = current.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate the repository root.");
        }

        private static string Slice(string source, string startMarker, string endMarker)
        {
            int start = source.IndexOf(startMarker, StringComparison.Ordinal);
            int end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
            Assert(start >= 0 && end > start,
                $"Could not isolate source between '{startMarker}' and '{endMarker}'.");
            return source.Substring(start, end - start);
        }

        private static int Count(string source, string value)
        {
            int count = 0;
            for (int index = 0; (index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0; index += value.Length)
                count++;
            return count;
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
