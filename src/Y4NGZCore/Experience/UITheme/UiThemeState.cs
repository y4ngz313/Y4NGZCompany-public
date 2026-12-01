using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The effective UI palette, readable by any Y4NGZ assembly.
    ///
    /// <para><b>Why this exists (#613 task 2.1).</b> Ship Systems read the palette in five
    /// files at the time — the monitor row's card colours and theme-change repaint, and the two
    /// terminal palettes — and after the split it may not reference Contracted, which owns
    /// <see cref="UiTheme"/>. The plan's answer for the theme layer is "the UiTheme substrate
    /// moves to Core", and the value types did: <see cref="UiPalette"/>,
    /// <see cref="UiColorTheme"/> and <see cref="HudColorPreset"/> now live here. Since #1523
    /// the Ship Systems terminal no longer reads it; its palette follows the terminal screen's
    /// own text colour.</para>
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
    /// <para><b>Unpublished:</b> <see cref="IsPublished"/> is false,
    /// <see cref="CurrentPreset"/> is <see cref="HudColorPreset.Default"/> and the palette
    /// is the Vanilla table, matching <see cref="ThemeForPreset"/>'s Default mapping. Readers can use
    /// <see cref="IsPublished"/> to retain their own surface colours until a theme owner
    /// publishes a preset. Core's refresh fallback does not count as a publication.</para>
    ///
    /// <para><b>Requested, active and followed HUD theme.</b> <see cref="RequestedHudTheme"/> is what the theme owner
    /// published: the player's saved choice. The active theme is what draws: the requested theme while
    /// <see cref="HudThemePackages"/> holds an available package for it, otherwise Vanilla; it picks
    /// <see cref="HudThemePackages.Active"/> and drives <see cref="HudSurfaceOwnership"/>. <see cref="CurrentHudTheme"/> is
    /// the theme every consumer follows: the active theme, except Vanilla under Immersive, which draws only its own
    /// surfaces and leaves every other one to Vanilla. Publishes and registry changes share one re-resolve, and the
    /// fallback never rewrites the requested theme, so a package that registers or becomes available later takes over
    /// without a new publish.</para>
    ///
    /// <para><b>Requested and effective colour preset.</b> <see cref="RequestedPreset"/> is what the theme owner
    /// published: the player's choice, kept under every HUD theme. <see cref="CurrentPreset"/> is what draws: the
    /// requested preset while the active theme is Vanilla, and <see cref="HudColorPreset.Default"/> under any other
    /// active theme: Hairline draws its own palette, and Immersive leaves every stock surface it does not draw in the
    /// game's colours. The requested value is never rewritten and comes back as soon as the active theme is Vanilla
    /// again. Every palette member, <see cref="Skin"/> and <see cref="ThemeChanged"/> follow the effective preset.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class UiThemeState
    {
        private static HudColorPreset _preset = HudColorPreset.Default;
        private static HudTheme _requestedHudTheme = HudTheme.Vanilla;
        // The active theme: requested while its package is available, else Vanilla. It picks the package and the owners.
        private static HudTheme _activeHudTheme = HudTheme.Vanilla;

        /// <summary>
        /// Raised after <see cref="CurrentPreset"/> changes, and on an explicit refresh, with the
        /// new effective preset. An active-theme change that moves the effective preset, Vanilla to or from Immersive
        /// included, raises it once, after <see cref="SkinChanged"/> and before <see cref="HudThemePackages.Changed"/>.
        /// Subscribers are invoked in subscription order and one that throws is
        /// reported and skipped, so a faulty repaint cannot stop the others.
        /// </summary>
        public static event Action<HudColorPreset> ThemeChanged;

        /// <summary>
        /// Raised with <see cref="CurrentHudTheme"/> after it or the effective colour preset changes the active skin,
        /// by a publish or a package registry change. A switch between Vanilla and Immersive leaves
        /// <see cref="CurrentHudTheme"/> Vanilla and raises it only when it moves the effective preset. Surface ownership and
        /// <see cref="HudThemePackages.RendererFor"/> already reflect the new theme, and
        /// <see cref="HudThemePackages.Changed"/> follows. Each subscriber is isolated so a failed
        /// repaint cannot stop the other readers.
        /// </summary>
        public static event Action<HudTheme> SkinChanged;

        /// <summary>
        /// The last HUD theme passed to <see cref="PublishHudTheme"/>, undefined values normalized to
        /// Vanilla; Vanilla when no publisher is installed. Immersive stays Immersive here. It may not be drawing:
        /// see <see cref="HudThemePackages.Active"/> and <see cref="CurrentHudTheme"/>.
        /// </summary>
        public static HudTheme RequestedHudTheme => _requestedHudTheme;

        /// <summary>
        /// The HUD theme every consumer follows: the active theme (<see cref="RequestedHudTheme"/> while its package
        /// is registered and available, otherwise Vanilla), except Vanilla under Immersive. Never Immersive, so a
        /// consumer that draws its own look for any non-Vanilla value draws Vanilla's under it. The one source of
        /// theme identity; whether Immersive draws a surface is <see cref="HudThemePackages.RendererFor"/> being
        /// non-null for it.
        /// </summary>
        public static HudTheme CurrentHudTheme => HudThemes.Followed(_activeHudTheme);

        /// <summary>The cached transitional v2 skin for <see cref="CurrentHudTheme"/> and the effective colour preset.</summary>
        public static UiSkin Skin => UiSkin.For(CurrentHudTheme, CurrentPreset);

        /// <summary>
        /// The colour preset the theme owner last published: the player's choice, kept under every HUD
        /// theme. It applies only while the active theme is Vanilla: see <see cref="CurrentPreset"/>.
        /// <see cref="HudColorPreset.Default"/> when unpublished.
        /// </summary>
        public static HudColorPreset RequestedPreset => _preset;

        /// <summary>
        /// The effective colour preset: <see cref="RequestedPreset"/> while the active theme is Vanilla
        /// (<see cref="HudThemePackages.Active"/> is null), otherwise <see cref="HudColorPreset.Default"/>: Hairline's
        /// own palette, and the game's colours under Immersive. <see cref="HudColorPreset.Default"/> when unpublished.
        /// </summary>
        public static HudColorPreset CurrentPreset => PresetApplies ? _preset : HudColorPreset.Default;

        /// <summary>True while the active theme is Vanilla, the one theme the colour preset recolours.</summary>
        internal static bool PresetApplies => _activeHudTheme == HudTheme.Vanilla;

        /// <summary>
        /// True once a theme owner such as Y4NGZUI has called <see cref="Publish"/>.
        /// False while readers see Core's unpublished defaults; Core's refresh fallback does not set it.
        /// </summary>
        public static bool IsPublished { get; private set; }

        /// <summary>The colour family the effective <see cref="CurrentPreset"/> resolves to.</summary>
        public static UiColorTheme CurrentTheme => ThemeForPreset(CurrentPreset);

        /// <summary>The resolved palette. Cheap: <see cref="UiPalette.For"/> returns a stored table.</summary>
        public static UiPalette Palette => UiPalette.For(CurrentTheme);

        /// <summary>True when the effective family is green.</summary>
        public static bool GreenMode => CurrentTheme == UiColorTheme.Green;

        /// <summary>True when the effective family is blue.</summary>
        public static bool BlueMode => CurrentTheme == UiColorTheme.Blue;

        /// <summary>Primary accent colour.</summary>
        public static Color Accent => Palette.Accent;

        /// <summary>Dimmed accent, for secondary chrome.</summary>
        public static Color Dim => Palette.Dim;

        /// <summary>Faintest accent, for hairlines and separators.</summary>
        public static Color Faint => Palette.Faint;

        /// <summary>Panel fill.</summary>
        public static Color Panel => Palette.Panel;

        /// <summary>Panel fill behind dense content, a little more see-through than <see cref="Panel"/>.</summary>
        public static Color Backplate => Palette.Backplate;

        /// <summary>Frame and outline ink.</summary>
        public static Color Border => Palette.Border;

        /// <summary>Neutral high-contrast text.</summary>
        public static Color White => Palette.White;

        /// <summary>De-emphasised text.</summary>
        public static Color Muted => Palette.Muted;

        /// <summary>Caution semantic.</summary>
        public static Color Warning => Palette.Warning;

        /// <summary>Failure semantic.</summary>
        public static Color Danger => Palette.Danger;

        /// <summary>Second role ink, beside the primary <see cref="Accent"/> (#1882).</summary>
        public static Color Secondary => Palette.Secondary;

        /// <summary>Text tone (#1882).</summary>
        public static Color Ink => Palette.Ink;

        /// <summary><see cref="Accent"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string AccentHex => Palette.AccentHex;

        /// <summary><see cref="Dim"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string DimHex => Palette.DimHex;

        /// <summary><see cref="White"/> as a TextMeshPro <c>&lt;color=#RRGGBB&gt;</c> literal.</summary>
        public static string WhiteHex => Palette.WhiteHex;

        /// <summary>
        /// Publishes the local player's requested HUD theme and re-resolves the active one.
        /// Undefined values, including the retired 1 and 3, normalize to Vanilla. A publish that resolves to
        /// the same active theme and package raises nothing.
        /// </summary>
        public static void PublishHudTheme(HudTheme theme)
        {
            _requestedHudTheme = HudThemes.Normalize(theme);
            ResolveHudTheme(false);
        }

        /// <summary>
        /// The one re-resolve shared by <see cref="PublishHudTheme"/> and every registry change, in this
        /// order: (1) active = requested when available, else Vanilla; (2) re-cache the registry's
        /// renderers when the active package changed; (3) on an active-theme or package change, store the active
        /// theme and re-resolve surface ownership; (4) when <see cref="CurrentHudTheme"/> or the effective colour
        /// preset moved, raise <see cref="SkinChanged"/>, then, when the effective preset moved,
        /// <see cref="ThemeChanged"/> once; (5) raise <see cref="HudThemePackages.Changed"/> once when <paramref name="availableChanged"/>, the
        /// active theme or the package changed.
        /// </summary>
        internal static void ResolveHudTheme(bool availableChanged)
        {
            HudTheme active = HudThemePackages.ActiveFor(_requestedHudTheme);
            bool packageChanged = HudThemePackages.ResolveActive(active);
            bool activeChanged = active != _activeHudTheme;
            HudTheme previous = CurrentHudTheme;
            HudColorPreset previousPreset = CurrentPreset;
            _activeHudTheme = active;
            // Under Immersive the owners follow the package's renderers, so a switch to or from Vanilla, which
            // leaves CurrentHudTheme unchanged, re-resolves them too.
            if (activeChanged || packageChanged)
                HudSurfaceOwnership.OnThemeChanged(active);

            // The preset applies only while the active theme is Vanilla, so entering or leaving Vanilla, Immersive
            // included, moves the effective preset without a publish. The skin is raised first so a reader repainting
            // on ThemeChanged already sees the new theme, skin and palette.
            HudTheme followed = CurrentHudTheme;
            HudColorPreset preset = CurrentPreset;
            if (followed != previous || preset != previousPreset)
                RaiseSkinChanged(followed);
            if (preset != previousPreset)
                RaiseThemeChanged(preset);
            if (availableChanged || activeChanged || packageChanged)
                HudThemePackages.RaiseChanged();
        }

        /// <summary>
        /// Publishes <paramref name="preset"/> as the requested colour preset and notifies readers with
        /// the effective one (<see cref="CurrentPreset"/>), which is Default while the active theme is not Vanilla.
        ///
        /// <para>Called by <see cref="UiTheme"/> only. It raises unconditionally rather than
        /// only on a change, because <c>UiTheme.Refresh()</c> exists precisely to re-apply the
        /// unchanged palette to UI that was created after the last change — suppressing the
        /// duplicate would break that.</para>
        ///
        /// <para>An undefined value, including the retired 1 (Orange, #1523 S1), is normalised to
        /// <see cref="HudColorPreset.Default"/>, matching what <c>UiTheme.NormalizePreset</c> does with one.</para>
        /// </summary>
        public static void Publish(HudColorPreset preset)
        {
            IsPublished = true;
            HudColorPreset previous = CurrentPreset;
            _preset = HudColorPresets.Normalize(preset);

            HudColorPreset published = CurrentPreset;
            RaiseThemeChanged(published);
            if (published != previous && Skin.FollowsColorPreset)
                RaiseSkinChanged(CurrentHudTheme);
        }

        internal static void Republish() => RaiseThemeChanged(CurrentPreset);

        private static void RaiseThemeChanged(HudColorPreset published)
        {
            Action<HudColorPreset> handlers = ThemeChanged;
            if (handlers != null)
            {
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
        }

        private static void RaiseSkinChanged(HudTheme theme)
        {
            Action<HudTheme> handlers = SkinChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<HudTheme>)callback)(theme);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Y4NGZCore] UI skin reader failed: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Forgets the published preset, the requested HUD theme and every subscriber, then re-resolves
        /// the active theme. Registered packages stay. For off-engine regression harnesses; the
        /// shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            IsPublished = false;
            _preset = HudColorPreset.Default;
            _requestedHudTheme = HudTheme.Vanilla;
            ThemeChanged = null;
            SkinChanged = null;
            ResolveHudTheme(false);
        }

        /// <summary>
        /// The colour family a preset draws. #1523 (D3): <see cref="HudColorPreset.Default"/> (Colour
        /// preset Vanilla) and any other value, including the retired 1 (Orange), draw the
        /// <see cref="UiColorTheme.Vanilla"/> table. #1882: Signal and Mint draw their own tables.
        /// </summary>
        internal static UiColorTheme ThemeForPreset(HudColorPreset preset)
        {
            switch (preset)
            {
                case HudColorPreset.Blue:
                    return UiColorTheme.Blue;
                case HudColorPreset.Green:
                    return UiColorTheme.Green;
                case HudColorPreset.Signal:
                    return UiColorTheme.Signal;
                case HudColorPreset.Mint:
                    return UiColorTheme.Mint;
                default:
                    return UiColorTheme.Vanilla;
            }
        }
    }
}
