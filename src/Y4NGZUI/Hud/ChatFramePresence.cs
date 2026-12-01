using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The alpha <c>ChatCoverage</c> hands a chat view other than Hairline's chat prefab (the Immersive frame chat)
    /// through <see cref="IHudChatView.SetAlpha"/> each frame: HUD opacity's factor for the stock chat
    /// (<see cref="HudOpacity.Apply(HUDElement, float)"/>) times its rest weight times how far no hold hides it, and 0
    /// while the stock chat object is inactive. The view draws its own levels, so vanilla's rest fade (0.13 and 0.2),
    /// <c>Chat idle opacity</c> and Idle Fade's Follow, Fade and Never never dim it. Only Idle Fade's Hide and Minimal
    /// rest it, each while the master is on and no chat mod owns the chat, through that mode's own state: Hide through
    /// the idle fade's weight for the chat (<see cref="HudIdleFade.Effective"/> of 1: 1 awake, 0 at rest, eased over
    /// Fade Seconds), Minimal through its hold (<see cref="ChatMinimalClock"/>) eased as vanilla's HUDManager eases
    /// the stock chat group toward Minimal's target, landing on it once within <see cref="Snap"/>. A hold of the stock
    /// chat group (one not a prefab theme's) eases its weight out over the fade time given, from the step after the one
    /// that first sees it, and back from the step that sees it let go. The view's glass draws under the gameplay HUD
    /// host's root, whose alpha carries the root's own hides, so the view takes the factor that leaves it as hidden as the
    /// more hiding of the two, the root or the hold, never their product; while the root is at 0, or was at the previous
    /// step, the hold's weight lands on its goal at once, unseen. So the view leaves and returns with the root whichever
    /// of the hold's tick and the root's first fade step comes first in a frame.
    /// Engine-free and allocation-free.
    /// </summary>
    internal struct ChatFramePresence
    {
        // HUDManager.Update's lerp rate of a stock element's group toward its target, which carries Minimal's fade.
        private const float StockLerpPerSecond = 10f;

        /// <summary>How near Minimal's eased weight must come to its goal to land on it.</summary>
        internal const float Snap = 0.001f;

        // How far a hold of the stock chat hides the view: 0 shown, 1 hidden.
        private float _hidden;
        // Minimal's eased weight: 1 shown, 0 at rest.
        private float _minimal;
        private bool _stepped;
        // Whether the root's alpha was 0 or less at the previous step.
        private bool _rootWasHidden;
        // Whether the previous step saw a hold.
        private bool _heldSeen;

        /// <summary>
        /// Whether Idle Fade's Chat = Hide rests the frame chat: chosen, with the master on, and the chat not owned by a
        /// chat mod (<paramref name="owner"/>, its third-party owner as <see cref="ChatMinimal.Applies(HudSurfaceOwner)"/>
        /// reads it for Minimal).
        /// </summary>
        internal static bool Hides(HudSurfaceOwner owner)
        {
            HudIdleMode mode = HudIdleFadeSettings.Chat?.Value ?? HudIdleMode.Follow;
            return mode == HudIdleMode.Hide && HudIdleFadeSettings.IdleDrives(mode) && owner.Kind != HudSurfaceOwnerKind.ThirdParty;
        }

        /// <summary>True while a hold's weight still hides the view at all.</summary>
        internal bool Hiding => _hidden > 0f;

        /// <summary>A new view: the next <see cref="Step"/> lands on its goals at once.</summary>
        internal void Reset()
        {
            _hidden = 0f;
            _minimal = 1f;
            _stepped = false;
            _rootWasHidden = false;
            _heldSeen = false;
        }

        /// <summary>
        /// One frame: eases the hold's weight toward hidden while <paramref name="stockHeld"/> (from the step after the
        /// one that first sees the hold), else toward shown, by <paramref name="deltaSeconds"/> over
        /// <paramref name="fadeSeconds"/> (at once without a fade, on the first step, or while
        /// <paramref name="rootAlpha"/> is 0 or less now or was at the previous step), takes the rest
        /// weight of Minimal while <paramref name="minimal"/> (toward <paramref name="minimalShown"/>) or of Hide while
        /// <paramref name="hide"/>, and returns the view's alpha for the stock chat element <paramref name="chat"/>, 0
        /// while its object is not <paramref name="active"/>. The hold's factor f makes <paramref name="rootAlpha"/> × f
        /// the lower of the root's alpha and the hold's 1 − weight.
        /// </summary>
        internal float Step(HUDElement chat, bool active, bool stockHeld, float rootAlpha, bool minimal, bool minimalShown,
            bool hide, float deltaSeconds, float fadeSeconds)
        {
            float delta = deltaSeconds > 0f ? deltaSeconds : 0f;
            float goal = stockHeld ? 1f : 0f;
            float shown = minimalShown ? 1f : 0f;
            bool unseen = rootAlpha <= 0f || _rootWasHidden;
            bool begun = stockHeld && !_heldSeen;
            _rootWasHidden = rootAlpha <= 0f;
            _heldSeen = stockHeld;
            if (!_stepped || unseen || !(fadeSeconds > 0f))
                _hidden = goal;
            else if (!begun)
                _hidden = _hidden < goal ? Math.Min(goal, _hidden + delta / fadeSeconds) : Math.Max(goal, _hidden - delta / fadeSeconds);
            if (!minimal)
                _minimal = 1f;
            else if (!_stepped)
                _minimal = shown;
            else if (_minimal != shown)
            {
                _minimal += (shown - _minimal) * Math.Min(1f, StockLerpPerSecond * delta);
                if (Math.Abs(shown - _minimal) < Snap)
                    _minimal = shown;
            }
            _stepped = true;

            float rest = minimal ? _minimal : hide ? HudIdleFade.Effective(chat, 1f) : 1f;
            float open = 1f - _hidden;
            float held = rootAlpha <= 0f || rootAlpha >= 1f ? open : Math.Min(1f, open / rootAlpha);
            return active ? HudOpacity.Apply(chat, held * rest) : 0f;
        }
    }
}
