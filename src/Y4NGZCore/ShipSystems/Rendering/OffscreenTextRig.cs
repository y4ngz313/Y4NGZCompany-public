using TMPro;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// A parked text screen rendered on demand: a RenderTexture, an orthographic camera that draws
    /// only the UI layer into it, and a world-space canvas with a background plate and one readout
    /// text block. The camera never renders on its own and the canvas is enabled only for the
    /// length of <see cref="Render"/>, so no other rig's camera composites it.
    ///
    /// <para><see cref="Build"/> makes the whole rig in one call. A caller that spreads the work
    /// over frames calls <see cref="BuildRoot"/>, <see cref="BuildTexture"/>,
    /// <see cref="BuildCamera"/>, <see cref="BuildCanvas"/> and <see cref="BuildText"/> in that
    /// order instead, one stage per call; <see cref="StagesBuilt"/> counts the stages done.</para>
    /// </summary>
    internal sealed class OffscreenTextRig
    {
        /// <summary>Stages of a full build: root, texture, camera, canvas, text.</summary>
        internal const int StageCount = 5;

        private const int UiLayer = 5;

        private readonly string _name;
        private readonly OffscreenRigSlot _slot;
        private readonly int _width;
        private readonly int _height;
        private GameObject _root;
        private Camera _camera;
        private Canvas _canvas;
        private RenderTexture _texture;
        private TextMeshProUGUI _text;
        private int _stagesBuilt;

        /// <param name="name">Name stem of the rig's objects: <c>Y4NGZ_{name}Rig</c>, <c>Y4NGZ_{name}RT</c>,
        /// <c>{name}Camera</c> and <c>{name}Canvas</c>.</param>
        /// <param name="slot">Parking slot of the rig's root.</param>
        /// <param name="width">RenderTexture and canvas width, in pixels.</param>
        /// <param name="height">RenderTexture and canvas height, in pixels.</param>
        internal OffscreenTextRig(string name, OffscreenRigSlot slot, int width, int height)
        {
            _name = name;
            _slot = slot;
            _width = width;
            _height = height;
        }

        /// <summary>The texture the rig renders into; null until built.</summary>
        internal RenderTexture Texture => _texture;

        /// <summary>The readout text block; null until built.</summary>
        internal TextMeshProUGUI Text => _text;

        /// <summary>True while the root, the camera, the canvas and a created RenderTexture all exist.</summary>
        internal bool IsBuilt =>
            _root != null &&
            _camera != null &&
            _canvas != null &&
            _texture != null &&
            _texture.IsCreated();

        /// <summary>Stages built since the last <see cref="Destroy"/>; <see cref="StageCount"/> once the text exists.</summary>
        internal int StagesBuilt => _stagesBuilt;

        /// <summary>True while the root exists; false before the first stage and once the root is destroyed.</summary>
        internal bool HasRoot => _root != null;

        /// <summary>
        /// Destroys any previous rig and builds a new one with empty readout text. False when the
        /// RenderTexture cannot be created; the partial rig is destroyed before returning.
        /// </summary>
        /// <param name="font">Readout font; null keeps the TextMeshPro default.</param>
        /// <param name="sprites">Readout sprite asset; null keeps the TextMeshPro default.</param>
        /// <param name="background">Camera clear colour and background plate colour.</param>
        /// <param name="textColor">Readout colour.</param>
        /// <param name="alignment">Readout alignment.</param>
        internal bool Build(
            TMP_FontAsset font,
            TMP_SpriteAsset sprites,
            Color background,
            Color textColor,
            TextAlignmentOptions alignment)
        {
            Destroy();
            BuildRoot();
            if (!BuildTexture()) return false;
            BuildCamera(background);
            BuildCanvas(background);
            BuildText(font, sprites, textColor, alignment);
            return true;
        }

        /// <summary>Stage 1: the root, parked in this rig's slot and kept across scene loads.</summary>
        internal void BuildRoot()
        {
            _root = new GameObject("Y4NGZ_" + _name + "Rig");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.transform.position = new Vector3(
                OffscreenRigParking.SlotX(_slot),
                OffscreenRigParking.ParkingHeight,
                0f);
            _stagesBuilt++;
        }

        /// <summary>
        /// Stage 2: the RenderTexture. False when it cannot be created; the partial rig is
        /// destroyed before returning.
        /// </summary>
        internal bool BuildTexture()
        {
            _texture = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32)
            {
                name = "Y4NGZ_" + _name + "RT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            if (!_texture.Create())
            {
                Destroy();
                return false;
            }
            _stagesBuilt++;
            return true;
        }

        /// <summary>Stage 3: the disabled camera under the root, drawing the UI layer into the texture.</summary>
        /// <param name="background">Camera clear colour.</param>
        internal void BuildCamera(Color background)
        {
            var cameraGo = new GameObject(_name + "Camera");
            cameraGo.transform.SetParent(_root.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
            _camera = cameraGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = background;
            _camera.orthographic = true;
            _camera.orthographicSize = _height * 0.5f;
            _camera.aspect = _width / (float)_height;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 30f;
            _camera.cullingMask = 1 << UiLayer;
            _camera.targetTexture = _texture;
            _camera.enabled = false;

            // Under HDRP a manually driven camera without HDAdditionalCameraData cannot resolve
            // into its target texture and stomps the backbuffer with its clear colour instead.
            HDAdditionalCameraData hdrp = cameraGo.AddComponent<HDAdditionalCameraData>();
            hdrp.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hdrp.backgroundColorHDR = _camera.backgroundColor;
            hdrp.volumeLayerMask = 0;
            CameraRenderProfile.ApplyProfile(_camera, CameraRenderRole.Unlit);
            _stagesBuilt++;
        }

        /// <summary>Stage 4: the disabled world-space canvas under the root, with its background plate.</summary>
        /// <param name="background">Background plate colour.</param>
        internal void BuildCanvas(Color background)
        {
            var canvasGo = new GameObject(_name + "Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(_root.transform, false);
            canvasGo.layer = UiLayer;
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvas.worldCamera = _camera;
            _canvas.enabled = false;
            RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(_width, _height);

            Image plate = canvasGo.AddComponent<Image>();
            plate.color = background;
            plate.raycastTarget = false;
            _stagesBuilt++;
        }

        /// <summary>Stage 5: the empty readout text, stretched over the canvas.</summary>
        /// <param name="font">Readout font; null keeps the TextMeshPro default.</param>
        /// <param name="sprites">Readout sprite asset; null keeps the TextMeshPro default.</param>
        /// <param name="textColor">Readout colour.</param>
        /// <param name="alignment">Readout alignment.</param>
        internal void BuildText(
            TMP_FontAsset font,
            TMP_SpriteAsset sprites,
            Color textColor,
            TextAlignmentOptions alignment)
        {
            RectTransform canvasRt = _canvas.GetComponent<RectTransform>();

            // One plain text block, like a GeneralImprovements text monitor: no header rule, no
            // gauge, no status strip. Auto-sizing stands in for GI's hand-tuned per-screen font
            // size, which is not readable from outside its prefab.
            var textGo = new GameObject("Readout", typeof(RectTransform));
            textGo.transform.SetParent(canvasRt, false);
            textGo.layer = UiLayer;
            _text = textGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _text.font = font;
            if (sprites != null) _text.spriteAsset = sprites;
            _text.color = textColor;
            _text.alignment = alignment;
            _text.raycastTarget = false;
            _text.enableWordWrapping = true;
            _text.richText = true;
            _text.enableAutoSizing = true;
            _text.fontSizeMin = 18f;
            _text.fontSizeMax = 72f;
            _text.margin = new Vector4(16f, 12f, 16f, 12f);
            _text.text = string.Empty;

            RectTransform textRt = _text.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            _stagesBuilt++;
        }

        /// <summary>Renders the canvas into <see cref="Texture"/> once; does nothing before a build.</summary>
        internal void Render()
        {
            if (_camera == null || _canvas == null) return;
            _canvas.enabled = true;
            try
            {
                Canvas.ForceUpdateCanvases();
                _text?.ForceMeshUpdate(true, true);
                _camera.Render();
            }
            finally
            {
                _canvas.enabled = false;
            }
        }

        /// <summary>
        /// Releases and destroys the RenderTexture, then destroys the root with everything under it.
        /// <see cref="StagesBuilt"/> goes back to 0.
        /// </summary>
        internal void Destroy()
        {
            _stagesBuilt = 0;
            if (_texture != null)
            {
                _texture.Release();
                UnityEngine.Object.Destroy(_texture);
                _texture = null;
            }
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _camera = null;
            _canvas = null;
            _text = null;
        }
    }
}
