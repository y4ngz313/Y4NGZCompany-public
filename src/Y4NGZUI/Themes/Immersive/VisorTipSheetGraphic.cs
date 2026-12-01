using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Pictures cut from the Immersive sprite sheet on the glass plane: the control tips' (every quad of a
    /// <see cref="VisorTipColumn"/>) or a single key's (<see cref="VisorKeyPicture"/>). A quad's corners are frame px, mapped
    /// through <see cref="VisorGlassPoseModel.FramePoint"/>; its texels (origin top left, y down) are read from the sheet's
    /// <see cref="VisorTipSheet.Width"/> x <see cref="VisorTipSheet.Height"/> texture, rows flipped. Every quad takes the
    /// graphic's one tint; the dark edge is in the sheet, so no edge copies draw. The mesh rebuilds only when
    /// <see cref="Draw"/> hands it changed quads or the tint changes. Without a sheet, or once its sprite is destroyed, it
    /// draws nothing.
    /// </summary>
    internal sealed class VisorTipSheetGraphic : MaskableGraphic
    {
        private Sprite _sheet;
        private IVisorTipQuads _quads;

        public override Texture mainTexture => _sheet != null ? _sheet.texture : s_WhiteTexture;

        /// <summary>The sheet's sprite exists: false without one, or once the bundle's unload destroyed it.</summary>
        internal bool HasSheet => _sheet != null;

        /// <summary>
        /// The graphic of <paramref name="sheet"/> (null: none) under <paramref name="parent"/> at the plane's origin,
        /// untargeted and unmasked, its pictures at <paramref name="tint"/>.
        /// </summary>
        internal static VisorTipSheetGraphic Create(Transform parent, string name, Sprite sheet, Color tint)
        {
            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            VisorTipSheetGraphic graphic = rect.gameObject.AddComponent<VisorTipSheetGraphic>();
            graphic.raycastTarget = false;
            graphic.maskable = false;
            graphic._sheet = sheet;
            graphic.color = tint;
            return graphic;
        }

        /// <summary>Draws <paramref name="quads"/> (none while null); called only when they changed.</summary>
        internal void Draw(IVisorTipQuads quads)
        {
            _quads = quads;
            SetVerticesDirty();
        }

        /// <summary>The light's stencil-writing material while <paramref name="light"/> exists, else the stock one.</summary>
        internal void UseLight(VisorHudLight light) => material = light != null ? light.GraphicMaterial : null;

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_sheet == null || _quads == null)
                return;

            Color32 tint = color;
            for (int i = 0; i < _quads.QuadCount; i++)
            {
                ref readonly VisorTipQuad quad = ref _quads.Quad(i);
                float u0 = quad.U0 / VisorTipSheet.Width;
                float u1 = quad.U1 / VisorTipSheet.Width;
                float v0 = 1f - quad.V0 / VisorTipSheet.Height;
                float v1 = 1f - quad.V1 / VisorTipSheet.Height;
                int first = vh.currentVertCount;
                Corner(vh, quad.X0, quad.BottomY0, tint, u0, v1);
                Corner(vh, quad.X0, quad.TopY0, tint, u0, v0);
                Corner(vh, quad.X1, quad.TopY1, tint, u1, v0);
                Corner(vh, quad.X1, quad.BottomY1, tint, u1, v1);
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first + 2, first + 3, first);
            }
        }

        private static void Corner(VertexHelper vh, float frameX, float frameY, Color32 tint, float u, float v)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            vh.AddVert(new Vector3(x, y, 0f), tint, new Vector4(u, v, 0f, 0f));
        }
    }
}
