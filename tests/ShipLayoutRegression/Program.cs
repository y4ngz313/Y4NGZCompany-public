using System;
using System.IO;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class Program
    {
        private static int Main()
        {
            string repositoryRoot = FindRepositoryRoot();
            string layoutManagerSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZCompany",
                "ShipSystems",
                "Layout",
                "ShipLayoutManager.cs"));
            string integrationSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZCompany",
                "ShipSystems",
                "Layout",
                "ShipLayoutModIntegration.cs"));
            string bootstrapSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZCompany",
                "Bootstrap",
                "ShipSystemsBootstrap.cs"));
            string pluginSource = File.ReadAllText(Path.Combine(
                repositoryRoot,
                "src",
                "Y4NGZCompany",
                "Plugin.cs"));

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
                    "BepInDependency(Y4NGZCompany.ShipSystems.Layout.ShipLayoutModIntegration.CustomPostersModGuid, BepInDependency.DependencyFlags.SoftDependency)",
                    StringComparison.Ordinal),
                "Company must load after CustomPosters when the optional mod is installed.");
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
