using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HotbarPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.HotbarPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.Hotbar"/> with the theme's Hotbar prefab (#1523).</summary>
    public sealed class HudHotbarPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>Instantiates <see cref="HudPrefabContract.Hotbar"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudHotbarPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Hotbar, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudHotbarPrefabAttachment(binding);
    }

    /// <summary>
    /// The bound Hotbar prefab (#1523): eight authored slots in a layout group, active up to the
    /// unlocked count so the group centres them, and a 0.1 s selection crossfade run by
    /// <see cref="HudPrefabSelectionFader"/> because no prefab clip may animate a value the mod sets:
    /// <c>Selected</c> fades in while the slot's <c>Frame</c> and <c>Index</c> fade out, as the larger
    /// selected slot replaces them (v6).
    /// </summary>
    internal sealed class HudHotbarPrefabAttachment : HudPrefabAttachment, IHudHotbarView
    {
        private const int SlotCount = HotbarPath.SlotCount;

        private readonly GameObject[] _slots = new GameObject[SlotCount];
        private readonly CanvasGroup[] _selected = new CanvasGroup[SlotCount];
        private readonly CanvasGroup[] _frames = new CanvasGroup[SlotCount];
        private readonly CanvasGroup[] _indices = new CanvasGroup[SlotCount];
        private readonly Image[] _icons = new Image[SlotCount];
        private readonly CanvasGroup _handsFull;

        // NaN until the slot's first SetSlot after attach, which snaps instead of fading.
        private readonly float[] _selectedTarget = UnsetCaches(SlotCount);
        private readonly Sprite[] _iconSprites = new Sprite[SlotCount];
        private readonly bool[] _iconKnown = new bool[SlotCount];
        private int _unlocked = -1;
        private HudPrefabSelectionFader _fader;

        internal HudHotbarPrefabAttachment(HudPrefabBinding binding)
            : base(binding)
        {
            for (int n = 0; n < SlotCount; n++)
            {
                // Transform.Find reaches the slots authored inactive.
                string slot = HotbarPath.Slot(n);
                RectTransform slotRect = binding.Require<RectTransform>(slot);
                binding.Require<CanvasGroup>(slot);
                _slots[n] = slotRect != null ? slotRect.gameObject : null;
                string frame = HotbarPath.SlotChild(n, HotbarPath.Frame);
                binding.Require<Image>(frame);
                _frames[n] = binding.Require<CanvasGroup>(frame);
                string selected = HotbarPath.SlotChild(n, HotbarPath.Selected);
                binding.Require<Image>(selected);
                _selected[n] = binding.Require<CanvasGroup>(selected);
                string number = HotbarPath.SlotChild(n, HotbarPath.Index);
                binding.Require<TextMeshProUGUI>(number);
                _indices[n] = binding.Require<CanvasGroup>(number);
                _icons[n] = binding.Require<Image>(HotbarPath.SlotChild(n, HotbarPath.Icon));
            }

            binding.Require<TextMeshProUGUI>(HotbarPath.HandsFull);
            _handsFull = binding.Require<CanvasGroup>(HotbarPath.HandsFull);
        }

        public void SetSlotCount(int unlocked)
        {
            if (!Alive)
                return;
            unlocked = Math.Max(0, Math.Min(SlotCount, unlocked));
            if (unlocked == _unlocked)
                return;
            _unlocked = unlocked;

            for (int n = 0; n < SlotCount; n++)
            {
                // The slots are this prefab's own objects, so activation is safe here and is what
                // lets the layout group centre the visible ones; their CanvasGroup stays as authored.
                bool active = n < unlocked;
                if (_slots[n].activeSelf != active)
                    _slots[n].SetActive(active);
                // #1523 (G2): a hidden slot draws nothing, so it forgets its selection; when it comes
                // back, its first SetSlot snaps to the live pose instead of fading from a stale one.
                if (!active)
                    _selectedTarget[n] = float.NaN;
            }
        }

        public void SetSlot(int index, Sprite icon, bool selected)
        {
            if ((uint)index >= SlotCount || !Alive)
                return;
            WriteSprite(_icons[index], ref _iconSprites[index], ref _iconKnown[index], icon);

            float target = selected ? 1f : 0f;
            float previous = _selectedTarget[index];
            CanvasGroup group = _selected[index];
            CanvasGroup frame = _frames[index];
            CanvasGroup number = _indices[index];
            if (target == previous)
            {
                // #1523 (S3): settled and no fade running, so a pose off its target is a holder's stale
                // snapshot (a monitor takeover hands back what it captured): snap back once it is free.
                if ((_fader == null || !_fader.enabled)
                    && !HudPrefabSelectionFader.IsPosed(group, frame, number, target)
                    && !HudPrefabSelectionFader.IsHeld(group, frame, number))
                    HudPrefabSelectionFader.Pose(group, frame, number, target);
                return;
            }
            _selectedTarget[index] = target;

            // Held by another holder: the target is recorded and the settled branch poses it on release.
            if (HudPrefabSelectionFader.IsHeld(group, frame, number))
                return;
            if (float.IsNaN(previous))
            {
                HudPrefabSelectionFader.Pose(group, frame, number, target);
                return;
            }
            if (group.alpha == target)
                return;

            if (_fader == null)
            {
                _fader = Instance.AddComponent<HudPrefabSelectionFader>();
                _fader.Bind(_selected, _frames, _indices, _selectedTarget);
            }
            _fader.enabled = true;
        }

        public void SetHandsFull(bool full) => WriteAlpha(_handsFull, full ? 1f : 0f);

        protected override void Drive(HudMotionCue cue)
        {
            // Select is optional in the contract: Trigger skips it when the controller lacks it.
            if (cue == HudMotionCue.Select)
                Trigger(Param.Select);
        }
    }

    /// <summary>
    /// Moves each hotbar slot's <c>Selected</c> alpha toward its target at <see cref="AlphaPerSecond"/>
    /// (a full swing in 0.1 s) from wherever it is, so a reversed change turns around mid-fade, with
    /// the slot's <c>Frame</c> and <c>Index</c> at the complement (#1523). Added at runtime to the
    /// prefab instance root and never serialized in a prefab; enabled only while a fade runs, and
    /// destroyed with the instance. A slot another holder suppresses (a monitor takeover) is left
    /// alone and does not keep the fader running; the attachment re-poses it once it is free.
    /// </summary>
    internal sealed class HudPrefabSelectionFader : MonoBehaviour
    {
        /// <summary>Alpha per second: 0 to 1 in 0.1 s.</summary>
        internal const float AlphaPerSecond = 10f;

        private CanvasGroup[] _selected;
        private CanvasGroup[] _frames;
        private CanvasGroup[] _indices;
        private float[] _targets;

        /// <summary>Writes one slot's selection pose: <c>Selected</c> at <paramref name="alpha"/>, <c>Frame</c> and <c>Index</c> at 1 - it.</summary>
        internal static void Pose(CanvasGroup selected, CanvasGroup frame, CanvasGroup index, float alpha)
        {
            selected.alpha = alpha;
            frame.alpha = 1f - alpha;
            index.alpha = 1f - alpha;
        }

        /// <summary>True when the slot already shows the pose for <paramref name="alpha"/>.</summary>
        internal static bool IsPosed(CanvasGroup selected, CanvasGroup frame, CanvasGroup index, float alpha) =>
            selected.alpha == alpha && frame.alpha == 1f - alpha && index.alpha == 1f - alpha;

        /// <summary>True while any of the slot's three groups is suppressed, so its alpha is not the mod's.</summary>
        internal static bool IsHeld(CanvasGroup selected, CanvasGroup frame, CanvasGroup index) =>
            HudSuppressionRegistry.IsSuppressed(selected) || HudSuppressionRegistry.IsSuppressed(frame)
            || HudSuppressionRegistry.IsSuppressed(index);

        /// <summary>Shares the attachment's per-slot groups and targets; a NaN target is a slot not yet assigned.</summary>
        internal void Bind(CanvasGroup[] selected, CanvasGroup[] frames, CanvasGroup[] indices, float[] targets)
        {
            _selected = selected;
            _frames = frames;
            _indices = indices;
            _targets = targets;
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        /// <summary>Steps every fade by <paramref name="deltaTime"/> seconds and disables itself once all have landed.</summary>
        internal void Advance(float deltaTime)
        {
            bool moving = false;
            if (_selected != null)
            {
                float step = deltaTime * AlphaPerSecond;
                for (int i = 0; i < _selected.Length; i++)
                {
                    float target = _targets[i];
                    CanvasGroup group = _selected[i];
                    if (float.IsNaN(target) || group == null || IsHeld(group, _frames[i], _indices[i]))
                        continue;

                    float alpha = group.alpha;
                    if (alpha == target)
                        continue;
                    alpha = alpha < target ? Math.Min(alpha + step, target) : Math.Max(alpha - step, target);
                    Pose(group, _frames[i], _indices[i], alpha);
                    moving |= alpha != target;
                }
            }

            if (!moving)
                enabled = false;
        }
    }
}
