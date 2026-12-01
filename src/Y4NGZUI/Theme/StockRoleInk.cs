using System;
using System.Collections.Generic;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R4): every color the role presets lay on the stock HUD under the Vanilla HUD theme, as pure
    /// functions of the stock color vanilla produced and the active <see cref="UiPalette"/>. The named
    /// one-shot tints (<see cref="NamedInk"/>) and the vertex hooks that run after vanilla's Animators
    /// (<c>StockRoleMeshEffect</c>, <c>StockRoleTextInk</c>, <c>HotbarThemeMeshEffect</c>) all take their
    /// colors from here, and every hook mapping keeps the stock alpha.
    ///
    /// <para><b>The Default preset tints nothing.</b> <see cref="TryPalette"/> is the hooks' one gate: it
    /// asks <see cref="StockTintPolicy"/>, so colour preset Vanilla (and every HUD theme but Vanilla) gets no
    /// palette and the stock vertex colors pass through unchanged.</para>
    ///
    /// <para>Also the recolor's engine-free bookkeeping: the vertex inks' attach decision
    /// (<see cref="AttachStep"/>), the text ink's hook order (<see cref="HookAfterFlashRetire{TText,TInk}"/>) and
    /// the stock color snapshots (<see cref="StockSnapshots{TTarget}"/>).</para>
    ///
    /// <para>Engine-free on purpose (<c>Color</c> and the palette only), so
    /// <c>tests/GlobalUiToggleRegression</c> links it and its rows run the real mappings.</para>
    /// </summary>
    internal static class StockRoleInk
    {
        /// <summary>A palette role a stock element is drawn in.</summary>
        internal enum Role
        {
            Accent,
            Secondary,
            Ink,
            Warning,
            Danger,
        }

        /// <summary>The stock elements that take one role ink as a named one-shot tint.</summary>
        internal enum Element
        {
            /// <summary><c>PlayerControllerB.sprintMeterUI</c> (<c>TopLeftCorner/SprintMeter</c>).</summary>
            SprintMeter,

            /// <summary><c>TopLeftCorner/Self</c>, the white body outline.</summary>
            Self,

            /// <summary><c>TopLeftCorner/SelfRed</c>, the damage fill (its fade is the CanvasGroup's).</summary>
            SelfRed,

            /// <summary><c>SpecialHUDGraphics/CriticalInjury/TipLeft1</c>, the CRITICAL INJURY caption.</summary>
            CriticalInjuryText,

            /// <summary><c>HUDManager.statusEffectText</c>.</summary>
            StatusEffectText,

            /// <summary><c>HUDManager.batteryMeter</c>.</summary>
            BatteryMeter,

            /// <summary><c>HUDManager.clockNumber</c>.</summary>
            ClockNumber,

            /// <summary><c>HUDManager.clockIcon</c>.</summary>
            ClockIcon,

            /// <summary>Each <c>HUDManager.controlTipLines</c> line.</summary>
            ControlTipLine,

            /// <summary><c>HUDManager.PTTIcon</c>.</summary>
            PushToTalkIcon,
        }

        /// <summary>A scan node's class, read from the stock color its <c>ScanObject</c> Animator wrote.</summary>
        internal enum ScanClass
        {
            /// <summary>No class color (black, white, gray or a hue no clip uses): the stock color stays.</summary>
            None,

            /// <summary>Green, <c>ObjectScannerUIGreen</c> (node type 2).</summary>
            Scrap,

            /// <summary>Red, <c>ObjectScannerUIRed</c> (node type 1).</summary>
            Enemy,

            /// <summary>Blue, <c>ObjectScannerUIAppear</c> (node type 0).</summary>
            Other,
        }

        /// <summary>The part of a scan node a graphic is.</summary>
        internal enum ScanPart
        {
            /// <summary><c>Circle/Outer</c> and <c>Circle/Inner</c>.</summary>
            Ring,

            /// <summary><c>Text/HeaderTextBox</c> and <c>Text/SubTextBox</c>.</summary>
            Box,

            /// <summary><c>Text/HeaderText</c> and <c>Text/SubText</c>.</summary>
            Text,
        }

        /// <summary><c>WeightTextGrow.anim</c>: the weight text's font red at 0 lb, its first key.</summary>
        internal const float WeightLightRed = 0.897f;

        /// <summary><c>WeightTextGrow.anim</c>: the weight text's font red at 130 lb, its last key.</summary>
        internal const float WeightHeavyRed = 0.340f;

        /// <summary><c>PanelLines.anim</c>: an unselected slot frame's HSV value.</summary>
        internal const float HotbarUnselectedValue = 0.7075f;

        /// <summary><c>PanelEnlarge.anim</c>: a selected slot frame's HSV value.</summary>
        internal const float HotbarSelectedValue = 1f;

        /// <summary><c>PlayerControllerB.LateUpdate</c> blinks the battery icon while 0 &lt; charge / 1.3 &lt; this.</summary>
        internal const float BatteryLowFill = 0.2f;

        // A scrap or other scan box is its ring ink at half brightness; an enemy box keeps most of the red, as
        // vanilla's #C00600 box does under its #FF0A00 ring, so the black enemy text stays readable on it.
        private const float ScanBoxDarken = 0.5f;
        private const float EnemyScanBoxDarken = 0.12f;
        private const float ScanTextLift = 0.75f;

        // Below these a scan color carries no class (black text, white or gray art).
        private const float ScanMinSaturation = 0.25f;
        private const float ScanMinValue = 0.1f;

        /// <summary>
        /// The palette a tinting preset draws its roles from. False, with nothing to draw, for the Default
        /// preset (colour preset Vanilla, and every HUD theme but Vanilla): a hook then leaves the stock
        /// vertex colors exactly as vanilla produced them.
        /// </summary>
        internal static bool TryPalette(HudColorPreset effectivePreset, out UiPalette palette)
        {
            if (!StockTintPolicy.Tints(effectivePreset))
            {
                palette = default;
                return false;
            }

            palette = UiPalette.For(UiThemeState.ThemeForPreset(effectivePreset));
            return true;
        }

        /// <summary>What a recolor pass does with a vertex ink on one stock graphic.</summary>
        internal enum InkStep
        {
            /// <summary>Nothing changes: the graphic keeps whatever ink it has, or none.</summary>
            Leave,

            /// <summary>The ink comes off, so the graphic draws its stock vertices again.</summary>
            Release,

            /// <summary>The ink goes on (idempotent).</summary>
            Attach,
        }

        /// <summary>
        /// The decision behind each stock role ink a recolor pass lays (<c>StockRoleMeshEffect</c>,
        /// <c>StockRoleTextInk</c>). With the recolor off (the Default preset) a pass lays nothing; the switch to
        /// that preset has already taken every ink off. Inside a stock hand-back only the graphics it hands
        /// back change (<paramref name="mayTint"/>, <see cref="StockHudHandback.MayTint"/>). A graphic another
        /// mod or a theme renderer draws (<paramref name="excluded"/>, the recolor's preset exclusions) gives
        /// its ink back; every other graphic takes it, whatever it carried before, so one whose ink the
        /// Default preset took off takes it again on the next tinting pass.
        /// </summary>
        internal static InkStep AttachStep(bool recoloring, bool mayTint, bool excluded)
        {
            if (!recoloring || !mayTint)
                return InkStep.Leave;
            return excluded ? InkStep.Release : InkStep.Attach;
        }

        /// <summary>
        /// #1882 C2 (B8): enters a text's vertex ink in <paramref name="hooked"/> (<c>StockRoleTextInk</c>'s registry, which
        /// its <c>IsHooked</c> reads) only after <paramref name="retireFlash"/> has run: a pickup pulse taking its flash off
        /// the text's <c>Graphic.color</c> (<c>HudFeedback.RetireFlashBeforeInk</c>). That is the last color write the
        /// pulse may make, and the pulse admits it only while the text is not in the registry; from the moment the entry
        /// exists nothing writes the text's color, so no flash is left under the ink. Engine-free so the rows run this
        /// order for real.
        /// </summary>
        internal static void HookAfterFlashRetire<TText, TInk>(
            Dictionary<int, TInk> hooked, int id, TInk ink, TText text, Action<TText> retireFlash)
        {
            retireFlash(text);
            hooked[id] = ink;
        }

        /// <summary>The role a named stock element is drawn in.</summary>
        internal static Role RoleOf(Element element)
        {
            switch (element)
            {
                case Element.SprintMeter:
                case Element.ClockNumber:
                    return Role.Accent;
                case Element.BatteryMeter:
                case Element.ClockIcon:
                case Element.PushToTalkIcon:
                    return Role.Secondary;
                case Element.Self:
                case Element.ControlTipLine:
                    return Role.Ink;
                case Element.StatusEffectText:
                    return Role.Warning;
                case Element.SelfRed:
                case Element.CriticalInjuryText:
                    return Role.Danger;
                default:
                    throw new ArgumentOutOfRangeException(nameof(element), element, null);
            }
        }

        /// <summary>The palette slot of <paramref name="role"/>.</summary>
        internal static Color Ink(Role role, in UiPalette palette)
        {
            switch (role)
            {
                case Role.Accent:
                    return palette.Accent;
                case Role.Secondary:
                    return palette.Secondary;
                case Role.Ink:
                    return palette.Ink;
                case Role.Warning:
                    return palette.Warning;
                case Role.Danger:
                    return palette.Danger;
                default:
                    throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
        }

        /// <summary>
        /// The one-shot tint of a named stock element. Its alpha is the slot's; the recolor writes the RGB and
        /// keeps the element's live alpha.
        /// </summary>
        internal static Color NamedInk(Element element, in UiPalette palette) => Ink(RoleOf(element), palette);

        /// <summary>
        /// The ink of <c>HUDManager.signalTranslatorText</c>, whose color is a plain write: the Immersive frame's ink while
        /// Immersive is the active theme, whatever the color preset; otherwise the palette's Accent while a preset
        /// <paramref name="recoloring"/>. False, with nothing to draw, when neither holds: the stock color stays.
        /// </summary>
        internal static bool TrySignalTranslatorInk(bool recoloring, HudTheme activeTheme, in UiPalette palette, out Color ink)
        {
            if (activeTheme == HudTheme.Immersive)
            {
                ink = Themes.Immersive.ImmersiveStyle.Frame;
                return true;
            }

            ink = palette.Accent;
            return recoloring;
        }

        /// <summary>
        /// The weight text's ramp from the color the <c>WeightUI</c> Animator wrote: how far the stock red has
        /// travelled from its 0 lb key to its 130 lb key runs Accent to Warning over the first half and Warning
        /// to Danger over the second. The stock alpha is kept.
        /// </summary>
        internal static Color Weight(Color stock, in UiPalette palette)
        {
            float t = Clamp01((WeightLightRed - stock.r) / (WeightLightRed - WeightHeavyRed));
            Color ink = t <= 0.5f
                ? Mix(palette.Accent, palette.Warning, t / 0.5f)
                : Mix(palette.Warning, palette.Danger, (t - 0.5f) / 0.5f);
            return WithAlpha(ink, stock.a);
        }

        /// <summary>
        /// A hotbar slot frame from the color its Animator wrote: an unselected frame (<c>PanelLines</c>'
        /// value) is the Dim RGB, a selected one (<c>PanelEnlarge</c>'s) the Secondary, and the selection's
        /// enlarge and settle blend between them; the protected slot is Danger. The stock alpha is kept.
        /// </summary>
        internal static Color HotbarFrame(Color stock, in UiPalette palette, bool protectedSlot)
        {
            if (protectedSlot)
                return WithAlpha(palette.Danger, stock.a);

            float t = Clamp01((ValueOf(stock) - HotbarUnselectedValue) / (HotbarSelectedValue - HotbarUnselectedValue));
            return WithAlpha(Mix(palette.Dim, palette.Secondary, t), stock.a);
        }

        /// <summary>Vanilla's own blink condition on the battery meter's fill.</summary>
        internal static bool BatteryLow(float fillAmount) => fillAmount > 0f && fillAmount < BatteryLowFill;

        /// <summary>
        /// The battery icon from the color the <c>Batteries</c> Animator wrote: Secondary, or Warning while the
        /// battery is low, times the stock HSV value, so <c>BatteryLowIndicator</c>'s pulse (yellow to dark
        /// olive and back) still pulses. The stock alpha is kept.
        /// </summary>
        internal static Color BatteryIcon(Color stock, in UiPalette palette, bool low)
        {
            return WithAlpha(Scale(low ? palette.Warning : palette.Secondary, ValueOf(stock)), stock.a);
        }

        /// <summary>
        /// A scan color's class by its hue: green is scrap, blue the other nodes, red (through magenta, where the
        /// enemy clip's blue-to-red fade passes) the enemies. Black, white, gray and yellow have none.
        /// </summary>
        internal static ScanClass ScanClassOf(Color stock)
        {
            Color.RGBToHSV(stock, out float hue, out float saturation, out float value);
            if (saturation < ScanMinSaturation || value < ScanMinValue)
                return ScanClass.None;

            float degrees = hue * 360f;
            if (degrees >= 70f && degrees < 170f)
                return ScanClass.Scrap;
            if (degrees >= 170f && degrees < 265f)
                return ScanClass.Other;
            if (degrees >= 265f || degrees < 40f)
                return ScanClass.Enemy;
            return ScanClass.None;
        }

        /// <summary>
        /// A scan node part from the color its <c>ScanObject</c> Animator wrote, by the stock color's class:
        /// scrap draws Accent, other nodes Secondary, enemies Danger; a ring is the ink, a box the ink darkened,
        /// a text the ink lifted toward white. An enemy's text keeps its stock black. A text keeps the stock
        /// brightness, so a clip's fade to black still fades. The stock alpha is kept; a color with no class
        /// is returned unchanged.
        /// </summary>
        internal static Color Scan(Color stock, ScanPart part, in UiPalette palette)
        {
            switch (ScanClassOf(stock))
            {
                case ScanClass.Scrap:
                    return ScanInk(stock, part, palette.Accent, ScanBoxDarken);
                case ScanClass.Other:
                    return ScanInk(stock, part, palette.Secondary, ScanBoxDarken);
                case ScanClass.Enemy:
                    return part == ScanPart.Text ? stock : ScanInk(stock, part, palette.Danger, EnemyScanBoxDarken);
                default:
                    return stock;
            }
        }

        /// <summary>
        /// The palette-family test of the HUD walks (the stock blue, orange, green and purple inks), whose
        /// members a tinting preset repaints in its Accent. Red is not a family: a red stock graphic is a
        /// Danger meaning and is never repainted.
        /// </summary>
        internal static bool IsThemeFamily(Color color)
        {
            return IsBlueFamily(color)
                || IsOrangeFamily(color)
                || IsGreenFamily(color)
                || IsPurpleFamily(color);
        }

        /// <summary>
        /// The color the HUD walks judge a stock graphic by (<see cref="IsThemeFamily"/>,
        /// <see cref="IsPanelInk"/>). While the graphic still shows the tint the recolor last wrote (same RGB),
        /// that is its stock snapshot's RGB, so a switch between two tinting presets judges vanilla's color
        /// rather than the previous preset's ink (Signal's off-white Accent and neutral Panel pass neither
        /// test). A graphic never tinted, or recolored by another writer since, is judged by its live color.
        /// The live alpha is kept either way.
        /// </summary>
        internal static Color WalkColor(bool captured, Color stock, Color written, Color current)
        {
            if (!captured || current.r != written.r || current.g != written.g || current.b != written.b)
                return current;
            return new Color(stock.r, stock.g, stock.b, current.a);
        }

        /// <summary>The panel walk's color test for an unnamed large image: a dark, faintly tinted ink.</summary>
        internal static bool IsPanelInk(Color color)
        {
            float max = Math.Max(color.r, Math.Max(color.g, color.b));
            float min = Math.Min(color.r, Math.Min(color.g, color.b));
            return max < 0.55f && max - min > 0.02f;
        }

        /// <summary>
        /// The recolor's stock color snapshots, one per tinted target (a stock HUD graphic) by instance id.
        /// A snapshot holds the color the target showed when the recolor first tinted it, which the Default
        /// preset's restore writes back, and the color it showed after the recolor's last tint, which
        /// <see cref="WalkColor(int, TTarget, Color)"/> tells from another writer's. A switch between two
        /// tinting presets keeps every capture, and a target first tinted under a later preset captures its
        /// own live color then, so the restore never puts back a preset's tint.
        ///
        /// <para>Engine-free (any reference type as the target, plain colors), so the R4-ROLE10 rows drive
        /// capture, tint and restore across preset switches. A target is told by reference: an id another
        /// target now carries holds no snapshot of it.</para>
        /// </summary>
        internal sealed class StockSnapshots<TTarget> where TTarget : class
        {
            /// <summary>One target's snapshot.</summary>
            internal sealed class Snapshot
            {
                internal readonly TTarget Target;

                /// <summary>The stock color the restore writes back; a surface's stock hand-back corrects it.</summary>
                internal Color Stock;

                /// <summary>The exact color the target showed after the recolor's last tint.</summary>
                internal Color Written;

                // #1523 (H3): set by Hold while the snapshot is held for a themed round-end page, with the color
                // the target had when first held (RoundEndColorOwnership.ShouldRestoreHeld).
                internal bool Held;
                internal Color SeenAtHold;

                internal Snapshot(TTarget target, Color stock)
                {
                    Target = target;
                    Stock = stock;
                    Written = stock;
                }

                /// <summary>
                /// #1523 (H3): holds the snapshot for a round-end page a theme draws. The color the target shows
                /// at the first hold is kept across later holds: the recolor never paints a protected page, so
                /// any change since is the theme's or a consumer's.
                /// </summary>
                internal void Hold(Color live)
                {
                    if (Held)
                        return;
                    Held = true;
                    SeenAtHold = live;
                }
            }

            private readonly Dictionary<int, Snapshot> _byId = new Dictionary<int, Snapshot>();

            /// <summary>Every snapshot, for the Default preset's restore.</summary>
            internal Dictionary<int, Snapshot>.ValueCollection All => _byId.Values;

            /// <summary>The snapshot of <paramref name="target"/>; none while the recolor holds none for it.</summary>
            internal bool TryGet(int id, TTarget target, out Snapshot snapshot)
            {
                if (_byId.TryGetValue(id, out snapshot) && ReferenceEquals(snapshot.Target, target))
                    return true;

                snapshot = null;
                return false;
            }

            /// <summary>The snapshot under <paramref name="id"/>, whichever target it holds (the held round-end ids).</summary>
            internal bool TryGet(int id, out Snapshot snapshot) => _byId.TryGetValue(id, out snapshot);

            /// <summary>
            /// The color a tint in <paramref name="ink"/> lays on <paramref name="target"/>, which shows
            /// <paramref name="live"/>: the ink's RGB at the live alpha, which stays the target's owner's. The
            /// first tint of a target captures <paramref name="live"/> as its stock color before anything is
            /// written; every later one keeps that capture. The caller writes the color and then records the
            /// exact color the target shows in <paramref name="snapshot"/>'s <see cref="Snapshot.Written"/>.
            /// </summary>
            internal Color Tint(int id, TTarget target, Color live, Color ink, out Snapshot snapshot)
            {
                if (!TryGet(id, target, out snapshot))
                {
                    snapshot = new Snapshot(target, live);
                    _byId[id] = snapshot;
                }

                ink.a = live.a;
                return ink;
            }

            /// <summary>
            /// The color the palette walks judge <paramref name="target"/> by (<see cref="StockRoleInk.WalkColor(bool, Color, Color, Color)"/>):
            /// its stock snapshot's RGB while it still shows the recolor's last tint, else <paramref name="live"/>.
            /// </summary>
            internal Color WalkColor(int id, TTarget target, Color live)
            {
                bool captured = TryGet(id, target, out Snapshot snapshot);
                return StockRoleInk.WalkColor(
                    captured, captured ? snapshot.Stock : default, captured ? snapshot.Written : default, live);
            }

            /// <summary>Puts <paramref name="snapshot"/> back under <paramref name="id"/> (a held round-end snapshot).</summary>
            internal void Put(int id, Snapshot snapshot) => _byId[id] = snapshot;

            /// <summary>Drops the snapshot under <paramref name="id"/>.</summary>
            internal void Remove(int id) => _byId.Remove(id);

            /// <summary>Drops every snapshot: the next tint of each target captures afresh.</summary>
            internal void Clear() => _byId.Clear();
        }

        private static bool IsBlueFamily(Color color)
        {
            return color.a > 0.04f
                && color.b > 0.32f
                && color.b > color.r * 1.25f
                && color.b >= color.g * 0.85f;
        }

        private static bool IsOrangeFamily(Color color)
        {
            return color.a > 0.04f
                && color.r > 0.45f
                && color.g > 0.12f
                && color.g < 0.72f
                && color.b < 0.28f;
        }

        private static bool IsGreenFamily(Color color)
        {
            return color.a > 0.04f
                && color.g > 0.35f
                && color.g > color.r * 1.2f
                && color.g > color.b * 1.05f;
        }

        private static bool IsPurpleFamily(Color color)
        {
            return color.a > 0.04f
                && color.b > 0.24f
                && color.r > 0.08f
                && color.b > color.g * 1.35f;
        }

        private static Color ScanInk(Color stock, ScanPart part, Color ink, float boxDarken)
        {
            switch (part)
            {
                case ScanPart.Ring:
                    return WithAlpha(ink, stock.a);
                case ScanPart.Box:
                    return WithAlpha(Scale(ink, 1f - boxDarken), stock.a);
                default:
                    return WithAlpha(Scale(Mix(ink, Color.white, ScanTextLift), ValueOf(stock)), stock.a);
            }
        }

        private static float ValueOf(Color color) => Math.Max(color.r, Math.Max(color.g, color.b));

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static Color Mix(Color from, Color to, float t)
        {
            t = Clamp01(t);
            return new Color(
                from.r + (to.r - from.r) * t,
                from.g + (to.g - from.g) * t,
                from.b + (to.b - from.b) * t,
                1f);
        }

        private static Color Scale(Color color, float factor) =>
            new Color(color.r * factor, color.g * factor, color.b * factor, 1f);

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
    }
}
