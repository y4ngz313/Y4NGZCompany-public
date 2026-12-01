using System;
using System.Text;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZCompany.Experience.UITheme;
using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): the Vanilla theme's <c>[Elements] Control Tip Style</c> over the stock <c>HUDManager.controlTipLines</c>.
    /// It poses only lines that are vanilla's to pose (the Vanilla theme draws and the stock HUD owns
    /// ControlTips); <see cref="VanillaTooltipPose{TLine,TState}"/> owns the snapshot and every transition.
    /// <para>Vanilla writes nothing. Straightened counter-rotates each line about its own pivot so its world
    /// rotation is the HUD canvas's: the authored tilt may sit on the line or on an ancestor shared with other HUD
    /// elements, and only the line itself is written. Minimal disables the lines and mirrors their text and color
    /// every frame onto flat labels in the prompt stack's column. #1523 (W7-E): each visible text line
    /// gets its own row, starting right below the prompt stack's laid-out rows, under the prompt host (inside
    /// the vanilla HUD canvas, beneath the pause menu), with the Tooltips element's alpha. #1523 (W8-A): the labels draw
    /// Core's vanilla HUD text recipe, the game's own HUD text face read once per label set
    /// (<see cref="VanillaTooltipLabelStyle"/>). Client-local presentation; nothing replicates.</para>
    /// </summary>
    internal sealed class VanillaTooltipPresentation
        : IVanillaTooltipPoser<TextMeshProUGUI, VanillaTooltipPresentation.LinePose>
    {
        private const float AlphaEpsilon = 0.002f;
        private const float TopEpsilon = 0.01f;
        private const float ScaleEpsilon = 0.0005f;

        /// <summary>A stock line's authored rotation, rect and enabled state.</summary>
        internal readonly struct LinePose
        {
            internal LinePose(RectTransform rect, bool enabled)
            {
                Rotation = rect.localRotation;
                AnchorMin = rect.anchorMin;
                AnchorMax = rect.anchorMax;
                Pivot = rect.pivot;
                Position = rect.anchoredPosition3D;
                Size = rect.sizeDelta;
                Enabled = enabled;
            }

            internal Quaternion Rotation { get; }
            internal Vector2 AnchorMin { get; }
            internal Vector2 AnchorMax { get; }
            internal Vector2 Pivot { get; }
            internal Vector3 Position { get; }
            internal Vector2 Size { get; }
            internal bool Enabled { get; }
        }

        private readonly VanillaTooltipPose<TextMeshProUGUI, LinePose> _pose;
        private readonly Func<Transform> _resolveHost;
        private readonly MinimalTooltipLayout _layout = new MinimalTooltipLayout();
        private RectTransform _labelRoot;
        private CanvasGroup _labelGroup;
        private Canvas _labelCanvas;
        private TextMeshProUGUI[] _labels;
        private string[] _labelText;
        private string[] _slotText;
        private bool _layoutDirty;
        private float _appliedTop = float.NaN;
        private float _appliedAlpha = -1f;
        private float _appliedScale = -1f;
        private TextMeshProUGUI _reportedLine;
        // #1523 (W8-A): the stock HUD text face every label of this set takes, read when the labels are made. Shared,
        // never cloned, so nothing is destroyed with them.
        private VanillaHudFace _face;

        /// <param name="resolveHost">The prompt host Minimal's labels go under; null while there is none.</param>
        internal VanillaTooltipPresentation(Func<Transform> resolveHost)
        {
            _resolveHost = resolveHost ?? throw new ArgumentNullException(nameof(resolveHost));
            _pose = new VanillaTooltipPose<TextMeshProUGUI, LinePose>(this);
        }

        /// <summary>True while Minimal mirrors the lines, so the caller resolves the labels' top only then.</summary>
        internal bool Mirrors => _pose.Applied == VanillaTooltipType.Minimal;

        /// <summary>
        /// The ControlTips ownership step (<paramref name="themed"/>: the stock claim and the theme slot) with the
        /// pose around it: handed back before it when the pose stops applying, re-applied after it otherwise.
        /// </summary>
        internal void Sync(HUDManager hud, Action<HUDManager> themed)
        {
            VanillaTooltipType effective = VanillaTooltipPolicy.Effective(VanillaTooltipSettings.Current,
                UiThemeState.CurrentHudTheme, HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips));
            _pose.Sync(hud, hud != null ? hud.controlTipLines : null, effective, themed, hud);
        }

        /// <summary>Hands every line back at once, for a theme view about to bind the ControlTips slot.</summary>
        internal void StandDown() => _pose.Restore();

        /// <summary>Restores every line that still exists and destroys the labels: plugin or session teardown.</summary>
        internal void Release() => _pose.Release();

        /// <summary>
        /// Every local frame: keeps the lines posed and, under Minimal, mirrors their visible rows at
        /// <paramref name="top"/> (1080-reference units). Allocation-free while text and label capacity are unchanged.
        /// </summary>
        internal void Tick(HUDManager hud, bool visible, float top)
        {
            _pose.Reassert();
            if (_pose.Applied != VanillaTooltipType.Minimal || _labels == null || _labelRoot == null)
                return;

            TextMeshProUGUI[] lines = _pose.Lines;
            int count = Math.Min(lines.Length, _slotText.Length);
            for (int i = 0; i < count; i++)
            {
                TextMeshProUGUI source = lines[i];
                string text = source != null ? source.text ?? string.Empty : string.Empty;
                if (!string.Equals(text, _slotText[i], StringComparison.Ordinal))
                {
                    _slotText[i] = text;
                    _layoutDirty = true;
                }
            }

            // #1523 (W7-E): split only changed text; the pool is indexed by visible row, never source slot.
            if (_layoutDirty)
            {
                _layout.Build(_slotText, count);
                if (_layout.Count > _labels.Length)
                {
                    int previous = _labels.Length;
                    Array.Resize(ref _labels, _layout.Count);
                    Array.Resize(ref _labelText, _layout.Count);
                    for (int row = previous; row < _labels.Length; row++)
                        _labels[row] = CreateLabel(row);
                }
                for (int row = 0; row < _layout.Count; row++)
                {
                    string slot = _slotText[_layout.Slot(row)];
                    int start = _layout.Start(row);
                    int length = _layout.Length(row);
                    string text = start == 0 && length == slot.Length ? slot : slot.Substring(start, length);
                    TextMeshProUGUI label = _labels[row];
                    if (!string.Equals(text, _labelText[row], StringComparison.Ordinal))
                    {
                        _labelText[row] = text;
                        label.text = text;
                    }
                    if (!label.enabled)
                        label.enabled = true;
                }
                for (int row = _layout.Count; row < _labels.Length; row++)
                {
                    if (_labels[row].enabled)
                        _labels[row].enabled = false;
                    _labelText[row] = null;
                }
                _layoutDirty = false;
            }

            for (int row = 0; row < _layout.Count; row++)
            {
                TextMeshProUGUI source = lines[_layout.Slot(row)];
                TextMeshProUGUI label = _labels[row];
                if (source == null || label == null)
                    continue;
                VanillaTooltipLabelStyle.Mirror(label, source);
            }

            float alpha = 0f;
            if (visible)
            {
                CanvasGroup tooltips = hud != null && hud.Tooltips != null ? hud.Tooltips.canvasGroup : null;
                alpha = tooltips != null ? tooltips.alpha : 1f;
            }
            if (_labelGroup != null && Mathf.Abs(alpha - _appliedAlpha) > AlphaEpsilon)
            {
                _appliedAlpha = alpha;
                _labelGroup.alpha = alpha;
            }

            float scale = VanillaHudCanvasHost.ReferenceScaleRatio(_labelCanvas);
            if (Mathf.Abs(scale - _appliedScale) > ScaleEpsilon)
            {
                _appliedScale = scale;
                _labelRoot.localScale = Vector3.one * scale;
            }

            if (float.IsNaN(_appliedTop) || Mathf.Abs(top - _appliedTop) > TopEpsilon)
            {
                _appliedTop = top;
                for (int i = 0; i < _labels.Length; i++)
                {
                    if (_labels[i] != null)
                        _labels[i].rectTransform.anchoredPosition = new Vector2(
                            -VanillaTooltipPolicy.RightInset, -MinimalTooltipLayout.RowTop(top, i));
                }
            }
        }

        LinePose IVanillaTooltipPoser<TextMeshProUGUI, LinePose>.Capture(TextMeshProUGUI line)
        {
            if (line == null)
                return default;
            if (_reportedLine == null)
            {
                _reportedLine = line;
                ReportTilt(line);
            }
            return new LinePose(line.rectTransform, line.enabled);
        }

        void IVanillaTooltipPoser<TextMeshProUGUI, LinePose>.Restore(TextMeshProUGUI line, LinePose pose)
        {
            // A line destroyed with its HUD has nothing to restore.
            if (line == null)
                return;
            RectTransform rect = line.rectTransform;
            if (!rect.localRotation.Equals(pose.Rotation))
                rect.localRotation = pose.Rotation;
            if (!rect.anchorMin.Equals(pose.AnchorMin))
                rect.anchorMin = pose.AnchorMin;
            if (!rect.anchorMax.Equals(pose.AnchorMax))
                rect.anchorMax = pose.AnchorMax;
            if (!rect.pivot.Equals(pose.Pivot))
                rect.pivot = pose.Pivot;
            if (!rect.anchoredPosition3D.Equals(pose.Position))
                rect.anchoredPosition3D = pose.Position;
            if (!rect.sizeDelta.Equals(pose.Size))
                rect.sizeDelta = pose.Size;
            if (line.enabled != pose.Enabled)
                line.enabled = pose.Enabled;
        }

        void IVanillaTooltipPoser<TextMeshProUGUI, LinePose>.Pose(TextMeshProUGUI line, VanillaTooltipType type)
        {
            if (line == null)
                return;

            if (type == VanillaTooltipType.Minimal)
            {
                // The label stands in for the line; vanilla only ever writes its text, never enabled.
                if (line.enabled)
                    line.enabled = false;
                return;
            }

            // Straightened: the line's world rotation becomes the HUD canvas's, about its own pivot. Its size,
            // anchors and position stay; no ancestor is touched.
            Canvas canvas = line.canvas;
            Transform plane = canvas != null ? canvas.rootCanvas.transform : null;
            if (plane == null)
                return;
            RectTransform rect = line.rectTransform;
            Transform parent = rect.parent;
            Quaternion flat = parent != null ? Quaternion.Inverse(parent.rotation) * plane.rotation : plane.rotation;
            if (rect.localRotation != flat)
                rect.localRotation = flat;
        }

        bool IVanillaTooltipPoser<TextMeshProUGUI, LinePose>.BuildLabels(int count)
        {
            Transform host = _resolveHost();
            if (host == null)
                return false;
            Canvas canvas = host.GetComponentInParent<Canvas>();
            if (canvas == null)
                return false;

            var rootObject = new GameObject("Y4NGZUI_VanillaTooltips", typeof(RectTransform));
            rootObject.layer = host.gameObject.layer;
            _labelRoot = rootObject.GetComponent<RectTransform>();
            _labelRoot.SetParent(host, false);
            VanillaHudCanvasHost.Stretch(_labelRoot);
            // Scale the authored column about its top-right screen corner, as the prompt root does.
            _labelRoot.pivot = Vector2.one;
            _labelGroup = rootObject.AddComponent<CanvasGroup>();
            _labelGroup.interactable = false;
            _labelGroup.blocksRaycasts = false;
            _labelGroup.alpha = 0f;
            _labelCanvas = canvas;
            _appliedAlpha = 0f;
            _appliedScale = -1f;
            _appliedTop = float.NaN;
            // #1523 W8-A: resolved afresh on every build and cleared with the labels (DestroyLabels), never cached
            // across builds: a miss (no distance-field 3270 and no weight counter) lasts only for these labels and the
            // next BuildLabels resolves again. No retry while they live, which would be per-frame work.
            _face = VanillaHudText.StockFace(HUDManager.Instance);

            _labels = new TextMeshProUGUI[count];
            _labelText = new string[count];
            _slotText = new string[count];
            _layoutDirty = true;
            for (int i = 0; i < count; i++)
                _labels[i] = CreateLabel(i);
            return true;
        }

        /// <summary>Creates one pooled Minimal row at the current column top, including when the pool grows.</summary>
        private TextMeshProUGUI CreateLabel(int row)
        {
            var labelObject = new GameObject("VanillaTooltip_" + row.ToString("00"), typeof(RectTransform));
            labelObject.layer = _labelRoot.gameObject.layer;
            labelObject.transform.SetParent(_labelRoot, false);
            TextMeshProUGUI label = labelObject.AddComponent<TextMeshProUGUI>();
            VanillaTooltipLabelStyle.Style(label, in _face);
            label.alignment = TextAlignmentOptions.Right;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.richText = true;
            label.raycastTarget = false;
            label.enabled = false;
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.one;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.sizeDelta = new Vector2(VanillaTooltipPolicy.LineWidth, VanillaTooltipPolicy.LineHeight);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            float top = float.IsNaN(_appliedTop) ? VanillaTooltipPolicy.RestingTop : _appliedTop;
            rect.anchoredPosition = new Vector2(-VanillaTooltipPolicy.RightInset,
                -MinimalTooltipLayout.RowTop(top, row));
            return label;
        }

        void IVanillaTooltipPoser<TextMeshProUGUI, LinePose>.DestroyLabels()
        {
            if (_labelRoot != null)
                UnityEngine.Object.Destroy(_labelRoot.gameObject);
            _labelRoot = null;
            _labelGroup = null;
            _labelCanvas = null;
            _labels = null;
            _labelText = null;
            _slotText = null;
            _layoutDirty = false;
            _layout.Build(Array.Empty<string>(), 0);
            _appliedTop = float.NaN;
            _appliedAlpha = -1f;
            _appliedScale = -1f;
            // Dropped with the labels, so a rebuilt HUD's labels read its face afresh.
            _face = default;
        }

        /// <summary>
        /// Once per HUD, before the first write: names every transform from the line up to the HUD canvas that
        /// carries a local rotation, i.e. where the authored tilt sits. Prefab-authored, so only runtime can say.
        /// </summary>
        private static void ReportTilt(TextMeshProUGUI line)
        {
            Canvas canvas = line.canvas;
            Transform root = canvas != null ? canvas.rootCanvas.transform : null;
            var tilted = new StringBuilder();
            for (Transform node = line.rectTransform; node != null && node != root; node = node.parent)
            {
                if (Quaternion.Angle(node.localRotation, Quaternion.identity) <= 0.01f)
                    continue;
                if (tilted.Length > 0)
                    tilted.Append(", ");
                tilted.Append('\'').Append(node.name).Append("' ").Append(node.localEulerAngles.ToString("F2"));
            }
            UiPlugin.Log?.LogInfo("[Y4NGZUI] Stock control-tip tilt (line to HUD canvas): "
                + (tilted.Length > 0 ? tilted.ToString() : "none") + ".");
        }
    }
}
