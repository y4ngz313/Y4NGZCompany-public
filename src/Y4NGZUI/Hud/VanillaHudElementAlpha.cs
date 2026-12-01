using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;

namespace Y4NGZUI
{
    /// <summary>
    /// Vanilla's intended targets, before prefab suppression zeros the live HUDElement fields.
    /// Reads allocate nothing. Start captures every stock element before any consumer's postfix
    /// binds its prefab; writer interception then owns updates, never a poll of suppressed values.
    /// <para><b>Degraded.</b> While <see cref="VanillaHudElementAlphaWriterPatch.Installed"/> is false (a
    /// game update moved a writer), <see cref="Intended"/> keeps returning the value seeded at
    /// HUDManager.Start, or the last one a writer that did hook recorded, and a held element's
    /// hand-back keeps the target it had when the hold began.</para>
    /// <para>#1631: <see cref="Intended"/> is the target as <see cref="HudIdleFade"/> shows it, which is the
    /// recorded float itself while the element is not idling. <see cref="Targets"/> keeps vanilla's raw intent.
    /// #1882 (R2b): neither carries HUD opacity; the live target and a holder's snapshot do (<see cref="HudOpacity"/>),
    /// and <see cref="Shown"/> is that value.</para>
    /// </summary>
    internal static class VanillaHudElementAlpha
    {
        private static readonly Dictionary<HUDElement, float> Targets = new Dictionary<HUDElement, float>(7);

        /// <summary>
        /// The last vanilla target through the idle fade, or the caller's unsuppressed initial value if not captured.
        /// </summary>
        internal static float Intended(HUDElement element, float fallback) =>
            element != null && Targets.TryGetValue(element, out float target) ? HudIdleFade.Effective(element, target) : fallback;

        /// <summary>
        /// #1882 (R2b): what the stock element shows for vanilla's last target, the idle fade's value with HUD opacity;
        /// if not captured, <paramref name="fallback"/>, a target without HUD opacity, with it.
        /// </summary>
        internal static float Shown(HUDElement element, float fallback) => HudOpacity.Shown(element, Targets, fallback);

        internal static void CaptureInitial(HUDManager hud)
        {
            Reset();
            if (hud == null) return;
            CaptureInitial(hud.Inventory);
            CaptureInitial(hud.Chat);
            CaptureInitial(hud.PlayerInfo);
            CaptureInitial(hud.Tooltips);
            CaptureInitial(hud.InstabilityCounter);
            CaptureInitial(hud.Clock);
            CaptureInitial(hud.Compass);
            // #1882 (R2b): HUDManager.Start's prefix runs before any of vanilla's writers, so these are its own targets,
            // without HUD opacity; below 1 they take it now.
            HudOpacity.Started(hud);
        }

        private static void CaptureInitial(HUDElement element)
        {
            if (element != null)
                Record(element, element.targetAlpha);
        }

        internal static void Record(HUDElement element, float target)
        {
            if (element != null)
                Targets[element] = target;
        }

        internal static void Reset()
        {
            Targets.Clear();
            HudIdleFade.Reset();
            // #1523 C2: a new HUD, a session reset or the teardown leaves no terminal call open.
            TerminalChatPing.Reset();
        }

        /// <summary>#1631: vanilla's recorded target per captured element, for the idle fade's push. Read-only.</summary>
        internal static IReadOnlyDictionary<HUDElement, float> RecordedTargets => Targets;
    }

    /// <summary>
    /// Every vanilla targetAlpha store: SetClockVisible, PingHUDElement's immediate targets and
    /// FadeUIElement's delayed endpoint. HideHUD changes Animator triggers, not these targets.
    /// The original store remains intact for Vanilla and for other HUDElements. A writer
    /// that is missing or has no store is left as it is, with one warning, and
    /// <see cref="Installed"/> stays false.
    /// </summary>
    [HarmonyPatch]
    internal static class VanillaHudElementAlphaWriterPatch
    {
        // SetClockVisible, PingHUDElement and FadeUIElement's MoveNext.
        private const int WriterCount = 3;
        private static readonly HashSet<MethodBase> Hooked = new HashSet<MethodBase>();
        private static readonly HashSet<MethodBase> Warned = new HashSet<MethodBase>();

