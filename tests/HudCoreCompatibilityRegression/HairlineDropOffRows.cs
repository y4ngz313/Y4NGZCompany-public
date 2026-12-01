using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;

// Hairline's scrap drop-off: the real HairlineDropOffAttachment over a stand-in for the scrap cards' host (three cards,
// each with an item container holding stub hologram renderers), driven through the real card items, cue gate and slot
// model the consumer runs. PickupRowsHud is a recording stub, so a row is a recorded post. Every message starts with
// its row id (DR1:).
internal static class HairlineDropOffRows
{
    internal static void Run(Action<bool, string> check)
    {
        DropOffPostsOneRow(check);
        CueHidesTheHologramAndPosts(check);
        BindHidesEveryCardAndPostsNothing(check);
        DisposeGivesBackExactly(check);
        ThemeSwitches(check);
    }

    private static void DropOffPostsOneRow(Action<bool, string> check)
    {
        var host = new FakeHost();
        HairlineDropOffAttachment attachment = Attach(host);
        var cues = new ScrapCollectedCueGate();

        // DisplayNewScrapFound writes card 0 and moves nextBoxIndex to 1; its postfix commits the captured item.
        host.Items.Capture(0, new ScrapCollectedCardItem("Gold bar", 100, false, false, null));
        host.Items.Commit(1);
        int card = ScrapCollectedCards.CardFor(1);
        host.Spawn(card);
        cues.Displayed(card);
        // The consumer refreshes every frame; the cue plays once for the popup.
        for (int frame = 0; frame < 3; frame++)
            Cue(host, attachment, cues, card, true);
        bool one = PickupRowsHud.Posted.Count == 1 && PickupRowsHud.Posted[0].Name == "[GOLD BAR]"
            && PickupRowsHud.Posted[0].Value == 100 && !PickupRowsHud.Posted[0].TwoHanded;

        host.Items.Capture(1, new ScrapCollectedCardItem("Large axle", 80, true, false, null));
        host.Items.Commit(2);
        int next = ScrapCollectedCards.CardFor(2);
        host.Spawn(next);
        cues.Displayed(next);
        Cue(host, attachment, cues, next, true);

        host.Items.Capture(2, new ScrapCollectedCardItem("Body", 0, false, true, "Lawson"));
        host.Items.Commit(0);
        int body = ScrapCollectedCards.CardFor(0);
        host.Spawn(body);
        cues.Displayed(body);
        Cue(host, attachment, cues, body, true);

        check(one && PickupRowsHud.Posted.Count == 3 && PickupRowsHud.Posted[1].Name == "[LARGE AXLE]" && PickupRowsHud.Posted[1].TwoHanded
            && PickupRowsHud.Posted[2].Name == "[BODY: LAWSON]" && PickupRowsHud.Posted[2].Value == HudPickupRowItem.NoValue,
            "DR1: each scrap drop-off the stock display shows posts exactly one row with its item, value and two-handed flag, in drop order (posts "
            + PickupRowsHud.Posted.Count + ")");
        attachment.Dispose();
    }

    private static void CueHidesTheHologramAndPosts(Action<bool, string> check)
    {
        var host = new FakeHost();
        HairlineDropOffAttachment attachment = Attach(host);
        host.Items.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
        host.Items.Commit(1);
        Renderer[] hologram = host.Spawn(0);
        bool drawnBefore = !hologram[0].forceRenderingOff && !hologram[1].forceRenderingOff;
        var cues = new ScrapCollectedCueGate();
        cues.Displayed(0);
        Cue(host, attachment, cues, 0, true);
        check(drawnBefore && hologram[0].forceRenderingOff && hologram[1].forceRenderingOff && PickupRowsHud.Posted.Count == 1,
            "DR3a: at a popup's cue every renderer of the new hologram is forced off and the item posts one row");

        // A cue on a card with no captured item (vanilla's early return) hides the hologram and posts nothing.
        Renderer[] bare = host.Spawn(1);
        host.Cue = 1;
        attachment.Play(HudMotionCue.Show);
        host.Cue = -1;
        check(bare[0].forceRenderingOff && PickupRowsHud.Posted.Count == 1, "DR3b: a cue with no captured item hides the hologram and posts no row");

        attachment.Play(HudMotionCue.Hide);
        check(PickupRowsHud.Posted.Count == 1, "DR3c: only the Show cue posts a row");
        attachment.Dispose();
    }

