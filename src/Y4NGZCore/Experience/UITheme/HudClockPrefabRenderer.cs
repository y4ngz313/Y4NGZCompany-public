using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ClockPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ClockPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.Clock"/> with the theme's Clock prefab (#1523).</summary>
    public sealed class HudClockPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>Instantiates <see cref="HudPrefabContract.Clock"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudClockPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Clock, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudClockPrefabAttachment(binding);
    }

    /// <summary>
    /// The bound Clock prefab (#1523). The clock (the time, the rule, the ship-leaving icon) and the compass it carries
    /// (the Compass window's tape and caret) each draw at their own alpha: the root group takes the larger of the two and
    /// each part's groups their share of it, so HUD opacity, which both alphas carry, applies once. The shares sit on
    /// groups under the Animator's Container and Compass groups, which stay the Animator's.
    /// </summary>
    internal sealed class HudClockPrefabAttachment : HudPrefabAttachment, IHudClockView
    {
        private readonly CanvasGroup _root;
        private readonly RawImage _tape;
        private readonly TextMeshProUGUI _time;
        private readonly CanvasGroup _shipLeaving;
        // The compass's share: a group on each child of the Compass window. The clock's: one on each other child of
        // Container, and the ship-leaving icon's own group.
        private readonly CanvasGroup[] _compassParts;
        private readonly CanvasGroup[] _clockParts;

        private int _visible = -1;
        private float _heading = float.NaN;
        private string _timeText;
        private float _clockAlpha = 1f;
        private float _compassAlpha = 1f;
        private bool _shipLeavingShown;

        internal HudClockPrefabAttachment(HudPrefabBinding binding)
            : base(binding)
        {
            _root = binding.Require<CanvasGroup>(string.Empty);
            RectTransform container = binding.Require<RectTransform>(ClockPath.Container);
            // Presence only: the Animator's visible=false fades this group, so the mod never writes it.
            binding.Require<CanvasGroup>(ClockPath.Container);
            // Without the window mask the 360-degree tape would draw its full width.
            RectTransform compass = binding.Require<RectTransform>(ClockPath.Compass);
            binding.Require<RectMask2D>(ClockPath.Compass);
            _tape = binding.Require<RawImage>(ClockPath.CompassTape);
            _time = binding.RequireText(ClockPath.Time);
            binding.Require<Image>(ClockPath.ShipLeaving);
            _shipLeaving = binding.Require<CanvasGroup>(ClockPath.ShipLeaving);
            _compassParts = PartGroups(compass, null, null);
            _clockParts = PartGroups(container, compass, (object)_shipLeaving != null ? _shipLeaving.transform : null);
        }

        public void SetVisible(bool animatorVisible)
        {
            int state = animatorVisible ? 1 : 0;
            if (state == _visible || !Alive)
                return;
            // Unset (-1) after attach, so the first write lands even though the controller's default
            // state is already visible; cached only once applied, so a write skipped while the
            // Animator is inactive retries.
            if (SetBool(Param.Visible, animatorVisible))
                _visible = state;
        }

        public void SetAlpha(float alpha)
        {
            _clockAlpha = Unit(alpha);
            WriteParts();
        }

        public void SetCompassAlpha(float alpha)
        {
            _compassAlpha = Unit(alpha);
            WriteParts();
        }

        public void SetTime(string text) => WriteText(_time, ref _timeText, text);

        public void SetShipLeaving(bool shown)
        {
            _shipLeavingShown = shown;
            WriteParts();
        }

        public void SetHeading(float uv)
        {
            if (uv == _heading || float.IsNaN(uv) || !Alive)
                return;
            _heading = uv;
            // The tape is 360 degrees wide, so the whole texture is one turn and only x moves.
            _tape.uvRect = new Rect(uv, 0f, 1f, 1f);
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                case HudMotionCue.Intro:
                    SetVisible(true);
                    break;
                case HudMotionCue.Hide:
                    SetVisible(false);
                    break;
            }
        }

        // The root at the larger part's alpha, and each part's groups at its share of it (0 while the root is 0).
        private void WriteParts()
        {
            float root = Math.Max(_clockAlpha, _compassAlpha);
            float clock = root > 0f ? _clockAlpha / root : 0f;
            float compass = root > 0f ? _compassAlpha / root : 0f;
            WriteAlpha(_root, root);
            WriteAlpha(_shipLeaving, _shipLeavingShown ? clock : 0f);
            for (int i = 0; i < _clockParts.Length; i++)
                WriteAlpha(_clockParts[i], clock);
            for (int i = 0; i < _compassParts.Length; i++)
                WriteAlpha(_compassParts[i], compass);
        }

        // A group on each child of parent but the two skipped, the child's own where it has one; none without a parent.
        private static CanvasGroup[] PartGroups(Transform parent, Transform skip, Transform alsoSkip)
        {
            if ((object)parent == null)
                return Array.Empty<CanvasGroup>();
            var groups = new List<CanvasGroup>(parent.childCount);
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (ReferenceEquals(child, skip) || ReferenceEquals(child, alsoSkip))
                    continue;
                CanvasGroup group = child.GetComponent<CanvasGroup>();
                if ((object)group == null)
                    group = child.gameObject.AddComponent<CanvasGroup>();
                if ((object)group != null)
                    groups.Add(group);
            }
            return groups.ToArray();
        }
    }
}
