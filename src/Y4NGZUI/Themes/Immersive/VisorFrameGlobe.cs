using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws the triangles of one <see cref="VisorMeshPart"/> whose band (its first vertex's) is in a given set, band by
    /// band in the set's order and each vertex once, at the vertex's stored position with its z kept, in its authored
    /// colour. The vertices and triangles are prepared when it is made, so a build only copies them; its transforms and
    /// groups turn and fade it, so nothing dirties it after its first build. Untargeted and unmasked; every build counts as
    /// the Pilot's frame mesh cost.
    /// </summary>
    internal sealed class VisorFrameGlobe : MaskableGraphic
    {
        private List<UIVertex> _vertices;
        private List<int> _indices;

        /// <summary>A graphic of <paramref name="part"/>'s triangles in <paramref name="bands"/> under <paramref name="parent"/>, at its origin.</summary>
        internal static VisorFrameGlobe Create(Transform parent, string name, VisorMeshPart part, params int[] bands)
        {
            var vertices = new List<UIVertex>();
            var indices = new List<int>();
            var map = new int[part.Positions.Length];
            for (int i = 0; i < map.Length; i++)
                map[i] = -1;
            int[] triangles = part.Triangles;
            foreach (int band in bands)
            {
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    if (part.BandOf(triangles[t]) != band)
                        continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int vertex = triangles[t + k];
                        if (map[vertex] < 0)
                        {
                            map[vertex] = vertices.Count;
                            UIVertex point = UIVertex.simpleVert;
                            point.position = part.Positions[vertex];
                            point.color = part.Colours[vertex];
                            vertices.Add(point);
                        }

                        indices.Add(map[vertex]);
                    }
                }
            }

            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            VisorFrameGlobe globe = rect.gameObject.AddComponent<VisorFrameGlobe>();
            globe.raycastTarget = false;
            globe.maskable = false;
            globe._vertices = vertices;
            globe._indices = indices;
            return globe;
        }

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            long start = VisorFrameCost.Begin();
            vh.Clear();
            if (_vertices != null && _vertices.Count > 0)
                vh.AddUIVertexStream(_vertices, _indices);
            VisorFrameCost.End(VisorFrameCost.Mesh, start);
        }
    }

    /// <summary>
    /// The moon card's wire globe and its rim, both centred on frame px (<see cref="VisorMoonCardModel.GlobeX"/>,
    /// <see cref="VisorMoonCardModel.GlobeY"/>) and stored in their own px about that centre (x right, y up, z away from
    /// the eye). The mount's scale undoes the plane's unequal x and y scales and gives z the plane's y scale, so both draw
    /// at one scale with z as depth. The rim is flat and never turns: its edge and halo, then its ink, under a group of its
    /// own for its fade. The globe is the same under a nested canvas and a group of its own, tilted toward the eye and
    /// turned about its pole by its rotation alone, so its turn and fade re-batch only its canvas and build no mesh.
    /// </summary>
    internal sealed class VisorFrameGlobeMount
    {
        // The north pole leans toward the eye, which looks along +z: a turn about x by minus the tilt.
        private static readonly Quaternion Tilt = Quaternion.AngleAxis(-VisorMoonCardModel.GlobeTilt, Vector3.right);

        private readonly CanvasGroup _rim;
        private readonly CanvasGroup _wires;
        private readonly Transform _globe;
        private readonly VisorFrameGlobe _rimInk;
        private readonly VisorFrameGlobe _globeInk;
        private float _turn = float.NaN;

        private VisorFrameGlobeMount(CanvasGroup rim, CanvasGroup wires, Transform globe, VisorFrameGlobe rimInk, VisorFrameGlobe globeInk)
        {
            _rim = rim;
            _wires = wires;
            _globe = globe;
            _rimInk = rimInk;
            _globeInk = globeInk;
        }

        /// <summary>
        /// The mount under <paramref name="parent"/> (on the plane's origin), the rim and then the globe under it, both
        /// hidden until their levels are set.
        /// </summary>
        /// <param name="planeScale"><see cref="ImmersiveFrame.Plane"/>'s local scale; the fit factor scales all three axes alike, so the ratios hold at any factor.</param>
        internal static VisorFrameGlobeMount Create(Transform parent, VisorMeshPart globe, VisorMeshPart rim, Vector3 planeScale)
        {
            RectTransform mount = HairlineChrome.CreateRect(parent, "GlobeMount");
            mount.anchorMin = mount.anchorMax = new Vector2(0.5f, 0.5f);
            VisorGlassPoseModel.FramePoint(VisorMoonCardModel.GlobeX, VisorMoonCardModel.GlobeY, out float x, out float y);
            mount.anchoredPosition = new Vector2(x, y);
            mount.localScale = new Vector3(planeScale.y / planeScale.x, 1f, planeScale.y / planeScale.z);

            RectTransform rimRect = HairlineChrome.CreateRect(mount, "Rim");
            CanvasGroup rimGroup = HiddenGroup(rimRect);
            VisorFrameGlobe.Create(rimRect, "RimUnder", rim, VisorMeshPart.EdgeBand, VisorMeshPart.HaloBand);
            VisorFrameGlobe rimInk = VisorFrameGlobe.Create(rimRect, "RimLight", rim, VisorMeshPart.InkBand);

            RectTransform globeRect = HairlineChrome.CreateRect(mount, "Globe");
            globeRect.gameObject.AddComponent<Canvas>();
            CanvasGroup wires = HiddenGroup(globeRect);
            VisorFrameGlobe.Create(globeRect, "GlobeUnder", globe, VisorMeshPart.EdgeBand, VisorMeshPart.HaloBand);
            VisorFrameGlobe globeInk = VisorFrameGlobe.Create(globeRect, "GlobeLight", globe, VisorMeshPart.InkBand);
            return new VisorFrameGlobeMount(rimGroup, wires, globeRect, rimInk, globeInk);
        }

        /// <summary>The rim's level 0..1, written on change.</summary>
        internal void SetRimLevel(float level)
        {
            if (_rim.alpha != level)
                _rim.alpha = level;
        }

        /// <summary>The wires' and the landing mark's level 0..1, written on change.</summary>
        internal void SetWireLevel(float level)
        {
            if (_wires.alpha != level)
                _wires.alpha = level;
        }

        /// <summary>The globe turned <paramref name="degrees"/> about its pole, then tilted toward the eye; written on change.</summary>
        internal void Turn(float degrees)
        {
            if (degrees == _turn)
                return;
            _turn = degrees;
            _globe.localRotation = Tilt * Quaternion.AngleAxis(degrees, Vector3.up);
        }

        /// <summary>The light's stencil-writing material on both inks while <paramref name="light"/> exists, else the stock one.</summary>
        internal void UseLight(VisorHudLight light)
        {
            Material material = light != null ? light.GraphicMaterial : null;
            _rimInk.material = material;
            _globeInk.material = material;
        }

        private static CanvasGroup HiddenGroup(RectTransform rect)
        {
            CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;
            return group;
        }
    }
}
