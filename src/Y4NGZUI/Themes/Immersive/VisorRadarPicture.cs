using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The visor radar's picture: Upgrades' radar render texture read back at most every
    /// <see cref="VisorRadarTable.PictureInterval"/> (<see cref="AsyncGPUReadback"/>, one request in flight; one with no
    /// reply after <see cref="LostAfter"/> counts as lost), turned into ink by <see cref="VisorRadarConverter"/> and drawn
    /// as two quads over the ring's box: the dark edge under the ink. A reply for a source since changed or let go, or for
    /// a picture since dropped, is not drawn. The buffers are made per picture size and the textures on the first reply
    /// after a drop; a reply allocates nothing else.
    /// </summary>
    internal sealed class VisorRadarPicture
    {
        private const float LostAfter = 1f;

        private static bool _unsupported; // the platform has no asynchronous readback: logged once, no picture

        private readonly Action<AsyncGPUReadbackRequest> _onReadback;
        private VisorRadarConverter _converter;
        private byte[] _pixels;
        private byte[] _edges;
        private Texture2D _inkTexture;
        private Texture2D _edgeTexture;
        private VisorRadarPictureGraphic _edge;
        private VisorRadarPictureGraphic _ink;
        private int _generation; // rises whenever a reply on its way must not be drawn
        private int _requested; // the generation of the request in flight
        private bool _pending;
        private float _next;
        private float _lostAt;

        internal VisorRadarPicture()
        {
            _onReadback = OnReadback;
        }

        /// <summary>Builds the two quads under <paramref name="parent"/>, edge first, with the textures there are.</summary>
        internal void Build(Transform parent)
        {
            _edge = VisorRadarPictureGraphic.Create(parent, "RadarPictureEdge", true, _edgeTexture);
            _ink = VisorRadarPictureGraphic.Create(parent, "RadarPictureInk", false, _inkTexture);
        }

        /// <summary>The ink quad draws with <paramref name="material"/> (the light's stencil writer), or the stock one for null.</summary>
        internal void UseLight(Material material)
        {
            if (_ink != null)
                _ink.material = material;
        }

        /// <summary>Both quads at <paramref name="level"/> 0..1; they rebuild only when it changed.</summary>
        internal void Show(float level)
        {
            if (_edge == null)
                return;
            _edge.Show(level);
            _ink.Show(level);
        }

        /// <summary>
        /// Asks for the next picture from <paramref name="source"/> when one is due at <paramref name="now"/> (unscaled
        /// seconds), none is in flight, and the source shows a created, square render texture.
        /// </summary>
        internal void Request(RawImage source, float now)
        {
            if (_unsupported || now < _next || (_pending && now < _lostAt))
                return;
            RenderTexture target = source != null && source.enabled ? source.texture as RenderTexture : null;
            if (target == null || !target.IsCreated() || target.width <= 0 || target.width != target.height)
                return;
            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                _unsupported = true;
                UiPlugin.Log?.LogWarning("Visor radar: this platform has no asynchronous GPU readback, so the radar draws without its picture.");
                return;
            }

            if (_converter == null || _converter.Side != target.width)
                Fit(target.width);
            _next = now + VisorRadarTable.PictureInterval;
            _lostAt = now + LostAfter;
            _pending = true;
            _requested = _generation;
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, _onReadback);
        }

        /// <summary>The source changed or went: a reply on its way is not drawn.</summary>
        internal void Forget() => _generation++;

        /// <summary>The quads went with the radar's objects: destroys the textures; a reply on its way is not drawn.</summary>
        internal void Drop()
        {
            _generation++;
            _edge = null;
            _ink = null;
            DestroyTextures();
        }

        private void Fit(int side)
        {
            _converter = new VisorRadarConverter(side);
            _pixels = new byte[side * side * 4];
            _edges = new byte[side * side];
            DestroyTextures();
            Hand();
        }

        private void OnReadback(AsyncGPUReadbackRequest request)
        {
            _pending = false;
            if (_requested != _generation || request.hasError || _pixels == null)
                return;
            NativeArray<byte> data = request.GetData<byte>();
            if (data.Length != _pixels.Length)
                return;

            data.CopyTo(_pixels);
            _converter.Convert(_pixels, _edges);
            if (_inkTexture == null || _edgeTexture == null)
            {
                DestroyTextures();
                _inkTexture = Texture(_converter.Side, TextureFormat.RGBA32, "VisorRadarInk");
                _edgeTexture = Texture(_converter.Side, TextureFormat.Alpha8, "VisorRadarEdge");
                Hand();
            }

            _inkTexture.SetPixelData(_pixels, 0);
            _inkTexture.Apply(false);
            _edgeTexture.SetPixelData(_edges, 0);
            _edgeTexture.Apply(false);
        }

        // The quads take the textures there are now.
        private void Hand()
        {
            if (_edge == null)
                return;
            _edge.SetTexture(_edgeTexture);
            _ink.SetTexture(_inkTexture);
        }

        private void DestroyTextures()
        {
            if (_inkTexture != null)
                UnityEngine.Object.Destroy(_inkTexture);
            if (_edgeTexture != null)
                UnityEngine.Object.Destroy(_edgeTexture);
            _inkTexture = null;
            _edgeTexture = null;
        }

        private static Texture2D Texture(int side, TextureFormat format, string name) =>
            new Texture2D(side, side, format, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
    }

    /// <summary>
    /// One quad of the radar picture over the ring's box, uv 0..1 with v up: the dark edge (eight black copies round
    /// <see cref="ImmersiveStyle.IconEdgePx"/> at <see cref="ImmersiveStyle.IconEdgeAlpha"/>, as an icon's edge) or the
    /// ink in the Frame colour at <see cref="ImmersiveStyle.InkAlphaMax"/>, both times the level. Nothing without a texture
    /// or at level 0.
    /// </summary>
    internal sealed class VisorRadarPictureGraphic : MaskableGraphic
    {
        private Texture _texture;
        private bool _edge;
        private float _level;

        public override Texture mainTexture => _texture != null ? _texture : s_WhiteTexture;

        internal static VisorRadarPictureGraphic Create(Transform parent, string name, bool edge, Texture texture)
        {
            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            VisorRadarPictureGraphic graphic = rect.gameObject.AddComponent<VisorRadarPictureGraphic>();
            graphic.raycastTarget = false;
            graphic.maskable = false;
            graphic._edge = edge;
            graphic._texture = texture;
            return graphic;
        }

        internal void SetTexture(Texture texture)
        {
            if (ReferenceEquals(texture, _texture))
                return;
            _texture = texture;
            SetMaterialDirty();
            SetVerticesDirty();
        }

        internal void Show(float level)
        {
            if (level == _level)
                return;
            _level = level;
            SetVerticesDirty();
        }

        // Public: the referenced UnityEngine.UI is publicized (same as VisorFrameInk).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_texture == null || !(_level > 0f))
                return;

            VisorGlassPoseModel.FramePoint(VisorRadarTable.Left, VisorRadarTable.Top, out float left, out float top);
            VisorGlassPoseModel.FramePoint(VisorRadarTable.Right, VisorRadarTable.Bottom, out float right, out float bottom);
            if (!_edge)
            {
                Quad(vh, left, top, right, bottom, VisorFrameInk.ColourAt(ImmersiveStyle.Frame, _level));
                return;
            }

            var colour = new Color(0f, 0f, 0f, ImmersiveStyle.IconEdgeAlpha * _level);
            for (int copy = 0; copy < VisorFrameEdge.IconCopies; copy++)
            {
                VisorFrameEdge.IconCopy(copy, default, out float x, out float y, out _);
                Quad(vh, left + x, top + y, right + x, bottom + y, colour);
            }
        }

        private static void Quad(VertexHelper vh, float left, float top, float right, float bottom, Color colour)
        {
            int first = vh.currentVertCount;
            vh.AddVert(new Vector3(left, bottom, 0f), colour, new Vector4(0f, 0f, 0f, 0f));
            vh.AddVert(new Vector3(left, top, 0f), colour, new Vector4(0f, 1f, 0f, 0f));
            vh.AddVert(new Vector3(right, top, 0f), colour, new Vector4(1f, 1f, 0f, 0f));
            vh.AddVert(new Vector3(right, bottom, 0f), colour, new Vector4(1f, 0f, 0f, 0f));
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
