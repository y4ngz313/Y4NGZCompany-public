using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Security;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    /// <summary>
    /// Draws vanilla's landing intro card through the theme's PlanetCard view while a <see cref="PlanetCardMount"/> holds
    /// the card (<see cref="Holds"/>): Hairline's prefab, or the Immersive frame's moon card, which takes the card layer's
    /// alpha every frame (<see cref="IVisorMoonCardView"/>). The stock card stays the timing and data source: its animator
    /// keeps running and vanilla keeps writing its texts (StartOfRound.cs:2900-2910); while a view is bound the card is
    /// parked out of sight in the mount (alpha 0, never deactivated) and handed back on every other path. The intro plays
    /// while the stock animator is in <c>PlanetIntro</c> or <c>PlanetIntro 0</c> before its clip ends: the controller has
    /// no exit transition, so each trigger toggles between the two and the state stays put afterwards. A new intro copies
    /// vanilla's texts and the security line into the view and plays Show; its end plays Hide. Client-local: it reads
    /// local HUD state only, so every peer follows its own card. Engine-light, so a regression row runs the real code.
    /// </summary>
    internal sealed class PlanetCardPresenter
    {
        // The stock card's risk caption (Site/HazardLevel), for a HUD without that node.
        private const string StockRiskCaption = "HAZARD LEVEL:";
        private static readonly int IntroState = Animator.StringToHash("PlanetIntro");
        private static readonly int IntroReplayState = Animator.StringToHash("PlanetIntro 0");

        private readonly HudSurfaceSlot _slot = new HudSurfaceSlot(HudSurface.PlanetCard);
        private readonly PlanetCardMount _mount;
        private readonly HUDManager _hud;
        // The card layer's group, which follows every hide term but ship transit; null reads as 1.
        private readonly CanvasGroup _layer;
        private readonly TMP_Text _riskCaption;
        // The intro state last seen playing (0: none), and the view its Show went to (null: none showing).
        private int _intro;
        private IHudPlanetCardView _cued;
        private readonly Action _refreshSecurity;
        private readonly Action<string> _securityCapabilityChanged;
        private IFacilitySecurityStatus _security;
        private bool _watchingSecurity;

        internal PlanetCardPresenter(PlanetCardMount mount, HUDManager hud, CanvasGroup layer)
        {
            _mount = mount;
            _hud = hud;
            _layer = layer;
            _refreshSecurity = RefreshSecurity;
            _securityCapabilityChanged = SecurityCapabilityChanged;
            Transform risk = hud != null && hud.planetRiskLevelText != null ? hud.planetRiskLevelText.transform.parent : null;
            Transform caption = risk != null ? risk.Find("HazardLevel") : null;
            _riskCaption = caption != null ? caption.GetComponent<TMP_Text>() : null;
        }

        /// <summary>
        /// Whether the controller holds the stock card under these Vitals and PlanetCard renderers: always, unless the
        /// Immersive frame draws the vitals and the theme hands out no PlanetCard renderer (the frame without its moon
        /// card), when the card stays vanilla's. Engine-free.
        /// </summary>
        internal static bool Holds(HudSurfaceRenderer vitals, HudSurfaceRenderer planetCard) =>
            planetCard != null || !(vitals is VisorFrameRenderer);

        /// <summary>
        /// Whether the held card shows under <c>[Elements] Show Planet Information</c> (<paramref name="setting"/>): the key
        /// is Hairline's; under Immersive the moon card is part of the theme and always shows. Engine-free.
        /// </summary>
        internal static bool Shows(bool setting) => setting || HudThemePackages.Active?.Theme == HudTheme.Immersive;

        /// <summary>
        /// One frame, after vanilla's coroutines and animators have run. Bound while <paramref name="show"/>
        /// (<see cref="Shows"/>), the mount holds the card and Y4NGZUI owns the surface; otherwise everything is handed
        /// back. While bound, the stock card is parked exactly while a view is attached, and a frame moon card takes the
        /// card layer's alpha once per call, after the cue.
        /// </summary>
        internal void Tick(bool show)
        {
            Transform card = _mount != null ? _mount.Card : null;
            if (!show || card == null || !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.PlanetCard))
            {
                Release();
                return;
            }

            if (ReferenceEquals(_slot.Root, card))
                _slot.SyncIfChanged();
            else
                _slot.Bind(card);

            var view = _slot.Attachment as IHudPlanetCardView;
            _mount.Park(view != null);
            int intro = PlayingIntro(_hud);
            if (view != null)
            {
                if (intro != 0 && (intro != _intro || !ReferenceEquals(view, _cued)))
                {
                    CopyTexts(view);
                    _cued = view;
                    WatchSecurity();
                    view.Play(HudMotionCue.Show);
                }
                else if (intro == 0 && ReferenceEquals(view, _cued))
                {
                    view.Play(HudMotionCue.Hide);
                    StopWatchingSecurity();
                    _cued = null;
                }

                if (view is IVisorMoonCardView moon)
                    moon.SetLayerAlpha(_layer != null ? _layer.alpha : 1f);
            }
            else
            {
                StopWatchingSecurity();
                _cued = null;
            }

            _intro = intro;
        }

        /// <summary>
        /// Disposes the theme's view (the prefab instance or the frame's moon card) and unparks the stock card, before the
        /// mount hands the card home: a theme switch, the setting turned off, a stand-down, the HUD destroyed. Idempotent
        /// and allocation-free.
        /// </summary>
        internal void Release()
        {
            StopWatchingSecurity();
            _slot.Unbind();
            _cued = null;
            _intro = 0;
            if (_mount != null)
                _mount.Park(false);
        }

        private void WatchSecurity()
        {
            if (!_watchingSecurity)
            {
                ModuleCapabilityRegistry.CapabilityRegistered += _securityCapabilityChanged;
                ModuleCapabilityRegistry.CapabilityUnregistered += _securityCapabilityChanged;
                _watchingSecurity = true;
            }
            SecurityCapabilityChanged(ModuleCapabilities.FacilitySecurity);
        }

        private void SecurityCapabilityChanged(string capability)
        {
            if (capability != ModuleCapabilities.FacilitySecurity)
                return;
            if (_security != null)
                _security.Changed -= _refreshSecurity;
            ModuleCapabilityRegistry.TryGet(ModuleCapabilities.FacilitySecurity, out _security);
            if (_security != null)
                _security.Changed += _refreshSecurity;
            RefreshSecurity();
        }

        private void RefreshSecurity()
        {
            if (_cued == null || PlayingIntro(_hud) == 0)
                return;
            string status = _security != null && _security.TryGetStatus(out bool known, out bool active) && known
                ? (active ? FacilitySecurityText.Active : FacilitySecurityText.Inactive) : string.Empty;
            _cued.SetSecurity(status);
        }

        private void StopWatchingSecurity()
        {
            if (!_watchingSecurity)
                return;
            ModuleCapabilityRegistry.CapabilityRegistered -= _securityCapabilityChanged;
            ModuleCapabilityRegistry.CapabilityUnregistered -= _securityCapabilityChanged;
            _watchingSecurity = false;
            if (_security != null)
                _security.Changed -= _refreshSecurity;
            _security = null;
        }

        /// <summary>
        /// The stock intro state while its clip runs; 0 at rest, after the clip, or with the card inactive. Also the
        /// idle fade's wake while the card plays (<see cref="HudIdleFade.Tick"/>). Client-local and allocation-free.
        /// </summary>
        internal static int PlayingIntro(HUDManager hud)
        {
            Animator animator = hud != null ? hud.planetIntroAnimator : null;
            if (animator == null || !animator.isActiveAndEnabled)
                return 0;

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            int hash = state.shortNameHash;
            return (hash == IntroState || hash == IntroReplayState) && state.normalizedTime < 1f ? hash : 0;
        }

        // Vanilla's own texts as it just wrote them: "CELESTIAL BODY: " + the moon's name (the week's name on a
        // challenge file) split at its caption, the description, its risk caption and the grade.
        private void CopyTexts(IHudPlanetCardView view)
        {
            string header = Text(_hud.planetInfoHeaderText);
            int colon = header.IndexOf(':');
            if (colon >= 0)
                view.SetHeader(header.Substring(0, colon + 1), header.Substring(colon + 1).Trim());
            else
                view.SetHeader(string.Empty, header.Trim());
            view.SetSummary(FacilitySecurityText.WithoutStatus(Text(_hud.planetInfoSummaryText)));
            view.SetRisk(_riskCaption != null ? Text(_riskCaption) : StockRiskCaption, Text(_hud.planetRiskLevelText));
        }

        private static string Text(TMP_Text text) => text != null ? text.text ?? string.Empty : string.Empty;
    }
}
