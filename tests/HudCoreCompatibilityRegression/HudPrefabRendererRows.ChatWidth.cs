using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

// #1523 G3e: the chat box fits its text. P32 is the rule (HudChatWidth); P33 is the chat view applying it to its root on
// a text change. The stub TMP measures ten units a glyph of the widest line, unwrapped; the prefab carries the Hairline
// chat's authored geometry (864 px wide, 12 px padding each side).
internal static partial class HudPrefabRendererRows
{
    private const string ChatHint = "Press \"/\" to talk.";   // 18 glyphs: 180 + 24 = 204 px -> 208

    private static void ChatWidthRuleFloorsStepsAndClamps(Action<bool, string> check)
    {
        check(HudChatWidth.Compute(100f, 200f, 864f) == 208f && HudChatWidth.Compute(float.NaN, 200f, 864f) == 208f,
            "P32: content under the hint floor (100 px, or not a number) must give the floor rounded up to its 16 px step (208).");
        check(HudChatWidth.Compute(301f, 200f, 864f) == 304f && HudChatWidth.Compute(304f, 200f, 864f) == 304f
            && HudChatWidth.Compute(304.5f, 200f, 864f) == 320f,
            "P32: content over the floor must round up to the next 16 px step (301 -> 304, 304 stays, 304.5 -> 320).");
        check(HudChatWidth.Compute(864f, 200f, 864f) == 864f && HudChatWidth.Compute(2000f, 200f, 864f) == 864f
            && HudChatWidth.Compute(float.PositiveInfinity, 200f, 864f) == 864f && HudChatWidth.Compute(100f, 1000f, 864f) == 864f,
            "P32: content or a floor at or over the authored 864 px (864, 2000, infinite, a 1000 px floor) must give 864, never more.");
        check(HudChatWidth.Compute(0f, 0f, 864f) == 864f && HudChatWidth.Compute(float.NaN, float.NaN, 864f) == 864f,
            "P32: a width that is not a positive number (nothing measured) must keep the authored 864 px.");
    }

    private static void ChatFitsItsBoxToTheWidestLine(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat, prefab: WidthChatPrefab());
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudChatView)fixture.Slot.Attachment;
        RectTransform root = (RectTransform)fixture.Instance.transform;
        Vector2 position = root.anchoredPosition;
        float height = root.sizeDelta.y;

        view.SetHint(ChatHint, true);
        view.SetLog("Ann: hi");   // 70 + 24 = 94 px, under the hint's 204
        check(root.sizeDelta.x == 208f,
            $"P33: a short log must narrow the box to the hint line's floor (208 px), got {root.sizeDelta.x:0.##}.");

        // The widest of two lines: 30 glyphs, 300 + 24 = 324 px -> 336.
        view.SetLog("Ann: 'Is anyone still inside?'\nBob joined the ship.");
        check(root.sizeDelta.x == 336f && root.anchoredPosition == position && root.sizeDelta.y == height,
            $"P33: a two-line log must fit its widest line (336 px) and keep the root's left edge and height, got {root.sizeDelta.x:0.##} at {root.anchoredPosition}.");

        // A 120-glyph message is wider than the box: it stops at the authored 864 px, where the log wraps it.
        view.SetLog("Ann: " + new string('x', 115));
        check(root.sizeDelta.x == 864f,
            $"P33: a 120-glyph line must clamp the box at the authored 864 px, got {root.sizeDelta.x:0.##}.");

        // The compose line counts only while it shows; the hint keeps its floor while hidden.
        view.SetLog("Ann: hi");
        view.SetHint(ChatHint, false);
        bool floor = root.sizeDelta.x == 208f;
        view.SetInput(new string('y', 40), true);   // 400 + 24 = 424 px -> 432
        bool typing = root.sizeDelta.x == 432f;
        view.SetInput(string.Empty, false);
        view.SetHint(ChatHint, true);
        check(floor && typing && root.sizeDelta.x == 208f,
            $"P33: hiding the hint must keep its 208 px floor, a shown 40-glyph compose line must widen the box to 432 px, and closing it must return to 208 px; got {root.sizeDelta.x:0.##}.");
        fixture.Slot.Unbind();

        // A prefab without a width to fit (no authored width, no layout) keeps its root as it is.
        var plain = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        plain.Slot.Bind(plain.StockObject.transform);
        var plainView = (IHudChatView)plain.Slot.Attachment;
        RectTransform plainRoot = (RectTransform)plain.Instance.transform;
        Vector2 size = plainRoot.sizeDelta;
        plainView.SetLog("Ann: " + new string('x', 115));
        check(plainRoot.sizeDelta == size,
            $"P33: a Chat prefab with no authored width must keep its root size, got {plainRoot.sizeDelta} (was {size}).");
        plain.Slot.Unbind();
    }

    // The Hairline chat's authored geometry: the root 864 px wide (its widest), a layout 12 px in from each side.
    private static GameObject WidthChatPrefab()
    {
        GameObject prefab = PrefabFixture.BuildPrefab(HudPrefabContract.Chat, null, null, false);
        ((RectTransform)prefab.transform).sizeDelta = new Vector2(864f, 52f);
        prefab.AddComponent<VerticalLayoutGroup>().padding = new RectOffset { left = 12, right = 12 };
        return prefab;
    }
}
