using System;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

// The Scan prefab's box nodes under load (SN3) and the total's show and hide (SN4), against the prefab built from the
// real contract table, and the helpers the Scan rows share. Every message starts with its row id (SN3) so a failure
// names its row.
internal static partial class HudPrefabRendererRows
{
    // Root units per 1080p px on a Scan tag (the group-2 authoring scale); a box is in the caller's own units.
    private const float ScanTagPx = 0.46875f;

    // The node tags, then the pin tags.
    private const int ScanTagCount = ScanPath.NodeCount + ScanPath.PinCount;

    // SN3: sixteen moving boxes with a replay every 20 frames, their tags decoding and barcodes swapping, two pins and
    // the total showing and hiding: once every text has had its first write, Advance allocates nothing.
    private static void ScanAdvanceAllocatesNothing(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)fixture.Instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        var headers = new string[ScanPath.NodeCount];
        var subs = new string[ScanPath.NodeCount];
        for (int n = 0; n < ScanPath.NodeCount; n++)
        {
            headers[n] = "[ITEM " + n + "] x2";
            subs[n] = "$" + (10 * n + 5) + " " + (n + 3) + "m";
            view.SetNodeClass(n, n % 3);
            view.SetNodeThreat(n, n % 3 == 2);
        }

        var pin = new HudScanPin(new Vector2(-200f, -150f), "[KEY]", "$0 41m", 0, 2, 4, 1f, false, 0f);
        var edge = new HudScanPin(new Vector2(790f, 100f), "[GOLD BAR]", "$58 120m", 0, 3, -1, 0.8f, true, 10f);
        view.SetNodeCount(ScanPath.NodeCount);
        view.SetTotal("TOTAL $412", true);
        view.SetTotalBar(0.4f);

        void Frame(int f)
        {
            // Each box drifts on its own path and its distance with it, so the layout places and sorts every frame.
            for (int n = 0; n < ScanPath.NodeCount; n++)
            {
                float phase = 0.1f * f + n;
                var centre = new Vector2(-600f + 80f * n + 40f * Mathf.Sin(phase), -200f + 25f * n + 30f * Mathf.Cos(phase));
                var size = new Vector2(60f + 10f * Mathf.Sin(phase), 40f);
                view.SetNode(n, new HudScanNode(centre, size, headers[n], headers[n].Length - 3, subs[n], 0, 3, n % ScanPath.BarcodeCount,
                    true, false, 5f + 3f * Mathf.Abs(Mathf.Sin(phase + n))));
            }

            if (f % 20 == 0)
                view.PlayNodeAppear(f / 20 % ScanPath.NodeCount);
            if (f % 120 == 0)
                view.PlayShow();
            else if (f % 120 == 60)
                view.PlayHide();
            view.SetThreatPulse(0.5f + 0.5f * Mathf.Sin(0.2f * f));
            view.SetPin(0, pin);
            view.SetPin(1, edge);
            view.Advance(f / 60f);
        }

