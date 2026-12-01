using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Hairline;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 H4: the Hairline contract card and escalation belt. Drives the production
    /// <see cref="HudStockRestoreLedger"/> (what Dispose hands back to Contracted) and
    /// <see cref="HairlineContractLook"/> (tint and tag-color mapping and the card's inks), both linked. The Unity
    /// attachments themselves need the engine and are not run here.
    /// </summary>
    internal static class HairlineContractRows
    {
        private const float Tolerance = 1e-4f;

        // Distinct from every palette color, so a mapping that keeps the stock color cannot pass.
        private static readonly HairlineContractInks Inks = new HairlineContractInks(
            text: new Color(0.91f, 0.83f, 0.72f, 1f),
            dim: new Color(0.31f, 0.42f, 0.53f, 0.55f),
            danger: new Color(0.62f, 0.05f, 0.33f, 1f),
            warning: new Color(0.12f, 0.71f, 0.93f, 1f));

        internal static void Run(Action<bool, string> assert)
        {
            LedgerRestoresWhatTheConsumerLastSet(assert);
            TintsMapIntoHairline(assert);
            TagColorsRewriteIntoHairline(assert);
            CardInksAreFullWhite(assert);
            HairlineCardDrawsAtFullAlphaAndHandsBack(assert);
        }

        // ---------------------------------------------------------------- H4-U1

        private static void LedgerRestoresWhatTheConsumerLastSet(Action<bool, string> assert)
        {
            var ledger = new HudStockRestoreLedger();
            var box = new Box(1);
            Track(ledger, box, stock => 5);
            ledger.RestoreAll();
            assert(box.Value == 1, $"H4-U1: Dispose must put the stock value back (expected 1, got {box.Value}).");

            ledger = new HudStockRestoreLedger();
            box = new Box(1);
            Track(ledger, box, stock => stock * 10);
            box.Value = 2;
            Track(ledger, box, stock => stock * 10);
            assert(box.Value == 20,
                $"H4-U1: a consumer write between applies must become the new stock the theme derives from (expected 20, got {box.Value}).");
            box.Value = 3;
            ledger.ReapplyAll();
            assert(box.Value == 30,
                $"H4-U1: a refresh must re-derive from a consumer rewrite (expected 30, got {box.Value}).");
            ledger.RestoreAll();
            assert(box.Value == 3,
                $"H4-U1: Dispose must restore the consumer's latest value, not the one seen at attach (expected 3, got {box.Value}).");

            ledger = new HudStockRestoreLedger();
            box = new Box(1);
            Track(ledger, box, stock => 5);
            box.Value = 7;
            ledger.RestoreAll();
            assert(box.Value == 7,
                $"H4-U1: a consumer write after the theme's last write must survive Dispose (expected 7, got {box.Value}).");

            ledger = new HudStockRestoreLedger();
            var order = new List<string>();
            var first = new Box(1);
            var second = new Box(2);
            Track(ledger, first, stock => 10, () => order.Add("first"));
            Track(ledger, second, stock => 20, () => order.Add("second"));
            order.Clear();
            ledger.RestoreAll();
            assert(order.Count == 2 && order[0] == "second" && order[1] == "first",
                $"H4-U1: restore must run newest entry first (got {string.Join(", ", order)}).");

            ledger = new HudStockRestoreLedger();
            box = new Box(1);
            Track(ledger, box, stock => 5);
            box.Alive = false;
            int failures = ledger.RestoreAll();
            assert(box.Value == 5 && failures == 0,
                $"H4-U1: a destroyed target must be skipped without a write or a failure (value {box.Value}, failures {failures}).");

            ledger = new HudStockRestoreLedger();
            box = new Box(1);
            Track(ledger, box, stock => 5);
            ledger.RestoreAll();
            box.Value = 5;
            ledger.RestoreAll();
            assert(box.Value == 5,
                $"H4-U1: a second restore must do nothing, even where the value matches the old theme write (got {box.Value}).");

            ledger = new HudStockRestoreLedger();
            var throwing = new Box(1);
            box = new Box(1);
            Track(ledger, box, stock => 5);
            Track(ledger, throwing, stock => 5);
            throwing.ThrowOnWrite = true;
            failures = ledger.RestoreAll();
            assert(failures == 1 && box.Value == 1,
                $"H4-U1: one entry that throws must be counted and must not stop the others (failures {failures}, other value {box.Value}).");

            // TMP's alpha rewrites only color.a of the themed tint: restore must hand back the stock RGB.
            ledger = new HudStockRestoreLedger();
            UiPalette palette = UiPalette.For(UiColorTheme.Vanilla);
            Color stockTint = palette.Accent;
            Color tint = stockTint;
            TrackTint(ledger, () => tint, value => tint = value, palette);
            tint.a = 0.4f;
            ledger.RestoreAll();
            Color expectedTint = UiPalette.WithAlpha(stockTint, 0.4f);
            assert(SameRgba(tint, expectedTint),
                $"H4-U1: an alpha-only consumer write must restore the stock RGB with the new alpha (expected {Describe(expectedTint)}, got {Describe(tint)}).");

            ledger = new HudStockRestoreLedger();
            tint = stockTint;
            TrackTint(ledger, () => tint, value => tint = value, palette);
            tint = palette.Danger;
            ledger.RestoreAll();
            assert(SameRgba(tint, palette.Danger),
                $"H4-U1: a full consumer recolor of a themed tint must survive Dispose (expected {Describe(palette.Danger)}, got {Describe(tint)}).");
        }

        // ---------------------------------------------------------------- H4-U2

        private static void TintsMapIntoHairline(Action<bool, string> assert)
        {
            UiPalette palette = UiPalette.For(UiColorTheme.Vanilla);

            Color warning = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Warning, 0.6f), palette, Inks);
            Color expectedWarning = UiPalette.WithAlpha(Inks.Warning, 0.6f);
            assert(SameRgba(warning, expectedWarning),
                $"H4-U2: the palette's Warning must map to the Warning ink, keeping the stock alpha (expected {Describe(expectedWarning)}, got {Describe(warning)}).");

            Color danger = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Danger, 0.8f), palette, Inks);
            Color expectedDanger = UiPalette.WithAlpha(Inks.Danger, 0.8f);
            assert(SameRgba(danger, expectedDanger),
                $"H4-U2: the palette's Danger must map to the Danger ink, keeping the stock alpha (expected {Describe(expectedDanger)}, got {Describe(danger)}).");

            Color dim = HairlineContractLook.MapTint(palette.Dim, palette, Inks);
            Color expectedDim = UiPalette.WithAlpha(Inks.Dim, palette.Dim.a * Inks.Dim.a);
            assert(SameRgba(dim, expectedDim),
                $"H4-U2: the palette's Dim must map to the Dim ink with the alphas multiplied (expected {Describe(expectedDim)}, got {Describe(dim)}).");

            Color accent = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Accent, 0.5f), palette, Inks);
            Color expectedText = UiPalette.WithAlpha(Inks.Text, 0.5f);
            assert(SameRgba(accent, expectedText),
                $"H4-U2: an accent tint must map to the Text ink, keeping the stock alpha (expected {Describe(expectedText)}, got {Describe(accent)}).");

            // TMP's alpha writes only the alpha of the themed color: the stock RGB must survive it.
            Color stock = palette.Accent;
            Color written = HairlineContractLook.MapTint(stock, palette, Inks);
            Color adopted = HairlineContractLook.AdoptTint(stock, UiPalette.WithAlpha(written, 0f), written);
            assert(SameRgba(adopted, UiPalette.WithAlpha(stock, 0f)),
                $"H4-U2: an alpha-only consumer write must keep the stock color with the new alpha (got {Describe(adopted)}).");
            adopted = HairlineContractLook.AdoptTint(stock, palette.Danger, written);
            assert(SameRgba(adopted, palette.Danger),
                $"H4-U2: a full consumer recolor must become the stock (got {Describe(adopted)}).");
        }

        // ---------------------------------------------------------------- H4-U6

        private static void TagColorsRewriteIntoHairline(Action<bool, string> assert)
        {
            // Contracted's <color> tags are the palette as ColorUtility hex (#RRGGBBAA), i.e. quantized to bytes.
            UiPalette palette = UiPalette.For(UiColorTheme.Vanilla);
            var scratch = new StringBuilder();

            // A Contracted objective row: the checkbox marker hidden by <alpha=#00>, the phrase in a tag color.
            const string Row = "<indent=32><pos=0><alpha=#00>[ ]<alpha=#FF><pos=32><color={0}>Kill the {1}</color></indent>";
            Color32 dangerTag = WithAlpha32(To32(palette.Danger), 200);
            Color32 accentTag = WithAlpha32(To32(palette.Accent), 128);
            string danger = HairlineContractLook.RewriteColorTags(
                string.Format(Row, Hex(dangerTag), "<color=" + Hex(accentTag) + ">target</color>"), palette, Inks, scratch);
            string expectedDanger = string.Format(Row, Hex(Ink(Inks.Danger, dangerTag.a)),
                "<color=" + Hex(Ink(Inks.Text, accentTag.a)) + ">target</color>");
            assert(danger == expectedDanger,
                $"H4-U6: a Danger tag must take the Danger ink and any other (accent) the Text ink, each keeping the tag alpha, with the rest of the row as it was (expected {expectedDanger}, got {danger}).");

            // Six digits in lower case: the alpha counts as FF, so the Dim ink keeps its own.
            Color32 dimTag = To32(palette.Dim);
            string dim = HairlineContractLook.RewriteColorTags(
                $"<color=#{dimTag.r:x2}{dimTag.g:x2}{dimTag.b:x2}>Voided</color>", palette, Inks, scratch);
            string expectedDim = "<color=" + Hex(Ink(Inks.Dim, 255)) + ">Voided</color>";
            assert(dim == expectedDim,
                $"H4-U6: a six-digit Dim tag must take the Dim ink at the ink's alpha (expected {expectedDim}, got {dim}).");

            string dimAlpha = HairlineContractLook.RewriteColorTags("<color=" + Hex(dimTag) + ">Voided</color>", palette, Inks, scratch);
            string expectedDimAlpha = "<color=" + Hex(Ink(Inks.Dim, dimTag.a)) + ">Voided</color>";
            assert(dimAlpha == expectedDimAlpha,
                $"H4-U6: an eight-digit Dim tag must take the Dim ink with the alphas multiplied (expected {expectedDimAlpha}, got {dimAlpha}).");

            string warning = HairlineContractLook.RewriteColorTags("<COLOR=" + Hex(To32(palette.Warning)) + ">Low power</COLOR>", palette, Inks, scratch);
            string expectedWarning = "<COLOR=" + Hex(Ink(Inks.Warning, 255)) + ">Low power</COLOR>";
            assert(warning == expectedWarning,
                $"H4-U6: a Warning tag must take the Warning ink (expected {expectedWarning}, got {warning}).");

            // Nothing to rewrite: TMP's other tags, color tags that are not a 6- or 8-digit hex color (or a
            // tag name TMP does not read), and a tag already in an ink all come back as the same instance.
            string plain = "Plain row";
            assert(ReferenceEquals(HairlineContractLook.RewriteColorTags(plain, palette, Inks, scratch), plain),
                "H4-U6: untagged text must come back as the same instance.");
            string danger6 = Hex(dangerTag).Substring(0, 7);
            string untouched = "<alpha=#00>[ ]<alpha=#FF><color=red>a</color><color=#12345>b</color><color=#GG0000>c</color>"
                + "<color=" + danger6 + "0>d</color><Color=" + danger6 + ">e</color><color=" + danger6 + " f"
                + "<color=" + Hex(Ink(Inks.Text, 255)) + ">g</color>";
            string kept = HairlineContractLook.RewriteColorTags(untouched, palette, Inks, scratch);
            assert(ReferenceEquals(kept, untouched),
                $"H4-U6: text whose tags need no rewrite must come back as the same instance, unchanged (got {kept}).");
        }

        // ---------------------------------------------------------------- H4-U7

        // #1523 G2 amendment 16: Hairline's card ink set is full white; stock alpha is the only reduction left.
        private static void CardInksAreFullWhite(Action<bool, string> assert)
        {
            UiPalette palette = UiPalette.For(UiColorTheme.Vanilla);
            HairlineContractInks card = HairlineContractLook.WhiteInks(Color.white);

            Color warning = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Warning, 0.6f), palette, card);
            Color danger = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Danger, 0.8f), palette, card);
            Color dim = HairlineContractLook.MapTint(palette.Dim, palette, card);
            Color plain = HairlineContractLook.MapTint(UiPalette.WithAlpha(palette.Accent, 0.5f), palette, card);
            assert(SameRgba(warning, new Color(1f, 1f, 1f, 0.6f)) && SameRgba(danger, new Color(1f, 1f, 1f, 0.8f))
                    && SameRgba(plain, new Color(1f, 1f, 1f, 0.5f)),
                $"H4-U7: a stock Warning, Danger or plain tint must draw white with its stock alpha (got {Describe(warning)}, {Describe(danger)}, {Describe(plain)}).");
            assert(SameRgba(dim, new Color(1f, 1f, 1f, palette.Dim.a)),
                $"H4-U7: a stock Dim tint must draw white at its stock alpha, with no further Dim reduction (expected alpha {palette.Dim.a:0.###}, got {Describe(dim)}).");

            assert(SameRgba(card.Rule, Color.white),
                $"H4-U7: the card's frame and rule ink must be white at alpha 1, with no rule reduction (got {Describe(card.Rule)}).");

            var scratch = new StringBuilder();
            Color32 dangerTag = WithAlpha32(To32(palette.Danger), 200);
            Color32 dimTag = To32(palette.Dim);
            Color32 warningTag = To32(palette.Warning);
            Color32 accentTag = WithAlpha32(To32(palette.Accent), 128);
            string rewritten = HairlineContractLook.RewriteColorTags(
                $"<color={Hex(dangerTag)}>a</color><color=#{dimTag.r:x2}{dimTag.g:x2}{dimTag.b:x2}>b</color>"
                + $"<COLOR={Hex(warningTag)}>c</COLOR><color={Hex(accentTag)}>d</color>",
                palette, card, scratch);
            const string expected = "<color=#FFFFFFC8>a</color><color=#FFFFFFFF>b</color><COLOR=#FFFFFFFF>c</COLOR><color=#FFFFFF80>d</color>";
            assert(rewritten == expected,
                $"H4-U7: warning, danger, dim and plain color tags must all render #FFFFFF with the tag alpha kept (expected {expected}, got {rewritten}).");
        }

        // ---------------------------------------------------------------- S6-U1

        // #1523 S6: Hairline's card draws at effective alpha 1 under vanilla's 0.7 HUD group; Vanilla gets Contracted's value back.
        private static void HairlineCardDrawsAtFullAlphaAndHandsBack(Action<bool, string> assert)
        {
            var vanillaHud = new FakeGroup(0.7f, null);
            var contractHud = new FakeGroup(1f, vanillaHud);

            assert(Near(contractHud.EffectiveAlpha(), 0.7f),
                $"S6-U1: without Hairline the card must draw at the vanilla HUD's 0.7 (got {contractHud.EffectiveAlpha():0.###}).");

            var ledger = new HudStockRestoreLedger();
            Track(ledger, contractHud);
            assert(Near(contractHud.EffectiveAlpha(), 1f),
                $"S6-U1: Hairline card effective alpha must be 1 under the 0.7 HUD group (got {contractHud.EffectiveAlpha():0.###}).");

            contractHud.Alpha = 0.5f;
            assert(Near(contractHud.EffectiveAlpha(), 0.5f),
                $"S6-U1: the card's own fade must still apply on top of full alpha (expected 0.5, got {contractHud.EffectiveAlpha():0.###}).");
            contractHud.Alpha = 1f;

            contractHud.IgnoreParentGroups = false;
            assert(Near(contractHud.EffectiveAlpha(), 0.7f),
                "S6-U1: setup: Contracted rewriting the flag must bring the 0.7 back until the next refresh.");
            ledger.ReapplyAll();
            assert(Near(contractHud.EffectiveAlpha(), 1f),
                $"S6-U1: a refresh after Contracted rewrote the flag must restore full alpha (got {contractHud.EffectiveAlpha():0.###}).");

            int failures = ledger.RestoreAll();
            assert(failures == 0 && !contractHud.IgnoreParentGroups && Near(contractHud.EffectiveAlpha(), 0.7f),
                $"S6-U1: handback to Vanilla must restore Contracted's flag (false) and the 0.7 (flag {contractHud.IgnoreParentGroups}, alpha {contractHud.EffectiveAlpha():0.###}, failures {failures}).");

            var already = new FakeGroup(1f, vanillaHud) { IgnoreParentGroups = true };
            ledger = new HudStockRestoreLedger();
            Track(ledger, already);
            ledger.RestoreAll();
            assert(already.IgnoreParentGroups,
                "S6-U1: a group Contracted already had ignoring its parents must keep doing so after handback.");
        }

        // ---------------------------------------------------------------- plumbing

        private static void Track(HudStockRestoreLedger ledger, Box box, Func<int, int> fromStock, Action onWrite = null)
        {
            ledger.Apply(box, "value",
                () => box.Value,
                value =>
                {
                    if (box.ThrowOnWrite)
                        throw new InvalidOperationException("write failed");
                    box.Value = value;
                    onWrite?.Invoke();
                },
                fromStock,
                () => box.Alive);
        }

        private static void TrackTint(HudStockRestoreLedger ledger, Func<Color> read, Action<Color> write, UiPalette palette)
        {
            ledger.Apply(palette, "color",
                read,
                write,
                stock => HairlineContractLook.MapTint(stock, palette, Inks),
                () => true,
                HairlineContractLook.AdoptTint);
        }

        private static void Track(HudStockRestoreLedger ledger, FakeGroup group)
        {
            HairlineContractLook.TrackIgnoreParentGroups(ledger, group,
                () => group.IgnoreParentGroups,
                value => group.IgnoreParentGroups = value,
                () => true);
        }

        private static bool Near(float a, float b, float tolerance = Tolerance) => MathF.Abs(a - b) <= tolerance;

        /// <summary>One CanvasGroup: its alpha, its <c>ignoreParentGroups</c> and the group above it.</summary>
        private sealed class FakeGroup
        {
            internal FakeGroup(float alpha, FakeGroup parent)
            {
                Alpha = alpha;
                Parent = parent;
            }

            internal float Alpha;
            internal bool IgnoreParentGroups;
            internal readonly FakeGroup Parent;

            // Unity's rule: alphas multiply from the leaf upward, and the walk ends after the first group that ignores its parents.
            internal float EffectiveAlpha()
            {
                float alpha = 1f;
                for (FakeGroup group = this; group != null; group = group.Parent)
                {
                    alpha *= group.Alpha;
                    if (group.IgnoreParentGroups)
                        break;
                }

                return alpha;
            }
        }

        private static bool SameRgba(Color a, Color b) =>
            MathF.Abs(a.r - b.r) < Tolerance && MathF.Abs(a.g - b.g) < Tolerance
            && MathF.Abs(a.b - b.b) < Tolerance && MathF.Abs(a.a - b.a) < Tolerance;

        private static string Describe(Color c) => $"({c.r:0.###}, {c.g:0.###}, {c.b:0.###}, {c.a:0.###})";

        private static Color32 To32(Color c) => new Color32(Byte(c.r), Byte(c.g), Byte(c.b), Byte(c.a));

        private static byte Byte(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);

        private static Color32 WithAlpha32(Color32 c, byte alpha) => new Color32(c.r, c.g, c.b, alpha);

        // An ink as a rewritten tag holds it: the tag's alpha times the ink's.
        private static Color32 Ink(Color ink, byte tagAlpha) => To32(UiPalette.WithAlpha(ink, tagAlpha / 255f * ink.a));

        private static string Hex(Color32 c) => $"#{c.r:X2}{c.g:X2}{c.b:X2}{c.a:X2}";

        /// <summary>One consumer property: a value, a destroyed flag and a failing setter.</summary>
        private sealed class Box
        {
            internal Box(int value)
            {
                Value = value;
            }

            internal int Value;
            internal bool Alive = true;
            internal bool ThrowOnWrite;
        }
    }
}
