using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

// The Immersive frame's boot line. Each row drives the real ImmersiveBootLinePresenter (the frame test, the loading test, the
// glass view and the log injected, the view a fake that counts what it is told), and BL18-BL21 the real ImmersiveBootDriver
// over it, over a fixture of vanilla's tree, IngamePlayerHUD/BottomMiddle/SystemsOnline (inactive, with its group) holding
// Image (1), the dialogue-box frame, and TipLeft1, the SYSTEMS ONLINE text, and reads the objects back through the real
// stock claim and suppression registry. The stock text and its frame are each held through a CanvasGroup beside them, never
// SetActive and never SystemsOnline's own group. Every message starts with its row id (BL8:).
internal static class ImmersiveBootLineRows
{
    private const string StockText = "SYSTEMS ONLINE";
    private const string Name = "Y4NGZ UI";
    private const string Version = "9.8.7";
    private const float ActivatedAt = 10f;

    private static readonly Color StockColor = new Color(0.9f, 0.45f, 0.1f, 1f);

    internal static void Run(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        ActivationHidesTheStockPartsAndHandsTheModelToTheView(check);
        HandBackLeavesTheStockTreeAsItWas(check);
        RewrittenTextAndMissingCaretDrawNothing(check);
        EarlyEndsLatchUntilANewBind(check);
        StockIsNeverWritten(check);
        LoadingShownAtATickEndsTheLine(check);
        DriverStepsTheFadeWithoutTheCanvasPass(check);
        SameObjectRebindKeepsTheLineStepping(check);
        EachActivationAndEndLogsItsCause(check);
        EndsInsideTheStockCallbacksLeaveNothingDrawn(check);
        HudThemeContractRows.Reset();
    }

    // BL8: at the activation, with everything true, the view opens over the bound object and the stock text and its frame are
    // each hidden by a group beside them while SystemsOnline's own is untouched; before the activation and after the end
    // nothing is hidden; the model holds the name and the version as passed in.
    private static void ActivationHidesTheStockPartsAndHandsTheModelToTheView(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootLinePresenter presenter = fixture.Presenter(box);

        presenter.Bind(fixture.SystemsOnline.transform);
        bool before = !presenter.Drawn && box.OpenCalls == 0 && fixture.Clean();

        presenter.Activated(ActivatedAt);
        CanvasGroup own = fixture.SystemsOnline.GetComponent<CanvasGroup>();
        bool drawn = presenter.Drawn && box.OpenCalls == 1 && Held(fixture.TextObject) && Held(fixture.Frame)
            && own.alpha == 1f && !HudSuppressionRegistry.IsSuppressed(own) && HudSuppressionRegistry.SuppressedGroupCount == 2
            && !fixture.SystemsOnline.activeSelf && ReferenceEquals(box.OpenedOver, fixture.SystemsOnline.transform);
        bool model = presenter.Model.Name == Name && presenter.Model.Version == Version && ReferenceEquals(box.LastModel, presenter.Model)
            && box.LastT == 0f && box.Steps == 1;

        presenter.Tick(ActivatedAt + 0.5f);
        bool stepped = box.Steps == 2 && Math.Abs(box.LastT - 0.5f) < 1e-4f && presenter.Drawn;

        presenter.End("loading shown");
        bool after = !presenter.Drawn && box.Disposed == 1 && fixture.Clean();
        check(before && drawn && model && stepped && after,
            "BL8: at the activation the view must open over the bound object and the stock text and its frame must each be hidden by a group beside them, SystemsOnline's own group untouched; nothing may be hidden before the activation or after the end; the model must hold the name and the version as given and each tick must step the view with the seconds since the activation.");
    }

