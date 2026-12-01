using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: what one <see cref="HairlineMinimapDialGraphic"/> draws.</summary>
    internal enum HairlineDialShape
    {
        /// <summary>A filled disc: the map's dark fill, or the mask's stencil with no feather.</summary>
        Disc,

        /// <summary>The ring on the map's edge and <see cref="HairlineUpgradesHudLook.DialTickCount"/> ticks inward from it.</summary>
        Dial,

        /// <summary>One ring per <see cref="HairlineUpgradesHudLook.RangeRingFractions"/>.</summary>
        RangeRings,
    }

    /// <summary>
    /// #1523 H5: the Hairline minimap's procedural circles, so no runtime texture is made or kept. The
    /// circle is the map's (<see cref="HairlineUpgradesHudLook.MapRadius"/> of this rect, inset like the
    /// radar), so it follows the rect's size and the consumer's boot squash without writes. Every edge
    /// fades to clear over <c>feather</c> (one 1080p pixel), which anti-aliases the hairlines; the mask's
    /// disc uses no feather, since a stencil is all or nothing. Drawn in the graphic's color with the
    /// default white texture; <see cref="Configure"/> dirties the mesh only on a change, and the mesh build
    /// writes straight into the pooled VertexHelper. The creator turns <c>raycastTarget</c> off.
    /// </summary>
    internal sealed class HairlineMinimapDialGraphic : MaskableGraphic
    {
        private const int Segments = 128;
        private const float Epsilon = 0.0001f;

        private HairlineDialShape _shape;
        private float _inset;
        private float _stroke;
        private float _feather;
        private float _pixel = 1f;

        /// <summary>
        /// Sets the shape, the map's <paramref name="inset"/> from this rect (local units), the stroke and
        /// feather (local units) and the local units per 1080p pixel the tick lengths scale by.
        /// </summary>
        internal void Configure(HairlineDialShape shape, float inset, float stroke, float feather, float pixel)
        {
            if (shape == _shape && Same(inset, _inset) && Same(stroke, _stroke) && Same(feather, _feather) && Same(pixel, _pixel))
                return;
            _shape = shape;
            _inset = Mathf.Max(0f, inset);
            _stroke = Mathf.Max(0f, stroke);
            _feather = Mathf.Max(0f, feather);
            _pixel = Mathf.Max(0f, pixel);
            SetVerticesDirty();
        }

        // Public: the referenced UnityEngine.UI is publicized.
        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            Rect rect = rectTransform.rect;
            float radius = HairlineUpgradesHudLook.MapRadius(rect.width, rect.height, _inset);
            if (radius <= 0f)
                return;

            Vector2 centre = rect.center;
            Color32 solid = color;
            Color32 clear = new Color32(solid.r, solid.g, solid.b, 0);

            switch (_shape)
            {
                case HairlineDialShape.Disc:
                    AddDisc(vh, centre, radius, solid, clear);
                    break;

                case HairlineDialShape.Dial:
                    if (_stroke <= 0f)
                        return;
                    AddRing(vh, centre, radius, solid, clear);
                    float inner = radius - _stroke * 0.5f;
                    for (int i = 0; i < HairlineUpgradesHudLook.DialTickCount; i++)
                    {
                        float length = HairlineUpgradesHudLook.DialTickLengthPx(i) * _pixel;
                        AddTick(vh, centre, HairlineUpgradesHudLook.DialTickAngleDegrees(i), inner - length, inner, solid, clear);
                    }
                    break;

                case HairlineDialShape.RangeRings:
                    if (_stroke <= 0f)
                        return;
                    float[] fractions = HairlineUpgradesHudLook.RangeRingFractions;
                    for (int i = 0; i < fractions.Length; i++)
                        AddRing(vh, centre, radius * fractions[i], solid, clear);
                    break;
            }
        }

        // A fan to the radius, then a band fading to clear over the feather.
        private void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color32 solid, Color32 clear)
        {
            int middle = vh.currentVertCount;
            vh.AddVert(new Vector3(centre.x, centre.y, 0f), solid, Vector4.zero);
            int edge = vh.currentVertCount;
            bool feathered = _feather > Epsilon;
            for (int i = 0; i <= Segments; i++)
            {
                Direction(i, out float x, out float y);
                vh.AddVert(new Vector3(centre.x + x * radius, centre.y + y * radius, 0f), solid, Vector4.zero);
                if (feathered)
                {
                    float outer = radius + _feather;
                    vh.AddVert(new Vector3(centre.x + x * outer, centre.y + y * outer, 0f), clear, Vector4.zero);
                }
            }

            int stride = feathered ? 2 : 1;
            for (int i = 0; i < Segments; i++)
            {
                int a = edge + i * stride;
                int b = a + stride;
                vh.AddTriangle(middle, b, a);
                if (feathered)
                    Quad(vh, a, b, a + 1, b + 1);
            }
        }

        // A band _stroke wide centred on radius, each edge fading to clear over the feather.
        private void AddRing(VertexHelper vh, Vector2 centre, float radius, Color32 solid, Color32 clear)
        {
            float inner = Mathf.Max(0f, radius - _stroke * 0.5f);
            float outer = radius + _stroke * 0.5f;
            float innerFade = Mathf.Max(0f, inner - _feather);
            float outerFade = outer + _feather;

            int start = vh.currentVertCount;
            for (int i = 0; i <= Segments; i++)
            {
                Direction(i, out float x, out float y);
                vh.AddVert(new Vector3(centre.x + x * innerFade, centre.y + y * innerFade, 0f), clear, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + x * inner, centre.y + y * inner, 0f), solid, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + x * outer, centre.y + y * outer, 0f), solid, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + x * outerFade, centre.y + y * outerFade, 0f), clear, Vector4.zero);
            }

            for (int i = 0; i < Segments; i++)
            {
                int a = start + i * 4;
                int b = a + 4;
                for (int band = 0; band < 3; band++)
                    Quad(vh, a + band, b + band, a + band + 1, b + band + 1);
            }
        }

        // A radial stroke from radius `from` to `to` at `degrees` clockwise from the top; its long sides fade over the feather.
        private void AddTick(VertexHelper vh, Vector2 centre, float degrees, float from, float to, Color32 solid, Color32 clear)
        {
            if (to <= from)
                return;

            float radians = degrees * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            var across = new Vector2(along.y, -along.x);
            float half = _stroke * 0.5f;
            float fade = half + _feather;

            int start = vh.currentVertCount;
            for (int end = 0; end < 2; end++)
            {
                Vector2 point = centre + along * (end == 0 ? from : to);
                vh.AddVert(point - across * fade, clear, Vector4.zero);
                vh.AddVert(point - across * half, solid, Vector4.zero);
                vh.AddVert(point + across * half, solid, Vector4.zero);
                vh.AddVert(point + across * fade, clear, Vector4.zero);
            }

            for (int band = 0; band < 3; band++)
                Quad(vh, start + band, start + 4 + band, start + band + 1, start + 4 + band + 1);
        }

        // Clockwise from the top, so segment 0 sits on a cardinal tick.
        private static void Direction(int segment, out float x, out float y)
        {
            float angle = segment * (Mathf.PI * 2f / Segments);
            x = Mathf.Sin(angle);
            y = Mathf.Cos(angle);
        }

        // Two triangles over a0-b0 (one edge) and a1-b1 (the next).
        private static void Quad(VertexHelper vh, int a0, int b0, int a1, int b1)
        {
            vh.AddTriangle(a0, b0, b1);
            vh.AddTriangle(a0, b1, a1);
        }

        private static bool Same(float a, float b) => Mathf.Abs(a - b) < Epsilon;
    }
}
