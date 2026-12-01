using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The menu bend's cutter on one uGUI graphic of the menu canvas (every graphic but a text, a TMP sub-mesh and the Overlay), added
    /// after the theme's vertex ink, which writes colours only. While the bend is <see cref="VisorMenuBendState.Bent"/> its
    /// <see cref="ModifyMesh"/> moves the stream into canvas px with the piece's matrix, cuts it to the piece's flat clip and bends it
    /// (<see cref="VisorMenuBendCut"/>), and writes the <c>VertexHelper</c> only once the cut is done; otherwise, or for a graphic drawn
    /// on another canvas, it passes the mesh through. The body is scope D whoever rebuilds the graphic (uGUI's rebuild, the bend's
    /// movers or a third party's direct <c>Rebuild</c>), so a fault inside it never restores there: it leaves the mesh flat and the
    /// restore runs at the end of the tick. Its fields are not serialized: a clone of a styled template passes through until the
    /// bend adopts it. <see cref="IVisorMenuChrome.Remove"/> disables and destroys it.
    /// </summary>
    internal sealed class VisorMenuBendMesh : BaseMeshEffect, IVisorMenuChrome
    {
        private static readonly List<UIVertex> Stream = new List<UIVertex>(4096);

        [NonSerialized] private VisorMenuBend _bend;
        [NonSerialized] private VisorMenuBendRecord _record;

        /// <summary>Taken off the menu and waiting for its <c>Destroy</c>: adoption adds a new one beside it.</summary>
        internal bool Removed { get; private set; }

        internal void Bind(VisorMenuBend bend, VisorMenuBendRecord record)
        {
            _bend = bend;
            _record = record;
        }

        /// <summary>The bend forgot its table: the effect passes through until the next adoption binds it.</summary>
        internal void Unbind()
        {
            _bend = null;
            _record = null;
        }

        public override void OnTransformParentChanged()
        {
            base.OnTransformParentChanged();
            if (_record != null)
                _record.ChainStale = true;
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            VisorMenuBend bend = _bend;
            VisorMenuBendRecord record = _record;
            if (bend == null || record == null)
                return;
            if (!bend.Bent || !IsActive() || graphic.canvas != bend.Canvas)
            {
                record.Flat();
                return;
            }

            using (VisorMenuBendMarkers.Cut.Auto())
            {
                VisorMenuBendScopes scopes = bend.Scopes;
                scopes.EnterDirect();
                try
                {
                    Cut(bend, record, vh);
                }
                catch (Exception ex)
                {
                    bend.Fault("cutter: " + ex.Message);
                }
                finally
                {
                    scopes.ExitDirect();
                }
            }
        }

        // The stream into canvas px, the cut, then the VertexHelper rewritten from the cut's output in the graphic's local space.
        private static void Cut(VisorMenuBend bend, VisorMenuBendRecord record, VertexHelper vh)
        {
            Matrix4x4 toPx = bend.ToPx(record.Transform);
            VisorMenuClip clip = bend.ClipOf(record);
            VisorMenuBendCut cut = bend.Cutter;
            Stream.Clear();
            vh.GetUIVertexStream(Stream);
            int count = Stream.Count;
            VisorMenuVertex[] input = cut.Input(count);
            for (int i = 0; i < count; i++)
            {
                UIVertex v = Stream[i];
                input[i] = new VisorMenuVertex
                {
                    Position = toPx.MultiplyPoint3x4(v.position),
                    Color = v.color,
                    Uv0 = new VisorMenuFloat4(v.uv0.x, v.uv0.y, v.uv0.z, v.uv0.w),
                    Uv1 = new VisorMenuFloat4(v.uv1.x, v.uv1.y, v.uv1.z, v.uv1.w),
                    Uv2 = new VisorMenuFloat4(v.uv2.x, v.uv2.y, v.uv2.z, v.uv2.w),
                    Uv3 = new VisorMenuFloat4(v.uv3.x, v.uv3.y, v.uv3.z, v.uv3.w),
                    Normal = v.normal,
                    Tangent = new VisorMenuFloat4(v.tangent.x, v.tangent.y, v.tangent.z, v.tangent.w),
                };
            }

            Stream.Clear();
            cut.Cut(input, count, clip, bend.Drawn);

            Matrix4x4 toLocal = toPx.inverse;
            VisorMenuVertex[] vertices = cut.Vertices;
            int[] indices = cut.Indices;
            vh.Clear();
            for (int i = 0; i < cut.VertexCount; i++)
            {
                VisorMenuVertex v = vertices[i];
                vh.AddVert(new UIVertex
                {
                    position = toLocal.MultiplyPoint3x4(v.Position),
                    color = v.Color,
                    uv0 = new Vector4(v.Uv0.X, v.Uv0.Y, v.Uv0.Z, v.Uv0.W),
                    uv1 = new Vector4(v.Uv1.X, v.Uv1.Y, v.Uv1.Z, v.Uv1.W),
                    uv2 = new Vector4(v.Uv2.X, v.Uv2.Y, v.Uv2.Z, v.Uv2.W),
                    uv3 = new Vector4(v.Uv3.X, v.Uv3.Y, v.Uv3.Z, v.Uv3.W),
                    normal = v.Normal,
                    tangent = new Vector4(v.Tangent.X, v.Tangent.Y, v.Tangent.Z, v.Tangent.W),
                });
            }

            for (int i = 0; i + 2 < cut.IndexCount; i += 3)
                vh.AddTriangle(indices[i], indices[i + 1], indices[i + 2]);
            record.Stamp(toPx, clip, bend.MapVersion);
            bend.Drew();
        }

        void IVisorMenuChrome.Remove()
        {
            Removed = true;
            Unbind();
            enabled = false;
            Destroy(this);
        }
    }
}
