using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1882 (C2): StockRoleMeshEffect and HotbarThemeMeshEffect must stay off Instantiate copies. The effects
    /// are <c>BaseMeshEffect</c>s and cannot be constructed headless, so these rows drive the engine-free
    /// decisions both effects call (<see cref="StockInkCopyGuard"/>) with a small model of the effect's
    /// lifecycle around them (Awake, ModifyMesh, Ensure). The in-game result (a cloned scan node drawing its own
    /// stock colours) is human verification. The rows reference the new guard, so they do not compile on the
    /// base commit; there the effect's ModifyMesh had no copy test and a copy recoloured with the default target.
    /// </summary>
    internal static class StockInkCopyRows
    {
        private static readonly HudColorPreset[] TintingPresets =
        {
            HudColorPreset.Green,
            HudColorPreset.Blue,
            HudColorPreset.Signal,
            HudColorPreset.Mint,
        };

        internal static void Run(Action<bool, string> assert)
        {
            ACopyPassesVerticesThroughAndIsRemoved(assert);
            ACopiedScanEffectKeepsEnemyRed(assert);
            EnsureNeverAdoptsACopy(assert);
            OriginalsKeepRecoloringAndStripOnVanilla(assert);
        }

        // The effect's Awake and ModifyMesh as StockRoleMeshEffect and HotbarThemeMeshEffect run them.
        private sealed class Effect
        {
            internal bool Original;
            internal bool Enabled = true;
            internal bool Destroyed;

            // Attach: AddComponent runs Awake under the static flag, then marks the original.
            internal static Effect Attach()
            {
                var effect = new Effect();
                effect.Awake(attaching: true);
                effect.Original = true;
                return effect;
            }

            // Instantiate copies serialized data only: the private marker is false.
            internal Effect Instantiate() => new Effect();

            internal void Awake(bool attaching)
            {
                if (!StockInkCopyGuard.IsCopy(attaching, Original))
                    return;
                Enabled = false;
                Destroyed = true;
            }

            internal Color Vertex(Color stock, Func<Color> recolored) =>
                StockInkCopyGuard.Recolors(Original) ? recolored() : stock;
        }

        private static void ACopyPassesVerticesThroughAndIsRemoved(Action<bool, string> assert)
        {
            Effect original = Effect.Attach();
            assert(!original.Destroyed && original.Enabled && StockInkCopyGuard.Recolors(original.Original),
                "R4-COPY1: an effect this plugin attached must live and recolor.");

            Effect copy = original.Instantiate();
            Color stock = new Color(1f, 0.0404f, 0f, 1f);
            Color recolored = new Color(0f, 1f, 0f, 1f);

            // An inactive clone: Awake has not run yet, ModifyMesh must already pass the stock vertices through.
            assert(copy.Vertex(stock, () => recolored) == stock,
                "R4-COPY1: a copy whose Awake has not run (an inactive clone) must pass vertices through untouched.");

            copy.Awake(attaching: false);
            assert(copy.Destroyed && !copy.Enabled,
                "R4-COPY1: a copy (not attaching, not marked original) must be flagged for removal in Awake.");
            assert(copy.Vertex(stock, () => recolored) == stock,
                "R4-COPY1: a copy must keep passing vertices through while its destroy is pending.");
            assert(StockInkCopyGuard.IsCopy(false, false) && !StockInkCopyGuard.IsCopy(true, false)
                && !StockInkCopyGuard.IsCopy(false, true) && !StockInkCopyGuard.IsCopy(true, true),
                "R4-COPY1: only an effect neither inside the attach nor marked by it is a copy.");
        }

        // A cloned enemy scan node: the copy's private target is default (BatteryIcon, the first enum value).
        private static void ACopiedScanEffectKeepsEnemyRed(Action<bool, string> assert)
        {
            Color enemyRing = new Color(1f, 0.0404f, 0f, 1f);
            foreach (HudColorPreset preset in TintingPresets)
            {
                assert(StockRoleInk.TryPalette(preset, out UiPalette palette), $"R4-COPY2: {preset} must tint.");
                Color asDefaultTarget = StockRoleInk.BatteryIcon(enemyRing, palette, false);
                assert(!SameRgb(asDefaultTarget, enemyRing),
                    $"R4-COPY2: under {preset} the default target would repaint an enemy ring (fixture check).");

                Effect copy = new Effect().Instantiate();
                copy.Awake(attaching: false);
                Color shown = copy.Vertex(enemyRing, () => StockRoleInk.BatteryIcon(enemyRing, palette, false));
                assert(shown == enemyRing,
                    $"R4-COPY2: under {preset} an enemy-red scan vertex through a copied effect must stay stock red.");
            }
        }

        // Ensure's per-component decision over what is on the graphic.
        private static void EnsureNeverAdoptsACopy(Action<bool, string> assert)
        {
            assert(StockInkCopyGuard.StepFor(original: false, enabled: true) == StockInkCopyGuard.ExistingStep.DestroyDeferred
                && StockInkCopyGuard.StepFor(original: false, enabled: false) == StockInkCopyGuard.ExistingStep.DestroyDeferred,
                "R4-COPY3: Ensure must never adopt a component that is not the original, enabled or not; it destroys it.");
            assert(StockInkCopyGuard.StepFor(original: true, enabled: true) == StockInkCopyGuard.ExistingStep.Keep,
                "R4-COPY3: Ensure must keep reusing the original it attached.");
            assert(StockInkCopyGuard.StepFor(original: true, enabled: false) == StockInkCopyGuard.ExistingStep.DestroyNow,
                "R4-COPY3: an original released earlier this frame is still finished at once before a fresh attach.");

            // A cloned graphic: a copy sits first, then Ensure attaches ours; only ours is kept afterwards.
            Effect copy = new Effect();
            Effect ours = null;
            foreach (Effect found in new[] { copy })
            {
                switch (StockInkCopyGuard.StepFor(found.Original, found.Enabled))
                {
                    case StockInkCopyGuard.ExistingStep.Keep: ours = found; break;
                    default: found.Enabled = false; found.Destroyed = true; break;
                }
            }

            assert(ours == null && copy.Destroyed,
                "R4-COPY3: with only a copy on the graphic Ensure finds nothing to reuse and removes the copy.");
            ours = Effect.Attach();
            assert(ours.Original && !ours.Destroyed && ours != copy,
                "R4-COPY3: Ensure then attaches its own effect beside the copy.");
        }

        private static void OriginalsKeepRecoloringAndStripOnVanilla(Action<bool, string> assert)
        {
            Color enemyRing = new Color(1f, 0.0404f, 0f, 1f);
            Color otherRing = new Color(0.043f, 0f, 0.698f, 1f);
            foreach (HudColorPreset preset in TintingPresets)
            {
                assert(StockRoleInk.TryPalette(preset, out UiPalette palette), $"R4-COPY4: {preset} must tint.");
                Effect original = Effect.Attach();
                Color ring = original.Vertex(enemyRing, () => StockRoleInk.Scan(enemyRing, StockRoleInk.ScanPart.Ring, palette));
                Color other = original.Vertex(otherRing, () => StockRoleInk.Scan(otherRing, StockRoleInk.ScanPart.Ring, palette));
                assert(SameRgb(ring, palette.Danger) && SameRgb(other, palette.Secondary),
                    $"R4-COPY4: under {preset} an original scan ring must still take its role ink (Danger / Secondary).");

                bool recoloring = StockTintPolicy.Tints(preset);
                assert(StockRoleInk.AttachStep(recoloring, true, false) == StockRoleInk.InkStep.Attach,
                    $"R4-COPY4: under {preset} a stock element nobody else draws must still take its ink.");
            }

            bool vanilla = StockTintPolicy.Tints(HudColorPreset.Default);
            assert(!StockRoleInk.TryPalette(HudColorPreset.Default, out _)
                && StockRoleInk.AttachStep(vanilla, true, false) == StockRoleInk.InkStep.Leave,
                "R4-COPY4: under colour preset Vanilla no ink is laid and the vertex hook has no palette (inks stripped).");
        }

        private static bool SameRgb(Color a, Color b) =>
            Math.Abs(a.r - b.r) <= 0.001f && Math.Abs(a.g - b.g) <= 0.001f && Math.Abs(a.b - b.b) <= 0.001f;
    }
}
