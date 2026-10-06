using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The selected UI palette, readable by any Y4NGZ assembly.
    ///
    /// <para><b>Why this exists (#613 task 2.1).</b> Ship Systems reads the palette in five
    /// files — the monitor row's card colours and theme-change repaint, and the two terminal
    /// palettes — and after the split it may not reference Contracted, which owns
    /// <see cref="UiTheme"/>. The plan's answer for the theme layer is "the UiTheme substrate
    /// moves to Core", and the value types did: <see cref="UiPalette"/>,
    /// <see cref="UiColorTheme"/> and <see cref="HudColorPreset"/> now live here.</para>
    ///
    /// <para><b>Why <see cref="UiTheme"/> itself did not follow them.</b> Y4NGZUpgrades resolves
    /// <c>"Y4NGZCompany.Experience.UITheme.UiTheme, Y4NGZCompany"</c> by assembly-qualified
    /// string (<c>OptionalUiTheme.cs</c>) and reads <c>CurrentPreset</c>, seven colour
    /// properties, the <c>ThemeChanged</c> event and the <c>ProtectedSlotResolver</c> field off
    /// it. Moving that type to another assembly returns null from that probe and silently drops
    /// every Upgrades UI back to its own orange defaults — a break, not a migration. So
    /// <see cref="UiTheme"/> keeps its assembly identity and its whole existing surface, and
    /// this type is the neutral read side that a feature assembly can consume instead.</para>
    ///
    /// <para><b>Direction.</b> One publisher, many readers. <see cref="UiTheme"/> pushes here on
    /// every change it makes; nothing here reaches back. That is what lets a profile with no
    /// Contracted installed still have a defined palette.</para>
    ///
    /// <para><b>Unpublished:</b> <see cref="CurrentPreset"/> is
    /// <see cref="HudColorPreset.Default"/> and the palette is the Orange one. Correct rather
    /// than merely safe: <c>Default</c> is exactly what <c>UiTheme.CurrentPreset</c> itself
    /// reports whenever vanilla-UI recolouring is switched off, which is the shipped default, and
    /// the Orange palette is the one <c>UiPalette.For</c> already maps <c>Default</c> onto. A
    /// Ship-Systems-only profile therefore renders the same colours a Contracted profile with the
    /// default config renders — not a placeholder.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class UiThemeState
    {
        private static HudColorPreset _preset = HudColorPreset.Default;

        /// <summary>
        /// Raised after <see cref="CurrentPreset"/> changes, and on an explicit refresh, with the
        /// new preset. Subscribers are invoked in subscription order and one that throws is
        /// reported and skipped, so a faulty repaint cannot stop the others.
        /// </summary>
        public static event Action<HudColorPreset> ThemeChanged;

        /// <summary>The palette the local player selected. <see cref="HudColorPreset.Default"/> when unpublished.</summary>
        public static HudColorPreset CurrentPreset => _preset;

        /// <summary>The colour family <see cref="CurrentPreset"/> resolves to.</summary>
        public static UiColorTheme CurrentTheme => ThemeForPreset(_preset);

        /// <summary>The resolved palette. Cheap: <see cref="UiPalette.For"/> is pure arithmetic.</summary>
        public static UiPalette Palette => UiPalette.For(CurrentTheme);

        /// <summary>True when the selected family is orange — the default.</summary>
        public static bool OrangeMode => CurrentTheme == UiColorTheme.Orange;

        /// <summary>True when the selected family is green.</summary>
        public static bool GreenMode => CurrentTheme == UiColorTheme.Green;

        /// <summary>True when the selected family is blue.</summary>
        public static bool BlueMode => CurrentTheme == UiColorTheme.Blue;

        /// <summary>Primary accent colour.</summary>
        public static Color Accent => Palette.Accent;

        /// <summary>Dimmed accent, for secondary chrome.</summary>
        public static Color Dim => Palette.Dim;

        /// <summary>Faintest accent, for hairlines and separators.</summary>
        public static Color Faint => Palette.Faint;

        /// <summary>Panel fill.</summary>
        public static Color Panel => Palette.Panel;

        /// <summary>Neutral high-contrast text.</summary>
        public static Color White => Palette.White;

        /// <summary>De-emphasised text.</summary>
        public static Color Muted => Palette.Muted;

        /// <summary>Caution semantic.</summary>
        public static Color Warning => Palette.Warning;

        /// <summary>Failure semantic.</summary>
        public static Color Danger => Palette.Danger;

        /// <summary><see cref="Accent"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string AccentHex => Palette.AccentHex;

        /// <summary><see cref="Dim"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string DimHex => Palette.DimHex;

        /// <summary><see cref="White"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string WhiteHex => Palette.WhiteHex;

        /// <summary>
        /// Publishes <paramref name="preset"/> as the selected palette and notifies readers.
        ///
        /// <para>Called by <see cref="UiTheme"/> only. It raises unconditionally rather than
        /// only on a change, because <c>UiTheme.Refresh()</c> exists precisely to re-apply the
        /// unchanged palette to UI that was created after the last change — suppressing the
        /// duplicate would break that.</para>
        ///
        /// <para>An out-of-range value is normalised to <see cref="HudColorPreset.Default"/>,
        /// matching what <c>UiTheme.NormalizePreset</c> does with one.</para>
        /// </summary>
        public static void Publish(HudColorPreset preset)
        {
            _preset = preset < HudColorPreset.Default || preset > HudColorPreset.Blue
                ? HudColorPreset.Default
                : preset;

            Action<HudColorPreset> handlers = ThemeChanged;
            if (handlers == null)
                return;

            HudColorPreset published = _preset;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<HudColorPreset>)callback)(published);
                }
                catch (Exception ex)
                {
                    // Same treatment UiTheme gives its own listeners, for the same reason: one
                    // module's broken repaint must not cancel every other module's.
                    Debug.LogWarning($"[Y4NGZCore] UI theme reader failed: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Forgets the published preset and every subscriber. For off-engine regression
        /// harnesses; the shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            _preset = HudColorPreset.Default;
            ThemeChanged = null;
        }

        private static UiColorTheme ThemeForPreset(HudColorPreset preset)
        {
            switch (preset)
            {
                case HudColorPreset.Blue:
                    return UiColorTheme.Blue;
                case HudColorPreset.Green:
                    return UiColorTheme.Green;
                default:
                    return UiColorTheme.Orange;
            }
        }
    }
}
