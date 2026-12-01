using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 S10: what the card reader asks of the card's alpha hand-off (<c>HairlineContractCardLift</c> in the
    /// game): re-asserted on every refresh, handed back before the prefab goes.
    /// </summary>
    internal interface IHairlineCardLift
    {
        void Reapply();

        void Release();
    }

    /// <summary>
    /// What the card reader asks of the card's paint (<c>HairlineContractPaint</c> over the prefab's nodes in
    /// the game): handed the state after every replay, told when Contracted resets the card, disposed before the prefab goes.
    /// </summary>
    internal interface IHairlineCardPaint : IDisposable
    {
        /// <summary>Paints <paramref name="state"/> (null: the empty card); <paramref name="rest"/>: rest looks only, no beat.</summary>
        void Paint(HudContractCardState state, bool rest);

        /// <summary>Contracted's reset to rest: beats end and the next paint hydrates.</summary>
        void Hide();
    }

    /// <summary>
    /// #1523 S10: Hairline's hold on Contracted's <c>ContractCard</c>: Core's ContractCard prefab attachment, which
    /// draws the card, plus what Core leaves to the theme. It reads Contracted's
    /// <see cref="IHudContractCardSource"/> into the prefab (<see cref="Replay"/>: on every bind, rebind and
    /// <see cref="IHudSurfaceSource.Changed"/>), offers the prefab's <c>BeltDock</c> to Hairline's belt
    /// (<see cref="HairlineBeltDockRegistry{TNode}"/>) and keeps the card's alpha hand-off
    /// (<see cref="IHairlineCardLift"/>), then hands each published state to the card's paint (<see cref="IHairlineCardPaint"/>).
    /// Motion and stock refreshes go straight to Core's attachment.
    ///
    /// <para><b>Icon.</b> #1523 wave 1: Contracted names its contract icon (<see cref="HudContractCardState.IconName"/>);
    /// the reader resolves that name from Hairline's own sprites, once per name (a miss is remembered too), and
    /// forgets it on dispose.</para>
    ///
    /// <para><b>Dispose.</b> Unsubscribes, sends the belt home (its stock parent and sibling index), hands the
    /// alpha back, lets the paint go (its beat callback unsubscribed), then disposes Core's attachment, so Core's own
    /// dock hand-back never has anything to return.</para>
    ///
    /// <para><b>View.</b> Contracted sizes its card with <see cref="PreferredHeight"/> and follows a provisional
    /// one (<see cref="HeightIsProvisional"/>, #1523 W8-2); the data setters are the source's to drive, so a direct
    /// call is refused (the next replay would overwrite it anyway).
    /// Engine-free apart from <c>Transform</c> and <c>Sprite</c>, so <c>GlobalUiToggleRegression</c> runs it.</para>
    /// </summary>
    internal sealed class HairlineContractCardReader : HudSurfaceAttachment, IHudContractCardView
    {
        private const string SetterRefused = "Hairline's contract card reads its data from the slot's IHudContractCardSource.";

        private static readonly HudContractCardState Empty = new HudContractCardState();

        private readonly HudSurfaceAttachment _inner;
        private readonly IHudContractCardView _view;
        private readonly Transform _card;
        private readonly HairlineBeltDockRegistry<Transform> _docks;
        private readonly IHairlineCardLift _lift;
        private readonly IHairlineCardPaint _paint;
        private readonly Func<string, Sprite> _sprites;
        private IHudContractCardSource _source;
        // The last icon name resolved and what it resolved to (null for a miss); null name: nothing resolved yet.
        private string _iconName;
        private Sprite _icon;
        private bool _disposed;

        /// <summary>
        /// Wraps <paramref name="inner"/> (an <see cref="IHudContractCardView"/>) on <paramref name="card"/> and offers
        /// its dock; <paramref name="sprites"/> resolves a theme sprite name (null: no named icon).
        /// </summary>
        internal HairlineContractCardReader(HudSurfaceAttachment inner, Transform card,
            HairlineBeltDockRegistry<Transform> docks, IHairlineCardLift lift, Func<string, Sprite> sprites,
            IHairlineCardPaint paint = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _view = inner as IHudContractCardView
                ?? throw new ArgumentException("The contract card attachment must be an IHudContractCardView.", nameof(inner));
            _card = card;
            _docks = docks ?? throw new ArgumentNullException(nameof(docks));
            _lift = lift;
            _sprites = sprites;
            _paint = paint;
            _docks.Offer(_card, _view.BeltDock);
        }

        /// <summary>
        /// Forwards every cue but <see cref="HudMotionCue.Hide"/>. Contracted plays Hide on every hide, at the start of
        /// each arrival and in <c>ShowResult</c> to mean "reset to rest"; its own <c>Y4NGZ_ContractHud</c> group does
        /// the real fade. The prefab's Hide clip would leave every graphic at 0 for the result card that follows, so the
        /// paint alone is told: it ends its beats.
        /// </summary>
        public override float Play(HudMotionCue cue)
        {
            if (_disposed)
                return 0f;
            if (cue != HudMotionCue.Hide)
                return _inner.Play(cue);
            _paint?.Hide();
            return 0f;
        }

        /// <summary>Core re-asserts its stock claim; the alpha hand-off and the dock are offered again (both idempotent).</summary>
        public override void Refresh()
        {
            if (_disposed)
                return;
            _inner.Refresh();
            if (_lift != null)
                _lift.Reapply();
            _docks.Offer(_card, _view.BeltDock);
        }

        /// <summary>Follows <paramref name="source"/> when it is a card source (anything else reads as none) and replays it.</summary>
        public override void BindSource(IHudSurfaceSource source)
        {
            if (_disposed)
                return;
            var next = source as IHudContractCardSource;
            if (!ReferenceEquals(next, _source))
            {
                if (_source != null)
                    _source.Changed -= OnSourceChanged;
                _source = next;
                if (_source != null)
                    _source.Changed += OnSourceChanged;
            }
            // #1523: every rebind hydrates the card, rather than completing the previous source's open rows.
            _inner.BindSource(source);
            Read(rest: true);
        }

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _iconName = null;
            _icon = null;
            if (_source != null)
            {
                _source.Changed -= OnSourceChanged;
                _source = null;
            }

            try
            {
                _docks.Withdraw(_card);
            }
            finally
            {
                try
                {
                    if (_lift != null)
                        _lift.Release();
                }
                finally
                {
                    try
                    {
                        _paint?.Dispose();
                    }
                    finally
                    {
                        _inner.Dispose();
                    }
                }
            }
        }

        public RectTransform BeltDock => _disposed ? null : _view.BeltDock;

        public float PreferredHeight => _disposed ? 0f : _view.PreferredHeight;

        public bool HeightIsProvisional => !_disposed && _view.HeightIsProvisional;

        public void PlayIntro() => Play(HudMotionCue.Intro);

        public void PlayHide() => Play(HudMotionCue.Hide);

        void IHudContractCardView.SetTitle(string text, Sprite icon) => throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetObjective(int index, string text, HudCheckState state, bool active) =>
            throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetSide(string text, HudCheckState state, bool active) =>
            throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetSideVisibleCharacters(int count) => throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetFault(string text, bool active) => throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetResult(string text, bool active) => throw new NotSupportedException(SetterRefused);

        void IHudContractCardView.SetBeltShown(bool shown) => throw new NotSupportedException(SetterRefused);

        private void OnSourceChanged() => Read(rest: false);

        private void Read(bool rest)
        {
            if (_disposed)
                return;
            HudContractCardState state = _source != null ? _source.Current : null;
            Replay(_view, state, NamedIcon(state != null ? state.IconName : null));
            _paint?.Paint(state, rest);
        }

        // The sprite Hairline's catalog holds for name, looked up once per name; a miss stays null until the name changes.
        private Sprite NamedIcon(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            if (!string.Equals(name, _iconName, StringComparison.Ordinal))
            {
                _iconName = name;
                _icon = _sprites != null ? _sprites(name) : null;
            }
            return _icon;
        }

        /// <summary>
        /// Writes <paramref name="state"/> (null: the empty card) into <paramref name="view"/>: the title with the
        /// state's own icon, else <paramref name="namedIcon"/> (its <see cref="HudContractCardState.IconName"/> resolved
        /// by the theme), the first four rows with the rest inactive, the OPTIONAL row while it exists with its visible
        /// character count (#1523 W7-2: Contracted's reveal typing it in; a rebind or rebuild mid-reveal keeps the count),
        /// the battery and result rows while they have text, and the belt dock while the belt has text (Contracted's
        /// belt is shown exactly then). The one place each setter is called; the view writes only what changed.
        /// </summary>
        internal static void Replay(IHudContractCardView view, HudContractCardState state, Sprite namedIcon)
        {
            if (state == null)
                state = Empty;
            view.SetTitle(state.Title, state.Icon != null ? state.Icon : namedIcon);

            List<HudCheckRow> rows = state.Objectives;
            for (int i = 0; i < HudPrefabContract.ContractCardPath.ObjectiveCount; i++)
            {
                bool active = i < rows.Count;
                HudCheckRow row = active ? rows[i] : default;
                view.SetObjective(i, row.Text, row.State, active);
            }

            HudCheckRow side = state.HasSide ? state.Side : default;
            view.SetSide(side.Text, side.State, state.HasSide);
            view.SetSideVisibleCharacters(state.SideVisibleCharacters);
            view.SetFault(state.Fault, !string.IsNullOrEmpty(state.Fault));
            view.SetResult(state.Result, !string.IsNullOrEmpty(state.Result));
            view.SetBeltShown(!string.IsNullOrEmpty(state.BeltText));
        }
    }
}
