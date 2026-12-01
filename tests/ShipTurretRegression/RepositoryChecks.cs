using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    // Row R22: the turret bundles ship with ShipSystems, not LethalCCTV.
    internal static class RepositoryChecks
    {
        internal static void BundlesPackagedWithShipSystems()
        {
            string root = RepoRoot.Find();
            string listPath = Path.Combine(root, "src", "Y4NGZShipSystems", "assets", "runtime-bundles.txt");
            Check.That(File.Exists(listPath), "the ShipSystems runtime bundle list must exist at " + listPath);
            string[] listed = File.ReadAllLines(listPath)
                .Select(line => line.Trim().Replace('\\', '/'))
                .Where(line => line.Length > 0)
                .ToArray();
            foreach (string bundle in new[] { "Turret/y4ngz-ship-turret.bundle", "TurretConsole/y4ngz-turret-console.bundle" })
                Check.That(listed.Contains(bundle, StringComparer.OrdinalIgnoreCase),
                    "runtime-bundles.txt must list " + bundle + " so ShipSystems ships it");
            Check.That(!listed.Contains("Turret/shipturret.turretbundle", StringComparer.OrdinalIgnoreCase),
                "runtime-bundles.txt must no longer list the replaced shipturret.turretbundle");

            string[] stage = File.ReadAllLines(Path.Combine(root, "release", "stage-all.ps1"));
            int start = Array.FindIndex(stage, line => Regex.IsMatch(line, "^\\s{4}\"LethalCCTV\"\\s*=\\s*@\\{"));
            Check.That(start >= 0, "release/stage-all.ps1 must still define the LethalCCTV package block");
            int end = Array.FindIndex(stage, start + 1, line => Regex.IsMatch(line, "^\\s{4}\"[A-Za-z0-9]+\"\\s*=\\s*@\\{"));
            if (end < 0)
                end = stage.Length;
            string block = string.Join("\n", stage.Skip(start).Take(end - start));
            Check.That(block.Contains("lethalcctv-camera.meshbundle", StringComparison.Ordinal),
                "the LethalCCTV block of stage-all.ps1 was not isolated (its camera bundle is missing from the slice)");
            Check.That(!block.Contains("shipturret.turretbundle", StringComparison.OrdinalIgnoreCase),
                "the LethalCCTV block of stage-all.ps1 must not ship the retired shipturret.turretbundle; ShipSystems ships y4ngz-ship-turret.bundle");
        }
    }
}
