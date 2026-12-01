using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One line of frame text on the glass plane: a TMP text at a cap height in frame px, in a colour at a level, its
    /// baseline sheared with the frame line it sits on. The shear moves each visible character's vertices in
    /// <c>OnPreRenderText</c>, so it holds through every mesh build and costs nothing between them; it is re-applied only
    /// when it changes.
    /// <para>Every label draws with a copy of its font's material that adds the frame's dark edge: a black TMP outline
    /// <see cref="VisorFrameEdge.TextFit"/> frame px wide, the face dilated by half of it so the whole band lies outside
    /// the glyph, at <see cref="VisorFrameEdge.OutlineColour"/>'s alpha times the label's. A heavy label's face is dilated so
    /// each glyph edge sits <see cref="ImmersiveStyle.HeavyEdgePx"/> frame px further out as well, and its edge is cut so that step and the
    /// width together stay within the font's atlas padding. One copy serves every label of a font
    /// material at one dilate and outline and lives as long as the glass layer, so the light's stencil copy of it lives and
    /// dies with it: both go with the layer, and a light dropped earlier leaves the copy for its next one. A font material
    /// with no SDF face draws as it is.</para>
    /// <para>A top-line label has two faces: vanilla's 3270 while the game has it (<see cref="VisorTopLineFont"/>), else
    /// none, and its own font. Each string it is given picks one face for the whole of it
    /// (<see cref="VisorTopLineGlyphs"/>), so the choice runs when a text changes, never a frame; a change of face swaps the
    /// font, size, edged material (the light's copy of it while a light exists) and spacing together. Its own font at its
    /// own size is what it draws when the 3270 cannot be had. Its glow band (<see cref="AddBand"/>) is computed from its
    /// face's advance, so nothing is measured for it.</para>
    /// </summary>
    internal sealed class VisorFrameLabel
    {
        private const float ShearTolerance = 1e-3f;
        private const float BendTolerance = 1e-7f; // a bend is about 5e-4 per px squared
        private static readonly List<EdgeCopy> EdgeCopies = new List<EdgeCopy>(8);
        private static bool _copiesDropWithLayer;

        private readonly TextMeshProUGUI _text;
        private readonly float _cap;
        private readonly TextAlignmentOptions _alignment;
        private readonly Face _primary; // a top-line label's 3270 face while the game has it; else null
        private readonly Face _own; // its own font's face
        private readonly bool _topLine;
        private Face _face; // the face it draws in
        private VisorHudLight _light;
        private float _spacing; // frame px after each glyph
        private string _value;
        private string _whole; // the text SetText(string, int) shows a start of; its drawn characters fill _chars
        private int _wholeLength;
        private int _drawnLength; // the characters it draws now
        private char[] _chars = Array.Empty<char>(); // the characters SetText(char[], int) last wrote, the first _charCount
        private int _charCount = -1;
        private Color32 _colour;
        private float _level;
        private float _shear;
        private float _pivot;
        private float _bend;
        private float _frameX = float.NaN;
        private float _frameY = float.NaN;
        private Vector2 _position = new Vector2(float.NaN, float.NaN);

        /// <param name="parent">The surface's root on the plane.</param>
        /// <param name="font">The Hairline font, or the consumer's vanilla font when the bundle has none.</param>
        /// <param name="cap">Cap height, frame px.</param>
        /// <param name="level">Its level: alpha 0.95 times this (<see cref="SetLevel"/>).</param>
        /// <param name="alignment">A baseline alignment: the anchor is a point on the baseline.</param>
        /// <param name="colour">Its colour's rgb (<see cref="SetColour"/>).</param>
        /// <param name="heavy">Dilates the face as well; a font material with no SDF face draws as it is.</param>
        /// <param name="edgeClear">Frame px the edge's outer contour keeps inside the atlas padding; 0 keeps the cap's own rule.</param>
        /// <param name="topLine">A top-line text: in the 3270 while the game has it, a face chosen a string (see the class).</param>
        internal VisorFrameLabel(Transform parent, string name, TMP_FontAsset font, float cap, float level,
            TextAlignmentOptions alignment, Color32 colour, bool heavy = false, float edgeClear = 0f, bool topLine = false)
        {
            _colour = colour;
            _level = level;
            _cap = cap;
            _alignment = alignment;
            _topLine = topLine;
            _text = HairlineChrome.CreateText(parent, name, font, 1f, VisorFrameInk.ColourAt(colour, level), alignment);
            _text.rectTransform.anchorMin = _text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _text.richText = false;
            _text.maskable = false;
            _own = BuildFace(_text.font, cap, heavy, edgeClear, topLine);
            TMP_FontAsset primary = topLine ? VisorTopLineFont.Primary() : null;
            if (primary != null)
                _primary = BuildFace(primary, cap, heavy, edgeClear, true);
            Use(_primary ?? _own);
            _text.OnPreRenderText += Shear;
        }

        /// <summary>The text's level: alpha 0.95 times it, written on change.</summary>
        internal void SetLevel(float level)
        {
            _level = level;
            WriteColour();
        }

        /// <summary>The text's colour at its level, written on change.</summary>
        internal void SetColour(Color32 colour)
        {
            _colour = colour;
            WriteColour();
        }

        /// <summary>
        /// Extra advance after each glyph, frame px, written on change: TMP's <c>characterSpacing</c> is in hundredths of
        /// the font size, and it leaves the last glyph's out of the line's width, as the sheet does.
        /// </summary>
        internal void SetSpacing(float px)
        {
            _spacing = px;
            WriteSpacing();
        }

        /// <summary>
        /// The light's stencil-writing copy of the label's material (its face's edged copy, else the face's font
        /// material) while <paramref name="light"/> exists, else that material itself; kept for a later change of face.
        /// </summary>
        internal void UseLight(VisorHudLight light)
        {
            _light = light;
            WriteMaterial();
        }

        /// <summary>Writes <paramref name="value"/> when it differs; true when it did.</summary>
        internal bool SetText(string value)
        {
            if (_whole == null && string.Equals(value, _value, StringComparison.Ordinal))
                return false;
            _value = value;
            _whole = null;
            _charCount = -1;
            string drawn = Drawn(value);
            _drawnLength = drawn != null ? drawn.Length : 0;
            _text.text = drawn;
            return true;
        }

        /// <summary>
        /// Shows the first <paramref name="count"/> characters of <paramref name="whole"/> as drawn, the face chosen on the
        /// whole of it so a printing line keeps one face; true when what shows changed. Allocation-free while
        /// <paramref name="whole"/> is unchanged.
        /// </summary>
        internal bool SetText(string whole, int count)
        {
            if (_whole == null || !string.Equals(whole, _whole, StringComparison.Ordinal))
            {
                _whole = whole ?? string.Empty;
                _value = null;
                string drawn = Drawn(_whole);
                if (_chars.Length < drawn.Length)
                    _chars = new char[Math.Max(drawn.Length, 2 * _chars.Length)];
                drawn.CopyTo(0, _chars, 0, drawn.Length);
                _wholeLength = drawn.Length;
                _charCount = -1;
            }

            count = Math.Max(0, Math.Min(count, _wholeLength));
            if (count == _charCount)
                return false;
            _charCount = count;
            _drawnLength = count;
            _text.SetCharArray(_chars, 0, count);
            return true;
        }

        /// <summary>
        /// Writes the first <paramref name="length"/> (above 0) of <paramref name="chars"/> when they differ from the
        /// characters this last wrote; true when it did. Allocation-free once its copy holds that many. It writes them as
        /// they are, so a top-line label is given strings.
        /// </summary>
        internal bool SetText(char[] chars, int length)
        {
            if (length == _charCount)
            {
                int i = 0;
                while (i < length && chars[i] == _chars[i])
                    i++;
                if (i == length)
                    return false;
            }

            if (_chars.Length < length)
                _chars = new char[Math.Max(length, 2 * _chars.Length)];
            Array.Copy(chars, _chars, length);
            _charCount = length;
            _drawnLength = length;
            _value = null;
            _whole = null;
            _text.SetCharArray(chars, 0, length);
            return true;
        }

        /// <summary>
        /// The text's width, frame px; 0 when it has no visible character (TMP's bounds of such a text are a huge negative
        /// width). One mesh build now, so call it only after the text changed.
        /// </summary>
        internal float Measure()
        {
            _text.ForceMeshUpdate(true);
            TMP_TextInfo info = _text.textInfo;
            for (int i = 0; i < info.characterCount; i++)
            {
                if (info.characterInfo[i].isVisible)
                    return Math.Max(0f, _text.textBounds.size.x);
            }

            return 0f;
        }

        internal void Show(bool shown)
        {
            if (_text.enabled != shown)
                _text.enabled = shown;
        }

        /// <summary>
        /// Anchors the baseline at frame point (<paramref name="frameX"/>, <paramref name="frameY"/>) and leans it by
        /// <paramref name="slope"/> (frame dy/dx) about the column <paramref name="pivot"/> px right of the anchor; a
        /// <paramref name="bend"/> (frame dy per px squared) lowers the baseline further by <paramref name="bend"/> times the
        /// squared distance from that column.
        /// </summary>
        internal void Place(float frameX, float frameY, float slope, float pivot, float bend = 0f)
        {
            _frameX = frameX;
            _frameY = frameY;
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            var position = new Vector2(x, y);
            if (position != _position)
            {
                _position = position;
                _text.rectTransform.anchoredPosition = position;
            }

            float shear = -slope;
            float lean = -bend;
            if (Math.Abs(shear - _shear) <= ShearTolerance && Math.Abs(pivot - _pivot) <= ShearTolerance
                && Math.Abs(lean - _bend) <= BendTolerance)
                return;
            _shear = shear;
            _pivot = pivot;
            _bend = lean;
            _text.havePropertiesChanged = true;
        }

        /// <summary>
        /// Adds the label's glow band to <paramref name="strokes"/> while it shows text (<see cref="VisorFrameStrokes.GlowBand"/>):
        /// through the middle of its caps along its lean, from its first cell's left edge to its last one's right, its cap
        /// wide, at its level times <see cref="VisorHudLightModel.TextCoverage"/>, in its colour. The cells come from its
        /// face's advance and its spacing (the top line's faces are monospaced).
        /// </summary>
        internal void AddBand(VisorFrameStrokes strokes)
        {
            if (!_text.enabled || _drawnLength <= 0 || !(_level > 0f) || float.IsNaN(_frameX))
                return;
            float width = _drawnLength * _face.AdvancePerCap * _cap + (_drawnLength - 1) * _spacing;
            float left = _alignment == TextAlignmentOptions.BaselineRight ? _frameX - width
                : _alignment == TextAlignmentOptions.Baseline ? _frameX - width * 0.5f : _frameX;
            float right = left + width;
            strokes.GlowBand(left, MidCap(left), right, MidCap(right), _level * VisorHudLightModel.TextCoverage, _cap, _colour);
        }

        // The middle of the caps over frame column x: the baseline there as the shear and bend lean it, half a cap up.
        private float MidCap(float x) => _frameY - VisorLabelLean.Offset(x - _frameX - _pivot, _shear, _bend) - _cap * 0.5f;

        private void Shear(TMP_TextInfo info)
        {
            if ((_shear == 0f && _bend == 0f) || info == null || info.characterInfo == null || info.meshInfo == null)
                return;

            TMP_CharacterInfo[] characters = info.characterInfo;
            TMP_MeshInfo[] meshes = info.meshInfo;
            int count = Math.Min(info.characterCount, characters.Length);
            for (int i = 0; i < count; i++)
            {
                ref TMP_CharacterInfo character = ref characters[i];
                if (!character.isVisible)
                    continue;
                int mesh = character.materialReferenceIndex;
                if (mesh < 0 || mesh >= meshes.Length)
                    continue;
                Vector3[] vertices = meshes[mesh].vertices;
                int vertex = character.vertexIndex;
                if (vertices == null || vertex < 0 || vertex + 3 >= vertices.Length)
                    continue;
                for (int k = 0; k < 4; k++)
                    vertices[vertex + k].y += VisorLabelLean.Offset(vertices[vertex + k].x - _pivot, _shear, _bend);
            }
        }

        // The face of font at cap: its size, its edged copy for a material with an SDF face, its advance per px of cap, and
        // on the top line its glyph answers.
        private static Face BuildFace(TMP_FontAsset font, float cap, bool heavy, float edgeClear, bool topLine)
        {
            FaceInfoOf(font, out float capLine, out float pointSize, out float scale);
            var face = new Face
            {
                Font = font, Size = VisorFrameCompassModel.FontSizeForCap(cap, capLine, pointSize, scale),
                AdvancePerCap = AdvancePerCapOf(font, capLine), Glyphs = topLine ? VisorTopLineFont.Of(font) : null,
            };
            Material source = font != null ? font.material : null;
            if (EdgePerDilate(source, face.Size, pointSize, scale, out float edgePerDilate))
            {
                float heavyEdge = heavy ? ImmersiveStyle.HeavyEdgePx : 0f;
                float outline = VisorFrameEdge.Outline(VisorFrameEdge.TextFit(cap, heavyEdge, edgePerDilate, edgeClear), edgePerDilate);
                float dilate = source.GetFloat(ShaderUtilities.ID_FaceDilate) + heavyEdge / edgePerDilate + outline;
                face.Edged = AcquireEdged(source, dilate, outline);
            }

            return face;
        }

        // The advance of the font's 'H' per px of cap (its glyph metrics and cap line share the face's units); the frame's
        // default without either.
        private static float AdvancePerCapOf(TMP_FontAsset font, float capLine)
        {
            if (font != null && capLine > 0f && font.characterLookupTable != null
                && font.characterLookupTable.TryGetValue('H', out TMP_Character h) && h.glyph != null)
                return h.glyph.metrics.horizontalAdvance / capLine;
            return ImmersiveStyle.DefaultAdvancePerCap;
        }

        private static void FaceInfoOf(TMP_FontAsset font, out float capLine, out float pointSize, out float scale)
        {
            capLine = pointSize = scale = 0f;
            if (font == null)
                return;
            capLine = font.faceInfo.capLine;
            pointSize = font.faceInfo.pointSize;
            scale = font.faceInfo.scale;
        }

        // The text as drawn: on the top line, value in the face chosen for the whole of it (that face then drawn in), each
        // character that face lacks replaced; elsewhere value itself.
        private string Drawn(string value)
        {
            if (!_topLine)
                return value;
            bool primary = VisorTopLineGlyphs.Choose(value, _primary?.Glyphs, _own.Glyphs, out string drawn);
            Face face = primary ? _primary : _own;
            if (!ReferenceEquals(face, _face))
                Use(face);
            return drawn;
        }

        // Draws in face: its font, size and material, and the spacing in that size.
        private void Use(Face face)
        {
            _face = face;
            if (!ReferenceEquals(_text.font, face.Font))
                _text.font = face.Font;
            if (_text.fontSize != face.Size)
                _text.fontSize = face.Size;
            WriteMaterial();
            WriteSpacing();
        }

        private void WriteMaterial()
        {
            Material own = _face.Edged != null ? _face.Edged : _face.Font != null ? _face.Font.material : null;
            Material wanted = _light != null ? _light.TextMaterial(own) : own;
            if (wanted != null && !ReferenceEquals(_text.fontSharedMaterial, wanted))
                _text.fontSharedMaterial = wanted;
        }

        private void WriteSpacing()
        {
            float spacing = _text.fontSize > 0f ? _spacing * 100f / _text.fontSize : 0f;
            if (_text.characterSpacing != spacing)
                _text.characterSpacing = spacing;
        }

        private void WriteColour()
        {
            Color colour = VisorFrameInk.ColourAt(_colour, _level);
            if (_text.color != colour)
                _text.color = colour;
        }

        // TMP's SDF face: a _FaceDilate of d moves each glyph edge out by d * _ScaleRatioA * _GradientScale atlas px (the
        // padding ShaderUtilities.GetPadding gives a dilated face; with ratios on and a thin face, _ScaleRatioA *
        // _GradientScale is the atlas padding, _GradientScale - 1), and one atlas px, sampled at pointSize and drawn at
        // fontSize, is fontSize * faceScale / pointSize frame px. So the edge moves
        //   edgePerDilate = _ScaleRatioA * _GradientScale * fontSize * faceScale / pointSize
        // frame px per unit of dilate, which is the atlas padding in frame px, and an _OutlineWidth of w spans
        // w * edgePerDilate either side of the dilated edge, reading the ratio TMP wrote when the label loaded the font.
        // False for a material with no SDF face to dilate and outline. The player menu's edged text materials read it too.
        internal static bool EdgePerDilate(Material source, float fontSize, float pointSize, float faceScale, out float edgePerDilate)
        {
            edgePerDilate = 0f;
            if (source == null || !(pointSize > 0f) || !source.HasProperty(ShaderUtilities.ID_FaceDilate)
                || !source.HasProperty(ShaderUtilities.ID_GradientScale) || !source.HasProperty(ShaderUtilities.ID_ScaleRatio_A)
                || !source.HasProperty(ShaderUtilities.ID_OutlineWidth) || !source.HasProperty(ShaderUtilities.ID_OutlineColor))
                return false;

            edgePerDilate = source.GetFloat(ShaderUtilities.ID_ScaleRatio_A) * source.GetFloat(ShaderUtilities.ID_GradientScale)
                * fontSize * faceScale / pointSize;
            return edgePerDilate > 0f && !float.IsInfinity(edgePerDilate);
        }

        // The copy of source at dilate and outline, made for its first label and shared by the rest until the layer's end
        // destroys it.
        private static Material AcquireEdged(Material source, float dilate, float outline)
        {
            for (int i = 0; i < EdgeCopies.Count; i++)
            {
                EdgeCopy entry = EdgeCopies[i];
                if (ReferenceEquals(entry.Source, source) && entry.Dilate == dilate && entry.Outline == outline)
                    return entry.Copy;
            }

            var copy = new Material(source) { name = source.name + " (Edge)" };
            copy.SetFloat(ShaderUtilities.ID_FaceDilate, dilate);
            copy.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
            copy.SetColor(ShaderUtilities.ID_OutlineColor, VisorFrameEdge.OutlineColour);
            copy.EnableKeyword("OUTLINE_ON"); // the mobile SDF shaders draw an outline only under it; the full one always does
            EdgeCopies.Add(new EdgeCopy { Source = source, Dilate = dilate, Outline = outline, Copy = copy });
            if (!_copiesDropWithLayer)
            {
                ImmersiveFrame.LayerDestroying += DropEdged;
                _copiesDropWithLayer = true;
            }

            return copy;
        }

        // Every label lives under the layer, so none outlives it, and no copy either.
        private static void DropEdged()
        {
            for (int i = 0; i < EdgeCopies.Count; i++)
                UnityEngine.Object.Destroy(EdgeCopies[i].Copy);
            EdgeCopies.Clear();
        }

        private sealed class EdgeCopy
        {
            internal Material Source;
            internal float Dilate;
            internal float Outline;
            internal Material Copy;
        }

        // One face a label draws in: its font at the label's cap, its edged copy (null for a material with no SDF face),
        // its advance per px of cap and, on the top line, its glyph answers.
        private sealed class Face
        {
            internal TMP_FontAsset Font;
            internal float Size;
            internal Material Edged;
            internal float AdvancePerCap;
            internal IVisorGlyphFace Glyphs;
        }
    }
}
