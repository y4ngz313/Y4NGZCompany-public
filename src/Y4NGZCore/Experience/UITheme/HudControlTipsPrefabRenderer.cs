using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ControlTipsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ControlTipsPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.ControlTips"/> with the theme's ControlTips prefab (#1523 S8).</summary>
    public sealed class HudControlTipsPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>Instantiates <see cref="HudPrefabContract.ControlTips"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudControlTipsPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.ControlTips, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudControlTipsPrefabAttachment(binding);
    }

    /// <summary>
    /// The bound ControlTips prefab (#1523 S8): twelve authored lines in a layout column, active up to the
    /// consumer's line count, each with its composed text and the composer's fade; and the cursor that
    /// replaces vanilla's icon and hold ring. The root Animator has no parameters, so <c>Play</c> drives nothing.
    /// </summary>
    internal sealed class HudControlTipsPrefabAttachment : HudPrefabAttachment, IHudControlTipsView
    {
        private const int LineCount = ControlTipsPath.LineCount;

        private readonly GameObject[] _lines = new GameObject[LineCount];
        private readonly CanvasGroup[] _lineGroups = new CanvasGroup[LineCount];
        private readonly TextMeshProUGUI[] _lineTexts = new TextMeshProUGUI[LineCount];
        private readonly RectTransform _cursor;
        private readonly CanvasGroup _cursorGroup;
        private readonly Image _hold;
        private readonly TextMeshProUGUI _cursorText;

        private readonly int[] _active = UnsetStates(LineCount);
        private readonly string[] _texts = new string[LineCount];
        // The rows each line's text wrapped to when last measured; 0 until its text changes and LineRows asks.
        private readonly int[] _rows = new int[LineCount];
        // NaN until the first placement, so it always lands.
        private Vector2 _point = new Vector2(float.NaN, float.NaN);
        private float _holdFill = float.NaN;
        private string _cursorTip;

        internal HudControlTipsPrefabAttachment(HudPrefabBinding binding)
            : base(binding)
        {
            binding.Require<RectTransform>(ControlTipsPath.Lines);
            binding.Require<VerticalLayoutGroup>(ControlTipsPath.Lines);
            for (int n = 0; n < LineCount; n++)
            {
                // Transform.Find reaches the lines authored inactive.
                string line = ControlTipsPath.Line(n);
                RectTransform lineRect = binding.Require<RectTransform>(line);
                _lines[n] = lineRect != null ? lineRect.gameObject : null;
                _lineGroups[n] = binding.Require<CanvasGroup>(line);
                _lineTexts[n] = binding.RequireText(line + "/" + ControlTipsPath.Text);
            }

            _cursor = binding.Require<RectTransform>(ControlTipsPath.Cursor);
            _cursorGroup = binding.Require<CanvasGroup>(ControlTipsPath.Cursor);
            binding.Require<Image>(ControlTipsPath.CursorRing);
            _hold = binding.Require<Image>(ControlTipsPath.CursorHold);
            _cursorText = binding.RequireText(ControlTipsPath.CursorText);
        }

        public void SetLine(int index, string text, float alpha, bool active)
        {
            if ((uint)index >= LineCount || !Alive)
                return;

            // The lines are this prefab's own objects, so activation is safe here and is what lets the
            // layout column close up behind the live ones.
            WriteActive(_lines[index], ref _active[index], active);
            // A changed text is measured again, once, the next time LineRows asks.
            if (WriteText(_lineTexts[index], ref _texts[index], text))
                _rows[index] = 0;
            WriteAlpha(_lineGroups[index], alpha);
        }

        public void SetCursor(bool visible, Vector2 point, float hold, string text)
        {
            if (!Alive)
                return;

            WriteAlpha(_cursorGroup, visible ? 1f : 0f);
            // A non-finite point is skipped, not drawn.
            if ((point.x != _point.x || point.y != _point.y) && Finite(point.x) && Finite(point.y))
            {
                _point = point;
                _cursor.anchoredPosition = point;
            }
            WriteFill(_hold, ref _holdFill, hold);
            WriteText(_cursorText, ref _cursorTip, text);
        }

        public int LineRows(int index)
        {
            if ((uint)index >= LineCount || !Alive || _active[index] != 1)
                return 0;
            int rows = _rows[index];
            if (rows > 0)
                return rows;

            // The text info is filled by the mesh pass, which has not run since the text changed; generate it
            // now, even under an inactive parent. Once per text change: the count is cached below.
            TextMeshProUGUI text = _lineTexts[index];
            text.ForceMeshUpdate(true);
            TMP_TextInfo info = text.textInfo;
            rows = info != null && info.lineCount > 1 ? info.lineCount : 1;
            _rows[index] = rows;
            return rows;
        }

        // The root controller declares no parameters.
        protected override void Drive(HudMotionCue cue)
        {
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
