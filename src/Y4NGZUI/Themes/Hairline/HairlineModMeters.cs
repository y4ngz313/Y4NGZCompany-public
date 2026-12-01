using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1882 (C4): Oxygen's and InsanityDisplay's meters (<see cref="IHudMeterReader"/>) drawn as Hairline bars on the live
    /// Vitals prefab instance; <see cref="NativePlayerHudController"/> ticks it after its vitals replay.
    /// <para>A bar is a copy of the instance's Battery, a sibling of it named <see cref="OxygenName"/> or
    /// <see cref="InsanityName"/>: its group at alpha 1 under the Vitals group's fade, its frame and fill in Ink, its low tick
    /// removed and its Pct column holding the mod's label. The copies die with the instance, so this class destroys nothing:
    /// a new instance gets its own once, and the same instance keeps them (found by name, never doubled). The prefab
    /// Animator's curves and the Vitals view name Battery's own paths, so neither reaches a copy, and nothing here writes the
    /// original Battery or its children.</para>
    /// <para>A bar shows while its mod is available and its value ready, in fixed slots under the battery's, oxygen first. Each
    /// tick writes only what changed: activity and slot when the shown set changes, the fill when it moves by more than
    /// <see cref="FillEpsilon"/>, oxygen's colours when its fill crosses <see cref="OxygenDangerBelow"/>; the label once per
    /// build. Nothing is looked up or allocated per tick. Engine-light (no BepInEx, Harmony or game types), so the HUD Core
    /// harness runs it over the real slot and prefab renderer.</para>
    /// </summary>
    internal sealed class HairlineModMeters
    {
        // Lawson's picks (#1882 C4, provisional), one constant each.
        /// <summary>Pick a: the label takes the copy's Pct column, right of the bar; the label only, never a percent.</summary>
        internal const string LabelColumn = "Pct";
        /// <summary>Pick b: fixed slots; the first bar sits one pitch under the battery whether or not a battery item is held.</summary>
        internal const int FirstSlot = 1;
        /// <summary>Pick c: oxygen's fill and label turn Danger below this fill.</summary>
        internal const float OxygenDangerBelow = 0.25f;
        /// <summary>Pick d: oxygen's label.</summary>
        internal const string OxygenLabel = "O2";
        /// <summary>Pick d: InsanityDisplay's label.</summary>
        internal const string InsanityLabel = "INS";

        internal const string OxygenName = "C4Meter.Oxygen";
        internal const string InsanityName = "C4Meter.Insanity";

        /// <summary>Canvas units from one slot to the next: a battery frame (7.67 tall) and a 4.33 gap.</summary>
        internal const float Pitch = 12f;

        /// <summary>The smallest fill change written.</summary>
        internal const float FillEpsilon = 0.001f;

        // Battery's children the copy dresses or drops (the Hairline bundle's Vitals; Meter is the contract's Battery/Meter).
        private const string FrameChild = "MeterFrame";
        private const string MeterChild = "Meter";
        private const string LowTickChild = "LowTick";

        // The layout (C4 answer 3, mock sheets 1-8; the perk row from revision 2 item 3) in Vitals-root canvas units, x right
        // and y down from the root's top-left. The rows prove from these that the bars clear every other vital.
        internal const float RootHeight = 162f;
        /// <summary>The battery group, its Pct ink at "100%" included.</summary>
        internal static readonly LayoutBox BatteryGroup = new LayoutBox(119.50f, 195.37f, 92.58f, 104.43f);
        /// <summary>The battery's frame and label, slot 0; slot n is this box <see cref="Pitch"/> times n lower.</summary>
        internal static readonly LayoutBox BatterySlot = new LayoutBox(120.57f, 195.37f, 95.06f, 102.81f);
        /// <summary>The ring's ink circle (radius 42.8 about 69.17, 72.99).</summary>
        internal static readonly LayoutBox Ring = new LayoutBox(26.4f, 112.0f, 30.2f, 115.8f);
        internal static readonly LayoutBox Utility = new LayoutBox(44.14f, 83.47f, 123.27f, 149.27f);
        /// <summary>The HP text at "100 HP".</summary>
        internal static readonly LayoutBox HpText = new LayoutBox(118.67f, 164.17f, 61.00f, 69.44f);
        /// <summary>The weight text at eight glyphs.</summary>
        internal static readonly LayoutBox WeightText = new LayoutBox(120.57f, 181.25f, 76.60f, 85.05f);
        internal static readonly LayoutBox Mic = new LayoutBox(115.98f, 122.65f, 41.53f, 48.20f);
        /// <summary>The ring's centre line, where Upgrades' perk-status row docks its left-middle.</summary>
        internal const float RingCentreY = 72.99f;
        /// <summary>
        /// Half the perk row's height, 12 px at 1080p; it docks on PlayerInfoLayer, which HUD scale leaves at its size.
        /// </summary>
        internal const float PerkRowHalfHeight = 5.625f;
        /// <summary>The HUD box centre HUD scale shrinks the prefab layer toward, in this frame.</summary>
        internal const float HudScaleCentreY = 253.125f;

        private readonly Bar _oxygen;
        private readonly Bar _insanity;

        // The instance the bars belong to, and its Battery and the Battery's place; all null while there is no instance or
        // the instance has no Battery.
        private Transform _instance;
        private RectTransform _battery;
        private Vector2 _batteryAt;

        /// <param name="oxygen">Oxygen's reader; null draws no oxygen bar.</param>
        /// <param name="insanity">InsanityDisplay's reader; null draws no insanity bar.</param>
        internal HairlineModMeters(IHudMeterReader oxygen, IHudMeterReader insanity)
        {
            _oxygen = new Bar(oxygen, OxygenName, OxygenLabel, true);
            _insanity = new Bar(insanity, InsanityName, InsanityLabel, false);
        }

        /// <summary>Pick b's slot rule for InsanityDisplay's bar: under oxygen's while that shows, else in its place.</summary>
        internal static int InsanitySlot(bool oxygenShown) => oxygenShown ? FirstSlot + 1 : FirstSlot;

        /// <summary>
        /// One frame on <paramref name="instance"/>, the Vitals prefab instance root; null drops every reference. A new
        /// instance (or one the bars were not built on) builds the bars of the available mods; a mod that becomes available
        /// later gets its bar on the next tick.
        /// </summary>
        internal void Tick(Transform instance)
        {
            if (instance == null)
            {
                Release();
                return;
            }
            // A live instance that is the cached reference means the cached one lives too: this one compare covers Unity null.
            if (!ReferenceEquals(instance, _instance))
                Rebind(instance);
            if ((object)_battery == null)
                return;

            bool oxygenAvailable = _oxygen.Available;
            bool insanityAvailable = _insanity.Available;
            if (oxygenAvailable && !_oxygen.Tried)
                Build(_oxygen);
            if (insanityAvailable && !_insanity.Tried)
                Build(_insanity);

            bool oxygenShown = _oxygen.Show(oxygenAvailable, FirstSlot, _batteryAt);
            _insanity.Show(insanityAvailable, InsanitySlot(oxygenShown), _batteryAt);
        }

        /// <summary>Drops every reference and destroys nothing: the bars stay on their instance and go with it.</summary>
        internal void Release()
        {
            _instance = null;
            _battery = null;
            _oxygen.Drop();
            _insanity.Drop();
        }

        // A new instance: no bars yet. Without a Battery it gets none, and nothing more is looked up on it.
        private void Rebind(Transform instance)
        {
            Release();
            _instance = instance;
            var battery = instance.Find(HudPrefabContract.VitalsPath.Battery) as RectTransform;
            if (battery == null)
                return;
            _battery = battery;
            _batteryAt = battery.anchoredPosition;
        }

        // Finds the bar under the instance by name, or copies the instance's Battery there, then dresses it once.
        private void Build(Bar bar)
        {
            bar.Tried = true;
            Transform copy = _instance.Find(bar.Name);
            if (copy == null)
            {
                GameObject made = UnityEngine.Object.Instantiate(_battery.gameObject, _instance, false);
                made.name = bar.Name;
                copy = made.transform;
                // No blink on a copy.
                Transform lowTick = copy.Find(LowTickChild);
                if (lowTick != null)
                    UnityEngine.Object.DestroyImmediate(lowTick.gameObject);
            }
            bar.Dress(copy);
        }

        private static T Child<T>(Transform parent, string name) where T : Component
        {
            Transform node = parent.Find(name);
            return node != null ? node.GetComponent<T>() : null;
        }

        /// <summary>A rectangle in the layout's frame (x right, y down, canvas units).</summary>
        internal readonly struct LayoutBox
        {
            internal LayoutBox(float left, float right, float top, float bottom)
            {
                Left = left;
                Right = right;
                Top = top;
                Bottom = bottom;
            }

            internal float Left { get; }
            internal float Right { get; }
            internal float Top { get; }
            internal float Bottom { get; }
        }

        // One mod's bar: its reader, the copy it draws on, and what was last written there.
        private sealed class Bar
        {
            private readonly IHudMeterReader _reader;
            private readonly string _label;
            // Oxygen's: fill and label turn Danger below OxygenDangerBelow.
            private readonly bool _warns;

            private GameObject _root;
            private RectTransform _rect;
            private Image _meter;
            private TMP_Text _labelText;
            private bool _shown;
            private int _slot;
            private float _fill;
            private bool _danger;

            internal Bar(IHudMeterReader reader, string name, string label, bool warns)
            {
                _reader = reader;
                Name = name;
                _label = label;
                _warns = warns;
            }

            internal string Name { get; }

            /// <summary>The build ran on this instance (found or copied); never repeated until the next rebind.</summary>
            internal bool Tried { get; set; }

            internal bool Available => _reader != null && _reader.Available;

            internal void Drop()
            {
                Tried = false;
                _root = null;
                _rect = null;
                _meter = null;
                _labelText = null;
            }

            // The build's one write of each: the group follows the Vitals group at full alpha, the frame and fill ink over a
            // copy taken mid-blink, and the label in its colour. A copy without its rect or Meter is not one of these bars.
            internal void Dress(Transform copy)
            {
                var rect = copy as RectTransform;
                Image meter = Child<Image>(copy, MeterChild);
                if (rect == null || meter == null)
                    return;
                _root = copy.gameObject;
                _rect = rect;
                _meter = meter;

                CanvasGroup group = copy.GetComponent<CanvasGroup>();
                if (group != null)
                {
                    group.alpha = 1f;
                    group.ignoreParentGroups = false;
                }
                Image frame = Child<Image>(copy, FrameChild);
                if (frame != null)
                    frame.color = HairlineStyle.Ink;
                meter.color = HairlineStyle.Ink;
                _labelText = Child<TMP_Text>(copy, LabelColumn);
                if (_labelText != null)
                {
                    _labelText.text = _label;
                    _labelText.color = HairlineStyle.InkDim;
                }

                _fill = meter.fillAmount;
                _shown = _root.activeSelf;
                _slot = -1;
                _danger = false;
            }

            // One frame: returns whether the bar shows. Writes only what changed since the last frame or the build.
            internal bool Show(bool available, int slot, Vector2 batteryAt)
            {
                if ((object)_root == null)
                    return false;

                float fill = 0f;
                bool shown = available && _reader.TryRead(out fill);
                if (shown != _shown)
                {
                    _shown = shown;
                    _root.SetActive(shown);
                }
                if (!shown)
                    return false;

                if (slot != _slot)
                {
                    _slot = slot;
                    _rect.anchoredPosition = new Vector2(batteryAt.x, batteryAt.y - Pitch * slot);
                }
                if (Mathf.Abs(fill - _fill) > FillEpsilon)
                {
                    _fill = fill;
                    _meter.fillAmount = fill;
                }
                if (_warns)
                {
                    bool danger = fill < OxygenDangerBelow;
                    if (danger != _danger)
                    {
                        _danger = danger;
                        _meter.color = danger ? HairlineStyle.Danger : HairlineStyle.Ink;
                        if (_labelText != null)
                            _labelText.color = danger ? HairlineStyle.Danger : HairlineStyle.InkDim;
                    }
                }
                return true;
            }
        }
    }
}
