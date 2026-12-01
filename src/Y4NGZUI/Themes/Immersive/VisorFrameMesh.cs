using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws one <see cref="VisorMeshStream"/> on the glass plane: its vertices written in one <c>AddUIVertexStream</c>
    /// each time it is dirtied, its triangles fixed since its group was built, less the glow's while the stream hides it
    /// (so a hidden glow costs no blending). The under graphic keeps the stock material, unlit as the strokes' glow; the
    /// light graphic takes the light's stencil-writing material (<see cref="VisorFrameMeshPair.UseLight"/>). Every build
    /// counts as the Pilot's frame mesh cost.
    /// </summary>
    internal sealed class VisorFrameMesh : MaskableGraphic
    {
        private static readonly UIVertex Template = UIVertex.simpleVert;
        private static readonly List<UIVertex> Verts = new List<UIVertex>(1024);

        private VisorMeshStream _stream;
        private List<int> _indices;
        private List<int> _unlit; // _indices less the glow's run; null without glow

        /// <summary>A graphic of <paramref name="stream"/> under <paramref name="parent"/> at the plane's origin, untargeted and unmasked.</summary>
        internal static VisorFrameMesh Create(Transform parent, string name, VisorMeshStream stream)
        {
            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            VisorFrameMesh mesh = rect.gameObject.AddComponent<VisorFrameMesh>();
            mesh.raycastTarget = false;
            mesh.maskable = false;
            mesh._stream = stream;
            mesh._indices = new List<int>(stream.Indices);
            if (stream.GlowTo > stream.GlowFrom)
            {
                mesh._unlit = new List<int>(stream.Indices.Length - (stream.GlowTo - stream.GlowFrom));
                for (int i = 0; i < stream.Indices.Length; i++)
                {
                    if (i < stream.GlowFrom || i >= stream.GlowTo)
                        mesh._unlit.Add(stream.Indices[i]);
                }
            }

            return mesh;
        }

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            long start = VisorFrameCost.Begin();
            vh.Clear();
            if (_stream != null && _stream.Count > 0)
            {
                Verts.Clear();
                for (int i = 0; i < _stream.Count; i++)
                {
                    UIVertex vertex = Template;
                    vertex.position = new Vector3(_stream.X[i], _stream.Y[i], 0f);
                    vertex.color = _stream.Colours[i];
                    Verts.Add(vertex);
                }

                vh.AddUIVertexStream(Verts, _unlit != null && !_stream.GlowShown ? _unlit : _indices);
            }

            VisorFrameCost.End(VisorFrameCost.Mesh, start);
        }
    }

    /// <summary>
    /// A <see cref="VisorMeshGroup"/>'s two graphics, siblings under one parent: the under stream's (dark edges, glows,
    /// then halos), then the light stream's (ink), so edge, glow, halo and ink stack in that order. A value or placement
    /// redraws only the graphics it changed; both count as the Pilot's frame mesh cost.
    /// </summary>
    internal sealed class VisorFrameMeshPair
    {
        internal readonly VisorMeshGroup Group;
        internal readonly VisorFrameMesh Under;
        internal readonly VisorFrameMesh Light;

        private VisorFrameMeshPair(VisorMeshGroup group, VisorFrameMesh under, VisorFrameMesh light)
        {
            Group = group;
            Under = under;
            Light = light;
        }

        internal static VisorFrameMeshPair Create(Transform parent, string name, VisorMeshGroup group) =>
            new VisorFrameMeshPair(group, VisorFrameMesh.Create(parent, name + "Under", group.Under),
                VisorFrameMesh.Create(parent, name + "Light", group.Light));

        /// <summary>The group's value (<see cref="VisorMeshGroup.SetValue"/>); true when the visible set changed and the graphics redraw.</summary>
        internal bool SetValue(float value)
        {
            long start = VisorFrameCost.Begin();
            bool changed = Group.SetValue(value);
            if (changed && Group.Under.Follows)
                Under.SetVerticesDirty();
            if (changed && Group.Light.Follows)
                Light.SetVerticesDirty();
            VisorFrameCost.End(VisorFrameCost.Mesh, start);
            return changed;
        }

        /// <summary>The group's placement (<see cref="VisorMeshGroup.Place"/>); true when it moved and both graphics redraw.</summary>
        internal bool Place(float offsetX, float offsetY, float shear, float scale = 1f)
        {
            long start = VisorFrameCost.Begin();
            bool moved = Group.Place(offsetX, offsetY, shear, scale);
            if (moved)
            {
                Under.SetVerticesDirty();
                Light.SetVerticesDirty();
            }

            VisorFrameCost.End(VisorFrameCost.Mesh, start);
            return moved;
        }

        /// <summary>The group's glow (<see cref="VisorMeshGroup.SetGlow"/>); true when it changed and the under graphic redraws.</summary>
        internal bool SetGlow(float factor, float cap)
        {
            long start = VisorFrameCost.Begin();
            bool changed = Group.SetGlow(factor, cap);
            if (changed)
                Under.SetVerticesDirty();
            VisorFrameCost.End(VisorFrameCost.Glow, start);
            return changed;
        }

        /// <summary>The light's stencil-writing material on the light graphic while <paramref name="light"/> exists, else the stock one.</summary>
        internal void UseLight(VisorHudLight light) => Light.material = light != null ? light.GraphicMaterial : null;
    }
}
