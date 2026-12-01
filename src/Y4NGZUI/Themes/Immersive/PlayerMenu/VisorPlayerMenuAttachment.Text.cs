using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    internal sealed partial class VisorPlayerMenuAttachment
    {
        private const string FontKey = "font";
        private const string FontStyleKey = "fontStyle";
        private const string SpacingKey = "characterSpacing";

        // The size the edged materials' outline is fitted at: the menu's body text, menu units.
        private const float EdgeReferenceSize = 24f;

        private TMP_FontAsset _font;
        // One edged copy of each font's material, owned until detach.
        private readonly List<TMP_FontAsset> _edgedFonts = new List<TMP_FontAsset>(2);
        private readonly List<Material> _edgedMaterials = new List<Material>(2);
        // Set by a guard pass that measured or skipped a text and by a width change, cleared only by the check it asks for: the place
        // tick runs one post-layout re-check after the next canvas layout (for a width change, the next frame's, in which the menu
        // re-flows its columns).
        private bool _recheck;

        /// <summary>
        /// One role text's overflow guard: the fit it is under, the look's spacing (NaN: the menu's own) and floor, the consumer's
        /// auto-size stock (read while the guard has not turned auto-size on), what its last measurement read
        /// (<see cref="PlayerMenuFitRule.FitKey"/>) and whether that found the slot shorter than the line box at the floor.
        /// </summary>
        private sealed class TextGuard
        {
            internal readonly TMP_Text Text;
            internal readonly PlayerMenuText Role;
            internal readonly float Spacing;
            internal readonly float Floor;
            internal PlayerMenuFit Fit;
            internal bool Owns;
            internal bool AutoOn;
            internal float StockMin;
            internal float StockMax;
            internal float StockSize;
            internal bool HasKey;
            internal PlayerMenuFitRule.FitKey Key;
            internal bool Short;
            internal bool ReportedShort;

            // The fit its last measurement found (Fit is the one it applies) and, for a perk node's name line, the node's other line.
            internal PlayerMenuFit Measured;
            internal TextGuard Partner;

            internal TextGuard(TMP_Text text, PlayerMenuText role, float spacing, float floor)
            {
                Text = text;
                Role = role;
                Spacing = spacing;
                Floor = floor;
            }
        }

        // A text's font, case and spacing (none of them moves with its state), its guard and its ink hook.
        private void PrepareText(Styled record)
        {
            TMP_Text text = record.Text;
            string name = record.Name;
            string parent = record.Parent;
            VisorMenuTextLook look = VisorPlayerMenuLook.Text(record.Role, name, parent, default);
            TrackFont(record.Ledger, text);
            if (look.UpperCase)
            {
                VisorMenuStockMark mark = record.StockMark;
                record.Ledger.Apply(text, FontStyleKey,
                    () => mark.ReadStyle(text),
                    value => text.fontStyle = value,
                    stock => mark.MirrorStyle(stock, stock | FontStyles.UpperCase),
                    () => text != null);
            }

            TextGuard guard = null;
            if (record.Role != PlayerMenuText.Paragraph)
            {
                guard = new TextGuard(text, record.Role, look.Spacing, look.FitFloor);
                record.Guard = guard;
            }

            if (!float.IsNaN(look.Spacing))
            {
                VisorMenuStockMark mark = record.StockMark;
                record.Ledger.Apply(text, SpacingKey,
                    () => mark.ReadSpacing(text),
                    value => text.characterSpacing = value,
                    stock => mark.MirrorSpacing(stock, VisorPlayerMenuLook.SpacingUnderFit(look, guard != null ? guard.Fit : PlayerMenuFit.Keep)),
                    () => text != null);
            }

            bool warnable = !VisorPlayerMenuLook.IsWallet(name) && !VisorPlayerMenuLook.IsHeader(name, parent)
                && !VisorPlayerMenuLook.IsNodeNameLine(name, parent);
            record.TextInk = TextInk.Hook(this, text, record.Role == PlayerMenuText.Metric, warnable);
        }

        // The bundle's IBM Plex Mono (or the text's own font without it) with the edged copy of its material.
        private void TrackFont(HudStockRestoreLedger ledger, TMP_Text text)
        {
            TMP_FontAsset font = _font != null ? _font : text.font;
            if (font == null)
                return;

            var themed = new HairlineFontPair(font, Edged(font));
            ledger.Apply(text, FontKey,
                () => HairlineFontPair.Read(text),
                pair => pair.WriteTo(text),
                _ => themed,
                () => text != null);
        }

        // The font's material with the frame labels' dark edge (VisorFrameLabel), fitted at the body text's size in frame px; the
        // font's own material when it has no SDF face to edge.
        private Material Edged(TMP_FontAsset font)
        {
            int index = _edgedFonts.IndexOf(font);
            if (index >= 0)
                return _edgedMaterials[index];

            Material source = font.material;
            Material edged = source;
            var face = font.faceInfo;
            float size = EdgeReferenceSize * VisorPlayerMenuPlace.PxPerUnit;
            if (VisorFrameLabel.EdgePerDilate(source, size, face.pointSize, face.scale, out float edgePerDilate))
            {
                float cap = size / VisorFrameCompassModel.FontSizeForCap(1f, face.capLine, face.pointSize, face.scale);
                float outline = VisorFrameEdge.Outline(VisorFrameEdge.TextFit(cap, 0f, edgePerDilate), edgePerDilate);
                edged = Own(new Material(source) { name = source.name + " (Immersive Menu Edge)" });
                edged.SetFloat(ShaderUtilities.ID_FaceDilate, source.GetFloat(ShaderUtilities.ID_FaceDilate) + outline);
                edged.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
                edged.SetColor(ShaderUtilities.ID_OutlineColor, VisorFrameEdge.OutlineColour);
                edged.EnableKeyword("OUTLINE_ON"); // the mobile SDF shaders draw an outline only under it; the full one always does
            }

            _edgedFonts.Add(font);
            _edgedMaterials.Add(edged);
            return edged;
        }

        // Every live role text whose measurement is out of date (PlayerMenuFitRule.MustRefit).
        private void FitTexts()
        {
            for (int i = 0; i < _styled.Count; i++)
            {
                if (_styled[i].Guard == null)
                    continue;

                try
                {
                    GuardFit(_styled[i]);
                }
                catch (Exception ex)
                {
                    Report(_styled[i].Name, ex);
                }
            }
        }

        // The shared overflow guard of one text: a text that no longer fits first loses its letter spacing, then, still too long,
        // auto-sizes from the consumer's size down to the look's floor; overflowing texts too (VisorPlayerMenuLook.FitOverflow).
        // Measured again only when its key moved: a new string or rect, or a re-render of the same label rewriting its size,
        // auto-size flag, spacing or style, which runs in the menu's LateUpdate before this Refresh and the frame's canvas
        // rebuild. A text that is off, inactive or not laid out yet is retried after the layout.
        private void GuardFit(Styled record)
        {
            TextGuard guard = record.Guard;
            TMP_Text text = guard?.Text;
            if (text == null)
                return;

            if (!text.isActiveAndEnabled)
            {
                _recheck = true;
                return;
            }

            Rect rect = text.rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                _recheck = true;
                return;
            }

            // A text that keeps the menu's spacing is measured at it.
            float spacing = float.IsNaN(guard.Spacing) ? text.characterSpacing : guard.Spacing;
            string content = text.text;
            bool measure = PlayerMenuFitRule.MustRefit(guard.HasKey, guard.Key, Key(text, content, rect, spacing));

            // An unmoved text still applies again when its partner line's measurement moved the fit it applies.
            if (!measure && AppliedFit(guard) == guard.Fit)
                return;

            _recheck = true;
            if (measure)
                guard.Measured = MeasureText(guard, spacing);

            PlayerMenuFit fit = AppliedFit(guard);
            if (fit != guard.Fit)
            {
                guard.Fit = fit;
                record.Ledger.ReapplyAll();
            }

            if (guard.Owns && fit == PlayerMenuFit.AutoSize)
            {
                PlayerMenuTextFit.ApplyAutoSize(text, true, guard.StockSize, guard.Floor);
                guard.AutoOn = true;
            }
            else
            {
                ReleaseAutoSize(guard);
            }

            // Read after the guard's own writes, so only the consumer's next write, a new string or a new rect moves it.
            guard.HasKey = true;
            guard.Key = Key(text, content, rect, spacing);
        }

        // One measurement of the guard's text: the fit it needs on its own at the consumer's size, with the guard's own auto-size
        // off for a wrapping text's height. A re-render that turned the guard's auto-size off wrote the consumer's size: that is the
        // stock now, and the guard's range goes back. A text the consumer auto-sizes keeps its own auto-size: the guard only drops
        // its spacing.
        private static PlayerMenuFit MeasureText(TextGuard guard, float spacing)
        {
            TMP_Text text = guard.Text;
            if (guard.AutoOn && !text.enableAutoSizing)
            {
                guard.StockSize = text.fontSize;
                ReleaseAutoSize(guard);
            }

            // While the guard has auto-size on, TMP rewrites the size; the stock was read before it did.
            if (!guard.AutoOn)
            {
                guard.Owns = !text.enableAutoSizing;
                guard.StockMin = text.fontSizeMin;
                guard.StockMax = text.fontSizeMax;
                guard.StockSize = text.fontSize;
            }

            bool suspend = guard.AutoOn && text.enableWordWrapping;
            if (suspend)
                PlayerMenuTextFit.ApplyAutoSize(text, false, guard.StockSize, guard.Floor);
            PlayerMenuFit fit;
            try
            {
                fit = PlayerMenuTextFit.Measure(
                    text, guard.Role, guard.StockSize, spacing, guard.Floor, out guard.Short, VisorPlayerMenuLook.FitOverflow);
            }
            finally
            {
                if (suspend)
                    PlayerMenuTextFit.ApplyAutoSize(text, true, guard.StockSize, guard.Floor);
            }

            return fit == PlayerMenuFit.AutoSize && !guard.Owns ? PlayerMenuFit.DropSpacing : fit;
        }

        // The fit the guard applies: its own measured fit paired with its partner line's (PlayerMenuFitRule.PairedFit; a partner that
        // is gone, inactive or empty counts as Keep), and never auto-size on a text the consumer auto-sizes.
        private static PlayerMenuFit AppliedFit(TextGuard guard)
        {
            TextGuard partner = guard.Partner;
            bool live = partner != null && partner.Text != null && partner.Text.isActiveAndEnabled && !string.IsNullOrEmpty(partner.Text.text);
            PlayerMenuFit fit = PlayerMenuFitRule.PairedFit(guard.Measured, live ? partner.Measured : PlayerMenuFit.Keep);
            return fit == PlayerMenuFit.AutoSize && !guard.Owns ? PlayerMenuFit.DropSpacing : fit;
        }

        // What a measurement of the text reads: the size TMP measures at is fontSizeMax while it auto-sizes.
        private static PlayerMenuFitRule.FitKey Key(TMP_Text text, string content, Rect rect, float spacing)
        {
            bool autoSizing = text.enableAutoSizing;
            return new PlayerMenuFitRule.FitKey(content, rect.width, rect.height, autoSizing,
                autoSizing ? text.fontSizeMax : text.fontSize, spacing, (int)text.fontStyle);
        }

        // The consumer's auto-size back (off, min, max, then size); nothing for a text the guard never auto-sized.
        private static void ReleaseAutoSize(TextGuard guard)
        {
            if (!guard.AutoOn)
                return;

            guard.AutoOn = false;
            if (guard.Text != null)
                PlayerMenuTextFit.RestoreAutoSize(guard.Text, guard.StockMin, guard.StockMax, guard.StockSize);
        }

        // Detach: the consumer's auto-size back, before the ledger hands the spacing back.
        private static void ReleaseGuard(Styled record)
        {
            if (record.Guard != null)
                ReleaseAutoSize(record.Guard);
        }

        // One guard pass after the frame's layout (from the place tick): Refresh runs before the canvas layout rebuild, so a label
        // built or shown this frame was measured against a rect not laid out yet. Bounded: what it still finds unsettled waits for
        // the next Refresh.
        private void PostLayout()
        {
            _writing = true;
            try
            {
                FitTexts();
                ReportShortSlots();
            }
            finally
            {
                _writing = false;
                _recheck = false;
            }
        }

        // A slot shorter than its text's line box at the floor, reported once per text and only after the frame's layout: a text the
        // menu builds is laid out in its own font, and Refresh measures it in that rect right after the walk gives it the theme's;
        // a layout-sized slot then grows to the theme's line box, so only a fixed one is still short here.
        private void ReportShortSlots()
        {
            for (int i = 0; i < _styled.Count; i++)
            {
                TextGuard guard = _styled[i].Guard;
                if (guard == null || !guard.Short || guard.ReportedShort || guard.Text == null || !guard.Text.isActiveAndEnabled)
                    continue;

                guard.ReportedShort = true;
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Immersive player menu text '{guard.Text.name}' is shorter than its line box at the floor size ({guard.Floor}): TMP draws nothing for it until the prefab slot is taller.");
            }
        }

        /// <summary>
        /// Inks one text per character from <c>OnPreRenderText</c> (every mesh build, before the upload). Each visible character's
        /// four vertices take the look's ink, keeping each vertex's alpha times the ink's: a character whose colour differs from the
        /// text's own takes the marked ink when the look has one; a Danger one takes Warning unless the text is never warned (the
        /// wallet, headers, node names). A metric line's label words (its Accent-tagged characters) take the look's ink and each value
        /// the metric value ink by its label (<see cref="VisorPlayerMenuLook.MetricValueInk"/>). The text's own colour is never
        /// written; <see cref="Unhook"/> queues one rebuild, which draws the consumer's colours again.
        /// </summary>
        private sealed class TextInk
        {
            private const string CostLabel = "COST";

            private readonly VisorPlayerMenuAttachment _owner;
            private readonly TMP_Text _text;
            private readonly bool _metric;
            private readonly bool _warnable;
            private readonly Action<TMP_TextInfo> _recolor;
            private bool _set;
            private VisorMenuInk _ink;
            private VisorMenuInk _marked;
            private VisorMenuState _state;

            private TextInk(VisorPlayerMenuAttachment owner, TMP_Text text, bool metric, bool warnable)
            {
                _owner = owner;
                _text = text;
                _metric = metric;
                _warnable = warnable;
                _recolor = Recolor;
            }

            /// <summary>Hooks <paramref name="text"/>; the first <see cref="Set"/> queues the rebuild that shows the inks.</summary>
            internal static TextInk Hook(VisorPlayerMenuAttachment owner, TMP_Text text, bool metric, bool warnable)
            {
                var ink = new TextInk(owner, text, metric, warnable);
                text.OnPreRenderText += ink._recolor;
                return ink;
            }

            /// <summary>The look at the owner's state; a change queues one rebuild.</summary>
            internal void Set(in VisorMenuTextLook look, in VisorMenuState s)
            {
                if (_set && _ink.Equals(look.Ink) && _marked.Equals(look.MarkedInk) && Same(_state, s))
                    return;

                _set = true;
                _ink = look.Ink;
                _marked = look.MarkedInk;
                _state = s;
                if (_text != null)
                    _text.havePropertiesChanged = true;
            }

            /// <summary>Unhooks and queues a rebuild; nothing for a destroyed text.</summary>
            internal void Unhook()
            {
                if (_text == null)
                    return;
                _text.OnPreRenderText -= _recolor;
                _text.havePropertiesChanged = true;
            }

            private void Recolor(TMP_TextInfo info)
            {
                TMP_CharacterInfo[] characters = info?.characterInfo;
                TMP_MeshInfo[] meshes = info?.meshInfo;
                if (!_set || characters == null || meshes == null)
                    return;

                PlayerMenuPalette palette = _owner._palette;
                Color32 own = _text.color;
                bool marks = _marked.Kind != VisorMenuInkKind.None;
                bool inLabel = false;
                bool cost = false;
                int match = 0;
                int count = Mathf.Min(info.characterCount, characters.Length);
                for (int i = 0; i < count; i++)
                {
                    TMP_CharacterInfo character = characters[i];
                    if (!character.isVisible || character.elementType != TMP_TextElementType.Character)
                        continue;

                    int mesh = character.materialReferenceIndex;
                    if (mesh < 0 || mesh >= meshes.Length)
                        continue;
                    Color32[] colors = meshes[mesh].colors32;
                    int vertex = character.vertexIndex;
                    if (colors == null || vertex < 0 || vertex + 3 >= colors.Length)
                        continue;

                    Color32 stock = character.color;
                    PlayerMenuTone tone = palette.Tone(PlayerMenuRgb.FromBytes(stock.r, stock.g, stock.b));
                    VisorMenuInk ink;
                    if (_metric)
                    {
                        if (tone == PlayerMenuTone.Accent)
                        {
                            // A label word: matched against COST as it goes, without building a string.
                            if (!inLabel)
                            {
                                inLabel = true;
                                match = 0;
                            }

                            match = match >= 0 && match < CostLabel.Length && character.character == CostLabel[match] ? match + 1 : -1;
                            ink = _ink;
                        }
                        else
                        {
                            if (inLabel)
                            {
                                cost = match == CostLabel.Length;
                                inLabel = false;
                            }

                            VisorMenuState value = _state;
                            value.Danger = tone == PlayerMenuTone.Danger;
                            value.Complete |= tone == PlayerMenuTone.Highlight;
                            ink = VisorPlayerMenuLook.MetricValueInk(cost ? CostLabel : null, value);
                        }
                    }
                    else
                    {
                        ink = marks && (stock.r != own.r || stock.g != own.g || stock.b != own.b) ? _marked : _ink;
                        if (_warnable && tone == PlayerMenuTone.Danger && ink.Kind != VisorMenuInkKind.Warning)
                            ink = new VisorMenuInk(VisorMenuInkKind.Warning, ink.Level);
                    }

                    Color32 colour = Colour(ink);
                    for (int v = vertex; v < vertex + 4; v++)
                        colors[v] = new Color32(colour.r, colour.g, colour.b, (byte)(colors[v].a * colour.a / 255));
                }
            }
        }
    }
}
