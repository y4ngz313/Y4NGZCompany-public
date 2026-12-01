using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 H5: draws a consumer <see cref="Graphic"/> in one Hairline ink by rewriting its vertex
    /// colors on every mesh build, keeping each vertex's alpha times the ink's. For a graphic whose
    /// consumer rewrites <c>color</c> every frame (Command Net's boot line fades its alpha while it
    /// shows): a ledger value would hold only until that write, this holds on every rebuild the write
    /// queues, and the consumer's fade still reads through the alpha. The graphic's own <c>color</c> is
    /// never written; disabling the effect rebuilds the mesh in the consumer's color.
    /// </summary>
    internal sealed class HairlineVertexInk : BaseMeshEffect
    {
        private Color32 _ink = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        private bool _replaces;

        /// <summary>The ink; a change rebuilds the graphic's mesh.</summary>
        internal Color Ink
        {
            get => _ink;
            set
            {
                Color32 ink = value;
                if (ink.r == _ink.r && ink.g == _ink.g && ink.b == _ink.b && ink.a == _ink.a)
                    return;
                _ink = ink;
                if (graphic != null)
                    graphic.SetVerticesDirty();
            }
        }

        /// <summary>True: the ink's alpha replaces each vertex's alpha instead of multiplying it. Default false; only a plate sets it.</summary>
        internal bool ReplacesAlpha
        {
            get => _replaces;
            set
            {
                if (_replaces == value)
                    return;
                _replaces = value;
                if (graphic != null)
                    graphic.SetVerticesDirty();
            }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive())
                return;

            UIVertex vertex = default;
            int count = vh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                Color32 c = vertex.color;
                vertex.color = new Color32(_ink.r, _ink.g, _ink.b, _replaces ? _ink.a : (byte)(c.a * _ink.a / 255));
                vh.SetUIVertex(vertex, i);
            }
        }
    }
}
