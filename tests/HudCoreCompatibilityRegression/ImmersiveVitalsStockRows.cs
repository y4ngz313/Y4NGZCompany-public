using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The Immersive vitals' stock claim (VisorVitalsStock over the real VisorStockLeaves, Core's hide-only claim and the
// suppression registry) on a corner shaped as vanilla's TopLeftCorner, with the push-to-talk icon and the CRITICAL INJURY
// caption beside it: every child no other claim owns hides, a mod's included, the children the hotbar, the utility slot,
// the notifications, the planet card, the clock and the compass own are never touched, the weight's child and the caption
// follow the small warning triangle and the Oxygen mod's meter the oxygen row, and the corner itself stays vanilla's. The
// vitals attachment, which reads those conditions and writes the hit flash back, is plugin-only. Every message starts
// with its row id (VV-S1:).
internal static class ImmersiveVitalsStockRows
{
    internal static void Run(Action<bool, string> check)
    {
        HUDManager previous = HUDManager.Instance;
        Func<string, bool> probe = HudKnownOwnerRegistration.StockPartProbe;
        try
        {
            ClaimHidesEveryPieceNoOtherClaimOwns(check);
            NoHudModChangesTheClaim(check);
            HitFlashGoesBackAtVanillasAlpha(check);
            WeightAndCaptionWaitForTheSmallTriangle(check);
            CaptionWaitsForItsCue(check);
            OxygenMeterOnlyWhileTheRowDraws(check);
            ChildrenNoCodeNamesHide(check);
            ChildAddedLaterHidesOnTheNextRefresh(check);
            OwnedChildrenAreNeverTouched(check);
            BatteryReadoutStaysTheHotbars(check);
            VanillasHideStaysVanillas(check);
            RefreshAllocatesNothing(check);
            CanvasChildHides(check);
            SameCountSwapFindsTheOwnersAgain(check);
            NoHudClaimsNothingUntilOneExists(check);
            DestroyedLastChildIsLetGo(check);
        }
        finally
        {
            HUDManager.Instance = previous;
            HudKnownOwnerRegistration.InstallStockPartProbe(probe);
        }
    }

    // The corner's own pieces the frame draws (the hit flash, the health figure, the sprint meter, the body-part glow and
    // the weight) and the push-to-talk icon and caption beside it are hidden, each at alpha 0 under one suppressed group,
    // through refreshes; the corner's group and HUD element are never written; the claim's end hands every one back.
    private static void ClaimHidesEveryPieceNoOtherClaimOwns(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        VisorStockLeaves claim = corner.Claim();
        string hidden = corner.Hidden();
        bool counted = HudSuppressionRegistry.SuppressedGroupCount == baseline + 8;
        claim.Refresh();
        claim.Refresh();
        bool held = corner.Hidden() == hidden && HudSuppressionRegistry.SuppressedGroupCount == baseline + 8;
        bool rootKept = corner.Untouched(corner.Root) && corner.Hud.PlayerInfo.targetAlpha == 1f;
        claim.Dispose();
        bool back = HudSuppressionRegistry.SuppressedGroupCount == baseline && corner.AllBack() && corner.Untouched(corner.Root);
        check(hidden == Corner.VanillaHidden && counted && held && rootKept && back,
            $"VV-S1: the vitals' claim must hide exactly [{Corner.VanillaHidden}] (eight groups suppressed, each at alpha 0) and keep them through refreshes, never write the corner's own group or its HUD element, and hand every node back on its end (hidden [{hidden}], counted {counted}, held {held}, rootKept {rootKept}, back {back}).");
        corner.Dispose();
    }

