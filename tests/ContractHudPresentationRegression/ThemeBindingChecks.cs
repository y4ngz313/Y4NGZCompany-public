using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// The contract card's and alert belt's binding to Core's theme-package registry
// (ContractHudThemeBinding), and the Vanilla card look, run against the real Core UITheme sources.
// Every message starts with its row id (V1-Kn:) so a failure names its row.
internal static class ThemeBindingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        BindingFollowsTheCardAndBeltRenderers(check);
        VanillaCardLookIgnoresTheEffectiveTheme(check);
        Reset();
    }

    private static void Reset()
    {
        HudThemePackages.ResetForTests();
        UiThemeState.ResetForTests();
    }

    private static void BindingFollowsTheCardAndBeltRenderers(Action<bool, string> check)
    {
        Reset();
        var cardRenderer = new RecordingRenderer();
        var beltRenderer = new RecordingRenderer();
        var package = new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, cardRenderer)
            .With(HudSurface.EscalationBelt, beltRenderer);
        var binding = new ContractHudThemeBinding();
        binding.Subscribe();
        var card = new Transform();
        var belt = new Transform();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        binding.BindCard(card);
        binding.BindBelt(belt);
        check(!binding.Card.IsThemed && !binding.Belt.IsThemed
            && cardRenderer.Attachments.Count == 0 && beltRenderer.Attachments.Count == 0,
            "V1-K1: while the requested theme has no package, the card and belt must stay Vanilla.");

        HudThemePackages.Register(package);
        check(binding.Card.IsThemed && binding.Belt.IsThemed
            && cardRenderer.Attachments.Count == 1 && ReferenceEquals(cardRenderer.Attachments[0].Root, card)
            && beltRenderer.Attachments.Count == 1 && ReferenceEquals(beltRenderer.Attachments[0].Root, belt),
            "V1-K1: an available package with ContractCard and EscalationBelt renderers must attach the card renderer to the card root and the belt renderer to the belt root.");

        // A shell rebuild in ContractHUDManager's order: release, build the shell, build its sections.
        binding.Unbind();
        check(!binding.Card.IsThemed && !binding.Belt.IsThemed
            && cardRenderer.Attachments[0].Disposals == 1 && beltRenderer.Attachments[0].Disposals == 1
            && (object)binding.Card.Root == null && (object)binding.Belt.Root == null,
            "V1-K1: releasing the shell must dispose both attachments once and unbind both views before the old views go.");
        var newCard = new Transform();
        var newBelt = new Transform();
        binding.BindCard(newCard);
        binding.BindBelt(newBelt);
        check(cardRenderer.Attachments.Count == 2 && ReferenceEquals(cardRenderer.Attachments[1].Root, newCard)
            && beltRenderer.Attachments.Count == 2 && ReferenceEquals(beltRenderer.Attachments[1].Root, newBelt)
            && cardRenderer.Attachments[0].Disposals == 1 && beltRenderer.Attachments[0].Disposals == 1,
            "V1-K1: a rebuilt shell must re-attach both renderers to the new card and belt roots.");
        check(cardRenderer.Attachments[1].Refreshes == 1 && beltRenderer.Attachments[1].Refreshes == 0,
            "V1-K1: binding the rebuilt belt must refresh the card's attachment once, for the sections now under it.");

        binding.RefreshLayout();
        binding.RefreshBelt();
        check(cardRenderer.Attachments[1].Refreshes == 2 && beltRenderer.Attachments[1].Refreshes == 2,
            "V1-K1: a finished relayout must refresh both attachments, and a belt content change only the belt's.");

        HudThemePackages.Unregister(package);
        check(!binding.Card.IsThemed && !binding.Belt.IsThemed
            && cardRenderer.Attachments[1].Disposals == 1 && beltRenderer.Attachments[1].Disposals == 1
            && ReferenceEquals(binding.Card.Root, newCard) && ReferenceEquals(binding.Belt.Root, newBelt),
            "V1-K1: unregistering the package must dispose both attachments once, restoring Vanilla, and keep both views bound.");

        HudThemePackages.Register(package);
        binding.Unsubscribe();
        check(cardRenderer.Attachments.Count == 3 && cardRenderer.Attachments[2].Disposals == 1
            && beltRenderer.Attachments.Count == 3 && beltRenderer.Attachments[2].Disposals == 1
            && (object)binding.Card.Root == null && (object)binding.Belt.Root == null,
            "V1-K1: teardown must dispose both attachments and unbind both views.");

        HudThemePackages.Unregister(package);
        binding.BindCard(new Transform());
        HudThemePackages.Register(package);
        check(!binding.Card.IsThemed && cardRenderer.Attachments.Count == 3,
            "V1-K1: after teardown a package change must not reach the binding.");
        binding.Card.Unbind();

        // A theme change after the card and belt roots were destroyed (a scene change takes them with the HUD).
        Reset();
        var deadCard = new RecordingRenderer();
        var deadBelt = new RecordingRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline)
            .With(HudSurface.ContractCard, deadCard)
            .With(HudSurface.EscalationBelt, deadBelt));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var destroyed = new ContractHudThemeBinding();
        destroyed.Subscribe();
        var doomedCard = new Transform();
        var doomedBelt = new Transform();
        destroyed.BindCard(doomedCard);
        destroyed.BindBelt(doomedBelt);
        Transform.DestroyImmediate(doomedCard);
        Transform.DestroyImmediate(doomedBelt);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(deadCard.Attachments.Count == 1 && deadCard.Attachments[0].Disposals == 1
            && deadBelt.Attachments.Count == 1 && deadBelt.Attachments[0].Disposals == 1
            && !destroyed.Card.IsThemed && !destroyed.Belt.IsThemed
            && (object)destroyed.Card.Root == null && (object)destroyed.Belt.Root == null,
            "V1-K1: a theme change after the card and belt roots were destroyed must release both once and attach nothing until they are bound again.");
        var liveCard = new Transform();
        var liveBelt = new Transform();
        destroyed.BindCard(liveCard);
        destroyed.BindBelt(liveBelt);
        check(deadCard.Attachments.Count == 2 && ReferenceEquals(deadCard.Attachments[1].Root, liveCard)
            && deadBelt.Attachments.Count == 2 && ReferenceEquals(deadBelt.Attachments[1].Root, liveBelt),
            "V1-K1: after the destroyed roots were released, binding live card and belt roots must attach the renderers to them.");
        destroyed.Unsubscribe();
    }

    private static void VanillaCardLookIgnoresTheEffectiveTheme(Action<bool, string> check)
    {
        Reset();
        ContractHudCardLook before = ContractHudSkinPolicy.CardLook;

        var clock = new RecordingRenderer();
        HudThemePackages.Register(new CardThemePackage(HudTheme.Hairline).With(HudSurface.Clock, clock));
        var binding = new ContractHudThemeBinding();
        binding.Subscribe();
        binding.BindCard(new Transform());
        binding.BindBelt(new Transform());
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(UiThemeState.CurrentHudTheme == HudTheme.Hairline && UiThemeState.Skin != null
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), clock),
            "V1-K2: precondition: Hairline must be effective, with a non-null skin published (H6: Hairline reads the Vanilla row).");

        ContractHudCardLook after = ContractHudSkinPolicy.CardLook;
        check(SameLook(after, before)
            && after.TextRole == ContractHudColorRole.HudAccent && after.DimRole == ContractHudColorRole.AccentDim
            && after.EmphasisRole == ContractHudColorRole.HudAccent && after.FrameRole == ContractHudColorRole.HudFrame
            && after.BeltFrameRole == ContractHudColorRole.HudFrame,
            "V1-K2: a Hairline theme whose package has no ContractCard renderer must leave the Vanilla card look unchanged.");
        check(!binding.Card.IsThemed && !binding.Belt.IsThemed && clock.Attachments.Count == 0,
            "V1-K2: a package with no ContractCard or EscalationBelt renderer must leave the card and belt to Contracted's own drawing.");
        binding.Unsubscribe();
    }

    private static bool SameLook(in ContractHudCardLook a, in ContractHudCardLook b)
        => a.TextRole == b.TextRole && a.DimRole == b.DimRole && a.EmphasisRole == b.EmphasisRole
            && a.FrameRole == b.FrameRole && a.BeltFrameRole == b.BeltFrameRole;
}

