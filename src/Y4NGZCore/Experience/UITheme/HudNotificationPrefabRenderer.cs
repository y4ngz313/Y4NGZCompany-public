using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NotificationPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.NotificationPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.Notifications"/> with the theme's Notifications prefab (#1523 S8).</summary>
    public sealed class HudNotificationPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>The contract's Show length, in seconds, for a lane whose controller has no matching clip.</summary>
        public const float ShowFallbackSeconds = 0.20f;

        /// <summary>The contract's Hide length, in seconds, for a lane whose controller has no matching clip.</summary>
        public const float HideFallbackSeconds = 0.25f;

        /// <summary>The contract's Warning length, in seconds, for a lane whose controller has no matching clip.</summary>
        public const float WarningFallbackSeconds = 0.90f;

        /// <summary>Instantiates <see cref="HudPrefabContract.Notifications"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudNotificationPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Notifications, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudNotificationPrefabAttachment(binding);
    }

    /// <summary>
    /// The bound Notifications prefab (#1523 S8): three lanes (Tip, Global, Status) of three pooled cards
    /// each, stacked by their lane's layout group. Each card's own Animator plays Show, Hide and Warning;
    /// the lane's clip lengths are read once at bind from its first card's controller (one controller per
    /// lane), so the consumer's queue waits exactly as long as the theme animates. #1523 amendment 28: each lane
    /// parent carries a mod-set <c>CanvasGroup</c> (the prefab's own, else one added at bind, which goes with the
    /// instance) for <see cref="SetLaneAlpha"/>. The root Animator has no parameters, so <c>Play</c> drives nothing.
    /// </summary>
    internal sealed class HudNotificationPrefabAttachment : HudPrefabAttachment, IHudNotificationView
    {
        private const int LaneCount = 3;
        private const int CardCount = NotificationPath.CardCount;
        private const int Cards = LaneCount * CardCount;

        // Indexed lane * CardCount + card; a node the lane does not draw stays null.
        private readonly GameObject[] _cards = new GameObject[Cards];
        private readonly Animator[] _animators = new Animator[Cards];
        private readonly TextMeshProUGUI[] _headers = new TextMeshProUGUI[Cards];
        private readonly TextMeshProUGUI[] _bodies = new TextMeshProUGUI[Cards];
        private readonly CanvasGroup[] _badges = new CanvasGroup[Cards];

        // Indexed by lane.
        private readonly float[] _showSeconds = new float[LaneCount];
        private readonly float[] _hideSeconds = new float[LaneCount];
        private readonly float[] _warningSeconds = new float[LaneCount];
        private readonly CanvasGroup[] _laneGroups = new CanvasGroup[LaneCount];

        private readonly int[] _active = UnsetStates(Cards);
        private readonly string[][] _parameters = new string[Cards][];
        private readonly string[] _headerTexts = new string[Cards];
        private readonly string[] _bodyTexts = new string[Cards];

        internal HudNotificationPrefabAttachment(HudPrefabBinding binding)
            : base(binding)
        {
            _laneGroups[(int)HudNotificationLane.Tip] = LaneGroup(binding.Require<RectTransform>(NotificationPath.Tips));
            binding.Require<VerticalLayoutGroup>(NotificationPath.Tips);
            _laneGroups[(int)HudNotificationLane.Global] = LaneGroup(binding.Require<RectTransform>(NotificationPath.Globals));
            binding.Require<VerticalLayoutGroup>(NotificationPath.Globals);
            _laneGroups[(int)HudNotificationLane.Status] = LaneGroup(binding.Require<RectTransform>(NotificationPath.Statuses));
            binding.Require<VerticalLayoutGroup>(NotificationPath.Statuses);

            for (int n = 0; n < CardCount; n++)
            {
                int tip = Slot(HudNotificationLane.Tip, n);
                string card = BindCard(binding, tip, NotificationPath.Tip(n));
                _headers[tip] = binding.RequireText(Child(card, NotificationPath.Header));
                _bodies[tip] = binding.RequireText(Child(card, NotificationPath.Body));
                string badge = Child(card, NotificationPath.Badge);
                binding.Require<Image>(badge);
                _badges[tip] = binding.Require<CanvasGroup>(badge);
                binding.Require<Image>(Child(card, NotificationPath.Rule));

                int global = Slot(HudNotificationLane.Global, n);
                card = BindCard(binding, global, NotificationPath.Global(n));
                _bodies[global] = binding.RequireText(Child(card, NotificationPath.Body));
                binding.Require<Image>(Child(card, NotificationPath.RuleL));
                binding.Require<Image>(Child(card, NotificationPath.RuleR));

                int status = Slot(HudNotificationLane.Status, n);
                card = BindCard(binding, status, NotificationPath.Status(n));
                _headers[status] = binding.RequireText(Child(card, NotificationPath.Header));
                _bodies[status] = binding.RequireText(Child(card, NotificationPath.Body));
                binding.Require<Image>(Child(card, NotificationPath.Tick));
            }

            for (int lane = 0; lane < LaneCount; lane++)
            {
                AnimationClip[] clips = ClipsOf(_animators[lane * CardCount]);
                _showSeconds[lane] = ClipSeconds(clips, Param.Show, HudNotificationPrefabRenderer.ShowFallbackSeconds);
                _hideSeconds[lane] = ClipSeconds(clips, Param.Hide, HudNotificationPrefabRenderer.HideFallbackSeconds);
                _warningSeconds[lane] = ClipSeconds(clips, Param.Warning, HudNotificationPrefabRenderer.WarningFallbackSeconds);
            }
        }

        public void SetCard(HudNotificationLane lane, int index, string header, string body, bool warning, bool active)
        {
            if ((uint)lane >= LaneCount || (uint)index >= CardCount || !Alive)
                return;

            int slot = Slot(lane, index);
            // The cards are this prefab's own objects, so activation is safe here and is what lets the
            // lane's layout group stack the live ones.
            WriteActive(_cards[slot], ref _active[slot], active);
            if (_headers[slot] != null)
                WriteText(_headers[slot], ref _headerTexts[slot], header);
            WriteText(_bodies[slot], ref _bodyTexts[slot], body);
            if (_badges[slot] != null)
                WriteAlpha(_badges[slot], warning ? 1f : 0f);
        }

        public float PlayShow(HudNotificationLane lane, int index) => PlayCard(lane, index, Param.Show, _showSeconds);

        public float PlayHide(HudNotificationLane lane, int index) => PlayCard(lane, index, Param.Hide, _hideSeconds);

        public float PlayWarning(HudNotificationLane lane, int index) => PlayCard(lane, index, Param.Warning, _warningSeconds);

        public void SetLaneAlpha(HudNotificationLane lane, float alpha)
        {
            if ((uint)lane >= LaneCount || float.IsNaN(alpha))
                return;
            // WriteAlpha clamps, skips an unchanged value and does nothing once the instance is gone.
            WriteAlpha(_laneGroups[(int)lane], alpha);
        }

        // The root controller declares no parameters.
        protected override void Drive(HudMotionCue cue)
        {
        }

        // Fires the card's trigger when it can and always reports the lane's length, so the consumer's
        // queue keeps the theme's timing even when a card cannot play now (inactive, or the instance gone).
        private float PlayCard(HudNotificationLane lane, int index, string trigger, float[] seconds)
        {
            if ((uint)lane >= LaneCount)
                return 0f;
            if ((uint)index < CardCount)
            {
                int slot = Slot(lane, index);
                TriggerPooled(_animators[slot], ref _parameters[slot], trigger);
            }
            return seconds[(int)lane];
        }

        private string BindCard(HudPrefabBinding binding, int slot, string card)
        {
            // Transform.Find reaches the cards authored inactive.
            RectTransform rect = binding.Require<RectTransform>(card);
            _cards[slot] = rect != null ? rect.gameObject : null;
            binding.Require<CanvasGroup>(card);
            _animators[slot] = binding.Require<Animator>(card);
            return card;
        }

        // #1523 amendment 28: the lane parent's own group, else one added here; null when the parent is missing
        // (the bind then fails and the instance is destroyed).
        private static CanvasGroup LaneGroup(RectTransform lane)
        {
            if (lane == null)
                return null;
            CanvasGroup group = lane.GetComponent<CanvasGroup>();
            return group != null ? group : lane.gameObject.AddComponent<CanvasGroup>();
        }

        private static AnimationClip[] ClipsOf(Animator animator)
        {
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            return controller != null ? controller.animationClips : null;
        }

        // #1523 amendment 23: a clip named the trigger, or ending in "." or "_" plus the trigger, any case.
        private static float ClipSeconds(AnimationClip[] clips, string trigger, float fallback)
        {
            if (clips == null)
                return fallback;

            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null)
                    continue;
                string name = clip.name;
                if (name == null)
                    continue;
                if (string.Equals(name, trigger, StringComparison.OrdinalIgnoreCase))
                    return clip.length;

                int separator = name.Length - trigger.Length - 1;
                if (separator >= 0 && (name[separator] == '.' || name[separator] == '_')
                    && name.EndsWith(trigger, StringComparison.OrdinalIgnoreCase))
                    return clip.length;
            }
            return fallback;
        }

        private static int Slot(HudNotificationLane lane, int index) => (int)lane * CardCount + index;

        private static string Child(string card, string child) => card + "/" + child;
    }
}
