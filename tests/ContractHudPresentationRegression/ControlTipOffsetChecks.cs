using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;

// #1614 D6. Without Y4NGZUI, Contracted only moves the stock control tips down below its card and hands
// them back: no flattening, no size or tilt change. VanillaControlTipOffset is linked into this headless
// fixture; the Unity measurement driver (ContractHUDManager.ControlTipOffset.cs) stays game-only.
internal static class ControlTipOffsetChecks
{
    // Each stock line with its own place, size, tilt and enabled state, so a write to any of them shows.
    private static readonly Vector2[] Stock = { new Vector2(-14f, -32f), new Vector2(-9f, -59f), new Vector2(-4f, -86f) };
    private static readonly float[] FontSizes = { 19f, 17.5f, 16f };
    private static readonly Quaternion[] Tilts =
    {
        new Quaternion(0f, 0f, .021f, .9998f), new Quaternion(0f, 0f, .043f, .9991f), new Quaternion(.01f, 0f, .065f, .99784f)
    };
    private static readonly bool[] Enabled = { true, false, true };
    private static readonly string[] Texts = { "Drop item : [G]", string.Empty, "Scan : [RMB]" };
    private static readonly Vector3[] Scales = { new Vector3(.9f, 1.1f, 1f), new Vector3(1.25f, .75f, 1f), new Vector3(.8f, .8f, 1.5f) };
    private static readonly Color[] Colors = { new Color(.9f, .4f, .2f), new Color(.1f, .7f, .3f), new Color(.3f, .2f, .8f) };
    private static readonly float[] Alphas = { .85f, .4f, .65f };

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < .0001f;

    private static TextMeshProUGUI[] StockLines()
    {
        var lines = new TextMeshProUGUI[Stock.Length];
        for (int i = 0; i < lines.Length; i++)
            lines[i] = StockLine(i, Stock[i]);
        return lines;
    }

    private static TextMeshProUGUI StockLine(int style, Vector2 position)
    {
        TextMeshProUGUI line = new GameObject("ControlTip" + style).AddComponent<TextMeshProUGUI>();
        line.rectTransform.anchoredPosition = position;
        line.rectTransform.localRotation = Tilts[style];
        line.rectTransform.localScale = Scales[style];
        line.color = Colors[style];
        line.alpha = Alphas[style];
        line.fontSize = FontSizes[style];
        line.enabled = Enabled[style];
        line.text = Texts[style];
        return line;
    }

    // Line i sits at its stock place moved down by shift.
    private static bool LineAt(TextMeshProUGUI line, Vector2 stock, float shift)
    {
        Vector2 position = line.rectTransform.anchoredPosition;
        return Near(position.x, stock.x) && Near(position.y, stock.y - shift);
    }

