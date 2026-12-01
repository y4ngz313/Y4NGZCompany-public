using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;
using Fixture = HudRoundEndRows.Fixture;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;

// The end-of-round report's wipe stamps, NO SURVIVORS and ALL SCRAP LOST: Core's rule over vanilla's all-dead picture and
// a theme card's AllDead lanes, driven through what Core's hooks call (the last FillEndGameStats postfix, the round
// boundary, a theme, package or report-ownership change). The picture is built as vanilla builds it (Text/AllDead under
// its own CanvasGroup, Simple, Radial360 from 0 at 1) and every row starts at the round boundary. Every message starts
// with its row id (ST1:).
internal static class HudRoundEndStampRows
{
    private const string ContractedGuid = "com.y4ngz.company";
    // Vanilla's sprite: NO SURVIVORS fills the top 0.61 of its height and ALL SCRAP LOST runs from 0.75 to the bottom.
    private const float SurvivorsBottom = 0.61f;
    private const float ScrapTop = 0.75f;
    // The picture cut to NO SURVIVORS alone, and to ALL SCRAP LOST alone.
    private const float CutFill = 0.68f;
    private const float ScrapFill = 0.32f;
    // Stock slots for a crew past the card's four rows (MoreCompany).
    private const int StockSlots = 8;
    // Hairline's stock names Text's children one by one.
    private static readonly string[] ReportChildren = { "Text" };
    // A crew the card draws whole, and one past its four rows that hands the report back to stock.
    private static readonly string[] Three = { "Ava", "Bo", "Cy" };
    private static readonly string[] Five = { "Ava", "Bo", "Cy", "Di", "Ed" };

    // The HUD theme drawing: Y4NGZUI absent (no package registered), or Y4NGZUI's Vanilla, Hairline or Immersive.
    private enum Look
    {
        Absent,
        Vanilla,
        Hairline,
        Immersive
    }

