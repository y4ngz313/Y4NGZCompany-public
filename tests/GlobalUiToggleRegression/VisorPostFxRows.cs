using System;
using System.Collections.Generic;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>#1789 (W5-A): the visor post-process gravity projection, stage chain, pass gate and ImmersiveVisor coexistence; the helmet immersion gate.</summary>
    internal static class VisorPostFxRows
    {
        private const float Tolerance = 1e-4f;

        internal static void Run(Action<bool, string> assert)
        {
            GravityLookingLevelIsScreenDown(assert);
            GravityRolledNinetyDegreesIsSideways(assert);
            GravityLookingStraightDownBlendsTowardScreenDown(assert);
            DegenerateGravityIsScreenDown(assert);
            StagesRunInTheFixedOrder(assert);
            InactiveStagesAreSkippedAndCostNoBlit(assert);
            ChainReadsOnlyFixedFramesAndEndsOnTheCamera(assert);
            ImmersiveVisorTurnsTheStagesOff(assert);
            HiddenVisorTurnsThePassOff(assert);
            HelmetImmersionNeedsRowVisorAndNoVrOrImmersiveVisor(assert);
        }

        private static void GravityLookingLevelIsScreenDown(Action<bool, string> assert)
        {
            // Level view: right = (1, 0, 0), up = (0, 1, 0); world down = (0, -1, 0).
            VisorGravityModel.Project(0f, -1f, out float x, out float y);
            assert(Near(x, 0f) && Near(y, -1f),
                $"VPF-GRAVITY-LEVEL: looking level, gravity is screen-down (0, -1); got ({x}, {y}).");
        }

        private static void GravityRolledNinetyDegreesIsSideways(Action<bool, string> assert)
        {
            // Rolled 90° clockwise: view right points at the ground, view up along the horizon.
            VisorGravityModel.Project(1f, 0f, out float x, out float y);
            assert(Near(x, 1f) && Near(y, 0f),
                $"VPF-GRAVITY-ROLL: rolled 90° right, gravity runs to screen-right (1, 0); got ({x}, {y}).");

            VisorGravityModel.Project(-1f, 0f, out x, out y);
            assert(Near(x, -1f) && Near(y, 0f),
                $"VPF-GRAVITY-ROLL: rolled 90° left, gravity runs to screen-left (-1, 0); got ({x}, {y}).");
        }

        private static void GravityLookingStraightDownBlendsTowardScreenDown(Action<bool, string> assert)
        {
            // Looking nearly straight down with the head rolled: gravity barely crosses the glass and its raw
            // direction is sideways (1, 0). Below the 0.3 length it must lean toward screen-down, more the shorter it is.
            VisorGravityModel.Project(VisorGravityModel.BlendBelow, 0f, out float atEdgeX, out float atEdgeY);
            assert(Near(atEdgeX, 1f) && Near(atEdgeY, 0f),
                $"VPF-GRAVITY-DOWN: at the blend threshold the raw direction (1, 0) is kept; got ({atEdgeX}, {atEdgeY}).");

            VisorGravityModel.Project(0.1f, 0f, out float nearX, out float nearY);
            assert(nearX > 0f && nearX < 1f && nearY < -0.5f && Near(nearX * nearX + nearY * nearY, 1f),
                $"VPF-GRAVITY-DOWN: a 0.1-long sideways projection must blend to a unit vector nearer screen-down; got ({nearX}, {nearY}).");

            VisorGravityModel.Project(0.29f, 0f, out _, out float weakY);
            VisorGravityModel.Project(0.05f, 0f, out _, out float strongY);
            assert(strongY < weakY,
                $"VPF-GRAVITY-DOWN: a shorter projection must lean further toward screen-down ({strongY} at 0.05 vs {weakY} at 0.29).");
        }

        private static void DegenerateGravityIsScreenDown(Action<bool, string> assert)
        {
            VisorGravityModel.Project(0f, 0f, out float x, out float y);
            assert(Near(x, 0f) && Near(y, -1f),
                $"VPF-GRAVITY-DEGENERATE: a zero projection gives screen-down (0, -1); got ({x}, {y}).");

            VisorGravityModel.Project(float.NaN, -1f, out x, out y);
            assert(Near(x, 0f) && Near(y, -1f),
                $"VPF-GRAVITY-DEGENERATE: a NaN projection gives screen-down (0, -1); got ({x}, {y}).");
        }

        private static void StagesRunInTheFixedOrder(Action<bool, string> assert)
        {
            string[] expected = { "Glass", "Rain", "Crack", "Blood", "Fog", "Debug" };
            string[] names = VisorStageChain.StageNames;
            assert(names.Length == expected.Length && VisorStageChain.StageCount == expected.Length,
                $"VPF-ORDER: the chain has {names.Length} named slots (StageCount {VisorStageChain.StageCount}); the contract fixes {expected.Length}.");
            int shared = Math.Min(names.Length, expected.Length);
            for (int i = 0; i < shared; i++)
                assert(string.Equals(names[i], expected[i], StringComparison.Ordinal),
                    $"VPF-ORDER: slot {i} is '{names[i]}'; the contract order is Glass, Rain, Crack, Blood, Fog, Debug.");

            var all = new bool[VisorStageChain.StageCount];
            for (int i = 0; i < all.Length; i++)
                all[i] = true;
            var order = new int[VisorStageChain.StageCount];
            int count = VisorStageChain.Collect(all, order);
            bool ascending = count == all.Length;
            for (int i = 0; ascending && i < count; i++)
                ascending = order[i] == i;
            assert(ascending,
                $"VPF-ORDER: with every stage active they run in slot order; got {count} stages [{string.Join(", ", order, 0, Math.Max(0, count))}].");
        }

        private static void InactiveStagesAreSkippedAndCostNoBlit(Action<bool, string> assert)
        {
            var order = new int[VisorStageChain.StageCount];
            int none = VisorStageChain.Collect(new bool[VisorStageChain.StageCount], order);
            assert(none == 0 && VisorStageChain.BlitCount(none) == 0,
                $"VPF-SKIP: with no stage active nothing runs and nothing is copied; got {none} stages, {VisorStageChain.BlitCount(none)} blits.");

            bool[] crackAndFog = { false, false, true, false, true, false };
            int count = VisorStageChain.Collect(crackAndFog, order);
            assert(count == 2 && order[0] == VisorStageChain.Crack && order[1] == VisorStageChain.Fog,
                $"VPF-SKIP: only the active Crack and Fog run, in that order; got {count} stages [{string.Join(", ", order, 0, Math.Max(0, count))}].");

            bool[] debugOnly = { false, false, false, false, false, true };
            count = VisorStageChain.Collect(debugOnly, order);
            assert(count == 1 && order[0] == VisorStageChain.Debug,
                $"VPF-SKIP: the debug view alone runs alone; got {count} stages.");

            int[] expectedBlits = { 0, 2, 3, 4, 5, 6, 7 };
            for (int active = 0; active < expectedBlits.Length; active++)
                assert(VisorStageChain.BlitCount(active) == expectedBlits[active],
                    $"VPF-SKIP: {active} active stage(s) cost {expectedBlits[active]} fullscreen draws (one copy plus one per stage); got {VisorStageChain.BlitCount(active)}.");

            assert(!VisorStageChain.NeedsSecondFrame(0) && !VisorStageChain.NeedsSecondFrame(1) && VisorStageChain.NeedsSecondFrame(2),
                "VPF-SKIP: the second frame buffer is needed only from two active stages on.");
        }

        private static void ChainReadsOnlyFixedFramesAndEndsOnTheCamera(Action<bool, string> assert)
        {
            for (int active = 1; active <= VisorStageChain.StageCount; active++)
            {
                VisorChainBuffer previous = VisorChainBuffer.Frame;
                bool usesFrameB = false;
                for (int step = 0; step < active; step++)
                {
                    VisorStageChain.Step(step, active, out VisorChainBuffer source, out VisorChainBuffer destination);
                    assert(source != VisorChainBuffer.Camera,
                        $"VPF-CHAIN: with {active} active, step {step} reads the camera buffer; stage sources must be fixed Texture2D frames.");
                    assert(source == previous,
                        $"VPF-CHAIN: with {active} active, step {step} reads {source} but the previous step wrote {previous}.");
                    assert(source != destination,
                        $"VPF-CHAIN: with {active} active, step {step} reads and writes {source}.");
                    assert((destination == VisorChainBuffer.Camera) == (step == active - 1),
                        $"VPF-CHAIN: with {active} active, only the last step writes the camera; step {step} writes {destination}.");
                    usesFrameB |= source == VisorChainBuffer.FrameB || destination == VisorChainBuffer.FrameB;
                    previous = destination;
                }

                assert(previous == VisorChainBuffer.Camera,
                    $"VPF-CHAIN: with {active} active the chain ends on {previous}, not the camera.");
                assert(usesFrameB == VisorStageChain.NeedsSecondFrame(active),
                    $"VPF-CHAIN: with {active} active the second frame is {(usesFrameB ? "" : "not ")}used, but NeedsSecondFrame says {VisorStageChain.NeedsSecondFrame(active)}.");
            }
        }

        private static void ImmersiveVisorTurnsTheStagesOff(Action<bool, string> assert)
        {
            var loaded = new HashSet<string>(StringComparer.Ordinal) { "ImmersiveVisor", "com.y4ngz.core" };
            assert(!VisorPostFxCoexistence.StagesAllowed(loaded.Contains),
                "VPF-COEXIST: with ImmersiveVisor loaded the visor post-process stages stay off.");

            var others = new HashSet<string>(StringComparer.Ordinal) { "com.y4ngz.core", "LethalSponge", "immersivevisor" };
            assert(VisorPostFxCoexistence.StagesAllowed(others.Contains),
                "VPF-COEXIST: without the exact ImmersiveVisor GUID the stages install.");
            assert(VisorPostFxCoexistence.StagesAllowed(null),
                "VPF-COEXIST: with no plugin probe the stages install.");

            assert(string.Equals(VisorPostFxCoexistence.DetectedLogLine,
                    "[Y4NGZUI] ImmersiveVisor detected: Visor FX v2 stages off (rain, cracks, blood, fog, glass).",
                    StringComparison.Ordinal),
                $"VPF-COEXIST: the detection line is the contract's text; got '{VisorPostFxCoexistence.DetectedLogLine}'.");
        }

        private static void HiddenVisorTurnsThePassOff(Action<bool, string> assert)
        {
            // Every stage active, the flags as the last tick that read the stages left them.
            var active = new bool[VisorStageChain.StageCount];
            for (int i = 0; i < active.Length; i++)
                active[i] = true;
            var order = new int[VisorStageChain.StageCount];

            // The cart's third-person camera or the mainframe seat: Show Visor on, alive, controlled, the visor hidden.
            bool hiddenPass = VisorPostFxGate.PassOn(hidesVisor: false, alive: true, controlled: true, visorShown: false);
            int hiddenCount = VisorPostFxGate.ActiveCount(hiddenPass, faulted: false, active, order);
            assert(!hiddenPass && !VisorPostFxGate.RunsStages(hiddenPass, faulted: false) && hiddenCount == 0,
                $"VPF-VISOR-HIDDEN: with every stage active and the visor hidden (cart view, mainframe seat) the pass is off and runs no stage; got pass={hiddenPass}, {hiddenCount} stages.");

            // Shown again: the gate reset nothing, so the same flags give every stage back, in slot order.
            bool shownPass = VisorPostFxGate.PassOn(hidesVisor: false, alive: true, controlled: true, visorShown: true);
            int shownCount = VisorPostFxGate.ActiveCount(shownPass, faulted: false, active, order);
            bool full = shownCount == VisorStageChain.StageCount;
            for (int i = 0; full && i < shownCount; i++)
                full = order[i] == i;
            assert(shownPass && full,
                $"VPF-VISOR-HIDDEN: with Show Visor on and the visor shown again the same flags run all {VisorStageChain.StageCount} stages in order; got pass={shownPass}, {shownCount} stages.");

            // Show Visor off stays off, the visor shown or not.
            for (int shown = 0; shown < 2; shown++)
            {
                bool offPass = VisorPostFxGate.PassOn(hidesVisor: true, alive: true, controlled: true, visorShown: shown == 1);
                int offCount = VisorPostFxGate.ActiveCount(offPass, faulted: false, active, order);
                assert(!offPass && offCount == 0,
                    $"VPF-VISOR-HIDDEN: Show Visor off (visor shown={shown == 1}) keeps the pass off with 0 stages; got pass={offPass}, {offCount} stages.");
            }

            int faultedCount = VisorPostFxGate.ActiveCount(passOn: true, faulted: true, active, order);
            assert(!VisorPostFxGate.RunsStages(passOn: true, faulted: true) && faultedCount == 0,
                $"VPF-VISOR-HIDDEN: a faulted pass runs no stage with the visor shown; got {faultedCount} stages.");

            // Dead or not controlled the helmet is parked or gone: the pass stays on so each stage's own rule clears it.
            assert(VisorPostFxGate.PassOn(hidesVisor: false, alive: false, controlled: true, visorShown: false)
                && VisorPostFxGate.PassOn(hidesVisor: false, alive: true, controlled: false, visorShown: false),
                "VPF-VISOR-HIDDEN: a dead or uncontrolled player keeps the pass on with the visor hidden, so the stages' own death and control rules run.");
        }

        // Helmet immersion is on only with its row on, Show Visor on, not in VR and without ImmersiveVisor; off, it names
        // the first of those that fails.
        private static void HelmetImmersionNeedsRowVisorAndNoVrOrImmersiveVisor(Action<bool, string> assert)
        {
            for (int bits = 0; bits < 16; bits++)
            {
                bool row = (bits & 1) != 0, showVisor = (bits & 2) != 0, inVr = (bits & 4) != 0, immersive = (bits & 8) != 0;
                string reason = HelmetSettings.ImmersionOffReason(row, showVisor, inVr, immersive);
                assert((reason == null) == (row && showVisor && !inVr && !immersive),
                    $"HELMET-IMMERSION gate: row={row} showVisor={showVisor} vr={inVr} immersiveVisor={immersive} is on only with all four right; got '{reason ?? "on"}'.");
            }

            assert(HelmetSettings.ImmersionOffReason(false, false, true, true) == "row"
                    && HelmetSettings.ImmersionOffReason(true, false, true, true) == "Show visor"
                    && HelmetSettings.ImmersionOffReason(true, true, true, true) == "VR"
                    && HelmetSettings.ImmersionOffReason(true, true, false, true) == "ImmersiveVisor",
                "HELMET-IMMERSION gate: off, the reason is the first that fails of the row, Show visor, VR and ImmersiveVisor.");
        }

        private static bool Near(float actual, float expected) => Math.Abs(actual - expected) <= Tolerance;
    }
}
