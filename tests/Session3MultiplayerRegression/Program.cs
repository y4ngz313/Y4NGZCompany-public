using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Y4NGZCompany.Tests.Session3MultiplayerRegression
{
    internal static class Program
    {
        private static int Main()
        {
            string root = FindRepositoryRoot();

            ValidateSandSpiderGuard(root);
            ValidateShadowRaidCacheLock(root);
            ValidateMainframeAudioOwnership(root);
            ValidateShadowRaidAudioFolder(root);

            Console.WriteLine("Session 3 multiplayer regression tests passed.");
            return 0;
        }

        private static void ValidateSandSpiderGuard(string root)
        {
            string plugin = Read(root, "src", "Y4NGZCompany", "Plugin.cs");
            string guard = Read(
                root,
                "src",
                "Y4NGZCompany",
                "Core",
                "Compatibility",
                "SandSpiderSearchStateGuardPatch.cs");

            AssertContains(
                plugin,
                "PatchAll(typeof(Y4NGZCompany.Core.Compatibility.SandSpiderSearchStateGuardPatch))");
            AssertContains(guard, "HarmonyPatch(typeof(SandSpiderAI), nameof(SandSpiderAI.DoAIInterval))");
            AssertContains(guard, "if (__instance.patrolHomeBase == null)");
            AssertContains(guard, "__instance.patrolHomeBase = new AISearchRoutine");
            AssertContains(guard, "(state == 0 || state == 1) && __instance.homeNode == null");
            AssertContains(guard, "replacement = __instance.favoriteSpot");
            AssertContains(guard, "ChooseClosestNodeToPosition");
            AssertContains(guard, "LogMissingHomeNodeOnce");
            AssertContains(guard, "return false;");
        }

        private static void ValidateShadowRaidCacheLock(string root)
        {
            string cargo = Read(
                root,
                "src",
                "Y4NGZCompany",
                "Contracts",
                "ShadowRaid",
                "ShadowRaidCargoCrate.cs");

            AssertContains(cargo, "SetContainedItemUsability(itemObject, unlocked, keepDisplayedInCache);");
            AssertContains(cargo, "_containedItemLockRefreshDone = true;");
            AssertContains(cargo, "_containedItemLockRefreshDoneNetworkId = id;");
            AssertNotContains(cargo, "bool taken = SetContainedItemUsability(itemObject, unlocked, keepDisplayedInCache);");
            AssertNotContains(cargo, "body.isKinematic = !unlocked;");

            int lockedBranch = cargo.IndexOf("else if (!body.isKinematic)", StringComparison.Ordinal);
            int linearVelocity = cargo.IndexOf("body.velocity = Vector3.zero;", lockedBranch, StringComparison.Ordinal);
            int angularVelocity = cargo.IndexOf("body.angularVelocity = Vector3.zero;", lockedBranch, StringComparison.Ordinal);
            int becomeKinematic = cargo.IndexOf("body.isKinematic = true;", lockedBranch, StringComparison.Ordinal);
            AssertOrdered(lockedBranch, linearVelocity, angularVelocity, becomeKinematic);
        }

        private static void ValidateMainframeAudioOwnership(string root)
        {
            string mainframe = Read(
                root,
                "src",
                "LethalCCTV",
                "ShipSystems",
                "Surveillance",
                "MainframeAudio.cs");

            AssertContains(mainframe, "ResolveLoadedAssemblyDirectory(\"Y4NGZCompany\")");
            AssertContains(mainframe, "Path.Combine(Paths.PluginPath, \"Contracted\")");
            AssertContains(mainframe, "AppDomain.CurrentDomain.GetAssemblies()");

            int companyRoot = mainframe.IndexOf(
                "Path.Combine(companyAssemblyDir, \"ContractAudio\", AudioSubfolder)",
                StringComparison.Ordinal);
            int cctvRoot = mainframe.IndexOf(
                "Path.Combine(cctvAssemblyDir ?? string.Empty, \"ContractAudio\", AudioSubfolder)",
                StringComparison.Ordinal);
            AssertOrdered(companyRoot, cctvRoot);

            string audioRoot = Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "assets",
                "audio",
                "contracts",
                "Mainframe");
            var cueNames = Regex.Matches(mainframe, "LoadClip\\(\"([^\"]+)\"")
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (cueNames.Length != 13)
                throw new InvalidOperationException($"Expected 13 Mainframe cues, found {cueNames.Length}.");

            foreach (string cueName in cueNames)
            {
                bool exists = new[] { ".wav", ".ogg", ".mp3" }
                    .Any(extension => File.Exists(Path.Combine(audioRoot, cueName + extension)));
                if (!exists)
                    throw new InvalidOperationException($"Mainframe cue is not shipped by Contracted: {cueName}");
            }
        }

        private static void ValidateShadowRaidAudioFolder(string root)
        {
            string drill = Read(
                root,
                "src",
                "Y4NGZCompany",
                "Contracts",
                "ShadowRaid",
                "BreachDrillItem.cs");
            AssertContains(drill, "string[] subfolders = { \"Breach Prototype\", \"Blacksite\" };");
            AssertContains(drill, "Path.Combine(Paths.PluginPath, \"Contracted\")");

            int canonical = drill.IndexOf("\"Breach Prototype\"", StringComparison.Ordinal);
            int legacy = drill.IndexOf("\"Blacksite\"", canonical, StringComparison.Ordinal);
            AssertOrdered(canonical, legacy);

            string audioRoot = Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "assets",
                "audio",
                "contracts",
                "Breach Prototype");
            AssertFileExists(audioRoot, "dbsound-mechanical-noise-loop-2-250783.mp3");
            AssertFileExists(audioRoot, "universfield-opening-metal-door-199581.mp3");

            string assetDoc = Read(root, "docs", "ASSET_PIPELINE.md");
            AssertContains(assetDoc, "`ContractAudio\\Breach Prototype\\`");
            AssertContains(assetDoc, "67 / 25.1 MB");
        }

        private static string Read(string root, params string[] segments)
        {
            var parts = new List<string> { root };
            parts.AddRange(segments);
            return File.ReadAllText(Path.Combine(parts.ToArray()));
        }

        private static void AssertFileExists(string directory, string fileName)
        {
            string path = Path.Combine(directory, fileName);
            if (!File.Exists(path))
                throw new InvalidOperationException($"Expected shipped audio is missing: {path}");
        }

        private static void AssertOrdered(params int[] indexes)
        {
            if (indexes.Length == 0 || indexes[0] < 0)
                throw new InvalidOperationException("Expected ordered contract text was not found.");

            for (int i = 1; i < indexes.Length; i++)
            {
                if (indexes[i] <= indexes[i - 1])
                    throw new InvalidOperationException("Expected contract text is missing or out of order.");
            }
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "src", "Y4NGZCompany", "Plugin.cs")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void AssertContains(string value, string expected)
        {
            if (value.IndexOf(expected, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException($"Expected contract text is missing: {expected}");
        }

        private static void AssertNotContains(string value, string forbidden)
        {
            if (value.IndexOf(forbidden, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException($"Forbidden contract text is present: {forbidden}");
        }
    }
}