    // BL9: the stock tree comes back as it was, no group added and no suppression left, when the theme or the frame stops
    // drawing, when the scene destroys the HUD first, and when the bind goes (no object or another).
    private static void HandBackLeavesTheStockTreeAsItWas(Action<bool, string> check)
    {
        var themeFixture = new Fixture(frameGroup: true);
        var themeBox = new Box();
        ImmersiveBootLinePresenter themePresenter = themeFixture.Presenter(themeBox);
        themePresenter.Bind(themeFixture.SystemsOnline.transform);
        themePresenter.Activated(ActivatedAt);
        bool heldFirst = themePresenter.Drawn && Held(themeFixture.Frame);
        themeBox.Draws = false;
        themePresenter.ThemeChanged();
        bool theme = heldFirst && !themePresenter.Drawn && themeBox.Disposed == 1 && themeFixture.Clean()
            && themeFixture.FrameGroup.alpha == 1f && !HudSuppressionRegistry.IsSuppressed(themeFixture.FrameGroup);

        var tickFixture = new Fixture();
        var tickBox = new Box();
        ImmersiveBootLinePresenter tickPresenter = tickFixture.Presenter(tickBox);
        tickPresenter.Bind(tickFixture.SystemsOnline.transform);
        tickPresenter.Activated(ActivatedAt);
        tickBox.Draws = false;
        tickPresenter.Tick(ActivatedAt + 0.1f);
        bool tick = !tickPresenter.Drawn && tickBox.Disposed == 1 && tickBox.Steps == 1 && tickFixture.Clean();

        var destroyedFixture = new Fixture();
        var destroyedBox = new Box();
        ImmersiveBootLinePresenter destroyedPresenter = destroyedFixture.Presenter(destroyedBox);
        destroyedPresenter.Bind(destroyedFixture.SystemsOnline.transform);
        destroyedPresenter.Activated(ActivatedAt);
        bool heldBefore = destroyedPresenter.Drawn && HudSuppressionRegistry.SuppressedGroupCount == 2;
        UnityEngine.Object.Destroy(destroyedFixture.SystemsOnline);
        UnityEngine.Object.EndFrame();
        bool gone = destroyedFixture.Frame == null && destroyedFixture.TextObject == null;
        destroyedPresenter.Deactivated();
        destroyedPresenter.Tick(ActivatedAt + 0.1f);
        bool destroyed = heldBefore && gone && !destroyedPresenter.Drawn && destroyedBox.Disposed == 1
            && HudSuppressionRegistry.SuppressedGroupCount == 0;

        var unbindFixture = new Fixture();
        var unbindBox = new Box();
        ImmersiveBootLinePresenter unbindPresenter = unbindFixture.Presenter(unbindBox);
        unbindPresenter.Bind(unbindFixture.SystemsOnline.transform);
        unbindPresenter.Activated(ActivatedAt);
        unbindPresenter.Bind(null);
        bool unbound = !unbindPresenter.Drawn && unbindBox.Disposed == 1 && unbindFixture.Clean();

        var rebindFixture = new Fixture();
        var rebindBox = new Box();
        ImmersiveBootLinePresenter rebindPresenter = rebindFixture.Presenter(rebindBox);
        rebindPresenter.Bind(rebindFixture.SystemsOnline.transform);
        rebindPresenter.Activated(ActivatedAt);
        var next = new Fixture();
        rebindPresenter.Bind(next.SystemsOnline.transform);
        bool rebound = !rebindPresenter.Drawn && rebindBox.Disposed == 1 && rebindFixture.Clean() && next.Clean();

        check(theme && tick && destroyed && unbound && rebound,
            "BL9: the stock tree must come back as it was, with no added group left and nothing suppressed, when the theme stops drawing (a stock frame group kept at alpha 1), when a tick finds the frame not drawing, when the scene destroyed the HUD before the stock object turned off, and when the bind goes to no object or to another.");
    }

