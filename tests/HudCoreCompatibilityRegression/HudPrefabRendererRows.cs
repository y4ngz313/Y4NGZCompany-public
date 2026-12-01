using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using ClockPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ClockPath;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;
using ControlTipsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ControlTipsPath;
using HotbarPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.HotbarPath;
using NotificationPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.NotificationPath;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;
using VitalsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.VitalsPath;

// #1523 S1: the prefab-backed renderers against prefabs built from the real contract table. Every
// message starts with its row id (P1:) so a failure names its row.
internal static partial class HudPrefabRendererRows
{
    internal static void Run(Action<bool, string> check)
    {
        AttachInstantiatesOnceAndHidesTheStockView(check);
        UnbindDestroysTheInstanceAndDisposesTheLeaseOnce(check);
        VanillaHandsTheStockViewBackInTheSameSync(check);
        QuotaRebindStaysInvisibleUntilShown(check);
        IncompletePrefabLeavesTheSurfaceVanilla(check);
        EmptyRentLeavesTheSurfaceVanilla(check);
        SettersAndCuesReachTheContractPaths(check);
        SelectedSlotCrossfadesOverATenthOfASecond(check);
        ClockPrefabFromTheBriefNeedsItsMaskAndContainerGroup(check);
        HeldGroupsAreLeftAloneAndHealOnTheNextReplay(check);
        HeldTargetsFollowVanillaToTheLastRelease(check);
        HideOnlyClaimsOnlyWhileItsCarrierDraws(check);
        HotbarReplayDrawsOnlyUnlockedSlots(check);
        ScanDrawsPooledNodesFromConsumerPoints(check);
        ScanNodeCarriesItsDistance(check);
        ScanSweepRingFollowsTheProgress(check);
        ScanTotalBarFillsTheFraction(check);
        ScanThreatCornersMarkOnlyThreatNodes(check);
        ScanThreatPulseWritesOnlyThreatCorners(check);
        ScanPinDrawsItsBracketTagAndBarcode(check);
        ScanEdgePinPutsItsTagInward(check);
        ScanAdvanceAllocatesNothing(check);
        ScanTextChangeKeepsDecoding(check);
        ScanShowDistanceFlipKeepsDecoding(check);
        ScanThreatTagsFlipKeepsDecoding(check);
        ScanTotalMotion(check);
        NotificationsStackPooledCardsAndReportLaneClipLengths(check);
        NotificationLaneAlphaWritesOnlyItsLaneGroup(check);
        ControlTipsDrawLinesAndTheGrabCursor(check);
        ContractCardHangsUnderItsRootAndHidesOnlyNamedChildren(check);
        ContractMarksLandAtOnce(check);
        HairlineReaderMarksFollowTheSourceAtOnce(check);
        ContractRowTextsTakeTheHudUnderlay(check);
        HairlineSideRevealSurvivesLiveThemeSwitch(check);
        HairlineSideRevealCountSurvivesRebindAndRebuild(check);
        ContractCardWidthRuleClampsStepsAndGrows(check);
        ContractCardFitsItsPlateToTheWidestLiveLine(check);
        ContractCardWidensAtTheSameHeight(check);
        PreP3ContractCardPrefabLeavesTheCardVanilla(check);
        ContractCardBeltShownDirtiesItsHeightOnce(check);
        ContractCardReadWhileInactiveStaysProvisional(check);
        SurfaceSourceReachesEveryAttachment(check);
        OptionalPointAbsentAttachesAndItsSetterDoesNothing(check);
        ChatHidesOnlyItsPlateAndLogAndKeepsTheFieldWorking(check);
        ChatWidthRuleFloorsStepsAndClamps(check);
        ChatFitsItsBoxToTheWidestLine(check);
        VitalsMicHidesTheStockPushToTalkIconOnlyWhileBound(check);
        TimedSuppressionFadesOutUnderTheHold(check);
        ReleaseMidFadeOutTurnsAroundToTheLatestTarget(check);
        HoldArrivingMidFadeInKeepsTheFirstObserverSnapshot(check);
        ForceRestoreMidFadeLandsEveryGroupAndLeavesNoHolder(check);
        TimedFloorHoldFadesDownToTheFloor(check);
        FloorHoldNeverBrightensADimmerGroup(check);
        HolderWithoutAFloorHidesTheGroupUntilItLetsGo(check);
        LastFloorReleaseRestoresThePreHoldState(check);
        LatestCallPerHolderDecidesItsFloor(check);
        ReassertPutsAVanillaWriteBackOnTheFloor(check);
        ForceRestoreEndsAFloorHold(check);
        HandBackAlphaIsWhatTheLastReleaseHandsBack(check);
        HUDManager.Instance = null;
    }

    private static void AttachInstantiatesOnceAndHidesTheStockView(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        fixture.Slot.Bind(fixture.StockObject.transform);
        check(fixture.Slot.IsThemed && fixture.Slot.Attachment is IHudVitalsView && fixture.Canvas.childCount == 1
            && UnityEngine.Object.Instantiated.Count == 1 && fixture.Source.Rents == 1,
            "P1: binding a stock view must instantiate the prefab exactly once under the theme canvas and rent it once.");
        check(fixture.Stock.alpha == 0f && fixture.Element.targetAlpha == 0f,
            "P1: while attached, the stock CanvasGroup and its HUDElement target must read 0.");

        bool changed = fixture.Slot.Sync() | fixture.Slot.SyncIfChanged();
        fixture.Slot.Refresh();
        check(!changed && fixture.Canvas.childCount == 1 && UnityEngine.Object.Instantiated.Count == 1
            && fixture.Source.Rents == 1 && fixture.Stock.alpha == 0f,
            "P1: Sync, SyncIfChanged and Refresh without a change must not create a second instance or rent again.");

        // Vanilla's PingHUDElement raised the target and HUDManager's lerp moved the stock view.
        fixture.Element.targetAlpha = 1f;
        fixture.Stock.alpha = 0.3f;
        fixture.Slot.Refresh();
        check(fixture.Stock.alpha == 0f && fixture.Element.targetAlpha == 0f && fixture.Canvas.childCount == 1,
            "P1: Refresh must hide the stock view again after vanilla raised it, without a second instance.");
        fixture.Slot.Unbind();
    }

