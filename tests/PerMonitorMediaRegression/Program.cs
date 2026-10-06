using System;
using System.IO;

namespace Y4NGZCompany.Tests.PerMonitorMediaRegression
{
    /// <summary>
    /// #662. The per-monitor takeover media is a runtime feature no off-engine call can execute:
    /// it needs VideoPlayers, RenderTextures and a live wall. tests/PerMonitorMediaAssignmentRegression
    /// already proves the arithmetic by running it. What is left, and what the whole design rests
    /// on, is a set of structural rules that a well-meaning edit could quietly break:
    ///
    /// <list type="bullet">
    /// <item>extra players are opened only for an ACTIVE plan, which is what makes "toggle off"
    /// literally today's code path;</item>
    /// <item>extra players never carry audio;</item>
    /// <item>teardown happens after the bridge has let go, and the CRT transition stops the
    /// mirror loops before it paints;</item>
    /// <item>the GeneralImprovements per-surface call has a fallback for an older Y4NGZCore.</item>
    /// </list>
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            string root = FindRepositoryRoot();
            string manager = ReadNormalized(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "TakeoverManager.cs"));
            string resolver = ReadNormalized(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "TakeoverMediaPlanResolver.cs"));
            string plan = ReadNormalized(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "TakeoverMediaPlan.cs"));
            string registry = ReadNormalized(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "Core", "QuotaProgressionRegistry.cs"));

            ValidateExtraPlayersAreGatedOnAnActivePlan(manager);
            ValidateExtraPlayersNeverCarryAudio(manager);
            ValidateTeardownOrder(manager);
            ValidateCrtStopsTheMirrorLoops(manager);
            ValidateGeneralImprovementsFallback(manager);
            ValidatePlanStaysEngineFree(plan);
            ValidateResolverDropsUnresolvableEntries(resolver);
            ValidateConfigAndWireSurface(registry);

            Console.WriteLine("Per-monitor takeover media regression tests passed.");
            return 0;
        }

        /// <summary>
        /// Two gates, both required. The plan is resolved only for a quota takeover, and the
        /// setup call runs only for an active plan - which Resolve() returns for nothing but a
        /// published pool with two or more sources this peer can actually play.
        /// </summary>
        private static void ValidateExtraPlayersAreGatedOnAnActivePlan(string manager)
        {
            AssertContains(manager,
                "            _mediaPlan = _useQuotaProgressionPayload ? TakeoverMediaPlan.Resolve() : default;\n"
                + "            if (_mediaPlan.Active)\n"
                + "                SetupAdditionalMediaPlayers(");

            // And the method refuses again on its own, so a future second call site inherits
            // the gate rather than having to remember it.
            AssertContains(Body(manager, "private void SetupAdditionalMediaPlayers("),
                "if (!plan.Active) return;");
        }

        /// <summary>
        /// Unconditional None. PlayVideoSound and the #715 soundtrack are properties of the ONE
        /// takeover media; a per-monitor takeover must not multiply them by the decoder count.
        /// </summary>
        private static void ValidateExtraPlayersNeverCarryAudio(string manager)
        {
            string body = Body(manager, "private void CreateMediaPlayer(");
            AssertContains(body, "player.audioOutputMode = VideoAudioOutputMode.None;");
            AssertNotContains(body, "VideoAudioOutputMode.Direct");
            AssertNotContains(body, "VideoAudioOutputMode.AudioSource");
            AssertNotContains(body, "PlayVideoSound");
        }

        /// <summary>
        /// A released RenderTexture renders as bright green. The extra textures may only be
        /// released once every consumer has let go, and the bridge is the last consumer to do so.
        /// </summary>
        private static void ValidateTeardownOrder(string manager)
        {
            string body = Body(manager, "private void RestoreAll(bool immediate)");
            int bridge = body.IndexOf("ShipSystemsTakeoverBridge.EndExternalMonitorTakeover();", StringComparison.Ordinal);
            int destroy = body.IndexOf("DestroyAdditionalMediaPlayers();", StringComparison.Ordinal);
            Assert(bridge >= 0, "RestoreAll no longer ends the external monitor takeover.");
            Assert(destroy >= 0, "RestoreAll does not destroy the per-monitor media players.");
            Assert(destroy > bridge,
                "DestroyAdditionalMediaPlayers must run AFTER EndExternalMonitorTakeover, or the bridge "
                + "can be left reading a released render texture.");

            // Within the teardown itself: the player that targets a texture dies before it.
            string teardown = Body(manager, "private void DestroyAdditionalMediaPlayers()");
            int player = teardown.IndexOf("Destroy(entry.Player);", StringComparison.Ordinal);
            int texture = teardown.IndexOf("Destroy(entry.Texture);", StringComparison.Ordinal);
            Assert(player >= 0 && texture >= 0 && player < texture,
                "An extra media player must be destroyed before the render texture it targets.");
        }

        /// <summary>
        /// The mirror loop blits the primary every frame. Left running, it repaints the white,
        /// snow and black frames the CRT transition just wrote - on exactly the surfaces the
        /// transition exists to clear.
        /// </summary>
        private static void ValidateCrtStopsTheMirrorLoops(string manager)
        {
            string body = Body(manager, "private IEnumerator CRTTransition()");
            int stop = body.IndexOf("StopAdditionalMediaPlayback();", StringComparison.Ordinal);
            int firstPaint = body.IndexOf("SetAllMonitorTexture(", StringComparison.Ordinal);
            Assert(stop >= 0, "CRTTransition does not stop the per-monitor media playback.");
            Assert(firstPaint > stop,
                "StopAdditionalMediaPlayback must run before the first SetAllMonitorTexture of the "
                + "CRT transition.");
        }

        /// <summary>
        /// The per-surface lease overload landed in Y4NGZCore 1.0.6. A profile on an older Core
        /// must degrade to a single-texture wall with one line, not throw out of OverrideMonitors.
        /// The isolating helper must stay non-inlined: the missing method resolves when the
        /// CONTAINING method is jitted, so an inlined call would throw before the catch existed.
        /// </summary>
        private static void ValidateGeneralImprovementsFallback(string manager)
        {
            AssertContains(manager, "catch (MissingMethodException)");
            AssertContains(manager, "IReadOnlyList<Texture> giTextures = BuildGiSurfaceTextures();");
            AssertContains(manager,
                "        [MethodImpl(MethodImplOptions.NoInlining)]\n"
                + "        private bool AcquireGiLeasePerSurface(");

            string body = Body(manager, "catch (MissingMethodException)");
            AssertContains(body, "_generalImprovementsMonitorLease.Acquire(");

            // The CRT flash must still cover the whole GI wall, so the single-texture update is
            // what SetAllMonitorTexture keeps calling.
            AssertContains(Body(manager, "private void SetAllMonitorTexture(Texture tex)"),
                "_generalImprovementsMonitorLease?.UpdateTexture(tex);");
        }

        /// <summary>
        /// The assignment arithmetic is only provable because a test compiles it standalone.
        /// One UnityEngine reference in that file ends the proof.
        /// </summary>
        private static void ValidatePlanStaysEngineFree(string plan)
        {
            // Comments are stripped first: the file's own prose explains WHY UnityEngine.Random
            // and VideoPlayer are absent, and naming them there is the documentation, not a leak.
            string code = StripComments(plan);
            AssertNotContains(code, "using UnityEngine");
            AssertNotContains(code, "UnityEngine.");
            AssertNotContains(code, "Texture");
            AssertNotContains(code, "VideoPlayer");
            AssertNotContains(code, "Mathf.");
        }

        private static void ValidateResolverDropsUnresolvableEntries(string resolver)
        {
            AssertContains(resolver, "if (sources.Count < 2) return default;");
            AssertContains(resolver, "if (dropped.Count > 0)");
            // One aggregate line, not one per entry.
            Assert(CountOccurrences(resolver, "LogWarning") == 1,
                "The per-monitor media resolve must emit exactly one aggregate warning line.");
        }

        private static void ValidateConfigAndWireSurface(string registry)
        {
            // #861: the on/off toggle folded into the list; a blank list is "off".
            AssertContains(registry, "\"MediaPerMonitor\", string.Empty,");
            AssertContains(registry, "\"MaxVideosAtOnce\", 3,");
            AssertContains(registry, "internal static bool PerMonitorMediaConfigured => PerMonitorMediaPool().Length > 0;");
            AssertContains(Body(registry, "private static TakeoverMediaPlanWire BuildMediaPlan("),
                "if (!PerMonitorMediaConfigured) return default;");
            AssertContains(registry, "new AcceptableValueRange<int>(1, 6)");
            AssertContains(registry, "\"Y4NGZCompany.QuotaTakeoverMediaPlan.v1\"");

            // The pool separator is ';' and must stay ';': a YouTube link may carry a comma.
            AssertContains(registry, "internal static string[] SplitSemicolonList(string value)");
            AssertContains(registry, "internal static string[] SplitSemicolonListPreservingEmpty(string value)");

            // The host publishes only what it can resolve, exactly as the audio overrides do.
            AssertContains(Body(registry, "private static TakeoverMediaPlanWire BuildMediaPlan("),
                "if (!TryResolveMediaFile(published, out string path)) continue;");
        }

        // ── helpers ───────────────────────────────────────────────────────────

        /// <summary>Drops whole-line comments, so a rule can be asserted against code alone.</summary>
        private static string StripComments(string source)
        {
            string[] lines = source.Split('\n');
            var kept = new System.Collections.Generic.List<string>(lines.Length);
            foreach (string line in lines)
                if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    kept.Add(line);
            return string.Join("\n", kept);
        }

        private static int CountOccurrences(string value, string needle)
        {
            int count = 0;
            int index = 0;
            while ((index = value.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += needle.Length;
            }
            return count;
        }

        /// <summary>
        /// Everything from a declaration up to the next member declared at the same indentation,
        /// which is enough to keep an assertion inside the member it names.
        /// </summary>
        private static string Body(string source, string declaration)
        {
            int start = source.IndexOf(declaration, StringComparison.Ordinal);
            if (start < 0)
                throw new InvalidOperationException("Declaration not found: " + declaration);
            int end = source.IndexOf("\n        }\n", start, StringComparison.Ordinal);
            if (end < 0) end = source.Length;
            return source.Substring(start, end - start);
        }

        private static string ReadNormalized(string path) =>
            File.ReadAllText(path).Replace("\r\n", "\n");

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(
                    current.FullName, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "TakeoverManager.cs")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void AssertContains(string value, string expected)
        {
            if (value.IndexOf(expected, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Expected per-monitor media contract text is missing: " + expected);
        }

        private static void AssertNotContains(string value, string forbidden)
        {
            if (value.IndexOf(forbidden, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("Per-monitor media logic leaked where it must not appear: " + forbidden);
        }
    }
}
