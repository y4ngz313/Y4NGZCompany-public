using System;
using TMPro;
using UnityEngine;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One slot's bar on the glass, under a canvas of its own inside the root that fades it (the frame hotbar's row, or
    /// the vitals' utility slot), so a new number re-batches only that canvas: the ten ticks (a charge, or a gun of more
    /// than <see cref="VisorHotbarGauge.MaxBlocks"/> rounds) or the ammo blocks as authored mesh parts
    /// (<see cref="ImmersiveThemePackage.HotbarBarParts"/>), each group made the first time the slot needs it and hidden
    /// while the other draws, and its number. A low charge (<see cref="VisorFrameHotbarBars.ChargeLow"/>) draws its lit
    /// ticks and number in the warning colour and its mark, the small warning triangle, made the first time a low charge
    /// draws while the bundle holds it; without it only the colours change. A gun's 0 draws in the warning colour
    /// (<see cref="VisorFrameHotbarBars.NumberWarns"/>).
    /// The block group is block 0 once filled per round of the capacity, and once open per round while an empty round's
    /// outline is hollow (<see cref="VisorFrameHotbarBars.Hollow"/>); a new capacity or hollowness builds a new group,
    /// then destroys the old one's graphics. A chainsaw waiting for its pulls draws its prompt instead
    /// (<see cref="SetPrompt"/>): the word PULL, the reload key's picture (<see cref="VisorFrameKeyCap"/>) and the pulls,
    /// all in the warning colour, made the first time the slot needs them. Where and how bright each part draws is
    /// <see cref="VisorFrameHotbarBars"/>'; the ticks and blocks are never scaled, only moved and stretched in their own x,
    /// so their height, stroke and the number's cap keep their size at any fit. The digits are monospaced, so the label is
    /// measured once per digit count; the word once, the pulls as they change, the key as it changes. Nothing here has an
    /// alpha of its own: every level is a vertex colour under the root's group.
    /// </summary>
    internal sealed class VisorFrameHotbarBar
    {
        private const int FilledPart = VisorFrameHotbarBars.Ticks; // its index in the copied parts
        private const int OpenPart = VisorFrameHotbarBars.Ticks + 1;
        internal const int MarkPart = OpenPart + 1; // after the bar parts; null without the small warning triangle
        private const string PullWord = "PULL";

        private readonly Transform _root;
        private readonly VisorMeshPart[] _parts;
        private readonly TMP_FontAsset _font;
        private readonly Sprite _sheet;
        private readonly VisorFrameLabel _number;
        private readonly float[] _digitWidths = new float[3]; // the label's width per digit count, 0 until measured
        private VisorFrameMeshPair _ticks;
        private VisorFrameMeshPair _blocks;
        private VisorFrameMeshPair _mark; // a low charge's triangle
        private VisorFrameLabel _word; // the prompt's PULL, made with its pulls and key
        private VisorFrameLabel _pulls;
        private VisorFrameKeyCap _key;
        private float _wordWidth;
        private float _pullsWidth;
        private VisorHudLight _light;
        private int _capacity; // the block group's blocks
        private bool _hollow; // the block group carries the open outlines
        private int _shownNumber = -1;

        /// <param name="root">The bar's canvas under the root that fades it.</param>
        /// <param name="parts">The bar parts and the mark as <see cref="CopyParts"/> returns them.</param>
        /// <param name="font">The frame's font.</param>
        /// <param name="sheet">The sprite sheet a prompt's key is cut from, or null: the key's label alone draws.</param>
        /// <param name="light">The light the root draws under, or null.</param>
        internal VisorFrameHotbarBar(Transform root, VisorMeshPart[] parts, TMP_FontAsset font, Sprite sheet, VisorHudLight light)
        {
            _root = root;
            _parts = parts;
            _font = font;
            _sheet = sheet;
            _light = light;
            _number = new VisorFrameLabel(root, "BarNumber", font, VisorFrameHotbarBars.NumberCap, 0f,
                TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame);
            _number.UseLight(light);
        }

        /// <summary>
        /// The bar parts' arrays copied out of the bundle, in <see cref="ImmersiveThemePackage.HotbarBarParts"/>' order, then
        /// the low charge's mark (<see cref="ImmersiveThemePackage.WarningTriangleSmall"/>), null while the bundle lacks it or
        /// it fails its check (<see cref="ImmersiveThemePackage.DrawsWarningTriangleSmall"/>); null while the bundle lacks a
        /// bar part or one fails its content check (<see cref="ImmersiveThemePackage.DrawsHotbarBars"/>).
        /// </summary>
        internal static VisorMeshPart[] CopyParts()
        {
            if (!ImmersiveThemePackage.DrawsHotbarBars(ThemeBundlePrefabAssets.Instance))
                return null;

            string[] names = ImmersiveThemePackage.HotbarBarParts;
            var parts = new VisorMeshPart[names.Length + 1];
            for (int i = 0; i < names.Length; i++)
            {
                parts[i] = ImmersiveThemePackage.Part(names[i]);
                if (parts[i] == null)
                    return null;
            }

            if (ImmersiveThemePackage.DrawsWarningTriangleSmall(ThemeBundlePrefabAssets.Instance))
                parts[MarkPart] = ImmersiveThemePackage.Part(ImmersiveThemePackage.WarningTriangleSmall);
            return parts;
        }

        /// <summary>
        /// Shows slot <paramref name="slot"/>'s number with its text and, for a new number, hands <paramref name="bars"/>
        /// its width from the label measured once per digit count; the bar is placed after it.
        /// </summary>
        internal void SetNumber(VisorFrameHotbarBars bars, int slot)
        {
            HidePrompt();
            _number.Show(true);
            int number = bars.Number(slot);
            if (number == _shownNumber)
                return;

            _shownNumber = number;
            _number.SetText(bars.Text(slot));
            int digits = VisorFrameHotbarBars.Digits(number) - 1;
            if (!(_digitWidths[digits] > 0f))
                _digitWidths[digits] = _number.Measure();
            bars.SetNumberWidth(slot, _digitWidths[digits]);
        }

        /// <summary>
        /// Shows slot <paramref name="slot"/>'s pull prompt, its key the bound <paramref name="reload"/> (null or empty: none),
        /// and hands <paramref name="bars"/> its widths; the prompt is placed after it. The bar and its number hide.
        /// </summary>
        internal void SetPrompt(VisorFrameHotbarBars bars, int slot, string reload)
        {
            _number.Show(false);
            Enable(_ticks, false);
            Enable(_blocks, false);
            Enable(_mark, false);
            if (_word == null)
            {
                _word = PromptLabel("PullWord");
                _word.SetSpacing(VisorFrameHotbarBars.PullSpacing);
                _word.SetText(PullWord);
                _wordWidth = _word.Measure();
                _pulls = PromptLabel("Pulls");
                _key = new VisorFrameKeyCap(_root, "PullKey", _font, _sheet, _light);
                _key.SetInk(ImmersiveStyle.Warning, 1f);
            }

            if (_pulls.SetText(bars.PullText(slot)))
                _pullsWidth = _pulls.Measure();
            _key.SetLabel(reload);
            bars.SetPromptWidths(slot, _wordWidth, _key.Shown ? _key.Width : 0f, _key.Shown ? _key.MinWidth : 0f, _pullsWidth);
        }

        /// <summary>A prompt's bound reload key; true when its picture changed, so the slot draws again. False before the slot first drew a prompt.</summary>
        internal bool SetKey(string reload) => _key != null && _key.SetLabel(reload);

        /// <summary>
        /// Draws slot <paramref name="slot"/>'s bar or prompt at <paramref name="place"/> (after <see cref="SetNumber"/> or
        /// <see cref="SetPrompt"/>), at fit <paramref name="scale"/> and at the levels of lit weight <paramref name="lit"/>
        /// (<see cref="Light"/>); a prompt is at full warning whatever the selection. A low charge's lit ticks take the
        /// warning colour and its mark stands at the place's mark.
        /// </summary>
        internal void Draw(VisorFrameHotbarBars bars, int slot, in VisorHotbarBarPlace place, float lit, float scale)
        {
            if (bars.Kind(slot) == VisorHotbarGaugeKind.Pull)
            {
                DrawPrompt(place);
                return;
            }

            _number.SetColour(bars.NumberWarns(slot) ? ImmersiveStyle.Warning : ImmersiveStyle.Frame);
            _number.Place(place.NumberX, place.Baseline, 0f, 0f);

            bool ticks = bars.Ticked(slot);
            if (ticks)
                PlaceTicks(bars, slot, place, scale);
            else
                PlaceBlocks(bars, slot, place, scale);
            bool marked = PlaceMark(place);
            Light(bars, slot, lit);
            Enable(_ticks, ticks);
            Enable(_blocks, !ticks);
            Enable(_mark, marked);
        }

        /// <summary>
        /// Slot <paramref name="slot"/>'s levels alone at lit weight <paramref name="lit"/>, 0 resting to 1 held: the
        /// number's (<see cref="VisorFrameHotbarBars.NumberLevel"/>, a low charge's mark at it too) and each tick's or
        /// block's, each written only on change; nothing for a prompt. <see cref="Draw"/> calls it once placed, and a fade
        /// each frame the weight moves, with no placement.
        /// </summary>
        internal void Light(VisorFrameHotbarBars bars, int slot, float lit)
        {
            if (bars.Kind(slot) == VisorHotbarGaugeKind.Pull)
                return;

            float numberLevel = bars.NumberLevel(lit, slot);
            _number.SetLevel(numberLevel);
            bool ticks = bars.Ticked(slot);
            VisorFrameMeshPair pair = ticks ? _ticks : _blocks;
            long start = VisorFrameCost.Begin();
            VisorMeshGroup group = pair.Group;
            bool changed = false;
            if (ticks)
            {
                for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
                    changed |= group.SetLevel(i, bars.TickLevel(lit, slot, i));
            }
            else
            {
                for (int i = 0; i < _capacity; i++)
                {
                    changed |= group.SetLevel(i, bars.FilledLevel(lit, slot, i, _hollow));
                    if (_hollow)
                        changed |= group.SetLevel(_capacity + i, bars.OpenLevel(lit, slot, i));
                }
            }

            if (changed)
                Dirty(pair);
            if (_mark != null && bars.ChargeLow(slot) && _mark.Group.SetLevel(0, numberLevel))
                Dirty(_mark);
            VisorFrameCost.End(VisorFrameCost.Mesh, start);
        }

        /// <summary>Hides the bar, its number, its mark and any prompt.</summary>
        internal void Hide()
        {
            _number.Show(false);
            Enable(_ticks, false);
            Enable(_blocks, false);
            Enable(_mark, false);
            HidePrompt();
        }

        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            _ticks?.UseLight(light);
            _blocks?.UseLight(light);
            _mark?.UseLight(light);
            _number.UseLight(light);
            _word?.UseLight(light);
            _pulls?.UseLight(light);
            _key?.UseLight(light);
        }

        // The word (on the fit's first step only), the key and the pulls on the prompt's baseline, leaning with it. A key not
        // cut draws at its own width, never the place's difference of two x, which can fall short of it and cut its text.
        private void DrawPrompt(in VisorHotbarBarPlace place)
        {
            bool word = place.Fit == VisorPullFit.Whole;
            _word.Show(word);
            if (word)
                _word.Place(place.Left, place.OriginY + place.Shear * (place.Left - place.OriginX), place.Shear, 0f);
            _pulls.Place(place.NumberX, place.Baseline, place.Shear, 0f);
            _pulls.Show(true);
            if (place.InkRight > place.OriginX)
                _key.Draw(place.OriginX, place.Fit == VisorPullFit.Cut ? place.InkRight - place.OriginX : _key.Width, place.OriginX,
                    place.OriginY, place.Shear);
            else
                _key.Hide();
        }

        private void HidePrompt()
        {
            if (_word == null)
                return;

            _word.Show(false);
            _pulls.Show(false);
            _key.Hide();
        }

        private VisorFrameLabel PromptLabel(string name)
        {
            var label = new VisorFrameLabel(_root, name, _font, VisorFrameHotbarBars.NumberCap, 1f,
                TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Warning);
            label.UseLight(_light);
            return label;
        }

        // The tick group, placed, each tick moved to its pitch and a low charge's lit ones in the warning colour.
        private void PlaceTicks(VisorFrameHotbarBars bars, int slot, in VisorHotbarBarPlace place, float scale)
        {
            if (_ticks == null)
            {
                var ticks = new VisorMeshPart[VisorFrameHotbarBars.Ticks];
                Array.Copy(_parts, ticks, ticks.Length);
                _ticks = Create("TickBar", new VisorMeshGroup(ticks));
            }

            _ticks.Place(place.OriginX, place.OriginY, place.Shear);
            long start = VisorFrameCost.Begin();
            VisorMeshGroup group = _ticks.Group;
            bool changed = false;
            for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
            {
                changed |= group.Reshape(i, VisorFrameHotbarBars.TickShift(i, scale), 0f);
                changed |= group.SetInk(i, bars.TickWarns(slot, i) ? ImmersiveStyle.Warning : (Color32?)null);
            }

            if (changed)
                Dirty(_ticks);
            VisorFrameCost.End(VisorFrameCost.Mesh, start);
        }

        // The mark at the place's mark while it has one and the bundle holds the triangle, made the first time; false while
        // none draws.
        private bool PlaceMark(in VisorHotbarBarPlace place)
        {
            if (!place.Marked || _parts[MarkPart] == null)
                return false;

            if (_mark == null)
                _mark = Create("LowMark", new VisorMeshGroup(_parts[MarkPart]));
            _mark.Place(place.MarkX, place.MarkY, place.Shear);
            return true;
        }

        // The block group for the slot's capacity and hollowness, made anew when either changed, placed and each block
        // moved and stretched to its share of the span.
        private void PlaceBlocks(VisorFrameHotbarBars bars, int slot, in VisorHotbarBarPlace place, float scale)
        {
            int capacity = bars.Capacity(slot);
            bool hollow = VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(capacity, scale));
            if (_blocks == null || capacity != _capacity || hollow != _hollow)
            {
                var blocks = new VisorMeshPart[hollow ? 2 * capacity : capacity];
                for (int i = 0; i < capacity; i++)
                {
                    blocks[i] = _parts[FilledPart];
                    if (hollow)
                        blocks[capacity + i] = _parts[OpenPart];
                }

                VisorFrameMeshPair old = _blocks;
                _blocks = Create("BlockBar", new VisorMeshGroup(blocks));
                _capacity = capacity;
                _hollow = hollow;
                if (old != null)
                {
                    // Destroy lands at the frame's end: the old group stops drawing now.
                    VisorFrameUtility.Enable(old, false);
                    UnityEngine.Object.Destroy(old.Under.gameObject);
                    UnityEngine.Object.Destroy(old.Light.gameObject);
                }
            }

            _blocks.Place(place.OriginX, place.OriginY, place.Shear);
            long start = VisorFrameCost.Begin();
            VisorMeshGroup group = _blocks.Group;
            bool changed = false;
            for (int i = 0; i < capacity; i++)
            {
                VisorFrameHotbarBars.Block(i, capacity, scale, out float shift, out float stretch);
                changed |= group.Reshape(i, shift, stretch);
                if (hollow)
                    changed |= group.Reshape(capacity + i, shift, stretch);
            }

            if (changed)
                Dirty(_blocks);
            VisorFrameCost.End(VisorFrameCost.Mesh, start);
        }

        private VisorFrameMeshPair Create(string name, VisorMeshGroup group)
        {
            VisorFrameMeshPair pair = VisorFrameMeshPair.Create(_root, name, group);
            pair.UseLight(_light);
            return pair;
        }

        private static void Dirty(VisorFrameMeshPair pair)
        {
            pair.Under.SetVerticesDirty();
            pair.Light.SetVerticesDirty();
        }

        private static void Enable(VisorFrameMeshPair pair, bool on)
        {
            if (pair != null)
                VisorFrameUtility.Enable(pair, on);
        }
    }
}
