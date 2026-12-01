using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Objectives;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;
using LoadingPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.LoadingPath;

// #1523 G3d: the Hairline Loading cover. Each row feeds the real LoadingScreenPresenter vanilla's loading-text writes in
// vanilla's order (StartOfRound.cs:831-832, 776-781, RoundManager.cs:1179-1180, 1562-1565) and its edges as
// LoadingScreenHud forwards them from the landing patches, over the real HudLoadingPrefabRenderer, and reads the prefab
// instance back. Every presenter call is checked against a snapshot of the stock loading screen: the cover never writes
// its text, enabled state, animator or root group. #1523 G3g: the letterbox hides the stock children while bound and
// hands them back (LD1d), and names the moon and its weather (LD1e); #1523: and its contract (LD1f), a bind point the
// prefab must carry (LD1g). #1882: vanilla's LoadingText group is modelled frame by frame as its animator writes it,
// before each tick: the claim holds until that node is idle (LD2a-c), the first loading frame is claimed (LD2d) and the
// Vanilla theme leaves the stock screen alone (LD2e). The Immersive frame's loading text over a stand-in view that claims the
// stock children as the real one does: it binds on the first text and follows every status (LD2f), hands back with its
// renderer and shows again when the frame returns in the same load (LD2g), goes with Release and never shows unarmed (LD2h),
// is drawn only while Y4NGZUI owns the surface (LD2i), gets the gate as 1 or 0 on every tick it is drawn (LD2j) and is hidden
// only by the terms it keeps (LD2p). No Hide HUD setting and no insanity HUD dropout hides it, as Lawson's config shows
// (LD2q) and each setting's own term shows (LD2r); each state change logs one line (LD2s). Every message starts with its
// row id (LD1a:).
internal static class HudLoadingRows
{
    private const float Frame = 1f / 60f;
    // The fade time the hold windows of LD2q and LD2r are given.
    private const float TransitionSeconds = 0.35f;

    // #1882: vanilla's LoadingText controller (offline read of the game's bundle): the Fade state, entered at once when
    // IsLoading rises, takes the root group from 0 to 1 in 0.05 s; the FadeOut clip takes it back to 0 in 0.6 s, and the
    // node rests on that last frame.
    private const float StockFadeInSeconds = 0.05f;
    private const float StockFadeOutSeconds = 0.6f;

    internal static void Run(Action<bool, string> check)
    {
        ArmedLoadShowsOnceMirrorsAndHidesOnce(check);
        LoadingTextWithoutTheLeverNeverShows(check);
        ThemeSwitchDisconnectAndFailedBindLeaveVanilla(check);
        StockChildrenHiddenWhileBoundAndHandedBack(check);
        MoonAndWeatherFromTheCurrentLevel(check);
        ContractFromTheLevelsAssignment(check);
        MissingContractNeverBinds(check);
        StockFadeHoldsTheClaim(check);
        HoldFollowsStockStateNotTime(check);
        HoldHandsBackOnEveryRelease(check);
        FirstLoadingFrameClaimsTheStock(check);
        VanillaThemeLeavesTheStockScreen(check);
        FrameLoadingBindsOnTheFirstTextAndFollowsEveryStatus(check);
        FrameLoadingHandsBackWhenTheFrameStopsAndShowsAgainWhenItReturns(check);
        FrameLoadingGoesWithReleaseAndNeverShowsUnarmed(check);
        FrameLoadingIsDrawnOnlyWhileY4ngzUiOwnsTheSurface(check);
        GateReachesTheFrameLoadingAsOneOrZeroEveryTickWhileDrawn(check);
        OnlyTheKeptTermsHideTheFrameLoading(check);
        ImmersiveWithEveryHideHudSettingOnShowsTheLoadingText(check);
        EachHideHudSettingAloneKeepsTheLoadingTextShowing(check);
        TheLoadingTextLogsEachStateChangeOnce(check);
    }

    // (a) The lever arms; the load's three texts show the cover once and Status follows each; the end of generation
    // hides it once, and the instance goes only when the Hide clip has run. Vanilla's order: the text disabled and the
    // first openingDoorsSequence step in one call before the tick; without that step (its patch not applied) the
    // disabled text alone hides it once.
    private static void ArmedLoadShowsOnceMirrorsAndHidesOnce(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        bool untouched = true;

        presenter.Arm();
        untouched &= fixture.Tick(presenter, Frame);
        bool quietUntilText = fixture.Source.Rents == 0 && fixture.Instance == null && !presenter.Drawing;

        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        GameObject instance = fixture.Instance;
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        bool shown = cues != null && instance.activeSelf && Cues(cues) == "Show" && presenter.Drawing
            && Text(instance, LoadingPath.Status) == "LOADING WORLD..."
            && Text(instance, LoadingPath.Hint) == string.Empty && !instance.transform.Find(LoadingPath.Hint).gameObject.activeSelf;

        fixture.SceneLoaded();
        untouched &= fixture.Tick(presenter, Frame);
        bool crew = shown && Text(instance, LoadingPath.Status) == "Waiting for crew..." && Cues(cues) == "Show";
        fixture.LevelGenerating(12345678);
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.Tick(presenter, Frame);
        bool seed = crew && Text(instance, LoadingPath.Status) == "Random seed: 12345678" && Cues(cues) == "Show"
            && fixture.Source.Rents == 1 && fixture.Layer.childCount == 1;

        fixture.LevelGenerated();
        untouched &= fixture.LoadEnded(presenter);
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.LoadEnded(presenter);
        bool hidOnce = seed && Cues(cues) == "Show|Hide" && instance != null && instance.activeSelf
            && Text(instance, LoadingPath.Status) == "Random seed: 12345678" && presenter.Drawing;
        untouched &= fixture.Tick(presenter, 0.2f);
        bool clipRuns = hidOnce && instance != null && Cues(cues) == "Show|Hide";
        untouched &= fixture.Tick(presenter, 0.2f);
        bool gone = clipRuns && instance == null && fixture.Layer.childCount == 0 && !presenter.Drawing
            && fixture.Source.Leases[0].Disposals == 1;

        // The next round (SetShipReadyToLand resets and empties the text, StartOfRound.cs:3859): the disabled text alone.
        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        GameObject next = fixture.Instance;
        Animator nextCues = next != null ? next.GetComponent<Animator>() : null;
        fixture.LevelGenerating(7);
        untouched &= fixture.Tick(presenter, Frame);
        fixture.LevelGenerated();
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.Tick(presenter, Frame);
        bool disabledHides = nextCues != null && Cues(nextCues) == "Show|Hide" && fixture.Source.Rents == 2;
        untouched &= fixture.Tick(presenter, 0.5f);
        bool nextGone = disabledHides && next == null && fixture.Layer.childCount == 0;
        bool stockKept = untouched && fixture.StockUnclaimed;
        HudThemeContractRows.Reset();

        check(quietUntilText && shown && crew && seed,
            "LD1a: an armed presenter must bind nothing until vanilla's loading text is enabled and not empty, then show the Loading prefab once with Status LOADING WORLD... and an empty, inactive Hint, and Status must follow Waiting for crew... and Random seed: N exactly with no further cue.");
        check(hidOnce && clipRuns && gone && disabledHides && nextGone,
            "LD1a: the end of generation (the text disabled, openingDoorsSequence's steps) must play Hide exactly once, keep the instance through the 0.4 s clip and then dispose it; without the sequence's step the disabled text alone must hide once.");
        check(stockKept,
            "LD1a: the cover must never write vanilla's loading text, its enabled state or the LoadingScreen animator, nor claim the stock LoadingText group.");
    }

    // (b) Without the landing edge vanilla's loading writes rent nothing; after an armed load ended, a later write in
    // the same round (waitingForOtherPlayersToRevive, StartOfRound.cs:3911-3912) shows nothing either.
    private static void LoadingTextWithoutTheLeverNeverShows(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        bool untouched = true;

        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        fixture.SceneLoaded();
        untouched &= fixture.Tick(presenter, Frame);
        fixture.LevelGenerating(42);
        untouched &= fixture.Tick(presenter, Frame);
        fixture.LevelGenerated();
        untouched &= fixture.LoadEnded(presenter);
        untouched &= fixture.Tick(presenter, Frame);
        bool neverUnarmed = fixture.Source.Rents == 0 && fixture.Layer.childCount == 0 && !presenter.Drawing;

        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        bool armedShows = fixture.Instance != null && fixture.Source.Rents == 1;
        fixture.LevelGenerated();
        untouched &= fixture.LoadEnded(presenter);
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.Tick(presenter, 0.5f);
        fixture.Hud.loadingText.enabled = true;
        fixture.Hud.loadingText.text = "Waiting for crew...";
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.Tick(presenter, Frame);
        bool noReArm = armedShows && fixture.Source.Rents == 1 && fixture.Layer.childCount == 0 && !presenter.Drawing;
        bool stockKept = untouched && fixture.StockUnclaimed;
        HudThemeContractRows.Reset();

        check(neverUnarmed && noReArm && stockKept,
            "LD1b: vanilla's loading text without the landing edge must never rent or show the Loading prefab, and once an armed load has hidden, a later loading write in the same round must not show it again; the stock loading screen stays untouched.");
    }

    // (c) Mid-load, a switch to Vanilla (no Loading renderer) drops the cover at once, without a Hide clip, and leaves the
    // load armed; a disconnect and the HUD gone each drop it at once and disarm it; a prefab missing a bind point never
    // binds. Vanilla's own screen is untouched.
    private static void ThemeSwitchDisconnectAndFailedBindLeaveVanilla(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        bool untouched = true;

        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        fixture.SceneLoaded();
        untouched &= fixture.Tick(presenter, Frame);
        GameObject instance = fixture.Instance;
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        untouched &= fixture.Tick(presenter, Frame);
        // The animator outlives its destroyed instance as a managed object; Unity's == reads it as null by then.
        bool switchedAway = (object)cues != null && instance == null && fixture.Layer.childCount == 0 && Cues(cues) == "Show"
            && !presenter.Drawing && fixture.Source.Leases[0].Disposals == 1;
        // Hairline back within the same load: the load is still armed, so the next tick with vanilla's text enabled shows a
        // new cover.
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        fixture.LevelGenerating(99);
        untouched &= fixture.Tick(presenter, Frame);
        untouched &= fixture.Tick(presenter, Frame);
        GameObject again = fixture.Instance;
        Animator againCues = again != null ? again.GetComponent<Animator>() : null;
        bool reShown = switchedAway && fixture.Source.Rents == 2 && fixture.Layer.childCount == 1 && again != null
            && (object)againCues != null && Cues(againCues) == "Show" && presenter.Drawing && fixture.ChildrenClaimed;

        // A disconnect mid-load (GameplayUiSessionPatches -> LoadingScreenHud.Reset).
        fixture.LevelGenerated();
        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        GameObject second = fixture.Instance;
        Animator secondCues = second != null ? second.GetComponent<Animator>() : null;
        string before = fixture.Stock;
        presenter.Release();
        untouched &= fixture.Stock == before;
        fixture.SceneLoaded();
        untouched &= fixture.Tick(presenter, Frame);
        bool disconnected = (object)secondCues != null && second == null && Cues(secondCues) == "Show"
            && fixture.Layer.childCount == 0 && fixture.Source.Rents == 3 && !presenter.Drawing;

        // The HUD gone with its scene mid-load.
        fixture.LevelGenerated();
        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        GameObject third = fixture.Instance;
        presenter.Tick(null, Frame);
        untouched &= fixture.Tick(presenter, Frame);
        bool hudGone = third == null && fixture.Layer.childCount == 0 && fixture.Source.Rents == 4 && !presenter.Drawing;
        bool stockKept = untouched && fixture.StockUnclaimed;
        HudThemeContractRows.Reset();

        // A prefab missing its Status never binds: nothing drawn, nothing armed, vanilla's text as it was.
        GameObject broken = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading);
        UnityEngine.Object.DestroyImmediate(broken.transform.Find(LoadingPath.Status).gameObject);
        var brokenFixture = new LoadingHud(broken);
        var brokenPresenter = new LoadingScreenPresenter();
        bool brokenUntouched = true;
        brokenPresenter.Arm();
        brokenFixture.SceneLoadStarted();
        brokenUntouched &= brokenFixture.Tick(brokenPresenter, Frame);
        brokenFixture.SceneLoaded();
        brokenUntouched &= brokenFixture.Tick(brokenPresenter, Frame);
        bool failedBind = brokenUntouched && brokenFixture.StockUnclaimed && brokenFixture.Source.Rents == 1
            && brokenFixture.Layer.childCount == 0 && !brokenPresenter.Drawing
            && brokenFixture.Hud.loadingText.text == "Waiting for crew..." && brokenFixture.Hud.loadingText.enabled;
        HudThemeContractRows.Reset();

