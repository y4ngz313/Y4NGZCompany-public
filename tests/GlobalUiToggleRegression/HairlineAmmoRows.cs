using System;
using Y4NGZUI.Themes.Hairline;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// Hairline's compact ammo display (C2): drives the linked, engine-free <see cref="HairlineAmmoLook"/> (part
    /// places, dash rules, text, low, empty, shot and corner rules) and <see cref="HairlineAmmoMotion"/> (the low
    /// fade and the shot flash) with plain numbers and times. The Unity attachment that draws them, the
    /// publisher it reads and BetterArmory's compact rows need the engine and are not run here. Every message
    /// starts with its row id.
    /// </summary>
    internal static class HairlineAmmoRows
    {
        private const float Tolerance = 0.001f;
        private const HairlineAmmoKind None = HairlineAmmoKind.None;
        private const HairlineAmmoKind Magazine = HairlineAmmoKind.Magazine;
        private const HairlineAmmoKind Rev = HairlineAmmoKind.Rev;
        private const HairlineAmmoKind Tank = HairlineAmmoKind.Tank;

        internal static void Run(Action<bool, string> assert)
        {
            MagazinePartsSitOnTheGrid(assert);
            UnknownSizeShowsOnlyLitDashes(assert);
            MeterAndPromptPartsSitOnTheGrid(assert);
            PartsScaleWithTheScreen(assert);
            TextsCarryGhostZerosAndTheDimSign(assert);
            WiderValuesMoveOnlyTheirNeighbours(assert);
            DashesFollowTheMagazine(assert);
            MeterFillCoversTheEdgeDashInPart(assert);
            LowStartsAtAQuarterOfTheMagazine(assert);
            LowFadesBothWays(assert);
            OnlyAShotFlashes(assert);
            LowKeepsTheCountAccentThroughAShot(assert);
            CornerMarksCloseTheEnvelope(assert);
        }

        // ---------------------------------------------------------------- HC2-1: places at 1080p

        private static void MagazinePartsSitOnTheGrid(Action<bool, string> assert)
        {
            const string row = "HC2-1 (12 of 17, 48 in reserve)";
            HairlineAmmoParts parts = HairlineAmmoLook.Parts(Magazine, 12, 17, 48, 0);
            ExpectText(assert, row, "label", parts.Label, true, -168f, -134.4f, 19f, 12f);
            ExpectText(assert, row, "count", parts.Number, true, -82f, -35.2f, 19f, 26f);
            ExpectText(assert, row, "size", parts.SizeText, true, -33.2f, -8f, 19f, 14f);
            ExpectText(assert, row, "reserve", parts.Reserve, true, -41.6f, -8f, 3f, 14f);
            assert(!parts.Prompt.Shown, $"{row}: a magazine shows no prompt.");
            ExpectBox(assert, row, "ruler", parts.Ruler, -168f, -48f, 3f, 4f);
            ExpectBox(assert, row, "start tick", parts.LeftTick, -168f, -167f, 3f, 12f);
            ExpectBox(assert, row, "end tick", parts.RightTick, -49f, -48f, 3f, 12f);
            assert(parts.DashCount == 17 && parts.UnlitDashes,
                $"{row}: 17 dashes, unlit ones drawn (got {parts.DashCount}, unlit {parts.UnlitDashes}).");
            assert(Near(parts.DashGap, 2f) && Near(parts.DashWidth, 86f / 17f) && Near(parts.DashSpan, 118f),
                $"{row}: dashes 2 apart share 118 px, {86f / 17f:0.###} wide (got gap {parts.DashGap}, width {parts.DashWidth}, span {parts.DashSpan}).");
            ExpectBox(assert, row, "first dash", parts.Dash(0), -167f, -167f + 86f / 17f, 6f, 11f);
            ExpectBox(assert, row, "last dash", parts.Dash(16), -49f - 86f / 17f, -49f, 6f, 11f);
            assert(HairlineAmmoLook.Label(Magazine) == "AMMO" && HairlineAmmoLook.Label(Rev) == "REV"
                && HairlineAmmoLook.Label(Tank) == "TANK" && HairlineAmmoLook.Label(None) == null,
                $"{row}: the labels are AMMO, REV and TANK, none without a row.");
        }

        // ---------------------------------------------------------------- HC2-4: size unknown (the stock shotgun)

        private static void UnknownSizeShowsOnlyLitDashes(Action<bool, string> assert)
        {
            const string row = "HC2-4 (size 0)";
            HairlineAmmoParts parts = HairlineAmmoLook.Parts(Magazine, 2, 0, 6, 0);
            assert(!parts.SizeText.Shown, $"{row}: an unknown size shows no size text.");
            ExpectText(assert, row, "count", parts.Number, true, -54.8f, -8f, 19f, 26f);
            assert(parts.DashCount == 10 && !parts.UnlitDashes,
                $"{row}: ten dash places and no unlit dash (got {parts.DashCount}, unlit {parts.UnlitDashes}).");
            for (int loaded = 0; loaded <= 14; loaded++)
            {
                int lit = HairlineAmmoLook.LitDashes(Magazine, loaded, 0);
                assert(lit == Math.Min(loaded, 10), $"{row}: {loaded} loaded lights {Math.Min(loaded, 10)} dashes (got {lit}).");
                assert(!HairlineAmmoLook.IsLow(Magazine, loaded, 0), $"{row}: {loaded} loaded of an unknown size is never low.");
            }

            int length = HairlineAmmoLook.WriteSize(Buffer, 17);
            string size = new string(Buffer, 0, length);
            assert(size == "/17", $"{row}: a size of 17 reads /17 (got '{size}').");
            parts = HairlineAmmoLook.Parts(Magazine, 12, 17, 48, 0);
            assert(parts.SizeText.Shown && Near(parts.SizeText.Right - parts.SizeText.Left, 25.2f),
                $"{row}: /17 is three characters at 8.4 px (got {parts.SizeText.Right - parts.SizeText.Left}).");
        }

        // ---------------------------------------------------------------- HC2-1: meters and a prompt

        private static void MeterAndPromptPartsSitOnTheGrid(Action<bool, string> assert)
        {
            const string row = "HC2-1 (REV 062%)";
            HairlineAmmoParts parts = HairlineAmmoLook.Parts(Rev, 0, 0, 0, 0);
            ExpectText(assert, row, "label", parts.Label, true, -168f, -142.8f, 19f, 12f);
            ExpectText(assert, row, "percent", parts.Number, true, -70.4f, -8f, 19f, 26f);
            assert(!parts.SizeText.Shown && !parts.Reserve.Shown && !parts.Prompt.Shown,
                $"{row}: a meter shows no size, no reserve and, without a prompt, no prompt.");
            ExpectBox(assert, row, "ruler", parts.Ruler, -168f, -8f, 3f, 4f);
            ExpectBox(assert, row, "end tick", parts.RightTick, -9f, -8f, 3f, 12f);
            assert(parts.DashCount == 10 && parts.UnlitDashes && Near(parts.DashWidth, 14f) && Near(parts.DashGap, 2f),
                $"{row}: ten unlit dashes 14 px wide, 2 apart (got {parts.DashCount}, width {parts.DashWidth}, gap {parts.DashGap}).");
            assert(HairlineAmmoLook.LitDashes(Rev, 0, 0) == 0, $"{row}: a meter lights no dash; its fill overlays them.");

            const string prompt = "HC2-1 (prompt)";
            parts = HairlineAmmoLook.Parts(Tank, 0, 0, 0, "PULL [R]  1/3".Length);
            assert(!parts.Number.Shown, $"{prompt}: a prompt replaces the percent.");
            ExpectText(assert, prompt, "prompt", parts.Prompt, true, -117.2f, -8f, 19f, 14f);
            ExpectText(assert, prompt, "label", parts.Label, true, -168f, -134.4f, 19f, 12f);
            parts = HairlineAmmoLook.Parts(Magazine, 4, 17, 0, 9);
            assert(!parts.Prompt.Shown && parts.Number.Shown, $"{prompt}: a magazine never shows a prompt.");
            parts = HairlineAmmoLook.Parts(None, 4, 17, 48, 0);
            assert(!parts.Label.Shown && !parts.Number.Shown && !parts.Reserve.Shown && parts.DashCount == 0,
                $"{prompt}: no ammo row shows nothing.");
        }

        private static void PartsScaleWithTheScreen(Action<bool, string> assert)
        {
            const string row = "HC2-1 (2560x1440)";
            const float height = 1440f;
            HairlineAmmoParts parts = HairlineAmmoLook.Parts(Magazine, 12, 17, 48, 0);
            ExpectScreen(assert, row, "label left", parts.Label.Left, height, -224f);
            ExpectScreen(assert, row, "count size", parts.Number.Size, height, 34.667f);
            ExpectScreen(assert, row, "count right", parts.Number.Right, height, -46.933f);
            ExpectScreen(assert, row, "ruler right", parts.Ruler.Right, height, -64f);
            ExpectScreen(assert, row, "dash width", parts.DashWidth, height, 86f / 17f * 4f / 3f);
            ExpectScreen(assert, row, "slice width", HairlineAmmoLook.SliceWidthPx, height, 232f);
            ExpectScreen(assert, row, "slice height", HairlineAmmoLook.SliceHeightPx, height, 56f);
            parts = HairlineAmmoLook.Parts(Rev, 0, 0, 0, 0);
            ExpectScreen(assert, row, "percent left", parts.Number.Left, height, -93.867f);
            parts = HairlineAmmoLook.Parts(Magazine, 2, 0, 6, 0);
            ExpectScreen(assert, row, "unknown-size count right", parts.Number.Right, height, -10.667f);
        }

        // ---------------------------------------------------------------- HC2-5: texts

        private static void TextsCarryGhostZerosAndTheDimSign(Action<bool, string> assert)
        {
            const string row = "HC2-5";
            ExpectChars(assert, row, HairlineAmmoLook.WriteNumber(Buffer, 12), "<color=#FCFCFC38>0</color>12");
            ExpectChars(assert, row, HairlineAmmoLook.WriteNumber(Buffer, 0), "<color=#FCFCFC38>00</color>0");
            assert(HairlineAmmoLook.IsEmpty(Magazine, 0) && !HairlineAmmoLook.IsEmpty(Magazine, 1) && !HairlineAmmoLook.IsEmpty(Rev, 0),
                $"{row}: 0 loaded is a magazine's empty state, drawn Danger behind its ghost zeros; a meter at 0 is not.");
            ExpectChars(assert, row, HairlineAmmoLook.WriteReserve(Buffer, 48), "<color=#FCFCFC8C>+</color><color=#FCFCFC38>0</color>48");
            ExpectChars(assert, row, HairlineAmmoLook.WritePercent(Buffer, 62), "<color=#FCFCFC38>0</color>62%");
            ExpectChars(assert, row, HairlineAmmoLook.WritePercent(Buffer, 100), "100%");
            ExpectChars(assert, row, HairlineAmmoLook.WriteNumber(Buffer, 1000), "1000");
            ExpectChars(assert, row, HairlineAmmoLook.WriteReserve(Buffer, 1234), "<color=#FCFCFC8C>+</color>1234");
            ExpectChars(assert, row, HairlineAmmoLook.WriteSize(Buffer, 100), "/100");
            ExpectChars(assert, row, HairlineAmmoLook.WriteNumber(Buffer, -3), "<color=#FCFCFC38>00</color>0");

            // The tags carry Ink (#FCFCFC) at the ghost and InkDim alphas.
            int ghost = (int)Math.Round(HairlineAmmoLook.GhostAlpha * 255f);
            int dim = (int)Math.Round(HairlineAmmoLook.DimAlpha * 255f);
            assert(HairlineAmmoLook.GhostOpen == $"<color=#FCFCFC{ghost:X2}>",
                $"{row}: the ghost tag carries Ink at {HairlineAmmoLook.GhostAlpha} (got {HairlineAmmoLook.GhostOpen}).");
            assert(HairlineAmmoLook.DimOpen == $"<color=#FCFCFC{dim:X2}>",
                $"{row}: the sign's tag carries Ink at {HairlineAmmoLook.DimAlpha} (got {HairlineAmmoLook.DimOpen}).");

            int longest = HairlineAmmoLook.WriteReserve(Buffer, int.MaxValue);
            assert(longest <= HairlineAmmoLook.MaxTextChars,
                $"{row}: the widest reserve fits the text buffer ({longest} of {HairlineAmmoLook.MaxTextChars}).");
        }

        private static void WiderValuesMoveOnlyTheirNeighbours(Action<bool, string> assert)
        {
            const string row = "HC2-5";
            HairlineAmmoParts seventeen = HairlineAmmoLook.Parts(Magazine, 12, 17, 48, 0);
            HairlineAmmoParts hundred = HairlineAmmoLook.Parts(Magazine, 12, 100, 48, 0);
            assert(Near(seventeen.Number.Right - hundred.Number.Right, 8.4f),
                $"{row}: /100 moves the count 8.4 px left of /17 (got {seventeen.Number.Right - hundred.Number.Right}).");

            HairlineAmmoParts thousand = HairlineAmmoLook.Parts(Magazine, 1000, 17, 48, 0);
            assert(Near(thousand.Number.Right, seventeen.Number.Right) && Near(seventeen.Number.Left - thousand.Number.Left, 15.6f),
                $"{row}: 1000 loaded keeps the count's right edge and grows it 15.6 px left (right {thousand.Number.Right}, left {thousand.Number.Left}).");

            HairlineAmmoParts wide = HairlineAmmoLook.Parts(Magazine, 12, 17, 1234, 0);
            assert(Near(wide.Reserve.Left, -50f) && Near(wide.Ruler.Right, -56f),
                $"{row}: +1234 starts at -50 and the ruler ends 6 px left of it (reserve {wide.Reserve.Left}, ruler {wide.Ruler.Right}).");
            HairlineAmmoParts most = HairlineAmmoLook.Parts(Magazine, 12, 17, 999, 0);
            assert(Near(most.Ruler.Right, -48f) && Near(most.Ruler.Width, 120f),
                $"{row}: up to 999 in reserve the ruler is 120 px, ending at -48 (got {most.Ruler.Width}, end {most.Ruler.Right}).");
        }

        // ---------------------------------------------------------------- HC2-D: dashes

        private static void DashesFollowTheMagazine(Action<bool, string> assert)
        {
            const string row = "HC2-D";
            HairlineAmmoParts thirty = HairlineAmmoLook.Parts(Magazine, 30, 30, 0, 0);
            assert(thirty.DashCount == 30 && Near(thirty.DashGap, 1.5f) && Near(thirty.DashWidth, 74.5f / 30f),
                $"{row}: 30 dashes stand 1.5 apart, {74.5f / 30f:0.###} wide (got {thirty.DashCount}, gap {thirty.DashGap}, width {thirty.DashWidth}).");
            assert(Near(thirty.Dash(29).Right, -49f), $"{row}: the last dash ends at the end tick (got {thirty.Dash(29).Right}).");
            HairlineAmmoParts twenty = HairlineAmmoLook.Parts(Magazine, 20, 20, 0, 0);
            assert(Near(twenty.DashGap, 2f), $"{row}: up to 20 dashes stand 2 apart (got {twenty.DashGap}).");
            assert(HairlineAmmoLook.Parts(Magazine, 60, 60, 0, 0).DashCount == 30, $"{row}: a 60-round magazine draws 30 dashes.");

            ExpectLit(assert, row, 17, 17, 17);
            ExpectLit(assert, row, 7, 17, 7);
            ExpectLit(assert, row, 0, 17, 0);
            ExpectLit(assert, row, 20, 17, 17);
            ExpectLit(assert, row, 1, 60, 1);
            ExpectLit(assert, row, 30, 60, 15);
            ExpectLit(assert, row, 59, 60, 30);
            ExpectLit(assert, row, 60, 60, 30);
            ExpectLit(assert, row, int.MaxValue, 100, 30);
        }

        private static void MeterFillCoversTheEdgeDashInPart(Action<bool, string> assert)
        {
            const string row = "HC2-D (fill)";
            HairlineAmmoParts parts = HairlineAmmoLook.Parts(Rev, 0, 0, 0, 0);
            float fill = 0.62f;
            float[] expected = { 14f, 14f, 14f, 14f, 14f, 14f, 158f * 0.62f - 96f, 0f, 0f, 0f };
            for (int i = 0; i < parts.DashCount; i++)
            {
                float width = parts.FillWidth(i, fill);
                assert(Near(width, expected[i]), $"{row}: at 62% dash {i} is lit {expected[i]:0.###} px wide (got {width}).");
            }

            assert(Near(parts.FillWidth(9, 1f), 14f) && Near(parts.FillWidth(0, 0f), 0f),
                $"{row}: a full meter lights the last dash whole and an empty one none.");
        }

        // ---------------------------------------------------------------- HC2-6: low

        private static void LowStartsAtAQuarterOfTheMagazine(Action<bool, string> assert)
        {
            const string row = "HC2-6";
            for (int loaded = 1; loaded <= 4; loaded++)
                assert(HairlineAmmoLook.IsLow(Magazine, loaded, 17), $"{row}: {loaded} of 17 is low.");
            for (int loaded = 5; loaded <= 17; loaded++)
                assert(!HairlineAmmoLook.IsLow(Magazine, loaded, 17), $"{row}: {loaded} of 17 is not low.");
            assert(!HairlineAmmoLook.IsLow(Magazine, 0, 17) && HairlineAmmoLook.IsEmpty(Magazine, 0),
                $"{row}: 0 of 17 is empty, not low.");
            assert(!HairlineAmmoLook.IsLow(Magazine, 1, 0) && !HairlineAmmoLook.IsLow(Rev, 1, 17),
                $"{row}: an unknown size and a meter are never low.");
            assert(!HairlineAmmoLook.IsLow(Magazine, int.MaxValue, int.MaxValue),
                $"{row}: a full huge magazine does not overflow into low.");
        }

        private static void LowFadesBothWays(Action<bool, string> assert)
        {
            const string row = "HC2-6 (fade)";
            var motion = new HairlineAmmoMotion();
            motion.Feed(Magazine, 1, 5, 17, 0f);
            assert(Near(motion.LowAmount(0f), 0f) && !motion.IsAnimating(0f), $"{row}: 5 of 17 starts plain Ink, no fade.");

            motion.Feed(Magazine, 1, 4, 17, 1f);
            assert(Near(motion.LowAmount(1f), 0f) && Near(motion.LowAmount(1.1f), 0.5f) && Near(motion.LowAmount(1.2f), 1f),
                $"{row}: turning low fades Ink to Accent: 0 at the shot, half at 0.1 s, Accent at 0.2 s (got {motion.LowAmount(1f)}, {motion.LowAmount(1.1f)}, {motion.LowAmount(1.2f)}).");
            assert(Near(motion.LitAccent(1.1f), 0.5f) && motion.NumberAccent(1.1f) >= 0.5f,
                $"{row}: the lit dashes fade with the count (got {motion.LitAccent(1.1f)}).");
            assert(motion.IsAnimating(1.1f) && !motion.IsAnimating(1.25f), $"{row}: the fade runs 0.2 s.");

            motion.Feed(Magazine, 1, 3, 17, 1.3f);
            assert(Near(motion.LowAmount(1.3f), 1f) && Near(motion.LowAmount(1.4f), 1f), $"{row}: a further low round keeps Accent, no second fade.");

            motion.Feed(Magazine, 1, 17, 17, 2f);
            assert(Near(motion.LowAmount(2f), 1f) && Near(motion.LowAmount(2.1f), 0.5f) && Near(motion.LowAmount(2.2f), 0f),
                $"{row}: a reload fades back to Ink over 0.2 s (got {motion.LowAmount(2f)}, {motion.LowAmount(2.1f)}, {motion.LowAmount(2.2f)}).");

            motion.Feed(Magazine, 1, 4, 17, 3f);
            motion.Feed(Magazine, 1, 17, 17, 3.1f);
            assert(Near(motion.LowAmount(3.1f), 0.5f) && Near(motion.LowAmount(3.2f), 0.25f) && Near(motion.LowAmount(3.3f), 0f),
                $"{row}: a reload mid-fade turns around from where the color is (got {motion.LowAmount(3.1f)}, {motion.LowAmount(3.2f)}).");

            motion.Feed(Magazine, 2, 3, 17, 4f);
            assert(Near(motion.LowAmount(4f), 1f) && !motion.IsAnimating(4f), $"{row}: drawing a low weapon snaps to Accent.");
            motion.Feed(None, 0, 0, 0, 5f);
            motion.Feed(Magazine, 2, 3, 17, 5.1f);
            assert(Near(motion.LowAmount(5.1f), 1f) && !motion.IsAnimating(5.1f), $"{row}: the first value after a clear snaps.");
            motion.Reset();
            motion.Feed(Magazine, 2, 3, 17, 6f);
            assert(Near(motion.LowAmount(6f), 1f) && !motion.IsAnimating(6f), $"{row}: the first value snaps.");
        }

        // ---------------------------------------------------------------- HC2-F: the shot flash

        private static void OnlyAShotFlashes(Action<bool, string> assert)
        {
            const string row = "HC2-F";
            assert(HairlineAmmoLook.IsShot(true, Magazine, 1, 8, Magazine, 1, 7), $"{row}: 8 to 7 on one weapon is a shot.");
            assert(!HairlineAmmoLook.IsShot(true, Magazine, 1, 8, Magazine, 2, 2), $"{row}: switching from a weapon at 8 to another at 2 is not.");
            assert(!HairlineAmmoLook.IsShot(true, Magazine, 1, 7, Magazine, 1, 17), $"{row}: a reload is not.");
            assert(!HairlineAmmoLook.IsShot(false, None, 0, 0, Magazine, 1, 7), $"{row}: the first value is not.");
            assert(!HairlineAmmoLook.IsShot(true, Rev, 1, 8, Magazine, 1, 7), $"{row}: a change of kind is not.");

            var motion = new HairlineAmmoMotion();
            motion.Feed(Magazine, 1, 8, 17, 0f);
            assert(Near(motion.FlashAmount(0f), 0f), $"{row}: the first value does not flash.");
            motion.Feed(Magazine, 1, 7, 17, 1f);
            assert(Near(motion.FlashAmount(1f), 1f) && Near(motion.FlashAmount(1.075f), 0.5f) && Near(motion.FlashAmount(1.15f), 0f),
                $"{row}: a shot flashes the count for 0.15 s (got {motion.FlashAmount(1f)}, {motion.FlashAmount(1.075f)}, {motion.FlashAmount(1.15f)}).");
            assert(Near(motion.NumberAccent(1f), 1f), $"{row}: the flash draws the count Accent.");
            assert(Near(motion.SpentAlpha(7, 1f), 1f) && Near(motion.SpentAlpha(7, 1.075f), 0.5f) && Near(motion.SpentAlpha(7, 1.15f), 0f),
                $"{row}: the spent dash fades out over 0.15 s (got {motion.SpentAlpha(7, 1f)}, {motion.SpentAlpha(7, 1.075f)}).");
            assert(Near(motion.SpentAlpha(6, 1f), 0f) && Near(motion.SpentAlpha(8, 1f), 0f), $"{row}: only the spent dash fades.");
            assert(motion.IsAnimating(1.1f) && !motion.IsAnimating(1.16f), $"{row}: the flash runs 0.15 s.");

            motion.Feed(Magazine, 2, 2, 17, 2f);
            assert(Near(motion.FlashAmount(2f), 0f) && Near(motion.SpentAlpha(2, 2f), 0f) && Near(motion.SpentAlpha(7, 2f), 0f),
                $"{row}: switching from a weapon at 8 to another at 2 does not flash.");
            motion.Feed(Magazine, 2, 17, 17, 3f);
            assert(Near(motion.FlashAmount(3f), 0f), $"{row}: a reload does not flash.");
            motion.Feed(None, 0, 0, 0, 4f);
            motion.Feed(Magazine, 2, 16, 17, 4.1f);
            assert(Near(motion.FlashAmount(4.1f), 0f), $"{row}: the value after a clear does not flash.");

            // The host was hidden and shown again: the readings in between were never seen.
            motion.Feed(Magazine, 2, 8, 17, 4.5f);
            motion.Reset();
            motion.Feed(Magazine, 2, 7, 17, 4.6f);
            assert(Near(motion.FlashAmount(4.6f), 0f) && Near(motion.SpentAlpha(7, 4.6f), 0f) && !motion.IsAnimating(4.6f),
                $"{row}: a reset then a lower count on the same weapon does not flash.");
            motion.Feed(Magazine, 2, 5, 17, 4.7f);
            motion.Reset();
            motion.Feed(Magazine, 2, 4, 17, 4.8f);
            assert(Near(motion.LowAmount(4.8f), 1f) && !motion.IsAnimating(4.8f),
                $"{row}: a reset then a low count on the same weapon snaps to Accent, no fade from the stale reading.");

            motion.Feed(Magazine, 2, 16, 17, 4.9f);
            motion.Feed(Magazine, 2, 15, 17, 5f);
            assert(Near(motion.SpentAlpha(15, 5f), 1f), $"{row}: 16 to 15 is a shot that fades dash 15.");
            motion.Feed(Magazine, 2, 17, 17, 5.05f);
            assert(Near(motion.SpentAlpha(15, 5.05f), 0f), $"{row}: a reload mid-flash relights the spent dash at once.");

            motion.Reset();
            motion.Feed(Magazine, 3, 30, 60, 6f);
            motion.Feed(Magazine, 3, 27, 60, 7f);
            assert(Near(motion.SpentAlpha(14, 7f), 1f) && Near(motion.SpentAlpha(13, 7f), 0f),
                $"{row}: past 30 rounds the dash that goes dark is the one that fades (15 lit to 14).");
        }

        private static void LowKeepsTheCountAccentThroughAShot(Action<bool, string> assert)
        {
            const string row = "HC2-F (low)";
            var motion = new HairlineAmmoMotion();
            motion.Feed(Magazine, 1, 4, 17, 0f);
            motion.Feed(Magazine, 1, 3, 17, 1f);
            assert(Near(motion.NumberAccent(1f), 1f) && Near(motion.NumberAccent(1.075f), 1f) && Near(motion.NumberAccent(1.5f), 1f),
                $"{row}: while low the count stays Accent through a shot and after it (got {motion.NumberAccent(1.075f)}, {motion.NumberAccent(1.5f)}).");
            assert(Near(motion.SpentAlpha(3, 1f), 1f), $"{row}: the spent dash still fades.");
        }

        // ---------------------------------------------------------------- HC2-C: corner marks

        private static void CornerMarksCloseTheEnvelope(Action<bool, string> assert)
        {
            const string row = "HC2-C";
            assert(HairlineAmmoLook.OpeningMarkSlice(true) == HairlineAmmoSlice.Throwable,
                $"{row}: the opening mark sits in the throwable slice while it shows.");
            assert(HairlineAmmoLook.OpeningMarkSlice(false) == HairlineAmmoSlice.Ammo,
                $"{row}: without the throwable row the opening mark sits in the ammo slice.");
            assert(HairlineAmmoLook.ClosingMarkSlice(true) == HairlineAmmoSlice.Ammo,
                $"{row}: the closing mark sits in the ammo slice while it shows.");
            assert(HairlineAmmoLook.ClosingMarkSlice(false) == HairlineAmmoSlice.Throwable,
                $"{row}: without the ammo row the closing mark sits in the throwable slice.");
            assert(HairlineAmmoLook.CornerArmPx == 8f && HairlineAmmoLook.CornerStrokePx == 1.5f,
                $"{row}: the marks' arms are 8 px of a 1.5 px stroke.");
        }

        // ---------------------------------------------------------------- helpers

        private static readonly char[] Buffer = new char[HairlineAmmoLook.MaxTextChars];

        private static void ExpectText(Action<bool, string> assert, string row, string part, in HairlineAmmoText text,
            bool shown, float left, float right, float baseline, float size)
        {
            bool ok = text.Shown == shown && Near(text.Left, left) && Near(text.Right, right) && Near(text.Baseline, baseline) && Near(text.Size, size);
            assert(ok, $"{row}: the {part} is {(shown ? "shown" : "hidden")} at x {left}..{right}, baseline {baseline}, {size} px " +
                $"(got {(text.Shown ? "shown" : "hidden")} at x {text.Left}..{text.Right}, baseline {text.Baseline}, {text.Size} px).");
        }

        private static void ExpectBox(Action<bool, string> assert, string row, string part, in HairlineAmmoBox box,
            float left, float right, float bottom, float top)
        {
            bool ok = Near(box.Left, left) && Near(box.Right, right) && Near(box.Bottom, bottom) && Near(box.Top, top);
            assert(ok, $"{row}: the {part} spans x {left}..{right}, y {bottom}..{top} " +
                $"(got x {box.Left}..{box.Right}, y {box.Bottom}..{box.Top}).");
        }

        private static void ExpectScreen(Action<bool, string> assert, string row, string part, float px, float height, float expected)
        {
            float actual = HairlineAmmoLook.ScreenPx(px, height);
            assert(Near(actual, expected), $"{row}: the {part} is {expected:0.###} screen px (got {actual}).");
        }

        private static void ExpectChars(Action<bool, string> assert, string row, int length, string expected)
        {
            string actual = new string(Buffer, 0, length);
            assert(actual == expected, $"{row}: expected '{expected}' (got '{actual}').");
        }

        private static void ExpectLit(Action<bool, string> assert, string row, int magazine, int size, int expected)
        {
            int actual = HairlineAmmoLook.LitDashes(Magazine, magazine, size);
            assert(actual == expected, $"{row}: {magazine} of {size} lights {expected} dashes (got {actual}).");
        }

        private static bool Near(float actual, float expected) => Math.Abs(actual - expected) <= Tolerance;
    }
}
