using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S10): hides vanilla's cursor icon and the hold meter's other graphics (the preset-tinted
    /// <c>MeterOutline</c> ring) through <see cref="HudSuppressionRegistry"/> while a ControlTips prefab draws
    /// the cursor and the hold ring in their place; vanilla's hold fill stays <see cref="PromptStockPresentation"/>'s
    /// claim. The prompt overlay syncs it with its theme slot, so the claims last exactly while the slot's
    /// attachment is an <see cref="IHudControlTipsView"/>, and are handed back when it is not.
    ///
    /// <para>Vanilla writes the icon's enabled flag and sprite every frame but never a CanvasGroup, so each
    /// graphic is hidden through a group. A group the graphic already carries is suppressed as it is and never
    /// destroyed; one added here goes on release, at once on a live object (or on a theme switch), so the next
    /// theme can add its own group in the same frame (T6-R9, <see cref="HudOwnedRelease"/>).</para>
    /// </summary>
    internal sealed class PromptCursorSuppression
    {
        private const string CursorHolder = "y4ngzui-hairline-cursor";
        private const string HoldHolder = "y4ngzui-hairline-hold";

        // Claim-time scratch for the hold meter's graphics; cleared after each use.
        private static readonly List<Graphic> MeterGraphics = new List<Graphic>();
        // The groups added here sit on vanilla's objects, never on chrome of ours.
        private static readonly List<Transform> NoChrome = new List<Transform>();

        private readonly PromptVanillaClaim<Image> _cursor;
        private readonly PromptVanillaClaim<Image> _meter;
        private CanvasGroup _iconGroup;
        private bool _iconGroupAdded;
        // The groups hiding the meter's graphics; _addedMeterGroups is the subset added here, never a vanilla group.
        private readonly List<CanvasGroup> _meterGroups = new List<CanvasGroup>();
        private readonly List<CanvasGroup> _addedMeterGroups = new List<CanvasGroup>();
        private HudThemePackage _package;

        internal PromptCursorSuppression()
        {
            _cursor = new PromptVanillaClaim<Image>(ClaimIcon, ReassertIcon, ReleaseIcon);
            _meter = new PromptVanillaClaim<Image>(ClaimMeter, ReassertMeter, ReleaseMeter);
        }

        /// <summary>
        /// Holds <paramref name="player"/>'s cursor icon and <paramref name="hud"/>'s hold meter while
        /// <paramref name="active"/>, hands them back otherwise. Per frame: allocation-free while settled.
        /// </summary>
        internal void Sync(bool active, PlayerControllerB player, HUDManager hud)
        {
            Image icon = player != null ? player.cursorIcon : null;
            Image fill = hud != null ? hud.holdInteractionFillAmount : null;
            // Unity's null: a graphic destroyed with its HUD is a target no longer.
            _cursor.Sync(active, icon != null ? icon : null);
            _meter.Sync(active, fill != null ? fill : null);
        }

        /// <summary>Hands the cursor icon and the hold meter back; idempotent.</summary>
        internal void Release()
        {
            _meter.Release();
            _cursor.Release();
        }

        /// <summary>
        /// Hands back what a theme no longer drawing claimed: called before the theme slot syncs, so the
        /// next theme's attachment never finds a CanvasGroup of ours on the icon or the meter.
        /// </summary>
        internal void ReleaseOnThemeSwitch()
        {
            if (!ReferenceEquals(HudThemePackages.Active, _package))
                Release();
        }

        private void ClaimIcon(Image icon)
        {
            _package = HudThemePackages.Active;
            CanvasGroup group = icon.GetComponent<CanvasGroup>();
            _iconGroupAdded = group == null;
            if (_iconGroupAdded)
                group = icon.gameObject.AddComponent<CanvasGroup>();
            // A group only queued for Destroy makes AddComponent fail; the next sync claims again.
            if (group == null)
                return;
            _iconGroup = group;
            HudSuppressionRegistry.Suppress(group, CursorHolder);
        }

        private void ReassertIcon(Image icon)
        {
            if (_iconGroup == null)
            {
                ClaimIcon(icon);
                return;
            }
            if (!HudSuppressionRegistry.IsSuppressed(_iconGroup))
                HudSuppressionRegistry.Suppress(_iconGroup, CursorHolder);
        }

        private void ReleaseIcon(Image icon)
        {
            // Holder-wide, so a claim on a group destroyed with the HUD is dropped too.
            HudSuppressionRegistry.ReleaseAll(CursorHolder);
            if (_iconGroupAdded && _iconGroup != null)
                DestroyAdded(_iconGroup);
            _iconGroup = null;
            _iconGroupAdded = false;
        }

        // Every graphic of the meter but the fill's own path, which the stock claim hides: a group there would
        // zero the hold sample's alpha. The meter's own fade group is on that path, so its fade is kept.
        private void ClaimMeter(Image fill)
        {
            _package = HudThemePackages.Active;
            Transform meter = fill.transform.parent;
            if (meter == null)
                return;

            meter.GetComponentsInChildren(true, MeterGraphics);
            for (int i = 0; i < MeterGraphics.Count; i++)
            {
                GameObject target = MeterGraphics[i].gameObject;
                if (fill.transform.IsChildOf(target.transform) || HasMeterGroup(target))
                    continue;
                CanvasGroup group = target.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    group = target.AddComponent<CanvasGroup>();
                    if (group == null)
                        continue;
                    group.interactable = false;
                    group.blocksRaycasts = false;
                    _addedMeterGroups.Add(group);
                }
                _meterGroups.Add(group);
                HudSuppressionRegistry.Suppress(group, HoldHolder);
            }
            MeterGraphics.Clear();
        }

        private void ReassertMeter(Image fill)
        {
            for (int i = 0; i < _meterGroups.Count; i++)
            {
                CanvasGroup group = _meterGroups[i];
                if (group != null && !HudSuppressionRegistry.IsSuppressed(group))
                    HudSuppressionRegistry.Suppress(group, HoldHolder);
            }
        }

        private void ReleaseMeter(Image fill)
        {
            // Holder-wide, so claims on groups destroyed with the HUD are dropped too; the release writes each
            // group's captured alpha back before the group itself is removed.
            HudSuppressionRegistry.ReleaseAll(HoldHolder);
            for (int i = 0; i < _addedMeterGroups.Count; i++)
            {
                if (_addedMeterGroups[i] != null)
                    DestroyAdded(_addedMeterGroups[i]);
            }
            _addedMeterGroups.Clear();
            _meterGroups.Clear();
        }

        private bool HasMeterGroup(GameObject target)
        {
            for (int i = 0; i < _meterGroups.Count; i++)
            {
                if (_meterGroups[i] != null && _meterGroups[i].gameObject == target)
                    return true;
            }
            return false;
        }

        private void DestroyAdded(CanvasGroup group)
        {
            bool themeChanged = !ReferenceEquals(HudThemePackages.Active, _package);
            if (HudOwnedRelease.DestroysAtOnce(group.transform, NoChrome, group.gameObject.activeInHierarchy, themeChanged))
                UnityEngine.Object.DestroyImmediate(group);
            else
                UnityEngine.Object.Destroy(group);
        }
    }
}