    // BL10: a stock text another mod rewrote, or a view that cannot be built (the caret part missing), draws nothing, hides
    // nothing and latches the bind.
    private static void RewrittenTextAndMissingCaretDrawNothing(Action<bool, string> check)
    {
        var rewritten = new Fixture();
        var rewrittenBox = new Box();
        ImmersiveBootLinePresenter rewrittenPresenter = rewritten.Presenter(rewrittenBox);
        rewrittenPresenter.Bind(rewritten.SystemsOnline.transform);
        rewritten.Text.text = "SYSTEMS OFFLINE";
        rewrittenPresenter.Activated(ActivatedAt);
        bool rewrittenNothing = !rewrittenPresenter.Drawn && rewrittenBox.OpenCalls == 0 && rewritten.Clean();
        rewritten.Text.text = StockText;
        rewrittenPresenter.Activated(ActivatedAt + 1f);
        bool rewrittenLatched = !rewrittenPresenter.Drawn && rewrittenBox.OpenCalls == 0 && rewritten.Clean();

        var caretless = new Fixture();
        var caretlessBox = new Box { Open = false };
        ImmersiveBootLinePresenter caretlessPresenter = caretless.Presenter(caretlessBox);
        caretlessPresenter.Bind(caretless.SystemsOnline.transform);
        caretlessPresenter.Activated(ActivatedAt);
        bool caretlessNothing = !caretlessPresenter.Drawn && caretlessBox.OpenCalls == 1 && caretlessBox.Steps == 0 && caretless.Clean();
        caretlessBox.Open = true;
        caretlessPresenter.Activated(ActivatedAt + 1f);
        bool caretlessLatched = !caretlessPresenter.Drawn && caretlessBox.OpenCalls == 1 && caretless.Clean();

        check(rewrittenNothing && rewrittenLatched && caretlessNothing && caretlessLatched,
            "BL10: a stock text another mod rewrote must draw and hide nothing and must not ask for a view; a view that cannot be built (the caret part missing) must draw and hide nothing; each must latch the bind so a later activation draws nothing either.");
    }

    // BL11: the stock object turning off before the fade (ended at the next tick), the loading text showing and the fade's end
    // each end the line and a later activation of the same bind does not draw again; a loading text already shown at the
    // activation draws nothing; a new bind draws again.
    private static void EarlyEndsLatchUntilANewBind(Action<bool, string> check)
    {
        var offFixture = new Fixture();
        var offBox = new Box();
        ImmersiveBootLinePresenter offPresenter = offFixture.Presenter(offBox);
        offPresenter.Bind(offFixture.SystemsOnline.transform);
        offPresenter.Activated(ActivatedAt);
        offPresenter.Tick(ActivatedAt + 0.2f);
        offPresenter.Deactivated();
        offPresenter.Tick(ActivatedAt + 0.25f);
        bool off = !offPresenter.Drawn && offBox.Disposed == 1 && offFixture.Clean();
        offPresenter.Activated(ActivatedAt + 0.3f);
        bool offLatched = !offPresenter.Drawn && offBox.OpenCalls == 1 && offFixture.Clean();

        var loadingFixture = new Fixture();
        var loadingBox = new Box();
        ImmersiveBootLinePresenter loadingPresenter = loadingFixture.Presenter(loadingBox);
        loadingPresenter.Bind(loadingFixture.SystemsOnline.transform);
        loadingPresenter.Activated(ActivatedAt);
        loadingPresenter.End("loading shown");
        bool loadingEnded = !loadingPresenter.Drawn && loadingBox.Disposed == 1 && loadingFixture.Clean();
        loadingPresenter.Activated(ActivatedAt + 0.3f);
        bool loadingLatched = !loadingPresenter.Drawn && loadingBox.OpenCalls == 1;

        var shownFixture = new Fixture();
        var shownBox = new Box { Loading = true };
        ImmersiveBootLinePresenter shownPresenter = shownFixture.Presenter(shownBox);
        shownPresenter.Bind(shownFixture.SystemsOnline.transform);
        shownPresenter.Activated(ActivatedAt);
        bool shown = !shownPresenter.Drawn && shownBox.OpenCalls == 0 && shownFixture.Clean();

        var doneFixture = new Fixture();
        var doneBox = new Box();
        ImmersiveBootLinePresenter donePresenter = doneFixture.Presenter(doneBox);
        donePresenter.Bind(doneFixture.SystemsOnline.transform);
        donePresenter.Activated(ActivatedAt);
        donePresenter.Tick(ActivatedAt + 1.0f);
        bool holding = donePresenter.Drawn && doneBox.Steps == 2;
        donePresenter.Tick(ActivatedAt + 1.4f);
        bool done = holding && !donePresenter.Drawn && doneBox.Disposed == 1 && doneFixture.Clean();
        donePresenter.Activated(ActivatedAt + 1.5f);
        bool doneLatched = !donePresenter.Drawn && doneBox.OpenCalls == 1;

        var next = new Fixture();
        donePresenter.Bind(next.SystemsOnline.transform);
        donePresenter.Activated(ActivatedAt + 20f);
        bool again = donePresenter.Drawn && doneBox.OpenCalls == 2 && Held(next.TextObject);
        donePresenter.End("loading shown");

        check(off && offLatched && loadingEnded && loadingLatched && shown && done && doneLatched && again,
            "BL11: the stock object turning off before the fade (by the next tick), End (the loading text showed) and the fade's end must each end the line, hand the stock back and keep a later activation of the same bind from drawing; a loading text already shown at the activation must draw nothing; a new bind must draw again.");
    }

