using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>A checklist row's state, as the ContractCard prefab marks it (#1523 S8).</summary>
    public enum HudCheckState
    {
        /// <summary>Not settled yet: the box alone.</summary>
        Open = 0,

        /// <summary>Complete: <c>Done</c> shows.</summary>
        Done = 1,

        /// <summary>Failed or voided: <c>Failed</c> shows.</summary>
        Failed = 2
    }

    /// <summary>One checklist row of the contract card (#1523 S8).</summary>
    public readonly struct HudCheckRow
    {
        /// <summary>A row reading <paramref name="text"/> in <paramref name="state"/>.</summary>
        public HudCheckRow(string text, HudCheckState state)
        {
            Text = text;
            State = state;
        }

        /// <summary>The row text, already composed (<c>Locate the breaker boxes 0/3</c>).</summary>
        public string Text { get; }

        /// <summary>Whether the row is open, done or failed.</summary>
        public HudCheckState State { get; }
    }

    /// <summary>
    /// What the contract card shows (#1523 S8): the neutral seam between Contracted, which owns the card,
    /// and a prefab theme that draws it. Contracted never references Y4NGZUI; it mutates this one instance
    /// in place, then raises <see cref="IHudSurfaceSource.Changed"/>, so a change allocates nothing.
    /// </summary>
    public sealed class HudContractCardState
    {
        /// <summary>The card title.</summary>
        public string Title { get; set; }

        /// <summary>The contract icon; null leaves the prefab's <c>Icon</c> disabled.</summary>
        public Sprite Icon { get; set; }

        /// <summary>
        /// The theme sprite name for this contract's icon (Contracted sets <c>contract-&lt;kind&gt;</c>, the kind in
        /// lower case); a prefab theme's reader resolves it from its own sprites, and <see cref="Icon"/> stays the
        /// sprite drawn when the theme has none (#1523 wave 1). Null or empty: no named icon.
        /// </summary>
        public string IconName { get; set; }

        /// <summary>The main objective rows, in order; the prefab draws the first <c>ObjectiveCount</c>.</summary>
        public List<HudCheckRow> Objectives { get; } = new List<HudCheckRow>();

        /// <summary>
        /// The current step's own words (<c>Place the ritual items</c>, <c>PAYLOAD · WRITTEN OFF</c>), without its
        /// context (<see cref="GoalContext"/>), its counter (<see cref="MarksDone"/> of <see cref="MarksTotal"/>) or its
        /// clock (<see cref="Timer"/>), angle brackets escaped as in <see cref="Objectives"/>. Null or empty: no goal.
        /// </summary>
        public string Goal { get; set; }

        /// <summary>
        /// The status fields the current step needs, joined with <c> · </c> (<c>DEMON · ZEHOLIKA</c>,
        /// <c>SERIAL · AB12</c>) and escaped like <see cref="Goal"/>; never a countdown. Null or empty: none.
        /// </summary>
        public string GoalContext { get; set; }

        /// <summary>How many units of the current step's counter are done; 0 while <see cref="MarksTotal"/> is 0.</summary>
        public int MarksDone { get; set; }

        /// <summary>The current step's counter total (3 for <c>1/3</c>); 0 when the step has no counter.</summary>
        public int MarksTotal { get; set; }

        /// <summary>
        /// The contract's running clock as Contracted formats it (<c>04:12</c>, <c>--:--</c>); null or empty: no clock
        /// runs.
        /// </summary>
        public string Timer { get; set; }

        /// <summary>Whether a side objective exists; <see cref="Side"/> is read only while true.</summary>
        public bool HasSide { get; set; }

        /// <summary>The side objective row.</summary>
        public HudCheckRow Side { get; set; }

        /// <summary>
        /// How many characters of the side objective row show (#1523 W7-2): Contracted's OPTIONAL reveal types the
        /// row in, 0 while the reveal waits to start, then one more per stock typewriter tick. Negative: all of it
        /// (no reveal under way, no side row, a hidden or result card).
        /// </summary>
        public int SideVisibleCharacters { get; set; } = -1;

        /// <summary>The power-fault row text; null or empty: no fault row.</summary>
        public string Fault { get; set; }

        /// <summary>The result text; null or empty: no result.</summary>
        public string Result { get; set; }

        /// <summary>The escalation belt's text.</summary>
        public string BeltText { get; set; }

        /// <summary>Whether the escalation belt shows its lethal severity.</summary>
        public bool BeltLethal { get; set; }
    }

    /// <summary>
    /// Contracted's card data, set on its card <see cref="HudSurfaceSlot"/> with
    /// <see cref="HudSurfaceSlot.SetSource"/> (#1523 S8).
    /// </summary>
    public interface IHudContractCardSource : IHudSurfaceSource
    {
        /// <summary>The live state; the same instance on every read, mutated in place.</summary>
        HudContractCardState Current { get; }
    }
}
