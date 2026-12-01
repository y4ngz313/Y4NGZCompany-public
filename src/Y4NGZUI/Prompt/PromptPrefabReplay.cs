using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): the prompt overlay's one write into a theme's ControlTips prefab
    /// (<see cref="IHudControlTipsView"/>), and the column rules it needs. The prefab's <c>Lines</c> column is
    /// never written: the overlay moves the prefab's parent down by its own column logic
    /// (<see cref="ColumnTop"/>), and it caps the composer's lines so the column never runs into a three-deep
    /// Tips notification stack (<see cref="RowBudget"/>: a line may wrap to more than one row, #1523 wave 1).
    /// Engine-free apart from <see cref="Vector2"/> and Mathf's clamp and smooth step, so <c>GlobalUiToggleRegression</c>
    /// links it (rows CT10, CT11, CT13, CT16).
    ///
    /// <para><b>Units.</b> The prefab's own canvas units (u): the vanilla 900 x 450 Expand canvas, whose 16:9
    /// box is 900 x 506.25 u, so 1 u = 2.1333 px at 1920x1080 (<c>UiThemesGroup2Author.cs</c> lines 16-17,
    /// 47-48). Distances run down from the box's top edge.</para>
    /// </summary>
    internal static class PromptPrefabReplay
    {
        /// <summary>The prefab's line rows, <c>Lines/Line0</c>..<c>Line11</c>.</summary>
        internal const int MaxLines = 12;

        /// <summary>The rows the column can hold: every line at the two rows its <c>Text</c> wraps to (#1523 wave 1).</summary>
        internal const int MaxRows = MaxLines * 2;

        /// <summary>The 16:9 box's height in u (<c>UiThemesGroup2Author.cs</c> line 47).</summary>
        internal const float AuthoredBoxHeight = 506.25f;

        private const float PxPerUnit = 1080f / AuthoredBoxHeight;

        /// <summary>
        /// The v6 row pitch, 14 u (29.87 px at 1080): rows stacked with no spacing in a top-down layout
        /// (<c>UiThemesGroup2Author.cs</c> lines 451, 455-460).
        /// </summary>
        internal const float LinePitch = 14f;

        /// <summary>
        /// <c>Lines</c>' top edge below the box top, 73.39 u (156.6 px): <c>Lines</c> is anchored and pivoted
        /// top-right with the first row's caps centred on vanilla's first row (147-196 px), so its top is that
        /// centre less half a pitch (<c>UiThemesGroup2Author.cs</c> lines 448-454). S9's author log measures
        /// <c>Line0</c> at 157-186 px (<c>1523-S9-hairline-group2-prefabs/logs/group2-author.log</c> line 1517).
        /// </summary>
        internal const float LinesTop = (147f + 196f) / 2f / PxPerUnit - LinePitch / 2f;

        /// <summary>
        /// A row's caps (ink) bottom below the row's top, 10.14 u: the caps are centred on the row
        /// (<c>PlaceInk</c> cap middle, <c>UiThemesGroup2Author.cs</c> line 471) and are 6.28 u tall, Plex Mono
        /// Light's 0.698 em cap (lines 64-65) at the Tips face's 9.0 size (<c>TipsFace</c>, line 77), so half a
        /// pitch plus half a cap.
        /// </summary>
        internal const float LineInkBottom = LinePitch / 2f + 0.698f * 9f / 2f;

        /// <summary>
        /// The ink top of a three-deep Tips stack above the box's bottom edge, 280.78 u. The Tips lane is
        /// bottom-anchored (<c>UiThemesGroup2Author.cs</c> lines 304-313), so this holds at every aspect; S9
        /// measured the stack's ink at 481 px in the 1080 px box (<c>g3-stack-1920x1080</c>,
        /// <c>docs/assets/31-ui-themes-bundle.md</c> "What the binder must know").
        /// </summary>
        internal const float TipsStackInkTopAboveBottom = AuthoredBoxHeight - 481f / PxPerUnit;

        /// <summary>
        /// The <c>Lines</c> column's top below the box top: the authored top, or lower while the shared
        /// top-right stack (Contracted's card at its measured height, its docked belt above it, and the ammo row)
        /// reserves more. <paramref name="reservedTop"/> is that reservation in 1080-reference units from the screen's
        /// top (0 for none), <paramref name="unitsPerReference"/> the canvas units in one reference unit, and
        /// <paramref name="boxTopInset"/> how far the box starts below the canvas's top (a letter-boxed box).
        /// </summary>
        internal static float ColumnTop(float reservedTop, float unitsPerReference, float boxTopInset) =>
            PromptPresentationPolicy.StackTop(LinesTop, reservedTop * unitsPerReference - boxTopInset);

        /// <summary>
        /// How many rows the column keeps when it starts <paramref name="columnTop"/> below the top of a box
        /// <paramref name="boxHeight"/> tall: row n, counted down the column through every shown line's wrapped rows
        /// at the line pitch, stays while its caps bottom is at or above the ink top of a three-deep Tips stack.
        /// 1..<see cref="MaxRows"/>: a column with no room (or no known top) still keeps one row.
        /// </summary>
        internal static int RowBudget(float columnTop, float boxHeight)
        {
            float room = boxHeight - TipsStackInkTopAboveBottom - columnTop - LineInkBottom;
            // Not a number keeps the first row, like no room at all.
            if (!(room >= 0f))
                return 1;
            return (int)Math.Min(MaxRows, Math.Floor(room / LinePitch) + 1);
        }

        /// <summary>
        /// Seconds without activity before the overlay's inactivity fade starts. The fade lets ambient control hints stop
        /// competing with the world once the player has read them; an action the player can still take holds it off
        /// (<see cref="IdleAlpha"/>).
        /// </summary>
        internal const float InactivityDelay = 3f;

        /// <summary>Seconds the overlay's inactivity fade takes once it starts.</summary>
        internal const float InactivityFadeDuration = 0.55f;

        /// <summary>
        /// The lines' alpha the overlay replays at: the HUD opacity, taken once, of its entrance and inactivity fades' product
        /// as the Idle Fade "Control tips" row shows it (<paramref name="idleRow"/>; awake, it is that product itself).
        /// </summary>
        internal static float LineAlpha(float entrance, float idle, ControlTipIdle idleRow) =>
            HudOpacity.Apply(idleRow.Effective(entrance * idle));

        /// <summary>
        /// Seconds from the overlay's last activity at <paramref name="lastActivityAt"/> to <paramref name="now"/>, both
        /// unscaled time; 0 before any activity (a negative <paramref name="lastActivityAt"/>). Nothing here holds it at 0:
        /// <see cref="IdleAlpha"/> and the Idle Fade "Control tips" row (<see cref="ControlTipIdle"/>) each read it their own way.
        /// </summary>
        internal static float QuietSeconds(float lastActivityAt, float now) =>
            lastActivityAt < 0f ? 0f : Math.Max(0f, now - lastActivityAt);

        /// <summary>
        /// The overlay's inactivity fade after <paramref name="quiet"/> seconds without activity: 1 until
        /// <see cref="InactivityDelay"/>, then down to 0 over <see cref="InactivityFadeDuration"/> on a smooth step. An action
        /// the player can still take (<paramref name="hasAction"/>: a cursor or interaction prompt, a registered persistent
        /// prompt or a producer block) or <c>[Elements] Control Tips = Always</c> or a critical prompt up
        /// (<paramref name="pinned"/>) holds it at 1, so only an ambient control-tip stack times out.
        /// </summary>
        internal static float IdleAlpha(float quiet, bool hasAction, bool pinned)
        {
            float inactiveFor = hasAction || pinned ? 0f : quiet;
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((inactiveFor - InactivityDelay) / InactivityFadeDuration));
        }

        /// <summary>
        /// The overlay's one replay into <paramref name="view"/>, every visible frame: the composer's first
        /// <paramref name="lineCount"/> lines of <paramref name="lines"/> at <paramref name="alpha"/> (the overlay's
        /// <see cref="LineAlpha"/>), in order while their rows
        /// (<see cref="IHudControlTipsView.LineRows"/>) fit in <paramref name="rowBudget"/>: the first line that would
        /// not fit and every line after it (the composer's lowest priority) stay inactive, so no line shows by half. The
        /// head line always shows, as a column with no room always kept it. A view that also draws key pictures
        /// (<see cref="IVisorTipRows"/>) then gets the first <paramref name="lineCount"/> of <paramref name="tipRows"/>,
        /// every composed line whatever the budget, with the <paramref name="entrance"/> and <paramref name="idle"/>
        /// fades apart, the overlay's <paramref name="quiet"/> seconds (<see cref="QuietSeconds"/>) and the
        /// <paramref name="cursor"/> state. Then the cursor, shown unless <paramref name="cursor"/> is hidden, at
        /// <paramref name="cursorPoint"/>, with the hold sample's fill while the sample is visible (a stale completed fill
        /// shows nothing) and the cursor tip text.
        ///
        /// <para>A line's rows can only be measured while it is active, so <paramref name="rows"/> remembers each
        /// line's last measured text and rows for the view: a remembered text decides before its write, and a new
        /// text goes active to be measured and, when it does not fit, inactive again in the same frame. A steady
        /// frame therefore writes each line once with what it already shows, and the view writes nothing.
        /// Allocation-free.</para>
        /// </summary>
        internal static void Replay(IHudControlTipsView view, RowMemory rows, string[] lines, ControlTipRow[] tipRows,
            int lineCount, int rowBudget, float alpha, float entrance, float idle, float quiet, PromptCursorState cursor,
            Vector2 cursorPoint, HoldRingSample hold, string cursorText)
        {
            rows.Follow(view);
            int shown = 0;
            bool full = false;
            for (int i = 0; i < MaxLines; i++)
            {
                string text = i < lineCount && i < lines.Length ? lines[i] : string.Empty;
                bool wanted = !full && !string.IsNullOrWhiteSpace(text);
                bool active = wanted && (shown == 0 || !rows.Knows(i, text) || shown + rows.Of(i) <= rowBudget);
                int lineRows = 0;
                // At most two passes: the second only takes back a new text measured past the budget.
                for (int pass = 0; pass < 2; pass++)
                {
                    view.SetLine(i, text, alpha, active);
                    if (!active)
                        break;
                    lineRows = rows.Remember(i, text, view.LineRows(i));
                    if (shown == 0 || shown + lineRows <= rowBudget)
                        break;
                    active = false;
                }

                if (active)
                    shown += lineRows;
                else if (wanted)
                    full = true;
            }

            (view as IVisorTipRows)?.SetRows(tipRows, lineCount, entrance, idle, quiet, cursor);
            view.SetCursor(cursor != PromptCursorState.Hidden, cursorPoint, hold.Visible ? hold.Fill : 0f,
                cursorText ?? string.Empty);
        }

        /// <summary>
        /// What <see cref="Replay"/> remembers of one view: each line's last measured text and the rows it wrapped
        /// to. A different view (a rebind or a theme switch) starts with nothing remembered.
        /// </summary>
        internal sealed class RowMemory
        {
            private readonly string[] _texts = new string[MaxLines];
            private readonly int[] _rows = new int[MaxLines];
            private IHudControlTipsView _view;

            internal void Follow(IHudControlTipsView view)
            {
                if (ReferenceEquals(view, _view))
                    return;
                _view = view;
                Array.Clear(_texts, 0, _texts.Length);
                Array.Clear(_rows, 0, _rows.Length);
            }

            internal bool Knows(int index, string text) =>
                _rows[index] > 0 && string.Equals(_texts[index], text, StringComparison.Ordinal);

            internal int Of(int index) => _rows[index];

            internal int Remember(int index, string text, int rows)
            {
                _texts[index] = text;
                _rows[index] = rows;
                return rows;
            }
        }
    }
}