    private static bool At(TextMeshProUGUI[] lines, float shift)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            if (!LineAt(lines[i], Stock[i], shift))
                return false;
        }
        return true;
    }

    // Every line but the skipped one sits at its stock place moved down by shift.
    private static bool AtExcept(TextMeshProUGUI[] lines, int skip, float shift)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            if (i != skip && !LineAt(lines[i], Stock[i], shift))
                return false;
        }
        return true;
    }

    // Size, tilt, scale, colour, alpha, enabled state and text exactly as the game left them.
    private static bool StyleUntouched(TextMeshProUGUI[] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            Vector3 scale = lines[i].rectTransform.localScale;
            Color color = lines[i].color;
            if (lines[i].fontSize != FontSizes[i] || lines[i].rectTransform.localRotation != Tilts[i]
                || lines[i].enabled != Enabled[i] || lines[i].text != Texts[i]
                || scale.x != Scales[i].x || scale.y != Scales[i].y || scale.z != Scales[i].z
                || color.r != Colors[i].r || color.g != Colors[i].g || color.b != Colors[i].b || color.a != Alphas[i]
                || lines[i].alpha != Alphas[i])
                return false;
        }
        return true;
    }

    internal static void Run(Action<bool, string> check)
    {
        check(VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: false, cardShowing: true, reservedTop: 240f),
            "CT1: without Y4NGZUI a showing card that holds room engages the offset");
        check(!VanillaControlTipOffset.ShouldEngage(uiPresent: true, hostTornDown: false, cardShowing: true, reservedTop: 240f)
            && !VanillaControlTipOffset.ShouldEngage(uiPresent: true, hostTornDown: false, cardShowing: false, reservedTop: 240f)
            && !VanillaControlTipOffset.ShouldEngage(uiPresent: true, hostTornDown: false, cardShowing: true, reservedTop: 0f)
            && !VanillaControlTipOffset.ShouldEngage(uiPresent: true, hostTornDown: false, cardShowing: false, reservedTop: 0f),
            "CT1: with Y4NGZUI installed the offset never engages; its overlay owns the tips");
        check(!VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: false, cardShowing: false, reservedTop: 240f)
            && !VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: false, cardShowing: true, reservedTop: 0f)
            && !VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: false, cardShowing: false, reservedTop: 0f),
            "CT1: a hidden card, or a card that holds no room (Never mode, hidden HUD), leaves the tips alone");
        check(!VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: true, cardShowing: true, reservedTop: 240f),
            "CT1: a torn-down host never engages, even without Y4NGZUI, with the card showing and room held");

        TextMeshProUGUI[] lines = StockLines();
        var offset = new VanillaControlTipOffset();
        offset.Apply(lines, 40f);
        check(offset.IsEngaged && At(lines, 40f) && StyleUntouched(lines),
            "CT2: Apply moves each line to its own stock y minus the shift; x, size, tilt, enabled and text stay the game's");

        offset.Apply(lines, 40f);
        check(At(lines, 40f) && StyleUntouched(lines),
            "CT3: the same shift applied again leaves every line where it was");
        offset.Apply(lines, 25f);
        check(At(lines, 25f) && StyleUntouched(lines),
            "CT3: a smaller shift after a larger one measures from the stock place, never from the moved one");

        offset.Apply(lines, 0f);
        check(!offset.IsEngaged && At(lines, 0f) && StyleUntouched(lines),
            "CT4: a card that stops holding room (shift 0) hands every line its stock place back");
        offset.Apply(lines, 33f);
        offset.Restore();
        check(!offset.IsEngaged && At(lines, 0f) && StyleUntouched(lines),
            "CT4: Restore (card hidden, HUD manager gone, teardown) hands every line its stock place back");
        offset.Restore();
        check(At(lines, 0f), "CT4: a second Restore changes nothing");

        // A rebuilt HUD: a new line array, with one old line already destroyed with its HUD.
        offset.Apply(lines, 30f);
        UnityEngine.Object.DestroyImmediate(lines[1].gameObject);
        var rebuilt = new TextMeshProUGUI[Stock.Length];
        for (int i = 0; i < rebuilt.Length; i++)
            rebuilt[i] = StockLine(i, new Vector2(Stock[i].x, Stock[i].y - 100f));
        offset.Apply(rebuilt, 30f);
        check(LineAt(lines[0], Stock[0], 0f) && LineAt(lines[2], Stock[2], 0f),
            "CT5: a new line array hands the old live lines their stock places back, skipping a destroyed one");
        bool fromOwnStock = true;
        for (int i = 0; i < rebuilt.Length; i++)
            fromOwnStock &= LineAt(rebuilt[i], new Vector2(Stock[i].x, Stock[i].y - 100f), 30f);
        check(fromOwnStock, "CT5: the new lines move from their own stock places");
        offset.Restore();

        // The same array with one line replaced in place.
        TextMeshProUGUI[] swapped = StockLines();
        offset.Apply(swapped, 20f);
        TextMeshProUGUI replaced = swapped[2];
        swapped[2] = StockLine(2, new Vector2(-4f, -120f));
        offset.Apply(swapped, 20f);
        check(LineAt(replaced, Stock[2], 0f) && LineAt(swapped[2], new Vector2(-4f, -120f), 20f)
            && LineAt(swapped[0], Stock[0], 20f) && LineAt(swapped[1], Stock[1], 20f),
            "CT6: a line replaced in place goes back to its stock place, and its successor moves from its own");
        offset.Restore();

        check(VanillaControlTipOffset.LocalShift(500f, 620f, 2f) == 0f
            && VanillaControlTipOffset.LocalShift(620f, 620f, 2f) == 0f,
            "CT7: a column whose top already sits at or below the clear line does not move");
        check(VanillaControlTipOffset.LocalShift(700f, 620f, 0f) == 0f
            && VanillaControlTipOffset.LocalShift(700f, 620f, .0001f) == 0f
            && VanillaControlTipOffset.LocalShift(700f, 620f, -2f) == 0f
            && VanillaControlTipOffset.LocalShift(700f, 620f, float.NaN) == 0f
            && VanillaControlTipOffset.LocalShift(700f, 620f, float.PositiveInfinity) == 0f,
            "CT7: a degenerate or flipped local-to-screen scale moves nothing");
        check(VanillaControlTipOffset.LocalShift(float.NaN, 620f, 2f) == 0f
            && VanillaControlTipOffset.LocalShift(700f, float.NegativeInfinity, 2f) == 0f,
            "CT7: a failed screen measurement moves nothing");
        check(Near(VanillaControlTipOffset.LocalShift(700f, 620f, 2f), 40f)
            && Near(VanillaControlTipOffset.LocalShift(700f, 620f, .5f), 160f),
            "CT7: the shift is the screen gap over the screen span of one local unit");

        // CT8: the production path from a visible card's reserved footprint to the stock-line Y. The numbers are the
        // [MoonContracts.ControlTips] log lines of the #1614 S1 Pilot run (Release build, 1920x1080, Y4NGZUI absent).
        const float CardTop = 1079.99756f, TipTop = 964.849731f, TipScale = 2.60467529f;
        TextMeshProUGUI[] hud = StockLines();
        var driven = new VanillaControlTipOffset();

        // Salvage card: reservedTop=126 stackedTop=126 screenPerCardUnit=0.9999797 shift=4.16543627.
        bool salvageEngages = VanillaControlTipOffset.ShouldEngage(uiPresent: false, hostTornDown: false, cardShowing: true, reservedTop: 126f);
        float salvage = VanillaControlTipOffset.ShiftForFootprint(126f, CardTop, 0.9999797f, TipTop, TipScale);
        driven.Apply(hud, salvage);
        check(salvageEngages && Math.Abs(salvage - 4.16543627f) < 1e-4f && driven.IsEngaged && At(hud, salvage) && StyleUntouched(hud),
            "CT8: the Pilot salvage card (footprint 126) engages and moves every stock line down by the logged 4.165, x and style untouched");

        // Survey card, two-line objective: reservedTop=136.507492 stackedTop=136.507492 screenPerCardUnit=0.999982655 shift=8.199601.
        // A vanilla x write between the two Applys: the offset owns only y, so the new x must survive Apply and Restore.
        const float LiveX = -50f;
        Vector2 liveStock = hud[1].rectTransform.anchoredPosition;
        hud[1].rectTransform.anchoredPosition = new Vector2(LiveX, liveStock.y);
        float survey = VanillaControlTipOffset.ShiftForFootprint(136.507492f, CardTop, 0.999982655f, TipTop, TipScale);
        driven.Apply(hud, survey);
        Vector2 livePosition = hud[1].rectTransform.anchoredPosition;
        check(Math.Abs(survey - 8.199601f) < 1e-4f && survey > salvage && AtExcept(hud, 1, survey) && StyleUntouched(hud),
            "CT8: the taller Pilot survey card moves the same lines down by the logged 8.1996 from their stock places, not cumulatively");
        check(Near(livePosition.x, LiveX) && Near(livePosition.y, Stock[1].y - 8.1996f),
            "CT8: a line whose x the game rewrote keeps that live x while its y moves to stock y minus the logged 8.1996");

        // Card hidden: the gate is false and the footprint is nothing, so the driver restores. Cards whose clear line
        // alone would give a positive shift (screen y 900 is below the tip top 964.85) must still measure nothing.
        bool hiddenEngages = VanillaControlTipOffset.ShouldEngage(false, false, true, 0f);
        bool guardsHold = VanillaControlTipOffset.LocalShift(TipTop, 900f, TipScale) > 0f
            && VanillaControlTipOffset.ShiftForFootprint(0f, 900f, 0.9999797f, TipTop, TipScale) == 0f
            && VanillaControlTipOffset.ShiftForFootprint(-5f, 900f, 0.9999797f, TipTop, TipScale) == 0f
            && VanillaControlTipOffset.ShiftForFootprint(float.NaN, 900f, 0.9999797f, TipTop, TipScale) == 0f
            && VanillaControlTipOffset.ShiftForFootprint(126f, CardTop, 0f, TipTop, TipScale) == 0f
            && VanillaControlTipOffset.ShiftForFootprint(126f, CardTop, float.NaN, TipTop, TipScale) == 0f
            && VanillaControlTipOffset.ShiftForFootprint(126f, float.NaN, 0.9999797f, TipTop, TipScale) == 0f;
        if (!hiddenEngages)
            driven.Restore();
        Vector2 restoredLive = hud[1].rectTransform.anchoredPosition;
        check(!hiddenEngages && guardsHold && !driven.IsEngaged && AtExcept(hud, 1, 0f)
            && Near(restoredLive.x, LiveX) && Near(restoredLive.y, Stock[1].y) && StyleUntouched(hud),
            "CT8: a card holding no room does not engage, measures no shift and leaves every line at its stock place");

        // A footprint the stock column already clears: clear line 980 sits above the tip top 964.85.
        check(VanillaControlTipOffset.ShiftForFootprint(100f, CardTop, 0.9999797f, TipTop, TipScale) == 0f,
            "CT8: a footprint the stock column already clears gives shift 0");
    }
}
