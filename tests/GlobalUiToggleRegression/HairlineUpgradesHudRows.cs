using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 H5: the Hairline Command Net minimap, BetterArmory ammo row and XP token strip. Drives the
    /// linked, engine-free <see cref="HairlineUpgradesHudLook"/>: which consumer object each part is, the
    /// chrome's names, the dial geometry and each throwable part's ink and type size; and the linked
    /// <see cref="UpgradesThemeCoverage"/> and <see cref="GameplayHudHost"/> ancestry guards the color-preset
    /// recolor consults; H5-HUD9 checks that no owned chrome name is a label; H5-HUD10 runs the throwable inks
    /// through the production <see cref="HudStockRestoreLedger"/> across a palette repaint and the hand-back to
    /// Vanilla. The compact ammo display's own rules are <see cref="HairlineAmmoRows"/>. The Unity attachments
    /// themselves and the recolor pass need the engine and are not run here.
    /// </summary>
    internal static class HairlineUpgradesHudRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            RootsAndPartsFollowConsumerNames(assert);
            ChromeNamesStayClearOfConsumerNames(assert);
            DialTicksMarkTheQuarterTurns(assert);
            PartsTakeTheirHairlineInk(assert);
            ThrowableInkSurvivesRepaintsAndHandsBack(assert);
            RecolorLeavesThemedUpgradesSurfaces(assert);
            RecolorLeavesAuthoredGameplayHostColors(assert);
            MinimapDrawsNoCaption(assert);
        }

        // ---------------------------------------------------------------- H5-HUD1

        private static void RootsAndPartsFollowConsumerNames(Action<bool, string> assert)
        {
            ExpectRoot(assert, "Y4NGZ_CommandNetMinimap", HairlineUpgradesHudRoot.Minimap);
            ExpectRoot(assert, "Y4NGZUpgrades_AmmoCounterHost", HairlineUpgradesHudRoot.AmmoRow);
            ExpectRoot(assert, "Y4NGZ_TokensGrantedExtension", HairlineUpgradesHudRoot.TokenStrip);
            ExpectRoot(assert, "Y4NGZPerkStatus", HairlineUpgradesHudRoot.PerkStatus);
            ExpectRoot(assert, "AmmoCounter", HairlineUpgradesHudRoot.None);
            ExpectRoot(assert, "y4ngz_commandnetminimap", HairlineUpgradesHudRoot.None);
            ExpectRoot(assert, "Y4NGZ_TokensGrantedExtension(Clone)", HairlineUpgradesHudRoot.None);
            ExpectRoot(assert, null, HairlineUpgradesHudRoot.None);

            ExpectMinimap(assert, "VanillaRadarTexture", HairlineMinimapPart.Radar);
            ExpectMinimap(assert, "TacticalMarkers", HairlineMinimapPart.TacticalMarkers);
            ExpectMinimap(assert, "NavigationMarkers", HairlineMinimapPart.NavigationMarkers);
            ExpectMinimap(assert, "BootLine", HairlineMinimapPart.BootLine);
            foreach (string name in new[] { "Top", "Bottom", "Left", "Right", "GridV1", "GridV2", "GridH1", "GridH2", "CrtVignette" })
                ExpectMinimap(assert, name, HairlineMinimapPart.StockChrome);
            for (int i = 0; i < 8; i++)
                ExpectMinimap(assert, "CornerTick" + i, HairlineMinimapPart.StockChrome);
            for (int i = 1; i <= 10; i++)
                ExpectMinimap(assert, "Scanline" + i, HairlineMinimapPart.StockChrome);
            foreach (string name in new[] { "CornerTick", "Scanline", "Scanline1a", "CornerTickA", "GridV3", "Marker", "", null })
                ExpectMinimap(assert, name, HairlineMinimapPart.Unknown);

            ExpectAmmo(assert, "Plate", HairlineAmmoPart.Plate);
            ExpectAmmo(assert, "TitleStrip", HairlineAmmoPart.TitleStrip);
            ExpectAmmo(assert, "Rule", HairlineAmmoPart.Rule);
            ExpectAmmo(assert, "Header", HairlineAmmoPart.Header);
            ExpectAmmo(assert, "Rounds", HairlineAmmoPart.Rounds);
            ExpectAmmo(assert, "RevBar", HairlineAmmoPart.RevBar);
            ExpectAmmo(assert, "Fill", HairlineAmmoPart.Unknown);
            ExpectAmmo(assert, "Label", HairlineAmmoPart.Unknown);

            ExpectThrowable(assert, "Plate", HairlineThrowablePart.Plate);
            ExpectThrowable(assert, "Icon", HairlineThrowablePart.Icon);
            ExpectThrowable(assert, "Label", HairlineThrowablePart.Label);
            ExpectThrowable(assert, "ThrowKey", HairlineThrowablePart.ThrowKey);
            ExpectThrowable(assert, "Count", HairlineThrowablePart.Count);
            ExpectThrowable(assert, "SwapHint", HairlineThrowablePart.SwapHint);
            ExpectThrowable(assert, "Rule", HairlineThrowablePart.Rule);
            ExpectThrowable(assert, "SwapIcon", HairlineThrowablePart.SwapIcon);
            ExpectThrowable(assert, "SwapGlyph", HairlineThrowablePart.SwapGlyph);
            ExpectThrowable(assert, "Rounds", HairlineThrowablePart.Unknown);

            foreach (string name in new[] { "FrameTop", "FrameBottom", "FrameLeft", "FrameRight" })
                ExpectToken(assert, name, HairlineTokenStripPart.Frame);
            ExpectToken(assert, "Y4NGZ_TokensGrantedCounter", HairlineTokenStripPart.Counter);
            ExpectToken(assert, "FrameCenter", HairlineTokenStripPart.Unknown);
            ExpectToken(assert, null, HairlineTokenStripPart.Unknown);
        }

        // ---------------------------------------------------------------- H5-HUD2

        private static void ChromeNamesStayClearOfConsumerNames(Action<bool, string> assert)
        {
            string prefix = HairlineUpgradesHudLook.ChromePrefix;
            var consumerNames = new List<string>
            {
                HairlineUpgradesHudLook.MinimapRoot, HairlineUpgradesHudLook.AmmoRowRoot, HairlineUpgradesHudLook.TokenStripRoot,
                HairlineUpgradesHudLook.MinimapRadar, HairlineUpgradesHudLook.MinimapTacticalMarkers,
                HairlineUpgradesHudLook.MinimapNavigationMarkers, HairlineUpgradesHudLook.MinimapBootLine,
                HairlineUpgradesHudLook.AmmoCounter, HairlineUpgradesHudLook.ThrowableWidget, HairlineUpgradesHudLook.AmmoPlate,
                HairlineUpgradesHudLook.AmmoTitleStrip, HairlineUpgradesHudLook.AmmoRule, HairlineUpgradesHudLook.AmmoHeader,
                HairlineUpgradesHudLook.AmmoRounds, HairlineUpgradesHudLook.AmmoRevBar, HairlineUpgradesHudLook.AmmoRevFill,
                HairlineUpgradesHudLook.ThrowableIcon, HairlineUpgradesHudLook.ThrowableLabel,
                HairlineUpgradesHudLook.ThrowableThrowKey, HairlineUpgradesHudLook.ThrowableCount,
                HairlineUpgradesHudLook.ThrowableSwapHint, HairlineUpgradesHudLook.ThrowableSwapIcon,
                HairlineUpgradesHudLook.ThrowableSwapGlyph, HairlineUpgradesHudLook.TokenStripCounter,
                HairlineUpgradesHudLook.PerkStatusRoot, HairlineUpgradesHudLook.PerkStatusLoneWolf,
                HairlineUpgradesHudLook.PerkStatusBuddySystem,
            };
            consumerNames.AddRange(HairlineUpgradesHudLook.MinimapStockChromeNames);
            consumerNames.AddRange(HairlineUpgradesHudLook.MinimapStockChromePrefixes);
            consumerNames.AddRange(HairlineUpgradesHudLook.TokenStripFrameNames);
            foreach (string name in consumerNames)
            {
                assert(!name.StartsWith(prefix, StringComparison.Ordinal),
                    $"H5-HUD2: consumer name '{name}' starts with the chrome prefix \"{prefix}\"; the attachments would treat it as their own.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in HairlineUpgradesHudLook.ChromeNames)
            {
                assert(name.StartsWith(prefix, StringComparison.Ordinal),
                    $"H5-HUD2: chrome '{name}' must start with \"{prefix}\".");
                assert(seen.Add(name), $"H5-HUD2: chrome name '{name}' is used twice.");
                // The minimap chrome sits beside the stock children, so a stock role would disable or re-parent it.
                bool clear = HairlineUpgradesHudLook.ClassifyRoot(name) == HairlineUpgradesHudRoot.None
                    && HairlineUpgradesHudLook.ClassifyMinimapChild(name) == HairlineMinimapPart.Unknown
                    && HairlineUpgradesHudLook.ClassifyAmmoChild(name) == HairlineAmmoPart.Unknown
                    && HairlineUpgradesHudLook.ClassifyThrowableChild(name) == HairlineThrowablePart.Unknown
                    && HairlineUpgradesHudLook.ClassifyTokenStripChild(name) == HairlineTokenStripPart.Unknown;
                assert(clear, $"H5-HUD2: chrome '{name}' classifies as a consumer part.");
            }
        }

        // ---------------------------------------------------------------- H5-HUD3

        private static void DialTicksMarkTheQuarterTurns(Action<bool, string> assert)
        {
            int count = HairlineUpgradesHudLook.DialTickCount;
            assert(count * HairlineUpgradesHudLook.DialTickStepDegrees == 360f,
                $"H5-HUD3: {count} ticks at {HairlineUpgradesHudLook.DialTickStepDegrees} degrees must close the dial.");

            var cardinals = new List<float>();
            for (int i = 0; i < count; i++)
            {
                float length = HairlineUpgradesHudLook.DialTickLengthPx(i);
                if (HairlineUpgradesHudLook.IsCardinalTick(i))
                {
                    cardinals.Add(HairlineUpgradesHudLook.DialTickAngleDegrees(i));
                    assert(length == HairlineUpgradesHudLook.CardinalTickLengthPx,
                        $"H5-HUD3: cardinal tick {i} must be {HairlineUpgradesHudLook.CardinalTickLengthPx} px (got {length}).");
                }
                else
                {
                    assert(length == HairlineUpgradesHudLook.MinorTickLengthPx,
                        $"H5-HUD3: minor tick {i} must be {HairlineUpgradesHudLook.MinorTickLengthPx} px (got {length}).");
                }
            }

            assert(cardinals.Count == 4 && cardinals[0] == 0f && cardinals[1] == 90f && cardinals[2] == 180f && cardinals[3] == 270f,
                $"H5-HUD3: the long ticks must sit at 0, 90, 180 and 270 degrees (got {string.Join(", ", cardinals)}).");
            assert(HairlineUpgradesHudLook.CardinalTickLengthPx > HairlineUpgradesHudLook.MinorTickLengthPx,
                "H5-HUD3: cardinal ticks must be longer than the minor ones.");

            // Command Net: a 130 px root, the radar 5 px in on every side (MINIMAP_INSET).
            float inset = HairlineUpgradesHudLook.MapInset(130f, 130f, 120f, 120f);
            assert(inset == 5f, $"H5-HUD3: the map must sit at the radar's 5 px inset (got {inset}).");
            float radius = HairlineUpgradesHudLook.MapRadius(130f, 130f, inset);
            assert(radius == 60f, $"H5-HUD3: the map circle must be inscribed in the radar (expected 60, got {radius}).");
            assert(HairlineUpgradesHudLook.MapInset(130f, 130f, 140f, 140f) == 0f,
                "H5-HUD3: a radar larger than the root must not give a negative inset.");

            float previous = 0f;
            foreach (float ring in HairlineUpgradesHudLook.RangeRingFractions)
            {
                assert(ring > previous && ring < 1f,
                    $"H5-HUD3: range rings must grow inside the map circle (got {ring} after {previous}).");
                previous = ring;
            }
        }

        // ---------------------------------------------------------------- H5-HUD6

        private static void PartsTakeTheirHairlineInk(Action<bool, string> assert)
        {
            ExpectThrowableInk(assert, HairlineThrowablePart.Icon, HairlineUpgradesInk.Ink);
            ExpectThrowableInk(assert, HairlineThrowablePart.SwapIcon, HairlineUpgradesInk.InkDim);
            ExpectThrowableInk(assert, HairlineThrowablePart.SwapGlyph, HairlineUpgradesInk.InkDim);
            ExpectThrowableInk(assert, HairlineThrowablePart.Label, HairlineUpgradesInk.Ink);
            ExpectThrowableInk(assert, HairlineThrowablePart.Count, HairlineUpgradesInk.Ink);
            ExpectThrowableInk(assert, HairlineThrowablePart.ThrowKey, HairlineUpgradesInk.InkDim);
            ExpectThrowableInk(assert, HairlineThrowablePart.SwapHint, HairlineUpgradesInk.InkDim);
            ExpectThrowableInk(assert, HairlineThrowablePart.Rule, HairlineUpgradesInk.Accent);
            foreach (HairlineThrowablePart part in new[] { HairlineThrowablePart.Plate, HairlineThrowablePart.Unknown })
            {
                assert(!HairlineUpgradesHudLook.TryThrowableInk(part, out _),
                    $"H5-HUD6: throwable {part} must not be inked (the plate is hidden, an unknown child is not ours).");
            }

            ExpectTypeSize(assert, HairlineThrowablePart.ThrowKey, 14f);
            ExpectTypeSize(assert, HairlineThrowablePart.Count, 16f);
            ExpectTypeSize(assert, HairlineThrowablePart.SwapHint, 12f);
            foreach (HairlineThrowablePart part in new[] { HairlineThrowablePart.Label, HairlineThrowablePart.SwapGlyph, HairlineThrowablePart.Icon })
            {
                assert(!HairlineUpgradesHudLook.TryThrowableTypeSize(part, out _),
                    $"H5-HUD6: throwable {part} must keep BetterArmory's type size.");
            }
        }

        // ---------------------------------------------------------------- H5-HUD10

        // BetterArmory's throwable colours today (its ApplyTheme puts the badge colour on the texts and the glyph
        // colour on the sprites and the rule) and after a palette change.
        private static readonly Color StockBadge = new Color(0.94f, 0.55f, 0.2f, 1f);
        private static readonly Color StockGlyph = new Color(1f, 0.62f, 0.28f, 1f);
        private static readonly Color RepaintBadge = new Color(0.3f, 0.8f, 1f, 1f);
        private static readonly Color RepaintGlyph = new Color(0.42f, 0.9f, 1f, 1f);

        private static void ThrowableInkSurvivesRepaintsAndHandsBack(Action<bool, string> assert)
        {
            // Hairline on: every colour-tracked part maps to an ink and takes it.
            var ledger = new HudStockRestoreLedger();
            ThrowableStandIn[] parts = ThrowableParts();
            TrackInks(assert, ledger, parts);
            ExpectInked(assert, parts, "with Hairline on");

            // A palette change repaints every part, then refreshes the slot: Hairline's inks come back.
            Paint(parts, RepaintBadge, RepaintGlyph);
            ledger.ReapplyAll();
            ExpectInked(assert, parts, "after a palette repaint and the slot refresh");

            // Back under Vanilla: stock follows the consumer, so the hand-back is the repaint, not the colours seen at attach.
            int failures = ledger.RestoreAll();
            ExpectPainted(assert, parts, RepaintBadge, RepaintGlyph, failures, "back under Vanilla after a repaint");

            // Without a repaint, Vanilla gets today's colours back exactly.
            ledger = new HudStockRestoreLedger();
            parts = ThrowableParts();
            TrackInks(assert, ledger, parts);
            ledger.ReapplyAll();
            failures = ledger.RestoreAll();
            ExpectPainted(assert, parts, StockBadge, StockGlyph, failures, "back under Vanilla");
        }

        // The colour-tracked throwable parts in BetterArmory's child order, in today's colours. The plate is hidden and
        // SwapHint takes a vertex-colour override, so neither has a colour entry.
        private static ThrowableStandIn[] ThrowableParts()
        {
            var parts = new[]
            {
                new ThrowableStandIn(HairlineThrowablePart.Icon), new ThrowableStandIn(HairlineThrowablePart.Label),
                new ThrowableStandIn(HairlineThrowablePart.ThrowKey), new ThrowableStandIn(HairlineThrowablePart.Count),
                new ThrowableStandIn(HairlineThrowablePart.SwapIcon), new ThrowableStandIn(HairlineThrowablePart.SwapGlyph),
                new ThrowableStandIn(HairlineThrowablePart.Rule),
            };
            Paint(parts, StockBadge, StockGlyph);
            return parts;
        }

        private static void Paint(ThrowableStandIn[] parts, Color badge, Color glyph)
        {
            foreach (ThrowableStandIn part in parts)
                part.Color = BetterArmoryColor(part.Part, badge, glyph);
        }

        private static Color BetterArmoryColor(HairlineThrowablePart part, Color badge, Color glyph) =>
            part == HairlineThrowablePart.Label || part == HairlineThrowablePart.ThrowKey || part == HairlineThrowablePart.Count ? badge : glyph;

        // HairlineUpgradesHudChrome.TrackColor's fixed-colour entry, on a stand-in for the Graphic, with the ink the
        // production mapping gives (as HairlineAmmoRowAttachment.StyleThrowableParts asks it).
        private static void TrackInks(Action<bool, string> assert, HudStockRestoreLedger ledger, ThrowableStandIn[] parts)
        {
            foreach (ThrowableStandIn part in parts)
            {
                bool mapped = HairlineUpgradesHudLook.TryThrowableInk(part.Part, out HairlineUpgradesInk ink);
                assert(mapped, $"H5-HUD10: throwable {part.Part} must map to an ink.");
                Color color = InkColor(ink);
                ledger.Apply(part, "color", () => part.Color, value => part.Color = value, _ => color, () => true);
            }
        }

        // HairlineUpgradesHudChrome.InkColor for the throwable's inks (that file needs UnityEngine.UI, which the stubs
        // do not carry).
        private static Color InkColor(HairlineUpgradesInk ink) =>
            ink == HairlineUpgradesInk.InkDim ? HairlineStyle.InkDim
            : ink == HairlineUpgradesInk.Accent ? HairlineStyle.Accent
            : HairlineStyle.Ink;

        // Today's throwable inks, written out so a change to the production mapping fails here.
        private static Color ExpectedInk(HairlineThrowablePart part)
        {
            switch (part)
            {
                case HairlineThrowablePart.Icon: return HairlineStyle.Ink;
                case HairlineThrowablePart.Label: return HairlineStyle.Ink;
                case HairlineThrowablePart.Count: return HairlineStyle.Ink;
                case HairlineThrowablePart.ThrowKey: return HairlineStyle.InkDim;
                case HairlineThrowablePart.SwapIcon: return HairlineStyle.InkDim;
                case HairlineThrowablePart.SwapGlyph: return HairlineStyle.InkDim;
                case HairlineThrowablePart.Rule: return HairlineStyle.Accent;
                // Clear, which no ink is, so an unlisted part fails its check.
                default: return default;
            }
        }

        private static void ExpectInked(Action<bool, string> assert, ThrowableStandIn[] parts, string when)
        {
            foreach (ThrowableStandIn part in parts)
            {
                Color ink = ExpectedInk(part.Part);
                assert(Same(part.Color, ink), $"H5-HUD10: throwable {part.Part} {when} must be {Describe(ink)} (got {Describe(part.Color)}).");
            }
        }

        private static void ExpectPainted(Action<bool, string> assert, ThrowableStandIn[] parts, Color badge, Color glyph, int failures, string when)
        {
            assert(failures == 0, $"H5-HUD10: the hand-back {when} must not fail (failures {failures}).");
            foreach (ThrowableStandIn part in parts)
            {
                Color expected = BetterArmoryColor(part.Part, badge, glyph);
                assert(Same(part.Color, expected),
                    $"H5-HUD10: throwable {part.Part} {when} must be BetterArmory's {Describe(expected)} (got {Describe(part.Color)}).");
            }
        }

        // ---------------------------------------------------------------- H5-HUD7

        // Hairline's Accent (#FC7200), the low-ammo count's ink, which the recolor classes as the orange
        // family; Hairline's Ink (#FCFCFC) on a BetterArmory text, which its canvas walk paints as it does every
        // text; and a stock orange. All three reach VanillaUiThemePolish.ApplyGraphic from its canvas walks.
        private static readonly Color HairlineAccent = new Color(0xFC / 255f, 0x72 / 255f, 0f);
        private static readonly Color HairlineInk = new Color(0xFC / 255f, 0xFC / 255f, 0xFC / 255f);
        private static readonly Color StockOrange = new Color(1f, 0.5f, 0.12f);

        private static void RecolorLeavesThemedUpgradesSurfaces(Action<bool, string> assert)
        {
            Color preset = UiPalette.For(UiColorTheme.Blue).Accent;

            // One HUD canvas the recolor sweeps: the five consumer roots and a stock graphic of its own.
            var canvas = new Transform();
            var menu = new Transform(canvas);
            var minimap = new Transform(canvas);
            var ammoHost = new Transform(canvas);
            var tokenStrip = new Transform(canvas);
            var perkStatus = new Transform(canvas);
            var stock = new StubGraphic(new Transform(canvas), StockOrange);
            Transform[] roots = { menu, minimap, ammoHost, tokenStrip, perkStatus };
            string[] names = { "player menu", "Command Net minimap", "ammo host", "token strip", "perk status" };

            // Each surface, while its attachment lives, owns its root and everything under it, and nothing else.
            for (int i = 0; i < roots.Length; i++)
            {
                var deep = new Transform(new Transform(roots[i]));
                assert(!UpgradesThemeCoverage.ThemeOwnsTransform(deep),
                    $"H5-HUD7: with no theme drawing the {names[i]}, the recolor must tint it as any stock UI.");

                UpgradesThemeCoverage.Register(roots[i]);
                assert(UpgradesThemeCoverage.ThemeOwnsTransform(roots[i]) && UpgradesThemeCoverage.ThemeOwnsTransform(deep),
                    $"H5-HUD7: while Hairline draws the {names[i]}, its root and every graphic under it must be the theme's.");
                bool others = UpgradesThemeCoverage.ThemeOwnsTransform(canvas)
                    || UpgradesThemeCoverage.ThemeOwnsTransform(stock.Transform);
                for (int j = 0; j < roots.Length; j++)
                    others |= j != i && UpgradesThemeCoverage.ThemeOwnsTransform(roots[j]);
                assert(!others && !UpgradesThemeCoverage.ThemeOwnsTransform(null),
                    $"H5-HUD7: a Hairline {names[i]} must claim only its own subtree (not its canvas, a stock graphic beside it, another surface or null).");

                UpgradesThemeCoverage.Unregister(roots[i]);
                assert(!UpgradesThemeCoverage.ThemeOwnsTransform(deep),
                    $"H5-HUD7: once its attachment is disposed, the {names[i]} must go back to the recolor.");
            }

            // The defect: Blue preset, Hairline on the ammo row. The low-ammo count keeps the theme's Accent and
            // BetterArmory's text the theme's Ink; the stock graphic beside them takes the preset.
            var counter = new Transform(ammoHost);
            var lowCount = new StubGraphic(new Transform(new Transform(counter)), HairlineAccent);
            var rounds = new StubGraphic(new Transform(counter), HairlineInk);
            UpgradesThemeCoverage.Register(ammoHost);
            Recolor(preset, lowCount, rounds, stock);
            assert(Same(lowCount.Color, HairlineAccent),
                $"H5-HUD7: the Hairline low-ammo count must keep Accent #FC7200 through the Blue preset recolor (got {Describe(lowCount.Color)}).");
            assert(Same(rounds.Color, HairlineInk),
                $"H5-HUD7: no graphic under a Hairline ammo host may take the preset (rounds text got {Describe(rounds.Color)}).");
            assert(Same(stock.Color, preset),
                $"H5-HUD7: a stock orange graphic outside every themed Upgrades root must still take the preset accent (expected {Describe(preset)}, got {Describe(stock.Color)}).");

            UpgradesThemeCoverage.Unregister(ammoHost);
            Recolor(preset, rounds);
            assert(Same(rounds.Color, preset),
                $"H5-HUD7: once Hairline releases the ammo host, its stock graphics must take the preset again (expected {Describe(preset)}, got {Describe(rounds.Color)}).");

            // The consumer destroys the minimap before its slot releases the attachment (a scene change):
            // the dead root owns nothing and breaks no query, and releasing it leaves the token strip the theme's.
            var strip = new Transform(tokenStrip);
            UpgradesThemeCoverage.Register(minimap);
            UpgradesThemeCoverage.Register(tokenStrip);
            UnityEngine.Object.DestroyImmediate(minimap);
            bool stripOwned = false;
            bool stockOwned = true;
            string thrown = null;
            try
            {
                stripOwned = UpgradesThemeCoverage.ThemeOwnsTransform(strip);
                stockOwned = UpgradesThemeCoverage.ThemeOwnsTransform(stock.Transform);
            }
            catch (Exception e)
            {
                thrown = e.GetType().Name;
            }
            assert(thrown == null && stripOwned && !stockOwned,
                $"H5-HUD7: a destroyed minimap root must be skipped (threw {thrown ?? "nothing"}, token strip owned {stripOwned}, stock owned {stockOwned}).");

            UpgradesThemeCoverage.Unregister(minimap);
            assert(UpgradesThemeCoverage.ThemeOwnsTransform(strip),
                "H5-HUD7: releasing the destroyed minimap root must not release the token strip.");
            UpgradesThemeCoverage.Unregister(tokenStrip);
            assert(!UpgradesThemeCoverage.ThemeOwnsTransform(strip),
                "H5-HUD7: once its attachment is disposed, the token strip must go back to the recolor.");
        }

        // ---------------------------------------------------------------- H5-HUD9

        // The attachment needs the engine, so this checks the owned chrome names: none is a caption label.
        private static void MinimapDrawsNoCaption(Action<bool, string> assert)
        {
            foreach (string name in HairlineUpgradesHudLook.ChromeNames)
                assert(name.IndexOf("Label", StringComparison.Ordinal) < 0,
                    $"H5-HUD9: the owned chrome '{name}' must not be a label.");
        }

        // ---------------------------------------------------------------- G2-COLOR1

        private static void RecolorLeavesAuthoredGameplayHostColors(Action<bool, string> assert)
        {
            UiThemeState.ResetForTests();
            Transform host = null;
            try
            {
                UiThemeState.Publish(HudColorPreset.Default);
                var canvas = new Transform();
                host = new Transform(canvas) { name = "Y4NGZ_GameplayHudHost" };
                GameplayHudHost.Register(host);
                var layer = new Transform(host);
                var rootGraphic = new StubGraphic(host, HairlineAccent);
                var authoredOrange = new Color(HairlineAccent.r, HairlineAccent.g, HairlineAccent.b, 0.4f);
                var icon = new StubGraphic(new Transform(new Transform(layer)), authoredOrange);
                var text = new StubGraphic(new Transform(layer), Color.white);
                var stock = new StubGraphic(new Transform(canvas), StockOrange);
                var similarName = new StubGraphic(
                    new Transform(canvas) { name = "Y4NGZ_GameplayHudHost_Stock" }, StockOrange);

                // Default leaves authored colors intact. Switching to Blue must not require a
                // Hairline ownership registration to protect the host, its text or deeper icons.
                UiThemeState.Publish(HudColorPreset.Blue);
                Color blue = UiThemeState.Accent;
                Recolor(blue, rootGraphic, icon, text, stock, similarName);
                assert(Same(rootGraphic.Color, HairlineAccent),
                    $"G2-COLOR1: a graphic on the gameplay host itself must keep its authored orange through Default -> Blue (got {Describe(rootGraphic.Color)}).");
                assert(Same(icon.Color, authoredOrange),
                    $"G2-COLOR1: a nested gameplay prefab icon must keep its authored orange and alpha through Default -> Blue (got {Describe(icon.Color)}).");
                assert(Same(text.Color, Color.white),
                    $"G2-COLOR1: gameplay prefab text must keep its authored white through Default -> Blue (got {Describe(text.Color)}).");
                assert(Same(stock.Color, blue),
                    $"G2-COLOR1: a vanilla sibling outside the gameplay host must still become Blue (expected {Describe(blue)}, got {Describe(stock.Color)}).");
                assert(Same(similarName.Color, blue),
                    $"G2-COLOR1: a similarly named vanilla sibling is not the gameplay host and must still become Blue (got {Describe(similarName.Color)}).");

                GameplayHudHost.Unregister(host);
                Recolor(blue, text);
                assert(Same(text.Color, blue),
                    $"G2-COLOR1: after its host is unregistered, a former prefab descendant must take the preset again (expected {Describe(blue)}, got {Describe(text.Color)}).");
            }
            finally
            {
                GameplayHudHost.Unregister(host);
                UiThemeState.ResetForTests();
            }
        }

        // Stand-in for the recolor writer: run the linked production ancestry guards, then apply the
        // preset accent with the graphic's own alpha. This does not run the engine's canvas sweep.
        private static void Recolor(Color accent, params StubGraphic[] graphics)
        {
            foreach (StubGraphic graphic in graphics)
            {
                if (GameplayHudHost.OwnsTransform(graphic.Transform)
                    || UpgradesThemeCoverage.ThemeOwnsTransform(graphic.Transform))
                    continue;
                accent.a = graphic.Color.a;
                graphic.Color = accent;
            }
        }

        // ---------------------------------------------------------------- helpers

        private static void ExpectRoot(Action<bool, string> assert, string name, HairlineUpgradesHudRoot expected)
        {
            HairlineUpgradesHudRoot actual = HairlineUpgradesHudLook.ClassifyRoot(name);
            assert(actual == expected, $"H5-HUD1: root '{name}' must be {expected} (got {actual}).");
        }

        private static void ExpectMinimap(Action<bool, string> assert, string name, HairlineMinimapPart expected)
        {
            HairlineMinimapPart actual = HairlineUpgradesHudLook.ClassifyMinimapChild(name);
            assert(actual == expected, $"H5-HUD1: minimap child '{name}' must be {expected} (got {actual}).");
        }

        private static void ExpectAmmo(Action<bool, string> assert, string name, HairlineAmmoPart expected)
        {
            HairlineAmmoPart actual = HairlineUpgradesHudLook.ClassifyAmmoChild(name);
            assert(actual == expected, $"H5-HUD1: AmmoCounter child '{name}' must be {expected} (got {actual}).");
        }

        private static void ExpectThrowable(Action<bool, string> assert, string name, HairlineThrowablePart expected)
        {
            HairlineThrowablePart actual = HairlineUpgradesHudLook.ClassifyThrowableChild(name);
            assert(actual == expected, $"H5-HUD1: ThrowableWidget child '{name}' must be {expected} (got {actual}).");
        }

        private static void ExpectToken(Action<bool, string> assert, string name, HairlineTokenStripPart expected)
        {
            HairlineTokenStripPart actual = HairlineUpgradesHudLook.ClassifyTokenStripChild(name);
            assert(actual == expected, $"H5-HUD1: token strip child '{name}' must be {expected} (got {actual}).");
        }

        private static void ExpectThrowableInk(Action<bool, string> assert, HairlineThrowablePart part, HairlineUpgradesInk expected)
        {
            bool inked = HairlineUpgradesHudLook.TryThrowableInk(part, out HairlineUpgradesInk actual);
            assert(inked && actual == expected,
                $"H5-HUD6: throwable {part} must be {expected} (inked {inked}, got {actual}).");
        }

        private static void ExpectTypeSize(Action<bool, string> assert, HairlineThrowablePart part, float expected)
        {
            bool sized = HairlineUpgradesHudLook.TryThrowableTypeSize(part, out float actual);
            assert(sized && actual == expected,
                $"H5-HUD6: throwable {part} must be set to {expected} px with auto-size off (sized {sized}, got {actual}).");
        }

        private static bool Same(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static string Describe(Color c) => $"({c.r:0.###}, {c.g:0.###}, {c.b:0.###}, {c.a:0.###})";

        /// <summary>One graphic the recolor reaches: where it sits and its color.</summary>
        private sealed class StubGraphic
        {
            internal readonly Transform Transform;
            internal Color Color;

            internal StubGraphic(Transform transform, Color color)
            {
                Transform = transform;
                Color = color;
            }
        }

        /// <summary>One colour-tracked throwable part: its role and its colour.</summary>
        private sealed class ThrowableStandIn
        {
            internal readonly HairlineThrowablePart Part;
            internal Color Color;

            internal ThrowableStandIn(HairlineThrowablePart part) => Part = part;
        }
    }
}