    private static void BindHidesEveryCardAndPostsNothing(Action<bool, string> check)
    {
        var host = new FakeHost();
        // Two cards up when the theme binds: one in an active frame, one in a frame the consumer hid under Vanilla.
        host.Items.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
        host.Items.Commit(1);
        Renderer[] up = host.Spawn(0);
        Renderer[] hidden = host.Spawn(2);
        host.Frames[2].gameObject.SetActive(false);
        var cues = new ScrapCollectedCueGate();
        cues.Displayed(0);
        // Unthemed (Vanilla) the consumer's refresh takes no cue for the popup.
        bool unthemedCue = cues.Take(0, false, false);

        HairlineDropOffAttachment attachment = Attach(host);
        CanvasGroup claim = host.Root.GetComponent<CanvasGroup>();
        check(up[0].forceRenderingOff && up[1].forceRenderingOff && hidden[0].forceRenderingOff && hidden[1].forceRenderingOff,
            "DR3d: at bind every card's hologram is forced off, a card in an inactive frame included");
        check((object)claim != null && HudSuppressionRegistry.IsHeldBy(claim, HudSuppressionHolders.PrefabTheme),
            "DR3e: at bind the consumer's mirrored cards are hidden under the root's claim");

        // The popup already up when the theme bound never cues, so it posts no row however long it stays.
        for (int frame = 0; frame < 3; frame++)
            Cue(host, attachment, cues, 0, true);
        check(!unthemedCue && PickupRowsHud.Posted.Count == 0, "DR7a: a card already up when the theme binds posts no row");

        attachment.Refresh();
        check(HudSuppressionRegistry.IsHeldBy(claim, HudSuppressionHolders.PrefabTheme), "DR3f: a layout refresh keeps the root's claim");
        attachment.Dispose();
    }

    private static void DisposeGivesBackExactly(Action<bool, string> check)
    {
        var host = new FakeHost();
        Renderer[] up = host.Spawn(0);
        // A renderer something else already turned off is not the attachment's to give back.
        up[1].forceRenderingOff = true;
        HairlineDropOffAttachment attachment = Attach(host);
        CanvasGroup claim = host.Root.GetComponent<CanvasGroup>();
        Renderer[] later = host.Spawn(1);
        host.Items.Capture(1, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
        host.Items.Commit(2);
        var cues = new ScrapCollectedCueGate();
        cues.Displayed(1);
        Cue(host, attachment, cues, 1, true);
        // Vanilla destroys a hologram when its box ends.
        UnityEngine.Object.DestroyImmediate(later[1].gameObject);

        attachment.Dispose();
        check(!up[0].forceRenderingOff && up[1].forceRenderingOff && !later[0].forceRenderingOff,
            "DR3g: dispose turns back on exactly the renderers the attachment forced off, skips a destroyed one and leaves one already off as it was");
        check(!HudSuppressionRegistry.IsSuppressed(claim), "DR3h: dispose releases the root's claim");

        int posts = PickupRowsHud.Posted.Count;
        Renderer[] after = host.Spawn(2);
        host.Cue = 2;
        attachment.Play(HudMotionCue.Show);
        host.Cue = -1;
        check(!after[0].forceRenderingOff && PickupRowsHud.Posted.Count == posts, "DR3i: a disposed attachment hides nothing and posts nothing");
    }

    private static void ThemeSwitches(Action<bool, string> check)
    {
        // Hairline to Vanilla while a card is up: the slot unbinds (its attachment disposes) and the consumer's model hands
        // the claimed stock box back, tinted.
        var host = new FakeHost();
        var model = new ScrapCollectedSlotModel<object>();
        HairlineDropOffAttachment attachment = Attach(host);
        CanvasGroup claim = host.Root.GetComponent<CanvasGroup>();
        Renderer[] up = host.Spawn(0);
        host.Items.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
        host.Items.Commit(1);
        model.Displayed(0, up[0]);
        var cues = new ScrapCollectedCueGate();
        cues.Displayed(0);
        bool claimed = model.Update(0, up[0], EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, true), false, true).Claim;
        Cue(host, attachment, cues, 0, true);
        int posts = PickupRowsHud.Posted.Count;
        attachment.Dispose();
        ScrapCollectedSlotTransition back = model.Update(0, up[0], EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Stock, false), true, true);
        check(claimed && posts == 1 && !up[0].forceRenderingOff && !HudSuppressionRegistry.IsSuppressed(claim) && back.Release && back.TintOnHandback
            && PickupRowsHud.Posted.Count == posts,
            "DR8a: Hairline to Vanilla mid-display gives the hologram back, releases the root's claim, hands the stock box back tinted and posts nothing");