    // BL12: through a whole run the stock text's string, colour and enabled flag, its frame's sprite, colour and enabled flag
    // and SystemsOnline's active state are never written.
    private static void StockIsNeverWritten(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootLinePresenter presenter = fixture.Presenter(box);
        presenter.Bind(fixture.SystemsOnline.transform);

        presenter.Activated(ActivatedAt);
        bool midText = false;
        for (float t = 0.1f; t < 1.5f; t += 0.1f)
        {
            presenter.Tick(ActivatedAt + t);
            midText |= fixture.Text.TextWrites != 1 || fixture.Text.text != StockText;
        }

        presenter.End("loading shown");
        bool untouched = !midText && fixture.Text.TextWrites == 1 && fixture.Text.text == StockText
            && fixture.Text.color.Equals(StockColor) && fixture.Text.enabled && fixture.TextObject.activeSelf
            && fixture.FrameImage.sprite == fixture.FrameSprite && fixture.FrameImage.color.Equals(Color.white)
            && fixture.FrameImage.enabled && fixture.Frame.activeSelf
            && !fixture.SystemsOnline.activeSelf && fixture.SystemsOnline.SetActiveCalls == 1
            && fixture.SystemsOnline.GetComponent<CanvasGroup>().alpha == 1f;
        check(untouched,
            "BL12: through a whole run the stock text's string, colour and enabled flag, the frame's sprite, colour and enabled flag, and SystemsOnline's active state and group must never be written by the presenter.");
    }

    // BL17: the loading text showing while the line is drawn ends it at the next tick, with no step and no Show cue: the view
    // goes, the stock is handed back, the cause is logged and a later activation of the bind draws nothing, so the line never
    // stands over the loading text. Mutant: ImmersiveBootLinePresenter.Tick without its `_loadingShown()` test keeps the
    // line drawn and stepping over the loading text.
    private static void LoadingShownAtATickEndsTheLine(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootLinePresenter presenter = fixture.Presenter(box);
        presenter.Bind(fixture.SystemsOnline.transform);
        presenter.Activated(ActivatedAt);
        bool drawn = presenter.Drawn && box.Steps == 1;

        box.Loading = true;
        presenter.Tick(ActivatedAt + 0.2f);
        bool ended = !presenter.Drawn && box.Disposed == 1 && box.Steps == 1 && fixture.Clean()
            && box.Log.Contains("[Y4NGZUI] Immersive boot line ended (loading shown); last step 0.00 s after the activation.");

        box.Loading = false;
        presenter.Activated(ActivatedAt + 0.3f);
        bool latched = !presenter.Drawn && box.OpenCalls == 1 && fixture.Clean();
        check(drawn && ended && latched,
            "BL17: a tick that finds the loading text shown must end the drawn line at once with no step and no Show cue, hand the stock back and log the cause, and a later activation of the same bind must draw nothing.");
    }

