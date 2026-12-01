using System;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

// The two Scan settings that rewrite a tag's text while it decodes, flipped through the real rules into the real Core
// renderer: the texts are built by Y4NGZUI's ScanPrefabRules exactly as ScanOverlay.BuildTexts and its threat header
// step build them, then handed to HudScanPrefabRenderer.SetNode (and SetNodeThreat), so a rule that changed what a flip
// writes, or a renderer that restarted or settled the decode on it, fails here. Timing as ScanTextChangeKeepsDecoding:
// the node appears at 1 s, +100/150/200/250 ms are decode steps 1/2/3/4 and settled from +250 ms. Glyphs lock left to
// right on 1 + round(3 g / (n - 1)) (halves to even), kept glyphs (spaces, brackets, the middle dot, the multiply sign)
// aside. A locked glyph of the second line is at 0.85 (D9), unlocked 0.85 * 0.55 (77); inside the accent run 1 (FF) or
// 0.55 (8C) unlocked; a name's glyph is 1 (FF) or 0.55 (8C) unlocked, its count tail D9. The accent's colour tags are
// stripped before comparing (the colour is the class's, not these rows'). In a template '?' is one scrambled glyph.
internal static partial class HudPrefabRendererRows
{
    // SN3: Show Distance flipped on a scrap tag that is still decoding keeps decoding toward the text without the distance
    // (not restarted, not settled at once) and reads settled at the original lock time; flipped on a settled stack's
    // tag it writes the stack's new text settled on that frame. Node 0 is a single scrap ($62, 23 m); the 6 glyphs of
    // "$62 · 23 m" lock on steps 1, 2, 2, 3, 3, 4 and the 3 of "$62" on 1, 3, 4. Node 1 is a stack of $55 and $53.
    private static void ScanShowDistanceFlipKeepsDecoding(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudScanView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        ((RectTransform)instance.transform).sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        var size = new Vector2(60f, 20f);
        int[] stackValues = { 53, 55 };
        int[] stackSorted = new int[2];

        // ScanOverlay.BuildTexts: the header, then the single second line or the stack's.
        HudScanNode ScrapNode(bool showDistance)
        {
            string header = ScanPrefabRules.HeaderText("Gold bar", 1, out int tail);
            string sub = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 62, null, 23, showDistance, out int accentStart, out int accentEnd);
            return new HudScanNode(new Vector2(-200f, 0f), size, header, tail, sub, accentStart, accentEnd, -1, true, false, 23f);
        }

        HudScanNode StackNode(bool showDistance)
        {
            string header = ScanPrefabRules.HeaderText("Gold bar", 2, out int tail);
            string sub = ScanPrefabRules.ScrapStackText(stackValues, 2, stackSorted, 23, showDistance, out int accentStart, out int accentEnd);
            return new HudScanNode(new Vector2(200f, 0f), size, header, tail, sub, accentStart, accentEnd, -1, true, false, 23f);
        }

        TextMeshProUGUI SubOf(int n) => Get<TextMeshProUGUI>(instance, ScanPath.Node(n) + "/" + ScanPath.Sub);
        TextMeshProUGUI NameOf(int n) => Get<TextMeshProUGUI>(instance, ScanPath.Node(n) + "/" + ScanPath.Name);

