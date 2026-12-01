using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One round-end panel's feed of the page model (<see cref="VisorRoundEndPageModel"/>): the report, the XP or the
    /// fines. Engine-free; the frame attachment (<see cref="VisorFrameRoundEndAttachment"/>) owns one per panel and its
    /// <see cref="IHudRoundEndView"/> setters are this feed's.
    /// <para><b>Fields.</b> Each setter writes a copy of the state's fields and hands the model this feed's panel's part
    /// only: the report's (<see cref="VisorRoundEndPageModel.SetReport"/>), the fines' (<see cref="VisorRoundEndPageModel.SetFines"/>)
    /// or the XP's (<see cref="VisorRoundEndPageModel.SetXp"/>). <see cref="Replay"/> writes the bound source's state
    /// through the same setters and hands the model its part once; a bind and each change of the source replay. The
    /// report takes every row the state holds (up to <see cref="HudRoundEndRowCapacity.Max"/>) with the source row's slot
    /// and state name, each footer cell as a plain cell and the state's grade as the grade.</para>
    /// <para><b>Notes.</b> A report row takes the source's notes when the source's text for it changed (the slot's stock
    /// notes text as it stands then counts as seen), and a stock notes text that changed since (a mod's lines added after
    /// the fill) when <see cref="MirrorNotes"/> finds it.</para>
    /// <para><b>Arming.</b> <see cref="Attached"/> arms the block as the attachment is made or rebuilt: late when its stock
    /// page shows, else normally while a report is live, else not at all; a Show cue arms it (<see cref="Play"/>); Advance
    /// and Hide change nothing, since a block follows its stock page. <see cref="Restart"/> starts a new report: it re-arms
    /// and replays whatever the source holds now. <see cref="Detach"/> lets the source go and takes the block off the page
    /// in the call.</para>
    /// <para><b>Reveal.</b> The report's feed passes the source's beats on (<see cref="PassBeat"/>): Begin and End always,
    /// Reveal and Value only inside a reveal the model follows, Confirm never. A bind that finds the model following a
    /// reveal the source has ended settles it; a reveal joined midway is not followed.</para>
    /// </summary>
    internal sealed class VisorRoundEndPageFeed
    {
        private readonly VisorRoundEndPageModel _model;
        private readonly HudRoundEndPanel _panel;
        private readonly Func<int> _localSlot;
        private readonly Func<int, string> _stockNotes;
        private readonly HudRoundEndState _view = new HudRoundEndState();
        private readonly int[] _rowSlots = new int[HudRoundEndRowCapacity.Max];
        private readonly string[] _sourceNotes = new string[HudRoundEndRowCapacity.Max];
        private readonly string[] _seenNotes = new string[HudRoundEndRowCapacity.Max];
        private readonly Action _onChanged;
        private readonly Action<HudRoundEndBeat, int, string> _onBeat;
        private HudRoundEndFooterCell[] _cells = new HudRoundEndFooterCell[8];
        private IHudRoundEndSource _source;
        private bool _replaying;

        /// <param name="model">The page model this feed writes.</param>
        /// <param name="panel">The panel whose fields and block this feed owns.</param>
        /// <param name="localSlot">The local player's vanilla slot (-1 for none), read at each report replay; null leaves the model's.</param>
        /// <param name="stockNotes">A slot's stock notes text as it stands now (null for none); null mirrors no stock text.</param>
        internal VisorRoundEndPageFeed(
            VisorRoundEndPageModel model,
            HudRoundEndPanel panel,
            Func<int> localSlot = null,
            Func<int, string> stockNotes = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _panel = panel;
            _localSlot = localSlot;
            _stockNotes = stockNotes;
            _onChanged = Replay;
            _onBeat = PassBeat;
            for (int i = 0; i < _rowSlots.Length; i++)
                _rowSlots[i] = int.MinValue;
        }

        /// <summary>The panel this feed owns.</summary>
        internal HudRoundEndPanel Panel => _panel;

        /// <summary>The bound round-end source; null before a bind, after <see cref="Detach"/> and for any other source.</summary>
        internal IHudRoundEndSource Source => _source;

        /// <summary>
        /// The attachment was made or rebuilt. Its stock page shows: the block arms late (drawn at once, no print). It does
        /// not, but a report is live (filled and not yet ended): the block arms and prints when its stock page appears.
        /// Neither: nothing arms until a Show cue.
        /// </summary>
        internal void Attached(bool stockShows, bool reportLive)
        {
            if (stockShows)
                _model.Arm(_panel, true);
            else if (reportLive)
                _model.Arm(_panel, false);
        }

        /// <summary>Show arms the block (it appears with its stock page); the other cues change nothing.</summary>
        internal void Play(HudMotionCue cue)
        {
            if (cue == HudMotionCue.Show)
                _model.Arm(_panel, false);
        }

        /// <summary>
        /// Follows <paramref name="source"/> (the report's feed its beats too) and replays it; a null source clears the
        /// panel's fields.
        /// </summary>
        internal void Bind(IHudRoundEndSource source)
        {
            Unbind();
            _source = source;
            if (source != null)
            {
                source.Changed += _onChanged;
                if (_panel == HudRoundEndPanel.Report)
                    source.Beat += _onBeat;
            }

            if (_panel == HudRoundEndPanel.Report && _model.Revealing && !(source?.Current?.Revealing ?? false))
                EndReveal();
            Replay();
        }

        /// <summary>Lets the source go and takes the block off the page in the call.</summary>
        internal void Detach()
        {
            Unbind();
            _model.Detach(_panel);
        }

        /// <summary>
        /// A fill started a new report after the page ended at once: the block arms again when <paramref name="armed"/>
        /// (a Show cue this fill already gave), the feed forgets the last report's notes and replays the source as it
        /// stands. A source that read the new report already hands it over here; one that reads it later replaces this
        /// replay with its own change in the same fill, and the model takes nothing it keeps until the block appears.
        /// </summary>
        internal void Restart(bool armed)
        {
            if (armed)
                _model.Arm(_panel, false);
            for (int i = 0; i < _rowSlots.Length; i++)
                _rowSlots[i] = int.MinValue;
            Array.Clear(_sourceNotes, 0, _sourceNotes.Length);
            Array.Clear(_seenNotes, 0, _seenNotes.Length);
            Replay();
        }

        /// <summary>Writes the source's state through this feed's setters and hands the model this panel's part once.</summary>
        internal void Replay()
        {
            HudRoundEndState state = _source?.Current;
            _replaying = true;
            switch (_panel)
            {
                case HudRoundEndPanel.Report:
                    ReplayReport(state);
                    break;
                case HudRoundEndPanel.Fines:
                    SetFines(state?.FinesTitle, state?.FinesLine, state?.FinesTotal);
                    break;
                case HudRoundEndPanel.XpRank:
                    SetXpRank(state?.RankLabel, state?.RankValue, state != null && state.RankPromoted);
                    // A NaN fill replays as an empty bar, so no earlier report's fill outlives a replay.
                    SetXpFill(state != null && !float.IsNaN(state.RankFill) ? state.RankFill : 0f);
                    SetXpDetail(state != null ? state.RankGain : 0, state?.RankNext, state != null ? state.RankRemaining : -1);
                    SetXpLevel(state != null ? state.RankLevel : -1, state != null ? state.RankLevelXp : -1, state != null ? state.RankLevelSpan : 0);
                    break;
            }

            _replaying = false;
            Flush();
        }

        /// <summary>
        /// The report's notes mirror, once a frame while its block is armed or shows: each row's stock notes text compared
        /// by reference with the last one seen, a changed one handed to the model. Allocation-free.
        /// </summary>
        internal void MirrorNotes()
        {
            if (_panel != HudRoundEndPanel.Report || _stockNotes == null)
                return;

            int rows = _view.RowCount;
            IReadOnlyList<HudRoundEndRow> view = _view.Rows;
            for (int i = 0; i < rows; i++)
            {
                int slot = _rowSlots[i];
                if (slot < 0)
                    continue;
                string text = _stockNotes(slot);
                if (text == null || ReferenceEquals(text, _seenNotes[i]))
                    continue;
                _seenNotes[i] = text;
                view[i].Notes = text;
                _model.SetRowNotes(i, text);
            }
        }

        /// <summary>Passes one of the source's beats on: Begin and End always, Reveal and Value inside a followed reveal.</summary>
        internal void PassBeat(HudRoundEndBeat beat, int slot, string text)
        {
            switch (beat)
            {
                case HudRoundEndBeat.Begin:
                    BeginReveal();
                    break;
                case HudRoundEndBeat.Reveal:
                    RevealCell(slot);
                    break;
                case HudRoundEndBeat.Value:
                    SetCellValue(slot, text);
                    break;
                case HudRoundEndBeat.End:
                    EndReveal();
                    break;
            }
        }

        internal void SetTitle(string text)
        {
            _view.Title = text;
            Flush();
        }

        internal void SetOutcome(string text, bool success)
        {
            _view.Outcome = text;
            _view.OutcomeSuccess = success;
            Flush();
        }

        /// <summary>The crew row count, up to <see cref="HudRoundEndRowCapacity.Max"/>.</summary>
        internal void SetRowCount(int count)
        {
            count = count < 0 ? 0 : count > HudRoundEndRowCapacity.Max ? HudRoundEndRowCapacity.Max : count;
            _view.EnsureRows(count);
            _view.RowCount = count;
            Flush();
        }

        /// <summary>Row <paramref name="index"/>'s name and notes; its player slot and state name are the source row's.</summary>
        internal void SetRow(int index, string name, string notes)
        {
            if ((uint)index >= (uint)_view.RowCount)
                return;
            HudRoundEndRow row = _view.Rows[index];
            HudRoundEndRow source = SourceRow(index);
            row.Slot = source != null ? source.Slot : -1;
            row.StateName = source?.StateName;
            row.Name = name;
            row.Notes = notes;
            Flush();
        }

        /// <summary>Every cell is a plain cell but the last grade cell, whose value is the grade.</summary>
        internal void SetFooterCells(ReadOnlySpan<HudRoundEndFooterCell> cells)
        {
            int grade = -1;
            for (int i = cells.Length - 1; i >= 0; i--)
            {
                if (cells[i].IsGrade)
                {
                    grade = i;
                    break;
                }
            }

            List<HudRoundEndFooterCell> plain = _view.FooterCells;
            plain.Clear();
            for (int i = 0; i < cells.Length; i++)
            {
                HudRoundEndFooterCell cell = cells[i];
                if (i != grade)
                    plain.Add(cell.IsGrade ? new HudRoundEndFooterCell(cell.Label, cell.Value, cell.Qualifier, false) : cell);
            }

            _view.Grade = null;
            _view.GradeOverride = grade >= 0 ? cells[grade].Value : null;
            Flush();
        }

        /// <summary>Kept, not drawn: the page has no all-dead overlay.</summary>
        internal void SetAllDead(bool shown) => _view.AllDead = shown;

        internal void SetFines(string title, string line, string total)
        {
            _view.FinesTitle = title;
            _view.FinesLine = line;
            _view.FinesTotal = total;
            Flush();
        }

        internal void SetXpRank(string rank, string value, bool promoted)
        {
            _view.RankLabel = rank;
            _view.RankValue = value;
            // Written only to fill IHudRoundEndView (Hairline reads it); the frame page's model does not.
            _view.RankPromoted = promoted;
            Flush();
        }

        /// <summary>The meter fill, clamped to 0..1; NaN is ignored.</summary>
        internal void SetXpFill(float fill)
        {
            if (float.IsNaN(fill))
                return;
            _view.RankFill = fill < 0f ? 0f : fill > 1f ? 1f : fill;
            Flush();
        }

        internal void SetXpDetail(int gain, string next, int remaining)
        {
            _view.RankGain = gain;
            // Written only to fill IHudRoundEndView (Hairline reads them); the frame page's model does not.
            _view.RankNext = next;
            _view.RankRemaining = remaining;
            Flush();
        }

        /// <summary>The level the XP provider's bar shows, the XP inside it and its width (-1, -1 and 0 when unknown).</summary>
        internal void SetXpLevel(int level, int levelXp, int levelSpan)
        {
            _view.RankLevel = level;
            _view.RankLevelXp = levelXp;
            _view.RankLevelSpan = levelSpan;
            Flush();
        }

        internal void BeginReveal()
        {
            if (_panel == HudRoundEndPanel.Report)
                _model.Beat(HudRoundEndBeat.Begin, -1, null);
        }

        internal void RevealCell(int slot)
        {
            if (Follows())
                _model.Beat(HudRoundEndBeat.Reveal, slot, null);
        }

        internal void SetCellValue(int slot, string value)
        {
            if (Follows())
                _model.Beat(HudRoundEndBeat.Value, slot, value ?? string.Empty);
        }

        internal void EndReveal()
        {
            if (_panel == HudRoundEndPanel.Report)
                _model.Beat(HudRoundEndBeat.End, -1, null);
        }

        private void ReplayReport(HudRoundEndState state)
        {
            if (_localSlot != null)
                _model.SetLocalSlot(_localSlot());
            SetTitle(state?.Title);
            SetOutcome(state?.Outcome, state != null && state.OutcomeSuccess);
            int rows = state != null ? Math.Min(state.RowCount, HudRoundEndRowCapacity.Max) : 0;
            SetRowCount(rows);
            for (int i = 0; i < rows; i++)
            {
                HudRoundEndRow row = state.Rows[i];
                SetRow(i, row.Name, NotesFor(i, row));
            }

            // The state's cells, each a plain cell, then the grade cell from its grade.
            int plain = state != null ? state.FooterCells.Count : 0;
            string grade = state?.EffectiveGrade;
            int count = plain + (grade != null ? 1 : 0);
            if (_cells.Length < count)
                _cells = new HudRoundEndFooterCell[Math.Max(count, _cells.Length * 2)];
            for (int i = 0; i < plain; i++)
            {
                HudRoundEndFooterCell cell = state.FooterCells[i];
                _cells[i] = new HudRoundEndFooterCell(cell.Label, cell.Value, cell.Qualifier, false);
            }

            if (grade != null)
                _cells[plain] = new HudRoundEndFooterCell(HudRoundEndState.GradeLabel, grade, null, true);
            SetFooterCells(new ReadOnlySpan<HudRoundEndFooterCell>(_cells, 0, count));
            SetAllDead(state != null && state.AllDead);
        }

        // The notes row index shows: the source's when its slot or text for the row changed (the stock text then counts as
        // seen), else the row's current notes, a stock text the mirror took since included.
        private string NotesFor(int index, HudRoundEndRow row)
        {
            string notes = row.Notes;
            if (row.Slot == _rowSlots[index] && ReferenceEquals(notes, _sourceNotes[index]))
                return _view.Rows[index].Notes;

            _rowSlots[index] = row.Slot;
            _sourceNotes[index] = notes;
            _seenNotes[index] = _stockNotes != null && row.Slot >= 0 ? _stockNotes(row.Slot) : null;
            return notes;
        }

        private HudRoundEndRow SourceRow(int index)
        {
            HudRoundEndState state = _source?.Current;
            return state != null && (uint)index < (uint)state.RowCount ? state.Rows[index] : null;
        }

        // The panel's fields into the model, once a replay ends or a setter is called on its own.
        private void Flush()
        {
            if (_replaying)
                return;
            switch (_panel)
            {
                case HudRoundEndPanel.Report:
                    _model.SetReport(_view);
                    break;
                case HudRoundEndPanel.Fines:
                    _model.SetFines(_view);
                    break;
                case HudRoundEndPanel.XpRank:
                    _model.SetXp(_view);
                    break;
            }
        }

        private bool Follows() => _panel == HudRoundEndPanel.Report && _model.Revealing;

        private void Unbind()
        {
            if (_source != null)
            {
                _source.Changed -= _onChanged;
                _source.Beat -= _onBeat;
            }

            _source = null;
        }
    }
}
