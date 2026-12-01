using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631: the gate term that hid the gameplay layers, in the order <see cref="GameplayUiVisibility"/>
    /// checks them. None until the layers are first hidden.
    /// </summary>
    internal enum GameplayUiHideReason
    {
        None = 0,
        Scene,
        HideHud,
        Terminal,
        Pause,
        CompetingModal,
        RoundEnd,

        /// <summary>#1882 (R2b): the Hide HUD key's toggle (<see cref="HudManualHideHold"/>), in both channels.</summary>
        ManualHide,

        /// <summary>The insanity HUD dropout's gone phase (<c>HudDropout</c>), in both channels; it switches at once.</summary>
        InsanityDropout,

        /// <summary>#1631 (SB1): the landing or takeoff window of <c>[Hide HUD] During Landing, Takeoff And Report</c>.</summary>
        ShipTransit,
    }

    /// <summary>
    /// #1631 (SB1): the alpha the gameplay HUD host's layers show while the gate opens or closes. A terminal, a
    /// competing modal, the round-end presentation and the landing/takeoff window fade over the transition; the
    /// pause menu, vanilla's own HUD hide and a scene change switch at once, in both directions. Each step moves
    /// the alpha toward its target by its share of the time left, so a reversal turns around from wherever the
    /// alpha is instead of jumping. #1560 (U2): the turret focus dim runs on the same steps toward its floor
    /// (<see cref="Retarget(float, float)"/>). Plain C#, stepped with an explicit unscaled delta.
    /// </summary>
    internal sealed class GameplayUiTransitionFade
    {
        // With this little time left a step lands the fade, so float drift never leaves a sliver running.
        private const float SettleSeconds = 1e-4f;

        private float _target = 1f;
        private float _remaining;

        /// <summary>The alpha to show now.</summary>
        internal float Alpha { get; private set; } = 1f;

        /// <summary>True while a fade still has time left.</summary>
        internal bool Running => _remaining > 0f;

        /// <summary>#1882 (R2b): the Hide HUD key's fade, both ways, whatever the transition time.</summary>
        internal const float ManualHideSeconds = 0.15f;

        /// <summary>
        /// How long a hide or show for <paramref name="reason"/> takes: <paramref name="transitionSeconds"/> for the
        /// terminal, a competing modal, the round-end presentation and the landing/takeoff window;
        /// <see cref="ManualHideSeconds"/> for the Hide HUD key; 0 otherwise, the insanity HUD dropout included.
        /// </summary>
        internal static float SecondsFor(GameplayUiHideReason reason, float transitionSeconds)
        {
            switch (reason)
            {
                case GameplayUiHideReason.Terminal:
                case GameplayUiHideReason.CompetingModal:
                case GameplayUiHideReason.RoundEnd:
                case GameplayUiHideReason.ShipTransit:
                    return transitionSeconds;
                case GameplayUiHideReason.ManualHide:
                    return ManualHideSeconds;
                default:
                    return 0f;
            }
        }

        /// <summary>Shows or hides at once, ending any fade.</summary>
        internal void Snap(bool visible) => Snap(visible ? 1f : 0f);

        /// <summary>#1560 (U2): shows <paramref name="alpha"/> at once, ending any fade.</summary>
        internal void Snap(float alpha)
        {
            _target = alpha;
            Alpha = alpha;
            _remaining = 0f;
        }

        /// <summary>
        /// Heads for shown or hidden over <paramref name="seconds"/> from the current alpha. A fade already heading
        /// there keeps its time; 0, a negative, NaN or infinite value snaps.
        /// </summary>
        internal void Retarget(bool visible, float seconds) => Retarget(visible ? 1f : 0f, seconds);

        /// <summary>
        /// #1560 (U2): <see cref="Retarget(bool, float)"/> toward any <paramref name="target"/> alpha, as the turret
        /// focus dim's floor.
        /// </summary>
        internal void Retarget(float target, float seconds)
        {
            if (!(seconds > 0f) || float.IsInfinity(seconds))
            {
                Snap(target);
                return;
            }

            if (target == _target)
                return;

            _target = target;
            _remaining = seconds;
        }

        /// <summary>Steps the fade by <paramref name="deltaSeconds"/> (unscaled) and returns the alpha.</summary>
        internal float Step(float deltaSeconds)
        {
            if (_remaining <= 0f)
                return Alpha;

            float delta = deltaSeconds > 0f ? deltaSeconds : 0f;
            if (delta >= _remaining - SettleSeconds)
            {
                Alpha = _target;
                _remaining = 0f;
            }
            else
            {
                Alpha += (_target - Alpha) * (delta / _remaining);
                _remaining -= delta;
            }

            return Alpha;
        }

        /// <summary>Lands a running fade where it was going, at once.</summary>
        internal void Land()
        {
            Alpha = _target;
            _remaining = 0f;
        }
    }

    /// <summary>
    /// #1631 (SB1): the overlay channel's publish rule, owned by <see cref="GameplayUiVisibility"/>, whose
    /// <c>PublishCurrentState</c> hands it every fresh answer: the layers' visibility and the term that last hid them.
    /// A flip, or any forced publish, goes out: <see cref="Publish"/> returns true for the visibility event and the Core
    /// signal, and <see cref="Changed"/> tells the gameplay HUD host where to head and how fast. While the layers stay
    /// hidden a change of term is no flip and returns false, yet still raises <see cref="Changed"/>: vanilla's HideHUD
    /// (a death) or the pause menu arriving during a competing modal's fade-out snaps that fade to 0, where a term that
    /// fades leaves it running. Plain C#; a publish allocates nothing.
    /// </summary>
    internal sealed class GameplayUiOverlayChannel
    {
        private bool _visible;
        private GameplayUiHideReason _reason;

        /// <summary>
        /// The layers' published visibility and how long getting there takes, in unscaled seconds
        /// (<see cref="GameplayUiTransitionFade.SecondsFor"/>; 0 switches at once).
        /// </summary>
        internal event Action<bool, float> Changed;

        /// <summary>Takes <paramref name="visible"/> and <paramref name="reason"/> as published, raising nothing.</summary>
        internal void Seed(bool visible, GameplayUiHideReason reason)
        {
            _visible = visible;
            _reason = reason;
        }

        /// <summary>
        /// Publishes a fresh answer. <paramref name="reason"/> is the term that last hid the layers, kept while they
        /// show; <paramref name="transitionSeconds"/> is <c>[Idle Fade] Transition Seconds</c>. True when the visibility
        /// itself goes out: a flip, or <paramref name="force"/>.
        /// </summary>
        internal bool Publish(bool visible, GameplayUiHideReason reason, float transitionSeconds, bool force)
        {
            bool published = force || visible != _visible;
            if (!published && (visible || reason == _reason))
                return false;

            _visible = visible;
            _reason = reason;
            Action<bool, float> handlers = Changed;
            if (handlers != null)
            {
                try
                {
                    handlers(visible, GameplayUiTransitionFade.SecondsFor(reason, transitionSeconds));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Y4NGZUI] Gameplay UI transition listener failed: {e.Message}");
                }
            }

            return published;
        }

        /// <summary>Drops every listener: the gate's teardown, as for its public events.</summary>
        internal void DropListeners() => Changed = null;
    }

    /// <summary>
    /// #1523 (P4): the overlay channel's publication as the planet info card's layer sees it: the same gate with the
    /// landing/takeoff window (<see cref="GameplayUiHideReason.ShipTransit"/>) left out, because vanilla plays that card
    /// in exactly that window. Ship transit is the gate's last term, so a publish naming it means every other term is
    /// open and the card layer shows; every other term, the pause menu and vanilla's HideHUD included, hides it on the
    /// same rules as the host root (<see cref="GameplayUiTransitionFade.SecondsFor"/>). Plain C#; a publish allocates nothing.
    /// </summary>
    internal sealed class GameplayUiCardChannel
    {
        private GameplayUiHideReason _reason;

        /// <summary>What the card layer's <see cref="GameplayUiRootFade"/> follows.</summary>
        internal GameplayUiOverlayChannel Channel { get; } = new GameplayUiOverlayChannel();

        /// <summary>Takes the overlay channel's seed (<paramref name="visible"/>, <paramref name="reason"/>) as published, raising nothing.</summary>
        internal void Seed(bool visible, GameplayUiHideReason reason)
        {
            _reason = WithoutShipTransit(reason);
            Channel.Seed(visible || reason == GameplayUiHideReason.ShipTransit, _reason);
        }

        /// <summary>Publishes the overlay channel's fresh answer, same arguments, to the card layer.</summary>
        internal bool Publish(bool visible, GameplayUiHideReason reason, float transitionSeconds, bool force)
        {
            _reason = WithoutShipTransit(reason, _reason);
            return Channel.Publish(visible || reason == GameplayUiHideReason.ShipTransit, _reason, transitionSeconds, force);
        }

        /// <summary>Drops every listener: the gate's teardown.</summary>
        internal void DropListeners() => Channel.DropListeners();

        private static GameplayUiHideReason WithoutShipTransit(
            GameplayUiHideReason reason, GameplayUiHideReason kept = GameplayUiHideReason.None) =>
            reason == GameplayUiHideReason.ShipTransit ? kept : reason;
    }

    /// <summary>
    /// #1631 (SB1): the gameplay HUD host's root alpha through a gate transition, following
    /// <see cref="GameplayUiOverlayChannel.Changed"/> from construction to <see cref="Detach"/>. The root is no HUD
    /// element, so a <see cref="HudSuppressionRegistry"/> holder (Monitor Takeover claims every group on the HUD canvas)
    /// snapshots its live alpha and hands exactly that back. A holder stays authoritative while it holds and while its
    /// release fades the root back: nothing is written then, though the fade keeps time. The first step after that puts
    /// the root on the fade's alpha when the hand-back left it elsewhere (a hold taken mid-fade snapshots the mid-fade
    /// alpha). Per frame the registry is read only while a fade runs or a write waits; nothing allocates after construction.
    /// <para>#1560 (U2): the turret focus dim (<see cref="SetDim"/>) is a second fade, from 1 toward a floor, multiplied
    /// into the gate's alpha and written under the same holder rule: undimming hands the root back to whatever the gate
    /// shows, and a dim under a closed gate stays at 0. A null channel follows no gate: the root stays at the
    /// constructor's visibility and only the dim moves it (the combat reticle, whose gate is its own SetActive).</para>
    /// <para>#1560 (U2): a group that sets <c>ignoreParentGroups</c> to escape its parent's dim (the host's ControlTips
    /// prefab group under the root) passes that parent as <c>ignoredParent</c>, and still honours the parent's registry
    /// holders: while one holds the parent or fades it back (Lethal CCTV's focus holds the host root and none of its
    /// descendants), the group shows the parent's live alpha, as it did through the parent. Such a fade reads the
    /// registry once per idle step to notice a hold taken on the parent.</para>
    /// </summary>
    internal sealed class GameplayUiRootFade
    {
        private readonly CanvasGroup _root;
        private readonly GameplayUiOverlayChannel _channel;
        private readonly GameplayUiTransitionFade _fade = new GameplayUiTransitionFade();
        // #1560 (U2): 1 while undimmed, the floor while dimmed.
        private readonly GameplayUiTransitionFade _dim = new GameplayUiTransitionFade();
        // #1560 (U2): the parent CanvasGroup this group ignores, whose registry holders it mirrors; null for none.
        private readonly CanvasGroup _ignoredParent;
        private bool _waiting;
        private bool _mirroring;

        /// <summary>
        /// Shows <paramref name="visible"/> at once, since only a transition it witnesses fades, undimmed, and follows
        /// <paramref name="channel"/> (when not null) from here. The root never takes input. #1560 (U2):
        /// <paramref name="ignoredParent"/>, when set, is the parent group <paramref name="root"/> ignores, whose registry
        /// holders it still follows.
        /// </summary>
        internal GameplayUiRootFade(CanvasGroup root, GameplayUiOverlayChannel channel, bool visible,
            CanvasGroup ignoredParent = null)
        {
            _root = root;
            _channel = channel;
            _ignoredParent = ignoredParent;
            if (root != null)
            {
                root.interactable = false;
                root.blocksRaycasts = false;
            }

            _fade.Snap(visible);
            Apply();
            if (channel != null)
                channel.Changed += Follow;
        }

        /// <summary>The alpha the root shows whenever no holder has it: the gate's alpha times the dim's.</summary>
        internal float Alpha => _fade.Alpha * _dim.Alpha;

        /// <summary>
        /// True while a fade or the dim runs, a write waits for the holders to let go, or the root mirrors a holder of
        /// its ignored parent.
        /// </summary>
        internal bool Running => _fade.Running || _dim.Running || _waiting || _mirroring;

        /// <summary>Steps the fades by <paramref name="deltaSeconds"/> (unscaled) and writes the root unless held; idle otherwise.</summary>
        internal void Step(float deltaSeconds)
        {
            if (!Running && !IgnoredParentHeld())
                return;

            _fade.Step(deltaSeconds);
            _dim.Step(deltaSeconds);
            Apply();
        }

        /// <summary>Lands a fade or dim in flight where it was going, at once: the plugin's teardown.</summary>
        internal void Land()
        {
            _fade.Land();
            _dim.Land();
            Apply();
        }

        /// <summary>
        /// #1560 (U2): dims the root toward <paramref name="floor"/> (clamped to 0..1; NaN is 0) or undims it over
        /// <paramref name="seconds"/> (unscaled; 0, a negative, NaN or infinite value switches at once), on top of the
        /// gate. A reversal turns around from the current dim and a repeat keeps its time, as the gate's fade does.
        /// </summary>
        internal void SetDim(bool dimmed, float floor, float seconds)
        {
            _dim.Retarget(dimmed ? DimFloor(floor) : 1f, seconds);
            Apply();
        }

        /// <summary>Stops following the channel: the host's teardown.</summary>
        internal void Detach()
        {
            if (_channel != null)
                _channel.Changed -= Follow;
        }

        private void Follow(bool visible, float seconds)
        {
            _fade.Retarget(visible, seconds);
            Apply();
        }

        private void Apply()
        {
            if (_root == null)
            {
                _waiting = false;
                _mirroring = false;
                return;
            }

            if (HudSuppressionRegistry.IsSuppressed(_root) || HudSuppressionRegistry.IsFadingIn(_root))
            {
                _waiting = true;
                return;
            }

            _waiting = false;
            _mirroring = IgnoredParentHeld();
            float alpha = _mirroring ? _ignoredParent.alpha : Alpha;
            if (_root.alpha != alpha)
                _root.alpha = alpha;
        }

        // #1560 (U2): a registry holder has the ignored parent, or its release is fading the parent back.
        private bool IgnoredParentHeld() =>
            _ignoredParent != null
            && (HudSuppressionRegistry.IsSuppressed(_ignoredParent) || HudSuppressionRegistry.IsFadingIn(_ignoredParent));

        private static float DimFloor(float floor) => floor > 0f ? (floor < 1f ? floor : 1f) : 0f;
    }
}