        // Vanilla to Hairline: a popup that began under Vanilla is still up beside the first. The new attachment hides both
        // holograms, the consumer's model claims the stock box again and no row posts for the popup that began unthemed.
        host.Items.Capture(1, new ScrapCollectedCardItem("Large axle", 80, true, false, null));
        host.Items.Commit(2);
        Renderer[] vanillaUp = host.Spawn(1);
        model.Displayed(1, vanillaUp[0]);
        cues.Displayed(1);
        bool unthemed = cues.Take(1, false, model.Update(1, vanillaUp[0], EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Stock, false), true, true).Show);
        var again = new HairlineDropOffAttachment(host, host.Root.transform);
        ScrapCollectedSlotTransition reclaim = model.Update(1, vanillaUp[0], EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, true), false, true);
        Cue(host, again, cues, 1, reclaim.Show);
        check(!unthemed && vanillaUp[0].forceRenderingOff && up[0].forceRenderingOff && reclaim.Claim
            && HudSuppressionRegistry.IsHeldBy(host.Root.GetComponent<CanvasGroup>(), HudSuppressionHolders.PrefabTheme)
            && PickupRowsHud.Posted.Count == posts,
            "DR8b: Vanilla to Hairline mid-display hides every hologram up, claims the stock box and posts no row");
        again.Dispose();
    }

    // Starts a row on an empty recording and binds a fresh attachment to the host's root.
    private static HairlineDropOffAttachment Attach(FakeHost host)
    {
        PickupRowsHud.Posted.Clear();
        return new HairlineDropOffAttachment(host, host.Root.transform);
    }

    // One consumer refresh of a card under a theme: the cue plays when the gate gives it, with the host's cue card set.
    private static void Cue(FakeHost host, HairlineDropOffAttachment attachment, ScrapCollectedCueGate cues, int card, bool shown)
    {
        if (!cues.Take(card, true, shown))
            return;
        host.Cue = card;
        try { attachment.Play(HudMotionCue.Show); }
        finally { host.Cue = -1; }
    }

    // The consumer's root and its three mirrored cards, and each stock box's item container where vanilla spawns the
    // hologram (outside the consumer root, as in game).
    private sealed class FakeHost : IScrapCollectedThemeHost
    {
        internal readonly GameObject Root = new GameObject("Y4NGZ_ScrapCollected");
        internal readonly RectTransform[] Frames = new RectTransform[ScrapCollectedCards.Count];
        internal readonly Transform[] Containers = new Transform[ScrapCollectedCards.Count];
        internal readonly ScrapCollectedCardItems Items = new ScrapCollectedCardItems();
        internal int Cue = -1;

        internal FakeHost()
        {
            for (int i = 0; i < ScrapCollectedCards.Count; i++)
            {
                Frames[i] = (RectTransform)new GameObject("ScrapSlot" + i).transform;
                Frames[i].SetParent(Root.transform, false);
                Containers[i] = new GameObject("itemObjectContainer" + i).transform;
            }
        }

        // A new hologram under the card's container: a renderer on its root and one on a child, as an item prefab has.
        internal Renderer[] Spawn(int card)
        {
            var item = new GameObject("Hologram");
            item.transform.SetParent(Containers[card], false);
            var part = new GameObject("Part");
            part.transform.SetParent(item.transform, false);
            return new[] { item.AddComponent<Renderer>(), part.AddComponent<Renderer>() };
        }

        public int CardCount => ScrapCollectedCards.Count;

        public RectTransform GetCardRect(int index) => Frames[index];

        public TextMeshProUGUI GetCardHeader(int index) => null;

        public TextMeshProUGUI GetCardValue(int index) => null;

        public ScrapCollectedCardItem? GetCardItem(int index) =>
            Items.TryGet(index, out ScrapCollectedCardItem item) ? item : (ScrapCollectedCardItem?)null;

        public Transform GetCardItemAnchor(int index) => Containers[index];

        public int CueCard => Cue;
    }
}