    // The claim asks no mod: with every HUD mod the tint steps aside for loaded, alone or together, it hides the same
    // pieces, so nothing vanilla shows beside a mod's own drawing.
    private static void NoHudModChangesTheClaim(Action<bool, string> check)
    {
        string[] mods =
        {
            HudKnownOwnerRegistration.PlayerHudTweaksGuid, HudKnownOwnerRegistration.LethalHudGuid,
            HudKnownOwnerRegistration.InsanityDisplayGuid, HudKnownOwnerRegistration.OxygenGuid,
            HudKnownOwnerRegistration.EladsHudGuid,
        };
        var failed = new List<string>();
        for (int set = -1; set <= mods.Length; set++)
        {
            var loaded = new HashSet<string>(set < 0 ? new string[0] : set == mods.Length ? mods : new[] { mods[set] });
            HudKnownOwnerRegistration.InstallStockPartProbe(loaded.Contains);
            var corner = new Corner(HUDManager.Instance = new HUDManager());
            VisorStockLeaves claim = corner.Claim();
            claim.Refresh();
            if (corner.Hidden() != Corner.VanillaHidden)
                failed.Add($"{string.Join(" + ", loaded)}: [{corner.Hidden()}]");
            claim.Dispose();
            corner.Dispose();
        }

        check(failed.Count == 0,
            $"VV-S2: with no HUD mod, each of PlayerHUDTweaks, LethalHUD, InsanityDisplay, Oxygen and Elad's HUD alone, and all of them, the vitals' claim must hide the same [{Corner.VanillaHidden}] (differs: {string.Join("; ", failed)}).");
    }

    // The hit flash handed back takes vanilla's alpha for the health now; vanilla writes it only when health changes.
    private static void HitFlashGoesBackAtVanillasAlpha(Action<bool, string> check)
    {
        var cases = new (int Health, float Alpha)[] { (100, 0f), (150, 0f), (99, 0.01f), (40, 0.6f), (1, 0.99f), (0, 1f) };
        var wrong = new List<string>();
        foreach ((int health, float alpha) in cases)
        {
            float got = VisorVitalsStock.SelfRedAlpha(health);
            if (Math.Abs(got - alpha) > 0.0001f)
                wrong.Add($"{health} -> {got}");
        }

        check(wrong.Count == 0,
            $"VV-S3: the hit flash's alpha handed back must be vanilla's UpdateHealthUI one, the missing share below 100 and none from 100 up (wrong: {string.Join(", ", wrong)}).");
    }