        string onText = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 62, null, 23, true, out _, out _);
        string offText = ScanPrefabRules.SecondLine(ScanLabelClass.Scrap, 62, null, 23, false, out _, out _);
        check(onText == "$62 \u00B7 23 m" && offText == "$62",
            $"SN3 ScanDistanceFlip: the rules must read '$62 \u00B7 23 m' with Show Distance on and '$62' off for this node, got '{onText}' and '{offText}'.");

        int scrapClass = ScanLabelClasses.ToPrefabClass(ScanLabelClass.Scrap);
        view.SetNodeCount(2);
        view.SetNodeClass(0, scrapClass);
        view.SetNodeClass(1, scrapClass);
        view.SetNode(0, ScrapNode(true));
        view.SetNode(1, StackNode(true));
        view.PlayNodeAppear(0);
        view.PlayNodeAppear(1);
        view.Advance(1f);

        // +100 ms (step 1): only the first glyph has locked.
        view.Advance(1.1f);
        string sub100 = ScanNoColour(SubOf(0).text);
        check(ScanDecodeIs(sub100, "<alpha=#FF>$<alpha=#8C>??<alpha=#D9> \u00B7 <alpha=#77>??<alpha=#D9> <alpha=#77>?"),
            $"SN3 ScanDistanceFlip: before the flip the tag must be mid-decode at step 1 (only '$' locked), got '{sub100}'.");

        // +150 ms (step 2): Show Distance turns off; the decode goes on at step 2 with the shorter text, '$' locked and
        // the other two glyphs scrambled (a restart would show all three scrambled, a settle all three locked).
        view.SetNode(0, ScrapNode(false));
        view.Advance(1.15f);
        string sub150 = ScanNoColour(SubOf(0).text);
        check(ScanDecodeIs(sub150, "<alpha=#FF>$<alpha=#8C>??"),
            $"SN3 ScanDistanceFlip: Show Distance off at +150 ms must keep decoding, writing '$' locked and '62' scrambled at step 2, got '{sub150}'.");

        // +200 ms (step 3): '6' locks; +250 ms (step 4, the original last lock) and +300 ms read the new text whole.
        view.Advance(1.2f);
        string sub200 = ScanNoColour(SubOf(0).text);
        view.Advance(1.25f);
        string sub250 = ScanNoColour(SubOf(0).text);
        string name250 = ScanNoColour(NameOf(0).text);
        view.Advance(1.3f);
        string sub300 = ScanNoColour(SubOf(0).text);
        check(ScanDecodeIs(sub200, "<alpha=#FF>$6<alpha=#8C>?"),
            $"SN3 ScanDistanceFlip: the decode must go on at step 3 with the new text ('$6' locked), got '{sub200}'.");
        check(sub250 == "<alpha=#FF>$62" && sub300 == sub250 && name250 == "<alpha=#FF>[GOLD BAR]",
            $"SN3 ScanDistanceFlip: from the original lock time (+250 ms) the text without the distance must read settled, got '{sub250}' and name '{name250}' at +250 ms, '{sub300}' at +300 ms.");

        // +400 ms: the stack's tag is long settled; its distance goes and the new text is written settled on that frame.
        view.Advance(1.35f);
        string stackBefore = ScanNoColour(SubOf(1).text);
        view.SetNode(1, StackNode(false));
        view.Advance(1.4f);
        string stackAfter = ScanNoColour(SubOf(1).text);
        string stackName = ScanNoColour(NameOf(1).text);
        check(stackBefore == "<alpha=#FF>$55 $53<alpha=#D9> \u00B7 23 m",
            $"SN3 ScanDistanceFlip: the stack's tag must read settled with its distance before the flip, got '{stackBefore}'.");
        check(stackAfter == "<alpha=#FF>$55 $53" && stackName == "<alpha=#FF>[GOLD BAR]<alpha=#D9> \u00D72",
            $"SN3 ScanDistanceFlip: Show Distance off on a settled stack at +400 ms must write '$55 $53' settled on that frame and keep its header, got '{stackAfter}' and '{stackName}'.");
        fixture.Slot.Unbind();
    }

    // SN3: Threat Tags flipped off on an enemy tag that is still decoding keeps decoding the header toward the vanilla
    // name (UNKNOWN ENTITY to THUMPER) and reads settled at the original lock time, its threat corners following
    // SetNodeThreat from the next Advance; flipped on a settled one it writes the vanilla header settled on that frame.
    // The 13 glyphs of "[UNKNOWN ENTITY]" lock on steps 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4 and the 7 of
    // "[THUMPER]" on 1, 1, 2, 3, 3, 3, 4. Node 0 flips mid-decode, node 1 once settled.
    private static void ScanThreatTagsFlipKeepsDecoding(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Scan, HudPrefabContract.Scan);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudScanView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        ((RectTransform)instance.transform).sizeDelta = new Vector2(ScanRootWidth, ScanRootHeight);

        var size = new Vector2(60f, 20f);

        // ScanOverlay's threat step and BuildTexts: ThreatHeader (a bestiary-unknown creature), then HeaderText.
        HudScanNode Enemy(float x, bool threatTags)
        {
            string shown = ScanPrefabRules.ThreatHeader("Thumper", threatTags, true, false);
            string header = ScanPrefabRules.HeaderText(shown, 1, out int tail);
            string sub = ScanPrefabRules.SecondLine(ScanLabelClass.Enemy, 0, null, 9, true, out int accentStart, out int accentEnd);
            return new HudScanNode(new Vector2(x, 0f), size, header, tail, sub, accentStart, accentEnd, -1, true, false, 9f);
        }

        TextMeshProUGUI NameOf(int n) => Get<TextMeshProUGUI>(instance, ScanPath.Node(n) + "/" + ScanPath.Name);
        GameObject Corners(int n) => Node(instance, ScanPath.Node(n) + "/" + ScanPath.Threat);

        string onHeader = ScanPrefabRules.HeaderText(ScanPrefabRules.ThreatHeader("Thumper", true, true, false), 1, out _);
        string offHeader = ScanPrefabRules.HeaderText(ScanPrefabRules.ThreatHeader("Thumper", false, true, false), 1, out _);
        check(onHeader == "[UNKNOWN ENTITY]" && offHeader == "[THUMPER]"
            && ScanPrefabRules.IsThreat(true, ScanLabelClass.Enemy) && !ScanPrefabRules.IsThreat(false, ScanLabelClass.Enemy),
            $"SN3 ScanThreatFlip: the rules must read '[UNKNOWN ENTITY]' with Threat Tags on and '[THUMPER]' off for an unknown enemy, and set the corners only while on, got '{onHeader}' and '{offHeader}'.");

        int enemyClass = ScanLabelClasses.ToPrefabClass(ScanLabelClass.Enemy);
        view.SetNodeCount(2);
        for (int n = 0; n < 2; n++)
        {
            view.SetNodeClass(n, enemyClass);
            view.SetNode(n, Enemy(n == 0 ? -200f : 200f, true));
            view.SetNodeThreat(n, ScanPrefabRules.IsThreat(true, ScanLabelClass.Enemy));
            view.PlayNodeAppear(n);
        }

        view.Advance(1f);

        // +100 ms (step 1): U, N and K have locked and both nodes draw their corners.
        view.Advance(1.1f);
        string name100 = ScanNoColour(NameOf(0).text);
        check(ScanDecodeIs(name100, "<alpha=#FF>[UNK<alpha=#8C>????<alpha=#FF> <alpha=#8C>??????<alpha=#FF>]"),
            $"SN3 ScanThreatFlip: before the flip the header must be mid-decode at step 1 (U, N, K locked), got '{name100}'.");
        check(Corners(0).activeSelf && Corners(1).activeSelf,
            "SN3 ScanThreatFlip: before the flip both enemy nodes must draw their threat corners.");

        // +150 ms (step 2): Threat Tags turns off on node 0; its header keeps decoding at step 2 on the vanilla name
        // (T, H, U locked, the other four scrambled), and its corners go at the next Advance while node 1's stay.
        view.SetNode(0, Enemy(-200f, false));
        view.SetNodeThreat(0, ScanPrefabRules.IsThreat(false, ScanLabelClass.Enemy));
        view.Advance(1.15f);
        string name150 = ScanNoColour(NameOf(0).text);
        check(ScanDecodeIs(name150, "<alpha=#FF>[THU<alpha=#8C>????<alpha=#FF>]"),
            $"SN3 ScanThreatFlip: Threat Tags off at +150 ms must keep decoding the header, writing T, H, U locked and the other four scrambled at step 2, got '{name150}'.");
        check(!Corners(0).activeSelf && Corners(1).activeSelf,
            "SN3 ScanThreatFlip: Threat Tags off must turn node 0's threat corners off at the next Advance and leave node 1's on.");

        // +200 ms (step 3): the decode goes on; +250 ms (step 4, the original last lock) and +300 ms read the name whole.
        view.Advance(1.2f);
        string name200 = ScanNoColour(NameOf(0).text);
        view.Advance(1.25f);
        string name250 = ScanNoColour(NameOf(0).text);
        view.Advance(1.3f);
        string name300 = ScanNoColour(NameOf(0).text);
        check(ScanDecodeIs(name200, "<alpha=#FF>[THUMPE<alpha=#8C>?<alpha=#FF>]"),
            $"SN3 ScanThreatFlip: the decode must go on at step 3 with the vanilla name (T to E locked), got '{name200}'.");
        check(name250 == "<alpha=#FF>[THUMPER]" && name300 == name250,
            $"SN3 ScanThreatFlip: from the original lock time (+250 ms) the vanilla name must read settled, got '{name250}' at +250 ms and '{name300}' at +300 ms.");

        // +400 ms: node 1 is long settled; Threat Tags turns off and the vanilla header is written settled on that frame.
        view.Advance(1.35f);
        string settledBefore = ScanNoColour(NameOf(1).text);
        view.SetNode(1, Enemy(200f, false));
        view.SetNodeThreat(1, ScanPrefabRules.IsThreat(false, ScanLabelClass.Enemy));
        view.Advance(1.4f);
        string name400 = ScanNoColour(NameOf(1).text);
        check(settledBefore == "<alpha=#FF>[UNKNOWN ENTITY]",
            $"SN3 ScanThreatFlip: node 1's header must read settled as UNKNOWN ENTITY before the flip, got '{settledBefore}'.");
        check(name400 == "<alpha=#FF>[THUMPER]" && !Corners(0).activeSelf && !Corners(1).activeSelf,
            $"SN3 ScanThreatFlip: Threat Tags off on a settled node at +400 ms must write '[THUMPER]' settled on that frame and turn its corners off, got '{name400}'.");
        fixture.Slot.Unbind();
    }

    // The text without its colour tags (the accent run's colour is the node class's).
    private static string ScanNoColour(string text) =>
        text == null ? null : Regex.Replace(text, "</?color(?:=#[0-9A-Fa-f]{6})?>", string.Empty);
}