// An always-available theme package with the renderers a row gives it.
internal sealed class CardThemePackage : HudThemePackage
{
    private readonly HudSurfaceRenderer[] _renderers = new HudSurfaceRenderer[HudSurfaces.Count];

    internal CardThemePackage(HudTheme theme) : base(theme, "Card stub") { }

    public override bool IsAvailable => true;

    internal CardThemePackage With(HudSurface surface, HudSurfaceRenderer renderer)
    {
        _renderers[(int)surface] = renderer;
        return this;
    }

    public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers[(int)surface];
}

internal sealed class RecordingRenderer : HudSurfaceRenderer
{
    private readonly string _name;
    private readonly List<string> _log;
    private readonly bool _prefabCard;

    // Without a log a renderer only counts; with one, each attach and dispose is appended by name. A
    // prefab card renderer attaches RecordingCardViews.
    internal RecordingRenderer(string name = null, List<string> log = null, bool prefabCard = false)
    {
        _name = name;
        _log = log;
        _prefabCard = prefabCard;
    }

    internal readonly List<RecordingAttachment> Attachments = new List<RecordingAttachment>();

    public override HudSurfaceAttachment Attach(Transform root)
    {
        _log?.Add(_name + " attach");
        var attachment = _prefabCard ? new RecordingCardView(root, _name, _log) : new RecordingAttachment(root, _name, _log);
        Attachments.Add(attachment);
        return attachment;
    }
}