    // BL18: the fade runs on the driver's per-frame step alone, with no canvas pass rendered and no canvas handler subscribed:
    // drawn and stepped at 0.5 s, ended at 1.4 s with the stock handed back and the fade logged, and a step after the end
    // reaches nothing. Mutants: ImmersiveBootDriver.Step not calling the presenter's Tick leaves the line drawn at 1.4 s; a
    // Canvas.willRenderCanvases subscription for the step changes the canvas handler count.
    private static void DriverStepsTheFadeWithoutTheCanvasPass(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootDriver driver = fixture.Driver(box, out ImmersiveBootLinePresenter presenter);
        int canvas = Canvas.RenderSubscriberCount;

        bool bound = driver.Bind(fixture.SystemsOnline.transform);
        driver.Activated(ActivatedAt);
        driver.Step(ActivatedAt + 0.5f);
        bool stepped = bound && presenter.Drawn && box.Steps == 2 && Math.Abs(box.LastT - 0.5f) < 1e-4f
            && Canvas.RenderSubscriberCount == canvas;

        driver.Step(ActivatedAt + 1.4f);
        bool faded = !presenter.Drawn && box.Disposed == 1 && box.Steps == 3 && fixture.Clean()
            && box.Log.Contains("[Y4NGZUI] Immersive boot line ended (faded); last step 1.40 s after the activation.");

        driver.Step(ActivatedAt + 1.5f);
        bool idle = box.Steps == 3 && box.Disposed == 1 && Canvas.RenderSubscriberCount == canvas && box.Warnings.Count == 0;
        check(stepped && faded && idle,
            "BL18: with no canvas pass the driver's per-frame step alone must step the drawn line and end it at the fade's end, the stock handed back and the fade logged, with no canvas handler subscribed and no step reaching the view after the end.");
    }

    // BL19: binding the same stock object again while the line is drawn changes nothing: the driver reports no new bind, so
    // the game keeps its relay, the line stays drawn with the stock held, and the next steps still reach it until the fade
    // ends it; another object is a new bind. Mutant: ImmersiveBootLinePresenter.Bind without its same-object return ends
    // the line and reports a new bind, which drops the game's relay.
    private static void SameObjectRebindKeepsTheLineStepping(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootDriver driver = fixture.Driver(box, out ImmersiveBootLinePresenter presenter);
        driver.Bind(fixture.SystemsOnline.transform);
        driver.Activated(ActivatedAt);
        driver.Step(ActivatedAt + 0.2f);

        bool same = !driver.Bind(fixture.SystemsOnline.transform) && presenter.Drawn && box.Disposed == 0
            && Held(fixture.TextObject) && Held(fixture.Frame);
        driver.Step(ActivatedAt + 0.5f);
        bool stepping = presenter.Drawn && box.Steps == 3 && Math.Abs(box.LastT - 0.5f) < 1e-4f;
        driver.Step(ActivatedAt + 1.4f);
        bool faded = !presenter.Drawn && box.Disposed == 1 && box.OpenCalls == 1 && fixture.Clean();

        var next = new Fixture();
        bool moved = driver.Bind(next.SystemsOnline.transform) && next.Clean();
        check(same && stepping && faded && moved,
            "BL19: binding the same stock object again while the line is drawn must report no new bind and leave the line drawn, the stock held and the steps reaching it until the fade ends it; another object must be a new bind.");
    }

