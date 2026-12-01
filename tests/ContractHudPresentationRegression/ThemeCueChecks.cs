using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1523 H4. The motion cues the contract card and alert belt raise for an attached theme package
// (ContractHudThemeBinding, ContractHudBeltCuePolicy), the stock arrival flash a theme Intro replaces,
// the themed belt placement policy (ContractHudSkinPolicy) and the restyle hooks, run against the real
// Core UITheme sources. Every message starts with its row id (H4-Kn:) so a failure names its row.
internal static class ThemeCueChecks
{
    private const float Scale = .75f;
    private const string Hex = "#FFFFFF";

    internal static void Run(Action<bool, string> check)
    {
        PlayReachesOnlyTheThemedSlot(check);
        BeltCuesFollowTheTransition(check);
        ThemeIntroReplacesTheStockFlash(check);
        BeltPlacementPolicy(check);
        RestyleHooks(check);
        BeltStateReplaysToANewAttachment(check);
        Reset();
    }

    private static void Reset()
    {
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
    }

    // A subscribed binding under Hairline, whose package supplies the given renderers (null: none),
    // with its card and belt roots bound.
    private static ContractHudThemeBinding Bound(RecordingRenderer card, RecordingRenderer belt)
    {
        Reset();
        var package = new CardThemePackage(HudTheme.Hairline);
        if (card != null) package.With(HudSurface.ContractCard, card);
        if (belt != null) package.With(HudSurface.EscalationBelt, belt);
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var binding = new ContractHudThemeBinding();
        binding.Subscribe();
        binding.BindCard(new Transform());
        binding.BindBelt(new Transform());
        return binding;
    }