        check(switchedAway && reShown,
            "LD1c: a switch to Vanilla (no Loading renderer) mid-load must dispose the shown cover in that frame without a Hide cue, and Hairline coming back within the same load must show a new cover on the next tick with vanilla's text enabled: a second rent, one child under the layer, Show on the new instance, Drawing true.");
        check(disconnected && hudGone,
            "LD1c: a disconnect (Release) and the HUD gone mid-load must each dispose the cover at once, without a Hide cue, and leave nothing armed.");
        check(failedBind && stockKept && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "LD1c: a Loading prefab missing a bind point must draw nothing and disarm; through every release the stock loading screen must stay as vanilla wrote it, its group unclaimed.");
    }

    // (d) #1523 G3g: while the cover is bound, each of vanilla's loading children (DarkenScreen, TextBG, LoadText,
    // LoadTextB) is hidden through a CanvasGroup the claim adds, the LoadingText group itself left alone; the Hide clip's
    // unbind, a theme switch, a round reset (Release) and the HUD gone each hand every child back as found. A failed bind
    // claims nothing.
    private static void StockChildrenHiddenWhileBoundAndHandedBack(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        bool untouched = true;

        presenter.Arm();
        untouched &= fixture.Tick(presenter, Frame);
        bool notBeforeBind = fixture.ChildrenHandedBack;
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        bool claimed = notBeforeBind && fixture.ChildrenClaimed && fixture.StockUnclaimed;
        fixture.LevelGenerated();
        untouched &= fixture.LoadEnded(presenter);
        untouched &= fixture.Tick(presenter, Frame);
        bool heldThroughHide = claimed && fixture.Instance != null && fixture.ChildrenClaimed;
        untouched &= fixture.Tick(presenter, 0.5f);
        bool unbound = heldThroughHide && fixture.Instance == null && fixture.ChildrenHandedBack;

        // A switch to Vanilla (no Loading renderer) mid-load.
        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        bool reclaimed = fixture.ChildrenClaimed;
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        untouched &= fixture.Tick(presenter, Frame);
        bool switched = reclaimed && fixture.Instance == null && fixture.ChildrenHandedBack;

        // A round reset mid-load (StartOfRound's reset -> LoadingScreenHud.Reset -> Release).
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        fixture.LevelGenerated();
        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        bool claimedAgain = fixture.ChildrenClaimed;
        presenter.Release();
        bool reset = claimedAgain && fixture.Instance == null && fixture.ChildrenHandedBack;

        // The HUD gone with its scene mid-load.
        fixture.LevelGenerated();
        fixture.Hud.loadingText.text = string.Empty;
        presenter.Arm();
        fixture.SceneLoadStarted();
        untouched &= fixture.Tick(presenter, Frame);
        bool claimedLast = fixture.ChildrenClaimed;
        presenter.Tick(null, Frame);
        bool hudGone = claimedLast && fixture.Instance == null && fixture.ChildrenHandedBack;
        bool stockKept = untouched && fixture.StockUnclaimed;
        HudThemeContractRows.Reset();

        GameObject broken = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading);
        UnityEngine.Object.DestroyImmediate(broken.transform.Find(LoadingPath.Moon).gameObject);
        var brokenFixture = new LoadingHud(broken);
        var brokenPresenter = new LoadingScreenPresenter();
        brokenPresenter.Arm();
        brokenFixture.SceneLoadStarted();
        bool brokenUntouched = brokenFixture.Tick(brokenPresenter, Frame);
        bool failedBind = brokenUntouched && brokenFixture.Layer.childCount == 0 && !brokenPresenter.Drawing
            && brokenFixture.ChildrenHandedBack && brokenFixture.StockUnclaimed;
        HudThemeContractRows.Reset();

        check(claimed && heldThroughHide && unbound,
            "LD1d: while the Loading cover is bound, DarkenScreen, TextBG, LoadText and LoadTextB must each be hidden through a CanvasGroup the claim adds, with the LoadingText group unclaimed, through the Hide clip; the Hide clip's unbind must hand every child back with no group left.");
        check(switched && reset && hudGone,
            "LD1d: a theme switch, a round reset (Release) and the HUD gone mid-load must each hand all four stock children back in that call, no group left on any.");
        check(failedBind && stockKept && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "LD1d: a Loading prefab missing its Moon must claim no stock child; through every hand-back vanilla's loading text, its animator and its LoadingText group stay as vanilla left them, and no group stays suppressed.");
    }

    // (e) #1523 G3g: the cover names StartOfRound.currentLevel's PlanetName in Moon and its weather in Weather, upper case
    // with words apart and None as CLEAR; with no round or level both are empty and Weather is inactive.
    private static void MoonAndWeatherFromTheCurrentLevel(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { PlanetName = "41 Experimentation", currentWeather = LevelWeatherType.DustClouds }
        };

        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        GameObject instance = fixture.Instance;
        bool weathered = instance != null && Text(instance, LoadingPath.Moon) == "41 Experimentation"
            && Text(instance, LoadingPath.Weather) == "DUST CLOUDS" && instance.transform.Find(LoadingPath.Weather).gameObject.activeSelf;

        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        StartOfRound.Instance.currentLevel = new SelectableLevel { PlanetName = "5 Embrion" };
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        instance = fixture.Instance;
        bool clear = instance != null && Text(instance, LoadingPath.Moon) == "5 Embrion" && Text(instance, LoadingPath.Weather) == "CLEAR"
            && instance.transform.Find(LoadingPath.Weather).gameObject.activeSelf;

        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        StartOfRound.Instance = null;
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        instance = fixture.Instance;
        bool unknown = instance != null && Text(instance, LoadingPath.Moon) == string.Empty && Text(instance, LoadingPath.Weather) == string.Empty
            && !instance.transform.Find(LoadingPath.Weather).gameObject.activeSelf;

        // Still showing: a round without a level keeps the header empty; a level assigned after the first visible frame
        // fills the same instance in place, Weather active again, and a weather corrected after that rewrites it, all
        // without replaying Show.
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        StartOfRound.Instance = new StartOfRound();
        fixture.Tick(presenter, Frame);
        bool levelless = ReferenceEquals(fixture.Instance, instance) && instance != null && Text(instance, LoadingPath.Moon) == string.Empty
            && !instance.transform.Find(LoadingPath.Weather).gameObject.activeSelf;
        var late = new SelectableLevel { PlanetName = "7 Dine", currentWeather = LevelWeatherType.Rainy };
        StartOfRound.Instance.currentLevel = late;
        fixture.Tick(presenter, Frame);
        bool filled = levelless && ReferenceEquals(fixture.Instance, instance) && Text(instance, LoadingPath.Moon) == "7 Dine"
            && Text(instance, LoadingPath.Weather) == "RAINY" && instance.transform.Find(LoadingPath.Weather).gameObject.activeSelf;
        late.currentWeather = LevelWeatherType.Stormy;
        fixture.Tick(presenter, Frame);
        bool corrected = filled && ReferenceEquals(fixture.Instance, instance) && Text(instance, LoadingPath.Weather) == "STORMY"
            && cues != null && Cues(cues) == "Show" && presenter.Drawing;
        presenter.Release();
        HudThemeContractRows.Reset();

        bool words = LoadingScreenPresenter.WeatherWords(LevelWeatherType.Eclipsed) == "ECLIPSED"
            && LoadingScreenPresenter.WeatherWords(LevelWeatherType.Flooded) == "FLOODED"
            && LoadingScreenPresenter.WeatherWords((LevelWeatherType)42) == "42";

        check(weathered && clear,
            "LD1e: Show must write StartOfRound.currentLevel's PlanetName to Moon and its weather to an active Weather, DustClouds as DUST CLOUDS and None as CLEAR.");
        check(unknown,
            "LD1e: with no StartOfRound the cover must show an empty Moon and an empty, inactive Weather.");
        check(corrected,
            "LD1e: while showing, a round without a level must keep the header empty, a level assigned after the first visible frame must fill the same instance's Moon and reactivate Weather, and a weather corrected later must rewrite it, with no second Show.");
        check(words,
            "LD1e: a one-word weather must print in upper case (Eclipsed as ECLIPSED) and a weather past vanilla's enum as its number.");
    }

    // (f) #1523: the cover names the level's contract in Contract, upper case, from Core's MoonAssignments by its levelID:
    // a contracted moon's name, SALVAGE for a moon without a contract; Contracted's literal None (the Company) and no
    // MoonAssignments provider (Contracted absent) leave it empty and inactive. Showing, another level or a new id on the
    // same level rewrites it in place, and a frame with the level unchanged looks nothing up. The row's directory stands
    // in for any provider already registered and hands the registry and StartOfRound back as found.
    private static void ContractFromTheLevelsAssignment(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        StartOfRound roundBefore = StartOfRound.Instance;
        ModuleCapabilityRegistry.TryGet(ModuleCapabilities.MoonAssignments, out object providerBefore);
        if (providerBefore != null)
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.MoonAssignments, providerBefore);
        var directory = new AssignmentDirectory();
        ModuleCapabilityRegistry.Register(ModuleCapabilities.MoonAssignments, directory);
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        StartOfRound.Instance = new StartOfRound { currentLevel = new SelectableLevel { levelID = 1, PlanetName = "20 Adamance" } };

        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        GameObject instance = fixture.Instance;
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        bool contracted = instance != null && Text(instance, LoadingPath.Contract) == "CONTAINMENT BREACH"
            && Active(instance, LoadingPath.Contract);

        // Frames with the level as it was while the status line moves on: no lookup.
        int lookups = directory.Lookups;
        fixture.Tick(presenter, Frame);
        fixture.SceneLoaded();
        for (int i = 0; i < 4; i++)
            fixture.Tick(presenter, Frame);
        bool noFrameLookup = lookups > 0 && directory.Lookups == lookups && presenter.Drawing && ReferenceEquals(fixture.Instance, instance);

        // Still showing: the level replaced by another, then the same level object's id changed, its name and weather not.
        var moved = new SelectableLevel { levelID = 2, PlanetName = "41 Experimentation" };
        StartOfRound.Instance.currentLevel = moved;
        fixture.Tick(presenter, Frame);
        bool replaced = instance != null && ReferenceEquals(fixture.Instance, instance) && Text(instance, LoadingPath.Contract) == "SALVAGE"
            && Active(instance, LoadingPath.Contract);
        moved.levelID = 1;
        fixture.Tick(presenter, Frame);
        bool inPlace = replaced && ReferenceEquals(fixture.Instance, instance) && Text(instance, LoadingPath.Contract) == "CONTAINMENT BREACH"
            && cues != null && Cues(cues) == "Show" && presenter.Drawing;

        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        StartOfRound.Instance.currentLevel = new SelectableLevel { levelID = 2, PlanetName = "5 Embrion" };
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        instance = fixture.Instance;
        bool salvage = instance != null && Text(instance, LoadingPath.Contract) == "SALVAGE" && Active(instance, LoadingPath.Contract);

        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        StartOfRound.Instance.currentLevel = new SelectableLevel { levelID = 3, PlanetName = "71 Gordion" };
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        instance = fixture.Instance;
        bool company = instance != null && Text(instance, LoadingPath.Moon) == "71 Gordion"
            && Text(instance, LoadingPath.Contract) == string.Empty && !Active(instance, LoadingPath.Contract);

        presenter.Release();
        fixture.Hud.loadingText.text = string.Empty;
        ModuleCapabilityRegistry.Unregister(ModuleCapabilities.MoonAssignments, directory);
        StartOfRound.Instance.currentLevel = new SelectableLevel { levelID = 1, PlanetName = "20 Adamance" };
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Tick(presenter, Frame);
        instance = fixture.Instance;
        bool absent = instance != null && Text(instance, LoadingPath.Moon) == "20 Adamance"
            && Text(instance, LoadingPath.Contract) == string.Empty && !Active(instance, LoadingPath.Contract);
        presenter.Release();
        if (providerBefore != null)
            ModuleCapabilityRegistry.Register(ModuleCapabilities.MoonAssignments, providerBefore);
        StartOfRound.Instance = roundBefore;
        HudThemeContractRows.Reset();

        check(contracted,
            "LD1f: Show on a contracted moon must write its MoonAssignments DisplayName in upper case to an active Contract, Containment Breach as CONTAINMENT BREACH.");
        check(salvage,
            "LD1f: Show on a moon without a contract must write Contracted's Salvage as SALVAGE to an active Contract.");
        check(company,
            "LD1f: Show on the Company (Contracted's literal None, its lookup true) must leave Contract empty and inactive.");
        check(absent,
            "LD1f: with no MoonAssignments provider registered (Contracted absent) Show must leave Contract empty and inactive.");
        check(inPlace,
            "LD1f: while showing, another level must rewrite Contract in place (SALVAGE) and the same level's levelID changing must rewrite it again, with no second Show.");
        check(noFrameLookup,
            "LD1f: while showing, frames with the level unchanged (the status line moving on) must not look the contract up again: no per-frame MoonAssignments lookup.");
    }

    // (g) #1523: Contract is a required bind point: a Loading prefab without it (a bundle built before the contract
    // name) never binds, as LD1d's missing Moon: nothing drawn, vanilla's loading screen as it was.
    private static void MissingContractNeverBinds(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        GameObject broken = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading);
        UnityEngine.Object.DestroyImmediate(broken.transform.Find(LoadingPath.Contract).gameObject);
        var fixture = new LoadingHud(broken);
        var presenter = new LoadingScreenPresenter();
        presenter.Arm();
        fixture.SceneLoadStarted();
        bool untouched = fixture.Tick(presenter, Frame);
        fixture.SceneLoaded();
        untouched &= fixture.Tick(presenter, Frame);
        bool failedBind = untouched && fixture.Source.Rents == 1 && fixture.Layer.childCount == 0 && !presenter.Drawing
            && fixture.ChildrenHandedBack && fixture.StockUnclaimed;
        presenter.Release();
        HudThemeContractRows.Reset();

        check(failedBind && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "LD1g: a Loading prefab missing its Contract must fail to bind: nothing drawn, one rent, the layer empty, no stock child or group claimed and no group left suppressed.");
    }

    // (2a) #1882: after the end of generation the claim on vanilla's four loading children holds through the Hide clip and
    // on while vanilla's own LoadingText group fades out (0.6 s against the 0.4 s Hide); the hand-back comes in the first
    // tick that group reads alpha 0, the instance kept until then, and Drawing follows the Hide clip alone.
    private static void StockFadeHoldsTheClaim(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        var watch = new HoldWatch("LD2a", fixture, presenter, groupsBefore);
        fixture.Probe = watch.See;

        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        bool shown = fixture.Instance != null && presenter.Drawing && fixture.ChildrenClaimed;
        fixture.LoadEndsAndFades(presenter, 1f);
        bool stockKept = fixture.Untouched && fixture.StockUnclaimed;
        string flash = fixture.Failure;
        presenter.Release();
        HudThemeContractRows.Reset();

        check(flash == null, flash);
        check(shown && watch.HandBackAt >= 0f && watch.HandBackAt == watch.IdleAt,
            FormattableString.Invariant($"LD2a: the stock children must come back in the first tick vanilla's LoadingText group reads alpha 0 ({watch.IdleAt:0.00} s after the end of generation), the instance gone, every lease disposed and no group left; got {(watch.HandBackAt < 0f ? "no hand-back within 1 s" : FormattableString.Invariant($"{watch.HandBackAt:0.00} s"))}."));
        check(watch.InstanceKept && watch.HandBackAt > LoadingScreenPresenter.HideSeconds,
            "LD2a: the Loading instance must outlive the 0.4 s Hide clip and stay the same instance until the hand-back.");
        check(watch.DrawingFollowsClip,
            "LD2a: Drawing must stay true until the Hide clip has run and read false from then on, through the hold.");
        check(stockKept,
            "LD2a: through the landing and the hold the cover must never write vanilla's loading text, its enabled state, the LoadingScreen animator or its root group, nor claim that group.");
    }

    // (2b) #1882: the hold follows vanilla's LoadingText node, not a timer: its group held at alpha 0.5 for 3 s past the
    // Hide clip keeps all four children claimed, alpha 0 with IsLoading raised again still does, and IsLoading down with
    // the group at 0 hands them back in that tick.
    private static void HoldFollowsStockStateNotTime(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        GameObject instance = fixture.Instance;
        fixture.LevelGenerated();
        bool untouched = fixture.LoadEnded(presenter);

        // The Hide clip and 3 s past it, the group held at 0.5.
        string released = null;
        int frames = (int)Math.Round((LoadingScreenPresenter.HideSeconds + 3f) / Frame);
        for (int i = 1; i <= frames && released == null; i++)
        {
            fixture.Step(presenter, 0.5f);
            if (!fixture.ChildrenClaimed)
                released = FormattableString.Invariant($"LD2b: stock children handed back {i * Frame:0.00} s after the end of generation while vanilla's LoadingText group held alpha 0.50; the hold must follow the group, not a timer.");
        }
        bool held = instance != null && ReferenceEquals(fixture.Instance, instance) && !presenter.Drawing;

        // The group transparent, IsLoading raised again.
        fixture.Hud.LoadingScreen.SetBool("IsLoading", true);
        bool loadingHolds = true;
        for (int i = 0; i < 30; i++)
        {
            fixture.Step(presenter, 0f);
            loadingHolds &= fixture.ChildrenClaimed && ReferenceEquals(fixture.Instance, instance) && !presenter.Drawing;
        }

        fixture.Hud.LoadingScreen.SetBool("IsLoading", false);
        fixture.Step(presenter, 0f);
        bool idleBack = HandedBack(fixture, groupsBefore) && !presenter.Drawing;
        bool stockKept = untouched && fixture.Untouched && fixture.StockUnclaimed;
        presenter.Release();
        HudThemeContractRows.Reset();

        check(released == null, released);
        check(held,
            "LD2b: 3 s past the Hide clip with vanilla's LoadingText group at alpha 0.5 the cover must be down (Drawing false) and its instance kept.");
        check(loadingHolds,
            "LD2b: with vanilla's LoadingText group at alpha 0 but IsLoading raised again the stock children must stay claimed and the instance kept.");
        check(idleBack,
            "LD2b: IsLoading down with vanilla's LoadingText group at alpha 0 must hand every stock child back in that tick, the instance gone and no group left.");
        check(stockKept,
            "LD2b: through the hold the cover must never write vanilla's loading text, its enabled state, the LoadingScreen animator or its root group.");
    }

    // (2c) #1882: the hold ends at once on every hand-back that ends the cover: Release (a round or session boundary), a
    // switch to Vanilla, the HUD gone (no HUDManager, or one without its LoadingScreen). A landing edge and a new load
    // during the hold show the cover again on the bound instance, and that load's own end holds again until alpha 0.
    private static void HoldHandsBackOnEveryRelease(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;

        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        bool held = IntoTheHold(fixture, presenter);
        presenter.Release();
        bool released = HandedBack(fixture, groupsBefore) && !presenter.Drawing;
        // Nothing armed since: a later loading line rents and claims nothing.
        fixture.SceneLoadStarted();
        fixture.Step(presenter, 0.3f);
        released &= HandedBack(fixture, groupsBefore) && fixture.Source.Rents == 1 && !presenter.Drawing && fixture.Untouched;
        HudThemeContractRows.Reset();

        // HudThemePackages.Changed reaches ThemeChanged in the switch's own call.
        fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        presenter = new LoadingScreenPresenter();
        held &= IntoTheHold(fixture, presenter);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        presenter.ThemeChanged();
        bool switched = HandedBack(fixture, groupsBefore) && !presenter.Drawing;
        fixture.Step(presenter, 0.3f);
        switched &= HandedBack(fixture, groupsBefore) && fixture.Source.Rents == 1 && fixture.Untouched;
        HudThemeContractRows.Reset();

        fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        presenter = new LoadingScreenPresenter();
        held &= IntoTheHold(fixture, presenter);
        presenter.Tick(null, Frame);
        bool hudGone = HandedBack(fixture, groupsBefore) && !presenter.Drawing;
        HudThemeContractRows.Reset();

        fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        presenter = new LoadingScreenPresenter();
        held &= IntoTheHold(fixture, presenter);
        Animator screen = fixture.Hud.LoadingScreen;
        fixture.Hud.LoadingScreen = null;
        presenter.Tick(fixture.Hud, Frame);
        fixture.Hud.LoadingScreen = screen;
        hudGone &= HandedBack(fixture, groupsBefore) && !presenter.Drawing;
        HudThemeContractRows.Reset();

        // A landing edge, then LOADING WORLD..., while vanilla's group still reads 0.3.
        fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        presenter = new LoadingScreenPresenter();
        held &= IntoTheHold(fixture, presenter);
        GameObject instance = fixture.Instance;
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        presenter.Arm();
        fixture.SceneLoadStarted();
        fixture.Step(presenter, 0.3f);
        bool reshown = instance != null && ReferenceEquals(fixture.Instance, instance) && presenter.Drawing && fixture.ChildrenClaimed
            && cues != null && Cues(cues) == "Show|Hide|Show" && fixture.Source.Rents == 1
            && Text(instance, LoadingPath.Status) == "LOADING WORLD...";
        var watch = new HoldWatch("LD2c", fixture, presenter, groupsBefore);
        fixture.Probe = watch.See;
        fixture.LoadRuns(presenter);
        fixture.LoadEndsAndFades(presenter, 1f);
        string flash = fixture.Failure;
        bool heldAgain = flash == null && watch.HandBackAt >= 0f && watch.HandBackAt == watch.IdleAt && watch.InstanceKept
            && fixture.Source.Rents == 1 && fixture.Source.Leases[0].Disposals == 1;
        bool stockKept = fixture.Untouched && fixture.StockUnclaimed;
        presenter.Release();
        HudThemeContractRows.Reset();

        check(held,
            "LD2c: past the Hide clip with vanilla's LoadingText group at alpha 0.3 the cover must be down (Drawing false) while its instance and the claim on all four stock children stay.");
        check(released,
            "LD2c: Release during the hold must hand every stock child back at once, the instance gone, every lease disposed and no group left, and leave nothing armed: a later loading line rents nothing.");
        check(switched,
            "LD2c: a switch to Vanilla during the hold must hand every stock child back in the ThemeChanged call, the instance gone and no group left.");
        check(hudGone,
            "LD2c: the HUD gone during the hold (no HUDManager, or one without its LoadingScreen) must hand every stock child back in that tick, the instance gone and no group left.");
        check(reshown,
            "LD2c: a landing edge and a new loading line during the hold must show the cover again on the bound instance: Show replayed, Status LOADING WORLD..., Drawing true, all four children claimed, no second rent.");
        check(heldAgain, flash ?? "LD2c: the re-shown cover's own end must hold the claim until vanilla's LoadingText group reads alpha 0 and hand back in that tick, one instance and one lease throughout.");
        check(stockKept,
            "LD2c: through the hold and the second load the cover must never write vanilla's loading text, its enabled state, the LoadingScreen animator or its root group.");
    }

    // (2d) #1882: the start-of-load edge. Unity's animation update runs before the LateUpdate pump, so vanilla's group may
    // already rise in the frame its first loading line is written: that frame's tick claims all four children. In the
    // client's order (the landing RPC, LOADING WORLD..., then Waiting for crew... raising IsLoading and the group) no
    // frame has the group above 0 with a child unclaimed.
    private static void FirstLoadingFrameClaimsTheStock(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        presenter.Arm();
        fixture.Step(presenter, 0f);
        bool armedUnclaimed = fixture.ChildrenHandedBack && fixture.Source.Rents == 0;
        // One frame: the text enabled with its line, IsLoading raised and the group already at 0.1.
        fixture.SceneLoaded();
        fixture.Step(presenter, 0.1f);
        bool firstFrame = armedUnclaimed && fixture.ChildrenClaimed && presenter.Drawing && fixture.Untouched;
        presenter.Release();
        bool releasedFirst = HandedBack(fixture, groupsBefore);
        HudThemeContractRows.Reset();

        var client = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var clientPresenter = new LoadingScreenPresenter();
        client.Probe = (sinceEnd, alpha) => alpha > 0f && !client.ChildrenClaimed
            ? FormattableString.Invariant($"LD2d: in the client's order a stock child was unclaimed {When(sinceEnd)} while vanilla's LoadingText group was at alpha {alpha:0.00}.")
            : null;
        client.Lever(clientPresenter, 0f);
        client.LoadRuns(clientPresenter);
        string flash = client.Failure;
        bool clientOrder = flash == null && client.ChildrenClaimed && clientPresenter.Drawing && client.Untouched;
        clientPresenter.Release();
        bool releasedClient = HandedBack(client, groupsBefore);
        HudThemeContractRows.Reset();

        check(firstFrame,
            "LD2d: the tick of the frame that writes vanilla's first loading line, raises IsLoading and lifts its group to 0.1 must claim all four stock children and show the cover, the stock screen unwritten.");
        check(clientOrder, flash ?? "LD2d: in the client's order the cover must show with all four stock children claimed, the stock screen unwritten.");
        check(releasedFirst && releasedClient,
            "LD2d: Release must hand every stock child back with no group left.");
    }

    // (2e) #1882: under the Vanilla theme the stock loading screen stays vanilla's through a whole landing, its group rising
    // and fading out: no claim, no group added on a child, nothing suppressed, nothing rented or drawn, and no write to the
    // text, its enabled state, the animator or the root group.
    private static void VanillaThemeLeavesTheStockScreen(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
        var presenter = new LoadingScreenPresenter();
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        fixture.Probe = (sinceEnd, alpha) => fixture.ChildrenHandedBack && fixture.StockGroupUnclaimed
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore && !presenter.Drawing && fixture.Layer.childCount == 0
            && fixture.Source.Rents == 0 && fixture.Untouched
                ? null
                : FormattableString.Invariant($"LD2e: under the Vanilla theme the cover touched vanilla's loading screen {When(sinceEnd)}, its group at alpha {alpha:0.00}: no stock child may be claimed or get a group, no group suppressed, nothing rented or drawn, and the text, its enabled state, the animator and the root group unwritten.");
        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        fixture.LoadEndsAndFades(presenter, 1f);
        string touched = fixture.Failure;
        bool vanilla = touched == null && fixture.Untouched && fixture.StockUnclaimed && fixture.Source.Rents == 0;
        presenter.Release();
        HudThemeContractRows.Reset();

        check(vanilla, touched ?? "LD2e: under the Vanilla theme a whole landing must leave vanilla's loading screen as vanilla wrote it, nothing rented.");
    }

    // #1882: a fresh Hairline landing up to the hold: the load shown, its end, then 0.5 s with vanilla's group held at
    // alpha 0.3, past the 0.4 s Hide clip. True when the cover is down (Drawing false) while its instance and the claim on
    // all four stock children stay.
    private static bool IntoTheHold(LoadingHud fixture, LoadingScreenPresenter presenter)
    {
        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        GameObject instance = fixture.Instance;
        fixture.LevelGenerated();
        bool untouched = fixture.LoadEnded(presenter);
        for (int i = 0; i < 30; i++)
            fixture.Step(presenter, 0.3f);
        return untouched && fixture.Untouched && instance != null && ReferenceEquals(fixture.Instance, instance)
            && fixture.ChildrenClaimed && !presenter.Drawing;
    }

    // #1882: everything handed back: no instance on the layer, every lease disposed once, no stock child carrying a group,
    // the root group unclaimed and no group left suppressed.
    private static bool HandedBack(LoadingHud fixture, int groupsBefore)
    {
        if (fixture.Layer.childCount != 0 || !fixture.ChildrenHandedBack || !fixture.StockGroupUnclaimed
            || HudSuppressionRegistry.SuppressedGroupCount != groupsBefore)
            return false;
        foreach (StubPrefabLease lease in fixture.Source.Leases)
        {
            if (lease.Disposals != 1)
                return false;
        }
        return true;
    }

    // #1882: the FadeOut clip's root alpha e seconds into the state: 1 - 8.333333 e^2 + 9.259259 e^3 on [0, 0.6], 0 from
    // its last frame on.
    private static float StockFadeOutAlpha(float e)
    {
        if (e <= 0f)
            return 1f;
        if (e >= StockFadeOutSeconds)
            return 0f;
        float alpha = 1f - 8.333333f * e * e + 9.259259f * e * e * e;
        return alpha > 0f ? alpha : 0f;
    }

    private static string When(float sinceEnd) =>
        sinceEnd < 0f ? "during the load" : FormattableString.Invariant($"{sinceEnd:0.00} s after the end of generation");

    private static string Cues(Animator animator) => string.Join("|", animator.Calls);

    private static string Text(GameObject instance, string path) =>
        instance.transform.Find(path).GetComponent<TextMeshProUGUI>().text;

    private static bool Active(GameObject instance, string path) => instance.transform.Find(path).gameObject.activeSelf;

    // The stock loading screen (HUDManager.LoadingScreen on Canvas/LoadingText, the node's CanvasGroup at the authored
    // alpha 0; its children DarkenScreen, TextBG, LoadText and LoadTextB, which holds loadingText), GameplayHudHost's
    // Loading layer beside it, and a Hairline package whose Loading renderer instantiates there. In orbit the text is
    // disabled and empty, as the last landing left it.
    private sealed class LoadingHud
    {
        internal readonly HUDManager Hud = new HUDManager();
        internal readonly Transform Layer;
        internal readonly StubPrefabSource Source;
        private readonly CanvasGroup _stockGroup;
        private readonly GameObject[] _children;

        internal LoadingHud(GameObject prefab)
        {
            var canvas = new GameObject("Canvas");
            var stock = new GameObject("LoadingText");
            stock.transform.SetParent(canvas.transform, false);
            _stockGroup = stock.AddComponent<CanvasGroup>();
            _stockGroup.alpha = 0f;
            Hud.LoadingScreen = stock.AddComponent<Animator>();
            // Vanilla's children of LoadingText (SampleSceneRelay), in its order; loadingText is LoadTextB's.
            string[] names = { "DarkenScreen", "TextBG", "LoadText", "LoadTextB" };
            _children = new GameObject[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                _children[i] = new GameObject(names[i]);
                _children[i].transform.SetParent(stock.transform, false);
            }
            Hud.loadingText = _children[3].AddComponent<TextMeshProUGUI>();
            Hud.loadingText.enabled = false;
            Hud.loadingText.text = string.Empty;

            var layer = new GameObject("Y4NGZ_LoadingLayer");
            layer.transform.SetParent(canvas.transform, false);
            layer.AddComponent<CanvasGroup>();
            Layer = layer.transform;

            Source = new StubPrefabSource(prefab);
            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.Loading,
                new HudLoadingPrefabRenderer(Source, () => Layer)));
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
        }

        // The bound Loading prefab's instance, or null.
        internal GameObject Instance => Layer.childCount > 0 ? Layer.GetChild(0).gameObject : null;

        // The stock group as authored and claimed by no holder.
        internal bool StockUnclaimed => _stockGroup.alpha == 0f && !HudSuppressionRegistry.IsSuppressed(_stockGroup);

        // #1882: the stock group claimed by no holder, whatever alpha vanilla's animator gave it.
        internal bool StockGroupUnclaimed => !HudSuppressionRegistry.IsSuppressed(_stockGroup);

        // #1882: whether every Step and the end of each modelled load left the stock screen as vanilla wrote it.
        internal bool Untouched { get; private set; } = true;

        // #1882: read after every Step with the seconds since the end of generation (negative during the load) and the
        // frame's stock alpha; the first message it returns stays in Failure.
        internal Func<float, float, string> Probe { get; set; }

        internal string Failure { get; private set; }

        // #1523 G3g: every stock child carries a group at alpha 0 the prefab theme suppresses.
        internal bool ChildrenClaimed
        {
            get
            {
                foreach (GameObject child in _children)
                {
                    CanvasGroup group = child.GetComponent<CanvasGroup>();
                    if (group == null || group.alpha != 0f || !HudSuppressionRegistry.IsSuppressed(group))
                        return false;
                }
                return true;
            }
        }

        // #1523 G3g: no stock child carries a group: each is as vanilla built it (none of them has one of its own).
        internal bool ChildrenHandedBack
        {
            get
            {
                foreach (GameObject child in _children)
                    if (child.GetComponent<CanvasGroup>() != null)
                        return false;
                return true;
            }
        }

        // Everything the cover must leave alone: the text, its enabled state and every write to the stock animator.
        internal string Stock =>
            $"{Hud.loadingText.enabled}|{Hud.loadingText.text}|{string.Join(",", Hud.LoadingScreen.Calls)}|{_stockGroup.alpha}";

        // StartOfRound.SceneManager_OnLoad (StartOfRound.cs:831-832).
        internal void SceneLoadStarted()
        {
            Hud.loadingText.enabled = true;
            Hud.loadingText.text = "LOADING WORLD...";
        }

        // StartOfRound.SceneManager_OnLoadComplete1 before the doors opened (StartOfRound.cs:776-781).
        internal void SceneLoaded()
        {
            Hud.loadingText.enabled = true;
            Hud.LoadingScreen.SetBool("IsLoading", true);
            Hud.loadingText.text = "Waiting for crew...";
        }

        // RoundManager.GenerateNewLevelClientRpc (RoundManager.cs:1179-1180).
        internal void LevelGenerating(int seed)
        {
            Hud.loadingText.text = "Random seed: " + seed;
            Hud.LoadingScreen.SetBool("IsLoading", true);
        }

        // RoundManager.FinishGeneratingNewLevelClientRpc (RoundManager.cs:1562-1563).
        internal void LevelGenerated()
        {
            Hud.loadingText.enabled = false;
            Hud.LoadingScreen.SetBool("IsLoading", false);
        }

        // One frame of the presenter; false when it changed anything of the stock loading screen.
        internal bool Tick(LoadingScreenPresenter presenter, float deltaTime)
        {
            string before = Stock;
            presenter.Tick(Hud, deltaTime, Gate);
            return Stock == before;
        }

        // The gate as GameplayUiVisibility.LoadingTextGate hands it every tick.
        internal GameplayUiHideReason Gate { get; set; }

        // An openingDoorsSequence step, as LoadingScreenHud forwards it; false when it changed the stock screen.
        internal bool LoadEnded(LoadingScreenPresenter presenter)
        {
            string before = Stock;
            presenter.LoadEnded();
            return Stock == before;
        }

        // #1882: one frame. Vanilla's animator writes alpha to the LoadingText group first (Unity's animation update runs
        // before the LateUpdate pump that ticks the presenter), never inside the tick; then the presenter ticks and Probe
        // reads the frame.
        internal void Step(LoadingScreenPresenter presenter, float alpha, float sinceEnd = -1f)
        {
            _stockGroup.alpha = alpha;
            Untouched &= Tick(presenter, Frame);
            string failure = Probe != null ? Probe(sinceEnd, alpha) : null;
            if (Failure == null)
                Failure = failure;
        }

        // #1882: the landing edge, then LOADING WORLD..., each in its own frame with vanilla's group at alpha (idle at 0 on
        // a landing from orbit).
        internal void Lever(LoadingScreenPresenter presenter, float alpha)
        {
            presenter.Arm();
            Step(presenter, alpha);
            SceneLoadStarted();
            Step(presenter, alpha);
        }

        // #1882: the rest of the load: Waiting for crew... raises IsLoading and the Fade state takes the group to 1 in
        // 0.05 s; then the seed line.
        internal void LoadRuns(LoadingScreenPresenter presenter)
        {
            SceneLoaded();
            for (int i = 1; i <= 6; i++)
                Step(presenter, Math.Min(1f, i * Frame / StockFadeInSeconds));
            LevelGenerating(12345678);
            Step(presenter, 1f);
        }

        // #1882: the end of generation (the text disabled, IsLoading down and openingDoorsSequence's first step in one
        // frame), then seconds of frames with the group on vanilla's FadeOut curve.
        internal void LoadEndsAndFades(LoadingScreenPresenter presenter, float seconds)
        {
            LevelGenerated();
            Untouched &= LoadEnded(presenter);
            int frames = (int)Math.Round(seconds / Frame);
            for (int i = 1; i <= frames; i++)
            {
                float sinceEnd = i * Frame;
                Step(presenter, StockFadeOutAlpha(sinceEnd), sinceEnd);
            }
        }
    }

    // (f) The Immersive frame's loading text: it binds on the first enabled, non-empty text with the first status and the
    // four stock children held, follows crew and seed with no further cue, hides once, and never writes vanilla's text, enabled
    // state, animator or root group.
    private static void FrameLoadingBindsOnTheFirstTextAndFollowsEveryStatus(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        LoadingHud fixture = rig.Fixture;
        LoadingScreenPresenter presenter = rig.Presenter;

        presenter.Arm();
        fixture.Step(presenter, 0f);
        bool quiet = rig.Renderer.Views.Count == 0 && !presenter.Drawing && FrameHandedBack(rig);

        fixture.SceneLoadStarted();
        fixture.Step(presenter, 0f);
        FrameLoadingView view = rig.Renderer.Last;
        bool bound = view != null && presenter.Drawing && view.CueLog == "Show" && view.Statuses.Count == 1
            && view.Statuses[0] == "LOADING WORLD..." && fixture.ChildrenClaimed;

        fixture.LoadRuns(presenter);
        bool follows = bound && rig.Renderer.Views.Count == 1 && view.CueLog == "Show" && presenter.Drawing && fixture.ChildrenClaimed
            && string.Join("|", view.Statuses) == "LOADING WORLD...|Waiting for crew...|Random seed: 12345678";

        fixture.LoadEndsAndFades(presenter, 1f);
        bool hid = follows && view.CueLog == "Show|Hide" && view.Disposals == 1 && !presenter.Drawing && FrameHandedBack(rig);
        bool stockKept = fixture.Untouched && fixture.StockUnclaimed;
        rig.Dispose();

        check(quiet && bound,
            "LD2f: an armed presenter over the frame's loading renderer must bind nothing until vanilla's text is enabled and not empty, then show once with the first status LOADING WORLD... and the four stock children held.");
        check(follows && hid,
            "LD2f: Waiting for crew... and Random seed: N must reach the same view as statuses with no further cue, the end of generation must play Hide once, and the view must go with every stock child handed back once vanilla's node is idle.");
        check(stockKept,
            "LD2f: the frame's loading text must never write vanilla's loading text, its enabled state, the LoadingScreen animator or the stock root group.");
    }

    // (g) The frame stops drawing the Loading surface while the text shows: the view goes inside that call with no Hide cue
    // and the children come back; the load stays armed, so the frame returning in the same load shows a new view with the
    // current status, and a frame that never returns leaves vanilla's screen until the next landing edge. A frame off at the
    // first text binds and claims nothing until it comes on.
    private static void FrameLoadingHandsBackWhenTheFrameStopsAndShowsAgainWhenItReturns(Action<bool, string> check)
    {
        bool standDown = false;
        bool returns = false;
        bool neverReturns = false;
        bool nextLoad = false;
        bool offAtFirstText = false;
        bool offThenOn = false;
        bool stockKept = true;

        var rigReturns = new FrameLoadingRig();
        WhileWatchingRenderers(rigReturns, () =>
        {
            LoadingHud fixture = rigReturns.Fixture;
            LoadingScreenPresenter presenter = rigReturns.Presenter;
            fixture.Lever(presenter, 0f);
            fixture.LoadRuns(presenter);
            FrameLoadingView view = rigReturns.Renderer.Last;
            bool showing = view != null && presenter.Drawing && fixture.ChildrenClaimed;
            string cues = view != null ? view.CueLog : null;

            rigReturns.FrameOff();
            standDown = showing && view.Disposals == 1 && view.CueLog == cues && !presenter.Drawing && FrameHandedBack(rigReturns);
            for (int i = 0; i < 10; i++)
                fixture.Step(presenter, 1f);
            standDown &= rigReturns.Renderer.Views.Count == 1 && FrameHandedBack(rigReturns);

            rigReturns.FrameOn();
            for (int i = 0; i < 10; i++)
                fixture.Step(presenter, 1f);
            FrameLoadingView again = rigReturns.Renderer.Last;
            returns = showing && rigReturns.Renderer.Views.Count == 2 && again != view && again.CueLog == "Show"
                && again.Statuses.Count > 0 && again.Statuses[0] == "Random seed: 12345678" && presenter.Drawing
                && fixture.ChildrenClaimed && view.Disposals == 1;
            stockKept &= fixture.Untouched && fixture.StockGroupUnclaimed;
        });

        var rigNever = new FrameLoadingRig();
        WhileWatchingRenderers(rigNever, () =>
        {
            LoadingHud fixture = rigNever.Fixture;
            LoadingScreenPresenter presenter = rigNever.Presenter;
            fixture.Lever(presenter, 0f);
            fixture.LoadRuns(presenter);
            bool showing = rigNever.Renderer.Last != null && presenter.Drawing && fixture.ChildrenClaimed;

            rigNever.FrameOff();
            for (int i = 0; i < 10; i++)
                fixture.Step(presenter, 1f);
            fixture.LoadEndsAndFades(presenter, 1f);
            neverReturns = showing && rigNever.Renderer.Views.Count == 1 && !presenter.Drawing && FrameHandedBack(rigNever);
            stockKept &= fixture.Untouched && fixture.StockUnclaimed;

            // The load's end disarmed the handed-back load: a stray text with the frame back and no Arm shows nothing.
            rigNever.FrameOn();
            fixture.Hud.loadingText.enabled = true;
            fixture.Hud.loadingText.text = "Waiting for crew...";
            for (int i = 0; i < 5; i++)
                fixture.Step(presenter, 0f);
            neverReturns &= rigNever.Renderer.Views.Count == 1 && !presenter.Drawing && FrameHandedBack(rigNever);
            fixture.Hud.loadingText.enabled = false;
            fixture.Hud.loadingText.text = string.Empty;
            fixture.Lever(presenter, 0f);
            nextLoad = rigNever.Renderer.Views.Count == 2 && presenter.Drawing && fixture.ChildrenClaimed;
        });

        var rigOff = new FrameLoadingRig();
        WhileWatchingRenderers(rigOff, () =>
        {
            LoadingHud fixture = rigOff.Fixture;
            LoadingScreenPresenter presenter = rigOff.Presenter;
            rigOff.FrameOff();
            fixture.Lever(presenter, 0f);
            offAtFirstText = rigOff.Renderer.Views.Count == 0 && !presenter.Drawing && FrameHandedBack(rigOff);
            fixture.LoadRuns(presenter);
            offAtFirstText &= rigOff.Renderer.Views.Count == 0 && !presenter.Drawing && FrameHandedBack(rigOff);

            rigOff.FrameOn();
            fixture.Step(presenter, 1f);
            FrameLoadingView view = rigOff.Renderer.Last;
            offThenOn = view != null && rigOff.Renderer.Views.Count == 1 && view.CueLog == "Show" && view.Statuses.Count > 0
                && view.Statuses[0] == "Random seed: 12345678" && presenter.Drawing && fixture.ChildrenClaimed;
            stockKept &= fixture.Untouched && fixture.StockGroupUnclaimed;
        });

        check(standDown,
            "LD2g: the frame's Loading renderer going away while the text shows must dispose the view in the switch's own call with no Hide cue and hand every stock child back, and nothing may bind while it is gone.");
        check(returns,
            "LD2g: the frame returning in the same load must show a second view within ten ticks, with cue Show, its first status Random seed: 12345678, Drawing true and all four stock children claimed, the first view disposed once.");
        check(neverReturns && nextLoad,
            "LD2g: a frame that never returns must leave one view only, nothing drawing and vanilla's screen handed back through the end of the load, the load's end disarms it (a later text without a landing edge shows nothing), and the next landing edge with the frame on must show a new view.");
        check(offAtFirstText && offThenOn,
            "LD2g: a frame off before the lever must bind no view and never claim the stock children, and the frame coming on mid-load must show a view with the current status.");
        check(stockKept,
            "LD2g: the stand-down and the return must never write vanilla's loading text, its enabled state, the LoadingScreen animator or the stock root group.");
    }

    // Runs body with the rig's presenter told of every theme renderer change, as LoadingScreenHud does, then ends the row.
    private static void WhileWatchingRenderers(FrameLoadingRig rig, Action body)
    {
        Action changed = rig.Presenter.ThemeChanged;
        HudThemePackages.Changed += changed;
        try
        {
            body();
        }
        finally
        {
            HudThemePackages.Changed -= changed;
            rig.Dispose();
        }
    }

    // (h) Release ends the view at once; a presenter never armed shows nothing for any text, and shows after its own Arm.
    private static void FrameLoadingGoesWithReleaseAndNeverShowsUnarmed(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        LoadingHud fixture = rig.Fixture;
        LoadingScreenPresenter presenter = rig.Presenter;
        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        FrameLoadingView view = rig.Renderer.Last;
        bool showing = view != null && presenter.Drawing && fixture.ChildrenClaimed;
        string cues = view != null ? view.CueLog : null;
        presenter.Release();
        bool released = showing && view.Disposals == 1 && view.CueLog == cues && !presenter.Drawing && FrameHandedBack(rig);
        rig.Dispose();

        rig = new FrameLoadingRig();
        fixture = rig.Fixture;
        presenter = rig.Presenter;
        fixture.SceneLoadStarted();
        for (int i = 0; i < 5; i++)
            fixture.Step(presenter, 0f);
        fixture.SceneLoaded();
        fixture.Step(presenter, 1f);
        fixture.LevelGenerating(7);
        fixture.Step(presenter, 1f);
        bool unarmed = rig.Renderer.Views.Count == 0 && !presenter.Drawing && FrameHandedBack(rig);
        presenter.Arm();
        fixture.Step(presenter, 1f);
        bool armed = rig.Renderer.Views.Count == 1 && presenter.Drawing && fixture.ChildrenClaimed;
        bool stockKept = fixture.Untouched && fixture.StockGroupUnclaimed;
        rig.Dispose();

        check(released,
            "LD2h: Release while the frame's loading text shows must dispose the view at once, with no Hide cue, and hand every stock child back.");
        check(unarmed && armed && stockKept,
            "LD2h: with vanilla's text enabled and no landing edge the presenter must show and claim nothing, and it must show after its own Arm, with vanilla's text, enabled state, animator and root group never written.");
    }

    // (i) Y4NGZUI draws the surface only while it owns it: Vanilla leaves vanilla's screen alone, Hairline without a third-party
    // owner draws its cover as before, and a loaded third-party owner (under Hairline and under the frame) leaves vanilla's
    // screen alone, also when it appears mid-load: the drawn view is released in that tick.
    private static void FrameLoadingIsDrawnOnlyWhileY4ngzUiOwnsTheSurface(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig(HudTheme.Vanilla);
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        bool vanilla = rig.Renderer.Views.Count == 0 && !rig.Presenter.Drawing && FrameHandedBack(rig) && rig.Fixture.Source.Rents == 0
            && rig.Fixture.Instance == null && rig.Fixture.Untouched;
        rig.Dispose();

        // Armed under Vanilla and ticked with no text: still armed, so the switch to Hairline before the first text shows the cover.
        rig = new FrameLoadingRig(HudTheme.Vanilla);
        rig.Presenter.Arm();
        rig.Fixture.Step(rig.Presenter, 0f);
        rig.Fixture.Step(rig.Presenter, 0f);
        bool vanillaThenHairline = rig.Renderer.Views.Count == 0 && !rig.Presenter.Drawing && rig.Fixture.Instance == null;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceOwnership.Resolve();
        rig.Fixture.SceneLoadStarted();
        rig.Fixture.Step(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        vanillaThenHairline = vanillaThenHairline && rig.Renderer.Views.Count == 0 && rig.Presenter.Drawing && rig.Fixture.Instance != null
            && rig.Fixture.Source.Rents == 1 && rig.Fixture.ChildrenClaimed && rig.Fixture.Untouched && rig.Fixture.StockGroupUnclaimed;
        rig.Dispose();

        rig = new FrameLoadingRig(HudTheme.Hairline);
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        bool hairline = rig.Renderer.Views.Count == 0 && rig.Presenter.Drawing && rig.Fixture.Instance != null
            && rig.Fixture.Source.Rents == 1 && rig.Fixture.ChildrenClaimed && rig.Fixture.Untouched && rig.Fixture.StockGroupUnclaimed;
        rig.Dispose();

        rig = new FrameLoadingRig();
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        bool owned = rig.Renderer.Views.Count == 1 && rig.Presenter.Drawing && rig.Fixture.ChildrenClaimed;
        rig.Dispose();

        bool hairlineThirdParty = ThirdPartyOwnsLoading(HudTheme.Hairline, r =>
            r.Renderer.Views.Count == 0 && r.Fixture.Instance == null && r.Fixture.Source.Rents == 0);
        bool frameThirdParty = ThirdPartyOwnsLoading(HudTheme.Immersive, r => r.Renderer.Views.Count == 0);

        rig = new FrameLoadingRig();
        bool loaded = false;
        rig.Own(() => loaded);
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        FrameLoadingView view = rig.Renderer.Last;
        bool midLoad = view != null && rig.Presenter.Drawing && rig.Fixture.ChildrenClaimed;
        string cues = view != null ? view.CueLog : null;
        loaded = true;
        HudSurfaceOwnership.Resolve();
        rig.Fixture.Step(rig.Presenter, 1f);
        midLoad = midLoad && view.Disposals == 1 && view.CueLog == cues && !rig.Presenter.Drawing && FrameHandedBack(rig);
        for (int i = 0; i < 5; i++)
            rig.Fixture.Step(rig.Presenter, 1f);
        midLoad &= rig.Renderer.Views.Count == 1 && FrameHandedBack(rig) && rig.Fixture.Untouched;
        rig.Dispose();

        rig = new FrameLoadingRig(HudTheme.Hairline);
        loaded = false;
        rig.Own(() => loaded);
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        GameObject cover = rig.Fixture.Instance;
        Animator coverCues = cover != null ? cover.GetComponent<Animator>() : null;
        bool hairlineMidLoad = cover != null && coverCues != null && rig.Presenter.Drawing && rig.Fixture.ChildrenClaimed;
        loaded = true;
        HudSurfaceOwnership.Resolve();
        rig.Fixture.Step(rig.Presenter, 1f);
        hairlineMidLoad = hairlineMidLoad && rig.Fixture.Instance == null && rig.Fixture.Source.Leases[0].Disposals == 1
            && Cues(coverCues) == "Show" && !rig.Presenter.Drawing && FrameHandedBack(rig);
        for (int i = 0; i < 5; i++)
            rig.Fixture.Step(rig.Presenter, 1f);
        hairlineMidLoad &= rig.Fixture.Source.Rents == 1 && rig.Fixture.Instance == null && FrameHandedBack(rig) && rig.Fixture.Untouched;
        rig.Dispose();

        check(vanilla,
            "LD2i: under the Vanilla theme a load must draw nothing, rent nothing and claim no stock child, as before the frame's loading text.");
        check(vanillaThenHairline,
            "LD2i: under the Vanilla theme a presenter armed and ticked with no text yet must stay armed: when the theme then switches to Hairline before the first text, the cover must show for that load, rented once.");
        check(hairline,
            "LD2i: under Hairline with no third-party owner the armed presenter must show Hairline's cover once, rented once, with the stock children held and the stock group and text untouched, as before the frame's loading text, and bind no frame view.");
        check(owned,
            "LD2i: under the Immersive theme with no third-party owner the load must show the frame's loading view with the stock children held.");
        check(hairlineThirdParty,
            "LD2i: under Hairline with a loaded third-party owner of the Loading surface a load must bind nothing, rent no cover, claim no stock child or group and write nothing of vanilla's.");
        check(frameThirdParty,
            "LD2i: under the Immersive theme with a loaded third-party owner of the Loading surface a load must bind nothing, claim no stock child or group and write nothing of vanilla's.");
        check(midLoad,
            "LD2i: under the Immersive theme a third-party owner appearing while the text shows must release the view in the next tick, with no Hide cue, every stock child handed back and nothing bound again.");
        check(hairlineMidLoad,
            "LD2i: under Hairline a third-party owner appearing while the text shows must release the cover in the next tick, with no Hide cue, its lease disposed, every stock child handed back and nothing rented again.");
    }

    // A load under the theme with a loaded third-party owner of Loading: the owner is read as holding the surface, the arm's
    // own check says nothing of the theme's is bound, and vanilla's screen and stock claims are as they were.
    private static bool ThirdPartyOwnsLoading(HudTheme theme, Func<FrameLoadingRig, bool> nothingBound)
    {
        var rig = new FrameLoadingRig(theme);
        rig.Own(() => true);
        bool yielded = !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Loading);
        rig.Fixture.Lever(rig.Presenter, 0f);
        rig.Fixture.LoadRuns(rig.Presenter);
        bool quiet = yielded && nothingBound(rig) && !rig.Presenter.Drawing && FrameHandedBack(rig) && rig.Fixture.Untouched
            && rig.Fixture.StockGroupUnclaimed;
        rig.Dispose();
        return quiet;
    }

    // (j) The gate the tick is given reaches the view as 1 or 0 on every tick it is drawn, from the Show tick on: 0 for a
    // term the text keeps and 1 for None and every Hide HUD term. The hide countdown gets it too, and its end is a last 0.
    private static void GateReachesTheFrameLoadingAsOneOrZeroEveryTickWhileDrawn(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        LoadingHud fixture = rig.Fixture;
        LoadingScreenPresenter presenter = rig.Presenter;
        presenter.Arm();
        fixture.Step(presenter, 0f);
        GameplayUiHideReason[] gates =
        {
            GameplayUiHideReason.None, GameplayUiHideReason.Pause, GameplayUiHideReason.ManualHide, GameplayUiHideReason.HideHud,
            GameplayUiHideReason.Terminal, GameplayUiHideReason.ShipTransit, GameplayUiHideReason.None
        };
        float[] expected = { 1f, 0f, 1f, 0f, 1f, 1f, 1f };
        fixture.Gate = gates[0];
        fixture.SceneLoadStarted();
        fixture.Step(presenter, 0f);
        FrameLoadingView view = rig.Renderer.Last;
        bool shown = view != null && view.Alphas.Count == 1 && view.LastAlpha == expected[0];

        bool everyTick = shown;
        for (int i = 1; i < gates.Length && view != null; i++)
        {
            int before = view.Alphas.Count;
            fixture.Gate = gates[i];
            fixture.Step(presenter, 1f);
            everyTick &= view.Alphas.Count == before + 1 && view.LastAlpha == expected[i];
        }

        bool countdown = everyTick;
        if (view != null)
        {
            fixture.LevelGenerated();
            fixture.Gate = GameplayUiHideReason.None;
            fixture.LoadEnded(presenter);
            int start = view.Alphas.Count;
            for (int i = 0; i < 40; i++)
                fixture.Step(presenter, 1f);
            int count = view.Alphas.Count;
            countdown &= !presenter.Drawing && view.CueLog == "Show|Hide" && count - start >= 20 && count - start <= 28 && view.LastAlpha == 0f;
            for (int i = start; i < count - 1; i++)
                countdown &= view.Alphas[i] == 1f;
            fixture.Step(presenter, 1f);
            countdown &= view.Alphas.Count == count;
        }
        rig.Dispose();

        check(shown && everyTick,
            "LD2j: the gate given to each tick must reach the frame's loading view in that tick as 1 or 0, from the Show tick on: None, Pause, ManualHide, HideHud, Terminal, ShipTransit, None must give 1, 0, 1, 0, 1, 1, 1, one alpha per tick.");
        check(countdown,
            "LD2j: through the 0.4 s hide countdown with the gate None the view must get 1 every tick, a last 0 when the countdown ends, and nothing after it.");
    }

    // (p) Only a term the text keeps hides it: every Hide HUD term (the landing/takeoff window, the Hide HUD key, a terminal)
    // and the insanity HUD dropout leave it at 1 with the four stock children claimed in the tick the gate arrives, and a
    // non-gameplay scene, vanilla's HideHUD, the pause menu, a competing modal and the round-end presentation hide it in
    // that tick.
    private static void OnlyTheKeptTermsHideTheFrameLoading(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        LoadingHud fixture = rig.Fixture;
        fixture.Lever(rig.Presenter, 0f);
        FrameLoadingView view = rig.Renderer.Last;
        bool showing = view != null && rig.Presenter.Drawing;

        // One tick with the gate: the alpha the view is given in that tick.
        float Feed(GameplayUiHideReason gate)
        {
            fixture.Gate = gate;
            fixture.Step(rig.Presenter, 1f);
            return view != null ? view.LastAlpha : float.NaN;
        }

        bool open = showing && Feed(GameplayUiHideReason.None) == 1f && fixture.ChildrenClaimed;
        bool hideHudTerms = true;
        foreach (GameplayUiHideReason term in new[]
        {
            GameplayUiHideReason.ShipTransit, GameplayUiHideReason.ManualHide, GameplayUiHideReason.Terminal,
            GameplayUiHideReason.InsanityDropout
        })
            hideHudTerms &= Feed(term) == 1f && fixture.ChildrenClaimed;

        bool keptHide = true;
        bool keptBack = true;
        foreach (GameplayUiHideReason term in new[]
        {
            GameplayUiHideReason.Pause, GameplayUiHideReason.HideHud, GameplayUiHideReason.CompetingModal,
            GameplayUiHideReason.RoundEnd, GameplayUiHideReason.Scene
        })
        {
            keptHide &= Feed(term) == 0f;
            keptBack &= Feed(GameplayUiHideReason.None) == 1f;
        }

        bool hidesExactly = true;
        int terms = 0;
        foreach (GameplayUiHideReason term in Enum.GetValues(typeof(GameplayUiHideReason)))
        {
            bool keeps = term == GameplayUiHideReason.None || term == GameplayUiHideReason.Terminal
                || term == GameplayUiHideReason.ManualHide || term == GameplayUiHideReason.ShipTransit
                || term == GameplayUiHideReason.InsanityDropout;
            hidesExactly &= LoadingScreenPresenter.Hides(term) == !keeps;
            terms++;
        }

        bool stockKept = fixture.Untouched && fixture.StockGroupUnclaimed;
        rig.Dispose();

        // ReadsGate: only an armed or bound presenter under the Immersive theme.
        rig = new FrameLoadingRig();
        LoadingScreenPresenter reads = rig.Presenter;
        bool readsGate = !reads.ReadsGate;
        reads.Arm();
        readsGate &= reads.ReadsGate;
        rig.Fixture.Lever(reads, 0f);
        readsGate &= reads.Drawing && reads.ReadsGate;
        rig.Fixture.LoadRuns(reads);
        rig.Fixture.LoadEndsAndFades(reads, 1f);
        readsGate &= !reads.Drawing && reads.Idle && !reads.ReadsGate;
        rig.Dispose();
        foreach (HudTheme theme in new[] { HudTheme.Hairline, HudTheme.Vanilla })
        {
            rig = new FrameLoadingRig(theme);
            reads = rig.Presenter;
            reads.Arm();
            readsGate &= !reads.Idle && !reads.ReadsGate;
            rig.Fixture.Lever(reads, 0f);
            rig.Fixture.LoadRuns(reads);
            readsGate &= !reads.Idle && !reads.ReadsGate;
            rig.Dispose();
        }

        check(open && hideHudTerms,
            "LD2p: every Hide HUD term (ShipTransit, ManualHide, Terminal) and InsanityDropout must leave the frame's loading text at 1 with all four stock children claimed in the tick its gate arrives.");
        check(keptHide && keptBack,
            "LD2p: a non-gameplay scene, vanilla's HideHUD, the pause menu, a competing modal and the round-end presentation must each hide the frame's loading text (alpha 0) in the tick their gate arrives, and None must show it again (alpha 1); InsanityDropout is not among them.");
        check(hidesExactly && terms == 10,
            "LD2p: LoadingScreenPresenter.Hides must be false for exactly None, Terminal, ManualHide, InsanityDropout and ShipTransit over every GameplayUiHideReason value.");
        check(readsGate,
            "LD2p: LoadingScreenPresenter.ReadsGate must be false on a fresh idle presenter under Immersive, true once armed under Immersive (before any text) and while the frame view shows, false again once the load has ended and the cover is unbound (idle), and false for a presenter armed under Hairline and under Vanilla.");
        check(stockKept,
            "LD2p: the gate terms must never write vanilla's loading text, its enabled state, the LoadingScreen animator or the stock root group.");
    }

    // The Hide HUD key pressed on a live HUD, round and player.
    private static HudManualHideInput HideKeyInput() => new HudManualHideInput
    {
        Key = UnityEngine.InputSystem.Key.F10,
        KeyPressed = true,
        HudPresent = true,
        RoundPresent = true,
        PlayerPresent = true
    };

    // Runs body with [Hide HUD] At Stations published on, then puts the signal back as it was.
    private static void WithAtStationsOn(Action body)
    {
        bool published = Y4NGZCore.Modules.Hud.StationHudHideSignal.IsPublished;
        bool before = Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations;
        Y4NGZCore.Modules.Hud.StationHudHideSignal.Set(true);
        try
        {
            body();
        }
        finally
        {
            if (published)
                Y4NGZCore.Modules.Hud.StationHudHideSignal.Set(before);
            else
                Y4NGZCore.Modules.Hud.StationHudHideSignal.Reset();
        }
    }

    // After every Step: once the frame's view exists it is at alpha 1 with all four stock children claimed; the first
    // message otherwise stays in the fixture's Failure.
    private static Func<float, float, string> ShownAtOne(FrameLoadingRig rig) => (sinceEnd, alpha) =>
    {
        FrameLoadingView view = rig.Renderer.Last;
        if (view == null || (view.LastAlpha == 1f && rig.Fixture.ChildrenClaimed))
            return null;
        return FormattableString.Invariant($"alpha {view.LastAlpha}, children claimed {rig.Fixture.ChildrenClaimed}");
    };

    // (q) Lawson's config: the Immersive theme, [Hide HUD] At Stations on, During Landing, Takeoff And Report on and the Hide HUD key's
    // hold on. The real key rules, the real landing window and the gate the loading text reads when no kept term holds
    // (HudManualHide.GateReason) give the text at 1 with the stock children claimed, through the key turned off and through
    // the end of the window.
    private static void ImmersiveWithEveryHideHudSettingOnShowsTheLoadingText(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        LoadingHud fixture = rig.Fixture;
        LoadingScreenPresenter presenter = rig.Presenter;
        var window = new HudShipTransitWindow();
        bool keyHeld = false;
        bool shown = false;
        bool keyOff = false;
        bool windowEnded = false;
        bool stayed = false;
        WithAtStationsOn(() =>
        {
            try
            {
                HudManualHideInput input = HideKeyInput();
                bool keyOn = HudManualHide.Step(false, input) == HudManualHideStep.TurnOn;
                window.BeginLanding(fixture.Hud, true, TransitionSeconds);
                GameplayUiHideReason gate = HudManualHide.GateReason(keyOn, window.HidesGameplayLayers);
                keyHeld = keyOn && window.HidesGameplayLayers && gate == GameplayUiHideReason.ManualHide;
                fixture.Gate = gate;
                fixture.Probe = ShownAtOne(rig);
                fixture.Lever(presenter, 0f);
                fixture.LoadRuns(presenter);
                FrameLoadingView view = rig.Renderer.Last;
                shown = view != null && presenter.Drawing && fixture.ChildrenClaimed && fixture.Failure == null;

                keyOff = HudManualHide.Step(true, input) == HudManualHideStep.TurnOff;
                gate = HudManualHide.GateReason(false, window.HidesGameplayLayers);
                keyOff &= gate == GameplayUiHideReason.ShipTransit;
                fixture.Gate = gate;
                for (int i = 0; i < 5; i++)
                    fixture.Step(presenter, 1f);

                windowEnded = window.LandingStep(true, false, TransitionSeconds) && !window.HidesGameplayLayers;
                gate = HudManualHide.GateReason(false, window.HidesGameplayLayers);
                windowEnded &= gate == GameplayUiHideReason.None;
                fixture.Gate = gate;
                for (int i = 0; i < 5; i++)
                    fixture.Step(presenter, 1f);
                stayed = view != null && presenter.Drawing && view.Alphas.Count > 10 && fixture.Failure == null && fixture.Untouched;
            }
            finally
            {
                window.Reset();
                rig.Dispose();
            }
        });

        check(keyHeld && shown,
            "LD2q: under the Immersive theme with [Hide HUD] At Stations on, During Landing, Takeoff And Report on and the Hide HUD key's hold on (gate ManualHide), the loading text must show at alpha 1 in every tick of the lever and the load (the per-tick probe), with all four stock children claimed.");
        check(keyOff && windowEnded && stayed,
            "LD2q: with the Hide HUD key's hold turned off (gate ShipTransit) and then the landing window ended (gate None), the loading text must stay at alpha 1 with all four stock children claimed in every tick, vanilla's loading screen unwritten.");
    }

    // One armed Immersive load, vanilla's text on, every tick given gate: true when the frame's view shows and is at 1 with
    // all four stock children claimed in every tick from its Show tick.
    private static bool ShowsAtOneThroughALoad(FrameLoadingRig rig, GameplayUiHideReason gate)
    {
        LoadingHud fixture = rig.Fixture;
        fixture.Gate = gate;
        fixture.Probe = ShownAtOne(rig);
        fixture.Lever(rig.Presenter, 0f);
        fixture.LoadRuns(rig.Presenter);
        return rig.Renderer.Last != null && rig.Presenter.Drawing && fixture.Failure == null && fixture.Untouched;
    }

    // (r) Each Hide HUD setting's own term, held for real, leaves the loading text showing: the Hide HUD key's hold, a
    // station (the terminal with At Stations on) and the landing/takeoff window.
    private static void EachHideHudSettingAloneKeepsTheLoadingTextShowing(Action<bool, string> check)
    {
        var rig = new FrameLoadingRig();
        bool latched = HudManualHide.Step(false, HideKeyInput()) == HudManualHideStep.TurnOn;
        GameplayUiHideReason keyGate = HudManualHide.GateReason(latched, false);
        bool key = latched && keyGate == GameplayUiHideReason.ManualHide && ShowsAtOneThroughALoad(rig, keyGate);
        rig.Dispose();

        bool station = false;
        WithAtStationsOn(() =>
        {
            var stationRig = new FrameLoadingRig();
            var terminal = new HudTerminalHold();
            try
            {
                terminal.Observe(stationRig.Fixture.Hud, true, Y4NGZCore.Modules.Hud.StationHudHideSignal.HideAtStations, TransitionSeconds);
                GameplayUiHideReason gate = terminal.Held ? GameplayUiHideReason.Terminal : GameplayUiHideReason.None;
                station = terminal.Held && gate == GameplayUiHideReason.Terminal && ShowsAtOneThroughALoad(stationRig, gate);
            }
            finally
            {
                terminal.Reset();
                stationRig.Dispose();
            }
        });

        bool transit;
        var windowRig = new FrameLoadingRig();
        var window = new HudShipTransitWindow();
        try
        {
            window.BeginLanding(windowRig.Fixture.Hud, true, TransitionSeconds);
            GameplayUiHideReason gate = HudManualHide.GateReason(false, window.HidesGameplayLayers);
            transit = window.HidesGameplayLayers && gate == GameplayUiHideReason.ShipTransit && ShowsAtOneThroughALoad(windowRig, gate);
        }
        finally
        {
            window.Reset();
            windowRig.Dispose();
        }

        check(key,
            "LD2r: with the Hide HUD key's hold latched (gate ManualHide) an armed Immersive load must show the loading text at alpha 1 with all four stock children claimed in every tick.");
        check(station,
            "LD2r: with the player in the terminal and At Stations on (the real HudTerminalHold held, gate Terminal) an armed Immersive load must show the loading text at alpha 1 with all four stock children claimed in every tick.");
        check(transit,
            "LD2r: with the landing window running (the real HudShipTransitWindow, gate ShipTransit) an armed Immersive load must show the loading text at alpha 1 with all four stock children claimed in every tick.");
    }

    // (s) The log lines of one frame view, in order: one per state change, none for a repeat, none under Hairline or Vanilla.
    private static void TheLoadingTextLogsEachStateChangeOnce(Action<bool, string> check)
    {
        const string shown = "Immersive loading text shown.";
        const string handedBack = "Immersive loading text handed back to vanilla (";
        var lines = new List<string>();
        var expected = new List<string>();

        // Appends added to the lines the rig must have logged so far and compares the two.
        bool Matches(params string[] added)
        {
            expected.AddRange(added);
            return string.Join("\n", lines) == string.Join("\n", expected);
        }

        var rig = new FrameLoadingRig(HudTheme.Immersive, lines.Add);
        LoadingHud fixture = rig.Fixture;
        LoadingScreenPresenter presenter = rig.Presenter;
        fixture.Gate = GameplayUiHideReason.None;
        fixture.Lever(presenter, 0f);
        bool lever = Matches(shown);
        for (int i = 0; i < 30; i++)
            fixture.Step(presenter, 1f);
        bool repeats = Matches();

        fixture.Gate = GameplayUiHideReason.Pause;
        fixture.Step(presenter, 1f);
        bool pause = Matches("Immersive loading text hidden (Pause).");
        for (int i = 0; i < 10; i++)
            fixture.Step(presenter, 1f);
        bool pauseRepeats = Matches();

        fixture.Gate = GameplayUiHideReason.HideHud;
        fixture.Step(presenter, 1f);
        bool hideHud = Matches("Immersive loading text hidden (HideHud).");
        fixture.Gate = GameplayUiHideReason.ManualHide;
        fixture.Step(presenter, 1f);
        bool reshown = Matches(shown);

        rig.FrameOff();
        fixture.Step(presenter, 1f);
        bool frameOff = Matches(handedBack + "frame not drawing).");
        for (int i = 0; i < 10; i++)
            fixture.Step(presenter, 1f);
        bool frameOffRepeats = Matches();

        rig.FrameOn();
        fixture.Step(presenter, 1f);
        bool frameOn = Matches(shown);
        fixture.LoadEndsAndFades(presenter, 1f);
        bool loadOver = Matches(handedBack + "load over).");
        rig.Dispose();

        lines.Clear();
        expected.Clear();
        rig = new FrameLoadingRig(HudTheme.Immersive, lines.Add);
        fixture = rig.Fixture;
        presenter = rig.Presenter;
        rig.FrameOff();
        fixture.Lever(presenter, 0f);
        fixture.LoadRuns(presenter);
        bool frameOffFromTheStart = Matches(handedBack + "frame not drawing).");
        rig.Dispose();

        lines.Clear();
        expected.Clear();
        rig = new FrameLoadingRig(HudTheme.Immersive, lines.Add);
        fixture = rig.Fixture;
        presenter = rig.Presenter;
        fixture.Lever(presenter, 0f);
        presenter.Release();
        bool released = Matches(shown, handedBack + "reset).");
        fixture.Lever(presenter, 0f);
        bool secondLoad = Matches(shown);
        rig.Dispose();

        bool otherThemesQuiet = true;
        foreach (HudTheme theme in new[] { HudTheme.Hairline, HudTheme.Vanilla })
        {
            lines.Clear();
            expected.Clear();
            rig = new FrameLoadingRig(theme, lines.Add);
            rig.Fixture.Lever(rig.Presenter, 0f);
            rig.Fixture.LoadRuns(rig.Presenter);
            rig.Fixture.LoadEndsAndFades(rig.Presenter, 1f);
            otherThemesQuiet &= Matches();
            rig.Dispose();
        }

        check(lever && repeats,
            "LD2s: the lever must log exactly Immersive loading text shown., and 30 more ticks must log nothing.");
        check(pause && pauseRepeats && hideHud && reshown,
            "LD2s: the gate Pause must log hidden (Pause) once, ten more ticks nothing, then HideHud must log hidden (HideHud) and ManualHide must log shown.");
        check(frameOff && frameOffRepeats && frameOn && loadOver,
            "LD2s: the frame stopping must log handed back to vanilla (frame not drawing) once, ten ticks nothing, the frame returning must log shown, and the end of the load must log handed back to vanilla (load over).");
        check(frameOffFromTheStart,
            "LD2s: a load with the frame off from the start must log exactly one line, handed back to vanilla (frame not drawing).");
        check(released && secondLoad,
            "LD2s: a Release while the text shows must log handed back to vanilla (reset), and a second load after Arm must log shown again.");
        check(otherThemesQuiet,
            "LD2s: a whole load under Hairline and under Vanilla must log nothing.");
    }

    // Everything but the stock children's group at the end of a hand-back: no child carries a group, the root group is
    // claimed by none and no group is left suppressed.
    private static bool FrameHandedBack(FrameLoadingRig rig) =>
        rig.Fixture.ChildrenHandedBack && rig.Fixture.StockGroupUnclaimed
        && HudSuppressionRegistry.SuppressedGroupCount == rig.GroupsBefore;

    // The stock loading screen of LoadingHud, a real presenter, and an Immersive package whose Loading renderer is a
    // stand-in: the gate the frame's availability opens and closes with RefreshRenderers.
    private sealed class FrameLoadingRig
    {
        internal readonly LoadingHud Fixture;
        internal readonly LoadingScreenPresenter Presenter;
        internal readonly FrameLoadingStandIn Renderer = new FrameLoadingStandIn();
        internal readonly int GroupsBefore;
        private readonly StubThemePackage _frame = new StubThemePackage(HudTheme.Immersive, "Immersive");

        internal FrameLoadingRig(HudTheme theme = HudTheme.Immersive, Action<string> log = null)
        {
            Presenter = new LoadingScreenPresenter(log);
            HudThemeContractRows.Reset();
            GroupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
            Fixture = new LoadingHud(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Loading));
            _frame.WithRenderer(HudSurface.Loading, Renderer);
            HudThemePackages.Register(_frame);
            UiThemeState.PublishHudTheme(theme);
            HudSurfaceOwnership.Resolve();
        }

        // A known third-party owner of the Loading surface, loaded while the delegate says so.
        internal void Own(Func<bool> loaded)
        {
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Loading, "TestHud", loaded);
            HudSurfaceOwnership.Resolve();
        }

        // The frame stops drawing the surface, or draws it again.
        internal void FrameOff() => Swap(null);

        internal void FrameOn() => Swap(Renderer);

        // Ends what a row left drawn (the frame's view or Hairline's cover), so no stock claim outlives the row.
        internal void Dispose()
        {
            Presenter.Release();
            HudThemeContractRows.Reset();
        }

        private void Swap(HudSurfaceRenderer renderer)
        {
            _frame.WithRenderer(HudSurface.Loading, renderer);
            HudThemePackages.RefreshRenderers();
            HudSurfaceOwnership.Resolve();
        }
    }

    // The frame's loading text: every view it attached, the newest last.
    private sealed class FrameLoadingStandIn : VisorFrameRenderer
    {
        internal readonly List<FrameLoadingView> Views = new List<FrameLoadingView>();

        internal FrameLoadingView Last => Views.Count > 0 ? Views[Views.Count - 1] : null;

        internal override bool HasLiveAttachment => Last != null && Last.Disposals == 0;

        public override HudSurfaceAttachment Attach(Transform root)
        {
            var view = new FrameLoadingView(root);
            Views.Add(view);
            return view;
        }
    }

    // A frame loading view as the presenter meets it: it claims the stock children through the real VisorStockLeaves and
    // records the cues, the distinct statuses in order and every layer alpha it is handed.
    private sealed class FrameLoadingView : HudSurfaceAttachment, IHudLoadingView, IVisorLoadingView
    {
        private readonly VisorStockLeaves _stock;
        internal readonly List<string> Cues = new List<string>();
        internal readonly List<string> Statuses = new List<string>();
        internal readonly List<float> Alphas = new List<float>();
        internal int Disposals;

        internal FrameLoadingView(Transform root)
        {
            _stock = new VisorStockLeaves(root, HudLoadingPrefabRenderer.StockChildren);
        }

        internal string CueLog => string.Join("|", Cues);

        internal float LastAlpha => Alphas.Count > 0 ? Alphas[Alphas.Count - 1] : float.NaN;

        public void SetStatus(string text)
        {
            if (Statuses.Count == 0 || Statuses[Statuses.Count - 1] != text)
                Statuses.Add(text);
        }

        public void SetHint(string text)
        {
        }

        public void SetMoon(string text)
        {
        }

        public void SetWeather(string text)
        {
        }

        public void SetContract(string text)
        {
        }

        public override float Play(HudMotionCue cue)
        {
            Cues.Add(cue.ToString());
            return 0f;
        }

        public void SetLayerAlpha(float alpha) => Alphas.Add(alpha);

        public override void Dispose()
        {
            if (Disposals++ == 0)
                _stock.Dispose();
        }
    }

    // #1882: what LD2a and LD2c read from each frame. A stock child unclaimed while vanilla's LoadingText group reads above
    // 0 is the flash; after the end of generation it records the first frame at alpha 0, the first that ended with
    // everything handed back, whether the shown instance stayed until then and whether Drawing followed the Hide clip alone.
    private sealed class HoldWatch
    {
        private readonly string _row;
        private readonly LoadingHud _fixture;
        private readonly LoadingScreenPresenter _presenter;
        private readonly int _groupsBefore;
        private GameObject _instance;

        internal HoldWatch(string row, LoadingHud fixture, LoadingScreenPresenter presenter, int groupsBefore)
        {
            _row = row;
            _fixture = fixture;
            _presenter = presenter;
            _groupsBefore = groupsBefore;
        }

        internal float IdleAt { get; private set; } = -1f;

        internal float HandBackAt { get; private set; } = -1f;

        internal bool InstanceKept { get; private set; } = true;

        internal bool DrawingFollowsClip { get; private set; } = true;

        internal string See(float sinceEnd, float alpha)
        {
            if (sinceEnd < 0f)
            {
                _instance = _fixture.Instance;
                return alpha > 0f && !_fixture.ChildrenClaimed
                    ? FormattableString.Invariant($"{_row}: a stock child was unclaimed during the load while vanilla's LoadingText group was at alpha {alpha:0.00}.")
                    : null;
            }

            if (IdleAt < 0f && alpha <= 0f)
                IdleAt = sinceEnd;
            if (HandBackAt < 0f)
            {
                if (HandedBack(_fixture, _groupsBefore))
                    HandBackAt = sinceEnd;
                else if (_instance == null || !ReferenceEquals(_fixture.Instance, _instance))
                    InstanceKept = false;
            }
            float hide = LoadingScreenPresenter.HideSeconds;
            if ((sinceEnd < hide - Frame / 2f && !_presenter.Drawing) || (sinceEnd > hide + Frame / 2f && _presenter.Drawing))
                DrawingFollowsClip = false;

            return alpha > 0f && !_fixture.ChildrenClaimed
                ? FormattableString.Invariant($"{_row}: stock children handed back at {sinceEnd:0.00} s while vanilla's LoadingText group was at alpha {alpha:0.00}; the claim must hold until its FadeOut (0.6 s) reaches 0, past the 0.4 s Hide clip.")
                : null;
        }
    }

    // #1523: Contracted's MoonAssignments provider as the cover meets it (ContractedModuleProviders): every moon answers
    // true, a contract's catalog name, Salvage for a moon without one and the literal None for the Company, whose Title
    // is still the Salvage catalog's. Counts the cover's lookups.
    private sealed class AssignmentDirectory : IMoonAssignmentDirectory
    {
        internal int Lookups;

        public void RefreshAssignments(string reason) { }
        public bool LockByLevelIndex(int levelIndex, string reason) => false;
        public bool LockByLevelId(int levelId, string reason) => false;

        public bool TryGetByLevelIndex(int levelIndex, out MoonAssignmentPresentation presentation)
        {
            presentation = default;
            return false;
        }

        public bool TryGetByLevelId(int levelId, out MoonAssignmentPresentation presentation)
        {
            Lookups++;
            switch (levelId)
            {
                case 1:
                    presentation = new MoonAssignmentPresentation("Containment Breach", "Containment", "CONTAINMENT BREACH", null, null, null);
                    return true;
                case 2:
                    presentation = new MoonAssignmentPresentation("Salvage", "Salvage", "SALVAGE", null, null, null);
                    return true;
                case 3:
                    presentation = new MoonAssignmentPresentation("None", "None", "SALVAGE", null, null, null);
                    return true;
                default:
                    presentation = default;
                    return false;
            }
        }
    }
}
