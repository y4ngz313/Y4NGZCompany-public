using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame vitals' hold on the stock top-left, one <see cref="VisorStockLeaves"/>: Core's hide-only claim on the
    /// push-to-talk icon, on the CRITICAL INJURY caption's text and frame while the vitals draw the caption, and on each
    /// direct child of vanilla's corner (<c>TopLeftCorner</c>, the <c>PlayerInfo</c> group) but those another claim owns
    /// and hands back while it cannot draw: the battery readout and its unlit gauge (the frame hotbar's,
    /// <see cref="VisorBatteryStock"/>), the utility slot, the status text, the planet card, the clock and the compass.
    /// The weight's child and the caption are claimed while the bundle's small warning triangle copied, the caption only
    /// while its cue hook is applied too, and the Oxygen mod's meter while the vitals draw the oxygen row; the health
    /// figure, its hit flash, the sprint meter, the body-part glow and every child no code names, one a mod adds later
    /// included, always are, a child with its own Canvas as well. The corner itself, its group and its HUD element are
    /// never touched, so vanilla's hides still hide every piece. The other owners' children, the weight's, the meter and
    /// the caption's nodes are found from HUDManager's fields (the gauge, the meter and the caption by name) on the first
    /// refresh with a HUD and again only when a child read by index differs from the last refresh's or a caption node was
    /// destroyed; any other refresh compares the children by reference alone. Without a HUD nothing under the corner is
    /// claimed and nothing is remembered.
    /// </summary>
    internal sealed class VisorVitalsStock
    {
        /// <summary>The Oxygen mod's meter under the corner, where the mod puts its copy of the sprint meter.</summary>
        internal const string OxygenMeterPath = "OxygenMeter";

        // The caption's text and its frame, under HUDManager.HUDContainer.
        private const string CaptionTextPath = "SpecialHUDGraphics/CriticalInjury/TipLeft1";
        private const string CaptionFramePath = "SpecialHUDGraphics/CriticalInjury/Image (1)";

        // The nodes outside the corner, ahead of its children.
        private const int PushToTalk = 0;
        private const int CaptionText = 1;
        private const int CaptionFrame = 2;
        private const int Outside = 3;

        // A field under each child another claim owns: the lit battery readout, the utility slot, the status text, the
        // planet card, the clock and the compass.
        private static readonly Func<HUDManager, Component>[] OwnerFields =
        {
            hud => hud.batteryIcon, hud => hud.batteryMeter, hud => hud.itemOnlySlotIconFrame, hud => hud.itemOnlySlotIcon,
            hud => hud.statusEffectText, hud => hud.planetIntroAnimator, hud => hud.clockNumber, hud => hud.compassImage,
        };

        private readonly Func<bool> _smallTriangle;
        private readonly Func<bool> _captionCue;
        private readonly Func<bool> _oxygenRow;
        // The children other claims own: one per owner field, then the unlit battery gauge.
        private readonly Transform[] _owned = new Transform[OwnerFields.Length + 1];
        private Transform _weight;
        private Transform _oxygen;
        private Transform _captionText;
        private Transform _captionFrame;
        private Transform[] _children = Array.Empty<Transform>(); // the corner's children as the last refresh read them
        private int _childCount = -1; // their count then; -1 until read with a HUD

        private VisorVitalsStock(Func<bool> smallTriangle, Func<bool> captionCue, Func<bool> oxygenRow)
        {
            _smallTriangle = smallTriangle;
            _captionCue = captionCue;
            _oxygenRow = oxygenRow;
        }

        /// <summary>
        /// The claim on <paramref name="corner"/> and the push-to-talk icon and caption outside it, refreshed and disposed
        /// with the vitals: the weight's child while <paramref name="smallTriangle"/> reads true, the caption's nodes while
        /// it and <paramref name="captionCue"/> do and the Oxygen mod's meter while <paramref name="oxygenRow"/> does, each
        /// read on every refresh. <paramref name="released"/>, when given, gets each node just after its claim is let go.
        /// </summary>
        internal static VisorStockLeaves Claim(Transform corner, Func<bool> smallTriangle, Func<bool> captionCue,
            Func<bool> oxygenRow, Action<Transform> released)
        {
            var rule = new VisorVitalsStock(smallTriangle, captionCue, oxygenRow);
            return new VisorStockLeaves(corner, rule.Count, rule.Find, released, canvasNodes: true);
        }

        /// <summary>
        /// The hit flash's alpha at <paramref name="health"/>, as vanilla's <c>HUDManager.UpdateHealthUI</c> sets it: the
        /// missing share below 100, none from 100 up. Vanilla writes it only when health changes, so the vitals write it
        /// again when they hand the flash back.
        /// </summary>
        internal static float SelfRedAlpha(int health) => health < 100 ? (100 - health) / 100f : 0f;

        // The nodes outside the corner, then its children, each read by index and compared with the last refresh's; the
        // nodes this rule names are found again when any child differs (one arrived, left or moved, at the same count too)
        // or a caption node was destroyed. Without a HUD the corner's children are not counted and nothing is kept, so
        // the first refresh with one finds them.
        private int Count(Transform corner)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
            {
                _childCount = -1;
                return Outside;
            }

            int count = corner.childCount;
            bool changed = count != _childCount || Died(_captionText) || Died(_captionFrame);
            if (count > _children.Length)
                Array.Resize(ref _children, count);
            for (int i = 0; i < _children.Length; i++)
            {
                Transform child = i < count ? corner.GetChild(i) : null;
                changed |= !ReferenceEquals(child, _children[i]);
                _children[i] = child;
            }

            _childCount = count;
            if (changed)
                FindNamed(corner, hud);
            return Outside + count;
        }

        // Node `node`: the push-to-talk icon by HUDManager's field and the caption's nodes as last found, then the corner's
        // children as Count read them this refresh; null for a node another claim owns or the vitals do not draw now.
        private Transform Find(Transform corner, int node)
        {
            switch (node)
            {
                case PushToTalk:
                    HUDManager hud = HUDManager.Instance;
                    return hud != null && hud.PTTIcon != null ? hud.PTTIcon.transform : null;
                case CaptionText:
                    return CaptionDrawn() ? _captionText : null;
                case CaptionFrame:
                    return CaptionDrawn() ? _captionFrame : null;
            }

            Transform child = _children[node - Outside];
            if (ReferenceEquals(child, _weight))
                return _smallTriangle() ? child : null;
            if (ReferenceEquals(child, _oxygen))
                return _oxygenRow() ? child : null;
            for (int i = 0; i < _owned.Length; i++)
            {
                if (ReferenceEquals(child, _owned[i]))
                    return null;
            }

            return child;
        }

        private bool CaptionDrawn() => _smallTriangle() && _captionCue();

        // The children another claim owns, the weight's and the Oxygen mod's meter under the corner as it is now, and the
        // caption's nodes under the HUD container.
        private void FindNamed(Transform corner, HUDManager hud)
        {
            for (int i = 0; i < OwnerFields.Length; i++)
                _owned[i] = ChildHolding(corner, OwnerFields[i](hud));
            _owned[OwnerFields.Length] = corner.Find(VisorBatteryStock.GaugePath);
            _weight = ChildHolding(corner, hud.weightCounter);
            _oxygen = corner.Find(OxygenMeterPath);
            Transform container = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            _captionText = container != null ? container.Find(CaptionTextPath) : null;
            _captionFrame = container != null ? container.Find(CaptionFramePath) : null;
        }

        private static bool Died(Transform node) => (object)node != null && node == null;

        // The corner's direct child that is the component's node or holds it; null for no component or one outside it.
        private static Transform ChildHolding(Transform corner, Component component)
        {
            if (component == null)
                return null;
            Transform node = component.transform;
            while (node != null && node.parent != corner)
                node = node.parent;
            return node;
        }
    }
}