        /// <summary>True once every vanilla targetAlpha writer is hooked.</summary>
        internal static bool Installed => Hooked.Count == WriterCount;

        /// <summary>Forgets every hook after a failed install, so readers keep the seeded values.</summary>
        internal static void NotInstalled() => Hooked.Clear();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo clock = AccessTools.Method(typeof(HUDManager), nameof(HUDManager.SetClockVisible));
            MethodInfo ping = AccessTools.Method(typeof(HUDManager), nameof(HUDManager.PingHUDElement));
            MethodInfo fade = AccessTools.Method(typeof(HUDManager), "FadeUIElement");
            MethodInfo fadeStep = fade != null ? AccessTools.EnumeratorMoveNext(fade) : null;
            if (clock == null || ping == null || fadeStep == null)
                UiPlugin.Log?.LogWarning("Y4NGZ HUD: a HUDElement.targetAlpha writer is missing from HUDManager; "
                    + "theme prefabs keep the fade they last read, and HUD opacity is not applied to that writer's targets.");
            if (clock != null)
                yield return clock;
            if (ping != null)
                yield return ping;
            if (fadeStep != null)
                yield return fadeStep;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            FieldInfo writer = AccessTools.Field(typeof(HUDElement), nameof(HUDElement.targetAlpha));
            MethodInfo capture = AccessTools.Method(typeof(VanillaHudElementAlphaWriterPatch), nameof(SetTargetAlpha));
            var code = new List<CodeInstruction>(instructions);
            bool found = false;
            foreach (CodeInstruction instruction in code)
            {
                if (instruction.opcode != OpCodes.Stfld || !Equals(instruction.operand, writer))
                    continue;
                // Mutated in place, so the store's labels and exception blocks stay.
                instruction.opcode = OpCodes.Call;
                instruction.operand = capture;
                found = true;
            }

            if (found)
            {
                Hooked.Add(__originalMethod);
            }
            else
            {
                Hooked.Remove(__originalMethod);
                if (Warned.Add(__originalMethod))
                    UiPlugin.Log?.LogWarning($"Y4NGZ HUD: {__originalMethod} writes no HUDElement.targetAlpha; "
                        + "theme prefabs keep the fade they last read, and HUD opacity is not applied to that writer's targets.");
            }
            // Unchanged unless a store was found.
            return code;
        }

        private static void SetTargetAlpha(HUDElement element, float alpha)
        {
            // #1631: a write above the resting opacity is idle activity. The live field takes the idle-faded
            // value, which is alpha itself, the same float, while the element is not idling. The raw alpha is
            // what is recorded; a holder's snapshot takes what the element shows, so a release hands that back.
            // #1523 C2: the chat's writes go through the terminal's ping filter, which notes the activity Minimal
            // reads too (#1523 C1: vanilla's own alpha, so a ping's start, 1, is activity and its 0.2 endpoint is not).
            // #1882 (R2b): the live field and the snapshot take HUD opacity on top (HudOpacity.Land); the record and the
            // clock's intent stay without it.
            HUDManager hud = HUDManager.Instance;
            float effective = hud != null && ReferenceEquals(element, hud.Chat)
                ? TerminalChatPing.NoteChatWrite(element, alpha, LocalPlayerAtTerminal())
                : HudIdleFade.NoteWrite(element, alpha);
            HudOpacity.Land(element, effective);
            VanillaHudElementAlpha.Record(element, alpha);
            if (hud != null && ReferenceEquals(element, hud.Clock))
                ClockRenderer.OnClockAlphaSet(hud, effective);
        }

        // #1523 C2: the local player's inTerminalMenu (Terminal.cs:1582, 1665), read only on a chat write.
        private static bool LocalPlayerAtTerminal()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB player = network != null ? network.localPlayerController : null;
            if (player == null)
            {
                StartOfRound round = StartOfRound.Instance;
                player = round != null ? round.localPlayerController : null;
            }
            return player != null && player.inTerminalMenu;
        }
    }
}