    private static void UnbindDestroysTheInstanceAndDisposesTheLeaseOnce(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject instance = fixture.Instance;
        HudSurfaceAttachment attachment = fixture.Slot.Attachment;

        bool attached = (object)instance != null && instance != null;

        fixture.Slot.Unbind();
        check(attached && instance == null && fixture.Canvas.childCount == 0 && fixture.Source.Leases.Count == 1
            && fixture.Source.Leases[0].Disposals == 1,
            "P2: Unbind must destroy the instance and dispose its lease exactly once.");
        check(fixture.Source.Leases[0].LiveAtDispose == 0,
            "P2: Unbind must destroy the instance before it disposes the lease, since the lease may close the bundle.");
        check(fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P2: Unbind must hand the stock view back as it was and leave no suppression behind.");

        attachment.Dispose();
        check(fixture.Source.Leases[0].Disposals == 1 && fixture.Stock.alpha == 0.6f,
            "P2: a second Dispose must be a no-op.");

        // A stock root without its own CanvasGroup gets one for the claim and loses it again.
        var bare = new GameObject("BareStock");
        fixture.Slot.Bind(bare.transform);
        CanvasGroup added = bare.GetComponent<CanvasGroup>();
        bool hidden = (object)added != null && added.alpha == 0f;
        fixture.Slot.Unbind();
        check(hidden && (object)bare.GetComponent<CanvasGroup>() == null && fixture.Source.Leases[1].Disposals == 1
            && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P2: a stock root without a CanvasGroup must get one hidden while attached and lose it on Unbind.");

        // The theme canvas went down with a scene unload and took the instance with it.
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject orphan = fixture.Instance;
        UnityEngine.Object.DestroyImmediate(fixture.Canvas.gameObject);
        bool gone = (object)orphan != null && orphan == null;
        fixture.Slot.Unbind();
        check(gone && fixture.Source.Leases.Count == 3 && fixture.Source.Leases[2].Disposals == 1
            && fixture.Stock.alpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P2: an instance already destroyed with its canvas must still have its lease disposed once and the stock view handed back.");
    }

    private static void VanillaHandsTheStockViewBackInTheSameSync(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        fixture.Slot.Bind(fixture.StockObject.transform);
        GameObject first = fixture.Instance;
        bool hidden = fixture.Stock.alpha == 0f && (object)first != null;

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        bool released = fixture.Slot.Sync();
        check(hidden && released && !fixture.Slot.IsThemed && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f
            && first == null && fixture.Canvas.childCount == 0 && fixture.Source.Leases[0].Disposals == 1,
            "P3: requesting Vanilla must restore the stock alpha 0.6 and destroy the instance within that Sync call.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        fixture.Slot.Sync();
        GameObject second = fixture.Instance;
        bool rethemed = fixture.Slot.IsThemed && fixture.Stock.alpha == 0f && (object)second != null && second != null;

        HudThemePackages.Unregister(fixture.Package);
        released = fixture.Slot.Sync();
        check(rethemed && released && !fixture.Slot.IsThemed && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f
            && second == null && fixture.Canvas.childCount == 0 && fixture.Source.Leases[1].Disposals == 1
            && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P3: unregistering the active package must restore the stock alpha 0.6 and destroy the instance within that Sync call.");
        fixture.Slot.Unbind();
    }

    private static void QuotaRebindStaysInvisibleUntilShown(Action<bool, string> check)
    {
        GameObject prefab = ContractPrefab(HudPrefabContract.QuotaBanners);
        // G3c authors the root and DaysLeft at alpha 1; Hidden is a motionless hold with write defaults off.
        prefab.GetComponent<CanvasGroup>().alpha = 1f;
        prefab.transform.Find(HudPrefabContract.QuotaBannersPath.DaysLeft).GetComponent<CanvasGroup>().alpha = 1f;
        prefab.GetComponent<Animator>().States.Add("Hidden");
        var fixture = new PrefabFixture(HudSurface.Quota, HudPrefabContract.QuotaBanners, prefab: prefab);
        try
        {
            fixture.Slot.Bind(fixture.StockObject.transform);
            var view = (IHudQuotaBannersView)fixture.Slot.Attachment;
            view.SetDaysLeft("1", "Day Left");
            view.SetUrgent(true);
            fixture.Slot.Refresh();
            check(!fixture.Instance.activeInHierarchy,
                "QB1: attaching an idle quota view and mirroring its retained days text must draw nothing before Show.");

            fixture.Slot.Attachment.Play(HudMotionCue.Show);
            check(fixture.Instance.activeInHierarchy
                && fixture.Instance.GetComponent<Animator>().GetBool(Animator.StringToHash(HudPrefabContract.Param.Urgent)),
                "QB1: the first Show must reveal the quota banner with urgency supplied while it was inactive.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            fixture.Slot.Sync();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            fixture.Slot.Sync();
            view = (IHudQuotaBannersView)fixture.Slot.Attachment;
            view.SetDaysLeft("3", "Days Left");
            view.SetUrgent(false);
            fixture.Slot.Refresh();
            check(!fixture.Instance.activeInHierarchy,
                "QB1: rebinding Hairline while no banner is active must not draw stale days text from the motionless Hidden state.");

            fixture.Slot.Attachment.Play(HudMotionCue.Show);
            check(fixture.Instance.activeInHierarchy
                && fixture.Instance.transform.Find(HudPrefabContract.QuotaBannersPath.DaysValue).GetComponent<TextMeshProUGUI>().text == "3"
                && !fixture.Instance.GetComponent<Animator>().GetBool(Animator.StringToHash(HudPrefabContract.Param.Urgent)),
                "QB1: the next Show after an idle rebind must reveal the current days text and current calm urgency.");
        }
        finally
        {
            fixture.Slot.Unbind();
            HudThemeContractRows.Reset();
        }
    }

    private static void IncompletePrefabLeavesTheSurfaceVanilla(Action<bool, string> check)
    {
        const string gap = "Vitals: Battery/Meter lacks Image";
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals, VitalsPath.BatteryMeter);
        int before = Logged(gap);

        fixture.Slot.Bind(fixture.StockObject.transform);
        check(!fixture.Slot.IsThemed && !fixture.Renderer.IsComplete && fixture.Stock.alpha == 0.6f
            && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P4: a Vitals prefab missing Battery/Meter must not attach, must turn IsComplete false and must leave the stock view untouched.");
        check(UnityEngine.Object.Instantiated.Count == 1 && UnityEngine.Object.Instantiated[0] == null
            && fixture.Canvas.childCount == 0 && fixture.Source.Leases.Count == 1 && fixture.Source.Leases[0].Disposals == 1,
            "P4: the incomplete instance must be destroyed and its lease disposed once.");
        check(fixture.Source.Leases[0].LiveAtDispose == 0,
            "P4: a rejected attach must destroy the instance before it disposes the lease, since the lease may close the bundle.");

        fixture.Slot.Bind(new GameObject("OtherStock").transform);
        check(!fixture.Slot.IsThemed && fixture.Source.Rents == 1 && Logged(gap) - before == 1,
            "P4: the gap must be logged once, naming Battery/Meter, across two binds, and the second bind must rent nothing.");
        fixture.Slot.Unbind();

        // #1523 amendment 9: Frame and Index each carry the CanvasGroup the selection crossfade drives.
        const string frameGap = "Hotbar: Slot0/Frame lacks CanvasGroup";
        var hotbar = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar,
            HotbarPath.SlotChild(0, HotbarPath.Frame), omittedComponent: "UnityEngine.CanvasGroup");
        int warnings = Debug.Warnings;
        int frameBefore = Logged(frameGap);
        hotbar.Slot.Bind(hotbar.StockObject.transform);
        check(!hotbar.Slot.IsThemed && !hotbar.Renderer.IsComplete && hotbar.Stock.alpha == 0.6f
            && hotbar.Canvas.childCount == 0 && hotbar.Source.Leases[0].Disposals == 1
            && Logged(frameGap) - frameBefore == 1 && Debug.Warnings - warnings == 1,
            "P4: a Hotbar prefab whose Slot0/Frame lacks its CanvasGroup must be rejected with exactly one warning naming Slot0/Frame lacks CanvasGroup.");
        hotbar.Slot.Unbind();
    }

    private static void EmptyRentLeavesTheSurfaceVanilla(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        fixture.Source.RentsNothing = true;
        fixture.Slot.Bind(fixture.StockObject.transform);
        check(!fixture.Slot.IsThemed && fixture.Source.Rents == 1 && fixture.Renderer.IsComplete
            && UnityEngine.Object.Instantiated.Count == 0 && fixture.Canvas.childCount == 0 && fixture.Stock.alpha == 0.6f,
            "P5: a source that rents nothing must leave the surface vanilla with no instance.");
        fixture.Slot.Unbind();

        fixture.Source.RentsNothing = false;
        fixture.Source.Prefab = null;
        fixture.Slot.Bind(fixture.StockObject.transform);
        check(!fixture.Slot.IsThemed && fixture.Source.Leases.Count == 1 && fixture.Source.Leases[0].Disposals == 1
            && UnityEngine.Object.Instantiated.Count == 0 && fixture.Canvas.childCount == 0 && fixture.Stock.alpha == 0.6f,
            "P5: a lease without a prefab must be disposed and leave the surface vanilla with no instance.");
        fixture.Slot.Unbind();
    }

    private static void SettersAndCuesReachTheContractPaths(Action<bool, string> check)
    {
        var vitals = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        vitals.Slot.Bind(vitals.StockObject.transform);
        var view = (IHudVitalsView)vitals.Slot.Attachment;
        GameObject instance = vitals.Instance;
        TextMeshProUGUI hp = Get<TextMeshProUGUI>(instance, VitalsPath.HpText);
        Image tick = Get<Image>(instance, VitalsPath.HpTick);
        Animator animator = instance.GetComponent<Animator>();
        check(hp.richText && Get<TextMeshProUGUI>(instance, VitalsPath.WeightText).richText
            && Get<TextMeshProUGUI>(instance, VitalsPath.BatteryPct).richText,
            "P6: #1523 P5 Vitals must enable rich text at bind for HP, weight and battery percentage labels authored with it off.");

        // The tick marks any injury (v6 sheet 31 draws it at 62 HP), so it holds at 99 and clears at 100.
        view.SetHealth(62);
        bool injured = hp.text == "62 HP" && tick.enabled;
        view.SetHealth(99);
        injured &= hp.text == "99 HP" && tick.enabled;
        view.SetHealth(100);
        bool healthy = hp.text == "100 HP" && !tick.enabled;
        CanvasGroup batteryRow = Get<CanvasGroup>(instance, VitalsPath.Battery);
        Image meter = Get<Image>(instance, VitalsPath.BatteryMeter);
        view.SetBattery(false, 0.25f, "10%");
        bool batteryHidden = batteryRow.alpha == 0f && meter.fillAmount == 0.25f;
        view.SetBattery(true, 1.5f, "72%");
        bool battery = batteryHidden && batteryRow.alpha == 1f && meter.fillAmount == 1f
            && Get<TextMeshProUGUI>(instance, VitalsPath.BatteryPct).text == "72%";
        CanvasGroup utilityBox = Get<CanvasGroup>(instance, VitalsPath.Utility);
        Image utilityIcon = Get<Image>(instance, VitalsPath.UtilityIcon);
        var utilitySprite = new Sprite();
        view.SetUtility(true, utilitySprite);
        bool utilityShown = utilityBox.alpha == 1f && utilityIcon.enabled && ReferenceEquals(utilityIcon.sprite, utilitySprite);
        view.SetUtility(false, null);
        bool utility = utilityShown && utilityBox.alpha == 0f && !utilityIcon.enabled;
        check(injured && healthy && battery && utility,
            "P6: Vitals setters must write the HP text, the tick below 100 only, the battery row and the utility box (shown with its item icon, hidden without one) at their contract paths.");

        float seconds = view.Play(HudMotionCue.Damage) + view.Play(HudMotionCue.CriticalHit)
            + view.Play(HudMotionCue.BlinkOn) + view.Play(HudMotionCue.Select);
        check(seconds == 0f && Same(animator.Calls, "SmallHit", "CriticalHit", "blink=true"),
            "P6: Vitals must forward Damage as SmallHit, CriticalHit and BlinkOn to the prefab Animator, ignore other cues and return 0 s.");

        vitals.Slot.Unbind();
        view.SetHealth(7);
        view.Play(HudMotionCue.SmallHit);
        check(hp.text == "100 HP" && animator.Calls.Count == 3,
            "P6: setters and cues must do nothing once the instance is destroyed.");

        var hotbar = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar);
        hotbar.Slot.Bind(hotbar.StockObject.transform);
        var bar = (IHudHotbarView)hotbar.Slot.Attachment;
        instance = hotbar.Instance;
        CanvasGroup slot6Group = Get<CanvasGroup>(instance, HotbarPath.Slot(6));
        // Slot4..7 are authored inactive and must still bind.
        bool bound = bar != null && ActiveSlots(instance) == 4;
        for (int n = 0; n < HotbarPath.SlotCount; n++)
        {
            check(!Get<TextMeshProUGUI>(instance, HotbarPath.SlotChild(n, HotbarPath.Index)).richText,
                "P6: #1523 P5 Hotbar's authored-only slot index must keep its rich text setting: " + n + ".");
        }
        check(!Get<TextMeshProUGUI>(instance, HotbarPath.HandsFull).richText,
            "P6: #1523 P5 Hotbar's authored-only HandsFull label must keep its rich text setting.");
        bar.SetSlotCount(6);
        bool six = ActiveSlots(instance) == 6 && slot6Group.alpha == 1f;
        bar.SetSlotCount(4);
        bool four = ActiveSlots(instance) == 4;
        bar.SetSlotCount(0);
        bool none = ActiveSlots(instance) == 0;
        bar.SetSlotCount(8);
        bool eight = ActiveSlots(instance) == 8 && slot6Group.alpha == 1f;
        bar.SetSlotCount(-1);
        bool negative = ActiveSlots(instance) == 0;
        bar.SetSlotCount(99);
        bool clamped = ActiveSlots(instance) == 8;
        check(bound && six && four && none && eight && negative && clamped,
            "P6: Hotbar SetSlotCount(unlocked) must activate exactly Slot0..Slot<unlocked-1> (inactive-authored slots still bind) for 6, 4, 0 and 8, clamp -1 to 0 and 99 to 8, and leave each slot's CanvasGroup as authored.");

        // A slot hidden while selected must not fade its stale selection out once it is unlocked again.
        CanvasGroup selected5 = Get<CanvasGroup>(instance, HotbarPath.SlotChild(5, HotbarPath.Selected));
        bar.SetSlotCount(6);
        bar.SetSlot(5, null, true);
        bool selectedBefore = selected5.alpha == 1f;
        bar.SetSlotCount(4);
        bar.SetSlotCount(6);
        bar.SetSlot(5, null, false);
        HudPrefabSelectionFader hiddenFader = instance.GetComponent<HudPrefabSelectionFader>();
        check(selectedBefore && selected5.alpha == 0f && Get<CanvasGroup>(instance, HotbarPath.SlotChild(5, HotbarPath.Frame)).alpha == 1f
            && ((object)hiddenFader == null || !hiddenFader.enabled),
            "P6: a slot hidden by a lower unlocked count must forget its selection, so its first SetSlot once shown again snaps to the live pose instead of fading from the stale one.");
        bar.SetSlotCount(4);

        Image icon = Get<Image>(instance, HotbarPath.SlotChild(2, HotbarPath.Icon));
        bar.SetSlot(2, null, false);
        bool empty = !icon.enabled;
        var sprite = new Sprite();
        bar.SetSlot(2, sprite, false);
        bar.SetSlot(HotbarPath.SlotCount, null, true);
        bar.SetSlot(-1, null, true);
        bool slotted = empty && ReferenceEquals(icon.sprite, sprite) && icon.enabled;
        float select = bar.Play(HudMotionCue.Select);
        check(slotted && select == 0f && instance.GetComponent<Animator>().Calls.Count == 0,
            "P6: Hotbar must show a slot's icon only when it has one, ignore an index outside 0..7 and skip an absent Select trigger.");
        hotbar.Slot.Unbind();

        var clock = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock);
        clock.Slot.Bind(clock.StockObject.transform);
        var dial = (IHudClockView)clock.Slot.Attachment;
        instance = clock.Instance;
        check(Get<TextMeshProUGUI>(instance, ClockPath.Time).richText,
            "P6: #1523 P5 Clock must enable rich text at bind for its time label authored with it off.");
        RawImage tape = Get<RawImage>(instance, ClockPath.CompassTape);
        tape.uvRect = new Rect(0.1f, 0.25f, 0.5f, 2f);
        dial.SetHeading(0.75f);
        Rect uv = tape.uvRect;
        check(uv.x == 0.75f && uv.y == 0f && uv.width == 1f && uv.height == 1f,
            "P6: SetHeading must set the 360-degree tape's uvRect to (uv, 0, 1, 1).");

        dial.SetVisible(true);
        float cues = dial.Play(HudMotionCue.Hide) + dial.Play(HudMotionCue.Intro);
        dial.SetVisible(true);
        dial.SetAlpha(0.4f);
        dial.SetCompassAlpha(0.4f);
        check(cues == 0f && Same(instance.GetComponent<Animator>().Calls, "visible=true", "visible=false", "visible=true")
            && instance.GetComponent<CanvasGroup>().alpha == 0.4f
            && DrawnAlpha(instance, ClockPath.Time) == 0.4f && DrawnAlpha(instance, ClockPath.CompassTape) == 0.4f,
            "P6: Clock's first SetVisible(true) must reach the Animator although its default state is visible, Hide and Intro must drive visible, an unchanged value must not repeat, and SetAlpha and SetCompassAlpha at one alpha must write it to the root, each part drawing at it.");
        clock.Slot.Unbind();
    }

    private static void SelectedSlotCrossfadesOverATenthOfASecond(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar, withSelect: true);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var bar = (IHudHotbarView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        CanvasGroup one = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Selected));
        CanvasGroup two = Get<CanvasGroup>(instance, HotbarPath.SlotChild(2, HotbarPath.Selected));
        CanvasGroup oneFrame = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Frame));
        CanvasGroup oneIndex = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Index));
        CanvasGroup twoFrame = Get<CanvasGroup>(instance, HotbarPath.SlotChild(2, HotbarPath.Frame));
        CanvasGroup twoIndex = Get<CanvasGroup>(instance, HotbarPath.SlotChild(2, HotbarPath.Index));

        // Every group authored at alpha 1.
        bar.SetSlot(1, null, true);
        bar.SetSlot(2, null, false);
        HudPrefabSelectionFader fader = instance.GetComponent<HudPrefabSelectionFader>();
        check(one.alpha == 1f && two.alpha == 0f && ((object)fader == null || !fader.enabled),
            "P7: a slot's first SetSlot after attach must snap its Selected alpha without starting a fade.");
        check(Complement(one, oneFrame, oneIndex, 0f) && Complement(two, twoFrame, twoIndex, 1f),
            "P7: the snap must set the slot's Frame and Index alpha to 1 - Selected.");

        bar.SetSlot(1, null, false);
        fader = instance.GetComponent<HudPrefabSelectionFader>();
        bool started = (object)fader != null && fader.enabled && one.alpha == 1f;
        fader.Advance(0.05f);
        bool halfway = one.alpha == 0.5f && fader.enabled;
        bool halfwayPose = Complement(one, oneFrame, oneIndex, 0.5f);
        fader.Advance(0.05f);
        check(started && halfway && one.alpha == 0f && !fader.enabled,
            "P7: a selection change must fade on the instance root's fader, be half-way at 0.05 s, land at 0.1 s and disable the fader.");
        check(halfwayPose && Complement(one, oneFrame, oneIndex, 1f),
            "P7: Frame and Index must follow at 1 - Selected half-way (0.5) and once landed (1).");

        bar.SetSlot(2, null, true);
        bool restarted = fader.enabled && two.alpha == 0f;
        fader.Advance(0.03f);
        bool rising = restarted && Near(two.alpha, 0.3f);
        bar.SetSlot(2, null, false);
        bool held = Near(two.alpha, 0.3f) && fader.enabled;
        fader.Advance(0.01f);
        bool falling = Near(two.alpha, 0.2f) && fader.enabled;
        bool reversedPose = NearComplement(two, twoFrame, twoIndex, 0.8f);
        fader.Advance(0.05f);
        check(rising && held && falling && two.alpha == 0f && one.alpha == 0f && !fader.enabled,
            "P7: a reversal mid-fade must turn around from the current alpha, neither snapping nor restarting.");
        check(reversedPose && Complement(two, twoFrame, twoIndex, 1f),
            "P7: Frame and Index must follow at 1 - Selected through a mid-fade reversal (0.8 at Selected 0.2).");

        float seconds = bar.Play(HudMotionCue.Select);
        check(seconds == 0f && Same(instance.GetComponent<Animator>().Calls, "Select"),
            "P7: Select must still forward the optional Select trigger when the controller has it, returning 0 s.");

        fixture.Slot.Unbind();
        check(fader == null, "P7: the fader must be destroyed with the instance.");
    }

    private static void ClockPrefabFromTheBriefNeedsItsMaskAndContainerGroup(Action<bool, string> check)
    {
        var whole = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock);
        whole.Slot.Bind(whole.StockObject.transform);
        check(whole.Slot.IsThemed && whole.Renderer.IsComplete && whole.Slot.Attachment is IHudClockView && whole.Instance != null,
            "P8: the Clock prefab written out from the bind-point brief must attach.");

        // Amendment 3: the Animator owns Container's group; the mod drives only the root's.
        var clock = (IHudClockView)whole.Slot.Attachment;
        clock.SetVisible(false);
        clock.SetAlpha(0.4f);
        clock.SetCompassAlpha(0.4f);
        GameObject instance = whole.Instance;
        CanvasGroup container = instance.transform.Find("Container").GetComponent<CanvasGroup>();
        check(container.alpha == 1f && container.AlphaWrites == 0
            && instance.GetComponent<CanvasGroup>().alpha == 0.4f,
            "P8: SetVisible, SetAlpha and SetCompassAlpha must leave Container's CanvasGroup to the Animator and write the root's.");
        whole.Slot.Unbind();

        ExpectClockRejected(check, "Container/Compass", "UnityEngine.UI.RectMask2D");
        ExpectClockRejected(check, "Container", "UnityEngine.CanvasGroup");
    }

    // component is the contract's full name; the renderer's warning names the short type.
    private static void ExpectClockRejected(Action<bool, string> check, string path, string component)
    {
        string shortName = component.Substring(component.LastIndexOf('.') + 1);
        string gap = "Clock: " + path + " lacks " + shortName;
        var fixture = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock, path, omittedComponent: component);
        int warnings = Debug.Warnings;
        int before = Logged(gap);
        fixture.Slot.Bind(fixture.StockObject.transform);
        check(!fixture.Slot.IsThemed && !fixture.Renderer.IsComplete && fixture.Stock.alpha == 0.6f
            && fixture.Element.targetAlpha == 0.6f && HudSuppressionRegistry.SuppressedGroupCount == 0
            && fixture.Canvas.childCount == 0 && fixture.Source.Leases.Count == 1 && fixture.Source.Leases[0].Disposals == 1
            && Debug.Warnings - warnings == 1 && Logged(gap) - before == 1,
            $"P8: the brief's Clock prefab without {path}'s {shortName} must not attach, must turn IsComplete false, must leave the stock view untouched, must dispose its lease once and must warn once naming '{path} lacks {shortName}'.");
        fixture.Slot.Unbind();
    }

    // #1523 (S3): a monitor takeover suppresses every CanvasGroup on the HUD canvas, the prefab's own
    // included, and hands back the alpha it captured. The consumers replay every setter each frame, so
    // the prefab must leave a held group alone and repair a stale restore on the next identical call.
    private static void HeldGroupsAreLeftAloneAndHealOnTheNextReplay(Action<bool, string> check)
    {
        const string holder = HudSuppressionHolders.MonitorTakeover;
        var vitals = new PrefabFixture(HudSurface.Vitals, HudPrefabContract.Vitals);
        vitals.Slot.Bind(vitals.StockObject.transform);
        var view = (IHudVitalsView)vitals.Slot.Attachment;
        CanvasGroup battery = Get<CanvasGroup>(vitals.Instance, VitalsPath.Battery);
        view.SetBattery(false, 0f, "0%");
        HudSuppressionRegistry.Suppress(battery, holder);
        view.SetBattery(true, 0.5f, "50%");
        bool untouched = battery.alpha == 0f;
        HudSuppressionRegistry.Release(battery, holder);
        bool stale = battery.alpha == 0f;
        view.SetBattery(true, 0.5f, "50%");
        check(untouched && stale && battery.alpha == 1f,
            "P9: a Vitals group another holder suppresses must not be written while held, and the next identical SetBattery after the holder restored a stale alpha must show the row again.");
        vitals.Slot.Unbind();

        var hotbar = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar);
        hotbar.Slot.Bind(hotbar.StockObject.transform);
        var bar = (IHudHotbarView)hotbar.Slot.Attachment;
        GameObject instance = hotbar.Instance;
        CanvasGroup selected = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Selected));
        CanvasGroup frame = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Frame));
        CanvasGroup index = Get<CanvasGroup>(instance, HotbarPath.SlotChild(1, HotbarPath.Index));
        bar.SetSlot(1, null, false);
        HudSuppressionRegistry.Suppress(selected, holder);
        HudSuppressionRegistry.Suppress(frame, holder);
        HudSuppressionRegistry.Suppress(index, holder);
        // The player selects slot 1 during the hold.
        bar.SetSlot(1, null, true);
        HudPrefabSelectionFader fader = instance.GetComponent<HudPrefabSelectionFader>();
        if ((object)fader != null && fader.enabled)
            fader.Advance(0.1f);
        bool held = selected.alpha == 0f && frame.alpha == 0f && index.alpha == 0f;
        HudSuppressionRegistry.Release(selected, holder);
        HudSuppressionRegistry.Release(frame, holder);
        HudSuppressionRegistry.Release(index, holder);
        bool restored = selected.alpha == 0f && frame.alpha == 1f && index.alpha == 1f;
        bar.SetSlot(1, null, true);
        check(held && restored && selected.alpha == 1f && frame.alpha == 0f && index.alpha == 0f,
            "P9: a hotbar selection made while another holder suppresses the slot must not pose or fade it, and the next identical SetSlot after the stale restore must snap Selected to 1 and Frame and Index to 0.");
        hotbar.Slot.Unbind();
        check(HudSuppressionRegistry.SuppressedGroupCount == 0, "P9: the row must leave no suppression behind.");
    }

    // #1523 (S3): vanilla keeps writing a held element's target (FadeUIElement's 0.13 endpoint, a ping
    // back to 1). The writer hook hands each value to the registry, so the last release returns the
    // latest one rather than the target the hold began with, and other holders keep their hold.
    private static void HeldTargetsFollowVanillaToTheLastRelease(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar);
        HUDElement inventory = fixture.Element;
        fixture.Slot.Bind(fixture.StockObject.transform);
        VanillaWritesTarget(inventory, 0.13f);
        fixture.Slot.Refresh();
        bool hidden = fixture.Stock.alpha == 0f && inventory.targetAlpha == 0f;
        fixture.Slot.Unbind();
        check(hidden && inventory.targetAlpha == 0.13f && fixture.Stock.alpha == 0.6f,
            "P10: a target vanilla dims to 0.13 while the prefab holds the Inventory must stay hidden while held and come back as 0.13 on release, not the 0.6 the hold began with.");

        fixture.Slot.Bind(fixture.StockObject.transform);
        VanillaWritesTarget(inventory, 1f);
        fixture.Slot.Refresh();
        hidden = fixture.Stock.alpha == 0f && inventory.targetAlpha == 0f;
        fixture.Slot.Unbind();
        check(hidden && inventory.targetAlpha == 1f,
            "P10: a target vanilla raises from 0.13 to 1 while held must come back as 1 on release.");

        const string takeover = HudSuppressionHolders.MonitorTakeover;
        fixture.Slot.Bind(fixture.StockObject.transform);
        HudSuppressionRegistry.Suppress(fixture.Stock, takeover);
        VanillaWritesTarget(inventory, 0.13f);
        bool kept = !HudSuppressionRegistry.Release(fixture.Stock, takeover)
            && HudSuppressionRegistry.IsSuppressed(fixture.Stock) && fixture.Stock.alpha == 0f;
        VanillaWritesTarget(inventory, 0.5f);
        fixture.Slot.Refresh();
        fixture.Slot.Unbind();
        check(kept && inventory.targetAlpha == 0.5f && !HudSuppressionRegistry.IsSuppressed(fixture.Stock),
            "P10: with the monitor takeover also holding, its release must keep the Inventory hidden, and the prefab's final release must restore the latest target 0.5.");

        bool quiet = !HudSuppressionRegistry.UpdateHeldTarget(inventory, 0.3f) && inventory.targetAlpha == 0.5f;
        check(quiet && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P10: an element nothing holds must be a no-op returning false and leave no suppression behind.");
    }

    // #1631: a timed suppression takes input away at once and fades the alpha out under the hold. Time
    // only moves through HudSuppressionFader.Advance, as P7 drives the selection fader.
    private static void TimedSuppressionFadesOutUnderTheHold(Action<bool, string> check)
    {
        const string holder = "idle-fade";
        CanvasGroup group = new GameObject("Faded").AddComponent<CanvasGroup>();
        group.alpha = 0.8f;
        HudSuppressionRegistry.Suppress(group, holder, null, 0.5f);
        bool immediate = !group.interactable && !group.blocksRaycasts && group.alpha > 0f
            && HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionFader.Advance(0.25f);
        bool midway = group.alpha > 0f && group.alpha < 0.8f;
        HudSuppressionFader.Advance(0.25f);
        check(immediate && midway && group.alpha == 0f && HudSuppressionRegistry.IsSuppressed(group),
            "P24: a timed Suppress must clear interactable and blocksRaycasts at once, then fade the alpha to 0 over the full duration while the group stays suppressed.");
        HudSuppressionRegistry.Release(group, holder);
    }

    // #1631: vanilla's latest target, written while the hold fades out, is where a timed release fades
    // back to, and the release turns the fade around from the live alpha instead of jumping.
    private static void ReleaseMidFadeOutTurnsAroundToTheLatestTarget(Action<bool, string> check)
    {
        const string holder = "idle-fade";
        CanvasGroup group = new GameObject("Inventory").AddComponent<CanvasGroup>();
        group.alpha = 0.6f;
        var element = new HUDElement { canvasGroup = group, targetAlpha = 0.6f };
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f);
        HudSuppressionFader.Advance(0.2f);
        VanillaWritesTarget(element, 1f);
        float before = group.alpha;
        bool released = HudSuppressionRegistry.Release(group, holder, 0.5f);
        HudSuppressionFader.Advance(0.01f);
        bool smooth = Math.Abs(group.alpha - before) < 0.05f;
        HudSuppressionFader.Advance(0.5f);
        check(released && before > 0f && before < 0.6f && smooth && group.alpha == 1f && element.targetAlpha == 1f
                && group.interactable && !HudSuppressionRegistry.IsSuppressed(group),
            "P25: a timed last release mid fade-out must return true, move only a little on its first small step, and settle alpha and element target at the latest held target.");
    }

    // #1631 (#451 across a fade): a hold arriving while a released group fades back in adopts the snapshot
    // that fade carries, never the mid-fade alpha, and fades the group out again from where it is.
    private static void HoldArrivingMidFadeInKeepsTheFirstObserverSnapshot(Action<bool, string> check)
    {
        const string first = "idle-fade";
        const string second = HudSuppressionHolders.MonitorTakeover;
        CanvasGroup group = new GameObject("Clock").AddComponent<CanvasGroup>();
        group.alpha = 0.7f;
        HudSuppressionRegistry.Suppress(group, first, null, 0.5f);
        HudSuppressionFader.Advance(0.5f);
        HudSuppressionRegistry.Release(group, first, 0.5f);
        HudSuppressionFader.Advance(0.2f);
        bool fadingIn = !HudSuppressionRegistry.IsSuppressed(group) && group.alpha > 0f && group.alpha < 0.7f;
        HudSuppressionRegistry.Suppress(group, second, null, 0.5f);
        bool adopted = HudSuppressionRegistry.IsSuppressed(group)
            && HudSuppressionRegistry.TryGetSnapshotAlpha(group, out float snapshot) && snapshot == 0.7f && group.alpha > 0f;
        HudSuppressionFader.Advance(0.5f);
        check(fadingIn && adopted && group.alpha == 0f,
            "P26: a second holder suppressing mid fade-in must hold the group with the original first-observer alpha as its snapshot and fade it to 0.");
        HudSuppressionRegistry.Release(group, second);
    }

    // #1631: the failsafe ends every fade. A held group mid fade-out restores as it always has; a group
    // mid fade-in lands on its restore value; nothing is left held or moving.
    private static void ForceRestoreMidFadeLandsEveryGroupAndLeavesNoHolder(Action<bool, string> check)
    {
        const string holder = "idle-fade";
        CanvasGroup rising = new GameObject("Compass").AddComponent<CanvasGroup>();
        rising.alpha = 0.6f;
        var element = new HUDElement { canvasGroup = rising, targetAlpha = 0.6f };
        HudSuppressionRegistry.Suppress(rising, holder, element, 0.5f);
        HudSuppressionFader.Advance(0.5f);
        HudSuppressionRegistry.Release(rising, holder, 0.5f);
        CanvasGroup falling = new GameObject("Chat").AddComponent<CanvasGroup>();
        falling.alpha = 0.9f;
        HudSuppressionRegistry.Suppress(falling, holder, null, 0.5f);
        HudSuppressionFader.Advance(0.2f);
        bool midway = rising.alpha > 0f && rising.alpha < 0.6f && falling.alpha > 0f && falling.alpha < 0.9f;

        HudSuppressionRegistry.ForceRestoreAll("P27");
        bool landed = rising.alpha == 0.6f && element.targetAlpha == 0.6f && falling.alpha == 0.9f && falling.interactable
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && !HudSuppressionRegistry.IsSuppressed(rising)
            && !HudSuppressionRegistry.IsSuppressed(falling);
        HudSuppressionFader.Advance(0.5f);
        check(midway && landed && rising.alpha == 0.6f && element.targetAlpha == 0.6f && falling.alpha == 0.9f,
            "P27: ForceRestoreAll mid fade must snap a fade-in to its restore value and a held fade-out to its snapshot, leave no holder, and stop both fades.");
    }

    // #1560 (U2): the registry's floor overload, the alpha a floor hold dims a group to instead of hiding it (the turret's
    // former 0.18; #1523 (S2) made the turret hide full, the overload stays in Core).
    private const float HoldFloor = 0.18f;

    // #1560 (U2): a floor hold dims rather than hides. A timed one takes input away at once and fades the alpha
    // and the element's target from where they are down to the floor, where the hold keeps them.
    private static void TimedFloorHoldFadesDownToTheFloor(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup group = new GameObject("Inventory").AddComponent<CanvasGroup>();
        var element = new HUDElement { canvasGroup = group, targetAlpha = 1f };
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool immediate = !group.interactable && !group.blocksRaycasts && group.alpha == 1f
            && HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionFader.Advance(0.25f);
        bool midway = group.alpha > HoldFloor && group.alpha < 1f && element.targetAlpha > HoldFloor && element.targetAlpha < 1f;
        HudSuppressionFader.Advance(0.25f);
        check(immediate && midway && group.alpha == HoldFloor && element.targetAlpha == HoldFloor
                && HudSuppressionRegistry.IsSuppressed(group),
            "P34 (1560-U2-R10): a timed floor Suppress must clear interactable and blocksRaycasts at once, fade the alpha and the element's target from 1 down to the 0.18 floor over the full duration (strictly between midway), land both on the floor rather than 0, and keep the group suppressed.");
        HudSuppressionRegistry.Release(group, holder);
    }

    // #1560 (U2): a floor only ever lowers what a hold shows. A group already under the floor (an element vanilla
    // has faded out, a dim group) stays where it was for the whole hold and comes back unchanged.
    private static void FloorHoldNeverBrightensADimmerGroup(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup faded = new GameObject("Chat").AddComponent<CanvasGroup>();
        faded.alpha = 0f;
        var element = new HUDElement { canvasGroup = faded, targetAlpha = 0f };
        CanvasGroup dim = new GameObject("Compass").AddComponent<CanvasGroup>();
        dim.alpha = 0.1f;
        HudSuppressionRegistry.Suppress(faded, holder, element, 0.5f, HoldFloor);
        HudSuppressionRegistry.Suppress(dim, holder, null, 0.5f, HoldFloor);
        bool first = faded.alpha == 0f && element.targetAlpha == 0f && dim.alpha == 0.1f;
        HudSuppressionFader.Advance(0.5f);
        HudSuppressionRegistry.Suppress(faded, holder, element, 0.5f, HoldFloor);
        HudSuppressionRegistry.Suppress(dim, holder, null, 0.5f, HoldFloor);
        bool held = faded.alpha == 0f && element.targetAlpha == 0f && dim.alpha == 0.1f && !dim.interactable
            && HudSuppressionRegistry.IsSuppressed(faded) && HudSuppressionRegistry.IsSuppressed(dim);
        HudSuppressionRegistry.Release(faded, holder);
        HudSuppressionRegistry.Release(dim, holder);
        check(first && held && faded.alpha == 0f && element.targetAlpha == 0f && dim.alpha == 0.1f && dim.interactable,
            "P35 (1560-U2-R11): a 0.18 floor hold must never brighten a dimmer group: an element group at alpha 0 with target 0 and a plain group at 0.1 must stay at 0 and 0.1 through the hold, its fade time and a re-assert, and come back at the same values.");
    }

    // #1560 (U2): any holder without a floor hides the group outright. The registry runs nothing when a holder other
    // than the last lets go, so the floor comes back on the floor holder's next re-assert, and its own last release
    // hands back the state from before the first hold.
    private static void HolderWithoutAFloorHidesTheGroupUntilItLetsGo(Action<bool, string> check)
    {
        const string turret = "turret-focus";
        const string takeover = HudSuppressionHolders.MonitorTakeover;
        CanvasGroup group = new GameObject("Clock").AddComponent<CanvasGroup>();
        group.alpha = 0.9f;
        HudSuppressionRegistry.Suppress(group, turret, null, 0.5f, HoldFloor);
        HudSuppressionFader.Advance(0.5f);
        bool dimmed = group.alpha == HoldFloor;
        HudSuppressionRegistry.Suppress(group, takeover);
        bool hidden = group.alpha == 0f && HudSuppressionRegistry.HolderCount(group) == 2;
        HudSuppressionRegistry.Suppress(group, turret, null, 0.5f, HoldFloor);
        hidden &= group.alpha == 0f;
        bool kept = !HudSuppressionRegistry.Release(group, takeover) && HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionRegistry.Suppress(group, turret, null, 0.5f, HoldFloor);
        bool floorBack = group.alpha == HoldFloor && !group.interactable;
        bool restored = HudSuppressionRegistry.Release(group, turret) && group.alpha == 0.9f && group.interactable
            && !HudSuppressionRegistry.IsSuppressed(group);
        check(dimmed && hidden && kept && floorBack && restored,
            "P36 (1560-U2-R12): a holder without a floor joining a floor-held group must take it to 0 and keep it there through the floor holder's re-asserts; once it lets go the floor holder's next re-assert must return the group to the 0.18 floor, and the floor holder's last release must restore the pre-hold 0.9.");

        // The other way round: the floor holder lets go first and leaves no floor behind for the holder that stays.
        HudSuppressionRegistry.Suppress(group, turret, null, 0f, HoldFloor);
        HudSuppressionRegistry.Suppress(group, takeover);
        bool released = !HudSuppressionRegistry.Release(group, turret);
        HudSuppressionRegistry.Suppress(group, takeover);
        bool stillHidden = group.alpha == 0f && HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionRegistry.Release(group, takeover);
        check(released && stillHidden && group.alpha == 0.9f,
            "P36b (1560-U2-R12): a floor holder letting go while a holder without a floor stays must leave the group at 0 on that holder's re-assert, and the last release must restore 0.9.");
    }

    // #1560 (U2): the last release of a floor hold hands back the state from before the hold, over the fade, not full
    // alpha and not the floor. The floor ends with the hold: the holder's next hold without one hides the group,
    // even when it adopts the snapshot of the fade-in still running.
    private static void LastFloorReleaseRestoresThePreHoldState(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup group = new GameObject("PlayerInfo").AddComponent<CanvasGroup>();
        group.alpha = 0.6f;
        var element = new HUDElement { canvasGroup = group, targetAlpha = 0.6f };
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        HudSuppressionFader.Advance(0.5f);
        bool dimmed = group.alpha == HoldFloor && element.targetAlpha == HoldFloor;
        bool released = HudSuppressionRegistry.Release(group, holder, 0.5f);
        bool input = group.interactable && group.blocksRaycasts && !HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionFader.Advance(0.25f);
        bool midway = group.alpha > HoldFloor && group.alpha < 0.6f && element.targetAlpha > HoldFloor && element.targetAlpha < 0.6f;
        HudSuppressionFader.Advance(0.25f);
        check(dimmed && released && input && midway && group.alpha == 0.6f && element.targetAlpha == 0.6f
                && !HudSuppressionRegistry.IsFadingIn(group),
            "P37 (1560-U2-R13): the last timed release of a 0.18 floor hold must hand input back at once and fade the alpha and the element's target from the floor back to the pre-hold 0.6 over the full duration, not to 1.");

        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        HudSuppressionFader.Advance(0.5f);
        HudSuppressionRegistry.Release(group, holder, 0.5f);
        HudSuppressionFader.Advance(0.25f);
        bool fadingIn = HudSuppressionRegistry.IsFadingIn(group);
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f);
        HudSuppressionFader.Advance(0.5f);
        bool hidden = fadingIn && group.alpha == 0f && element.targetAlpha == 0f && HudSuppressionRegistry.IsSuppressed(group);
        HudSuppressionRegistry.Release(group, holder);
        check(hidden && group.alpha == 0.6f && element.targetAlpha == 0.6f,
            "P37b (1560-U2-R13): the floor must end with its hold: the same holder's next hold without a floor, adopting the fade-in still running, must fade the group and its target to 0, and its release must restore 0.6.");
    }

    // #1560 (U2): a holder's latest call wins. The floor holder calling an overload without a floor hides the group;
    // asking for the floor again dims it again, all on the one hold.
    private static void LatestCallPerHolderDecidesItsFloor(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup group = new GameObject("InstabilityCounter").AddComponent<CanvasGroup>();
        group.alpha = 0.8f;
        HudSuppressionRegistry.Suppress(group, holder, null, 0f, HoldFloor);
        bool dimmed = group.alpha == HoldFloor;
        HudSuppressionRegistry.Suppress(group, holder, null, 0f);
        bool hidden = group.alpha == 0f && HudSuppressionRegistry.HolderCount(group) == 1;
        HudSuppressionRegistry.Suppress(group, holder, null, 0f, HoldFloor);
        bool again = group.alpha == HoldFloor;
        HudSuppressionRegistry.Suppress(group, holder);
        bool hiddenAgain = group.alpha == 0f;
        bool restored = HudSuppressionRegistry.Release(group, holder) && group.alpha == 0.8f;
        check(dimmed && hidden && again && hiddenAgain && restored,
            "P38 (1560-U2-R14): a floor holder's later call without a floor (the 4-argument, then the 3-argument Suppress) must drop its floor and take the group to 0, a later floor call must dim it to 0.18 again, and the one release must restore 0.8.");
    }

    // #1560 (U2): vanilla keeps writing a dimmed element (HUDManager's lerp, a ping back to 1). The next re-assert puts
    // the group and the target back on the floor, or under it while vanilla's latest target is lower, and the
    // release hands back that latest target.
    private static void ReassertPutsAVanillaWriteBackOnTheFloor(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup group = new GameObject("Compass").AddComponent<CanvasGroup>();
        var element = new HUDElement { canvasGroup = group, targetAlpha = 1f };
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        HudSuppressionFader.Advance(0.5f);
        VanillaWritesTarget(element, 1f);
        group.alpha = 0.7f;
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool floor = group.alpha == HoldFloor && element.targetAlpha == HoldFloor;
        VanillaWritesTarget(element, 0.1f);
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool lower = group.alpha == 0.1f && element.targetAlpha == 0.1f;
        VanillaWritesTarget(element, 1f);
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool back = group.alpha == HoldFloor && element.targetAlpha == HoldFloor;
        HudSuppressionRegistry.Release(group, holder);
        check(floor && lower && back && group.alpha == 1f && element.targetAlpha == 1f,
            "P39 (1560-U2-R15): a vanilla write mid floor hold (target 1, alpha raised to 0.7) must be undone by the next re-assert, alpha and target both back on 0.18; a vanilla target of 0.1 must take both to 0.1, never above it; the release must restore vanilla's latest target 1.");
    }

    // #1560 (U2): the failsafe ends a floor hold like any hold: mid fade or settled, the group lands on its pre-hold
    // snapshot, nothing is left held or moving, and no floor outlives it.
    private static void ForceRestoreEndsAFloorHold(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        const string takeover = HudSuppressionHolders.MonitorTakeover;
        CanvasGroup falling = new GameObject("Inventory").AddComponent<CanvasGroup>();
        falling.alpha = 0.6f;
        var element = new HUDElement { canvasGroup = falling, targetAlpha = 0.6f };
        HudSuppressionRegistry.Suppress(falling, holder, element, 0.5f, HoldFloor);
        CanvasGroup settled = new GameObject("Chat").AddComponent<CanvasGroup>();
        settled.alpha = 0.5f;
        HudSuppressionRegistry.Suppress(settled, holder, null, 0f, HoldFloor);
        HudSuppressionFader.Advance(0.2f);
        bool held = falling.alpha > HoldFloor && falling.alpha < 0.6f && settled.alpha == HoldFloor;

        HudSuppressionRegistry.ForceRestoreAll("P40");
        bool landed = falling.alpha == 0.6f && element.targetAlpha == 0.6f && falling.interactable
            && settled.alpha == 0.5f && settled.interactable && HudSuppressionRegistry.SuppressedGroupCount == 0;
        HudSuppressionFader.Advance(0.5f);
        bool still = falling.alpha == 0.6f && element.targetAlpha == 0.6f && settled.alpha == 0.5f;

        HudSuppressionRegistry.Suppress(settled, takeover);
        bool noFloor = settled.alpha == 0f;
        HudSuppressionRegistry.Release(settled, takeover);
        check(held && landed && still && noFloor && settled.alpha == 0.5f,
            "P40 (1560-U2-R16): ForceRestoreAll must end floor holds like any other: a group mid fade toward the 0.18 floor and one settled on it must land on their pre-hold 0.6 (target too) and 0.5 with input back, nothing held or still fading, and a later hold without a floor must take the group to 0.");
    }

    // #1560 (U2): a surface mirroring a held group reads what the hold will hand back, never the alpha the hold moves:
    // an element group's pre-hold target (not its alpha, not the floor), then vanilla's latest through UpdateHeldTarget,
    // still while its release's fade-in carries the group back; a plain group answers its pre-hold alpha. Nothing
    // answers once the fade-in lands, nor for a group nothing ever held.
    private static void HandBackAlphaIsWhatTheLastReleaseHandsBack(Action<bool, string> check)
    {
        const string holder = "turret-focus";
        CanvasGroup group = new GameObject("Inventory").AddComponent<CanvasGroup>();
        group.alpha = 0.9f;
        var element = new HUDElement { canvasGroup = group, targetAlpha = 0.4f };
        CanvasGroup plain = new GameObject("Compass").AddComponent<CanvasGroup>();
        plain.alpha = 0.5f;
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        HudSuppressionRegistry.Suppress(plain, holder, null, 0.5f, HoldFloor);
        HudSuppressionFader.Advance(0.25f);
        bool dimming = HandBack(group) == 0.4f && group.alpha > HoldFloor && group.alpha < 0.9f && HandBack(plain) == 0.5f;
        HudSuppressionFader.Advance(0.25f);
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool settled = group.alpha == HoldFloor && HandBack(group) == 0.4f;
        VanillaWritesTarget(element, 0.7f);
        HudSuppressionRegistry.Suppress(group, holder, element, 0.5f, HoldFloor);
        bool followed = group.alpha == HoldFloor && HandBack(group) == 0.7f;

        HudSuppressionRegistry.Release(group, holder, 0.5f);
        HudSuppressionRegistry.Release(plain, holder, 0.5f);
        HudSuppressionFader.Advance(0.25f);
        bool fadingIn = HudSuppressionRegistry.IsFadingIn(group) && group.alpha > HoldFloor && group.alpha < 0.7f
            && HandBack(group) == 0.7f && HandBack(plain) == 0.5f;
        VanillaWritesTarget(element, 0.3f);
        fadingIn &= HandBack(group) == 0.3f;
        HudSuppressionFader.Advance(0.25f);
        bool landed = group.alpha == 0.3f && !HudSuppressionRegistry.IsFadingIn(group)
            && !HudSuppressionRegistry.TryGetHandBackAlpha(group, out float after) && after == 0f
            && !HudSuppressionRegistry.TryGetHandBackAlpha(plain, out _);
        CanvasGroup never = new GameObject("Clock").AddComponent<CanvasGroup>();
        bool neverHeld = !HudSuppressionRegistry.TryGetHandBackAlpha(never, out float none) && none == 0f
            && !HudSuppressionRegistry.TryGetHandBackAlpha(null, out _);
        check(dimming && settled && followed && fadingIn && landed && neverHeld,
            "P41 (1560-U2-R17): TryGetHandBackAlpha must answer what the last release hands back: a floor-held element group's pre-hold target 0.4 (not its 0.9 alpha, not the 0.18 floor) while it dims and once settled, vanilla's 0.7 after an UpdateHeldTarget mid-hold, the same during the release fade-in and vanilla's 0.3 written then, and a plain group's pre-hold alpha 0.5; it must return false with 0 once the fade-in lands and for a group nothing ever held.");
    }

    // What the hold on group hands back, or -1 when nothing holds or fades it in.
    internal static float HandBack(CanvasGroup group) =>
        HudSuppressionRegistry.TryGetHandBackAlpha(group, out float alpha) ? alpha : -1f;

    // #1523 (S3): a hide-only claim follows its carrier on every Refresh: attached but unclaimed while the
    // carrier does not draw, claimed by the first Refresh once it does, handed back by the first Refresh
    // once it stops, in that call and with the latest vanilla target.
    private static void HideOnlyClaimsOnlyWhileItsCarrierDraws(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var stockObject = new GameObject("Compass");
        CanvasGroup stock = stockObject.AddComponent<CanvasGroup>();
        stock.alpha = 0.6f;
        var element = new HUDElement { canvasGroup = stock, targetAlpha = 0.6f };
        HUDManager.Instance = new HUDManager { Compass = element };
        bool carried = false;
        var package = new StubThemePackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.Compass, new HudHideOnlyRenderer(() => carried));
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var slot = new HudSurfaceSlot(HudSurface.Compass);

        slot.Bind(stockObject.transform);
        slot.Refresh();
        check(slot.IsThemed && HudHideOnlyRenderer.Yields(slot.Attachment) && stock.alpha == 0.6f
            && element.targetAlpha == 0.6f && !HudSuppressionRegistry.IsSuppressed(stock),
            "P11: a hide-only renderer whose carrier does not draw must attach but leave the stock view visible and unclaimed.");

        carried = true;
        slot.Refresh();
        check(!HudHideOnlyRenderer.Yields(slot.Attachment) && stock.alpha == 0f && element.targetAlpha == 0f
            && HudSuppressionRegistry.IsSuppressed(stock),
            "P11: the first Refresh after the carrier draws must claim the stock view and hide it.");

        VanillaWritesTarget(element, 0.13f);
        slot.Refresh();
        bool held = stock.alpha == 0f && element.targetAlpha == 0f;
        carried = false;
        slot.Refresh();
        check(held && HudHideOnlyRenderer.Yields(slot.Attachment) && !HudSuppressionRegistry.IsSuppressed(stock)
            && stock.alpha == 0.6f && element.targetAlpha == 0.13f,
            "P11: the first Refresh after the carrier stops must hand the stock view back in that call, with the latest vanilla target 0.13.");
        slot.Refresh();
        check(!HudSuppressionRegistry.IsSuppressed(stock) && stock.alpha == 0.6f,
            "P11: further Refreshes without a carrier must leave the stock view handed back.");

        // A root without its own CanvasGroup gets one for each claim and loses it at each hand-back.
        var bare = new GameObject("BareStock");
        slot.Bind(bare.transform);
        bool none = (object)bare.GetComponent<CanvasGroup>() == null;
        carried = true;
        slot.Refresh();
        CanvasGroup added = bare.GetComponent<CanvasGroup>();
        bool hidden = (object)added != null && added.alpha == 0f;
        carried = false;
        slot.Refresh();
        bool removed = (object)bare.GetComponent<CanvasGroup>() == null;
        carried = true;
        slot.Refresh();
        bool again = (object)bare.GetComponent<CanvasGroup>() != null;
        slot.Unbind();
        check(none && hidden && removed && again && (object)bare.GetComponent<CanvasGroup>() == null
            && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "P11: a root without a CanvasGroup must get one only while claimed, lose it at each hand-back and at Unbind, and leave no suppression behind.");
        HudThemePackages.Unregister(package);
    }

    // #1523 (G2): Y4NGZUI's hotbar replay (HotbarPrefabRow) over the real view model and the real Hotbar
    // attachment: only unlocked slots show, and no slot at or past the unlocked count gets an icon or a
    // selection. Physical slots are the live frame array (Deeper Pockets extends it to 7 here).
    private static void HotbarReplayDrawsOnlyUnlockedSlots(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Hotbar, HudPrefabContract.Hotbar);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var bar = (IHudHotbarView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        Image icon0 = Get<Image>(instance, HotbarPath.SlotChild(0, HotbarPath.Icon));
        Image icon5 = Get<Image>(instance, HotbarPath.SlotChild(5, HotbarPath.Icon));
        CanvasGroup selected5 = Get<CanvasGroup>(instance, HotbarPath.SlotChild(5, HotbarPath.Selected));
        CanvasGroup handsFull = Get<CanvasGroup>(instance, HotbarPath.HandsFull);
        // As authored: no slot selected.
        for (int n = 0; n < HotbarPath.SlotCount; n++)
            Get<CanvasGroup>(instance, HotbarPath.SlotChild(n, HotbarPath.Selected)).alpha = 0f;

        var item = new Sprite();
        var source = new StubHotbarSource { Count = 7, SelectedSlot = 5 };
        source.Sprites[0] = item;
        source.Sprites[5] = item;
        var vm = new HotbarViewModel<Sprite>();
        vm.Refresh(source, HotbarWriter.Frame, true, true, HotbarContentStyle.Verbatim, HotbarContentStyle.Verbatim, 1f);

        HotbarPrefabRow.Replay(bar, vm, 4);
        bool fourShown = ActiveSlots(instance) == 4 && ReferenceEquals(icon0.sprite, item) && icon0.enabled
            && NoneSelected(instance, 4) && handsFull.alpha == 0f;
        bool fiveUndrawn = (object)icon5.sprite == null && selected5.alpha == 0f;
        check(fourShown && fiveUndrawn,
            "P12: 7 physical slots with Upgrades unlocking 4 must show exactly Slot0..Slot3 with their items and no selection, and slot 5's item and selection must not be drawn.");

        HotbarPrefabRow.Replay(bar, vm, 6);
        check(ActiveSlots(instance) == 6 && ReferenceEquals(icon5.sprite, item) && icon5.enabled && selected5.alpha == 1f
            && NoneSelected(instance, 5),
            "P12: 7 physical slots with Upgrades unlocking 6 must show exactly Slot0..Slot5, slot 5 with its item and its selection.");

        // Vanilla: Upgrades absent (null) and vanilla's 4 frames; the selected slot 5 is past them.
        source.Count = 4;
        source.IsHandsFull = true;
        vm.Refresh(source, HotbarWriter.Frame, true, true, HotbarContentStyle.Verbatim, HotbarContentStyle.Verbatim, 1.1f);
        HotbarPrefabRow.Replay(bar, vm, null);
        check(ActiveSlots(instance) == 4 && NoneSelected(instance, 4) && handsFull.alpha == 1f,
            "P12: vanilla's 4 frames without Upgrades must show exactly Slot0..Slot3 and replay HANDS FULL.");
        fixture.Slot.Unbind();
    }

    // What VanillaHudElementAlphaWriterPatch.SetTargetAlpha does with each vanilla store (that file needs
    // Harmony): the live store stays, and a held snapshot takes the value.
    internal static void VanillaWritesTarget(HUDElement element, float target)
    {
        element.targetAlpha = target;
        HudSuppressionRegistry.UpdateHeldTarget(element, target);
    }

    // A prefab with every bind point of key's contract, as PrefabFixture builds it.
    internal static GameObject ContractPrefab(string key) => PrefabFixture.BuildPrefab(key, null, null, false);

    // Frame and Index both at the complement the selection pose requires.
    private static bool Complement(CanvasGroup selected, CanvasGroup frame, CanvasGroup index, float expected) =>
        frame.alpha == expected && index.alpha == expected && frame.alpha == 1f - selected.alpha;

    private static bool NearComplement(CanvasGroup selected, CanvasGroup frame, CanvasGroup index, float expected) =>
        Near(frame.alpha, expected) && Near(index.alpha, expected) && Near(frame.alpha, 1f - selected.alpha);

    private static T Get<T>(GameObject root, string path) => root.transform.Find(path).GetComponent<T>();

    private static GameObject Node(GameObject root, string path) => root.transform.Find(path).gameObject;

    // What a node of a prefab instance draws at: every CanvasGroup from the node up to the instance root, multiplied.
    internal static float DrawnAlpha(GameObject instance, string path)
    {
        float alpha = 1f;
        for (Transform node = instance.transform.Find(path); (object)node != null; node = node.parent)
        {
            CanvasGroup group = node.GetComponent<CanvasGroup>();
            if ((object)group != null)
                alpha *= group.alpha;
            if (ReferenceEquals(node, instance.transform))
                break;
        }
        return alpha;
    }

    // How many hotbar slots are active from Slot0 up; -1 when the active ones are not Slot0..Slot<n-1>.
    private static int ActiveSlots(GameObject instance)
    {
        int active = 0;
        while (active < HotbarPath.SlotCount && Node(instance, HotbarPath.Slot(active)).activeSelf)
            active++;
        for (int n = active; n < HotbarPath.SlotCount; n++)
        {
            if (Node(instance, HotbarPath.Slot(n)).activeSelf)
                return -1;
        }
        return active;
    }

    // Slot0..Slot<count-1> each posed unselected: Selected at 0, Frame and Index at 1.
    private static bool NoneSelected(GameObject instance, int count)
    {
        for (int n = 0; n < count; n++)
        {
            if (!Complement(Get<CanvasGroup>(instance, HotbarPath.SlotChild(n, HotbarPath.Selected)),
                    Get<CanvasGroup>(instance, HotbarPath.SlotChild(n, HotbarPath.Frame)),
                    Get<CanvasGroup>(instance, HotbarPath.SlotChild(n, HotbarPath.Index)), 1f))
                return false;
        }
        return true;
    }

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 1e-4f;

    private static int Logged(string text)
    {
        int count = 0;
        foreach (string message in Debug.Messages)
        {
            if (message != null && message.Contains(text, StringComparison.Ordinal))
                count++;
        }
        return count;
    }

    private static bool Same(List<string> actual, params string[] expected)
    {
        if (actual.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (!string.Equals(actual[i], expected[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    // One surface bound to a prefab renderer under Hairline: a stock view at alpha 0.6 owned by its
    // vanilla HUDElement, a theme canvas, and a prefab built from the contract table unless the row
    // passes its own. A Vitals HUD also has vanilla's push-to-talk icon; a Chat stock view is vanilla's
    // BottomLeftCorner with its plate, log, typing indicator and input field.
    private sealed class PrefabFixture
    {
        private readonly bool _underStock;

        internal PrefabFixture(HudSurface surface, string key, string omittedPath = null, bool withSelect = false,
            string omittedComponent = null, GameObject prefab = null, IReadOnlyList<string> stockPaths = null)
        {
            HudThemeContractRows.Reset();
            UnityEngine.Object.EndFrame();
            UnityEngine.Object.Instantiated.Clear();

            StockObject = new GameObject("Stock");
            Stock = StockObject.AddComponent<CanvasGroup>();
            Stock.alpha = 0.6f;
            Element = new HUDElement { canvasGroup = Stock, targetAlpha = 0.6f };
            var hud = new HUDManager();
            if (key == HudPrefabContract.Vitals)
            {
                hud.PlayerInfo = Element;
                hud.PTTIcon = new GameObject("PTTIcon").AddComponent<Image>();
            }
            else if (key == HudPrefabContract.Hotbar)
                hud.Inventory = Element;
            else if (key == HudPrefabContract.Chat)
            {
                hud.Chat = Element;
                BuildStockChat(StockObject.transform, hud);
            }
            else
                hud.Clock = Element;
            HUDManager.Instance = hud;

            Canvas = new GameObject("ThemeCanvas").transform;
            Source = new StubPrefabSource(prefab ?? BuildPrefab(key, omittedPath, omittedComponent, withSelect));
            Func<Transform> parent = () => Canvas;
            // The card hangs its prefab under the stock card root itself, naming the stock children to hide.
            _underStock = key == HudPrefabContract.ContractCard;
            if (key == HudPrefabContract.Vitals)
                Renderer = new HudVitalsPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.Hotbar)
                Renderer = new HudHotbarPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.Scan)
                Renderer = new HudScanPrefabRenderer(Source, parent, ScanClassColours, ScanInk);
            else if (key == HudPrefabContract.Notifications)
                Renderer = new HudNotificationPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.ControlTips)
                Renderer = new HudControlTipsPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.ContractCard)
                Renderer = new HudContractCardPrefabRenderer(Source, stockPaths ?? Array.Empty<string>());
            else if (key == HudPrefabContract.Chat)
                Renderer = new HudChatPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.QuotaBanners)
                Renderer = new HudQuotaBannersPrefabRenderer(Source, parent);
            else if (key == HudPrefabContract.PickupRows)
                Renderer = new HudPickupRowsPrefabRenderer(Source, parent, PickupHeadAlpha, PickupDim);
            else
                Renderer = new HudClockPrefabRenderer(Source, parent);

            Package = new StubThemePackage(HudTheme.Hairline).WithRenderer(surface, Renderer);
            HudThemePackages.Register(Package);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Slot = new HudSurfaceSlot(surface);
        }

        internal GameObject StockObject { get; }
        internal CanvasGroup Stock { get; }
        internal HUDElement Element { get; }
        internal Transform Canvas { get; }
        internal StubPrefabSource Source { get; }
        internal HudPrefabRenderer Renderer { get; }
        internal StubThemePackage Package { get; }
        internal HudSurfaceSlot Slot { get; }

        // The live instance under the theme canvas, if exactly one (the card's: the newest clone while alive).
        internal GameObject Instance
        {
            get
            {
                if (!_underStock)
                    return Canvas.childCount == 1 ? Canvas.GetChild(0).gameObject : null;
                List<GameObject> clones = UnityEngine.Object.Instantiated;
                GameObject clone = clones.Count == 0 ? null : clones[clones.Count - 1];
                return (object)clone != null && clone != null ? clone : null;
            }
        }

        // The scan's node class colours (scrap, utility, enemy) the fixture's theme hands its renderer.
        internal static readonly Color[] ScanClassColours =
        {
            new Color(0.2f, 0.9f, 0.3f), new Color(0.3f, 0.6f, 1f), new Color(1f, 0.2f, 0.2f)
        };

        // #1523 K1: the ink the fixture's theme hands its scan renderer for the sweep ring and the quota bar.
        internal static readonly Color ScanInk = new Color(0.98f, 0.97f, 0.96f);

        // Vanilla's chat element: the plate Image, the log, the typing indicator, and the input field (its background
        // Image and a text area holding the placeholder and the text).
        private static void BuildStockChat(Transform element, HUDManager hud)
        {
            Node(element, "Image").AddComponent<Image>();
            hud.chatText = Node(element, "ChatText").AddComponent<TextMeshProUGUI>();
            hud.typingIndicator = Node(element, "TypingIndicator").AddComponent<TextMeshProUGUI>();
            GameObject fieldNode = Node(element, "InputField (TMP)");
            fieldNode.AddComponent<Image>();
            TMP_InputField field = fieldNode.AddComponent<TMP_InputField>();
            field.textViewport = (RectTransform)Node(fieldNode.transform, "Text Area").transform;
            field.placeholder = Node(fieldNode.transform, "Text Area/Placeholder").AddComponent<TextMeshProUGUI>();
            field.textComponent = Node(fieldNode.transform, "Text Area/Text").AddComponent<TextMeshProUGUI>();
            hud.chatTextField = field;
        }

        // Every bind point with its components, plus the root Animator with the required parameters and each
        // pooled root's own Animator with a controller declaring its pool parameters (no clips until a row
        // sets them). Hotbar Slot4..7 and the pooled rows and cards start inactive, as authored; the Scan's barcode
        // library carries a sprite of its own on each holder. An omitted path drops its node, or only
        // omittedComponent there when one is named.
        internal static GameObject BuildPrefab(string key, string omittedPath, string omittedComponent, bool withSelect)
        {
            var root = new GameObject(key);
            foreach (HudPrefabBindPoint point in HudPrefabContract.BindPoints(key))
            {
                bool omitted = string.Equals(point.Path, omittedPath, StringComparison.Ordinal);
                if (omitted && omittedComponent == null)
                    continue;
                GameObject node = point.Path.Length == 0 ? root : Node(root.transform, point.Path);
                foreach (string component in point.Components)
                {
                    if (!omitted || !string.Equals(component, omittedComponent, StringComparison.Ordinal))
                        Add(node, component, point.RequiresIgnoreLayout);
                }
                if (point.RequiresIgnoreParentGroups && (object)node.GetComponent<CanvasGroup>() != null)
                    node.GetComponent<CanvasGroup>().ignoreParentGroups = true;
            }

            var parameters = new List<AnimatorControllerParameter>();
            foreach (HudPrefabParameter parameter in HudPrefabContract.RequiredParameters(key))
            {
                parameters.Add(new AnimatorControllerParameter
                {
                    name = parameter.Name,
                    type = (AnimatorControllerParameterType)(int)parameter.Type
                });
            }
            if (withSelect)
                parameters.Add(new AnimatorControllerParameter { name = HudPrefabContract.Param.Select, type = AnimatorControllerParameterType.Trigger });
            root.AddComponent<Animator>().parameters = parameters.ToArray();

            if (key == HudPrefabContract.Hotbar)
            {
                for (int n = 4; n < HotbarPath.SlotCount; n++)
                    root.transform.Find(HotbarPath.Slot(n)).gameObject.SetActive(false);
            }

            if (key == HudPrefabContract.Scan)
            {
                for (int i = 0; i < ScanPath.BarcodeCount; i++)
                {
                    Transform holder = root.transform.Find(ScanPath.BarcodeSprite(i));
                    Image image = (object)holder == null ? null : holder.GetComponent<Image>();
                    if ((object)image != null)
                        image.sprite = new Sprite();
                }
            }

            foreach (HudPrefabPooledRoot pooled in HudPrefabContract.PooledRoots(key))
            {
                Transform card = root.transform.Find(pooled.Path);
                Animator animator = (object)card == null ? null : card.GetComponent<Animator>();
                if ((object)animator == null)
                    continue;
                var pool = new List<AnimatorControllerParameter>();
                foreach (HudPrefabParameter parameter in pooled.Parameters)
                    pool.Add(new AnimatorControllerParameter { name = parameter.Name, type = (AnimatorControllerParameterType)(int)parameter.Type });
                animator.parameters = pool.ToArray();
                animator.runtimeAnimatorController = new RuntimeAnimatorController();
            }
            foreach (string pooledRow in PooledRowPaths(key))
            {
                Transform row = root.transform.Find(pooledRow);
                if ((object)row != null)
                    row.gameObject.SetActive(false);
            }
            return root;
        }

        // Group 2's pooled roots, rows and optional sections are authored inactive: the mod switches them on.
        private static IEnumerable<string> PooledRowPaths(string key)
        {
            if (key == HudPrefabContract.Scan)
            {
                for (int n = 0; n < ScanPath.NodeCount; n++)
                    yield return ScanPath.Node(n);
                for (int p = 0; p < ScanPath.PinCount; p++)
                    yield return ScanPath.Pin(p);
            }
            else if (key == HudPrefabContract.Notifications)
            {
                for (int n = 0; n < NotificationPath.CardCount; n++)
                {
                    yield return NotificationPath.Tip(n);
                    yield return NotificationPath.Global(n);
                    yield return NotificationPath.Status(n);
                }
            }
            else if (key == HudPrefabContract.ControlTips)
            {
                for (int n = 0; n < ControlTipsPath.LineCount; n++)
                    yield return ControlTipsPath.Line(n);
            }
            else if (key == HudPrefabContract.ContractCard)
            {
                for (int n = 0; n < ContractCardPath.ObjectiveCount; n++)
                    yield return ContractCardPath.Objective(n);
                yield return ContractCardPath.Side;
                yield return ContractCardPath.Fault;
                yield return ContractCardPath.Result;
            }
        }

        internal static GameObject Node(Transform root, string path)
        {
            Transform node = root;
            foreach (string name in path.Split('/'))
            {
                Transform next = node.Find(name);
                if ((object)next == null)
                {
                    next = new GameObject(name).transform;
                    next.SetParent(node, false);
                }
                node = next;
            }
            return node.gameObject;
        }

        // ignoreLayout is what a LayoutElement the contract marks RequiresIgnoreLayout must carry. The contract
        // names a component by Type.FullName, so each stub is chosen by full name.
        internal static void Add(GameObject node, string component, bool ignoreLayout)
        {
            switch (component)
            {
                case "UnityEngine.RectTransform":
                    break;
                case "UnityEngine.CanvasGroup":
                    node.AddComponent<CanvasGroup>();
                    break;
                case "UnityEngine.UI.Image":
                    node.AddComponent<Image>();
                    break;
                case "UnityEngine.UI.RawImage":
                    node.AddComponent<RawImage>();
                    break;
                case "TMPro.TextMeshProUGUI":
                    // #1523 P5: model bundle labels authored with rich text off.
                    node.AddComponent<TextMeshProUGUI>().richText = false;
                    break;
                case "UnityEngine.UI.RectMask2D":
                    node.AddComponent<RectMask2D>();
                    break;
                case "UnityEngine.UI.Mask":
                    node.AddComponent<Mask>();
                    break;
                case "UnityEngine.UI.LayoutElement":
                    node.AddComponent<LayoutElement>().ignoreLayout = ignoreLayout;
                    break;
                case "UnityEngine.UI.VerticalLayoutGroup":
                    node.AddComponent<VerticalLayoutGroup>();
                    break;
                case "UnityEngine.UI.ContentSizeFitter":
                    node.AddComponent<ContentSizeFitter>();
                    break;
                case "UnityEngine.UI.HorizontalLayoutGroup":
                    node.AddComponent<HorizontalLayoutGroup>();
                    break;
                case "UnityEngine.Animator":
                    node.AddComponent<Animator>();
                    break;
                default:
                    throw new InvalidOperationException("No stub for " + component);
            }
        }
    }
}

