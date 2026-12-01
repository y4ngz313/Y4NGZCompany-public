using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H1): builders for Hairline chrome. Every object is created on its parent's layer and never
    /// catches raycasts; callers <c>Own</c> what they create (usually one chrome root from
    /// <see cref="CreateRect"/>). Attach and refresh time only: these allocate.
    /// </summary>
    internal static class HairlineChrome
    {
        private const float ReferenceHeight = 1080f;
        private const float ScaleEpsilon = 1e-6f;

        // CreateBrackets corner order: top-left, top-right, bottom-right, bottom-left.
        private static readonly Vector2[] CornerAnchors =
        {
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f),
        };

        // Turns the sprite's authored top-left corner onto each corner (degrees, counter-clockwise).
        private static readonly float[] CornerRotations = { 0f, -90f, 180f, 90f };

        private static readonly string[] CornerNames = { "TL", "TR", "BR", "BL" };

        /// <summary>
        /// An empty rect under <paramref name="parent"/>, stretched over it; set anchors to place it. It carries a
        /// <see cref="LayoutElement"/> with <c>ignoreLayout</c>, so chrome never takes part in a parent's layout
        /// group: every Hairline line, bracket, plate frame and text is built through here, and a consumer host
        /// that lays out its children (the player menu's header, rails and lists) leaves them where they are put.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="parent"/> is null or destroyed.</exception>
        internal static RectTransform CreateRect(Transform parent, string name)
        {
            if (parent == null)
                throw new ArgumentNullException(nameof(parent));

            var go = new GameObject(name, typeof(RectTransform));
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        /// <summary>
        /// A procedural stroke: an untextured <see cref="Image"/> tinted <paramref name="color"/>, centre
        /// pivot, placed by the given anchors, position and size (local units; see <see cref="LocalPer1080Px"/>).
        /// </summary>
        internal static Image CreateLine(
            Transform parent,
            string name,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            RectTransform rect = CreateRect(parent, name);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;

            Image image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        /// <summary>
        /// A single-line label stretched over <paramref name="parent"/>: no wrapping, overflow allowed.
        /// A null <paramref name="font"/> keeps TMP's default; pass <c>HairlineStyle.Font(vanillaFont)</c>.
        /// </summary>
        internal static TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            TMP_FontAsset font,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment)
        {
            RectTransform rect = CreateRect(parent, name);
            TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
                text.font = font;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>
        /// Shows bundle <paramref name="sprite"/> on <paramref name="image"/>: 9-sliced when the sprite has
        /// borders, at <see cref="HairlineStyle.SpritePixelsPerUnitMultiplier"/>. A null sprite clears it,
        /// leaving a procedural fill.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="image"/> is null or destroyed.</exception>
        internal static void ApplySprite(Image image, Sprite sprite)
        {
            if (image == null)
                throw new ArgumentNullException(nameof(image));

            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = HairlineStyle.SpritePixelsPerUnitMultiplier;
        }

        /// <summary>
        /// Four L-shaped corners inside <paramref name="frame"/>'s corners, arms
        /// <paramref name="armLength"/> along its edges (local units). With the bundle's
        /// <c>bracket-corner</c> sprite: four sliced images, rotated per corner, stroke from the sprite;
        /// returned top-left, top-right, bottom-right, bottom-left. Without it, or with
        /// <paramref name="useSprite"/> false (a surface whose sprite stroke is not the Hairline stroke): two
        /// <paramref name="stroke"/>-thick strokes per corner (horizontal, then vertical, same corner
        /// order; the vertical arm stops short of the corner square so it is drawn once).
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null or destroyed.</exception>
        internal static Image[] CreateBrackets(RectTransform frame, float armLength, float stroke, Color color, bool useSprite = true)
        {
            if (frame == null)
                throw new ArgumentNullException(nameof(frame));

            Sprite corner = useSprite ? HairlineStyle.Sprite(HairlineStyle.BracketCorner) : null;
            if (corner != null)
            {
                var corners = new Image[CornerAnchors.Length];
                float half = armLength * 0.5f;
                for (int i = 0; i < CornerAnchors.Length; i++)
                {
                    Vector2 anchor = CornerAnchors[i];
                    var inward = new Vector2(anchor.x == 0f ? half : -half, anchor.y == 0f ? half : -half);
                    Image image = CreateLine(
                        frame, "HairlineBracket" + CornerNames[i], color, anchor, anchor, inward,
                        new Vector2(armLength, armLength));
                    ApplySprite(image, corner);
                    image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, CornerRotations[i]);
                    corners[i] = image;
                }
                return corners;
            }

            var strokes = new Image[CornerAnchors.Length * 2];
            float vertical = Mathf.Max(0f, armLength - stroke);
            for (int i = 0; i < CornerAnchors.Length; i++)
            {
                Vector2 anchor = CornerAnchors[i];
                Image horizontalArm = CreateLine(
                    frame, "HairlineBracket" + CornerNames[i] + "H", color, anchor, anchor,
                    Vector2.zero, new Vector2(armLength, stroke));
                horizontalArm.rectTransform.pivot = anchor;

                Image verticalArm = CreateLine(
                    frame, "HairlineBracket" + CornerNames[i] + "V", color, anchor, anchor,
                    new Vector2(0f, anchor.y == 1f ? -stroke : stroke), new Vector2(stroke, vertical));
                verticalArm.rectTransform.pivot = anchor;

                strokes[i * 2] = horizontalArm;
                strokes[i * 2 + 1] = verticalArm;
            }
            return strokes;
        }

        /// <summary>
        /// Local units per 1080p pixel at <paramref name="rt"/>:
        /// <c>(canvasRect.rect.height / 1080) * (canvasRect.lossyScale.y / rt.lossyScale.y)</c> on the
        /// root canvas. Without a canvas 1; with a zero scale (a view scaled to nothing) the scale ratio
        /// is skipped. Attach and refresh time only: it searches the parents.
        /// </summary>
        internal static float LocalPer1080Px(RectTransform rt)
        {
            RectTransform canvasRect = RootCanvas(rt, out float perCanvasUnit);
            if (canvasRect == null)
                return 1f;

            float canvasScale = Mathf.Abs(canvasRect.lossyScale.y);
            float localScale = Mathf.Abs(rt.lossyScale.y);
            if (canvasScale < ScaleEpsilon || localScale < ScaleEpsilon)
                return perCanvasUnit;
            return perCanvasUnit * (canvasScale / localScale);
        }

        /// <summary>
        /// Local units per 1080p pixel in the root canvas's own units, <c>canvasRect.rect.height / 1080</c>,
        /// leaving out every scale between the canvas and <paramref name="rt"/>. Without a canvas, or with a
        /// canvas height of 0 or less, 1. For chrome under a vanilla node an Animator scales, whose measure
        /// must not depend on the frame it is taken on. Attach and refresh time only: it searches the parents.
        /// </summary>
        internal static float CanvasPer1080Px(RectTransform rt)
        {
            RootCanvas(rt, out float perCanvasUnit);
            return perCanvasUnit;
        }

        // The root canvas above rt and its canvas units per 1080p pixel; null and 1 without a canvas.
        private static RectTransform RootCanvas(RectTransform rt, out float perCanvasUnit)
        {
            perCanvasUnit = 1f;
            Canvas canvas = rt != null ? rt.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null)
                return null;

            var canvasRect = (RectTransform)canvas.rootCanvas.transform;
            float height = canvasRect.rect.height;
            if (height > 0f)
                perCanvasUnit = height / ReferenceHeight;
            return canvasRect;
        }
    }
}
