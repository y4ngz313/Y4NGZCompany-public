using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// #1523 K1: the Scan prefab's code-built sweep ring (<see cref="IHudScanView.SetSweep"/>). A circle centred on the
    /// rect's centre with a <see cref="Radius"/> of its own (local units, not the rect's size), so a growing ring keeps its
    /// <see cref="Thickness"/>, the stroke centred on the radius. Each edge fades to clear over <see cref="Feather"/>
    /// centred on the edge, so the drawn weight stays the thickness and a 1.5 px stroke does not alias. Drawn in the
    /// graphic's colour with the default white texture: no texture, no bundle asset. Setters dirty the mesh only on a
    /// change, and the mesh build writes straight into the pooled VertexHelper. The creator turns <c>raycastTarget</c> off.
    /// </summary>
    internal sealed class HudScanSweepRing : MaskableGraphic
    {
        private const int Segments = 128;

        // The unit circle clockwise from the top, Segments + 1 points (the last closes the ring), built once.
        private static readonly Vector2[] Circle = UnitCircle();

        private float _radius;
        private float _thickness;
        private float _feather;

        /// <summary>The stroke's centre line, in local units; 0 or less draws nothing.</summary>
        internal float Radius
        {
            get => _radius;
            set => Write(ref _radius, value);
        }

        /// <summary>The stroke's width across the radius, in local units; 0 or less draws nothing.</summary>
        internal float Thickness
        {
            get => _thickness;
            set => Write(ref _thickness, value);
        }

        /// <summary>The width each edge fades to clear over, centred on the edge, in local units (at most the thickness).</summary>
        internal float Feather
        {
            get => _feather;
            set => Write(ref _feather, value);
        }

        // Public: the referenced UnityEngine.UI is publicized (same as ContractHudLineArt).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_radius <= 0f || _thickness <= 0f)
                return;

            // Solid between the inner and outer solid radii, fading to clear half a feather past each edge.
            float half = _thickness * 0.5f;
            float ramp = Mathf.Min(_feather, _thickness) * 0.5f;
            float innerFade = Mathf.Max(0f, _radius - half - ramp);
            float innerSolid = Mathf.Max(0f, _radius - half + ramp);
            float outerSolid = _radius + half - ramp;
            float outerFade = _radius + half + ramp;

            Vector2 centre = rectTransform.rect.center;
            Color32 solid = color;
            var clear = new Color32(solid.r, solid.g, solid.b, 0);

            int start = vh.currentVertCount;
            for (int i = 0; i <= Segments; i++)
            {
                Vector2 unit = Circle[i];
                vh.AddVert(new Vector3(centre.x + unit.x * innerFade, centre.y + unit.y * innerFade, 0f), clear, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + unit.x * innerSolid, centre.y + unit.y * innerSolid, 0f), solid, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + unit.x * outerSolid, centre.y + unit.y * outerSolid, 0f), solid, Vector4.zero);
                vh.AddVert(new Vector3(centre.x + unit.x * outerFade, centre.y + unit.y * outerFade, 0f), clear, Vector4.zero);
            }

            // Three bands per segment: the inner fade, the solid stroke, the outer fade.
            for (int i = 0; i < Segments; i++)
            {
                int a = start + i * 4;
                int b = a + 4;
                for (int band = 0; band < 3; band++)
                {
                    vh.AddTriangle(a + band, b + band, b + band + 1);
                    vh.AddTriangle(a + band, b + band + 1, a + band + 1);
                }
            }
        }

        private void Write(ref float field, float value)
        {
            // NaN reads as 0, as a negative value does.
            value = value > 0f ? value : 0f;
            if (value == field)
                return;
            field = value;
            SetVerticesDirty();
        }

        private static Vector2[] UnitCircle()
        {
            var circle = new Vector2[Segments + 1];
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * (Mathf.PI * 2f / Segments);
                circle[i] = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            }
            circle[Segments] = circle[0];
            return circle;
        }
    }
}
