using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    /// <summary>
    /// #675: gives an untextured bar fill a soft vertical value ramp so the meter reads as a
    /// lit surface rather than a flat rectangle, without introducing a sprite asset.
    ///
    /// <para>The ramp is a per-vertex multiply on whatever colour the fill currently holds, so
    /// the low-state warning/danger tints and every palette swap keep working unchanged - this
    /// type never names a colour of its own. Graphic.color and rect changes both dirty the
    /// vertices, so the ramp re-evaluates on its own; there is no per-frame work here.</para>
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    internal sealed class HudBarGradientEffect : BaseMeshEffect
    {
        private float _bottomScale = 0.62f;
        private float _topScale = 1f;
        private UIVertex _vertex;

        internal static HudBarGradientEffect Apply(Graphic graphic, float bottomScale, float topScale)
        {
            if (graphic == null)
                return null;

            HudBarGradientEffect effect = graphic.GetComponent<HudBarGradientEffect>();
            if (effect == null)
                effect = graphic.gameObject.AddComponent<HudBarGradientEffect>();
            effect._bottomScale = bottomScale;
            effect._topScale = topScale;
            graphic.SetVerticesDirty();
            return effect;
        }

        public override void ModifyMesh(VertexHelper vertexHelper)
        {
            if (!IsActive() || vertexHelper == null)
                return;

            int count = vertexHelper.currentVertCount;
            if (count == 0)
                return;

            float minimum = float.MaxValue;
            float maximum = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                vertexHelper.PopulateUIVertex(ref _vertex, i);
                float y = _vertex.position.y;
                if (y < minimum) minimum = y;
                if (y > maximum) maximum = y;
            }

            float span = maximum - minimum;
            if (span <= 0.0001f)
                return;

            for (int i = 0; i < count; i++)
            {
                vertexHelper.PopulateUIVertex(ref _vertex, i);
                float t = (_vertex.position.y - minimum) / span;
                float scale = Mathf.Lerp(_bottomScale, _topScale, t);
                Color color = _vertex.color;
                _vertex.color = new Color(color.r * scale, color.g * scale, color.b * scale, color.a);
                vertexHelper.SetUIVertex(_vertex, i);
            }
        }
    }
}
