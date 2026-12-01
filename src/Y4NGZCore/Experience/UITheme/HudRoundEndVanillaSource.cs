using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using RoundEndPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.RoundEndPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The one reader of vanilla's round-end pages (#1523 G3b), shared by Y4NGZUI and Contracted: each owner keeps
    /// its own instance, calls the matching <c>Read</c> right after vanilla wrote that page and sets the instance on
    /// its round-end slots. Client-local presentation; nothing here replicates.
    ///
    /// <para><b>Report.</b> <see cref="ReadReport"/> reads <c>EndgameStats</c>: the title, one row per slot with a
    /// name (slot order, at most <see cref="HudRoundEndRowCapacity.Current"/>), the collected cell, the grade and the
    /// all-dead flag, and the XP fields as they stand. An owner that rewrites the report (Contracted) layers its own title,
    /// outcome stamp, notes, meter cells and grade over vanilla's with <see cref="SetReportOverride"/>; the layer outlives later reads
    /// until <see cref="ClearReportOverride"/> or <see cref="Clear"/>. The read also counts every slot with a name in
    /// <see cref="FilledStockRows"/>, so <see cref="HandsReportToStock"/> tells each owner, whatever the theme, when the
    /// report outgrows the renderer drawing it.</para>
    ///
    /// <para><b>XP.</b> Vanilla (and Y4NGZUpgrades, which skips <c>SetPlayerLevel</c>) animate the rank texts and meter
    /// frame by frame, so <see cref="Poll"/>, which the card calls every frame, mirrors them and raises
    /// <see cref="Changed"/> only when one moved. Every field read is null-safe: a missing one reads as empty. The same
    /// reads copy the entry's rank detail (#1523 G3i: gain, tier, next rank, XP left, promotion) from
    /// <see cref="HudRoundEndRank"/>, the tier following the rank text as it reads now. They also copy the level the
    /// XP provider's bar shows (<c>RankLevel</c>, <c>RankLevelXp</c>, <c>RankLevelSpan</c>) from
    /// <c>HudRoundEndRank.ReadLevel</c>. The source never clears that store: <see cref="ClearReportOverride"/> leaves
    /// the copy and <see cref="Clear"/> resets it, the level copy included.</para>
    ///
    /// <para><b>Reveal.</b> The report's owner plays its per-tile reveal (#1523 G3f) through <see cref="BeginReveal"/>,
    /// <see cref="RevealCell"/>, <see cref="SetCellValue"/>, <see cref="ConfirmCell"/> and <see cref="EndReveal"/>,
    /// each a <see cref="Beat"/>, never a <see cref="Changed"/>. A later <see cref="ReadReport"/>,
    /// <see cref="SetReportOverride"/> or <see cref="Poll"/> keeps the reveal running (the owner republishes the settled
    /// cells mid-reveal); <see cref="ClearReportOverride"/> and <see cref="Clear"/> end it, raising End after their
    /// own change.</para>
    /// </summary>
    public sealed class HudRoundEndVanillaSource : IHudRoundEndSource
    {
        private const string Collected = "COLLECTED";
        private const string ReportTitlePath = "Text/HeaderText";
        private const string PenaltyName = "Penalty";
        private const string PenaltyHeaderName = "Header";
        private const string FiredTitlePath = "MaskImage/HeaderText";
        private const string FiredReasonPath = "MaskImage/HeaderText (1)";

        // What vanilla last showed on the report, before the owner's layer; one note per pooled row of the state.
        private string _vanillaTitle;
        private string[] _vanillaNotes = new string[HudRoundEndRowCapacity.Default];
        private readonly List<HudRoundEndFooterCell> _vanillaFooter = new List<HudRoundEndFooterCell>(1);

        // The owner's layer (SetReportOverride); a null part leaves vanilla's showing.
        private string _overrideTitle;
        private readonly List<string> _overrideNotes = new List<string>();
        private bool _overridesNotes;
        private readonly List<HudRoundEndFooterCell> _overrideFooter = new List<HudRoundEndFooterCell>();
        private bool _overridesFooter;
        private string _overrideGrade;
        private string _overrideOutcome;
        private bool _overrideOutcomeSuccess;

        /// <inheritdoc/>
        public event Action Changed;

        /// <inheritdoc/>
        public event Action<HudRoundEndBeat, int, string> Beat;

        /// <inheritdoc/>
        public HudRoundEndState Current { get; } = new HudRoundEndState();

        /// <summary>
        /// The stock report's filled rows at the last <see cref="ReadReport"/>: every slot of
        /// <c>statsUIElements.playerNamesText</c> with a non-blank name, the slots a player-count mod (MoreCompany) adds
        /// included, though <see cref="Current"/> imports at most <see cref="HudRoundEndRowCapacity.Current"/> of them. 0
        /// after <see cref="Clear"/>.
        /// </summary>
        public int FilledStockRows { get; private set; }

        /// <summary>
        /// The one hand-back rule every round-end binding reads at its report fill and at each theme or ownership change
        /// while that report shows: true when the last <see cref="ReadReport"/> found more filled stock rows than the report
        /// renderer draws now (<see cref="FilledStockRows"/> over <see cref="HudRoundEndRowCapacity.Current"/>), so a
        /// renderer switched to that draws fewer rows than the report on screen hands it back too. The binding then leaves
        /// that one report's report, XP and fines pages unbound until the next fill, so vanilla's page shows every row with
        /// its own animation and a theme switched to while it shows attaches nothing. Under a theme with no
        /// <see cref="HudSurface.RoundReport"/> renderer (Vanilla, or Contracted without Y4NGZUI) the pages hold no
        /// attachment, so unbinding them is a no-op and the page draws exactly what vanilla draws. Allocation-free.
        /// </summary>
        public bool HandsReportToStock => HandsToStock(FilledStockRows);

        /// <summary>
        /// The hand-back rule over <paramref name="filledRows"/> filled stock rows: more than the report renderer draws now
        /// (<see cref="HudRoundEndRowCapacity.Current"/>). <see cref="HandsReportToStock"/> applies it to the last read;
        /// Core's wipe stamps apply it to <see cref="FilledRows"/> at the fill, before any owner reads. Allocation-free.
        /// </summary>
        internal static bool HandsToStock(int filledRows) => filledRows > HudRoundEndRowCapacity.Current;

        /// <summary>
        /// The filled stock rows on <paramref name="hud"/>'s report page now, as <see cref="ReadReport"/> counts them into
        /// <see cref="FilledStockRows"/>: every slot of <c>statsUIElements.playerNamesText</c> with a non-blank name. 0
        /// without the HUD or its stats. Allocation-free.
        /// </summary>
        internal static int FilledRows(HUDManager hud)
        {
            EndOfGameStatUIElements stats = hud != null ? hud.statsUIElements : null;
            TextMeshProUGUI[] names = stats != null ? stats.playerNamesText : null;
            int filled = 0;
            for (int slot = 0; names != null && slot < names.Length; slot++)
            {
                if (!string.IsNullOrWhiteSpace(Text(names[slot])))
                    filled++;
            }
            return filled;
        }

        /// <summary>
        /// Reads vanilla's report page from <paramref name="hud"/> (null reads as an empty page) and the XP fields as
        /// they stand, then lays the owner's override over it and raises <see cref="Changed"/> once. Call it right after
        /// <c>HUDManager.FillEndGameStats</c> wrote the page.
        /// </summary>
        public void ReadReport(HUDManager hud)
        {
            HudRoundEndState state = Current;
            EndOfGameStatUIElements stats = hud != null ? hud.statsUIElements : null;
            Transform report = hud != null && hud.endgameStatsAnimator != null ? hud.endgameStatsAnimator.transform : null;
            _vanillaTitle = TextAt(report, ReportTitlePath);

            int capacity = HudRoundEndRowCapacity.Current;
            int count = 0;
            TextMeshProUGUI[] names = stats != null ? stats.playerNamesText : null;
            Image[] icons = stats != null ? stats.playerStates : null;
            TextMeshProUGUI[] notes = stats != null ? stats.playerNotesText : null;
            // The import stops at the report renderer's capacity; FilledRows counts every slot.
            for (int slot = 0; names != null && slot < names.Length; slot++)
            {
                string name = Text(names[slot]);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (count == capacity)
                    break;
                if (count == state.Rows.Count)
                {
                    // More rows than the pool holds: it doubles, up to the capacity, and the notes grow beside it.
                    state.EnsureRows(Math.Min(capacity, count * 2));
                    Array.Resize(ref _vanillaNotes, state.Rows.Count);
                }

                Image icon = icons != null && slot < icons.Length ? icons[slot] : null;
                Sprite sprite = icon != null && icon.enabled ? icon.sprite : null;
                string note = notes != null && slot < notes.Length ? Text(notes[slot]) : null;

                HudRoundEndRow row = state.Rows[count];
                row.Slot = slot;
                row.Name = name;
                row.State = sprite;
                row.StateName = StateName(stats, sprite);
                _vanillaNotes[count] = note != null ? note.TrimEnd() : null;
                count++;
            }
            for (int i = count; i < state.Rows.Count; i++)
            {
                state.Rows[i].Clear();
                _vanillaNotes[i] = null;
            }
            state.RowCount = count;
            FilledStockRows = FilledRows(hud);

            _vanillaFooter.Clear();
            if (stats != null && (stats.quotaNumerator != null || stats.quotaDenominator != null))
                // Vanilla's collected line has no qualifier band (#1523 G3a-3).
                _vanillaFooter.Add(new HudRoundEndFooterCell(Collected,
                    Text(stats.quotaNumerator) + " / " + Text(stats.quotaDenominator), null, false));

            state.Grade = NormalizeGrade(stats != null ? Text(stats.gradeLetter) : null);
            // The round's flag vanilla filled the overlay from; the overlay as vanilla enabled it only without a round.
            StartOfRound round = StartOfRound.Instance;
            Image overlay = stats != null ? stats.allPlayersDeadOverlay : null;
            state.AllDead = round != null
                ? round.allPlayersDead
                : overlay != null && overlay.enabled && overlay.gameObject.activeSelf;
            ReadXp(hud);
            ApplyReport();
            Raise();
        }

        /// <summary>
        /// Reads vanilla's fines panel (<c>EndgameStats/Penalty</c>) from <paramref name="hud"/> and raises
        /// <see cref="Changed"/>. Call it right after <c>HUDManager.ApplyPenalty</c> wrote the panel.
        /// </summary>
        public void ReadFines(HUDManager hud)
        {
            HudRoundEndState state = Current;
            EndOfGameStatUIElements stats = hud != null ? hud.statsUIElements : null;
            state.FinesTitle = TextAt(Penalty(hud, stats), PenaltyHeaderName);
            state.FinesLine = stats != null ? Text(stats.penaltyAddition) : null;
            state.FinesTotal = stats != null ? Text(stats.penaltyTotal) : null;
            Raise();
        }

        /// <summary>
        /// Reads vanilla's fired screen (<c>GameOverScreen</c>) from <paramref name="hud"/>: the headline, and the
        /// reason line followed, after a blank line, by the lifetime summary when there is one. Raises
        /// <see cref="Changed"/>.
        /// </summary>
        public void ReadFired(HUDManager hud)
        {
            HudRoundEndState state = Current;
            Transform screen = hud != null && hud.playersFiredAnimator != null ? hud.playersFiredAnimator.transform : null;
            state.FiredTitle = TextAt(screen, FiredTitlePath);
            string reason = TextAt(screen, FiredReasonPath);
            string summary = hud != null ? Text(hud.EndOfRunStatsText) : null;
            if (string.IsNullOrWhiteSpace(summary))
                state.FiredBody = reason;
            else
                state.FiredBody = string.IsNullOrEmpty(reason) ? summary : reason + "\n\n" + summary;
            Raise();
        }

        /// <summary>
        /// Mirrors vanilla's rank text, XP counter and meter from <c>HUDManager.Instance</c>, and the entry's rank detail
        /// from <see cref="HudRoundEndRank"/>, and raises <see cref="Changed"/> only when one of them moved.
        /// Allocation-free.
        /// </summary>
        public void Poll()
        {
            HUDManager hud = HUDManager.Instance;
            if (hud != null && ReadXp(hud))
                Raise();
        }

        /// <summary>
        /// The report owner's layer over vanilla's (#1523 G3b), kept across later <see cref="ReadReport"/> calls: a
        /// non-null <paramref name="title"/> replaces the title; a non-null <c>notesBySlot[row.Slot]</c> replaces that
        /// row's notes; non-null <paramref name="footerCells"/> replace the meter cells (copied, in that order, grade
        /// excluded); <paramref name="gradeOverride"/> becomes <see cref="HudRoundEndState.GradeOverride"/>;
        /// <paramref name="outcome"/> and <paramref name="outcomeSuccess"/> become <see cref="HudRoundEndState.Outcome"/>
        /// and <see cref="HudRoundEndState.OutcomeSuccess"/> (#1523 G3e; vanilla's own report has no outcome). Each call
        /// replaces the whole previous layer. Raises <see cref="Changed"/>.
        /// </summary>
        public void SetReportOverride(string title, IReadOnlyList<string> notesBySlot,
            IReadOnlyList<HudRoundEndFooterCell> footerCells, string gradeOverride, string outcome, bool outcomeSuccess)
        {
            _overrideTitle = title;
            _overrideOutcome = outcome;
            _overrideOutcomeSuccess = outcomeSuccess;
            _overrideNotes.Clear();
            _overridesNotes = notesBySlot != null;
            if (notesBySlot != null)
            {
                for (int i = 0; i < notesBySlot.Count; i++)
                    _overrideNotes.Add(notesBySlot[i]);
            }

            _overrideFooter.Clear();
            _overridesFooter = footerCells != null;
            if (footerCells != null)
            {
                for (int i = 0; i < footerCells.Count; i++)
                    _overrideFooter.Add(footerCells[i]);
            }

            _overrideGrade = gradeOverride;
            ApplyReport();
            Raise();
        }

        /// <summary>
        /// Drops the owner's layer, so vanilla's report shows again; raises <see cref="Changed"/>, then ends a running
        /// reveal (#1523 G3f) with an End <see cref="Beat"/>.
        /// </summary>
        public void ClearReportOverride()
        {
            ResetOverride();
            ApplyReport();
            bool ended = StopReveal();
            Raise();
            if (ended)
                RaiseBeat(HudRoundEndBeat.End, -1, null);
        }

        /// <summary>
        /// Empties the state and drops the owner's layer; raises <see cref="Changed"/>, then ends a running reveal
        /// (#1523 G3f) with an End <see cref="Beat"/>.
        /// </summary>
        public void Clear()
        {
            ResetOverride();
            _vanillaTitle = null;
            Array.Clear(_vanillaNotes, 0, _vanillaNotes.Length);
            _vanillaFooter.Clear();
            FilledStockRows = 0;
            Current.Clear();
            bool ended = StopReveal();
            Raise();
            if (ended)
                RaiseBeat(HudRoundEndBeat.End, -1, null);
        }

        /// <summary>
        /// Starts the report's per-tile reveal (#1523 G3f): <see cref="HudRoundEndState.Revealing"/> goes true and
        /// <see cref="Beat"/> raises Begin. A reveal already running ends first (End, then Begin).
        /// </summary>
        public void BeginReveal()
        {
            EndReveal();
            Current.Revealing = true;
            RaiseBeat(HudRoundEndBeat.Begin, -1, null);
        }

        /// <summary>Raises a Reveal <see cref="Beat"/>: meter slot <paramref name="slot"/> (0..5) shows. Nothing outside a reveal or past 0..5.</summary>
        public void RevealCell(int slot) => RaiseCellBeat(HudRoundEndBeat.Reveal, slot, null);

        /// <summary>
        /// Raises a Value <see cref="Beat"/>: <paramref name="value"/> (null reads as empty) is meter slot
        /// <paramref name="slot"/>'s count-up text. Nothing outside a reveal or past 0..5.
        /// </summary>
        public void SetCellValue(int slot, string value) => RaiseCellBeat(HudRoundEndBeat.Value, slot, value ?? string.Empty);

        /// <summary>Raises a Confirm <see cref="Beat"/>: meter slot <paramref name="slot"/> (0..5) flashes. Nothing outside a reveal or past 0..5.</summary>
        public void ConfirmCell(int slot) => RaiseCellBeat(HudRoundEndBeat.Confirm, slot, null);

        /// <summary>
        /// Ends a running reveal (#1523 G3f): <see cref="HudRoundEndState.Revealing"/> goes false and <see cref="Beat"/>
        /// raises End. Nothing outside a reveal.
        /// </summary>
        public void EndReveal()
        {
            if (StopReveal())
                RaiseBeat(HudRoundEndBeat.End, -1, null);
        }

        /// <summary>
        /// Vanilla's grade text as a bare grade, as Contracted's report normalises it: line breaks read as spaces,
        /// colons and every <c>GRADE</c> caption (any case) go, and the ends are trimmed; null or blank reads as empty.
        /// </summary>
        internal static string NormalizeGrade(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string result = value.Replace("\r", " ").Replace("\n", " ").Replace(":", string.Empty).Trim();
            int index = result.IndexOf(HudRoundEndState.GradeLabel, StringComparison.OrdinalIgnoreCase);
            while (index >= 0)
            {
                result = result.Remove(index, HudRoundEndState.GradeLabel.Length);
                index = result.IndexOf(HudRoundEndState.GradeLabel, StringComparison.OrdinalIgnoreCase);
            }
            return result.Trim();
        }

        // Composes the report fields the owner's layer touches from vanilla's and the layer.
        private void ApplyReport()
        {
            HudRoundEndState state = Current;
            state.Title = _overrideTitle ?? _vanillaTitle;
            for (int i = 0; i < state.RowCount; i++)
            {
                HudRoundEndRow row = state.Rows[i];
                string note = _overridesNotes && (uint)row.Slot < (uint)_overrideNotes.Count ? _overrideNotes[row.Slot] : null;
                row.Notes = note ?? _vanillaNotes[i];
            }

            List<HudRoundEndFooterCell> footer = _overridesFooter ? _overrideFooter : _vanillaFooter;
            state.FooterCells.Clear();
            for (int i = 0; i < footer.Count; i++)
                state.FooterCells.Add(footer[i]);
            state.GradeOverride = _overrideGrade;
            state.Outcome = _overrideOutcome;
            state.OutcomeSuccess = _overrideOutcomeSuccess;
        }

        private void ResetOverride()
        {
            _overrideTitle = null;
            _overrideNotes.Clear();
            _overridesNotes = false;
            _overrideFooter.Clear();
            _overridesFooter = false;
            _overrideGrade = null;
            _overrideOutcome = null;
            _overrideOutcomeSuccess = false;
        }

        // True when the rank text, the XP counter, the meter, the rank detail or the level moved.
        private bool ReadXp(HUDManager hud)
        {
            HudRoundEndState state = Current;
            string label = hud != null ? Text(hud.playerLevelText) : null;
            string value = hud != null ? Text(hud.playerLevelXPCounter) : null;
            float fill = hud != null && hud.playerLevelMeter != null ? hud.playerLevelMeter.fillAmount : 0f;

            bool changed = false;
            if (!SameText(label, state.RankLabel))
            {
                state.RankLabel = label;
                changed = true;
            }
            if (!SameText(value, state.RankValue))
            {
                state.RankValue = value;
                changed = true;
            }
            if (!(fill == state.RankFill || (float.IsNaN(fill) && float.IsNaN(state.RankFill))))
            {
                state.RankFill = fill;
                changed = true;
            }

            // #1523 G3i: after the label, which the tier follows.
            HudRoundEndRank.Read(state.RankLabel, out int gain, out int tier, out string next, out int remaining, out bool promoted);
            if (gain != state.RankGain)
            {
                state.RankGain = gain;
                changed = true;
            }
            if (tier != state.RankTier)
            {
                state.RankTier = tier;
                changed = true;
            }
            if (!SameText(next, state.RankNext))
            {
                state.RankNext = next;
                changed = true;
            }
            if (remaining != state.RankRemaining)
            {
                state.RankRemaining = remaining;
                changed = true;
            }
            if (promoted != state.RankPromoted)
            {
                state.RankPromoted = promoted;
                changed = true;
            }

            HudRoundEndRank.ReadLevel(out int level, out int levelXp, out int levelSpan);
            if (level != state.RankLevel)
            {
                state.RankLevel = level;
                changed = true;
            }
            if (levelXp != state.RankLevelXp)
            {
                state.RankLevelXp = levelXp;
                changed = true;
            }
            if (levelSpan != state.RankLevelSpan)
            {
                state.RankLevelSpan = levelSpan;
                changed = true;
            }
            return changed;
        }

        private void Raise() => Changed?.Invoke();

        // Ends a running reveal in the state; true when one ran, so the caller raises End after its own change.
        private bool StopReveal()
        {
            HudRoundEndState state = Current;
            if (!state.Revealing)
                return false;
            state.Revealing = false;
            return true;
        }

        private void RaiseCellBeat(HudRoundEndBeat beat, int slot, string value)
        {
            if (Current.Revealing && (uint)slot < RoundEndPath.MeterCellCount)
                RaiseBeat(beat, slot, value);
        }

        private void RaiseBeat(HudRoundEndBeat beat, int slot, string value) => Beat?.Invoke(beat, slot, value);

        // A string the field holds is usually the very one read last frame, so the reference check settles most frames.
        private static bool SameText(string a, string b) =>
            ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.Ordinal);

        // Vanilla's three icons by reference; an icon the report did not set (or none) has no name.
        private static string StateName(EndOfGameStatUIElements stats, Sprite sprite)
        {
            if (stats == null || (object)sprite == null)
                return null;
            if (ReferenceEquals(sprite, stats.deceasedIcon))
                return HudRoundEndState.StateDead;
            if (ReferenceEquals(sprite, stats.missingIcon))
                return HudRoundEndState.StateMissing;
            if (ReferenceEquals(sprite, stats.aliveIcon))
                return HudRoundEndState.StateAlive;
            return null;
        }

        // EndgameStats/Penalty: HUDManager has no field for it, so it is the ancestor of the fines total whose parent is
        // the report page, else the report page's child named Penalty.
        private static Transform Penalty(HUDManager hud, EndOfGameStatUIElements stats)
        {
            Transform report = hud != null && hud.endgameStatsAnimator != null ? hud.endgameStatsAnimator.transform : null;
            if (report == null)
                return null;

            TextMeshProUGUI total = stats != null ? stats.penaltyTotal : null;
            for (Transform cursor = total != null ? total.transform : null; cursor != null; cursor = cursor.parent)
            {
                if (ReferenceEquals(cursor.parent, report))
                    return cursor;
            }
            return report.Find(PenaltyName);
        }

        private static string TextAt(Transform root, string path)
        {
            Transform node = root != null ? root.Find(path) : null;
            return node != null ? Text(node.GetComponent<TMP_Text>()) : null;
        }

        private static string Text(TMP_Text text) => text != null ? text.text : null;
    }
}
