using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S2): what the hotbar renderer reads from the vanilla HUD. Every member is a live
    /// read of the field vanilla (or a mod that replaces vanilla's arrays) last wrote; nothing here
    /// is cached by the implementation, so array replacement and growth show up on the next read.
    /// </summary>
    internal interface IHotbarSource<TSprite> where TSprite : class
    {
        /// <summary>Live <c>HUDManager.itemSlotIconFrames.Length</c>; 0 when the array is missing.</summary>
        int SlotCount { get; }

        /// <summary>Live <c>itemSlotIcons[slot]</c> exists, is enabled and has a sprite; false past the icons array.</summary>
        bool IsSlotIconShown(int slot);

        TSprite GetSlotSprite(int slot);

        Color GetSlotIconColor(int slot);

        /// <summary><c>PlayerControllerB.currentItemSlot</c>; 50 is the utility slot.</summary>
        int SelectedSlot { get; }

        /// <summary><c>itemOnlySlotIcon</c> is enabled and has a sprite.</summary>
        bool IsUtilityIconShown { get; }

        TSprite UtilitySprite { get; }

        Color UtilityIconColor { get; }

        /// <summary><c>HUDManager.utilitySlotKeyText.text</c>, written by vanilla's <c>SetUtilitySlotKeyText</c>.</summary>
        string UtilityKeyText { get; }

        /// <summary><c>HUDManager.holdingTwoHandedItem.enabled</c>.</summary>
        bool IsHandsFull { get; }

        /// <summary><c>HUDManager.holdingTwoHandedItem.text</c>.</summary>
        string HandsFullText { get; }

        /// <summary>
        /// <c>HUDManager.Inventory.canvasGroup.alpha</c> (vanilla's PingHUDElement fade); 1 when missing. #1560 (U2): while
        /// the turret focus alone holds that group (or its release's fade-in runs), the value that hold hands back
        /// (registry hand-back alpha), as the host root's dim covers the row.
        /// </summary>
        float InventoryAlpha { get; }
    }

    /// <summary>The vanilla writer whose postfix asked for this refresh; <see cref="Frame"/> is the per-frame read.</summary>
    internal enum HotbarWriter
    {
        Frame,
        Switch,
        Grab,
        Drop,
        Place,
        Destroy
    }

    /// <summary>One drawn slot. The sprite and icon color are the stock icon's, verbatim (D2).</summary>
    internal struct HotbarSlotView<TSprite> where TSprite : class
    {
        public bool Occupied;
        public TSprite Sprite;
        public Color IconColor;
        public bool Selected;
        public float Pulse;
        public string KeyLabel;
    }

    /// <summary>
    /// #1523 (S2): the two hotbar surfaces resolve separately. <see cref="HudSurface.Hotbar"/> is the
    /// main slot row and HANDS FULL; <see cref="HudSurface.UtilitySlot"/> is the utility slot alone.
    /// </summary>
    internal static class HotbarSurfaceGate
    {
        internal static bool HotbarOwned => HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar);

        internal static bool UtilitySlotOwned => HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.UtilitySlot);
    }

    /// <summary>
    /// #1523 (S3): the Hotbar prefab's slot counts. Physical slots are vanilla's live
    /// <c>HUDManager.itemSlotIconFrames.Length</c> (Deeper Pockets extends that array to every slot it
    /// can ever unlock, so it is never the unlocked count); unlocked slots are Y4NGZUpgrades' own count
    /// when it reports one, clamped to 0..physical, and every physical slot otherwise. Engine-free.
    /// </summary>
    internal static class HotbarSlotCounts
    {
        internal static void Resolve(int physicalLength, int? upgradesUnlocked, out int physical, out int unlocked)
        {
            physical = physicalLength > 0 ? physicalLength : 0;
            if (!upgradesUnlocked.HasValue)
            {
                unlocked = physical;
                return;
            }

            int reported = upgradesUnlocked.Value;
            unlocked = reported < 0 ? 0 : reported > physical ? physical : reported;
        }
    }

    /// <summary>
    /// #1523 (H1): how one hotbar surface's content text reads. A theme attachment supplies it with its
    /// look; #1523 (T1): an unthemed surface reads <see cref="Verbatim"/>. Engine-free.
    /// </summary>
    internal readonly struct HotbarContentStyle
    {
        /// <summary>The source text as authored, at full opacity: the unthemed style and a look's default.</summary>
        internal static readonly HotbarContentStyle Verbatim = new HotbarContentStyle(false, 1f, false);

        internal HotbarContentStyle(bool upperCase, float opacity, bool bareKeyLabel)
        {
            UpperCase = upperCase;
            Opacity = opacity;
            BareKeyLabel = bareKeyLabel;
        }

        /// <summary>HANDS FULL is shown in upper case.</summary>
        internal bool UpperCase { get; }

        /// <summary>The content opacity the surface's alpha is multiplied by.</summary>
        internal float Opacity { get; }

        /// <summary>The utility key label drops one enclosing pair of square brackets (<see cref="BareKey"/>).</summary>
        internal bool BareKeyLabel { get; }

        /// <summary>
        /// <paramref name="label"/> without one enclosing pair of square brackets (vanilla's <c>[TAB]</c>
        /// reads <c>TAB</c>); anything else, including <c>[]</c> and null, unchanged.
        /// </summary>
        internal static string BareKey(string label)
        {
            return label != null && label.Length > 2 && label[0] == '[' && label[label.Length - 1] == ']'
                ? label.Substring(1, label.Length - 2)
                : label;
        }
    }

    /// <summary>Which hotbar theme slots play <c>HudMotionCue.Select</c> for one paint.</summary>
    [Flags]
    internal enum HotbarSelectCue
    {
        None = 0,

        /// <summary>The <see cref="HudSurface.Hotbar"/> slot: the row's selected slot changed.</summary>
        Row = 1,

        /// <summary>The <see cref="HudSurface.UtilitySlot"/> slot: the utility slot was selected or deselected.</summary>
        Utility = 2
    }

    /// <summary>
    /// #1523 (H1): the Select cue rule. Each surface's selection is what it last painted: the row's
    /// selected slot (-1 for none) and whether the utility slot is selected. A paint plays Select on a
    /// surface only when that selection differs from the last painted one and the paint came from a
    /// local <c>SwitchToItemSlot</c> postfix (<see cref="HotbarWriter.Switch"/> or
    /// <see cref="HotbarWriter.Grab"/>), so a switch plays it once, and a move between the row and the
    /// utility slot plays it on both surfaces (one loses its selection, the other gains it). The first
    /// paint, a frame read, a drop, a place or a destroy that finds a different selection only records
    /// it. Mutable struct: keep it in a non-readonly field; assign <c>default</c> to re-prime. Engine-free.
    /// </summary>
    internal struct HotbarSelectCues
    {
        private bool _primed;
        private int _row;
        private bool _utility;

        /// <summary>Records the painted selection and returns the surfaces whose Select cue plays now.</summary>
        internal HotbarSelectCue Step(int rowSelected, bool utilitySelected, HotbarWriter writer)
        {
            HotbarSelectCue cue = HotbarSelectCue.None;
            if (_primed && (writer == HotbarWriter.Switch || writer == HotbarWriter.Grab))
            {
                if (rowSelected != _row)
                    cue |= HotbarSelectCue.Row;
                if (utilitySelected != _utility)
                    cue |= HotbarSelectCue.Utility;
            }

            _primed = true;
            _row = rowSelected;
            _utility = utilitySelected;
            return cue;
        }
    }

    /// <summary>
    /// #1523 (S2): the hotbar as the renderer draws it, mirrored from vanilla's outputs on every
    /// <see cref="Refresh"/>. Vanilla keeps computing (D5): selection, occupancy, the HANDS FULL
    /// notice and the inventory fade are read, never re-derived, and the slot arrays are re-read
    /// every refresh because HotbarPlus and ReservedItemSlotCore replace them and Deeper Pockets
    /// extends them. Only the chrome is ours: key numbers, selection, the drop pulse, the empty
    /// fade and the HANDS FULL casing. The content style comes from the theme's look while a surface
    /// is themed and is <see cref="HotbarContentStyle.Verbatim"/> otherwise.
    ///
    /// <para>Engine-free on purpose: <c>GlobalUiToggleRegression</c> links this file and drives it
    /// with fake sources. Slot storage grows to the largest count seen and never shrinks, the key
    /// labels come from a static table and the HANDS FULL text and the utility key label are rebuilt
    /// only when their source text or style changes, so a refresh allocates nothing once grown.</para>
    /// </summary>
    internal sealed class HotbarViewModel<TSprite> where TSprite : class
    {
        public const int VanillaSlotCount = 4;
        public const int UtilitySlotIndex = 50;
        public const float PulseSeconds = 0.3f;
        public const float EmptyFadeSeconds = 0.35f;

        // Key numbers show only on vanilla's four slots, so the table never needs more entries.
        private static readonly string[] KeyLabels = { "1", "2", "3", "4" };

        private SlotState[] _slots = new SlotState[VanillaSlotCount];
        private SlotState _utility;
        private int _slotCount;
        private bool _refreshed;
        private float _previousNow;
        private float _rowFade;
        private float _utilityFade;
        private string _handsFullSource;
        private bool _handsFullUpper;
        private string _utilityKeySource;
        private bool _utilityKeyBare;
        private string _utilityKeyLabel;

        public bool HotbarDrawn { get; private set; }

        public bool UtilityDrawn { get; private set; }

        public int SlotCount => _slotCount;

        /// <summary>The main slot drawn as selected; -1 when none is (the utility slot or a slot past the row).</summary>
        public int SelectedIndex { get; private set; }

        public HotbarSlotView<TSprite> Utility => _utility.View;

        public bool KeyNumbersShown => _slotCount == VanillaSlotCount;

        public bool HandsFullShown { get; private set; }

        public string HandsFullText { get; private set; }

        public float RowAlpha { get; private set; }

        public float UtilityAlpha { get; private set; }

        /// <summary>The slot at <paramref name="index"/>; an empty view past <see cref="SlotCount"/>.</summary>
        public HotbarSlotView<TSprite> GetSlot(int index)
        {
            return (uint)index < (uint)_slotCount ? _slots[index].View : default;
        }

        public void Refresh(
            IHotbarSource<TSprite> source,
            HotbarWriter writer,
            bool hotbarOwned,
            bool utilityOwned,
            HotbarContentStyle rowStyle,
            HotbarContentStyle utilityStyle,
            float now)
        {
            int count = source.SlotCount;
            if (count < 0)
                count = 0;
            if (count > _slots.Length)
            {
                var grown = new SlotState[count];
                Array.Copy(_slots, grown, _slotCount);
                _slots = grown;
            }
            else if (count < _slotCount)
            {
                // Slots past the new count are gone: their pulses end, and a later regrowth starts
                // them empty rather than from what they showed before.
                Array.Clear(_slots, count, _slotCount - count);
            }

            bool keyNumbers = count == VanillaSlotCount;
            int selected = source.SelectedSlot;
            bool pulseWriter = writer == HotbarWriter.Drop || writer == HotbarWriter.Place;
            bool anyOccupied = false;
            for (int i = 0; i < count; i++)
            {
                ref SlotState slot = ref _slots[i];
                bool wasOccupied = slot.View.Occupied;
                bool occupied = source.IsSlotIconShown(i);
                anyOccupied |= occupied;
                slot.View.Occupied = occupied;
                slot.View.Sprite = occupied ? source.GetSlotSprite(i) : null;
                slot.View.IconColor = occupied ? source.GetSlotIconColor(i) : default;
                slot.View.Selected = i == selected && selected != UtilitySlotIndex;
                slot.View.KeyLabel = keyNumbers ? KeyLabels[i] : null;
                slot.View.Pulse = AdvancePulse(ref slot, hotbarOwned, pulseWriter && wasOccupied && !occupied, now);
            }
            _slotCount = count;
            SelectedIndex = (uint)selected < (uint)count && selected != UtilitySlotIndex ? selected : -1;

            bool utilityWasOccupied = _utility.View.Occupied;
            bool utilityOccupied = source.IsUtilityIconShown;
            _utility.View.Occupied = utilityOccupied;
            _utility.View.Sprite = utilityOccupied ? source.UtilitySprite : null;
            _utility.View.IconColor = utilityOccupied ? source.UtilityIconColor : default;
            _utility.View.Selected = selected == UtilitySlotIndex;
            _utility.View.KeyLabel = UtilityKeyLabel(source.UtilityKeyText, utilityStyle.BareKeyLabel);
            _utility.View.Pulse = AdvancePulse(
                ref _utility, utilityOwned, pulseWriter && utilityWasOccupied && !utilityOccupied, now);

            // The empty fade snaps on the first refresh and whenever its surface is (re)gained.
            float step = _refreshed && now > _previousNow ? (now - _previousNow) / EmptyFadeSeconds : 0f;
            float rowTarget = anyOccupied ? 1f : 0f;
            _rowFade = _refreshed && hotbarOwned && HotbarDrawn
                ? MoveTowards(_rowFade, rowTarget, step)
                : rowTarget;
            float utilityTarget = utilityOccupied ? 1f : 0f;
            _utilityFade = _refreshed && utilityOwned && UtilityDrawn
                ? MoveTowards(_utilityFade, utilityTarget, step)
                : utilityTarget;

            HandsFullShown = hotbarOwned && source.IsHandsFull;
            string handsFull = source.HandsFullText;
            bool upper = rowStyle.UpperCase;
            if (upper != _handsFullUpper || !string.Equals(handsFull, _handsFullSource, StringComparison.Ordinal))
            {
                _handsFullSource = handsFull;
                _handsFullUpper = upper;
                HandsFullText = handsFull != null && upper
                    ? handsFull.ToUpperInvariant()
                    : handsFull;
            }

            RowAlpha = hotbarOwned ? source.InventoryAlpha * _rowFade * rowStyle.Opacity : 0f;
            UtilityAlpha = utilityOwned ? _utilityFade * utilityStyle.Opacity : 0f;
            HotbarDrawn = hotbarOwned;
            UtilityDrawn = utilityOwned;
            _previousNow = now;
            _refreshed = true;
        }

        // The source text itself, or its bare form rebuilt only when the text or the style changed.
        private string UtilityKeyLabel(string source, bool bare)
        {
            if (bare != _utilityKeyBare || !string.Equals(source, _utilityKeySource, StringComparison.Ordinal))
            {
                _utilityKeySource = source;
                _utilityKeyBare = bare;
                _utilityKeyLabel = bare ? HotbarContentStyle.BareKey(source) : source;
            }

            return _utilityKeyLabel;
        }

        // Starts the pulse when asked, ends it at PulseSeconds, and drops it while its surface is not owned.
        private static float AdvancePulse(ref SlotState slot, bool owned, bool start, float now)
        {
            if (!owned)
            {
                slot.Pulsing = false;
                return 0f;
            }

            if (start)
            {
                slot.Pulsing = true;
                slot.PulseStart = now;
            }

            if (!slot.Pulsing)
                return 0f;
            if (now >= slot.PulseStart + PulseSeconds)
            {
                slot.Pulsing = false;
                return 0f;
            }

            return Mathf.Clamp(1f - (now - slot.PulseStart) / PulseSeconds, 0f, 1f);
        }

        private static float MoveTowards(float current, float target, float maxDelta)
        {
            if (current < target)
                return current + maxDelta >= target ? target : current + maxDelta;
            return current - maxDelta <= target ? target : current - maxDelta;
        }

        private struct SlotState
        {
            public HotbarSlotView<TSprite> View;
            public bool Pulsing;
            public float PulseStart;
        }
    }
}