    // Vanilla's picture: as authored, cut to NO SURVIVORS (its top), cut to ALL SCRAP LOST (its bottom), or cut to nothing.
    private enum Mode
    {
        Stock,
        Cut,
        Bottom,
        Hidden
    }

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            EveryThemeAndOwnerDrawsTheRulesStamps(check);
            CutKeepsTheSpriteAndItsAspect(check);
            ClipsAndRepeatedFillsKeepTheStampAndItsStock(check);
            SkippedContractedReportsKeepTheCut(check);
            ImmersiveStockReportHidesThePicture(check);
            RoundBoundaryGivesTheStockBack(check);
            ThemeSwitchMidReportTakesTheNewRule(check);
            PackageUnregisterAndRegisterTakeTheRule(check);
            NonWipeFillGivesTheStockBack(check);
            ReplacedOrDestroyedPictureIsLetGoUnwritten(check);
            CardNeverClaimsVanillasAllDeadGroup(check);
            SecondFillAfterASwitchKeepsTheNewRule(check);
            HandedBackReportPutsTheScrapStampOnThePicture(check);
            ReportOwnershipChangeTakesTheRule(check);
            DisconnectKeepsTheCutUntilTheSceneGoes(check);
        }
        finally
        {
            HudRoundEndStamps.EndRound();
            HudRoundEndStamps.ScrapLostOwned = false;
            HudSurfaceOwnership.ModeProvider = null;
            ImmersiveThemePackage.OnRoundOver();
        }
    }

    // ST1: on a wipe, every theme with Contracted present (its flag set and its report ownership registered) or absent.
    private static void EveryThemeAndOwnerDrawsTheRulesStamps(Action<bool, string> check)
    {
        Matrix(check, Look.Absent, false, Mode.Stock, true, true);
        Matrix(check, Look.Absent, true, Mode.Cut, true, false);
        Matrix(check, Look.Vanilla, false, Mode.Stock, true, true);
        Matrix(check, Look.Vanilla, true, Mode.Cut, true, false);
        Matrix(check, Look.Hairline, false, Mode.Hidden, false, true);
        Matrix(check, Look.Hairline, true, Mode.Hidden, false, false);
        Matrix(check, Look.Immersive, false, Mode.Hidden, false, false);
        Matrix(check, Look.Immersive, true, Mode.Hidden, false, false);
    }

    private static void Matrix(Action<bool, string> check, Look look, bool contracted, Mode mode, bool survivors, bool scrap)
    {
        Fixture f = Begin(look, contracted);
        bool modelled = Modelled(look, contracted);
        Wipe(f);
        string row = "ST1 (" + Name(look) + ", Contracted " + (contracted ? "present" : "absent") + ")";
        check(modelled && Is(f.Overlay, mode) && f.Overlay.enabled && (mode != Mode.Stock || f.Overlay.FillWrites == 0),
            $"{row}: vanilla's all-dead picture must stay enabled as vanilla set it and be {Describe(mode)}"
            + (mode == Mode.Stock ? ", never written." : "."));
        check(PictureDrawsSurvivors(f) == survivors && !CardDraws(f, RoundEndPath.Survivors),
            $"{row}: NO SURVIVORS must {(survivors ? "draw on vanilla's picture" : "not draw")}, and never on a card.");
        bool byCard = look == Look.Hairline;
        check(PictureDrawsScrap(f) == (scrap && !byCard) && CardDraws(f, RoundEndPath.Scrap) == (scrap && byCard),
            $"{row}: ALL SCRAP LOST must {(!scrap ? "not draw" : byCard ? "draw as the card's Scrap lane alone" : "draw on vanilla's picture")}.");
        if (byCard)
            check(Get<CanvasGroup>(f.Card, RoundEndPath.AllDead).alpha == (scrap ? 1f : 0f),
                $"{row}: the card's AllDead group must be at {(scrap ? 1 : 0)}.");
        f.Unbind();
    }

    // ST2: the cut writes the four fill fields only: the sprite, its kept aspect, the enabled state and the clip's group
    // stay as they were.
    private static void CutKeepsTheSpriteAndItsAspect(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Vanilla, true);
        Wipe(f);
        check(Is(f.Overlay, Mode.Cut) && ReferenceEquals(f.Overlay.sprite, f.AllDeadSprite) && f.Overlay.preserveAspect
            && f.Overlay.enabled && f.AllDeadGroup.alpha == 1f && f.AllDeadGroup.AlphaWrites == 2,
            "ST2: the picture cut to NO SURVIVORS must be Filled, Vertical from the top at 0.68, with its sprite, kept aspect, enabled state and CanvasGroup untouched.");
        f.Unbind();
    }

    // ST3: the report clip raises vanilla's AllDead group (its alpha only) and the report fills again; a later report runs
    // the challenge clip, which moves the same group (the stub HUDManager has no challenge-file flag). The stamp holds
    // through both, and the boundary still writes the stock recorded from the untouched picture.
    private static void ClipsAndRepeatedFillsKeepTheStampAndItsStock(Action<bool, string> check)
    {
        Repeat(check, Look.Vanilla, true, Mode.Cut);
        Repeat(check, Look.Hairline, false, Mode.Hidden);
    }

    private static void Repeat(Action<bool, string> check, Look look, bool contracted, Mode mode)
    {
        Fixture f = Begin(look, contracted);
        Wipe(f);
        Fill(f, true);
        bool report = Is(f.Overlay, mode) && f.AllDeadGroup.alpha == 1f;
        f.AllDeadGroup.alpha = 0f;
        Fill(f, true);
        f.AllDeadGroup.alpha = 1f;
        bool challenge = Is(f.Overlay, mode);
        HudRoundEndStamps.EndRound();
        check(report && challenge && Is(f.Overlay, Mode.Stock),
            $"ST3 ({Name(look)}): through the report clip, a repeated fill and the challenge clip the picture must stay {Describe(mode)}, and the boundary must write back the stock read before the first cut.");
        f.Unbind();
    }

    // ST4: Contracted loaded with its report skipped (no pending outcome, no visible modifiers, a client without the host's
    // report): the fill hook runs with the flag set and no Contracted report state.
    private static void SkippedContractedReportsKeepTheCut(Action<bool, string> check)
    {
        foreach (string cause in new[] { "no pending outcome", "no visible modifiers", "a client without the host's report" })
        {
            Fixture f = Begin(Look.Vanilla, true);
            Wipe(f);
            check(Is(f.Overlay, Mode.Cut) && PictureDrawsSurvivors(f) && !PictureDrawsScrap(f),
                $"ST4 ({cause}): with Contracted's report skipped, vanilla's picture must stay cut to NO SURVIVORS.");
            f.Unbind();
        }
    }

    // ST5: under Immersive a report filled while the local player is dead stays Vanilla's (the real package's hold), and
    // vanilla's picture on that page is still cut to nothing, Contracted present or absent.
    private static void ImmersiveStockReportHidesThePicture(Action<bool, string> check)
    {
        foreach (bool contracted in new[] { false, true })
        {
            HudRoundEndStamps.EndRound();
            var f = new Fixture(childGroupsOf: ReportChildren);
            var immersive = new ImmersiveThemePackage(
                new CatalogThemePrefabAssets(HudThemeFallbackRows.LoadHairline(new List<string>(), null)),
                new ImmersiveSurfaceRegistry(() => false, Array.Empty<VisorFrameRenderer>()));
            HudThemePackages.Register(immersive);
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            SetContracted(contracted);
            HudRoundEndStamps.Subscribe();
            f.ReportSlot.Bind(f.Endgame);
            try
            {
                f.FillReport(allDead: true);
                ImmersiveThemePackage.OnReportStart(immersiveSaved: true, frameDraws: false);
                HudRoundEndStamps.OnReportFilled(f.Hud);
                f.Source.ReadReport(f.Hud);
                f.ReportPage.alpha = 1f;
                f.AllDeadGroup.alpha = 1f;
                check(ReferenceEquals(HudThemePackages.Active, immersive) && ImmersiveThemePackage.HoldsRoundEndStock
                    && !f.ReportSlot.IsThemed && Is(f.Overlay, Mode.Hidden) && !PictureDrawsSurvivors(f) && !PictureDrawsScrap(f),
                    $"ST5 (Contracted {(contracted ? "present" : "absent")}): with Immersive's report on Vanilla's page, vanilla's picture must be cut to nothing.");
            }
            finally
            {
                ImmersiveThemePackage.OnRoundOver();
                f.Unbind();
            }
        }
    }

    // ST6: the round boundary (the ship leaving or reset) writes a cut picture's stock back and holds nothing.
    private static void RoundBoundaryGivesTheStockBack(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Vanilla, true);
        Wipe(f);
        bool cut = Is(f.Overlay, Mode.Cut);
        HudRoundEndStamps.EndRound();
        check(cut && Is(f.Overlay, Mode.Stock),
            "ST6a: the round boundary must write the cut picture's stock back: Simple, Radial360 from 0 at 1.");
        int writes = f.Overlay.FillWrites;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(f.Overlay.FillWrites == writes && Is(f.Overlay, Mode.Stock),
            "ST6b: after the round boundary nothing is held, so a theme change must leave the picture alone.");
        f.Unbind();
    }

    // ST7: a theme switch during a wipe report gives the picture the new theme's rule.
    private static void ThemeSwitchMidReportTakesTheNewRule(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Hairline, true);
        Wipe(f);
        bool hidden = Is(f.Overlay, Mode.Hidden);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(hidden && Is(f.Overlay, Mode.Cut),
            "ST7a: Hairline to Vanilla mid-report with Contracted present must cut the hidden picture to NO SURVIVORS.");
        HudRoundEndStamps.EndRound();
        check(Is(f.Overlay, Mode.Stock),
            "ST7b: the boundary after a mid-report switch must write back the stock read before the first cut.");
        f.Unbind();

        f = Begin(Look.Immersive, false);
        Wipe(f);
        hidden = Is(f.Overlay, Mode.Hidden);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(hidden && Is(f.Overlay, Mode.Stock) && PictureDrawsSurvivors(f) && PictureDrawsScrap(f),
            "ST7c: Immersive to Vanilla mid-report with Contracted absent must write the picture's stock back at once, both stamps drawn.");
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        check(Is(f.Overlay, Mode.Hidden),
            "ST7d: back to Immersive in the same report must cut the picture to nothing again.");
        f.Unbind();

        f = Begin(Look.Vanilla, false);
        Wipe(f);
        bool untouched = Is(f.Overlay, Mode.Stock) && f.Overlay.FillWrites == 0;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(untouched && Is(f.Overlay, Mode.Hidden),
            "ST7e: Vanilla to Hairline mid-report with Contracted absent must cut the untouched picture to nothing.");
        HudRoundEndStamps.EndRound();
        check(Is(f.Overlay, Mode.Stock),
            "ST7f: the boundary must write back the stock read from the untouched picture at the switch.");
        f.Unbind();
    }

    // ST8: the active package unregistered mid-report leaves Vanilla's rule (the active package's theme, not the saved
    // one), and registered again its own.
    private static void PackageUnregisterAndRegisterTakeTheRule(Action<bool, string> check)
    {
        foreach (bool contracted in new[] { false, true })
        {
            Fixture f = Begin(Look.Hairline, contracted);
            Wipe(f);
            bool hidden = Is(f.Overlay, Mode.Hidden);
            HudThemePackages.Unregister(f.Package);
            Mode vanilla = contracted ? Mode.Cut : Mode.Stock;
            check(hidden && HudThemePackages.Active == null && UiThemeState.RequestedHudTheme == HudTheme.Hairline
                && Is(f.Overlay, vanilla),
                $"ST8a (Contracted {(contracted ? "present" : "absent")}): Hairline's package unregistered mid-report must leave the picture {Describe(vanilla)}, though Hairline stays the saved theme.");
            HudThemePackages.Register(f.Package);
            check(ReferenceEquals(HudThemePackages.Active, f.Package) && Is(f.Overlay, Mode.Hidden),
                $"ST8b (Contracted {(contracted ? "present" : "absent")}): Hairline's package registered again must cut the picture to nothing.");
            f.Unbind();
        }
    }

    // ST9: a fill that is not a wipe (vanilla disables the picture) leaves an untouched picture alone and writes a cut
    // one's stock back, holding nothing.
    private static void NonWipeFillGivesTheStockBack(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Vanilla, true);
        Fill(f, false);
        check(Is(f.Overlay, Mode.Stock) && f.Overlay.FillWrites == 0 && !f.Overlay.enabled,
            "ST9a: a fill that is not a wipe must never write vanilla's picture.");
        Wipe(f);
        bool cut = Is(f.Overlay, Mode.Cut);
        Fill(f, false);
        check(cut && Is(f.Overlay, Mode.Stock) && !f.Overlay.enabled,
            "ST9b: a fill that is not a wipe after a wipe must write the picture's stock back, leaving it disabled as vanilla set it.");
        int writes = f.Overlay.FillWrites;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(f.Overlay.FillWrites == writes && Is(f.Overlay, Mode.Stock),
            "ST9c: after a fill that is not a wipe nothing is held, so a theme change must leave the picture alone.");
        f.Unbind();
    }

    // ST10: a held picture that is destroyed, replaced by a new HUD's (and still alive), left without a HUD, or followed by
    // a fill without a picture is let go without a write; a new HUD's picture records and gets back its own stock. Each
    // picture gets a stock of its own, unlike vanilla's authored one, so a write-back proves whose stock it is.
    private static void ReplacedOrDestroyedPictureIsLetGoUnwritten(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Vanilla, true);
        Wipe(f);
        Image destroyed = f.Overlay;
        int writes = destroyed.FillWrites;
        f.Unbind();
        UnityEngine.Object.DestroyImmediate(destroyed);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudRoundEndStamps.EndRound();
        check(destroyed.FillWrites == writes && Is(destroyed, Mode.Cut),
            "ST10a: a destroyed held picture must be let go without a write, by a theme change and by the round boundary.");

        Replace(check, "ST10b", "the new HUD's wipe fill", second => Wipe(second), true);
        Replace(check, "ST10c", "a theme change", second =>
        {
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        }, false);
        Replace(check, "ST10d", "the round boundary", second => HudRoundEndStamps.EndRound(), false);

        f = Begin(Look.Vanilla, true);
        Wipe(f);
        writes = f.Overlay.FillWrites;
        HUDManager.Instance = null;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HUDManager.Instance = f.Hud;
        HudRoundEndStamps.EndRound();
        check(f.Overlay.FillWrites == writes && Is(f.Overlay, Mode.Cut),
            "ST10e: a theme change while no HUD is current must let the held picture go without a write, so the boundary after finds nothing held.");
        f.Unbind();

        f = Begin(Look.Vanilla, true);
        Wipe(f);
        writes = f.Overlay.FillWrites;
        HudRoundEndStamps.OnReportFilled(new HUDManager());
        HudRoundEndStamps.EndRound();
        check(f.Overlay.FillWrites == writes && Is(f.Overlay, Mode.Cut),
            "ST10f: a fill on a HUD without stats or a picture must let the held picture go without a write, so the boundary after finds nothing held.");
        f.Unbind();
    }

    // A wiped picture with a stock of its own, then a new HUD whose live picture has another, then step: the replaced
    // picture is never written. The new one is written only by its own wipe fill (newFills), and the boundary writes it
    // back to its own stock.
    private static void Replace(Action<bool, string> check, string row, string step, Action<Fixture> run, bool newFills)
    {
        Fixture first = Begin(Look.Vanilla, true);
        Image replaced = first.Overlay;
        GiveStock(replaced, 2, 0.9f);
        Wipe(first);
        bool cut = Is(replaced, Mode.Cut);
        int writes = replaced.FillWrites;

        Fixture second = Open(Look.Vanilla, true);
        Image current = second.Overlay;
        var currentStock = GiveStock(current, 3, 0.8f);
        int currentWrites = current.FillWrites;
        run(second);
        bool stepped = newFills ? Is(current, Mode.Cut) : current.FillWrites == currentWrites && FillOf(current).Equals(currentStock);
        if (!newFills)
            Wipe(second);
        bool own = Is(current, Mode.Cut);
        HudRoundEndStamps.EndRound();
        check(cut && replaced.FillWrites == writes && Is(replaced, Mode.Cut)
            && stepped && own && FillOf(current).Equals(currentStock),
            $"{row}: after a new HUD replaced the held picture, {step} must never write the replaced one (still alive and cut), "
            + (newFills ? "the new picture must take the rule" : "must leave the new picture as it stands until its own wipe fill")
            + ", and the boundary must write back the new picture's own stock.");
        first.Unbind();
        second.Unbind();
    }

    // ST11: the card claims each of Text's children (HeaderText among them) but never vanilla's AllDead, whose group only
    // the report clips move, through the fill-time Refresh and the per-frame hold.
    private static void CardNeverClaimsVanillasAllDeadGroup(Action<bool, string> check)
    {
        Fixture f = Begin(Look.Hairline, false);
        Wipe(f);
        f.ReportSlot.Refresh();
        f.ReportPage.alpha = 1f;
        f.Frame();
        f.Frame();
        CanvasGroup header = f.Text.Find("HeaderText").GetComponent<CanvasGroup>();
        check((object)header != null && HudSuppressionRegistry.IsHeldBy(header, HudSuppressionHolders.PrefabTheme)
            && !HudSuppressionRegistry.IsHeldBy(f.AllDeadGroup, HudSuppressionHolders.PrefabTheme) && f.AllDeadGroup.alpha == 1f,
            "ST11: the card must claim Text's children but never vanilla's AllDead group, which stays at the clip's alpha.");
        f.Unbind();
    }

    // ST12: a theme switch mid-report, then the report fills again: the picture keeps the new theme's rule, and the
    // boundary still writes back the stock read before the first cut.
    private static void SecondFillAfterASwitchKeepsTheNewRule(Action<bool, string> check)
    {
        Refill(check, Look.Hairline, true, HudTheme.Vanilla, Mode.Cut);
        Refill(check, Look.Immersive, false, HudTheme.Vanilla, Mode.Stock);
        Refill(check, Look.Vanilla, false, HudTheme.Hairline, Mode.Hidden);
    }

    private static void Refill(Action<bool, string> check, Look look, bool contracted, HudTheme to, Mode mode)
    {
        Fixture f = Begin(look, contracted);
        Wipe(f);
        UiThemeState.PublishHudTheme(to);
        bool switched = Is(f.Overlay, mode);
        Wipe(f);
        bool refilled = Is(f.Overlay, mode);
        HudRoundEndStamps.EndRound();
        check(switched && refilled && Is(f.Overlay, Mode.Stock),
            $"ST12 ({Name(look)} to {to}, Contracted {(contracted ? "present" : "absent")}): the picture must be {Describe(mode)} after the switch and after the next fill, and the boundary must write back the stock read before the first cut.");
        f.Unbind();
    }

    // ST13: a report with more crew rows than the card draws goes back to stock under every theme (the owner unbinds its
    // card), so no card carries ALL SCRAP LOST and vanilla's picture does when the rule shows it. Decided from the fill's
    // own rows, before any owner reads them.
    private static void HandedBackReportPutsTheScrapStampOnThePicture(Action<bool, string> check)
    {
        HandBack(check, "ST13a", Look.Hairline, false, Mode.Bottom);
        HandBack(check, "ST13b", Look.Hairline, true, Mode.Hidden);
        HandBack(check, "ST13c", Look.Immersive, false, Mode.Hidden);
        HandBack(check, "ST13c", Look.Immersive, true, Mode.Hidden);
        HandBack(check, "ST13d", Look.Vanilla, true, Mode.Cut);
        HandBack(check, "ST13d", Look.Vanilla, false, Mode.Stock);

        // A previous report's source count says the opposite of this fill's rows: the picture follows this fill.
        Fixture f = Begin(Look.Hairline, false);
        Wipe(f, Five);
        HudRoundEndStamps.EndRound();
        f.ReportSlot.Bind(f.Endgame);
        bool staleBack = FillBeforeTheOwnersRead(f, Three) && f.Source.HandsReportToStock;
        bool card = Is(f.Overlay, Mode.Hidden);
        f.Source.ReadReport(f.Hud);
        HudRoundEndStamps.EndRound();
        bool staleKept = FillBeforeTheOwnersRead(f, Five) && !f.Source.HandsReportToStock;
        bool picture = Is(f.Overlay, Mode.Bottom);
        f.Source.ReadReport(f.Hud);
        check(staleBack && card && staleKept && picture && f.Source.HandsReportToStock,
            "ST13e: with the previous report's count still saying hand back, a three-row wipe must cut the picture to nothing for the card, and with it saying keep, a five-row wipe must cut it to ALL SCRAP LOST.");
        f.Unbind();

        // A theme switch while a handed-back report shows, Contracted absent and present.
        f = Begin(Look.Vanilla, false);
        RegisterImmersive();
        Wipe(f, Five);
        bool stock = Is(f.Overlay, Mode.Stock) && f.Overlay.FillWrites == 0;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        bool bottom = Is(f.Overlay, Mode.Bottom) && PictureDrawsScrap(f) && !PictureDrawsSurvivors(f) && !CardDraws(f, RoundEndPath.Scrap);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        bool hidden = Is(f.Overlay, Mode.Hidden);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        bool back = Is(f.Overlay, Mode.Stock);
        HudRoundEndStamps.EndRound();
        check(stock && bottom && hidden && back && Is(f.Overlay, Mode.Stock),
            "ST13f (Contracted absent): a handed-back report must keep the picture whole under Vanilla, cut it to ALL SCRAP LOST under Hairline with no card drawing it, to nothing under Immersive, and whole again under Vanilla; the boundary writes the stock back.");
        f.Unbind();

        f = Begin(Look.Vanilla, true);
        Wipe(f, Five);
        bool cut = Is(f.Overlay, Mode.Cut);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(cut && Is(f.Overlay, Mode.Hidden) && !CardDraws(f, RoundEndPath.Scrap),
            "ST13f (Contracted present): a handed-back report must cut the picture to NO SURVIVORS under Vanilla and to nothing under Hairline.");
        f.Unbind();
    }

    private static void HandBack(Action<bool, string> check, string row, Look look, bool contracted, Mode mode)
    {
        Fixture f = Begin(look, contracted);
        Wipe(f, Five);
        bool scrap = mode == Mode.Stock || mode == Mode.Bottom;
        check(f.Source.HandsReportToStock && Is(f.Overlay, mode) && ReferenceEquals(f.Overlay.sprite, f.AllDeadSprite)
            && f.Overlay.preserveAspect && f.Overlay.enabled && PictureDrawsScrap(f) == scrap && !CardDraws(f, RoundEndPath.Scrap),
            $"{row} ({Name(look)}, Contracted {(contracted ? "present" : "absent")}): a five-row wipe handed back to stock must leave vanilla's picture {Describe(mode)}, its sprite, kept aspect and enabled state untouched, and no card drawing ALL SCRAP LOST.");
        HudRoundEndStamps.EndRound();
        check(Is(f.Overlay, Mode.Stock), $"{row} ({Name(look)}, Contracted {(contracted ? "present" : "absent")}): the boundary must write the stock back.");
        f.Unbind();
    }

    // ST14: a report-ownership change while a wipe report shows. The report surface going to stock (its coverage off)
    // takes the card off the report, so vanilla's picture carries ALL SCRAP LOST; a handed-back report keeps it there.
    private static void ReportOwnershipChangeTakesTheRule(Action<bool, string> check)
    {
        foreach (string[] crew in new[] { Three, Five })
        {
            bool handedBack = crew.Length > HudRoundEndRowCapacity.Default;
            Fixture f = Begin(Look.Hairline, false);
            try
            {
                Wipe(f, crew);
                Mode themed = handedBack ? Mode.Bottom : Mode.Hidden;
                bool before = Is(f.Overlay, themed);
                HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.RoundReport ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
                HudSurfaceOwnership.Resolve();
                bool stock = HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.Stock && Is(f.Overlay, Mode.Bottom);
                HudSurfaceOwnership.ModeProvider = null;
                HudSurfaceOwnership.Resolve();
                bool after = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.RoundReport) && Is(f.Overlay, themed);
                check(before && stock && after,
                    $"ST14 ({crew.Length} rows): Hairline's report going to the stock HUD mid-report must cut the picture to ALL SCRAP LOST, and back to Y4NGZUI to {Describe(themed)} (before {before}, stock {stock}, after {after}).");
            }
            finally
            {
                HudSurfaceOwnership.ModeProvider = null;
                f.Unbind();
            }
        }
    }

    // ST15: leaving to the menu during a wipe report. GameNetworkManager.Disconnect runs the rank and card boundary but
    // never the stamps': the picture keeps its cut while it is still on screen, and the menu scene's unload destroys it.
    // The next lobby's HUD, whose picture has a stock unlike the destroyed one's, records and gets back its own stock,
    // whether its report follows straight on or after its ship leaving.
    private static void DisconnectKeepsTheCutUntilTheSceneGoes(Action<bool, string> check)
    {
        foreach (bool shipLeavesFirst in new[] { false, true })
        {
            Fixture left = Begin(Look.Vanilla, true);
            Image destroyed = left.Overlay;
            GiveStock(destroyed, 2, 0.9f);
            Wipe(left);
            int writes = destroyed.FillWrites;
            // What Disconnect's prefix still runs: the rank capture's round boundary.
            HudRoundEndRank.ResetEntry();
            HudRoundEndCard.EndRound();
            bool kept = Is(destroyed, Mode.Cut) && destroyed.FillWrites == writes && PictureDrawsSurvivors(left)
                && !PictureDrawsScrap(left);
            left.Unbind();
            UnityEngine.Object.DestroyImmediate(destroyed);

            Fixture next = Open(Look.Vanilla, true);
            Image current = next.Overlay;
            var currentStock = GiveStock(current, 3, 0.8f);
            if (shipLeavesFirst)
                HudRoundEndStamps.EndRound();
            Wipe(next);
            bool own = Is(current, Mode.Cut);
            if (shipLeavesFirst)
                HudRoundEndStamps.EndRound();
            else
                Fill(next, false);
            check(kept && own && FillOf(current).Equals(currentStock) && destroyed.FillWrites == writes,
                $"ST15 ({(shipLeavesFirst ? "the next ship leaving first" : "the next report straight on")}): a disconnect during a wipe report with Contracted present must leave the picture cut to NO SURVIVORS, never ALL SCRAP LOST (kept {kept}); after the scene unload destroyed it, the next HUD's picture must be cut by its own wipe (own {own}) and get back its own stock at "
                + (shipLeavesFirst ? "the round boundary" : "a fill that is not a wipe") + ", never the destroyed picture's, which is never written again.");
            next.Unbind();
        }
    }

    // Every row's start: the round boundary, then Open's report.
    private static Fixture Begin(Look look, bool contracted)
    {
        HudRoundEndStamps.EndRound();
        return Open(look, contracted);
    }

    // A new HUD's vanilla report under look, with Contracted present or absent, the stamp rule listening and the report
    // slot bound (the card attaches under Hairline only).
    private static Fixture Open(Look look, bool contracted)
    {
        var f = new Fixture(childGroupsOf: ReportChildren, stockSlots: StockSlots);
        if (look == Look.Absent)
        {
            HudThemeContractRows.Reset();
        }
        else if (look == Look.Vanilla)
        {
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        }
        else if (look == Look.Immersive)
        {
            RegisterImmersive();
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
        }
        SetContracted(contracted);
        HudRoundEndStamps.Subscribe();
        f.ReportSlot.Bind(f.Endgame);
        return f;
    }

    // An Immersive package with no report renderer of its own.
    private static void RegisterImmersive() => HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive));

    // What a loaded Contracted does at startup: it sets the flag and registers itself as the report's and XP box's owner.
    private static void SetContracted(bool present)
    {
        HudRoundEndStamps.ScrapLostOwned = present;
        if (!present)
            return;
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, ContractedGuid, () => true);
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, ContractedGuid, () => true);
    }

    // The fixture models the assemblies: Y4NGZUI absent registers no package (only Vanilla is available) and Contracted
    // absent registers no owner of the report.
    private static bool Modelled(Look look, bool contracted) =>
        (look == Look.Absent) == (HudThemePackages.Available.Count == 1)
        && (HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.RoundReport) == HudSurfaceOwner.ThirdParty(ContractedGuid)) == contracted;

    // A wipe's fill, then the report clip raising vanilla's AllDead group.
    private static void Wipe(Fixture f, params string[] crew)
    {
        Fill(f, true, crew);
        f.AllDeadGroup.alpha = 1f;
    }

    // One FillEndGameStats as the hooks run it: vanilla's writes (crew, when given, names every stock slot), Core's
    // postfix, then the owner's read, which unbinds the report when the source hands it back to stock.
    private static void Fill(Fixture f, bool allDead, params string[] crew)
    {
        FillBeforeTheOwnersRead(f, crew, allDead);
        f.Source.ReadReport(f.Hud);
        if (f.Source.HandsReportToStock)
            f.ReportSlot.Unbind();
    }

    // Vanilla's writes and Core's postfix, which runs before the owners' postfixes read the page. Returns true so a row
    // can chain it into a check.
    private static bool FillBeforeTheOwnersRead(Fixture f, string[] crew, bool allDead = true)
    {
        f.FillReport(allDead: allDead);
        if (crew.Length > 0)
            f.FillNames(crew);
        HudRoundEndStamps.OnReportFilled(f.Hud);
        return true;
    }

    // Gives a picture a stock unlike vanilla's authored one and returns it.
    private static (Image.Type, Image.FillMethod, int, float) GiveStock(Image picture, int origin, float amount)
    {
        picture.fillMethod = Image.FillMethod.Radial90;
        picture.fillOrigin = origin;
        picture.fillAmount = amount;
        return FillOf(picture);
    }

    // The four fill fields the rule writes.
    private static (Image.Type, Image.FillMethod, int, float) FillOf(Image picture) =>
        (picture.type, picture.fillMethod, picture.fillOrigin, picture.fillAmount);

    private static bool Is(Image picture, Mode mode)
    {
        if (mode == Mode.Stock)
            return picture.type == Image.Type.Simple && picture.fillMethod == Image.FillMethod.Radial360 && picture.fillOrigin == 0
                && picture.fillAmount == 1f;
        bool vertical = picture.type == Image.Type.Filled && picture.fillMethod == Image.FillMethod.Vertical;
        if (mode == Mode.Bottom)
            return vertical && picture.fillOrigin == (int)Image.OriginVertical.Bottom && picture.fillAmount == ScrapFill;
        return vertical && picture.fillOrigin == (int)Image.OriginVertical.Top && picture.fillAmount == (mode == Mode.Cut ? CutFill : 0f);
    }

    private static string Describe(Mode mode) =>
        mode == Mode.Stock ? "as authored (Simple, Radial360 from 0 at 1)"
        : mode == Mode.Cut ? "cut to NO SURVIVORS (Filled, Vertical from the top at 0.68)"
        : mode == Mode.Bottom ? "cut to ALL SCRAP LOST (Filled, Vertical from the bottom at 0.32)"
        : "cut to nothing (Filled, Vertical from the top at 0)";

    private static string Name(Look look) => look == Look.Absent ? "Y4NGZUI absent" : look.ToString();

    // The band of vanilla's picture that draws, as shares of the sprite's height from the top: empty while it is disabled
    // or its group is down, a vertical fill's amount from its origin, else the whole sprite.
    private static (float Top, float Bottom) PictureBand(Fixture f)
    {
        Image picture = f.Overlay;
        if (!picture.enabled || f.AllDeadGroup.alpha <= 0f)
            return (0f, 0f);
        if (picture.type != Image.Type.Filled || picture.fillMethod != Image.FillMethod.Vertical)
            return (0f, 1f);
        return picture.fillOrigin == (int)Image.OriginVertical.Top ? (0f, picture.fillAmount) : (1f - picture.fillAmount, 1f);
    }

    private static bool PictureDrawsSurvivors(Fixture f)
    {
        (float top, float bottom) = PictureBand(f);
        return top <= 0f && bottom >= SurvivorsBottom;
    }

    private static bool PictureDrawsScrap(Fixture f)
    {
        (float top, float bottom) = PictureBand(f);
        return top <= ScrapTop && bottom >= 1f;
    }

    // A card lane draws: a live card, its AllDead group raised and the lane's text enabled.
    private static bool CardDraws(Fixture f, string lane)
    {
        GameObject card = f.Card;
        return card != null && Get<CanvasGroup>(card, RoundEndPath.AllDead).alpha > 0f
            && Get<TextMeshProUGUI>(card, lane).enabled;
    }

    private static T Get<T>(GameObject card, string path) => card.transform.Find(path).GetComponent<T>();
}
