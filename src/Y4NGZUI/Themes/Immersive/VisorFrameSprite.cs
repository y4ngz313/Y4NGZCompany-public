using System;
using System.Collections;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// A sprite on the glass plane: fitted by its aspect into a square box centred on the graphic's position and sheared
    /// with the frame line it sits on, tinted by <c>color</c>. With its edge (the default) eight black copies of the
    /// sheared quad draw before it in the same mesh, round a circle of <see cref="ImmersiveStyle.IconEdgePx"/>
    /// (<see cref="VisorFrameEdge.IconCopy"/>): the frame's dark edge round its silhouette. A null sprite draws nothing.
    /// The mesh rebuilds only when the sprite, box or shear changes.
    /// <para><b>Ink mode</b> (chosen at <see cref="Create"/>): the graphic draws an ink copy of the sprite instead of its
    /// texture, every pixel white with the alpha its brightness gives (<see cref="VisorFrameSpriteInk"/>), at most
    /// <see cref="VisorFrameSpriteInk.MaxSide"/> px on its longest side, so <c>color</c> is the icon's only colour; the
    /// edge copies sample the copy too, so an icon's dark parts get no edge. The game's icons are compressed and
    /// unreadable, so the copy is drawn into a temporary target and read back: at most one copy a frame across every
    /// sprite, and an icon waiting for its copy draws nothing and tries again on later frames; an inactive one copies
    /// nothing and tries on its enable. Each sprite owns at most one
    /// copy and destroys it when its sprite changes or goes and when it is destroyed; the same sprite set again keeps it. A
    /// sprite packed tight or rotated in an atlas, or one whose copy fails, draws nothing and is not tried again until
    /// another sprite is set.</para>
    /// </summary>
    internal sealed class VisorFrameSprite : MaskableGraphic
    {
        // The frame the last ink copy was made in, across every sprite: one read-back a frame.
        private static int s_inkFrame = -1;
        private static bool s_inkFailed; // a failed copy was reported

        private Sprite _sprite;
        private float _box;
        private float _shear;
        private bool _edge;
        private bool _ink;
        private Texture2D _copy; // ink mode: the sprite's ink copy; null while waiting or for an unreadable sprite
        private bool _waiting; // ink mode: the sprite still needs its copy
        private Coroutine _retry;

        public override Texture mainTexture =>
            _ink ? (_copy != null ? _copy : s_WhiteTexture) : _sprite != null ? _sprite.texture : s_WhiteTexture;

        /// <summary>
        /// A sprite graphic under <paramref name="parent"/>, untargeted and unmasked, with the dark edge unless
        /// <paramref name="edge"/> is false, drawing ink copies when <paramref name="ink"/> is true.
        /// </summary>
        internal static VisorFrameSprite Create(Transform parent, string name, bool edge = true, bool ink = false)
        {
            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            VisorFrameSprite sprite = rect.gameObject.AddComponent<VisorFrameSprite>();
            sprite.raycastTarget = false;
            sprite.maskable = false;
            sprite._edge = edge;
            sprite._ink = ink;
            return sprite;
        }

        /// <summary>
        /// Draws <paramref name="sprite"/> in a <paramref name="box"/> px square, its local y moved by
        /// <paramref name="shear"/> times its local x (the frame line's slope, negated: local y is up).
        /// </summary>
        internal void Set(Sprite sprite, float box, float shear)
        {
            if (ReferenceEquals(sprite, _sprite) && box == _box && shear == _shear)
                return;

            Texture before = mainTexture;
            if (_ink && !ReferenceEquals(sprite, _sprite))
            {
                DropCopy();
                _waiting = sprite != null;
            }

            _sprite = sprite;
            _box = box;
            _shear = shear;
            if (_waiting)
                TryInk();
            SetVerticesDirty();
            if (!ReferenceEquals(before, mainTexture))
                SetMaterialDirty();
        }

        /// <summary>Puts the box's centre at frame point (<paramref name="frameX"/>, <paramref name="frameY"/>).</summary>
        internal void Place(float frameX, float frameY)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            var position = new Vector2(x, y);
            if (rectTransform.anchoredPosition != position)
                rectTransform.anchoredPosition = position;
        }

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnEnable()
        {
            base.OnEnable();
            if (_waiting)
                TryInk();
        }

        public override void OnDisable()
        {
            if (_retry != null)
            {
                StopCoroutine(_retry);
                _retry = null;
            }

            base.OnDisable();
        }

        public override void OnDestroy()
        {
            DropCopy();
            base.OnDestroy();
        }

        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_sprite == null || !(_box > 0f) || (_ink && _copy == null))
                return;

            Rect rect = _sprite.rect;
            float aspect = rect.height > 0f ? rect.width / rect.height : 1f;
            float halfWidth = (aspect >= 1f ? _box : _box * aspect) * 0.5f;
            float halfHeight = (aspect >= 1f ? _box / aspect : _box) * 0.5f;
            Vector4 uv = _ink ? new Vector4(0f, 0f, 1f, 1f) : DataUtility.GetOuterUV(_sprite);
            Color32 tint = color;
            float lean = _shear * halfWidth;
            for (int copy = _edge ? 0 : VisorFrameEdge.IconCopies; copy <= VisorFrameEdge.IconCopies; copy++)
            {
                VisorFrameEdge.IconCopy(copy, tint, out float x, out float y, out Color32 colour);
                int first = vh.currentVertCount;
                vh.AddVert(new Vector3(x - halfWidth, y - halfHeight - lean, 0f), colour, new Vector4(uv.x, uv.y, 0f, 0f));
                vh.AddVert(new Vector3(x - halfWidth, y + halfHeight - lean, 0f), colour, new Vector4(uv.x, uv.w, 0f, 0f));
                vh.AddVert(new Vector3(x + halfWidth, y + halfHeight + lean, 0f), colour, new Vector4(uv.z, uv.w, 0f, 0f));
                vh.AddVert(new Vector3(x + halfWidth, y - halfHeight + lean, 0f), colour, new Vector4(uv.z, uv.y, 0f, 0f));
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first + 2, first + 3, first);
            }
        }

        // Makes the waiting sprite's ink copy while the graphic is active, unless another sprite made one this frame: then
        // it tries again on each later frame until it has one (Retry). An inactive graphic copies nothing; OnEnable tries
        // again, since a copy only an OnDestroy could free must not be made for an object that may never wake.
        private void TryInk()
        {
            if (!_waiting || !isActiveAndEnabled)
                return;
            if (Time.frameCount == s_inkFrame)
            {
                if (_retry == null)
                    _retry = StartCoroutine(Retry());
                return;
            }

            s_inkFrame = Time.frameCount;
            _waiting = false;
            _copy = InkCopy(_sprite);
            SetVerticesDirty();
            SetMaterialDirty();
        }

        // Runs while a sprite waits; OnDisable stops it and clears _retry, and every other exit clears it here.
        private IEnumerator Retry()
        {
            try
            {
                while (_waiting)
                {
                    yield return null;
                    TryInk();
                }
            }
            finally
            {
                _retry = null;
            }
        }

        private void DropCopy()
        {
            _waiting = false;
            if (_copy == null)
                return;
            Destroy(_copy);
            _copy = null;
        }

        // The ink copy of `sprite`: its texture rect drawn into a temporary sRGB target of the copy size, read back into an
        // RGBA32 texture without mips and rewritten in place. Null for no sprite, a destroyed sprite or texture, a sprite
        // packed tight or rotated in an atlas, or when the copy fails (reported once).
        private static Texture2D InkCopy(Sprite sprite)
        {
            if (sprite == null)
                return null;
            Texture2D source = sprite.texture;
            if (source == null
                || (sprite.packed && (sprite.packingMode == SpritePackingMode.Tight || sprite.packingRotation != SpritePackingRotation.None)))
                return null;

            Rect rect = sprite.textureRect;
            VisorFrameSpriteInk.CopySize(Mathf.RoundToInt(rect.width), Mathf.RoundToInt(rect.height), out int width, out int height);
            RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture active = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source, target, new Vector2(rect.width / source.width, rect.height / source.height),
                    new Vector2(rect.x / source.width, rect.y / source.height));
                RenderTexture.active = target;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                NativeArray<Color32> pixels = copy.GetRawTextureData<Color32>();
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = VisorFrameSpriteInk.Ink(pixels[i]);
                copy.Apply(false, true);
                return copy;
            }
            catch (Exception e)
            {
                if (copy != null)
                    Destroy(copy);
                if (!s_inkFailed)
                {
                    s_inkFailed = true;
                    UiPlugin.Log?.LogWarning($"[Y4NGZUI] An Immersive icon's ink copy failed ({e.Message}); that icon draws nothing.");
                }

                return null;
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