    // BL20: an activation logs one Info line, its time when the line draws, else the condition that refused it (the frame not
    // drawing, the loading text shown, the stock text quoted, the text missing, no view, no bind) and the latch on the next
    // activation of the bind; each end of a drawn line logs one with its cause and the last step's time, while a step and a
    // second end log nothing; a fault through the driver ends the line and warns once. Mutants: TryDraw testing the loading
    // text before the frame names the wrong condition; End logging with no view drawn adds a line on the second end;
    // ImmersiveBootDriver.Warn without its once latch warns twice.
    private static void EachActivationAndEndLogsItsCause(Action<bool, string> check)
    {
        const string NotDrawn = "[Y4NGZUI] Immersive boot line not drawn: ";
        bool refusals = Refused(new Box { Draws = false }, null, NotDrawn + "the theme is not Immersive or the frame does not draw.")
            & Refused(new Box { Draws = false, Loading = true }, null, NotDrawn + "the theme is not Immersive or the frame does not draw.")
            & Refused(new Box { Loading = true }, null, NotDrawn + "the loading text is shown.")
            & Refused(new Box(), f => f.Text.text = "SYSTEMS OFFLINE",
                NotDrawn + "the stock text reads \"SYSTEMS OFFLINE\", not \"SYSTEMS ONLINE\".")
            & Refused(new Box(), f => f.TextObject.name = "Gone", NotDrawn + "the stock text TipLeft1 is missing.")
            & Refused(new Box { Open = false }, null, NotDrawn + "the glass view could not be built (no glass plane or no caret part).");
        var unbound = new Box();
        new Fixture().Presenter(unbound).Activated(ActivatedAt);
        refusals &= unbound.Log.Count == 1 && unbound.Log[0] == NotDrawn + "no SystemsOnline object is bound.";

        var drawnFixture = new Fixture();
        var drawnBox = new Box();
        ImmersiveBootLinePresenter drawnPresenter = drawnFixture.Presenter(drawnBox);
        drawnPresenter.Bind(drawnFixture.SystemsOnline.transform);
        drawnPresenter.Activated(ActivatedAt);
        for (int step = 1; step <= 9; step++)
            drawnPresenter.Tick(ActivatedAt + step * 0.1f);
        bool drawn = drawnPresenter.Drawn && drawnBox.Steps == 10 && drawnBox.Log.Count == 1
            && drawnBox.Log[0] == "[Y4NGZUI] Immersive boot line drawn at 10.00 s (Time.time).";
        drawnPresenter.End("loading shown");

        bool ends = EndLogs((p, b) => { p.Deactivated(); p.Tick(ActivatedAt + 0.3f); }, "stock off")
            & EndLogs((p, b) => { b.Draws = false; p.ThemeChanged(); }, "theme changed")
            & EndLogs((p, b) => { b.Draws = false; p.Tick(ActivatedAt + 0.3f); }, "frame stopped")
            & EndLogs((p, b) => p.Bind(null), "rebind");

        var faultFixture = new Fixture();
        var faultBox = new Box();
        ImmersiveBootDriver driver = faultFixture.Driver(faultBox, out ImmersiveBootLinePresenter faultPresenter);
        driver.Bind(faultFixture.SystemsOnline.transform);
        driver.Activated(ActivatedAt);
        faultBox.Throw = true;
        driver.Step(ActivatedAt + 0.1f);
        driver.Fail(new InvalidOperationException("again"));
        bool fault = !faultPresenter.Drawn && faultBox.Disposed == 1 && faultFixture.Clean() && faultBox.Log.Count == 2
            && faultBox.Log[1] == "[Y4NGZUI] Immersive boot line ended (fault); last step 0.10 s after the activation."
            && faultBox.Warnings.Count == 1
            && faultBox.Warnings[0] == "[Y4NGZUI] Immersive boot line failed (InvalidOperationException: step failed); further failures are not logged.";
        check(refusals && drawn && ends && fault,
            "BL20: an activation must log once, its time when drawn or the one condition that refused it (frame, loading text, the stock text quoted, text missing, no view, no bind) and then the latch; each end of a drawn line must log its cause and the last step's time once, a step nothing; a fault through the driver must end the line and warn once.");
    }

