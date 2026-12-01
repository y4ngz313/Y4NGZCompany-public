using System;
using System.Collections.Generic;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame fired screen, engine-free: vanilla's fired title and body (the round-end source's) laid out as the approved
    /// picture draws it (<see cref="Layout"/>): the title as the urgent days banner's warning heading, the reason line under it,
    /// then one centred row per stats line, its label before its value. Its life follows the stock fired screen alone:
    /// <see cref="Step"/> fades it in over <see cref="VisorQuotaBannerTable.FadeIn"/> while the stock screen shows and out over
    /// <see cref="VisorQuotaBannerTable.FadeOut"/> after, holding its content until it is gone; one caught up at an attach
    /// (<see cref="Catch"/>) shows at once. The round's end does not touch it.
    /// <para>
    /// The title is upper-case without a closing <c>.</c> or <c>!</c>. The body's lines before its first blank line are the
    /// reason, upper-case on one line; each non-blank line after it is a stats row, split at its first <c>:</c> into an upper-case
    /// label and its value, a scrap value taking a <c>$</c> before it; a line without <c>:</c> is a label alone. A body with no
    /// blank line inside is all stats rows when each of its lines holds a <c>:</c> (the source sends the stats alone when the
    /// reason is empty), else all reason. Text is parsed and laid out only when it changes, so a steady screen writes nothing and
    /// a step allocates nothing.
    /// </para>
    /// </summary>
    internal sealed class VisorFiredModel
    {
        /// <summary>The text slots in <see cref="Layout"/>: stats row i puts its label at <c>FirstStat + 2i</c> and its value after it.</summary>
        internal const int Title = 0, Reason = 1, FirstStat = 2;

        private const string ScrapLabel = "SCRAP VALUE";

        private readonly VisorQuotaLayout _layout = new VisorQuotaLayout(FirstStat + 2 * 4);
        private readonly List<string> _statLabels = new List<string>(4);
        private readonly List<string> _statValues = new List<string>(4);
        private string _titleRaw, _bodyRaw;
        private string _title = string.Empty;
        private string _reason = string.Empty;
        private bool _shown;
        private float _alpha;
        private float _clock = float.NaN;
        private bool _dirty = true;

        /// <summary>True while the screen is drawn, fading out too.</summary>
        internal bool Shown => _shown;

        /// <summary>The screen's alpha 0..1.</summary>
        internal float Alpha => _alpha;

        internal VisorQuotaLayout Layout => _layout;

        /// <summary>The stats rows the body holds.</summary>
        internal int StatCount => _statLabels.Count;

        /// <summary>True while nothing is drawn and nothing waits to be laid out.</summary>
        internal bool Idle => !_shown && !_dirty;

        /// <summary>True when a frame needs its <see cref="Step"/>: the stock screen shows, or the screen is not <see cref="Idle"/>.</summary>
        internal bool Wakes(bool stockShown) => stockShown || !Idle;

        /// <summary>The font's advance per cap height, measured once per build.</summary>
        internal void SetAdvance(float advancePerCap)
        {
            if (_layout.SetAdvance(advancePerCap))
                _dirty = true;
        }

        /// <summary>Vanilla's fired title (such as <c>You are fired.</c>) and body: the reason, then a blank line and the stats lines.</summary>
        internal void SetFired(string title, string body)
        {
            if (string.Equals(title, _titleRaw, StringComparison.Ordinal) && string.Equals(body, _bodyRaw, StringComparison.Ordinal))
                return;
            _titleRaw = title;
            _bodyRaw = body;
            _title = (title ?? string.Empty).Trim().TrimEnd('.', '!').TrimEnd().ToUpperInvariant();
            ReadBody(body ?? string.Empty);
            _dirty = true;
        }

        /// <summary>
        /// One frame at <paramref name="now"/> seconds, with whether the stock screen shows: a screen that comes starts from
        /// nothing, a shown one fades in, a gone one fades out; true when the layout's version moved. A coming screen takes no fade
        /// from the seconds before it, so frames an idle screen skips cost nothing.
        /// </summary>
        internal bool Step(bool stockShown, float now)
        {
            float dt = now > _clock ? now - _clock : 0f;
            _clock = now;
            if (stockShown)
            {
                if (!_shown)
                {
                    _shown = true;
                    _alpha = 0f;
                    _dirty = true;
                }
                else
                {
                    _alpha = Math.Min(1f, _alpha + dt / VisorQuotaBannerTable.FadeIn);
                }
            }
            else if (_shown)
            {
                _alpha = Math.Max(0f, _alpha - dt / VisorQuotaBannerTable.FadeOut);
                if (_alpha <= 0f)
                {
                    _shown = false;
                    _dirty = true;
                }
            }

            return Lay();
        }

        /// <summary>
        /// An attach, a rebuild or a new source at <paramref name="now"/>: a stock screen already showing is drawn at once at full
        /// alpha, so nothing blank stands over the stock view it hides; otherwise the screen is left to the next
        /// <see cref="Step"/>. True when the layout's version moved.
        /// </summary>
        internal bool Catch(bool stockShown, float now)
        {
            _clock = now;
            if (stockShown)
            {
                if (!_shown)
                {
                    _shown = true;
                    _dirty = true;
                }

                _alpha = 1f;
            }

            return Lay();
        }

        // The reason (the lines before the first blank one inside the body, joined) and the stats rows (each non-blank line after
        // it); a body with no blank line inside is all rows when each line holds a ':'.
        private void ReadBody(string body)
        {
            _statLabels.Clear();
            _statValues.Clear();
            string[] lines = body.Split('\n');
            bool blank = false, inside = false, colons = true;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    blank = true;
                    continue;
                }

                inside |= blank;
                colons &= line.IndexOf(':') >= 0;
            }

            string reason = string.Empty;
            bool stats = !inside && colons;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    stats = true;
                    continue;
                }

                if (!stats)
                {
                    reason = reason.Length == 0 ? line : reason + " " + line;
                    continue;
                }

                int colon = line.IndexOf(':');
                string label = (colon < 0 ? line : line.Substring(0, colon)).Trim().ToUpperInvariant();
                string value = colon < 0 ? string.Empty : line.Substring(colon + 1).Trim();
                if (value.Length > 0 && value.IndexOf('$') < 0 && label.StartsWith(ScrapLabel, StringComparison.Ordinal))
                    value = "$" + value;
                _statLabels.Add(label);
                _statValues.Add(value);
            }

            _reason = reason.ToUpperInvariant();
        }

        private bool Lay()
        {
            if (!_dirty)
                return false;
            _dirty = false;

            int rows = _shown ? _statLabels.Count : 0;
            _layout.Begin(_shown ? FirstStat + 2 * rows : 0);
            if (_shown)
            {
                const float centre = VisorFrameLayout.CentreX;
                if (_title.Length > 0)
                    _layout.PutHeading(Title, _title, VisorQuotaBannerTable.DaysSpacing, VisorQuotaBannerTable.DaysReach, true);
                _layout.Put(Reason, _reason, centre, VisorQuotaBannerTable.FootY, VisorQuotaBannerTable.LabelCap,
                    VisorQuotaBannerTable.LabelSpacing, VisorQuotaBannerTable.LabelLevel, VisorQuotaInk.Frame);
                for (int i = 0; i < rows; i++)
                {
                    string label = _statLabels[i], value = _statValues[i];
                    float labelWidth = _layout.Width(label, VisorQuotaBannerTable.LabelCap, VisorQuotaBannerTable.RowLabelSpacing);
                    float valueWidth = _layout.Width(value, VisorFiredTable.ValueCap, VisorFiredTable.ValueSpacing);
                    float gap = labelWidth > 0f && valueWidth > 0f ? VisorQuotaBannerTable.RowGap : 0f;
                    float left = centre - (labelWidth + gap + valueWidth) / 2f;
                    float y = VisorFiredTable.FirstStatY + i * VisorFiredTable.StatPitch;
                    _layout.Put(FirstStat + 2 * i, label, left + labelWidth / 2f, y, VisorQuotaBannerTable.LabelCap,
                        VisorQuotaBannerTable.RowLabelSpacing, VisorQuotaBannerTable.LabelLevel, VisorQuotaInk.Frame);
                    _layout.Put(FirstStat + 2 * i + 1, value, left + labelWidth + gap + valueWidth / 2f, y, VisorFiredTable.ValueCap,
                        VisorFiredTable.ValueSpacing, VisorFiredTable.ValueLevel, VisorQuotaInk.Frame);
                }
            }

            _layout.End();
            return true;
        }
    }
}