    // The weight's child and the caption are the vitals' only while the bundle's small warning triangle copied: claimed
    // when it is there, left alone when it is not, and handed back on the refresh after it goes; the rest stays hidden.
    private static void WeightAndCaptionWaitForTheSmallTriangle(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager()) { SmallTriangle = false };
        VisorStockLeaves claim = corner.Claim();
        bool without = corner.Untouched(corner.WeightUI) && corner.Untouched(corner.CaptionText)
            && corner.Untouched(corner.CaptionFrame) && corner.Hidden() == "SelfRed, Self, SprintMeter, RedGlowBodyParts, PTTIcon";
        corner.SmallTriangle = true;
        claim.Refresh();
        bool with = corner.Hidden() == Corner.VanillaHidden;
        corner.SmallTriangle = false;
        claim.Refresh();
        bool gone = corner.Back(corner.WeightUI) && corner.Back(corner.CaptionText) && corner.Back(corner.CaptionFrame)
            && corner.IsHidden(corner.Self) && corner.IsHidden(corner.PushToTalk);
        claim.Dispose();
        check(without && with && gone,
            $"VV-S4: without the small warning triangle the vitals' claim must leave the weight's child and the caption untouched while it hides the rest and the push-to-talk icon, take both once the triangle is there, and hand both back on the refresh after it goes (without {without}, with {with}, gone {gone}).");
        corner.Dispose();
    }

    // The caption's cue comes through the health cue hook: without it the caption stays vanilla's while the weight, which
    // needs no cue, and the push-to-talk icon are still taken.
    private static void CaptionWaitsForItsCue(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager()) { CaptionCue = false };
        VisorStockLeaves claim = corner.Claim();
        bool unhooked = corner.Untouched(corner.CaptionText) && corner.Untouched(corner.CaptionFrame)
            && corner.IsHidden(corner.WeightUI) && corner.IsHidden(corner.PushToTalk);
        corner.CaptionCue = true;
        claim.Refresh();
        bool hooked = corner.IsHidden(corner.CaptionText) && corner.IsHidden(corner.CaptionFrame);
        claim.Dispose();
        check(unhooked && hooked,
            $"VV-S5: while the health cue hook is not applied the vitals' claim must leave the caption's text and frame untouched and still hide the weight and the push-to-talk icon, and take the caption once it is applied (unhooked {unhooked}, hooked {hooked}).");
        corner.Dispose();
    }

    // The Oxygen mod's meter is the vitals' only while their oxygen row draws; the sprint meter and InsanityDisplay's meter
    // beside it are hidden either way.
    private static void OxygenMeterOnlyWhileTheRowDraws(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        Transform oxygen = corner.AddChild(VisorVitalsStock.OxygenMeterPath);
        Transform insanity = corner.AddChild("InsanityMeter");
        VisorStockLeaves claim = corner.Claim();
        bool noRow = corner.Untouched(oxygen) && corner.IsHidden(corner.SprintMeter) && corner.IsHidden(insanity);
        claim.Dispose();
        corner.Row = true;
        claim = corner.Claim();
        bool row = corner.IsHidden(oxygen) && corner.IsHidden(corner.SprintMeter) && corner.IsHidden(insanity);
        claim.Dispose();
        check(noRow && row,
            $"VV-S6: the vitals' claim must leave the Oxygen mod's meter untouched while the oxygen row does not draw and hide it while it does, the sprint meter and InsanityDisplay's meter hidden either way (noRow {noRow}, row {row}).");
        corner.Dispose();
    }

    // Children no code names, as mods add them beside vanilla's: GeneralImprovements' health number, InsanityDisplay's
    // meter, PlayerHUDTweaks' weight copy and an unknown one, all hidden with vanilla's pieces.
    private static void ChildrenNoCodeNamesHide(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        Transform[] mods = { corner.AddChild("HPUI"), corner.AddChild("InsanityMeter"), corner.AddChild("PHTWeightUIClone"), corner.AddChild("SomeModPanel") };
        VisorStockLeaves claim = corner.Claim();
        string names = corner.Hidden();
        bool hidden = Array.TrueForAll(mods, corner.IsHidden) && names.StartsWith(Corner.VanillaHiddenInCorner, StringComparison.Ordinal);
        claim.Dispose();
        bool back = Array.TrueForAll(mods, corner.Back);
        check(hidden && back,
            $"VV-S7: a mod's children under the corner (HPUI, InsanityMeter, PHTWeightUIClone, an unknown panel) must be hidden with vanilla's pieces and handed back with them (hidden {hidden} [{names}], back {back}).");
        corner.Dispose();
    }

    // A child a mod adds after the claim began hides on the next refresh; one inserted ahead of the others shifts every
    // index, and still each piece stays hidden and each owned child untouched.
    private static void ChildAddedLaterHidesOnTheNextRefresh(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        VisorStockLeaves claim = corner.Claim();
        claim.Refresh();
        Transform late = corner.AddChild("HPUI");
        bool before = corner.Untouched(late);
        claim.Refresh();
        bool after = corner.IsHidden(late) && corner.Hidden() == Corner.VanillaHiddenInCorner + ", HPUI, " + Corner.VanillaHiddenOutside;
        Transform first = corner.AddChild("LateFirst");
        first.SetSiblingIndex(0);
        claim.Refresh();
        bool shifted = corner.Hidden() == "LateFirst, " + Corner.VanillaHiddenInCorner + ", HPUI, " + Corner.VanillaHiddenOutside
            && corner.OwnedUntouched();
        claim.Dispose();
        bool back = corner.AllBack();
        check(before && after && shifted && back,
            $"VV-S8: a child added under the corner after the claim began must be hidden on the next refresh, and one inserted first must be hidden too with every other piece still hidden and no owned child touched, all handed back on the claim's end (before {before}, after {after}, shifted {shifted}, back {back}).");
        corner.Dispose();
    }

    // The children other claims own (the battery readout and its unlit gauge, the utility slot, the status text, the
    // planet card, the clock, the compass), found by the HUDManager field each holds, are never given a group, written or
    // suppressed: through the weight and oxygen flipping, the planet card leaving the corner and coming back, and the claim's
    // end, also when every field-found child carries another name.
    private static void OwnedChildrenAreNeverTouched(Action<bool, string> check)
    {
        var failed = new List<string>();
        foreach (bool renamed in new[] { false, true })
        {
            var corner = new Corner(HUDManager.Instance = new HUDManager(), renamed);
            VisorStockLeaves claim = corner.Claim();
            bool claimed = corner.OwnedUntouched() && corner.Hidden() == Corner.VanillaHidden;
            corner.SmallTriangle = false;
            corner.Row = true;
            claim.Refresh();
            corner.SmallTriangle = true;
            claim.Refresh();
            bool flipped = corner.OwnedUntouched();
            int index = corner.Card.GetSiblingIndex();
            corner.Card.SetParent(corner.Container, false);
            claim.Refresh();
            bool cardOut = corner.OwnedUntouched() && corner.Hidden() == Corner.VanillaHidden;
            corner.Card.SetParent(corner.Root, false);
            corner.Card.SetSiblingIndex(index);
            claim.Refresh();
            bool cardBack = corner.OwnedUntouched() && corner.Hidden() == Corner.VanillaHidden;
            claim.Dispose();
            bool ended = corner.OwnedUntouched() && corner.AllBack();
            if (!(claimed && flipped && cardOut && cardBack && ended))
                failed.Add($"renamed {renamed}: claimed {claimed}, flipped {flipped}, cardOut {cardOut}, cardBack {cardBack}, ended {ended}");
            corner.Dispose();
        }

        check(failed.Count == 0,
            $"VV-S9: the corner's children the hotbar, the utility slot, the notifications, the planet card, the clock and the compass own, found by HUDManager's fields, must never get a group, an alpha write or a suppression from the vitals' claim, under vanilla's names or others ({string.Join("; ", failed)}).");
    }

    // The frame hotbar's real battery claim beside the live vitals claim: it hides the lit icon and meter and the unlit
    // gauge while it holds and hands all three back whole when it lets go, the vitals' claim never holding any of them.
    private static void BatteryReadoutStaysTheHotbars(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        VisorStockLeaves vitals = corner.Claim();
        Transform icon = corner.Hud.batteryIcon.transform;
        Transform meter = corner.Hud.batteryMeter.transform;
        var battery = new VisorStockLeaves(corner.Container, VisorBatteryStock.Count,
            (root, i) => VisorBatteryStock.Find(i, icon, meter, corner.Root));
        vitals.Refresh();
        bool held = corner.IsHidden(icon) && corner.IsHidden(meter) && corner.IsHidden(corner.Gauge)
            && corner.Untouched(corner.Batteries);
        battery.Dispose();
        vitals.Refresh();
        bool back = (object)icon.GetComponent<CanvasGroup>() == null && (object)meter.GetComponent<CanvasGroup>() == null
            && corner.Back(corner.Gauge) && corner.Untouched(corner.Batteries) && corner.Hidden() == Corner.VanillaHidden;
        vitals.Dispose();
        check(held && back,
            $"VV-S10: beside the vitals' claim the hotbar's battery claim must hide the lit icon, the lit meter and the unlit gauge, and on its end hand all three back (no group on the lit pair, the gauge's own group at its alpha, unsuppressed) with the vitals' claim taking none of them and never touching the lit readout's own group (held {held}, back {back}).");
        corner.Dispose();
    }

    // Vanilla hides the whole corner through its own group (dead, spectating, the HUD element faded): the vitals' claim
    // and its end never raise the corner or any child, and never write or suppress the corner's group or its element.
    private static void VanillasHideStaysVanillas(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        corner.RootGroup.alpha = 0f;
        corner.Hud.PlayerInfo.targetAlpha = 0f;
        corner.Record(corner.Root);
        VisorStockLeaves claim = corner.Claim();
        claim.Refresh();
        bool held = corner.Untouched(corner.Root) && corner.Hud.PlayerInfo.targetAlpha == 0f && corner.NoneRaised();
        claim.Dispose();
        bool ended = corner.Untouched(corner.Root) && corner.Hud.PlayerInfo.targetAlpha == 0f && corner.NoneRaised()
            && corner.AllBack();
        check(held && ended,
            $"VV-S11: with vanilla's corner hidden (its group at 0, its HUD element's target 0) the vitals' claim must leave the corner's group unwritten and unsuppressed and raise no child above its own alpha, while held and after its end (held {held}, ended {ended}).");
        corner.Dispose();
    }

    // A refresh over an unchanged corner reads each child by index, compares it with the last refresh's and asks no name
    // or path (the stub's path lookup splits a string, so one would show here): nothing is allocated, the caption and a
    // mod's child claimed too.
    private static void RefreshAllocatesNothing(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        corner.AddChild("HPUI");
        VisorStockLeaves claim = corner.Claim();
        for (int i = 0; i < 3; i++)
            claim.Refresh();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
            claim.Refresh();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        bool hidden = corner.Hidden() == Corner.VanillaHiddenInCorner + ", HPUI, " + Corner.VanillaHiddenOutside;
        claim.Dispose();
        check(allocated == 0 && hidden,
            $"VV-S12: 200 refreshes of the vitals' claim over an unchanged corner, each comparing every child with the last refresh's, must allocate nothing and keep its pieces hidden (allocated {allocated} bytes, hidden {hidden}).");
        corner.Dispose();
    }

    // A child with a Canvas of its own, as a mod's meter may carry, hides with the rest and comes back on the claim's end;
    // a claim by named paths, as the other frame surfaces take, still leaves such a node alone.
    private static void CanvasChildHides(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        Transform meter = corner.AddChild("ModMeter");
        meter.gameObject.AddComponent<Canvas>();
        VisorStockLeaves claim = corner.Claim();
        claim.Refresh();
        bool hidden = corner.IsHidden(meter)
            && corner.Hidden() == Corner.VanillaHiddenInCorner + ", ModMeter, " + Corner.VanillaHiddenOutside;
        claim.Dispose();
        bool back = corner.AllBack();
        var named = new VisorStockLeaves(corner.Root, new[] { "ModMeter" });
        bool namedLeft = corner.Untouched(meter);
        named.Dispose();
        check(hidden && back && namedLeft,
            $"VV-S13: a corner child with its own Canvas (a mod's meter) must be hidden by the vitals' claim with the rest and handed back on its end, while a claim by named paths still leaves such a node alone (hidden {hidden}, back {back}, namedLeft {namedLeft}).");
        corner.Dispose();
    }

    // The planet card comes back under the corner in the same refresh a mod's child leaves it (the card's mount restoring
    // it beside a DestroyImmediate), the count unchanged: the card is its owner's again and never touched. Then the card
    // leaves as a mod's child arrives, the count unchanged again: the new child hides.
    private static void SameCountSwapFindsTheOwnersAgain(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        Transform mod = corner.AddChild("HPUI");
        int index = corner.Card.GetSiblingIndex();
        corner.Card.SetParent(corner.Container, false);
        VisorStockLeaves claim = corner.Claim();
        claim.Refresh();
        int count = corner.Root.childCount;
        UnityEngine.Object.DestroyImmediate(mod.gameObject);
        corner.Card.SetParent(corner.Root, false);
        corner.Card.SetSiblingIndex(index);
        bool sameCount = corner.Root.childCount == count;
        claim.Refresh();
        bool cardKept = corner.Untouched(corner.Card) && corner.Hidden() == Corner.VanillaHidden;
        corner.Card.SetParent(corner.Container, false);
        Transform late = corner.AddChild("LateMod");
        sameCount &= corner.Root.childCount == count;
        claim.Refresh();
        bool lateHidden = corner.IsHidden(late) && corner.Untouched(corner.Card)
            && corner.Hidden() == Corner.VanillaHiddenInCorner + ", LateMod, " + Corner.VanillaHiddenOutside;
        claim.Dispose();
        bool back = corner.AllBack() && corner.OwnedUntouched();
        check(sameCount && cardKept && lateHidden && back,
            $"VV-S14: with the corner's child count unchanged, the planet card arriving as a mod's child leaves must be left to its owner, untouched, and a mod's child arriving as the card leaves must be hidden, everything handed back on the claim's end (sameCount {sameCount}, cardKept {cardKept}, lateHidden {lateHidden}, back {back}).");
        corner.Dispose();
    }

    // A claim refreshed before the HUD exists claims nothing under the corner and remembers no owner; the first refresh
    // with the HUD leaves the owned children to their owners and hides the rest.
    private static void NoHudClaimsNothingUntilOneExists(Action<bool, string> check)
    {
        var hud = new HUDManager();
        var corner = new Corner(hud);
        HUDManager.Instance = null;
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        VisorStockLeaves claim = corner.Claim();
        claim.Refresh();
        bool none = HudSuppressionRegistry.SuppressedGroupCount == baseline && corner.Nodes().TrueForAll(corner.Untouched);
        HUDManager.Instance = hud;
        claim.Refresh();
        bool owners = corner.OwnedUntouched() && corner.Hidden() == Corner.VanillaHidden;
        claim.Dispose();
        bool back = corner.AllBack() && HudSuppressionRegistry.SuppressedGroupCount == baseline;
        check(none && owners && back,
            $"VV-S15: refreshed while no HUD exists the vitals' claim must hide nothing, and once the HUD exists it must leave the battery readout, the utility slot, the status text, the planet card, the clock and the compass untouched and hide [{Corner.VanillaHidden}] (none {none}, owners {owners}, back {back}).");
        corner.Dispose();
    }

    // A mod's child destroyed while it is the corner's last is let go on the next refresh, its node reported then and not
    // again at the claim's end.
    private static void DestroyedLastChildIsLetGo(Action<bool, string> check)
    {
        var corner = new Corner(HUDManager.Instance = new HUDManager());
        Transform mod = corner.AddChild("HPUI");
        var released = new List<Transform>();
        VisorStockLeaves claim = corner.Claim(released.Add);
        UnityEngine.Object.DestroyImmediate(mod.gameObject);
        claim.Refresh();
        bool letGo = released.Count == 1 && ReferenceEquals(released[0], mod) && corner.Hidden() == Corner.VanillaHidden;
        claim.Dispose();
        bool once = released.FindAll(node => ReferenceEquals(node, mod)).Count == 1 && released.Count == 9 && corner.AllBack();
        check(letGo && once,
            $"VV-S16: a mod's child destroyed as the corner's last child must have its claim let go and its node reported on the next refresh, and not again when the claim ends (letGo {letGo}, once {once}, released {released.Count}).");
        corner.Dispose();
    }

    /// <summary>
    /// Vanilla's top-left as the claim sees it: the corner (PlayerInfo's group and HUD element) under the HUD container,
    /// its children in authored order with each HUDManager field on its node, the hit flash, the lit readout and the unlit
    /// gauge carrying groups of their own, the clock and the compass inactive, and beside it the push-to-talk icon and the
    /// caption's two nodes. renamed gives every child another claim owns but the unlit gauge, each found by a field,
    /// another name. The flags are what the vitals draw, read by the claim on every refresh.
    /// </summary>
    internal sealed class Corner : IDisposable
    {
        internal const string VanillaHiddenInCorner = "SelfRed, Self, SprintMeter, RedGlowBodyParts, WeightUI";
        internal const string VanillaHiddenOutside = "PTTIcon, TipLeft1, Image (1)";
        internal const string VanillaHidden = VanillaHiddenInCorner + ", " + VanillaHiddenOutside;

        private readonly Dictionary<Transform, (CanvasGroup Group, float Alpha, int Writes)> _authored =
            new Dictionary<Transform, (CanvasGroup Group, float Alpha, int Writes)>();

        internal Corner(HUDManager hud, bool renamed = false)
        {
            string suffix = renamed ? " (Clone)" : string.Empty;
            Hud = hud;
            Container = new GameObject("IngamePlayerHUD").transform;
            hud.HUDContainer = Container.gameObject;
            Root = Node(Container, "TopLeftCorner");
            RootGroup = Root.gameObject.AddComponent<CanvasGroup>();
            hud.PlayerInfo = new HUDElement { canvasGroup = RootGroup };

            SelfRed = Node(Root, "SelfRed");
            SelfRed.gameObject.AddComponent<CanvasGroup>().alpha = 0.4f;
            Self = Node(Root, "Self");
            SprintMeter = Node(Root, "SprintMeter");
            Gauge = Node(Root, VisorBatteryStock.GaugePath);
            Gauge.gameObject.AddComponent<CanvasGroup>().alpha = 0.8f;
            Batteries = Node(Root, "Batteries" + suffix);
            Batteries.gameObject.AddComponent<CanvasGroup>();
            hud.batteryIcon = Node(Batteries, "BatteryIcon").gameObject.AddComponent<UnityEngine.UI.Image>();
            hud.batteryMeter = Node(Batteries, "BatteryMeter").gameObject.AddComponent<UnityEngine.UI.Image>();
            Node(Root, "RedGlowBodyParts");
            Clock = Node(Root, "Clock" + suffix);
            hud.clockNumber = Node(Clock, "TimeNumber").gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            Clock.gameObject.SetActive(false);
            Card = Node(Root, "CinematicGraphics" + suffix);
            hud.planetIntroAnimator = Card.gameObject.AddComponent<Animator>();
            WeightUI = Node(Root, "WeightUI");
            hud.weightCounter = Node(WeightUI, "Weight").gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            Compass = Node(Root, "Compass" + suffix);
            hud.compassImage = Node(Node(Compass, "Container"), "Image").gameObject.AddComponent<UnityEngine.UI.RawImage>();
            Compass.gameObject.SetActive(false);
            Status = Node(Root, "StatusEffects" + suffix);
            hud.statusEffectText = Node(Status, "StatusEffectText").gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            Utility = Node(Root, "UtilitySlot" + suffix);
            Transform slot = Node(Utility, "Slot4Items");
            hud.itemOnlySlotIconFrame = slot.gameObject.AddComponent<UnityEngine.UI.Image>();
            hud.itemOnlySlotIcon = Node(slot, "icon (1)").gameObject.AddComponent<UnityEngine.UI.Image>();

            PushToTalk = Node(Node(Container, "BottomMiddle"), "PTTIcon");
            hud.PTTIcon = PushToTalk.gameObject.AddComponent<UnityEngine.UI.Image>();
            Transform injury = Node(Node(Container, "SpecialHUDGraphics"), "CriticalInjury");
            CaptionText = Node(injury, "TipLeft1");
            CaptionFrame = Node(injury, "Image (1)");

            Record(Root);
            foreach (Transform node in Nodes())
                Record(node);
        }

        internal bool SmallTriangle { get; set; } = true;

        internal bool CaptionCue { get; set; } = true;

        internal bool Row { get; set; }

        internal HUDManager Hud { get; }

        internal Transform Container { get; }

        internal Transform Root { get; }

        internal CanvasGroup RootGroup { get; }

        internal Transform SelfRed { get; }

        internal Transform Self { get; }

        internal Transform SprintMeter { get; }

        internal Transform Gauge { get; }

        internal Transform Batteries { get; }

        internal Transform Clock { get; }

        internal Transform Card { get; }

        internal Transform WeightUI { get; }

        internal Transform Compass { get; }

        internal Transform Status { get; }

        internal Transform Utility { get; }

        internal Transform PushToTalk { get; }

        internal Transform CaptionText { get; }

        internal Transform CaptionFrame { get; }

        // The vitals' claim as the attachment takes it, over these flags.
        internal VisorStockLeaves Claim(Action<Transform> released = null) =>
            VisorVitalsStock.Claim(Root, () => SmallTriangle, () => CaptionCue, () => Row, released);

        // A child added last under the corner, as a mod adds one, recorded as authored.
        internal Transform AddChild(string name)
        {
            Transform node = Node(Root, name);
            Record(node);
            return node;
        }

        // Remembers the node's group, alpha and alpha writes as they are now.
        internal void Record(Transform node)
        {
            CanvasGroup group = node.GetComponent<CanvasGroup>();
            _authored[node] = (object)group != null ? (group, group.alpha, group.AlphaWrites) : (null, 1f, 0);
        }

        // The corner's children in order, then the push-to-talk icon and the caption's text and frame.
        internal List<Transform> Nodes()
        {
            var nodes = new List<Transform>();
            for (int i = 0; i < Root.childCount; i++)
                nodes.Add(Root.GetChild(i));
            nodes.Add(PushToTalk);
            nodes.Add(CaptionText);
            nodes.Add(CaptionFrame);
            return nodes;
        }

        // The names of the nodes hidden now, in Nodes' order.
        internal string Hidden()
        {
            var names = new List<string>();
            foreach (Transform node in Nodes())
            {
                if (IsHidden(node))
                    names.Add(node.name);
            }

            return string.Join(", ", names);
        }

        internal bool IsHidden(Transform node)
        {
            CanvasGroup group = node.GetComponent<CanvasGroup>();
            return (object)group != null && HudSuppressionRegistry.IsSuppressed(group) && group.alpha == 0f;
        }

        // The node holds the group it was recorded with (none added, none left) at its recorded alpha, unsuppressed.
        internal bool Back(Transform node)
        {
            (CanvasGroup group, float alpha, int _) = _authored[node];
            return ReferenceEquals(node.GetComponent<CanvasGroup>(), group)
                && ((object)group == null || (group.alpha == alpha && !HudSuppressionRegistry.IsSuppressed(group)));
        }

        // Back, and its group's alpha never written since it was recorded.
        internal bool Untouched(Transform node) =>
            Back(node) && ((object)_authored[node].Group == null || _authored[node].Group.AlphaWrites == _authored[node].Writes);

        internal bool AllBack() => Nodes().TrueForAll(Back);

        internal bool OwnedUntouched() =>
            Array.TrueForAll(new[] { Gauge, Batteries, Clock, Card, Compass, Status, Utility }, Untouched);

        // No node's group stands above the alpha it was recorded with.
        internal bool NoneRaised() => Nodes().TrueForAll(node =>
        {
            CanvasGroup group = node.GetComponent<CanvasGroup>();
            return (object)group == null || group.alpha <= _authored[node].Alpha;
        });

        public void Dispose() => UnityEngine.Object.DestroyImmediate(Container.gameObject);

        private static Transform Node(Transform parent, string name)
        {
            Transform node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }
    }
}