internal class RecordingAttachment : HudSurfaceAttachment
{
    private readonly string _name;
    private readonly List<string> _log;

    internal RecordingAttachment(Transform root, string name, List<string> log)
    {
        Root = root;
        _name = name;
        _log = log;
    }

    internal Transform Root { get; }

    internal int Disposals { get; private set; }

    internal int Refreshes { get; private set; }

    // Every cue played, in order; Play answers PlaySeconds, or throws while PlayThrows.
    internal readonly List<HudMotionCue> Plays = new List<HudMotionCue>();

    internal float PlaySeconds { get; set; }

    internal bool PlayThrows { get; set; }

    public override float Play(HudMotionCue cue)
    {
        Plays.Add(cue);
        if (PlayThrows)
            throw new InvalidOperationException("stub theme failed to play " + cue);
        return PlaySeconds;
    }

    public override void Refresh()
    {
        Refreshes++;
        _log?.Add(_name + " refresh");
    }

    public override void Dispose()
    {
        Disposals++;
        _log?.Add(_name + " dispose");
    }
}

// A prefab card (Core's IHudContractCardView, as Hairline's reader is) that records its cues like
// any attachment; its setters write nothing.
internal sealed class RecordingCardView : RecordingAttachment, IHudContractCardView
{
    internal RecordingCardView(Transform root, string name, List<string> log) : base(root, name, log) { }

    public float PreferredHeight => 0f;
    public bool HeightIsProvisional => false;
    public RectTransform BeltDock => null;
    public void SetTitle(string text, Sprite icon) { }
    public void SetObjective(int index, string text, HudCheckState state, bool active) { }
    public void SetSide(string text, HudCheckState state, bool active) { }
    public void SetSideVisibleCharacters(int count) { }
    public void SetFault(string text, bool active) { }
    public void SetResult(string text, bool active) { }
    public void SetBeltShown(bool shown) { }
    public void PlayIntro() { }
    public void PlayHide() { }
}