    // BL21: an end inside the stock object's OnDisable or OnEnable, which vanilla's clip calls and where Unity refuses
    // DestroyImmediate (the fake view refuses its dispose there, as Unity does, and keeps its last step's alpha), leaves the
    // view drawing nothing: the stock turning off 1.25 s in, mid-fade, hides it in that call, and so does a fault at the
    // activation; the next step, outside the callback, ends the line with the view destroyed, the stock handed back and the
    // cause logged once, and a later step reaches nothing. Mutant: ImmersiveBootLinePresenter.Deactivated calling End at once
    // leaves the view on the glass at the fade's 0.29 for the rest of the session.
    private static void EndsInsideTheStockCallbacksLeaveNothingDrawn(Action<bool, string> check)
    {
        var offFixture = new Fixture();
        var offBox = new Box();
        ImmersiveBootDriver offDriver = offFixture.Driver(offBox, out ImmersiveBootLinePresenter offPresenter);
        offDriver.Bind(offFixture.SystemsOnline.transform);
        offBox.InCallback = true;
        offDriver.Activated(ActivatedAt);
        offBox.InCallback = false;
        offDriver.Step(ActivatedAt + 1.25f);
        bool fading = offPresenter.Drawn && offBox.Alpha > 0.25f && offBox.Alpha < 0.35f;
        offBox.InCallback = true;
        offDriver.Deactivated();
        offBox.InCallback = false;
        bool offHidden = offBox.Alpha == 0f;
        offDriver.Step(ActivatedAt + 1.26f);
        bool off = fading && offHidden && offBox.Destroyed && !offPresenter.Drawn && offBox.Steps == 2 && offFixture.Clean()
            && offBox.Log.Count == 2
            && offBox.Log[1] == "[Y4NGZUI] Immersive boot line ended (stock off); last step 1.25 s after the activation.";
        offDriver.Step(ActivatedAt + 1.4f);
        off &= offBox.Steps == 2 && offBox.Alpha == 0f && offBox.Log.Count == 2 && offBox.Warnings.Count == 0;

        var faultFixture = new Fixture();
        var faultBox = new Box { Throw = true };
        ImmersiveBootDriver faultDriver = faultFixture.Driver(faultBox, out ImmersiveBootLinePresenter faultPresenter);
        faultDriver.Bind(faultFixture.SystemsOnline.transform);
        faultBox.InCallback = true;
        faultDriver.Activated(ActivatedAt);
        faultBox.InCallback = false;
        bool faultHidden = faultBox.Steps == 1 && faultBox.Alpha == 0f;
        faultDriver.Step(ActivatedAt + 0.1f);
        bool fault = faultHidden && faultBox.Destroyed && !faultPresenter.Drawn && faultBox.Steps == 1 && faultFixture.Clean()
            && faultBox.Log.Count == 1
            && faultBox.Log[0] == "[Y4NGZUI] Immersive boot line ended (fault); last step 0.00 s after the activation."
            && faultBox.Warnings.Count == 1;
        check(off && fault,
            "BL21: an end inside the stock object's OnDisable or OnEnable, where Unity refuses DestroyImmediate, must hide the view in that call (the stock turning off mid-fade at 1.25 s, a fault at the activation), and the next step must end the line with the view destroyed, the stock handed back and the cause logged once; no step may reach the view after.");
    }

    // An activation of a bind that box or change refuses logs reason alone; a second activation of the bind logs the latch.
    private static bool Refused(Box box, Action<Fixture> change, string reason)
    {
        var fixture = new Fixture();
        ImmersiveBootLinePresenter presenter = fixture.Presenter(box);
        presenter.Bind(fixture.SystemsOnline.transform);
        change?.Invoke(fixture);
        presenter.Activated(ActivatedAt);
        presenter.Activated(ActivatedAt + 1f);
        return !presenter.Drawn && fixture.Clean() && box.Log.Count == 2 && box.Log[0] == reason
            && box.Log[1] == "[Y4NGZUI] Immersive boot line not drawn: the line already ended for this bind.";
    }

    // A line drawn at the activation and stepped 0.25 s on, then ended twice by end: the one line the ends add names cause and
    // the last step's time.
    private static bool EndLogs(Action<ImmersiveBootLinePresenter, Box> end, string cause)
    {
        var fixture = new Fixture();
        var box = new Box();
        ImmersiveBootLinePresenter presenter = fixture.Presenter(box);
        presenter.Bind(fixture.SystemsOnline.transform);
        presenter.Activated(ActivatedAt);
        presenter.Tick(ActivatedAt + 0.25f);
        end(presenter, box);
        end(presenter, box);
        return !presenter.Drawn && box.Disposed == 1 && fixture.Clean() && box.Log.Count == 2
            && box.Log[1] == "[Y4NGZUI] Immersive boot line ended (" + cause + "); last step 0.25 s after the activation.";
    }

    private static bool Held(GameObject node)
    {
        CanvasGroup group = node.GetComponent<CanvasGroup>();
        return group != null && HudSuppressionRegistry.IsSuppressed(group) && group.alpha == 0f;
    }

