using System;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>#1631 (SB1): the Vanilla tooltip type's rules, shared by the live pose and its off-engine rows.</summary>
    internal static class VanillaTooltipPolicy
    {
        // Minimal's flat control-tip column, on the prompt stack's right margin and resting top.
        internal const float RightInset = 24f;
        internal const float RestingTop = 224f;
        internal const float LineWidth = 460f;
        internal const float LineHeight = 26f;
        internal const float LineSpacing = 27f;
        // #1523 (W8-A): Core's vanilla HUD text table, 24 px.
        internal const float FontSize = VanillaHudText.Large;

        /// <summary>
        /// The type that poses the stock lines: the chosen one only while the Vanilla theme draws and the stock
        /// HUD owns ControlTips. Under any other theme, or once Y4NGZUI or a third party owns ControlTips, the
        /// lines are not this pose's to touch.
        /// </summary>
        internal static VanillaTooltipType Effective(VanillaTooltipType chosen, HudTheme theme, HudSurfaceOwner owner) =>
            theme == HudTheme.Vanilla && owner.Kind == HudSurfaceOwnerKind.Stock
                ? chosen
                : VanillaTooltipType.Vanilla;

        /// <summary>
        /// Minimal's first row, in 1080-reference units from the top: right below the prompt stack's laid-out
        /// rows (<paramref name="stackBottom"/>; the stack's top when it is empty, 0 when it does not exist),
        /// never above the resting top or Contracted's reserved edge.
        /// </summary>
        internal static float MinimalTop(float reservedTop, float stackBottom) =>
            Math.Max(RestingTop, Math.Max(reservedTop, stackBottom));
    }

    /// <summary>
    /// #1631 (SB1): what a Vanilla tooltip pose writes. <see cref="VanillaTooltipPose{TLine,TState}"/> decides
    /// when; the live implementation decides how. A line passed in may be a destroyed Unity object: every
    /// write checks it first.
    /// </summary>
    internal interface IVanillaTooltipPoser<TLine, TState> where TLine : class
    {
        /// <summary>The line's authored state (rotation, rect, enabled), read before the first write.</summary>
        TState Capture(TLine line);

        /// <summary>Writes <paramref name="state"/> back onto the line.</summary>
        void Restore(TLine line, TState state);

        /// <summary>Poses the line for <paramref name="type"/> (never Vanilla); idempotent, reasserted every frame.</summary>
        void Pose(TLine line, VanillaTooltipType type);

        /// <summary>Builds Minimal's <paramref name="count"/> flat labels; false while their host does not exist.</summary>
        bool BuildLabels(int count);

        /// <summary>Destroys the labels <see cref="BuildLabels"/> built.</summary>
        void DestroyLabels();
    }

    /// <summary>
    /// #1631 (SB1): the ledger of the stock control-tip lines the Vanilla tooltip type poses. It snapshots every
    /// line before its first write, and any change of the type that applies first restores that snapshot and
    /// destroys Minimal's labels before the new pose goes on. New lines (a new HUDManager or lines array) drop the
    /// old snapshot without writing to the old lines. Engine-free: <c>GlobalUiToggleRegression</c> links it.
    /// </summary>
    internal sealed class VanillaTooltipPose<TLine, TState> where TLine : class
    {
        private readonly IVanillaTooltipPoser<TLine, TState> _poser;
        private object _hud;
        private TLine[] _lines;
        private TState[] _snapshot;
        private bool _labels;

        internal VanillaTooltipPose(IVanillaTooltipPoser<TLine, TState> poser)
        {
            _poser = poser ?? throw new ArgumentNullException(nameof(poser));
        }

        /// <summary>The type posing the lines now; Vanilla while nothing is written.</summary>
        internal VanillaTooltipType Applied { get; private set; }

        /// <summary>The lines the ledger follows; null while it follows none.</summary>
        internal TLine[] Lines => _lines;

        /// <summary>
        /// The ControlTips ownership step with this pose around it. A pose that stops applying hands every line
        /// back before <paramref name="themed"/> (the themed stock claim and view bind) runs, so the themed claim
        /// never records a posed line as stock; one that applies goes on after it, once the themed view let go.
        /// </summary>
        internal void Sync<TArg>(object hud, TLine[] lines, VanillaTooltipType effective, Action<TArg> themed, TArg arg)
        {
            if (effective == VanillaTooltipType.Vanilla)
                Sync(hud, lines, effective);
            themed(arg);
            if (effective != VanillaTooltipType.Vanilla)
                Sync(hud, lines, effective);
        }

        /// <summary>Follows <paramref name="lines"/> of <paramref name="hud"/> and poses them for <paramref name="effective"/>.</summary>
        internal void Sync(object hud, TLine[] lines, VanillaTooltipType effective)
        {
            if (!ReferenceEquals(hud, _hud) || !ReferenceEquals(lines, _lines))
            {
                Drop();
                _hud = hud;
                _lines = lines;
            }
            if (lines == null || lines.Length == 0)
                effective = VanillaTooltipType.Vanilla;
            if (effective == Applied)
                return;

            Restore();
            if (effective != VanillaTooltipType.Vanilla)
                Engage(effective);
        }

        /// <summary>Re-poses every line for the applied type, after anything else wrote it. Nothing under Vanilla.</summary>
        internal void Reassert()
        {
            if (Applied == VanillaTooltipType.Vanilla)
                return;
            for (int i = 0; i < _lines.Length; i++)
            {
                if (_lines[i] != null)
                    _poser.Pose(_lines[i], Applied);
            }
        }

        /// <summary>Hands every line its snapshot back and destroys the labels; keeps following the same lines.</summary>
        internal void Restore()
        {
            TState[] snapshot = _snapshot;
            _snapshot = null;
            Applied = VanillaTooltipType.Vanilla;
            if (snapshot != null)
            {
                for (int i = 0; i < _lines.Length; i++)
                {
                    if (_lines[i] != null)
                        _poser.Restore(_lines[i], snapshot[i]);
                }
            }
            DestroyLabels();
        }

        /// <summary>Teardown: <see cref="Restore"/>, then follows nothing.</summary>
        internal void Release()
        {
            Restore();
            _hud = null;
            _lines = null;
        }

        /// <summary>Forgets the lines without writing to them (they went with their HUD) and destroys the labels.</summary>
        private void Drop()
        {
            _snapshot = null;
            Applied = VanillaTooltipType.Vanilla;
            _hud = null;
            _lines = null;
            DestroyLabels();
        }

        private void Engage(VanillaTooltipType type)
        {
            // Minimal never hides a line it has nowhere to mirror; the next sync retries.
            if (type == VanillaTooltipType.Minimal)
            {
                _labels = _poser.BuildLabels(_lines.Length);
                if (!_labels)
                    return;
            }

            _snapshot = new TState[_lines.Length];
            for (int i = 0; i < _lines.Length; i++)
            {
                if (_lines[i] != null)
                    _snapshot[i] = _poser.Capture(_lines[i]);
            }
            Applied = type;
            Reassert();
        }

        private void DestroyLabels()
        {
            if (!_labels)
                return;
            _labels = false;
            _poser.DestroyLabels();
        }
    }
}
