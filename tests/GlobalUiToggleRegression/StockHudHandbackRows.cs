using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (D2): <c>Vanilla</c> turns off everything Y4NGZUI owns, yet the <c>HUD COLOR</c>
    /// preset still tints the stock HUD. These rows drive the production
    /// <see cref="StockHudHandback"/> (linked) through Core's real theme publisher and ownership
    /// resolver. The stock HUD texts, the recolor and the covering surfaces are minimal stand-ins
    /// for <c>VanillaUiThemePolish</c> and a Y4NGZUI surface, carrying only the rules the outcome
    /// depends on: the recolor paints every HUD text it knows (asking
    /// <see cref="StockHudHandback.MayTint"/>, as <c>ApplyGraphic</c> does), snapshots a color the
    /// first time it tints it and keeps the object's own alpha; a surface restyles with an alpha
    /// of its own; and the HUDManager.Start postfixes run in their registered order (recolor pass,
    /// then the surfaces attach). The surface's alpha is what tells a tint laid over stock apart
    /// from one laid over the restyle.
    /// </summary>
    internal static class StockHudHandbackRows
    {
        private static readonly Color StockColor = new Color(0.82f, 0.82f, 0.82f, 0.6f);

        // CompassCoverage's strip tint alpha: anything but the stock alpha would do.
        private const float SurfaceAlpha = 0.72f;

        private enum TintListener { None, BeforeSurface, AfterSurface }

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                PresetChangeThenVanillaCarriesTheNewPreset(assert);
                VanillaPresetTintsNothingAndRestoresOnAHotSwitch(assert);
                ATintLandingBeforeTheRestoreIsOverwritten(assert);
                SurfacesCaptureTheUntintedStockColor(assert);
                HandingBackOneSurfaceLeavesAStillOwnedSurfaceAlone(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void PresetChangeThenVanillaCarriesTheNewPreset(Action<bool, string> assert)
        {
            StockText text = StartHud(HudColorPreset.Blue, TintListener.None, out _, out _);

            UiThemeState.Publish(HudColorPreset.Green);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);

            Color expected = TintedStock(HudColorPreset.Green);
            assert(Same(text.Color, expected),
                "T1: preset change, then switch to Vanilla: the stock HUD must carry the new preset over its "
                + $"stock color (expected {Describe(expected)}, got {Describe(text.Color)}).");
        }

        private static void ATintLandingBeforeTheRestoreIsOverwritten(Action<bool, string> assert)
        {
            // An ownership listener subscribed ahead of the surface lays the preset over the restyle
            // before the surface restores. The stock color must overwrite it and the preset must be
            // laid again over stock - and the result must match the opposite subscription order.
            StockText first = StartHud(HudColorPreset.Green, TintListener.BeforeSurface, out _, out _);
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);

            Color expected = TintedStock(HudColorPreset.Blue);
            assert(Same(first.Color, expected),
                "T2: a preset tint that lands before the surface restores must be overwritten by the stock color "
                + $"and laid again over it (expected {Describe(expected)}, got {Describe(first.Color)}).");

            StockText last = StartHud(HudColorPreset.Green, TintListener.AfterSurface, out _, out _);
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);

            assert(Same(last.Color, first.Color),
                "T2: the stock HUD's color after switching to Vanilla must not depend on whether another listener "
                + $"tints before or after the surface restores (before: {Describe(first.Color)}, after: {Describe(last.Color)}).");
        }

        private static void SurfacesCaptureTheUntintedStockColor(Action<bool, string> assert)
        {
            // Non-Default preset at attach: the recolor's HUDManager.Start pass tinted the text first.
            StockText text = StartHud(HudColorPreset.Green, TintListener.None, out _, out _);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.Publish(HudColorPreset.Default);
            assert(Same(text.Color, StockColor),
                "T3: a surface attaching after the recolor tinted the stock HUD must capture the untinted stock "
                + $"color, so Vanilla with the Default preset shows stock (got {Describe(text.Color)}).");

            // A surface rebuilt after a Vanilla period, the way the player HUD controller is, attaches
            // to a stock HUD that is carrying the preset tint: the controller rebuilds on the ownership
            // change itself, before the switch's own palette change (#1523: Hairline ignores the
            // preset) restores the stock colors.
            StockText rebuilt = StartHud(HudColorPreset.Green, TintListener.None, out Recolor recolor, out Surface original);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            original.Unsubscribe();
            bool attachedWhileTinted = false;
            Action rebuild = null;
            rebuild = () =>
            {
                HudSurfaceOwnership.OwnershipChanged -= rebuild;
                attachedWhileTinted = !Same(rebuilt.Color, StockColor);
                new Surface(rebuilt, HudSurface.Chat).Attach();
            };
            HudSurfaceOwnership.OwnershipChanged += rebuild;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(attachedWhileTinted,
                "T3: precondition: the rebuilt surface must attach while the stock HUD still carries the Vanilla preset tint.");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            UiThemeState.Publish(HudColorPreset.Default);
            assert(Same(rebuilt.Color, StockColor),
                "T3: a surface rebuilt after a Vanilla period must capture the untinted stock color, not the preset "
                + $"tint the stock HUD carried, so Vanilla with the Default preset shows stock (got {Describe(rebuilt.Color)}).");
        }

        private static void HandingBackOneSurfaceLeavesAStillOwnedSurfaceAlone(Action<bool, string> assert)
        {
            // Hairline with Blue configured, which Hairline does not apply (#1523): the chat and the
            // utility-slot key are both restyled by their Y4NGZUI owners. Turning Chat Coverage off
            // hands the chat back and must not repaint the utility key, which UtilitySlot still owns.
            Reset();
            HudSurfaceMode chatMode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat ? chatMode : HudSurfaceMode.Auto;
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            var chat = new StockText();
            var utilityKey = new StockText();
            var recolor = new Recolor(chat, utilityKey);
            StockHudHandback.PresetTint = recolor.TintHandedBack;
            recolor.Tint();
            new Surface(chat, HudSurface.Chat).Attach();
            new Surface(utilityKey, HudSurface.UtilitySlot).Attach();
            Color ownersColor = utilityKey.Color;

            chatMode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();

            assert(Same(utilityKey.Color, ownersColor),
                "T4: handing back one surface must leave a still-owned surface's color exactly as its owner set it "
                + $"(Chat Coverage Off turned the UtilitySlot-owned utility key from {Describe(ownersColor)} "
                + $"to {Describe(utilityKey.Color)}).");

            assert(Same(chat.Color, StockColor),
                "T4: under Hairline the color preset does not apply (#1523), so the surface handed back must show its "
                + $"stock color (expected {Describe(StockColor)}, got {Describe(chat.Color)}).");
        }

        // #1523 (V2): the Vanilla color preset (HudColorPreset.Default under HUD Theme Vanilla) is the stock
        // colors: nothing tints, a switch to it from a tinted preset puts every captured stock color back,
        // and a switch away tints again. Driven through Core's real publisher under the Vanilla theme.
        private static void VanillaPresetTintsNothingAndRestoresOnAHotSwitch(Action<bool, string> assert)
        {
            assert(!StockTintPolicy.Tints(HudColorPreset.Default)
                    && StockTintPolicy.Tints(HudColorPreset.Green) && StockTintPolicy.Tints(HudColorPreset.Blue)
                    && StockTintPolicy.Tints(HudColorPreset.Signal) && StockTintPolicy.Tints(HudColorPreset.Mint),
                "V2-TINT1: the Default preset (the Vanilla choice) is the only one that tints nothing.");

            Reset();
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            HudSurfaceOwnership.Resolve();
            var text = new StockText();
            var recolor = new Recolor(text);
            StockHudHandback.PresetTint = recolor.TintHandedBack;
            recolor.Tint();
            assert(Same(text.Color, TintedStock(HudColorPreset.Blue)),
                $"V2-TINT1: precondition: under Vanilla the Blue preset tints the stock HUD (got {Describe(text.Color)}).");

            UiThemeState.Publish(HudColorPreset.Default);
            assert(Same(text.Color, StockColor) && !text.Snapshotted,
                $"V2-TINT1: switching Blue to the Vanilla preset must put the captured stock color back (got {Describe(text.Color)}).");

            // Every later tint entry point (the HUD pass, the hand-back, the HUDManager.Start postfix) is a no-op.
            recolor.Tint();
            recolor.TintHandedBack(new object[] { text });
            assert(Same(text.Color, StockColor) && !text.Snapshotted,
                $"V2-TINT1: under the Vanilla preset nothing may tint the stock HUD again (got {Describe(text.Color)}).");

            UiThemeState.Publish(HudColorPreset.Green);
            assert(Same(text.Color, TintedStock(HudColorPreset.Green)),
                $"V2-TINT1: switching back from the Vanilla preset to Green tints the stock HUD at once (got {Describe(text.Color)}).");

            UiThemeState.Publish(HudColorPreset.Default);
            assert(Same(text.Color, StockColor),
                $"V2-TINT1: a second switch to the Vanilla preset restores stock again (got {Describe(text.Color)}).");
        }

        /// <summary>A Hairline HUD session: the recolor's start pass, then the surface attaches.</summary>
        private static StockText StartHud(
            HudColorPreset preset, TintListener listener, out Recolor recolor, out Surface surface)
        {
            Reset();
            UiThemeState.Publish(preset);
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            var text = new StockText();
            recolor = new Recolor(text);
            StockHudHandback.PresetTint = recolor.TintHandedBack;
            recolor.Tint();

            if (listener == TintListener.BeforeSurface)
                HudSurfaceOwnership.OwnershipChanged += recolor.Tint;
            surface = new Surface(text, HudSurface.Chat);
            if (listener == TintListener.AfterSurface)
                HudSurfaceOwnership.OwnershipChanged += recolor.Tint;

            surface.Attach();
            return text;
        }

        private static Color TintedStock(HudColorPreset preset)
        {
            return UiPalette.WithAlpha(UiPalette.For(UiThemeState.ThemeForPreset(preset)).Dim, StockColor.a);
        }

        private static bool Same(Color a, Color b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        private static string Describe(Color c)
        {
            return $"({c.r:0.###}, {c.g:0.###}, {c.b:0.###}, {c.a:0.###})";
        }

        private static void Reset()
        {
            StockHudHandback.PresetTint = null;
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        /// <summary>One vanilla HUD text the recolor tints and a surface restyles.</summary>
        private sealed class StockText
        {
            internal Color Color = StockColor;

            // The recolor's pre-tint snapshot of this text (OriginalGraphicColors).
            internal bool Snapshotted;
            internal Color Snapshot;
        }

        /// <summary>VanillaUiThemePolish's rules for the HUD texts it knows.</summary>
        private sealed class Recolor
        {
            private readonly StockText[] _texts;

            internal Recolor(params StockText[] texts)
            {
                _texts = texts;
                UiThemeState.ThemeChanged += OnPresetChanged;
            }

            // OnThemeChanged: the Default preset restores every snapshot, any other preset tints.
            private void OnPresetChanged(HudColorPreset preset)
            {
                if (StockTintPolicy.Tints(preset))
                {
                    Tint();
                    return;
                }

                foreach (StockText text in _texts)
                {
                    if (text.Snapshotted)
                        text.Color = text.Snapshot;
                    text.Snapshotted = false;
                }
            }

            // TintHandedBack: the same rules, run inside the hand-back that admits its objects.
            internal void TintHandedBack(object[] handedBack)
            {
                Tint();
            }

            // The HUD pass behind RecoloringEnabled(); ApplyGraphic per text: MayTint first, then
            // snapshot once, palette color, own alpha kept.
            internal void Tint()
            {
                if (!StockTintPolicy.Tints(UiThemeState.CurrentPreset))
                    return;

                foreach (StockText text in _texts)
                {
                    if (!StockHudHandback.MayTint(text))
                        continue;

                    if (!text.Snapshotted)
                    {
                        text.Snapshot = text.Color;
                        text.Snapshotted = true;
                    }

                    text.Color = UiPalette.WithAlpha(UiThemeState.Dim, text.Color.a);
                }
            }

            // StockColorOf.
            internal static Color StockColorOf(StockText text)
            {
                return StockHudHandback.Baseline(text.Snapshotted, text.Snapshot, text.Color);
            }

            // RestoreStockColor.
            internal static void RestoreStockColor(StockText text, Color stock)
            {
                text.Color = stock;
                if (text.Snapshotted)
                    text.Snapshot = stock;
            }
        }

        /// <summary>A Y4NGZUI surface's shape: baseline at attach, restyle while owned, hand back when not.</summary>
        private sealed class Surface
        {
            private readonly StockText _text;
            private readonly HudSurface _surface;
            private readonly object[] _handedBack;
            private Color _baseline;
            private bool _engaged;

            internal Surface(StockText text, HudSurface surface)
            {
                _text = text;
                _surface = surface;
                _handedBack = new object[] { text };
                HudSurfaceOwnership.OwnershipChanged += Evaluate;
                UiThemeState.ThemeChanged += OnPresetChanged;
            }

            internal void Attach()
            {
                _baseline = Recolor.StockColorOf(_text);
                Evaluate();
            }

            internal void Unsubscribe()
            {
                HudSurfaceOwnership.OwnershipChanged -= Evaluate;
                UiThemeState.ThemeChanged -= OnPresetChanged;
            }

            private void Evaluate()
            {
                if (!HudSurfaceOwnership.IsOwnedByY4ngzUi(_surface))
                {
                    if (!_engaged)
                        return;
                    _engaged = false;
                    StockHudHandback.HandBack(_handedBack, Restore);
                    return;
                }

                if (_engaged)
                    return;
                _engaged = true;
                Restyle();
            }

            private void OnPresetChanged(HudColorPreset preset)
            {
                if (_engaged)
                    Restyle();
            }

            private void Restyle()
            {
                _text.Color = UiPalette.WithAlpha(UiThemeState.White, SurfaceAlpha);
            }

            private void Restore()
            {
                Recolor.RestoreStockColor(_text, _baseline);
            }
        }
    }
}