// A prefab source whose rent result each row sets directly.
internal sealed class StubPrefabSource : IHudPrefabSource
{
    internal readonly List<StubPrefabLease> Leases = new List<StubPrefabLease>();

    internal StubPrefabSource(GameObject prefab)
    {
        Prefab = prefab;
    }

    internal GameObject Prefab { get; set; }

    internal bool RentsNothing { get; set; }

    internal int Rents { get; private set; }

    public IHudPrefabLease Rent()
    {
        Rents++;
        if (RentsNothing)
            return null;
        var lease = new StubPrefabLease(Prefab);
        Leases.Add(lease);
        return lease;
    }
}

internal sealed class StubPrefabLease : IHudPrefabLease
{
    internal StubPrefabLease(GameObject prefab)
    {
        Prefab = prefab;
    }

    public GameObject Prefab { get; }

    internal int Disposals { get; private set; }

    // How many instances were still alive when this lease was first disposed; -1 until then.
    internal int LiveAtDispose { get; private set; } = -1;

    public void Dispose()
    {
        if (Disposals++ > 0)
            return;
        LiveAtDispose = 0;
        foreach (GameObject instance in UnityEngine.Object.Instantiated)
        {
            if (instance != null)
                LiveAtDispose++;
        }
    }
}

// The vanilla hotbar as Y4NGZUI's view model reads it: Count live frames, an icon wherever Sprites has one.
internal sealed class StubHotbarSource : IHotbarSource<Sprite>
{
    internal readonly Sprite[] Sprites = new Sprite[HudPrefabContract.HotbarPath.SlotCount];

    internal int Count { get; set; }

    public int SlotCount => Count;

    public bool IsSlotIconShown(int slot) => (uint)slot < (uint)Count && (object)Sprites[slot] != null;

    public Sprite GetSlotSprite(int slot) => Sprites[slot];

    public Color GetSlotIconColor(int slot) => default;

    public int SelectedSlot { get; set; }

    public bool IsUtilityIconShown => false;

    public Sprite UtilitySprite => null;

    public Color UtilityIconColor => default;

    public string UtilityKeyText => null;

    public bool IsHandsFull { get; set; }

    public string HandsFullText => "HANDS FULL";

    public float InventoryAlpha => 1f;
}