        for (int n = 0; n < ScanPath.NodeCount; n++)
            view.PlayNodeAppear(n);
        for (int f = 0; f < 120; f++)
            Frame(f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 120; f < 720; f++)
            Frame(f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0,
            $"SN3 ScanAdvanceAllocatesNothing: 600 frames of 16 moving boxes, replays, decodes, barcode swaps, two pins and the total's show and hide must allocate 0 bytes after warm-up, got {allocated}.");
        fixture.Slot.Unbind();
    }

    // SN4: PlayShow draws the rules and the quota bar in from their right edge over 150 ms (out-cubic) while the text
    // decodes; PlayHide scrambles the text and fades the whole total in place over 100 ms. The Total rect never moves.
    private static void ScanTotalMotion(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        var view = (IHudScanView)fixture.Slot.Attachment;
        var root = (RectTransform)instance.transform;
        root.sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);
        RectTransform total = Rt(instance, ScanPath.Total);
        RectTransform upper = Rt(instance, ScanPath.RuleUpper);
        RectTransform lower = Rt(instance, ScanPath.RuleLower);
        CanvasGroup group = Get<CanvasGroup>(instance, ScanPath.Total);
        TextMeshProUGUI text = Get<TextMeshProUGUI>(instance, ScanPath.Total);
        total.anchoredPosition = new Vector2(-300f, 380f);
        total.sizeDelta = new Vector2(240f, 40f);
        string rect = ScanRectState(total);
        const string source = "TOTAL $412";

        view.SetTotal(source, true);
        view.PlayShow();
        view.Advance(1f);
        bool start = upper.localScale.x == 0f && lower.localScale.x == 0f && upper.localScale.y == 1f && group.alpha == 1f
            && ScanPlain(text.text) != source;
        view.Advance(1.075f);
        view.SetTotalBar(0.5f);
        Transform bar = total.Find("QuotaBar");
        bool half = ScanNear(upper.localScale.x, 0.875f) && ScanNear(lower.localScale.x, 0.875f)
            && (object)bar != null && ScanNear(bar.localScale.x, 0.875f);
        view.Advance(1.15f);
        bool full = ScanNear(upper.localScale.x, 1f) && ScanNear(lower.localScale.x, 1f) && (object)bar != null && ScanNear(bar.localScale.x, 1f);
        view.Advance(1.3f);
        check(start && half && full && text.text == "<alpha=#FF>" + source && ScanRectState(total) == rect,
            $"SN4 ScanTotalMotion: PlayShow must wipe the rules and the bar (one built mid-wipe at once) from scale 0 through 0.875 at +75 ms to 1 at +150 ms with the text scrambled first and settled by +300 ms, leaving the Total rect alone, got '{text.text}'.");
        if ((object)bar == null)
        {
            fixture.Slot.Unbind();
            return;
        }

        view.PlayHide();
        view.Advance(2f);
        bool hideStart = group.alpha == 1f;
        view.Advance(2.05f);
        bool halfway = ScanNear(group.alpha, 0.5f) && ScanPlain(text.text) != source && upper.localScale.x == 1f && bar.localScale.x == 1f;
        view.PlayHide();
        view.Advance(2.07f);
        bool kept = ScanNear(group.alpha, 0.3f);
        view.Advance(2.11f);
        bool gone = group.alpha == 0f;
        view.SetTotal(source, true);
        check(hideStart && halfway && kept && gone && group.alpha == 0f && ScanRectState(total) == rect,
            $"SN4 ScanTotalMotion: PlayHide must fade the Total's group in place, 1 -> 0.5 at +50 ms -> 0 at +100 ms, scrambling its text with the rules and bar left whole; a second PlayHide must keep the hide's clock and SetTotal(visible) must not bring the hidden total back, got alpha {group.alpha}.");

        view.PlayShow();
        view.Advance(3f);
        bool again = group.alpha == 1f && upper.localScale.x == 0f && bar.localScale.x == 0f;
        view.SetTotal(source, false);
        view.Advance(3.05f);
        check(again && group.alpha == 0f,
            "SN4 ScanTotalMotion: PlayShow after a hide must bring the total back at full alpha and wipe the rules and bar in again from 0, and SetTotal(text, false) must keep it hidden through the show.");
        fixture.Slot.Unbind();
    }

    // SN3: a Header or Sub change on a node whose tag is still decoding continues the decode at the current step with the
    // new text, and a change after the lock window is written settled at once. The node appears at 1 s; its tag's steps
    // run on 50 ms from +50 ms, so +100/150/200/250/300 ms are steps 1/2/3/4 and settled. Glyphs lock left to right on
    // 1 + round(3 g / (n - 1)) (halves to even) for glyph g of n, kept glyphs (spaces) aside: the 7 glyphs of "BCDEFGH"
    // lock on steps 1, 1, 2, 3, 3, 3, 4, so step 2 shows B, C and D and step 3 B to G; the 9 glyphs of "GOLD BAR x3" lock
    // on steps 1, 1, 2, 2, 3, 3, 3, 4, 4, so step 2 shows G, O, L, D. A locked glyph of the second line is at 0.85 (D9),
    // an unlocked one at 0.85 * 0.55 (77); a name's glyph is at 1 (FF) or 0.55 (8C) unlocked, its tail at D9.
    // In a template, '?' is one scrambled glyph.
    private static void ScanTextChangeKeepsDecoding(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudScanView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        ((RectTransform)instance.transform).sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        var size = new Vector2(60f, 20f);
        var subOnly = ScanBox(new Vector2(-200f, 0f), size, "TAG", "AAAAAAA");
        var headerOnly = new HudScanNode(new Vector2(0f, 0f), size, "GOLD BAR x2", 8, "AAAAAAA", 0, 0, -1, true, false, -1f);
        var late = new HudScanNode(new Vector2(200f, 0f), size, "GOLD BAR x2", 8, "AAAAAAA", 0, 0, -1, true, false, -1f);
        view.SetNodeCount(3);
        view.SetNode(0, subOnly);
        view.SetNode(1, headerOnly);
        view.SetNode(2, late);
        for (int n = 0; n < 3; n++)
            view.PlayNodeAppear(n);
        view.Advance(1f);

        TextMeshProUGUI SubOf(int n) => Get<TextMeshProUGUI>(instance, ScanPath.Node(n) + "/" + ScanPath.Sub);
        TextMeshProUGUI NameOf(int n) => Get<TextMeshProUGUI>(instance, ScanPath.Node(n) + "/" + ScanPath.Name);

        // +100 ms (step 1): the old texts have locked their first two glyphs.
        view.Advance(1.1f);
        string sub100 = SubOf(0).text;
        string name100 = NameOf(1).text;
        check(ScanDecodeIs(sub100, "<color=#FAF7F5><alpha=#D9>AA<alpha=#77>?????") && ScanDecodeIs(name100, "<alpha=#FF>GO<alpha=#8C>??<alpha=#FF> <alpha=#8C>???<alpha=#D9> <alpha=#77>??"),
            $"SN3 ScanTextChange: before the change the tags must be mid-decode at step 1 (two glyphs locked), got '{sub100}' and '{name100}'.");

        // +150 ms (step 2): node 0's Sub and node 1's Header change; each keeps decoding on the new text at step 2.
        view.SetNode(0, ScanBox(new Vector2(-200f, 0f), size, "TAG", "BCDEFGH"));
        view.SetNode(1, new HudScanNode(new Vector2(0f, 0f), size, "GOLD BAR x3", 8, "AAAAAAA", 0, 0, -1, true, false, -1f));
        view.Advance(1.15f);
        string sub150 = SubOf(0).text;
        string name150 = NameOf(1).text;
        check(ScanDecodeIs(sub150, "<color=#FAF7F5><alpha=#D9>BCD<alpha=#77>????"),
            $"SN3 ScanTextChange: a Sub change at +150 ms must keep decoding, writing the new text's glyphs B, C, D locked and the other four scrambled at step 2, got '{sub150}'.");
        check(ScanDecodeIs(name150, "<alpha=#FF>GOLD <alpha=#8C>???<alpha=#D9> <alpha=#77>??"),
            $"SN3 ScanTextChange: a Header change (x2 to x3) at +150 ms must keep decoding, writing G, O, L, D locked and the other five scrambled at step 2, got '{name150}'.");

        // +200 ms (step 3): the decode goes on with the new text; +250 ms (step 4, the last lock) and +300 ms (settled) read the new text whole.
        view.Advance(1.2f);
        string sub200 = SubOf(0).text;
        string name200 = NameOf(1).text;
        view.Advance(1.25f);
        string sub250 = SubOf(0).text;
        string name250 = NameOf(1).text;
        view.Advance(1.3f);
        string sub300 = SubOf(0).text;
        string name300 = NameOf(1).text;
        check(ScanDecodeIs(sub200, "<color=#FAF7F5><alpha=#D9>BCDEFG<alpha=#77>?") && ScanDecodeIs(name200, "<alpha=#FF>GOLD BAR<alpha=#D9> <alpha=#77>??"),
            $"SN3 ScanTextChange: the decode must go on at step 3 with the new text (Sub B to G locked, Header G to R locked), got '{sub200}' and '{name200}'.");
        check(sub250 == "<color=#FAF7F5><alpha=#D9>BCDEFGH" && sub300 == sub250 && name250 == "<alpha=#FF>GOLD BAR<alpha=#D9> x3" && name300 == name250,
            $"SN3 ScanTextChange: from the original lock time (step 4, +250 ms) the new Sub and Header must read settled, got '{sub250}' and '{name250}' at +250 ms, '{sub300}' and '{name300}' at +300 ms.");

        // +400 ms: both change on the settled node 2 and are written settled on that frame.
        view.SetNode(2, new HudScanNode(new Vector2(200f, 0f), size, "GOLD BAR x3", 8, "BCDEFGH", 0, 0, -1, true, false, -1f));
        view.Advance(1.4f);
        string sub400 = SubOf(2).text;
        string name400 = NameOf(2).text;
        check(sub400 == "<color=#FAF7F5><alpha=#D9>BCDEFGH" && name400 == "<alpha=#FF>GOLD BAR<alpha=#D9> x3",
            $"SN3 ScanTextChange: a change at +400 ms must write the new texts settled on that frame, got '{sub400}' and '{name400}'.");
        fixture.Slot.Unbind();
    }

    // True when text is template with each '?' standing for one scrambled glyph (a '<' is written escaped).
    private static bool ScanDecodeIs(string text, string template) =>
        text != null && Regex.IsMatch(text, "^" + Regex.Escape(template).Replace("\\?", "(?:<noparse><</noparse>|[^<])") + "$");

    // A visible, unmerged node with no tail, accent run or barcode.
    private static HudScanNode ScanBox(Vector2 centre, Vector2 size, string header, string sub, float distance = -1f) =>
        new HudScanNode(centre, size, header, -1, sub, 0, 0, -1, true, false, distance);

    // The node or pin that owns tag t.
    private static string ScanTagOwner(int t) => t < ScanPath.NodeCount ? ScanPath.Node(t) : ScanPath.Pin(t - ScanPath.NodeCount);

    // A tag's top-left in root units: its owner's point plus the tag's offset (the stub's tag rect is zero-sized with a
    // zero anchor reference, so its offset is its top-left).
    private static Vector2 ScanTagTopLeft(GameObject instance, string owner, Vector2 point)
    {
        Vector2 offset = Rt(instance, owner + "/" + ScanPath.Tag).anchoredPosition;
        return new Vector2(point.x + offset.x, point.y + offset.y);
    }

    // The text without its rich-text tags.
    private static string ScanPlain(string text)
    {
        if (text == null)
            return null;
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            int close = text[i] == '<' ? text.IndexOf('>', i) : -1;
            if (close > i)
            {
                i = close;
                continue;
            }

            plain.Append(text[i]);
        }
        return plain.ToString();
    }

    // Motion samples land within float error of their eased value.
    private static bool ScanNear(float actual, float expected) => Math.Abs(actual - expected) < 1e-3f;

    // The Scan prefab with the node at path, and everything under it, left out.
    private static GameObject ScanPrefabWithout(string path)
    {
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.Scan, null, null, false);
        prefab.transform.Find(path).SetParent(null, false);
        return prefab;
    }

    // The vanilla clock text, whose material the Scan tags copy the HUD's underlay from.
    private static TextMeshProUGUI ScanClock()
    {
        TextMeshProUGUI clock = new GameObject("ClockNumber").AddComponent<TextMeshProUGUI>();
        clock.fontSharedMaterial = new Material();
        return clock;
    }

    private static string ScanRectState(RectTransform rect) =>
        $"{rect.anchoredPosition.x},{rect.anchoredPosition.y}|{rect.sizeDelta.x},{rect.sizeDelta.y}|{rect.localScale.x},{rect.localScale.y}"
        + $"|{rect.anchorMin.x},{rect.anchorMin.y}|{rect.anchorMax.x},{rect.anchorMax.y}|{rect.pivot.x},{rect.pivot.y}";
}