    // What the presenter is switched by, what its fake view was told and what the presenter and the driver logged.
    private sealed class Box
    {
        internal bool Draws = true;
        internal bool Loading;
        internal bool Open = true;
        internal bool Throw;
        internal bool InCallback; // inside the stock object's OnEnable or OnDisable, where Unity refuses DestroyImmediate
        internal int OpenCalls;
        internal int Steps;
        internal int Disposed;
        internal bool Destroyed;
        internal Transform OpenedOver;
        internal VisorBootLineModel LastModel;
        internal float LastT = float.NaN;
        internal float Alpha = float.NaN;
        internal readonly List<string> Log = new List<string>();
        internal readonly List<string> Warnings = new List<string>();
    }

    private sealed class FakeView : IVisorBootLineView
    {
        private readonly Box _box;

        internal FakeView(Box box)
        {
            _box = box;
        }

        public void Step(VisorBootLineModel model, float t)
        {
            _box.Steps++;
            _box.LastModel = model;
            _box.LastT = t;
            _box.Alpha = VisorBootLineModel.Level(t);
            if (_box.Throw)
                throw new InvalidOperationException("step failed");
        }

        public void Hide() => _box.Alpha = 0f;

        // As Unity's DestroyImmediate, refused inside the stock object's callbacks: the view stays on the glass at its alpha.
        public void Dispose()
        {
            _box.Disposed++;
            if (!_box.InCallback)
                _box.Destroyed = true;
        }
    }

    // IngamePlayerHUD > BottomMiddle > SystemsOnline (inactive, own group) > { Image (1), TipLeft1 (TMP, stock font) }.
    private sealed class Fixture
    {
        internal readonly GameObject SystemsOnline;
        internal readonly GameObject Frame;
        internal readonly GameObject TextObject;
        internal readonly Image FrameImage;
        internal readonly TextMeshProUGUI Text;
        internal readonly CanvasGroup FrameGroup;
        internal readonly Sprite FrameSprite = new Sprite();

        internal Fixture(bool frameGroup = false)
        {
            var hud = new GameObject("IngamePlayerHUD");
            var bottomMiddle = new GameObject("BottomMiddle");
            bottomMiddle.transform.SetParent(hud.transform, false);
            SystemsOnline = new GameObject("SystemsOnline");
            SystemsOnline.transform.SetParent(bottomMiddle.transform, false);
            SystemsOnline.AddComponent<CanvasGroup>();
            SystemsOnline.SetActive(false);

            Frame = new GameObject("Image (1)");
            Frame.transform.SetParent(SystemsOnline.transform, false);
            FrameImage = Frame.AddComponent<Image>();
            FrameImage.sprite = FrameSprite;
            if (frameGroup)
                FrameGroup = Frame.AddComponent<CanvasGroup>();

            TextObject = new GameObject("TipLeft1");
            TextObject.transform.SetParent(SystemsOnline.transform, false);
            Text = TextObject.AddComponent<TextMeshProUGUI>();
            Text.text = StockText;
            Text.color = StockColor;
            Text.alignment = TextAlignmentOptions.Left;
        }

        // No suppression left and no group added beside the stock text or its frame (a frame group the fixture gave stays).
        internal bool Clean() =>
            HudSuppressionRegistry.SuppressedGroupCount == 0 && TextObject.GetComponent<CanvasGroup>() == null
            && (FrameGroup != null ? Frame.GetComponent<CanvasGroup>() == FrameGroup : Frame.GetComponent<CanvasGroup>() == null);

        internal ImmersiveBootLinePresenter Presenter(Box box) =>
            new ImmersiveBootLinePresenter(() => box.Draws, () => box.Loading, stock =>
            {
                box.OpenCalls++;
                box.OpenedOver = stock;
                return box.Open ? new FakeView(box) : null;
            }, Name, Version, box.Log.Add);

        // The driver over a new presenter of box, its warnings kept in box.
        internal ImmersiveBootDriver Driver(Box box, out ImmersiveBootLinePresenter presenter)
        {
            presenter = Presenter(box);
            return new ImmersiveBootDriver(presenter, box.Warnings.Add);
        }
    }
}
