using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>One player row of the round-end report (#1523 G3b), mutated in place by its source.</summary>
    public sealed class HudRoundEndRow
    {
        /// <summary>Vanilla's player slot index (<c>allPlayerScripts</c>), the key an owner's notes override uses.</summary>
        public int Slot { get; set; }

        /// <summary>The player's name.</summary>
        public string Name { get; set; }

        /// <summary>The notes under the name, as vanilla wrote them (trailing whitespace trimmed).</summary>
        public string Notes { get; set; }

        /// <summary>Vanilla's state icon, drawn when the theme has no sprite for <see cref="StateName"/>; null hides the icon.</summary>
        public Sprite State { get; set; }

        /// <summary>
        /// <see cref="HudRoundEndState.StateAlive"/>, <see cref="HudRoundEndState.StateDead"/> or
        /// <see cref="HudRoundEndState.StateMissing"/>; null when the icon is none of vanilla's three.
        /// </summary>
        public string StateName { get; set; }

        internal void Clear()
        {
            Slot = 0;
            Name = null;
            Notes = null;
            State = null;
            StateName = null;
        }
    }

    /// <summary>One beat of the report's per-tile reveal (#1523 G3f), raised by <see cref="IHudRoundEndSource.Beat"/>.</summary>
    public enum HudRoundEndBeat
    {
        /// <summary>A reveal starts: the tiles not revealed yet sit hidden.</summary>
        Begin,

        /// <summary>A tile shows.</summary>
        Reveal,

        /// <summary>A tile's transient count-up text.</summary>
        Value,

        /// <summary>A tile flashes as its figure lands.</summary>
        Confirm,

        /// <summary>The reveal is over: every tile shows its settled value.</summary>
        End
    }

    /// <summary>
    /// What the end-of-round card shows (#1523 G3b): the neutral seam between the owner of each round-end page
    /// (Y4NGZUI, or Contracted for the report and XP while installed) and the prefab theme that draws it. The owner
    /// mutates this one instance in place, then raises <see cref="IHudSurfaceSource.Changed"/>, so a change allocates
    /// nothing. Each panel's tenant reads only its own fields.
    /// </summary>
    public sealed class HudRoundEndState
    {
        /// <summary><see cref="HudRoundEndRow.StateName"/> for a living player (vanilla <c>aliveIcon</c>).</summary>
        public const string StateAlive = "alive";

        /// <summary><see cref="HudRoundEndRow.StateName"/> for a dead player (vanilla <c>deceasedIcon</c>).</summary>
        public const string StateDead = "dead";

        /// <summary><see cref="HudRoundEndRow.StateName"/> for a player left behind (vanilla <c>missingIcon</c>).</summary>
        public const string StateMissing = "missing";

        /// <summary>The grade cell's caption.</summary>
        public const string GradeLabel = "GRADE";

        private HudRoundEndRow[] _rows = Array.Empty<HudRoundEndRow>();
        private int _rowCount;

        /// <summary>An empty state whose row pool holds <see cref="HudRoundEndRowCapacity.Default"/> rows.</summary>
        public HudRoundEndState()
        {
            EnsureRows(HudRoundEndRowCapacity.Default);
        }

        /// <summary>The report's title.</summary>
        public string Title { get; set; }

        /// <summary>
        /// The report's outcome stamp (#1523 G3e), such as Contracted's <c>SUCCESSFUL</c> or <c>FAILURE</c>; null or empty
        /// hides it (vanilla's report has none).
        /// </summary>
        public string Outcome { get; set; }

        /// <summary>Whether <see cref="Outcome"/> reads as a success (the theme's accent) or a failure (its warning colour).</summary>
        public bool OutcomeSuccess { get; set; }

        /// <summary>
        /// The pooled rows, the first <see cref="RowCount"/> live. The pool starts at <see cref="HudRoundEndRowCapacity.Default"/>
        /// rows and grows, never past <see cref="HudRoundEndRowCapacity.Max"/>, only when the source reads a report with more
        /// rows than it holds (never per frame), keeping every row instance; read it again after a change.
        /// </summary>
        public IReadOnlyList<HudRoundEndRow> Rows => _rows;

        /// <summary>How many of <see cref="Rows"/> are live, clamped to 0..the pool's size.</summary>
        public int RowCount
        {
            get => _rowCount;
            set => _rowCount = value < 0 ? 0 : value > _rows.Length ? _rows.Length : value;
        }

        /// <summary>
        /// The report's meter tiles (the cells under <c>Report/Meters</c>), left to right in the owner's order, without
        /// the grade cell: the tenant draws each as a plain cell (whatever its <see cref="HudRoundEndFooterCell.IsGrade"/>)
        /// and the view drops those past its five, then appends the grade cell from <see cref="EffectiveGrade"/>.
        /// </summary>
        public List<HudRoundEndFooterCell> FooterCells { get; } = new List<HudRoundEndFooterCell>();

        /// <summary>Vanilla's grade letter, normalised (no <c>GRADE</c> caption, colon or line breaks).</summary>
        public string Grade { get; set; }

        /// <summary>The owner's grade, which outranks <see cref="Grade"/> while it is not blank.</summary>
        public string GradeOverride { get; set; }

        /// <summary>A non-blank <see cref="GradeOverride"/>, else a non-blank <see cref="Grade"/>, else null: no grade cell.</summary>
        public string EffectiveGrade =>
            !string.IsNullOrWhiteSpace(GradeOverride) ? GradeOverride
            : !string.IsNullOrWhiteSpace(Grade) ? Grade
            : null;

        /// <summary>Whether every player died (vanilla's all-dead overlay).</summary>
        public bool AllDead { get; set; }

        /// <summary>The fines panel's title (vanilla <c>Penalty/Header</c>).</summary>
        public string FinesTitle { get; set; }

        /// <summary>The penalty line (vanilla <c>penaltyAddition</c>).</summary>
        public string FinesLine { get; set; }

        /// <summary>The amount due (vanilla <c>penaltyTotal</c>).</summary>
        public string FinesTotal { get; set; }

        /// <summary>The rank name (vanilla <c>playerLevelText</c>).</summary>
        public string RankLabel { get; set; }

        /// <summary>The XP counter (vanilla <c>playerLevelXPCounter</c>).</summary>
        public string RankValue { get; set; }

        /// <summary>The XP meter 0..1 (vanilla <c>playerLevelMeter.fillAmount</c>).</summary>
        public float RankFill { get; set; }

        /// <summary>
        /// The rank after the one this XP entry ends on (#1523 G3i), such as <c>Employee</c>; null or empty when there
        /// is none (the last rank, or no rank detail).
        /// </summary>
        public string RankNext { get; set; }

        /// <summary>The XP still needed for <see cref="RankNext"/> once this entry's gain is in (#1523 G3i); -1 when unknown.</summary>
        public int RankRemaining { get; set; } = -1;

        /// <summary>This XP entry's signed gain (#1523 G3i): negative for a loss, 0 when there is none.</summary>
        public int RankGain { get; set; }

        /// <summary>
        /// The index of the rank <see cref="RankLabel"/> shows (#1523 G3i), 0 the first of vanilla's
        /// <c>playerLevels</c>; it follows the text, so a promotion reads the old tier until the text flips. -1 when
        /// unknown.
        /// </summary>
        public int RankTier { get; set; } = -1;

        /// <summary>True for the XP entry in which the rank index rose (#1523 G3i); false for the same rank or a demotion.</summary>
        public bool RankPromoted { get; set; }

        /// <summary>
        /// The level the XP provider's own bar shows, 1-based (<see cref="HudRoundEndRank.PublishLevel"/>); -1 when
        /// unknown, as under vanilla, which has no level feed.
        /// </summary>
        public int RankLevel { get; set; } = -1;

        /// <summary>The XP inside <see cref="RankLevel"/>, at most <see cref="RankLevelSpan"/>; -1 when unknown.</summary>
        public int RankLevelXp { get; set; } = -1;

        /// <summary><see cref="RankLevel"/>'s width in XP; 0 when unknown or when that level has no next one.</summary>
        public int RankLevelSpan { get; set; }

        /// <summary>The fired screen's headline.</summary>
        public string FiredTitle { get; set; }

        /// <summary>The fired screen's body: the reason line, then the lifetime summary.</summary>
        public string FiredBody { get; set; }

        /// <summary>
        /// Whether the report's per-tile reveal runs (#1523 G3f): true from the source's
        /// <see cref="HudRoundEndBeat.Begin"/> to its <see cref="HudRoundEndBeat.End"/>. Only the source moves it.
        /// </summary>
        public bool Revealing { get; internal set; }

        /// <summary>
        /// Empties every field but <see cref="Revealing"/>, which only the source moves (the rank tier, remaining XP,
        /// level and XP in the level back to -1, unknown); every pooled row stays the same instance.
        /// </summary>
        public void Clear()
        {
            Title = null;
            Outcome = null;
            OutcomeSuccess = false;
            for (int i = 0; i < _rows.Length; i++)
                _rows[i].Clear();
            _rowCount = 0;
            FooterCells.Clear();
            Grade = null;
            GradeOverride = null;
            AllDead = false;
            FinesTitle = null;
            FinesLine = null;
            FinesTotal = null;
            RankLabel = null;
            RankValue = null;
            RankFill = 0f;
            RankNext = null;
            RankRemaining = -1;
            RankGain = 0;
            RankTier = -1;
            RankPromoted = false;
            RankLevel = -1;
            RankLevelXp = -1;
            RankLevelSpan = 0;
            FiredTitle = null;
            FiredBody = null;
        }

        /// <summary>
        /// Grows the row pool to <paramref name="count"/> rows, at most <see cref="HudRoundEndRowCapacity.Max"/>, keeping
        /// every row instance; a pool already that large is left alone.
        /// </summary>
        internal void EnsureRows(int count)
        {
            if (count > HudRoundEndRowCapacity.Max)
                count = HudRoundEndRowCapacity.Max;
            if (count <= _rows.Length)
                return;

            var rows = new HudRoundEndRow[count];
            Array.Copy(_rows, rows, _rows.Length);
            for (int i = _rows.Length; i < count; i++)
                rows[i] = new HudRoundEndRow();
            _rows = rows;
        }
    }

    /// <summary>
    /// A round-end page owner's data, set on each round-end <see cref="HudSurfaceSlot"/> with
    /// <see cref="HudSurfaceSlot.SetSource"/> (#1523 G3b). <see cref="HudRoundEndVanillaSource"/> is the shared
    /// vanilla reader.
    /// </summary>
    public interface IHudRoundEndSource : IHudSurfaceSource
    {
        /// <summary>The live state; the same instance on every read, mutated in place.</summary>
        HudRoundEndState Current { get; }

        /// <summary>
        /// Called once per frame by the round-end card while it is active. A source that mirrors live vanilla fields
        /// refreshes them here and raises <see cref="IHudSurfaceSource.Changed"/> only on a real change; it must not
        /// allocate.
        /// </summary>
        void Poll();

        /// <summary>
        /// The report's per-tile reveal (#1523 G3f): <see cref="HudRoundEndBeat.Begin"/>, then
        /// <see cref="HudRoundEndBeat.Reveal"/>, <see cref="HudRoundEndBeat.Value"/> and <see cref="HudRoundEndBeat.Confirm"/>
        /// for a meter slot (0..4 the plain cells in order, 5 the grade cell), then <see cref="HudRoundEndBeat.End"/>.
        /// The slot is -1 for Begin and End; the value is the slot's count-up text for Value (never null) and null
        /// otherwise. A beat moves no field but <see cref="HudRoundEndState.Revealing"/> and never raises
        /// <see cref="IHudSurfaceSource.Changed"/>. Client-local presentation, like every field here.
        /// </summary>
        event Action<HudRoundEndBeat, int, string> Beat;
    }
}
