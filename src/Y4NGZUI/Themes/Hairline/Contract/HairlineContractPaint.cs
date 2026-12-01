using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>What a card paint writes into the prefab: the header's colours and each check row's look.</summary>
    internal interface IHairlineCardCanvas
    {
        /// <summary>Hands over the per-frame callback <see cref="ListenToBeat"/> runs; called once, by the paint's constructor.</summary>
        void Bind(Action beat);

        /// <summary>The title tag's colour and the colour of the title text and icon drawn on it.</summary>
        void WriteHeader(Color tag, Color glyph);

        /// <summary>One check row's Box, Done and Text colour and its CanvasGroup alpha (row 0..3 the objectives, 4 the side).</summary>
        void WriteRow(int row, Color tint, float alpha);

        /// <summary>Runs the bound callback before every canvas render while <paramref name="on"/>.</summary>
        void ListenToBeat(bool on);
    }

    /// <summary>One check row's colour and group alpha.</summary>
    internal readonly struct HairlineRowLook
    {
        internal readonly Color Tint;
        internal readonly float Alpha;

        internal HairlineRowLook(Color tint, float alpha)
        {
            Tint = tint;
            Alpha = alpha;
        }
    }

    /// <summary>
    /// What Hairline's contract card paints on top of Core's prefab attachment, after every replay: the
    /// title tag and its glyph colours, each check row's rest look (Open, Done dimmed, Failed in the fault red) and the
    /// beat of a row that completes while it is shown (Accent for <see cref="BeatHoldSeconds"/>, then to the Done
    /// look over <see cref="BeatDimSeconds"/>). It writes through <see cref="IHairlineCardCanvas"/> only where a value
    /// changed, and has its callback run before canvas renders only while a beat runs.
    ///
    /// <para>A rebind (<c>rest</c>), a card shown for the first time and a row that was not shown at the previous
    /// replay paint the rest look only, so a hydrated Done row is dim, never orange. A state change or a deactivation
    /// ends a row's beat and paints its rest look at once.</para>
    ///
    /// <para>Engine-free apart from <see cref="Color"/> (the clock is injected), so <c>GlobalUiToggleRegression</c> runs it.</para>
    /// </summary>
    internal sealed class HairlineContractPaint : IHairlineCardPaint
    {
        internal const float BeatHoldSeconds = 0.3f;
        internal const float BeatDimSeconds = 0.3f;

        /// <summary>The prefab's checklist rows: the objectives, then the side row.</summary>
        internal const int RowCount = HudPrefabContract.ContractCardPath.ObjectiveCount + 1;

        private const int ObjectiveCount = HudPrefabContract.ContractCardPath.ObjectiveCount;

        /// <summary>The card's fault red: a failed row's text and brackets, and the title tag of a failed contract.</summary>
        internal static readonly Color Fault = new Color32(208, 38, 27, 255);

        private struct Row
        {
            internal bool Rendered;
            internal HudCheckState State;
            internal bool Beating;
            internal float StartedAt;
            internal bool Written;
            internal Color Tint;
            internal float Alpha;
        }

        private readonly IHairlineCardCanvas _canvas;
        private readonly Func<float> _clock;
        private readonly Row[] _rows = new Row[RowCount];
        private bool _headerWritten;
        private Color _tag;
        private Color _glyph;
        private bool _listening;
        private bool _disposed;

        internal HairlineContractPaint(IHairlineCardCanvas canvas, Func<float> clock)
        {
            _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _canvas.Bind(Advance);
        }

        /// <summary>A check row at rest: Open and Done in Ink (Done at the dim alpha), Failed in the fault red.</summary>
        internal static HairlineRowLook Rest(HudCheckState state)
        {
            switch (state)
            {
                case HudCheckState.Done:
                    return new HairlineRowLook(HairlineStyle.Ink, HairlineStyle.InkDim.a);
                case HudCheckState.Failed:
                    return new HairlineRowLook(Fault, 1f);
                default:
                    return new HairlineRowLook(HairlineStyle.Ink, 1f);
            }
        }

        /// <summary>A row's look <paramref name="seconds"/> after it completed: Accent, then linear to the Done look.</summary>
        internal static HairlineRowLook Beat(float seconds)
        {
            if (seconds < BeatHoldSeconds)
                return new HairlineRowLook(HairlineStyle.Accent, 1f);

            float u = (seconds - BeatHoldSeconds) / BeatDimSeconds;
            return new HairlineRowLook(Color.Lerp(HairlineStyle.Accent, HairlineStyle.Ink, u),
                Mathf.Lerp(1f, HairlineStyle.InkDim.a, u));
        }

        /// <summary>
        /// Paints <paramref name="state"/> (null: the empty card). <paramref name="rest"/>: no beat starts and a running
        /// one ends (a rebind).
        /// </summary>
        public void Paint(HudContractCardState state, bool rest)
        {
            if (_disposed)
                return;

            float now = _clock();
            List<HudCheckRow> objectives = state != null ? state.Objectives : null;
            bool failed = false;
            for (int i = 0; i < RowCount; i++)
            {
                bool active;
                HudCheckRow check = default;
                if (i < ObjectiveCount)
                {
                    active = objectives != null && i < objectives.Count;
                    if (active)
                        check = objectives[i];
                    failed |= check.State == HudCheckState.Failed;
                }
                else
                {
                    active = state != null && state.HasSide;
                    if (active)
                        check = state.Side;
                }

                ref Row row = ref _rows[i];
                bool beating = !rest && active && check.State == HudCheckState.Done
                    && (row.Beating || (row.Rendered && row.State == HudCheckState.Open));
                if (beating && !row.Beating)
                    row.StartedAt = now;
                row.Beating = beating;
                row.Rendered = active;
                row.State = check.State;
                WriteRow(i, ref row, now);
            }

            WriteHeader(failed);
            Listen(AnyBeating());
        }

        /// <summary>Contracted's reset to rest: every beat ends at its rest look and the next replay hydrates.</summary>
        public void Hide()
        {
            if (_disposed)
                return;

            float now = _clock();
            for (int i = 0; i < RowCount; i++)
            {
                ref Row row = ref _rows[i];
                row.Beating = false;
                row.Rendered = false;
                WriteRow(i, ref row, now);
            }

            Listen(false);
        }

        /// <summary>Ends every running beat at its rest look, releases the callback and stops writing.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            float now = _clock();
            for (int i = 0; i < RowCount; i++)
            {
                if (!_rows[i].Beating)
                    continue;
                _rows[i].Beating = false;
                WriteRow(i, ref _rows[i], now);
            }

            _disposed = true;
            Listen(false);
        }

        // The canvas callback: only rows beating move.
        private void Advance()
        {
            if (_disposed)
            {
                Listen(false);
                return;
            }

            float now = _clock();
            for (int i = 0; i < RowCount; i++)
            {
                if (_rows[i].Beating)
                    WriteRow(i, ref _rows[i], now);
            }

            Listen(AnyBeating());
        }

        private void WriteRow(int index, ref Row row, float now)
        {
            HairlineRowLook look;
            float seconds = now - row.StartedAt;
            if (row.Beating && seconds < BeatHoldSeconds + BeatDimSeconds)
            {
                look = Beat(seconds);
            }
            else
            {
                row.Beating = false;
                look = Rest(row.State);
            }

            if (row.Written && Same(row.Tint, look.Tint) && row.Alpha == look.Alpha)
                return;
            row.Written = true;
            row.Tint = look.Tint;
            row.Alpha = look.Alpha;
            _canvas.WriteRow(index, look.Tint, look.Alpha);
        }

        // The tag is Ink with black title and icon on it; a failed contract's tag is fault red with Ink on it.
        private void WriteHeader(bool failed)
        {
            Color tag = failed ? Fault : HairlineStyle.Ink;
            Color glyph = failed ? HairlineStyle.Ink : Color.black;
            if (_headerWritten && Same(_tag, tag) && Same(_glyph, glyph))
                return;
            _headerWritten = true;
            _tag = tag;
            _glyph = glyph;
            _canvas.WriteHeader(tag, glyph);
        }

        private bool AnyBeating()
        {
            for (int i = 0; i < RowCount; i++)
            {
                if (_rows[i].Beating)
                    return true;
            }
            return false;
        }

        private void Listen(bool on)
        {
            if (on == _listening)
                return;
            _listening = on;
            _canvas.ListenToBeat(on);
        }

        private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }
}