    private static void PlayReachesOnlyTheThemedSlot(Action<bool, string> check)
    {
        // Vanilla requested: the registered renderers never attach, so nothing can be played.
        Reset();
        var idleCard = new RecordingRenderer();
        var idleBelt = new RecordingRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, idleCard)
            .With(HudSurface.EscalationBelt, idleBelt));
        var vanilla = new ContractHudThemeBinding();
        vanilla.Subscribe();
        vanilla.BindCard(new Transform());
        vanilla.BindBelt(new Transform());
        check(vanilla.PlayCard(HudMotionCue.Intro) == 0f && vanilla.PlayBelt(HudMotionCue.Show) == 0f
            && idleCard.Attachments.Count == 0 && idleBelt.Attachments.Count == 0,
            "H4-K1: unthemed, PlayCard and PlayBelt must return 0 s and reach no renderer.");
        vanilla.Unsubscribe();

        var cardOnly = new RecordingRenderer();
        var themedCard = Bound(cardOnly, null);
        cardOnly.Attachments[0].PlaySeconds = 2f;
        check(themedCard.PlayBelt(HudMotionCue.Escalate) == 0f && cardOnly.Attachments[0].Plays.Count == 0,
            "H4-K1: an unthemed belt beside a themed card must return 0 s and never play on the card's attachment.");
        themedCard.Unsubscribe();

        var beltOnly = new RecordingRenderer();
        var themedBelt = Bound(null, beltOnly);
        beltOnly.Attachments[0].PlaySeconds = 2f;
        check(themedBelt.PlayCard(HudMotionCue.Intro) == 0f && beltOnly.Attachments[0].Plays.Count == 0,
            "H4-K1: an unthemed card beside a themed belt must return 0 s and never play on the belt's attachment.");
        themedBelt.Unsubscribe();

        var card = new RecordingRenderer();
        var belt = new RecordingRenderer();
        var themed = Bound(card, belt);
        RecordingAttachment cardView = card.Attachments[0];
        RecordingAttachment beltView = belt.Attachments[0];
        cardView.PlaySeconds = 2.15f;
        beltView.PlaySeconds = .4f;
        float intro = themed.PlayCard(HudMotionCue.Intro);
        check(intro == 2.15f && Same(cardView.Plays, HudMotionCue.Intro) && beltView.Plays.Count == 0,
            "H4-K1: a themed card must play the cue once on its own attachment only and return its seconds.");
        float escalate = themed.PlayBelt(HudMotionCue.Escalate);
        check(escalate == .4f && Same(beltView.Plays, HudMotionCue.Escalate) && Same(cardView.Plays, HudMotionCue.Intro),
            "H4-K1: a themed belt must play the cue once on its own attachment only and return its seconds.");

        cardView.PlayThrows = true;
        float thrown = float.NaN;
        bool escaped = false;
        try
        {
            thrown = themed.PlayCard(HudMotionCue.Intro);
        }
        catch (Exception)
        {
            escaped = true;
        }
        check(!escaped && thrown == 0f && cardView.Plays.Count == 2,
            "H4-K1: a throwing theme Play must be isolated and count as 0 s.");
        cardView.PlayThrows = false;

        bool rejected = true;
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
        {
            cardView.PlaySeconds = bad;
            beltView.PlaySeconds = bad;
            rejected &= themed.PlayCard(HudMotionCue.Intro) == 0f && themed.PlayBelt(HudMotionCue.Show) == 0f;
        }
        check(rejected, "H4-K1: a NaN, infinite or negative Play must count as 0 s.");
        themed.Unsubscribe();

        // A scene change destroys the card with the HUD before anything rebinds it.
        var doomedCard = new RecordingRenderer();
        var doomed = Bound(doomedCard, null);
        doomedCard.Attachments[0].PlaySeconds = 1f;
        Transform.DestroyImmediate(doomed.Card.Root);
        check(doomed.PlayCard(HudMotionCue.Intro) == 0f && doomedCard.Attachments[0].Plays.Count == 0,
            "H4-K1: a card root destroyed with the HUD must not be played.");
        doomed.Unsubscribe();
    }

    private static void BeltCuesFollowTheTransition(Action<bool, string> check)
    {
        const ContractHudBeltCues None = ContractHudBeltCues.None;
        const ContractHudBeltCues Show = ContractHudBeltCues.Show;
        const ContractHudBeltCues Escalate = ContractHudBeltCues.Escalate;
        const ContractHudBeltCues Warning = ContractHudBeltCues.Warning;
        const ContractHudBeltCues Hide = ContractHudBeltCues.Hide;

        check(ContractHudBeltCuePolicy.For(false, true, true, false, false) == (Show | Escalate),
            "H4-K2: a first show must raise Show and Escalate.");
        check(ContractHudBeltCuePolicy.For(false, true, true, false, true) == (Show | Escalate | Warning),
            "H4-K2: a first show with a lethal segment must raise Show, Escalate and Warning.");
        check(ContractHudBeltCuePolicy.For(true, true, false, false, false) == None
            && ContractHudBeltCuePolicy.For(true, true, false, true, true) == None,
            "H4-K2: a progress-only change (same message, lethal state unchanged) must raise nothing.");
        check(ContractHudBeltCuePolicy.For(true, true, true, false, false) == Escalate
            && ContractHudBeltCuePolicy.For(true, true, true, true, false) == Escalate,
            "H4-K2: a new message on an active belt with no lethal segment must raise Escalate only.");
        check(ContractHudBeltCuePolicy.For(true, true, true, true, true) == (Escalate | Warning),
            "H4-K2: a new message while a lethal segment persists must raise Escalate and Warning.");
        check(ContractHudBeltCuePolicy.For(true, true, false, false, true) == (Escalate | Warning)
            && ContractHudBeltCuePolicy.For(true, true, true, false, true) == (Escalate | Warning),
            "H4-K2: a lethal segment appearing on an active belt must raise Escalate and Warning.");
        check(ContractHudBeltCuePolicy.For(true, false, false, false, false) == Hide
            && ContractHudBeltCuePolicy.For(true, false, true, true, true) == Hide,
            "H4-K2: hiding an active belt must raise Hide only.");
        check(ContractHudBeltCuePolicy.For(false, false, false, false, false) == None
            && ContractHudBeltCuePolicy.For(false, false, true, false, true) == None,
            "H4-K2: hiding a belt that was not showing must raise nothing.");

        // The belt's reading order: HasLethal before Set, MessageChanged and HasLethal after it.
        var feed = new ContractHudAlertContent();
        bool wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("blacksite", "TEAM INBOUND 1/4", false) }, Hex, Hex);
        ContractHudBeltCues first = ContractHudBeltCuePolicy.For(false, true, feed.MessageChanged, wasLethal, feed.HasLethal);
        wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("blacksite", "TEAM INBOUND 2/4", false) }, Hex, Hex);
        ContractHudBeltCues tick = ContractHudBeltCuePolicy.For(true, true, feed.MessageChanged, wasLethal, feed.HasLethal);
        wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("blacksite", "TEAM INBOUND 2/4", false), Segment("bundy", "STRANGER HUNTING", true) }, Hex, Hex);
        ContractHudBeltCues lethal = ContractHudBeltCuePolicy.For(true, true, feed.MessageChanged, wasLethal, feed.HasLethal);
        check(first == (Show | Escalate) && tick == None && lethal == (Escalate | Warning),
            "H4-K2: fed by the belt's content, a counter tick under the same key must raise nothing and a new lethal source Escalate and Warning.");
        feed.Clear();
        check(!feed.HasLethal, "H4-K2: HasLethal must read false once the content is cleared.");

        var card = new RecordingRenderer();
        var belt = new RecordingRenderer();
        var binding = Bound(card, belt);
        binding.PlayBeltCues(Warning | Show | Escalate);
        check(Same(belt.Attachments[0].Plays, HudMotionCue.Show, HudMotionCue.Escalate, HudMotionCue.Warning)
            && card.Attachments[0].Plays.Count == 0,
            "H4-K2: PlayBeltCues must play Show, Escalate, then Warning on the belt and nothing on a plain card.");
        binding.PlayBeltCues(Hide);
        binding.PlayBeltCues(None);
        check(Same(belt.Attachments[0].Plays, HudMotionCue.Show, HudMotionCue.Escalate, HudMotionCue.Warning, HudMotionCue.Hide)
            && card.Attachments[0].Plays.Count == 0,
            "H4-K2: PlayBeltCues must play a Hide on the belt only, and None must play nothing.");
        binding.Unsubscribe();
    }

    private static void ThemeIntroReplacesTheStockFlash(Action<bool, string> check)
    {
        check(ContractHudArrival.StockFlashFrames(0f) == 2,
            "H4-K3: with no theme Intro (0 s) the stock two-frame border flash must stay.");
        check(ContractHudArrival.StockFlashFrames(2.15f) == 0,
            "H4-K3: a theme Intro that lasts must replace the stock border flash.");
    }

    private static void BeltPlacementPolicy(Action<bool, string> check)
    {
        const float Stock = 38f + 6f;
        const float StockPushDown = (38f + 6f) * .75f;
        bool unthemedExact = true;
        foreach (float measured in new[] { 0f, 44f, 120f, -8f, float.NaN })
            unthemedExact &= BitConverter.SingleToInt32Bits(ContractHudSkinPolicy.BeltPushDown(false, Stock, measured, Scale))
                == BitConverter.SingleToInt32Bits(StockPushDown);
        check(unthemedExact, "H4-K4: unthemed, the push-down must be (38 + 6) x 0.75 bit for bit, whatever was measured.");
        check(ContractHudSkinPolicy.BeltPushDown(true, Stock, 0f, Scale) == 0f,
            "H4-K4: a themed belt docked under the card must not push the card down.");
        check(ContractHudSkinPolicy.BeltPushDown(true, Stock, 50f, Scale) == 50f * Scale
            && ContractHudSkinPolicy.BeltPushDown(true, Stock, float.NaN, Scale) == 0f
            && ContractHudSkinPolicy.BeltPushDown(true, Stock, -3f, Scale) == 0f,
            "H4-K4: a themed belt above the card must push it down by its measured reach at the settled scale, and a bad measure by nothing.");

        bool vanillaExact = true;
        foreach (var s in new[]
        {
            (Settled: true, ScaleY: .75f, SizeY: 200f, Docked: 0f, Top: 57f),
            (Settled: false, ScaleY: 1.35f, SizeY: 190f, Docked: 163.7f, Top: 57.3f),
            (Settled: true, ScaleY: .6812f, SizeY: 231.37f, Docked: 0f, Top: 24.91f),
        })
        {
            float before = PreH4ReservedTop(true, true, 1f, s.Settled, s.ScaleY, s.SizeY, s.Docked, s.Top, 18f);
            float omitted = ContractHudSkinPolicy.ReservedPromptTop(true, true, 1f, s.Settled, s.ScaleY, s.SizeY, s.Docked, s.Top, 18f);
            float zero = ContractHudSkinPolicy.ReservedPromptTop(true, true, 1f, s.Settled, s.ScaleY, s.SizeY, s.Docked, s.Top, 18f, 0f);
            vanillaExact &= BitConverter.SingleToInt32Bits(omitted) == BitConverter.SingleToInt32Bits(before)
                && BitConverter.SingleToInt32Bits(zero) == BitConverter.SingleToInt32Bits(before);
        }
        check(vanillaExact, "H4-K4: with no belt below the card, the prompt reservation must equal the pre-H4 formula bit for bit.");

        float settledBefore = PreH4ReservedTop(true, true, 1f, true, .75f, 200f, 0f, 24f, 18f);
        float settledBelow = ContractHudSkinPolicy.ReservedPromptTop(true, true, 1f, true, .75f, 200f, 0f, 24f, 18f, 44f);
        float arrivingBefore = PreH4ReservedTop(true, true, 1f, false, 1.35f, 190f, 160f, 24f, 18f);
        float arrivingBelow = ContractHudSkinPolicy.ReservedPromptTop(true, true, 1f, false, 1.35f, 190f, 160f, 24f, 18f, 44f);
        check(Near(settledBelow, settledBefore + 44f * .75f) && Near(arrivingBelow, arrivingBefore + 44f * .75f),
            "H4-K4: a themed belt 44 units below the card must add 44 x the card's scale (the docked 0.75 during arrival).");
        check(ContractHudSkinPolicy.ReservedPromptTop(false, true, 1f, true, .75f, 200f, 0f, 24f, 18f, 44f) == 0f,
            "H4-K4: a hidden card must reserve nothing, belt below or not.");
    }

    private static void RestyleHooks(Action<bool, string> check)
    {
        var card = new RecordingRenderer();
        var belt = new RecordingRenderer();
        var binding = Bound(card, belt);
        int cardBefore = card.Attachments[0].Refreshes;
        int beltBefore = belt.Attachments[0].Refreshes;
        binding.RefreshStyle();
        check(card.Attachments[0].Refreshes == cardBefore + 1 && belt.Attachments[0].Refreshes == beltBefore + 1
            && card.Attachments.Count == 1 && belt.Attachments.Count == 1,
            "H4-K5: RefreshStyle must refresh the card's and the belt's attachments once each.");
        binding.Unsubscribe();

        Reset();
        var plain = new ContractHudThemeBinding();
        var plainCard = new Transform();
        var plainBelt = new Transform();
        bool threw = false;
        try
        {
            plain.RefreshStyle();
            plain.BindCard(plainCard);
            plain.BindBelt(plainBelt);
            plain.RefreshStyle();
        }
        catch (Exception)
        {
            threw = true;
        }
        check(!threw && !plain.Card.IsThemed && !plain.Belt.IsThemed
            && ReferenceEquals(plain.Card.Root, plainCard) && ReferenceEquals(plain.Belt.Root, plainBelt),
            "H4-K5: unbound or unthemed, RefreshStyle must do nothing and keep both views bound.");

        // Restyled: once per package change that swapped an attachment.
        Reset();
        var hairlineCard = new RecordingRenderer();
        var hairlineBelt = new RecordingRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, hairlineCard)
            .With(HudSurface.EscalationBelt, hairlineBelt));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var restyled = new ContractHudThemeBinding();
        int restyles = 0;
        restyled.Restyled = () => restyles++;
        restyled.Subscribe();
        restyled.BindCard(new Transform());
        restyled.BindBelt(new Transform());
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(restyles == 1 && !restyled.Card.IsThemed && !restyled.Belt.IsThemed,
            "H4-K5: a switch to Vanilla that releases both attachments must restyle exactly once.");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(restyles == 2 && hairlineCard.Attachments.Count == 2 && hairlineBelt.Attachments.Count == 2,
            "H4-K5: a theme switch that attaches the card and belt again must restyle exactly once.");
        restyled.Unsubscribe();
    }

    // #1523 S11. The capture: a lethal belt's Hairline Warning was lost on a Hairline -> Vanilla -> Hairline
    // round trip, because the new attachment never saw the transition that raised it. Row id S11-K1.
    private static void BeltStateReplaysToANewAttachment(Action<bool, string> check)
    {
        check(ContractHudBeltCuePolicy.Steady(true, true) == ContractHudBeltCues.Warning
            && ContractHudBeltCuePolicy.Steady(true, false) == ContractHudBeltCues.None
            && ContractHudBeltCuePolicy.Steady(false, true) == ContractHudBeltCues.None
            && ContractHudBeltCuePolicy.Steady(false, false) == ContractHudBeltCues.None,
            "S11-K1: a belt's steady state must be Warning while it shows a lethal segment, and nothing otherwise.");

        Reset();
        var card = new RecordingRenderer();
        var hairlineBelt = new RecordingRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, card)
            .With(HudSurface.EscalationBelt, hairlineBelt));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        // The belt as ContractHudAlertBelt keeps it: its content and whether the strip shows; its
        // transitions below raise their cues in SetSegments' and Hide's reading order.
        var feed = new ContractHudAlertContent();
        bool active = false;
        var binding = new ContractHudThemeBinding();
        binding.BeltSteadyCues = () => ContractHudBeltCuePolicy.Steady(active, feed.HasLethal);
        binding.Subscribe();
        binding.BindCard(new Transform());
        binding.BindBelt(new Transform());
        check(hairlineBelt.Attachments.Count == 1 && hairlineBelt.Attachments[0].Plays.Count == 0,
            "S11-K1: binding a belt that is not showing must replay nothing.");

        // The Stranger hunts: the strip shows with a lethal segment.
        bool wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("bundy", "STRANGER HUNTING", true) }, Hex, Hex);
        active = true;
        binding.PlayBeltCues(ContractHudBeltCuePolicy.For(false, true, feed.MessageChanged, wasLethal, feed.HasLethal));
        check(Same(hairlineBelt.Attachments[0].Plays, HudMotionCue.Show, HudMotionCue.Escalate, HudMotionCue.Warning)
            && card.Attachments[0].Plays.Count == 0,
            "S11-K1: precondition: a lethal strip showing must play Show, Escalate and Warning on the belt and nothing on a plain card.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(hairlineBelt.Attachments.Count == 2 && hairlineBelt.Attachments[0].Plays.Count == 3
            && Same(hairlineBelt.Attachments[1].Plays, HudMotionCue.Warning)
            && card.Attachments.Count == 2 && card.Attachments[1].Plays.Count == 0,
            "S11-K1: a Hairline -> Vanilla -> Hairline round trip on a lethal belt must play Warning exactly once on the new belt attachment and nothing on a new plain card.");

        binding.BindBelt(new Transform());
        check(hairlineBelt.Attachments.Count == 3 && Same(hairlineBelt.Attachments[2].Plays, HudMotionCue.Warning),
            "S11-K1: re-binding a lethal belt to a new root must play Warning exactly once on the new attachment.");

        // The lethal source leaves while another message stays: the belt still shows, unwarned.
        wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("blacksite", "TEAM INBOUND 2/4", false) }, Hex, Hex);
        binding.PlayBeltCues(ContractHudBeltCuePolicy.For(true, true, feed.MessageChanged, wasLethal, feed.HasLethal));
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(hairlineBelt.Attachments.Count == 4 && hairlineBelt.Attachments[3].Plays.Count == 0,
            "S11-K1: a theme switch on a showing belt with no lethal segment must replay nothing.");

        // A lethal strip hidden (a round end), then a theme switch.
        feed.Set(new[] { Segment("bundy", "STRANGER HUNTING", true) }, Hex, Hex);
        binding.PlayBeltCues(ContractHudBeltCuePolicy.For(true, true, feed.MessageChanged, false, feed.HasLethal));
        feed.Clear();
        active = false;
        binding.PlayBeltCues(ContractHudBeltCuePolicy.For(true, false, false, false, false));
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(hairlineBelt.Attachments.Count == 5 && hairlineBelt.Attachments[4].Plays.Count == 0,
            "S11-K1: a theme switch on a hidden belt must replay nothing.");
        binding.Unsubscribe();

        // #1523 W1b. A prefab card (Hairline's) dips its belt glyph on Warning: it hears the belt's Warning,
        // and only that, on the transition and once more on the new card the replay after a switch finds.
        Reset();
        var prefabCard = new RecordingRenderer(prefabCard: true);
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, prefabCard)
            .With(HudSurface.EscalationBelt, new RecordingRenderer()));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var prefab = new ContractHudThemeBinding();
        prefab.BeltSteadyCues = () => ContractHudBeltCuePolicy.Steady(active, feed.HasLethal);
        prefab.Subscribe();
        prefab.BindCard(new Transform());
        prefab.BindBelt(new Transform());
        wasLethal = feed.HasLethal;
        feed.Set(new[] { Segment("bundy", "STRANGER HUNTING", true) }, Hex, Hex);
        active = true;
        prefab.PlayBeltCues(ContractHudBeltCuePolicy.For(false, true, feed.MessageChanged, wasLethal, feed.HasLethal));
        check(prefabCard.Attachments.Count == 1 && Same(prefabCard.Attachments[0].Plays, HudMotionCue.Warning),
            "S11-K1: a lethal strip showing must play Warning, and only Warning, on a prefab card.");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(prefabCard.Attachments.Count == 2 && prefabCard.Attachments[0].Plays.Count == 1
            && Same(prefabCard.Attachments[1].Plays, HudMotionCue.Warning),
            "S11-K1: a Hairline -> Vanilla -> Hairline round trip on a lethal belt must play Warning exactly once on the new prefab card.");
        prefab.Unsubscribe();
    }

    // ContractHudSkinPolicy.ReservedPromptTop as it stood before H4: the Vanilla reservation must not drift.
    private static float PreH4ReservedTop(bool showing, bool visible, float alpha, bool settled,
        float localScaleY, float sizeY, float dockedHeight, float settledTopAbs, float clearance)
    {
        if (!showing || !visible || alpha <= 0.001f)
            return 0f;
        float scale = settled ? localScaleY : .75f;
        float effectiveHeight = (settled ? sizeY : dockedHeight) * scale;
        return settledTopAbs + effectiveHeight + clearance;
    }

    private static ContractHudAlertSegment Segment(string key, string text, bool lethal)
        => new ContractHudAlertSegment { Key = key, Text = text, Lethal = lethal };

    private static bool Same(List<HudMotionCue> plays, params HudMotionCue[] expected)
    {
        if (plays.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (plays[i] != expected[i])
                return false;
        }
        return true;
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < .001f;
}
