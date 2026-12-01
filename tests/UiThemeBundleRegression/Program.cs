using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Shared;
using static TestRun;

namespace UiThemeBundleRegression
{
    /// <summary>
    /// #1523 (V2a): the theme bundle loader's rules, run for real off-engine. The production
    /// manifest parser and catalog are linked; only the bundle is fake. Each row owns its own
    /// catalog, so one failure never cascades into another row.
    /// </summary>
    internal static class Program
    {
        private const string BundlePath = "C:/profile/BepInEx/plugins/Y4NGZUI/y4ngz-ui-themes.bundle";
        private const string Root = "assets/y4ngzui/themes/";

        // The bundle contract, spelled out here rather than read from production, so a changed
        // production list fails these rows.
        private static readonly string[] HairlineSprites =
        {
            "frame-panel", "frame-strip", "frame-slot", "frame-slot-selected", "bracket-corner", "meter-track", "meter-fill",
        };

        // Historical group 1 rows exercise completeness per required set (amendment 19).
        // The promoted bundle and Hairline now require every contract key; TB29 covers that shipped set.
        private static readonly string[] Group1Keys = { "Vitals", "Hotbar", "Clock" };

        // Immersive's mesh parts, spelled out here like the sprite contract above.
        private static readonly string[] ImmersiveParts =
        {
            "vitals-health-fill", "vitals-health-rest", "vitals-stamina-fill", "vitals-stamina-rest", "vitals-static",
            "utility-outline", "utility-outline-selected",
            "chat-spine", "chat-typing-line", "chat-marker", "chat-caret",
            "moon-card-leader", "moon-card-weather-bolt", "moon-card-caret", "moon-card-globe", "moon-card-globe-rim",
            "contract-line", "contract-start-tick", "contract-end-tick", "contract-box-open", "contract-box-done", "contract-box-failed",
            "contract-caret-title", "contract-caret-goal",
            "charge-bar-tick-0", "charge-bar-tick-1", "charge-bar-tick-2", "charge-bar-tick-3", "charge-bar-tick-4",
            "charge-bar-tick-5", "charge-bar-tick-6", "charge-bar-tick-7", "charge-bar-tick-8", "charge-bar-tick-9",
            "ammo-bar-filled-0", "ammo-bar-open-0",
            "ammo-bar-filled-1", "ammo-bar-open-1",
            "warning-triangle", "warning-small-triangle",
            "scan-ring", "scan-diamond",
        };

        private static int Main()
        {
            ParserKeepsWellFormedLinesAndCountsMalformedOnes();
            MissingFileIsOneWarningAndEveryLookupFails();
            UnreadableBundleIsOneWarningAndClosesWhatItOpened();
            LookupsAreCachedIncludingMisses();
            DynamicFontIsBuiltOnlyWhenTheStaticOneFailsAndIsTheOnlyOneReleased();
            CompletenessFollowsEachThemesSpriteContract();
            UnloadClosesOnceForgetsEverythingAndAllowsALaterLoad();
            EntriesMissingFromTheBundleAreDroppedWithOneWarning();
            FallbackFontsLoadOnceAndJoinEveryResolvedThemeFont();
            CompletePrefabsPassAndKeysAreCaseInsensitive();
            PrefabMissingABindPointFailsWithItsPath();
            ThemesWithoutPrefabsKeepTheirV3Completeness();
            ContractCheckRejectsEachRuleBreach();
            PrefabVerdictIsCachedUntilUnload();
            UnloadWaitsForEveryPrefabLease();
            PrefabNeedsTheStaticThemeFont();
            OnlyTheRootMayCarryExactlyOneAnimator();
            OldBundleExtraChildrenStillPass();
            GroupTwoKeysAreRegisteredInOrderAndNormalize();
            EveryBindPointRowIsRequiredUnlessTheTableMarksItOptional();
            PooledRootsMayCarryAnimatorsAndNoOtherChildMay();
            FillOriginIsCheckedOnlyWhereTheBriefPinsIt();
            ContractCardRootAndHandsFullMustIgnoreTheirContainers();
            ComponentsAreJudgedByNamespace();
            ShippedCapturePassesTheContract();
            OptionalPointMayBeAbsentRequiredMayNot();
            ContractCardPathSkewIsIncompleteEitherWay();
            MeshPartsResolveByThemeAndStem();
            MeshPartsLoadOnceAndMissesAreCached();
            HasMeshesNeedsEveryPartToPassItsContentCheck();
            BuildRulesNameEachThemesFontAndMinimumSprites();
            MeshContentRuleRejectsEachBreach();
            ImmersiveSpriteSheetResolvesUnderImmersiveAndShips();
            SmallWarningTriangleGatesNoOtherPart();
            ContractFailedMarkShipsApartFromTheCardsParts();

            return Exit("UiThemeBundleRegression");
        }

        // ---------------------------------------------------------------- TB1

        private static void ParserKeepsWellFormedLinesAndCountsMalformedOnes()
        {
            string text =
                "\uFEFFhairline\tfont-static\tAssets/Y4NGZUI/Themes/Hairline/Fonts/Face SDF.asset\r\n"
                + "\r\n"
                + "   \t  \n"
                + " Hairline \t sprite \t assets/y4ngzui/themes/hairline/sprites/frame-panel.png \n"
                + "hairline\tfont-source\n"
                + "hairline\tsprite\ta.png\textra\n"
                + "hairline\t \tassets/y4ngzui/themes/hairline/sprites/meter-fill.png\n"
                + "shared\ticon\tassets/y4ngzui/themes/shared/icons/warning.png";
            UiThemeManifest manifest = UiThemeManifest.Parse(text);

            Assert(manifest.Entries.Count == 3, $"TB1: expected 3 well-formed entries, got {manifest.Entries.Count}.");
            Assert(manifest.MalformedLines == 3,
                $"TB1: the 2-field, 4-field and empty-field lines must count as malformed (and blank lines must not); got {manifest.MalformedLines}.");
            if (manifest.Entries.Count != 3)
                return;

            UiThemeManifestEntry first = manifest.Entries[0];
            Assert(first.Theme == "hairline", $"TB1: a leading BOM must be stripped from the first theme, got '{first.Theme}'.");
            Assert(first.Kind == UiThemeManifest.KindFontStatic, $"TB1: first kind parsed as '{first.Kind}'.");
            Assert(first.Address == "Assets/Y4NGZUI/Themes/Hairline/Fonts/Face SDF.asset",
                $"TB1: a CRLF line must lose its CR and keep the address case, got '{first.Address}'.");

            UiThemeManifestEntry second = manifest.Entries[1];
            Assert(second.Theme == "Hairline" && second.Kind == UiThemeManifest.KindSprite
                   && second.Address == "assets/y4ngzui/themes/hairline/sprites/frame-panel.png",
                $"TB1: fields must be trimmed with the theme's case kept, got '{second.Theme}'/'{second.Kind}'/'{second.Address}'.");

            UiThemeManifestEntry third = manifest.Entries[2];
            Assert(third.Kind == "icon" && third.Theme == "shared",
                "TB1: an unknown kind ('icon') must be kept as an entry, never rejected.");

            Assert(UiThemeManifest.Parse(null).Entries.Count == 0 && UiThemeManifest.Parse(null).MalformedLines == 0,
                "TB1: null manifest text must parse to no entries and no malformed lines.");
            Assert(UiThemeManifest.Parse(string.Empty).Entries.Count == 0,
                "TB1: empty manifest text must parse to no entries.");

            // The kept case is matched case-insensitively against the HudTheme name and sprite name.
            var harness = new Harness();
            harness.Source.Manifest = Line("HAIRLINE", "font-static", StaticFont("hairline"))
                                      + Line("Hairline", "sprite", Root + "hairline/sprites/Frame-Panel.png");
            harness.Load();
            Assert(harness.Catalog.TryGetFont(HudTheme.Hairline, out string font) && font == FakeThemeSource.StaticPrefix + StaticFont("hairline"),
                "TB1: a manifest theme 'HAIRLINE' must match HudTheme.Hairline case-insensitively.");
            Assert(harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-PANEL", out _),
                "TB1: sprite names must match case-insensitively against the address's file name.");
        }

        // ---------------------------------------------------------------- TB2

        private static void MissingFileIsOneWarningAndEveryLookupFails()
        {
            var harness = new Harness();
            harness.Source.Manifest = Text(FullLines());
            harness.Load(fileExists: false);

            Assert(!harness.Catalog.IsLoaded, "TB2: a missing bundle file must leave the catalog unloaded.");
            Assert(harness.OpenCalls == 0, "TB2: a missing bundle file must never be opened.");
            Assert(harness.Warnings.Count == 1, $"TB2: a missing bundle file must be exactly one warning, got {harness.Warnings.Count}.");
            Assert(!harness.Catalog.TryGetFont(HudTheme.Hairline, out _),
                "TB2: TryGetFont must be false for Hairline without a bundle.");
            Assert(!harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _),
                "TB2: TryGetSprite must be false without a bundle.");
            Assert(!harness.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB2: Hairline is not complete without a bundle.");

            harness.Load(fileExists: false);
            Assert(harness.Warnings.Count == 1 && harness.OpenCalls == 0,
                "TB2: a second Load before Unload must add no warning and no open call.");
        }

        // ---------------------------------------------------------------- TB3

        private static void UnreadableBundleIsOneWarningAndClosesWhatItOpened()
        {
            var nullOpen = new Harness();
            nullOpen.Catalog.Load(BundlePath, _ => true, _ => null);
            Assert(!nullOpen.Catalog.IsLoaded && nullOpen.Warnings.Count == 1,
                $"TB3: a bundle that opens as null must be one warning and unloaded, got {nullOpen.Warnings.Count} warning(s).");

            var throwingOpen = new Harness();
            throwingOpen.Catalog.Load(BundlePath, _ => true, _ => throw new InvalidOperationException("corrupt"));
            Assert(!throwingOpen.Catalog.IsLoaded && throwingOpen.Warnings.Count == 1,
                $"TB3: a bundle whose open throws must be one warning and unloaded, got {throwingOpen.Warnings.Count} warning(s).");

            var noManifest = new Harness();
            noManifest.Source.Manifest = null;
            noManifest.Load();
            Assert(!noManifest.Catalog.IsLoaded && noManifest.Warnings.Count == 1,
                $"TB3: a bundle without a manifest must be one warning and unloaded, got {noManifest.Warnings.Count} warning(s).");
            Assert(noManifest.Source.CloseCalls == 1,
                $"TB3: a bundle without a manifest must be closed once, got {noManifest.Source.CloseCalls}.");

            var nothingValid = new Harness();
            nothingValid.Source.Manifest = "hairline\tfont-static\n\nnot a manifest line\n";
            nothingValid.Load();
            Assert(!nothingValid.Catalog.IsLoaded && nothingValid.Warnings.Count == 1 && nothingValid.Source.CloseCalls == 1,
                "TB3: a manifest with zero valid entries must be one warning (malformed lines folded in), unloaded and closed once.");
        }

        // ---------------------------------------------------------------- TB4

        private static void LookupsAreCachedIncludingMisses()
        {
            var harness = new Harness();
            harness.Source.Manifest = Text(FullLines());
            harness.Load();
            harness.Catalog.TryGetFont(HudTheme.Hairline, out _);
            harness.Catalog.TryGetFont(HudTheme.Hairline, out _);
            Assert(FakeThemeSource.CountOf(harness.Source.StaticLoads, StaticFont("hairline")) == 1,
                "TB4: two TryGetFont calls must load the static font once.");

            harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _);
            harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _);
            Assert(FakeThemeSource.CountOf(harness.Source.SpriteLoads, Sprite("hairline", "frame-panel")) == 1,
                "TB4: two TryGetSprite calls must load the sprite once.");

            int spriteLoads = harness.Source.SpriteLoadCalls;
            Assert(!harness.Catalog.TryGetSprite(HudTheme.Hairline, "not-in-the-manifest", out _)
                   && harness.Source.SpriteLoadCalls == spriteLoads,
                "TB4: a sprite name the manifest does not list must be false without reaching the source.");

            var miss = new Harness();
            miss.Source.Manifest = Line("hairline", "font-static", StaticFont("hairline"))
                                   + Line("hairline", "sprite", Sprite("hairline", "frame-panel"));
            miss.Source.Broken.Add(StaticFont("hairline"));
            miss.Source.Broken.Add(Sprite("hairline", "frame-panel"));
            miss.Load();
            bool firstFont = miss.Catalog.TryGetFont(HudTheme.Hairline, out _);
            bool secondFont = miss.Catalog.TryGetFont(HudTheme.Hairline, out _);
            Assert(!firstFont && !secondFont && miss.Source.StaticLoadCalls == 1 && miss.Source.DynamicBuildCalls == 0,
                "TB4: a font miss (static null, no source entry) must be cached and never retried.");
            Assert(miss.Warnings.Count == 1, $"TB4: a cached font miss must warn once, got {miss.Warnings.Count}.");

            miss.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _);
            miss.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _);
            Assert(miss.Source.SpriteLoadCalls == 1, "TB4: a sprite miss must be cached and never retried.");
        }

        // ---------------------------------------------------------------- TB5

        private static void DynamicFontIsBuiltOnlyWhenTheStaticOneFailsAndIsTheOnlyOneReleased()
        {
            var staticWins = new Harness();
            staticWins.Source.Manifest = Text(FullLines());
            staticWins.Load();
            Assert(staticWins.Catalog.TryGetFont(HudTheme.Hairline, out string staticFont)
                   && staticFont == FakeThemeSource.StaticPrefix + StaticFont("hairline")
                   && staticWins.Source.DynamicBuildCalls == 0,
                "TB5: a usable static font must win and BuildDynamicFont must never be called.");
            staticWins.Catalog.Unload();
            Assert(staticWins.Source.Released.Count == 0,
                "TB5: Unload must never release a static bundle font.");

            var fallback = new Harness();
            fallback.Source.Manifest = Text(FullLines());
            fallback.Source.Broken.Add(StaticFont("hairline"));
            fallback.Load();
            bool found = fallback.Catalog.TryGetFont(HudTheme.Hairline, out string built);
            fallback.Catalog.TryGetFont(HudTheme.Hairline, out _);
            Assert(found && built == FakeThemeSource.DynamicPrefix + SourceFont("hairline"),
                $"TB5: a null static font must fall back to the dynamic font built from the font-source address, got '{built}'.");
            Assert(FakeThemeSource.CountOf(fallback.Source.DynamicBuilds, SourceFont("hairline")) == 1
                   && fallback.Source.DynamicBuildCalls == 1,
                "TB5: the dynamic font must be built once, from the theme's font-source address.");

            fallback.Catalog.Unload();
            Assert(fallback.Source.Released.Count == 1 && fallback.Source.Released[0] == built,
                "TB5: Unload must release exactly the built dynamic font, once.");

            // Both paths fail: one warning, and it carries both reasons from the source.
            var neither = new Harness();
            neither.Source.Manifest = Text(FullLines());
            neither.Source.Broken.Add(StaticFont("hairline"));
            neither.Source.Broken.Add(SourceFont("hairline"));
            neither.Load();
            Assert(!neither.Catalog.TryGetFont(HudTheme.Hairline, out _),
                "TB5: a theme whose static and dynamic fonts both fail must have no font.");
            Assert(neither.Warnings.Count == 1,
                $"TB5: a theme whose static and dynamic fonts both fail must be exactly one warning, got {neither.Warnings.Count}.");
            string reason = neither.Warnings.FirstOrDefault() ?? string.Empty;
            Assert(reason.Contains(FakeThemeSource.FailureOf(StaticFont("hairline")))
                   && reason.Contains(FakeThemeSource.FailureOf(SourceFont("hairline"))),
                $"TB5: the one warning must carry the static and the dynamic failure reasons, got '{reason}'.");
        }

        // ---------------------------------------------------------------- TB6

        private static void CompletenessFollowsEachThemesSpriteContract()
        {
            var full = new Harness();
            full.Source.Manifest = Text(FullLines());
            full.Load();
            Assert(full.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB6: Hairline with its font and all 7 contract sprites must be complete.");
            Assert(!full.Catalog.IsThemeComplete(HudTheme.Vanilla),
                "TB6: Vanilla takes nothing from the bundle and must never be complete.");
            Assert(!full.Catalog.IsThemeComplete((HudTheme)1) && !full.Catalog.IsThemeComplete((HudTheme)99),
                "TB6: a value that is no theme must never be complete.");

            var noMeterFill = new Harness();
            noMeterFill.Source.Manifest = Text(FullLines().Where(line => !line.Contains(Sprite("hairline", "meter-fill"))));
            noMeterFill.Load();
            Assert(!noMeterFill.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB6: Hairline without meter-fill must not be complete.");

            var noFont = new Harness();
            noFont.Source.Manifest = Text(FullLines().Where(line => !line.Contains(SourceFont("hairline"))));
            noFont.Source.Broken.Add(StaticFont("hairline"));
            noFont.Load();
            Assert(!noFont.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB6: Hairline with every sprite but no usable font must not be complete.");

            // Only the contract's names count: a rule-line in place of bracket-corner must not make Hairline complete.
            var ruleForBracket = new Harness();
            ruleForBracket.Source.Manifest = Text(FullLines()
                .Where(line => !line.Contains(Sprite("hairline", "bracket-corner")))
                .Concat(new[] { Line("hairline", "sprite", Sprite("hairline", "rule-line")) }));
            ruleForBracket.Load();
            Assert(!ruleForBracket.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB6: Hairline needs bracket-corner; a rule-line in its place must not make it complete.");
        }

        // ---------------------------------------------------------------- TB7

        private static void UnloadClosesOnceForgetsEverythingAndAllowsALaterLoad()
        {
            var harness = new Harness();
            harness.Source.Manifest = Text(FullLines());
            harness.Load();
            harness.Catalog.TryGetFont(HudTheme.Hairline, out _);
            harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _);

            harness.Catalog.Unload();
            harness.Catalog.Unload();
            Assert(harness.Source.CloseCalls == 1, $"TB7: Unload must close the bundle exactly once, got {harness.Source.CloseCalls}.");
            Assert(!harness.Catalog.IsLoaded && harness.Catalog.AssetCount == 0,
                "TB7: after Unload the catalog must report unloaded with no assets.");
            Assert(!harness.Catalog.TryGetFont(HudTheme.Hairline, out _)
                   && !harness.Catalog.TryGetSprite(HudTheme.Hairline, "frame-panel", out _)
                   && !harness.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB7: every lookup must be false after Unload, cached hits included.");

            harness.Load();
            Assert(harness.Catalog.IsLoaded && harness.OpenCalls == 2,
                "TB7: Load after Unload must open the bundle again.");
            Assert(harness.Catalog.TryGetFont(HudTheme.Hairline, out _)
                   && FakeThemeSource.CountOf(harness.Source.StaticLoads, StaticFont("hairline")) == 2,
                "TB7: a reload must start from empty caches and load the font again.");
        }

        // ---------------------------------------------------------------- TB8

        private static void EntriesMissingFromTheBundleAreDroppedWithOneWarning()
        {
            var clean = new Harness();
            clean.Source.Manifest = Text(FullLines());
            clean.Load();
            Assert(clean.Warnings.Count == 0, $"TB8: a valid bundle must log no warning, got {clean.Warnings.Count}.");
            Assert(clean.Infos.Count == 1, $"TB8: a valid bundle must log one info line, got {clean.Infos.Count}.");
            Assert(clean.Catalog.AssetCount == 9, $"TB8: the full contract manifest is 9 assets, got {clean.Catalog.AssetCount}.");
            string summary = clean.Infos.FirstOrDefault() ?? string.Empty;
            Assert(summary.Contains("y4ngz-ui-themes.bundle") && summary.Contains("9") && summary.Contains("hairline 9"),
                $"TB8: the load line must name the file, the total and each theme's count, got '{summary}'.");

            var missing = new Harness();
            missing.Source.Manifest = Text(FullLines());
            missing.Source.Absent.Add(Sprite("hairline", "meter-fill"));
            missing.Source.Absent.Add(Sprite("hairline", "bracket-corner"));
            missing.Load();
            Assert(missing.Catalog.IsLoaded && missing.Catalog.AssetCount == 7,
                $"TB8: entries the bundle does not hold must be dropped from the count, got {missing.Catalog.AssetCount}.");
            Assert(missing.Warnings.Count == 1,
                $"TB8: dropped entries must be one summary warning, got {missing.Warnings.Count}.");
            Assert(!missing.Catalog.TryGetSprite(HudTheme.Hairline, "meter-fill", out _) && missing.Source.SpriteLoadCalls == 0,
                "TB8: a dropped entry must not be looked up in the bundle.");

            var malformed = new Harness();
            malformed.Source.Manifest = Text(FullLines()) + "broken line\nhairline\tsprite\n";
            malformed.Load();
            Assert(malformed.Catalog.IsLoaded && malformed.Warnings.Count == 1,
                $"TB8: malformed lines must be one summary warning, got {malformed.Warnings.Count}.");
        }

        // ---------------------------------------------------------------- TB9

        private static void FallbackFontsLoadOnceAndJoinEveryResolvedThemeFont()
        {
            string mono = Fallback("notosansmono");
            string symbols = Fallback("notosanssymbols2");
            string withFallbacks = Text(FullLines()) + Line("shared", "font-fallback", mono) + Line("shared", "font-fallback", symbols);

            var both = new Harness();
            both.Source.Manifest = withFallbacks;
            both.Load();
            string summary = both.Infos.FirstOrDefault() ?? string.Empty;
            Assert(summary.Contains("shared 2"), $"TB9: the load line must count the shared bucket, got '{summary}'.");
            both.Catalog.TryGetFont(HudTheme.Hairline, out string hairline);
            Assert(FakeThemeSource.CountOf(both.Source.StaticLoads, mono) == 1
                   && FakeThemeSource.CountOf(both.Source.StaticLoads, symbols) == 1,
                "TB9: each fallback font must load once.");
            string[] expected = { FakeThemeSource.StaticPrefix + mono, FakeThemeSource.StaticPrefix + symbols };
            Assert(AttachedTo(both.Source, hairline).SequenceEqual(expected),
                "TB9: the static theme font must get both fallback fonts attached.");
            Assert(both.Source.Attached.Count == 1, $"TB9: one attach per resolved theme font, got {both.Source.Attached.Count}.");

            var dynamic = new Harness();
            dynamic.Source.Manifest = withFallbacks;
            dynamic.Source.Broken.Add(StaticFont("hairline"));
            dynamic.Load();
            dynamic.Catalog.TryGetFont(HudTheme.Hairline, out string built);
            Assert(built == FakeThemeSource.DynamicPrefix + SourceFont("hairline") && AttachedTo(dynamic.Source, built).SequenceEqual(expected),
                "TB9: a dynamic theme font must get the fallback fonts attached too.");
            dynamic.Catalog.Unload();
            Assert(dynamic.Source.Released.SequenceEqual(new[] { built }),
                "TB9: Unload must release only the built font, never a fallback font.");

            var oneBroken = new Harness();
            oneBroken.Source.Manifest = withFallbacks;
            oneBroken.Source.Broken.Add(mono);
            oneBroken.Load();
            oneBroken.Catalog.TryGetFont(HudTheme.Hairline, out string hairlineFont);
            Assert(oneBroken.Warnings.Count == 1, $"TB9: a failed fallback must be one warning, got {oneBroken.Warnings.Count}.");
            Assert((oneBroken.Warnings.FirstOrDefault() ?? string.Empty).Contains(FakeThemeSource.FailureOf(mono)),
                "TB9: the failed fallback's warning must carry the source's failure reason.");
            Assert(AttachedTo(oneBroken.Source, hairlineFont).SequenceEqual(new[] { FakeThemeSource.StaticPrefix + symbols }),
                "TB9: the fallbacks that loaded must still attach when another fails.");
            Assert(FakeThemeSource.CountOf(oneBroken.Source.StaticLoads, mono) == 1,
                "TB9: a failed fallback must be tried once and not retried.");

            var none = new Harness();
            none.Source.Manifest = Text(FullLines());
            none.Load();
            none.Catalog.TryGetFont(HudTheme.Hairline, out _);
            Assert(none.Source.Attached.Count == 0, "TB9: without fallback entries AttachFallbacks must never be called.");
        }

        // ---------------------------------------------------------------- TB10

        private static void CompletePrefabsPassAndKeysAreCaseInsensitive()
        {
            var harness = HairlinePrefabHarness();
            harness.Load();

            Assert(harness.Catalog.AssetCount == 14, $"TB10: the contract manifest plus 3 prefabs, a texture and an animator is 14 assets, got {harness.Catalog.AssetCount}.");
            Assert(harness.Catalog.TryGetPrefab(HudTheme.Hairline, "Vitals", out string vitals)
                   && vitals == FakeThemeSource.PrefabPrefix + "assets/y4ngzui/themes/hairline/prefabs/vitals.prefab",
                $"TB10: Hairline's Vitals prefab must resolve from its manifest address, got '{vitals}'.");
            Assert(harness.Catalog.TryGetPrefab(HudTheme.Hairline, "vitals", out string lower) && lower == vitals
                   && harness.Catalog.TryGetPrefab(HudTheme.Hairline, "CLOCK", out string clock)
                   && clock == FakeThemeSource.PrefabPrefix + "assets/y4ngzui/themes/hairline/prefabs/clock.prefab",
                "TB10: prefab keys must match case-insensitively ('vitals', 'CLOCK').");
            Assert(harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Hotbar"), "TB10: a complete Hotbar prefab must pass.");
            Assert(harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys), "TB10: Hairline with all three complete prefabs must be prefab-complete.");
            Assert(harness.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB10: IsThemeComplete must keep the v3 font+sprite rule.");
            Assert(!harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Minimap") && !harness.Catalog.IsPrefabComplete(HudTheme.Hairline, null)
                   && !harness.Catalog.IsPrefabComplete(HudTheme.Vanilla, "Vitals"),
                "TB10: a key that is no contract key, a null key and Vanilla must never be complete.");
            Assert(harness.Warnings.Count == 0, $"TB10: complete prefabs must log no warning, got {harness.Warnings.Count}.");
        }

        // ---------------------------------------------------------------- TB11

        private static void PrefabMissingABindPointFailsWithItsPath()
        {
            var harness = HairlinePrefabHarness((key, snapshot) =>
            {
                if (key == HudPrefabContract.Vitals)
                    snapshot.Nodes.RemoveAll(node => node.Path == "Battery/Meter");
            });
            harness.Load();

            Assert(!harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Vitals"),
                "TB11: a Vitals prefab without Battery/Meter must not be complete.");
            Assert(harness.Warnings.Count == 1
                   && harness.Warnings[0] == "Hairline prefab Vitals: missing Battery/Meter",
                $"TB11: exactly one warning naming the missing path, got [{string.Join(" | ", harness.Warnings)}].");
            Assert(!harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys),
                "TB11: one incomplete prefab must make the theme prefab-incomplete.");
            Assert(harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Hotbar") && harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Clock"),
                "TB11: the other prefabs must be judged on their own.");
            Assert(harness.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB11: a broken prefab must not change IsThemeComplete (v3 rule).");
        }

        // ---------------------------------------------------------------- TB12

        private static void ThemesWithoutPrefabsKeepTheirV3Completeness()
        {
            var harness = new Harness();
            // The texture and animator kinds (#1523) are counted and ignored; the animator's stem 'vitals' is not a prefab key.
            harness.Source.Manifest = Text(FullLines()) + AuthoringKindLines();
            harness.Load();

            foreach (string key in new[] { "Vitals", "Hotbar", "Clock", "vitals" })
            {
                Assert(!harness.Catalog.TryGetPrefab(HudTheme.Hairline, key, out _) && !harness.Catalog.IsPrefabComplete(HudTheme.Hairline, key),
                    $"TB12: a theme without prefab entries must have no '{key}' prefab.");
            }

            Assert(!harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys),
                "TB12: no theme is prefab-complete without prefab entries.");
            Assert(harness.Catalog.IsThemeComplete(HudTheme.Hairline),
                "TB12: a theme without prefabs must stay complete under the v3 rule.");
            Assert(harness.Source.PrefabLoadCalls == 0 && harness.Warnings.Count == 0,
                "TB12: an unlisted prefab must be false without reaching the bundle or logging.");
        }

        // ---------------------------------------------------------------- TB13

        private static void ContractCheckRejectsEachRuleBreach()
        {
            foreach (string key in HudPrefabContract.Keys)
            {
                var clean = new List<string>();
                Assert(HudPrefabContract.Check(key, CompleteSnapshot(key), clean) && clean.Count == 0,
                    $"TB13: the complete {key} snapshot must pass with no failure, got [{string.Join(" | ", clean)}].");
            }

            HudPrefabSnapshot snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("HpText").FontName = "Arial SDF";
            ExpectOneFailure("wrong font name", "Vitals", snapshot, "Vitals: HpText font Arial SDF is not IBMPlexMono*");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("HpText").FontName = null;
            ExpectOneFailure("null font", "Vitals", snapshot, "Vitals: HpText text has no font");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("Ring").Components.Add("Y4NGZCompany.Probe");
            ExpectOneFailure("foreign type on a child", "Vitals", snapshot, "Vitals: Ring has disallowed Y4NGZCompany.Probe");

            // #1523 (G2): a ContentSizeFitter may size the row beside its layout group; UnityEngine.UI is an allowed namespace, so it passes.
            snapshot = CompleteSnapshot("Hotbar");
            snapshot.Find("").Components.Add("UnityEngine.UI.HorizontalLayoutGroup");
            snapshot.Find("").Components.Add("UnityEngine.UI.ContentSizeFitter");
            var fitted = new List<string>();
            Assert(HudPrefabContract.Check("Hotbar", snapshot, fitted) && fitted.Count == 0,
                $"TB13: a ContentSizeFitter on the Hotbar root must pass with no failure, got [{string.Join(" | ", fitted)}].");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("Silhouette").Components.Add(null);
            ExpectOneFailure("missing script", "Vitals", snapshot, "Vitals: Silhouette has a missing script");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("Ring").FillMethod = "Horizontal";
            ExpectOneFailure("Ring not Radial360", "Vitals", snapshot, "Vitals: Ring Image is not Filled Radial360");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Find("Ring").FillMethod = null;
            ExpectOneFailure("Ring not Filled", "Vitals", snapshot, "Vitals: Ring Image is not Filled Radial360");

            // #1523 amendment 9: Index (and Frame) carry the CanvasGroup the selection crossfade drives.
            snapshot = CompleteSnapshot("Hotbar");
            snapshot.Find("Slot0/Index").Components.Remove("UnityEngine.CanvasGroup");
            ExpectOneFailure("Index without CanvasGroup", "Hotbar", snapshot, "Hotbar: Slot0/Index lacks CanvasGroup");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Parameters.RemoveAll(parameter => parameter.Name == "blink");
            ExpectOneFailure("missing blink", "Vitals", snapshot, "Vitals: (root) Animator lacks Bool blink");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Parameters.RemoveAll(parameter => parameter.Name == "blink");
            snapshot.Parameters.Add(new HudPrefabParameter("blink", HudPrefabParameterType.Trigger));
            ExpectOneFailure("blink as Trigger", "Vitals", snapshot, "Vitals: (root) Animator blink is Trigger, expected Bool");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.Parameters = null;
            ExpectOneFailure("unreadable parameters", "Vitals", snapshot, "Vitals: (root) Animator parameters could not be read");

            snapshot = CompleteSnapshot("Vitals");
            snapshot.HasController = false;
            ExpectOneFailure("no controller", "Vitals", snapshot, "Vitals: (root) Animator has no controller");

            ExpectOneFailure("unknown key", "Minimap", CompleteSnapshot("Vitals"), "Minimap: no bind-point contract");
        }

        private static void ExpectOneFailure(string breach, string key, HudPrefabSnapshot snapshot, string expected) =>
            ExpectOneFailure("TB13", breach, key, snapshot, expected);

        private static void ExpectOneFailure(string row, string breach, string key, HudPrefabSnapshot snapshot, string expected)
        {
            var failures = new List<string>();
            bool passed = HudPrefabContract.Check(key, snapshot, failures);
            Assert(!passed && failures.Count == 1 && failures[0] == expected,
                $"{row}: {breach} must be exactly one failure '{expected}', got passed={passed} [{string.Join(" | ", failures)}].");
        }

        // ---------------------------------------------------------------- TB14

        private static void PrefabVerdictIsCachedUntilUnload()
        {
            var harness = HairlinePrefabHarness((key, snapshot) =>
            {
                if (key == HudPrefabContract.Hotbar)
                    snapshot.Nodes.RemoveAll(node => node.Path == "Slot3/Icon");
            });
            harness.Load();

            harness.Catalog.TryGetPrefab(HudTheme.Hairline, "Vitals", out _);
            harness.Catalog.TryGetPrefab(HudTheme.Hairline, "vitals", out _);
            harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Vitals");
            harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Hotbar");
            harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "hotbar");
            harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Clock");
            harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys);
            Assert(harness.Source.PrefabLoadCalls == 3 && harness.Source.PrefabCaptureCalls == 3,
                $"TB14: each prefab must load and capture once however often it is asked (hits and misses), got {harness.Source.PrefabLoadCalls} load(s) and {harness.Source.PrefabCaptureCalls} capture(s).");
            Assert(harness.Warnings.Count == 1 && harness.Warnings[0].Contains("Slot3/Icon"),
                $"TB14: a cached miss must not repeat its warning, got [{string.Join(" | ", harness.Warnings)}].");

            harness.Catalog.Unload();
            harness.Load();
            harness.Catalog.TryGetPrefab(HudTheme.Hairline, "Vitals", out _);
            harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Hotbar");
            Assert(FakeThemeSource.CountOf(harness.Source.PrefabLoads, "assets/y4ngzui/themes/hairline/prefabs/vitals.prefab") == 2
                   && FakeThemeSource.CountOf(harness.Source.PrefabCaptures, "assets/y4ngzui/themes/hairline/prefabs/vitals.prefab") == 2,
                "TB14: a reload must judge the prefab again.");
            Assert(harness.Warnings.Count == 2, $"TB14: the reloaded miss must warn once more, got {harness.Warnings.Count}.");
        }

        // ---------------------------------------------------------------- TB15

        private static void UnloadWaitsForEveryPrefabLease()
        {
            var harness = HairlinePrefabHarness();
            harness.Load();
            FakeThemeSource source = harness.Source;
            Assert(harness.Catalog.TryRentPrefab(HudTheme.Hairline, "Vitals", out var lease)
                   && lease.Prefab == FakeThemeSource.PrefabPrefix + "assets/y4ngzui/themes/hairline/prefabs/vitals.prefab",
                "TB15: a complete prefab must be rentable.");
            Assert(harness.Catalog.TryRentPrefab(HudTheme.Hairline, "Clock", out var second), "TB15: a second lease must be rentable.");
            Assert(!harness.Catalog.TryRentPrefab(HudTheme.Hairline, "Scan", out var none) && none == null,
                "TB15: a prefab the theme lacks must not be rentable.");

            harness.Catalog.Unload();
            Assert(source.CloseCalls == 0, $"TB15: Unload with 2 leases out must not close the bundle, got {source.CloseCalls} close(s).");
            Assert(!harness.Catalog.IsLoaded && harness.Catalog.AssetCount == 0
                   && !harness.Catalog.TryGetPrefab(HudTheme.Hairline, "Vitals", out _)
                   && !harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys)
                   && !harness.Catalog.IsThemeComplete(HudTheme.Hairline)
                   && !harness.Catalog.TryRentPrefab(HudTheme.Hairline, "Vitals", out _),
                "TB15: every lookup must be false after Unload even while the bundle stays open.");
            Assert(harness.Warnings.Count == 1
                   && harness.Warnings[0].Contains("deferring bundle close until 2 prefab instance(s) are destroyed"),
                $"TB15: a deferred close must be one warning with the lease count, got [{string.Join(" | ", harness.Warnings)}].");

            // The bundle is still open, so Unity (and the fake opener) refuses a second open: the reload must adopt it.
            harness.Load();
            Assert(harness.OpenCalls == 1 && harness.RefusedOpens == 0,
                $"TB15: a reload during a deferred close must not call the opener, got {harness.OpenCalls} open(s) and {harness.RefusedOpens} refused.");
            Assert(harness.Catalog.IsLoaded && harness.Catalog.IsThemeComplete(HudTheme.Hairline)
                   && harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys),
                "TB15: lookups must work again after adopting the retired bundle.");
            Assert(lease.Prefab != null && source.CloseCalls == 0, "TB15: a lease rented before the reload must stay valid.");

            // The adopted source keeps its outstanding count: one lease disposed, one still holds it.
            lease.Dispose();
            lease.Dispose();
            harness.Catalog.Unload();
            Assert(source.CloseCalls == 0 && harness.Warnings.Count == 2
                   && harness.Warnings[1].Contains("until 1 prefab instance(s)"),
                $"TB15: the adopted source must still count the old lease, got {source.CloseCalls} close(s) [{string.Join(" | ", harness.Warnings)}].");

            harness.Load();
            Assert(harness.OpenCalls == 1 && harness.Catalog.IsPrefabComplete(HudTheme.Hairline, "Vitals"),
                "TB15: a second deferred Unload must also be adopted by the next Load.");
            second.Dispose();
            second.Dispose();
            Assert(source.CloseCalls == 0, "TB15: the last lease of a source that is current again must not close it.");

            harness.Catalog.Unload();
            Assert(source.CloseCalls == 1 && harness.Warnings.Count == 2,
                $"TB15: Unload with every lease returned must close once and add no warning, got {source.CloseCalls} close(s).");
            harness.Catalog.Unload();
            Assert(source.CloseCalls == 1, "TB15: a repeated Unload must not close again.");
        }

        // ---------------------------------------------------------------- TB16

        private static void PrefabNeedsTheStaticThemeFont()
        {
            var harness = HairlinePrefabHarness();
            harness.Source.Broken.Add(StaticFont("hairline"));
            harness.Load();

            Assert(harness.Catalog.TryGetFont(HudTheme.Hairline, out string font) && font == FakeThemeSource.DynamicPrefix + SourceFont("hairline"),
                "TB16: with the static font broken the theme must fall back to the dynamic font.");
            bool any = false;
            foreach (string key in Group1Keys)
                any |= harness.Catalog.TryGetPrefab(HudTheme.Hairline, key, out _);
            Assert(!any && !harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, Group1Keys),
                "TB16: a complete prefab must not be supplied while only the dynamic font is in use.");
            Assert(harness.Source.PrefabLoadCalls == 0, "TB16: the prefab must not be loaded without the static font.");
            Assert(harness.Warnings.Count == 3 && harness.Warnings.All(warning => warning.Contains("static font")),
                $"TB16: each prefab must warn once that it needs the static font, got [{string.Join(" | ", harness.Warnings)}].");
            Assert(harness.Catalog.IsThemeComplete(HudTheme.Hairline), "TB16: the dynamic font still completes the theme under the v3 rule.");
        }

        // ---------------------------------------------------------------- TB19

        private static void OnlyTheRootMayCarryExactlyOneAnimator()
        {
            HudPrefabSnapshot snapshot = CompleteSnapshot("Clock");
            snapshot.Find("Container/Time").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB19", "an Animator on a child", "Clock", snapshot, "Clock: Container/Time has an Animator; only the root may");

            snapshot = CompleteSnapshot("Clock");
            snapshot.Find("").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB19", "two Animators on the root", "Clock", snapshot, "Clock: (root) has 2 Animators; exactly one allowed");
        }

        // ---------------------------------------------------------------- TB20

        // #1523 (G2): the bundle shipped before G2 still carries Utility/Key, Container/Leaves,
        // Container/Profit and Slot[n]/Locked. The contract no longer binds them, but extra children with
        // allowed components and IBMPlexMono fonts must keep that bundle's prefabs passing.
        private static void OldBundleExtraChildrenStillPass()
        {
            HudPrefabSnapshot vitals = CompleteSnapshot("Vitals");
            AddNode(vitals, "Utility/Key", "UnityEngine.RectTransform", "UnityEngine.CanvasRenderer", "TMPro.TextMeshProUGUI").FontName = "IBMPlexMono-Medium SDF";
            HudPrefabSnapshot clock = CompleteSnapshot("Clock");
            AddNode(clock, "Container/Leaves", "UnityEngine.RectTransform", "UnityEngine.CanvasRenderer", "TMPro.TextMeshProUGUI").FontName = "IBMPlexMono-Light SDF";
            AddNode(clock, "Container/Profit", "UnityEngine.RectTransform", "UnityEngine.CanvasRenderer", "TMPro.TextMeshProUGUI").FontName = "IBMPlexMono-Light SDF";
            HudPrefabSnapshot hotbar = CompleteSnapshot("Hotbar");
            for (int n = 0; n < 8; n++)
                AddNode(hotbar, "Slot" + n + "/Locked", "UnityEngine.RectTransform", "UnityEngine.CanvasRenderer", "UnityEngine.UI.Image", "UnityEngine.CanvasGroup");

            var snapshots = new[] { ("Vitals", vitals), ("Clock", clock), ("Hotbar", hotbar) };
            foreach ((string key, HudPrefabSnapshot snapshot) in snapshots)
            {
                var failures = new List<string>();
                Assert(HudPrefabContract.Check(key, snapshot, failures) && failures.Count == 0,
                    $"TB20: the pre-G2 {key} prefab with its removed bind points left as extra children must pass with no failure, got [{string.Join(" | ", failures)}].");
            }
        }

        // ---------------------------------------------------------------- TB21

        private static void GroupTwoKeysAreRegisteredInOrderAndNormalize()
        {
            string[] expected =
            {
                "Vitals", "Hotbar", "Clock", "Scan", "Notifications", "ControlTips", "ContractCard", "Chat", "RoundEnd",
                "QuotaBanners", "DeskSale", "PlanetCard", "Loading", "PickupRows", "DeathScreen"
            };
            Assert(HudPrefabContract.Keys.SequenceEqual(expected),
                $"TB21: Keys must be exactly {string.Join(", ", expected)} in that order, got [{string.Join(", ", HudPrefabContract.Keys)}].");

            foreach ((string spelling, string canonical) in new[]
                     {
                         ("scan", "Scan"), ("NOTIFICATIONS", "Notifications"), ("controltips", "ControlTips"), ("contractcard", "ContractCard"),
                         ("CHAT", "Chat"), ("roundend", "RoundEnd"), ("quotabanners", "QuotaBanners"), ("DESKSALE", "DeskSale"),
                         ("planetcard", "PlanetCard"), ("LOADING", "Loading"), ("pickuprows", "PickupRows"), ("deathscreen", "DeathScreen"),
                     })
            {
                Assert(HudPrefabContract.TryNormalizeKey(spelling, out string key) && key == canonical,
                    $"TB21: TryNormalizeKey('{spelling}') must give '{canonical}', got '{key}'.");
            }

            Assert(!HudPrefabContract.TryNormalizeKey("Minimap", out string unknown) && unknown == null,
                "TB21: a name that is no contract key must not normalize.");
        }

        // ---------------------------------------------------------------- TB22

        // TB22 is generated from HudPrefabContract.BindPoints: per key the CompleteSnapshot passes, and dropping
        // each bind-point node alone names that path for a required row and adds no finding for an optional one.

        private static void EveryBindPointRowIsRequiredUnlessTheTableMarksItOptional()
        {
            foreach (string key in HudPrefabContract.Keys)
            {
                var clean = new List<string>();
                Assert(HudPrefabContract.Check(key, CompleteSnapshot(key), clean) && clean.Count == 0,
                    $"TB22: the complete {key} snapshot must pass with no failure, got [{string.Join(" | ", clean)}].");

                foreach (HudPrefabBindPoint bindPoint in HudPrefabContract.BindPoints(key))
                {
                    HudPrefabSnapshot snapshot = CompleteSnapshot(key);
                    int removed = snapshot.Nodes.RemoveAll(node => node.Path == bindPoint.Path);
                    var failures = new List<string>();
                    bool passed = HudPrefabContract.Check(key, snapshot, failures);
                    string path = HudPrefabContract.DisplayPath(bindPoint.Path);
                    if (bindPoint.Optional)
                    {
                        Assert(removed == 1 && passed && failures.Count == 0,
                            $"TB22: without the optional {key} node '{path}' the check must pass with no failure, got passed={passed} [{string.Join(" | ", failures)}].");
                        continue;
                    }

                    string expected = $"{key}: missing {path}";
                    Assert(removed == 1 && !passed && failures.Count == 1 && failures[0] == expected,
                        $"TB22: without the required {key} node '{path}' the check must give exactly one failure '{expected}', got passed={passed} [{string.Join(" | ", failures)}].");
                }
            }
        }

        // ---------------------------------------------------------------- TB23

        private static void PooledRootsMayCarryAnimatorsAndNoOtherChildMay()
        {
            ExpectPass("TB23", "a Notifications Globals/Global1 pooled Animator with controller and parameters", "Notifications", CompleteSnapshot("Notifications"));

            HudPrefabSnapshot missing = CompleteSnapshot("Notifications");
            missing.Find("Tips/Tip1").Components.Remove("UnityEngine.Animator");
            ExpectOneFailure("TB23", "a Notifications Tips/Tip1 without its Animator", "Notifications", missing, "Notifications: Tips/Tip1 lacks Animator");

            missing = CompleteSnapshot("Notifications");
            missing.Find("Globals/Global1").Components.Remove("UnityEngine.Animator");
            ExpectOneFailure("TB23", "a Notifications Globals/Global1 without its Animator", "Notifications", missing,
                "Notifications: Globals/Global1 lacks Animator");

            HudPrefabSnapshot snapshot = CompleteSnapshot("ControlTips");
            snapshot.Find("Lines/Line4").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB23", "an Animator on Lines/Line4", "ControlTips", snapshot, "ControlTips: Lines/Line4 has an Animator; only the root may");

            snapshot = CompleteSnapshot("ContractCard");
            snapshot.Find("Rows/Objective2").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB23", "an Animator on Rows/Objective2", "ContractCard", snapshot, "ContractCard: Rows/Objective2 has an Animator; only the root may");

            snapshot = CompleteSnapshot("Scan");
            snapshot.Find("Node0/Box").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB23", "an Animator on Node0/Box", "Scan", snapshot, "Scan: Node0/Box has an Animator; only the root may");

            // The Scan nodes are drawn in code, so a node root is no pooled root and may not carry one either.
            snapshot = CompleteSnapshot("Scan");
            snapshot.Find("Node3").Components.Add("UnityEngine.Animator");
            ExpectOneFailure("TB23", "an Animator on Node3", "Scan", snapshot, "Scan: Node3 has an Animator; only the root may");

            snapshot = CompleteSnapshot("Notifications");
            snapshot.Find("Tips/Tip1").HasController = false;
            ExpectOneFailure("TB23", "a pooled root without a controller", "Notifications", snapshot, "Notifications: Tips/Tip1 Animator has no controller");

            snapshot = CompleteSnapshot("Notifications");
            snapshot.Find("Globals/Global1").Parameters.RemoveAll(parameter => parameter.Name == "Warning");
            ExpectOneFailure("TB23", "a pooled root without Warning", "Notifications", snapshot,
                "Notifications: Globals/Global1 Animator lacks Trigger Warning");

            snapshot = CompleteSnapshot("Notifications");
            List<HudPrefabParameter> status = snapshot.Find("Statuses/Status2").Parameters;
            status.RemoveAll(parameter => parameter.Name == "Show");
            status.Add(new HudPrefabParameter("Show", HudPrefabParameterType.Bool));
            ExpectOneFailure("TB23", "a pooled root with Show typed Bool", "Notifications", snapshot,
                "Notifications: Statuses/Status2 Animator Show is Bool, expected Trigger");
        }

        // ---------------------------------------------------------------- TB24

        private static void FillOriginIsCheckedOnlyWhereTheBriefPinsIt()
        {
            HudPrefabSnapshot snapshot = CompleteSnapshot("ControlTips");
            snapshot.Find("Cursor/Hold").FillOrigin = 3;
            ExpectPass("TB24", "a Cursor/Hold Radial360 fill with origin 3 (origin unchecked)", "ControlTips", snapshot);

            snapshot = CompleteSnapshot("ControlTips");
            snapshot.Find("Cursor/Hold").FillMethod = "Horizontal";
            ExpectOneFailure("TB24", "a Cursor/Hold Horizontal fill", "ControlTips", snapshot, "ControlTips: Cursor/Hold Image is not Filled Radial360");

            // #1523 G3a: the XP meter grows from the left, so its origin is pinned like the scan line's.
            snapshot = CompleteSnapshot("RoundEnd");
            snapshot.Find("XpRank/Fill").FillOrigin = 1;
            ExpectOneFailure("TB24", "an XpRank/Fill fill origin of 1", "RoundEnd", snapshot, "RoundEnd: XpRank/Fill Image fill origin is not 0");
        }

        // ---------------------------------------------------------------- TB25

        private static void ContractCardRootAndHandsFullMustIgnoreTheirContainers()
        {
            const string expected = "ContractCard: (root) CanvasGroup does not ignore parent groups";
            HudPrefabSnapshot snapshot = CompleteSnapshot("ContractCard");
            snapshot.Find("").IgnoreParentGroups = false;
            ExpectOneFailure("TB25", "a root CanvasGroup that keeps parent groups", "ContractCard", snapshot, expected);

            snapshot = CompleteSnapshot("ContractCard");
            snapshot.Find("").IgnoreParentGroups = null;
            ExpectOneFailure("TB25", "a root CanvasGroup with no recorded ignoreParentGroups", "ContractCard", snapshot, expected);

            // The same rule on a LayoutElement: HandsFull sits inside the slots' layout group and must ignore it.
            const string ignoreLayoutLine = "Hotbar: HandsFull LayoutElement does not ignore layout";
            snapshot = CompleteSnapshot("Hotbar");
            snapshot.Find("HandsFull").IgnoreLayout = false;
            ExpectOneFailure("TB25", "a HandsFull LayoutElement that does not ignore layout", "Hotbar", snapshot, ignoreLayoutLine);

            snapshot = CompleteSnapshot("Hotbar");
            snapshot.Find("HandsFull").IgnoreLayout = null;
            ExpectOneFailure("TB25", "a HandsFull LayoutElement with no recorded ignoreLayout", "Hotbar", snapshot, ignoreLayoutLine);

            // Without the LayoutElement only the missing component is reported, never the ignore-layout line.
            snapshot = CompleteSnapshot("Hotbar");
            HudPrefabNode handsFull = snapshot.Find("HandsFull");
            handsFull.Components.Remove("UnityEngine.UI.LayoutElement");
            handsFull.IgnoreLayout = null;
            ExpectOneFailure("TB25", "a HandsFull without a LayoutElement", "Hotbar", snapshot, "Hotbar: HandsFull lacks LayoutElement");
        }

        // ---------------------------------------------------------------- TB26

        // The component rule is a namespace rule, not a name list: any type from UnityEngine, UnityEngine.UI or
        // TMPro passes; a type without a namespace, from another one, or from a sub-namespace is disallowed.
        private static void ComponentsAreJudgedByNamespace()
        {
            HudPrefabSnapshot snapshot = CompleteSnapshot("Clock");
            snapshot.Find("Container/Time").Components.AddRange(new[]
            {
                "UnityEngine.UI.VerticalLayoutGroup", "UnityEngine.UI.ContentSizeFitter", "UnityEngine.UI.GridLayoutGroup",
                "UnityEngine.UI.Outline", "UnityEngine.UI.Shadow", "UnityEngine.UI.RectMask2D", "UnityEngine.UI.LayoutElement",
                "UnityEngine.Canvas",
            });
            ExpectPass("TB26", "layout, fitter, effect, mask and Canvas types from UnityEngine and UnityEngine.UI on one Clock node", "Clock", snapshot);

            foreach (string name in new[] { "TimeBehaviour", "Y4NGZCompany.TimeBehaviour", "UnityEngine.Rendering.SortingGroup" })
            {
                snapshot = CompleteSnapshot("Clock");
                snapshot.Find("Container/Time").Components.Add(name);
                ExpectOneFailure("TB26", $"the {name} component", "Clock", snapshot, $"Clock: Container/Time has disallowed {name}");
            }

            snapshot = CompleteSnapshot("Clock");
            snapshot.Find("Container/Time").Components.Add(null);
            ExpectOneFailure("TB26", "a null component", "Clock", snapshot, "Clock: Container/Time has a missing script");
        }

        // ---------------------------------------------------------------- TB29

        // The fixture is a capture of the shipped bundle. Regenerate it on every promote with
        // `py -3.12 tests/UiThemeBundleRegression/extract-shipped-fixture.py`; no bundle hash is pinned anywhere.
        private static void ShippedCapturePassesTheContract()
        {
            int failuresBefore = Failures;
            ShippedBundleFixture fixture = ShippedBundleFixture.Shipped();
            Assert(fixture.Prefabs.Count == HudPrefabContract.Keys.Count,
                $"TB29: the shipped fixture must hold one prefab per contract key ({HudPrefabContract.Keys.Count}), got {fixture.Prefabs.Count}.");
            foreach (KeyValuePair<string, HudPrefabSnapshot> prefab in fixture.Prefabs)
            {
                var failures = new List<string>();
                string stem = System.IO.Path.GetFileNameWithoutExtension(prefab.Key);
                bool known = HudPrefabContract.TryNormalizeKey(stem, out string key);
                Assert(known && HudPrefabContract.Check(key, prefab.Value, failures) && failures.Count == 0,
                    $"TB29: the shipped {stem} prefab must pass the contract with no failure, got [{string.Join(" | ", failures)}].");
            }

            string[] manifestLines = fixture.Manifest.Split('\n');
            foreach (string part in ImmersiveParts)
            {
                Assert(Array.IndexOf(manifestLines, Line("Immersive", "mesh", MeshAddress("immersive", part)).TrimEnd('\n')) >= 0,
                    $"TB29: the shipped fixture's manifest must list Immersive's '{part}' mesh at {MeshAddress("immersive", part)}; a bundle baked without it leaves the theme's lines Vanilla's.");
            }

            var harness = new Harness();
            harness.Source.Manifest = fixture.Manifest;
            foreach (KeyValuePair<string, HudPrefabSnapshot> prefab in fixture.Prefabs)
                harness.Source.Prefabs[prefab.Key] = prefab.Value;
            harness.Load();
            Assert(harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, HudPrefabContract.Keys),
                $"TB29: the shipped capture must be prefab-complete for all {HudPrefabContract.Keys.Count} contract keys.");
            Assert(harness.Warnings.Count == 0,
                $"TB29: the shipped capture must log no warning, got [{string.Join(" | ", harness.Warnings)}].");
            Assert(harness.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts),
                $"TB29: the shipped capture must hold every Immersive mesh part it ships ({ImmersiveParts.Length}: the vitals, the utility slot, the chat, the moon card, the hotbar's bars, the second ammo block pair the bars do not draw, the notice triangle and the scan ring and diamond).");
            if (Failures == failuresBefore)
                Console.WriteLine($"UI_THEMES_PREFAB_PASS {fixture.Prefabs.Count} (offline fixture {System.IO.Path.GetFileNameWithoutExtension(ShippedBundleFixture.FileName)})");
        }

        // ---------------------------------------------------------------- TB30

        private static void OptionalPointMayBeAbsentRequiredMayNot()
        {
            // A required point must never become optional silently: the table lists exactly these optional rows.
            var optional = new List<string>();
            foreach (string key in HudPrefabContract.Keys)
            {
                foreach (HudPrefabBindPoint bindPoint in HudPrefabContract.BindPoints(key))
                {
                    if (bindPoint.Optional)
                        optional.Add(key + ":" + bindPoint.Path);
                }
            }

            // #1523 G3h: the report columns' shift totals and the XP panel's gain stamp and next-rank line. The Scan total
            // plate is optional with the two rules under it.
            string[] expectedOptional =
            {
                "Vitals:HitFlash", "Vitals:Mic", "Scan:Total", "Scan:Total/RuleUpper", "Scan:Total/RuleLower",
                "RoundEnd:Report/Rows/Row0/Total", "RoundEnd:Report/Rows/Row1/Total", "RoundEnd:Report/Rows/Row2/Total", "RoundEnd:Report/Rows/Row3/Total",
                "RoundEnd:XpRank/Next", "RoundEnd:XpRank/Gain",
            };
            Assert(optional.SequenceEqual(expectedOptional),
                $"TB30: exactly the bind points {string.Join(", ", expectedOptional)} must be optional, got [{string.Join(", ", optional)}].");

            HudPrefabSnapshot snapshot = CompleteSnapshot("Scan");
            snapshot.Nodes.RemoveAll(IsScanTotalPlate);
            ExpectPass("TB30", "a Scan prefab without the optional Total and its rules", "Scan", snapshot);
            var withoutTotal = HairlinePrefabHarness((key, prefab) =>
            {
                if (key == HudPrefabContract.Scan)
                    prefab.Nodes.RemoveAll(IsScanTotalPlate);
            }, HudPrefabContract.Keys);
            withoutTotal.Load();
            Assert(withoutTotal.Catalog.IsPrefabComplete(HudTheme.Hairline, "Scan")
                   && withoutTotal.Catalog.IsThemePrefabComplete(HudTheme.Hairline, HudPrefabContract.Keys)
                   && withoutTotal.Warnings.Count == 0,
                $"TB30: the catalog must accept a Scan prefab without Total and its rules with no warning, got [{string.Join(" | ", withoutTotal.Warnings)}].");

            snapshot = CompleteSnapshot("Scan");
            snapshot.Nodes.RemoveAll(node => node.Path == "Node0/Box");
            ExpectOneFailure("TB30", "a Scan prefab without the required Node0/Box", "Scan", snapshot, "Scan: missing Node0/Box");
            var withoutBox = HairlinePrefabHarness((key, prefab) =>
            {
                if (key == HudPrefabContract.Scan)
                    prefab.Nodes.RemoveAll(node => node.Path == "Node0/Box");
            }, HudPrefabContract.Keys);
            withoutBox.Load();
            Assert(!withoutBox.Catalog.IsPrefabComplete(HudTheme.Hairline, "Scan")
                   && !withoutBox.Catalog.IsThemePrefabComplete(HudTheme.Hairline, HudPrefabContract.Keys)
                   && withoutBox.Warnings.Count == 1 && withoutBox.Warnings[0] == "Hairline prefab Scan: missing Node0/Box",
                $"TB30: the catalog must reject a Scan prefab without Node0/Box and with it the Hairline key set, got [{string.Join(" | ", withoutBox.Warnings)}].");

            // An optional point that is there is judged like a required one.
            snapshot = CompleteSnapshot("Scan");
            snapshot.Find("Total").Components.Remove("UnityEngine.CanvasGroup");
            ExpectOneFailure("TB30", "a present Total without its CanvasGroup", "Scan", snapshot, "Scan: Total lacks CanvasGroup");
        }

        // The Scan total plate: the Total and the rules under it.
        private static bool IsScanTotalPlate(HudPrefabNode node) =>
            node.Path == "Total" || node.Path.StartsWith("Total/", StringComparison.Ordinal);

        private static void ExpectPass(string row, string breach, string key, HudPrefabSnapshot snapshot)
        {
            var failures = new List<string>();
            bool passed = HudPrefabContract.Check(key, snapshot, failures);
            Assert(passed && failures.Count == 0, $"{row}: {breach} must pass with no failure, got passed={passed} [{string.Join(" | ", failures)}].");
        }

        // ---------------------------------------------------------------- TB31

        // #1523 P3 moved the card's Header (with its Icon and Title) under HeaderDock. Across a Core/Y4NGZUI version
        // skew neither side may take the other's card: this Core against a pre-P3 card, and a pre-P3 Core's path set
        // against the shipped card, each find the card incomplete (Hairline then stays unavailable), never a throw.
        private static void ContractCardPathSkewIsIncompleteEitherWay()
        {
            ShippedBundleFixture fixture = ShippedBundleFixture.Shipped();
            string address = fixture.Prefabs.Keys.First(path =>
                HudPrefabContract.TryNormalizeKey(System.IO.Path.GetFileNameWithoutExtension(path), out string key)
                && key == HudPrefabContract.ContractCard);
            HudPrefabSnapshot shipped = fixture.Prefabs[address];
            const string dock = HudPrefabContract.ContractCardPath.HeaderDock + "/";

            // A pre-P3 Core's card table: this one without HeaderDock and Frame, the header's paths one level up.
            var missing = new List<string>();
            foreach (HudPrefabBindPoint bindPoint in HudPrefabContract.BindPoints(HudPrefabContract.ContractCard))
            {
                if (bindPoint.Path == HudPrefabContract.ContractCardPath.HeaderDock || bindPoint.Path == HudPrefabContract.ContractCardPath.Frame)
                    continue;
                string old = bindPoint.Path.StartsWith(dock, StringComparison.Ordinal) ? bindPoint.Path.Substring(dock.Length) : bindPoint.Path;
                if (shipped.Find(old) == null)
                    missing.Add(old);
            }
            string[] oldHeader = { "Header", "Header/Icon", "Header/Title" };
            Assert(missing.SequenceEqual(oldHeader),
                $"TB31: a pre-P3 Core must find exactly {string.Join(", ", oldHeader)} missing from the shipped card, got [{string.Join(", ", missing)}].");

            // This Core, a pre-P3 card: the shipped card with HeaderDock gone and its subtree one level up.
            for (int i = shipped.Nodes.Count - 1; i >= 0; i--)
            {
                HudPrefabNode node = shipped.Nodes[i];
                if (node.Path == HudPrefabContract.ContractCardPath.HeaderDock)
                    shipped.Nodes.RemoveAt(i);
                else if (node.Path.StartsWith(dock, StringComparison.Ordinal))
                    shipped.Nodes[i] = Moved(node, node.Path.Substring(dock.Length));
            }
            string[] expected =
            {
                "ContractCard: missing HeaderDock", "ContractCard: missing HeaderDock/Header",
                "ContractCard: missing HeaderDock/Header/Icon", "ContractCard: missing HeaderDock/Header/Title",
            };
            var failures = new List<string>();
            bool passed = true;
            bool threw = false;
            try { passed = HudPrefabContract.Check(HudPrefabContract.ContractCard, shipped, failures); }
            catch (Exception) { threw = true; }
            Assert(!threw && !passed && failures.SequenceEqual(expected),
                $"TB31: this Core must reject a pre-P3 card with exactly [{string.Join(" | ", expected)}], got threw={threw} passed={passed} [{string.Join(" | ", failures)}].");

            var harness = new Harness();
            harness.Source.Manifest = fixture.Manifest;
            foreach (KeyValuePair<string, HudPrefabSnapshot> prefab in fixture.Prefabs)
                harness.Source.Prefabs[prefab.Key] = prefab.Value;
            harness.Load();
            Assert(!harness.Catalog.IsPrefabComplete(HudTheme.Hairline, HudPrefabContract.ContractCard)
                   && !harness.Catalog.IsThemePrefabComplete(HudTheme.Hairline, HudPrefabContract.Keys)
                   && harness.Catalog.IsPrefabComplete(HudTheme.Hairline, HudPrefabContract.Scan),
                "TB31: with a pre-P3 card the catalog must refuse that card, and with it the Hairline key set, while the other shipped prefabs stay complete.");
        }

        // ---------------------------------------------------------------- TB32

        // A mesh part is found by its theme and its address's file stem, any case. A stem the manifest does not list,
        // another theme's part, another kind's stem and a shared-bucket mesh are false without reaching the bundle;
        // the shared row still counts.
        private static void MeshPartsResolveByThemeAndStem()
        {
            var harness = ImmersiveMeshHarness();
            harness.Source.Manifest += Line("Shared", "mesh", MeshAddress("shared", "rim-ring"));
            harness.Load();

            Assert(harness.Catalog.AssetCount == 9 + ImmersiveParts.Length + 1,
                $"TB32: Hairline's 9 assets, {ImmersiveParts.Length} Immersive parts and the shared mesh must all count, got {harness.Catalog.AssetCount}.");
            string summary = harness.Infos.FirstOrDefault() ?? string.Empty;
            Assert(summary.Contains($"immersive {ImmersiveParts.Length}") && summary.Contains("shared 1"),
                $"TB32: the load line must count the Immersive and shared buckets, got '{summary}'.");
            foreach (string part in ImmersiveParts)
            {
                Assert(harness.Catalog.TryGetMesh(HudTheme.Immersive, part, out string mesh)
                       && mesh == FakeThemeSource.MeshPrefix + MeshAddress("immersive", part),
                    $"TB32: Immersive's '{part}' must resolve from its manifest address, got '{mesh}'.");
            }

            Assert(harness.Catalog.TryGetMesh(HudTheme.Immersive, "VITALS-Health-Fill", out string upper)
                   && upper == FakeThemeSource.MeshPrefix + MeshAddress("immersive", "vitals-health-fill"),
                "TB32: mesh names must match case-insensitively against the address's file stem.");

            int loads = harness.Source.MeshLoadCalls;
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Immersive, "vitals-oxygen-fill", out string unlisted) && unlisted == null,
                "TB32: a stem the manifest does not list must be false.");
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Hairline, "vitals-health-fill", out _),
                "TB32: Hairline asking for an Immersive part must miss.");
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Hairline, "frame-panel", out _)
                   && !harness.Catalog.TryGetSprite(HudTheme.Immersive, "vitals-health-fill", out _),
                "TB32: a sprite stem must not be a mesh, nor a mesh stem a sprite.");
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Immersive, "rim-ring", out _)
                   && !harness.Catalog.TryGetMesh(HudTheme.Hairline, "rim-ring", out _)
                   && !harness.Catalog.TryGetMesh(HudTheme.Vanilla, "rim-ring", out _),
                "TB32: a shared-bucket mesh must be counted but never indexed under a theme.");
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Immersive, null, out _), "TB32: a null mesh name must be false.");
            Assert(harness.Source.MeshLoadCalls == loads && harness.Source.SpriteLoadCalls == 0 && harness.Warnings.Count == 0,
                "TB32: every miss above must be false without reaching the bundle or logging.");
        }

        // ---------------------------------------------------------------- TB33

        private static void MeshPartsLoadOnceAndMissesAreCached()
        {
            string stat = MeshAddress("immersive", "vitals-static");
            string broken = MeshAddress("immersive", "utility-outline");
            var harness = ImmersiveMeshHarness();
            harness.Source.Broken.Add(broken);
            harness.Load();

            harness.Catalog.TryGetMesh(HudTheme.Immersive, "vitals-static", out _);
            harness.Catalog.TryGetMesh(HudTheme.Immersive, "vitals-static", out _);
            Assert(FakeThemeSource.CountOf(harness.Source.MeshLoads, stat) == 1, "TB33: two TryGetMesh calls must load the mesh once.");

            bool first = harness.Catalog.TryGetMesh(HudTheme.Immersive, "utility-outline", out string missed);
            bool second = harness.Catalog.TryGetMesh(HudTheme.Immersive, "utility-outline", out _);
            Assert(!first && !second && missed == null && FakeThemeSource.CountOf(harness.Source.MeshLoads, broken) == 1,
                "TB33: a mesh that does not load must be false, cached and never retried.");
            Assert(harness.Warnings.Count == 1 && harness.Warnings[0].Contains(broken),
                $"TB33: a cached mesh miss must be one warning naming its address, got [{string.Join(" | ", harness.Warnings)}].");

            harness.Catalog.Unload();
            Assert(!harness.Catalog.TryGetMesh(HudTheme.Immersive, "vitals-static", out _),
                "TB33: a cached mesh must be forgotten by Unload.");
            harness.Load();
            Assert(harness.Catalog.TryGetMesh(HudTheme.Immersive, "vitals-static", out _)
                   && FakeThemeSource.CountOf(harness.Source.MeshLoads, stat) == 2,
                "TB33: a reload must start from empty caches and load the mesh again.");
        }

        // ---------------------------------------------------------------- TB34

        // HasMeshes is the Immersive gate: every named part must load and pass the source's content check, each part is
        // checked once per bundle load, and a part the bundle lacks (an older bundle) fails quietly.
        private static void HasMeshesNeedsEveryPartToPassItsContentCheck()
        {
            var good = ImmersiveMeshHarness();
            good.Load();
            Assert(good.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts) && good.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts),
                "TB34: every part present and passing must have the meshes, call after call.");
            Assert(good.Source.MeshLoadCalls == ImmersiveParts.Length && good.Source.MeshCheckCalls == ImmersiveParts.Length
                   && good.Warnings.Count == 0,
                $"TB34: two calls must load and check each part once with no warning, got {good.Source.MeshLoadCalls} loads and {good.Source.MeshCheckCalls} checks.");
            Assert(!good.Catalog.HasMeshes(HudTheme.Hairline, ImmersiveParts) && !good.Catalog.HasMeshes(HudTheme.Vanilla, ImmersiveParts),
                "TB34: another theme must not have Immersive's parts.");
            string[] withNewPart = ImmersiveParts.Concat(new[] { "vitals-oxygen-fill" }).ToArray();
            Assert(!good.Catalog.HasMeshes(HudTheme.Immersive, withNewPart) && good.Warnings.Count == 0,
                "TB34: a part the bundle does not list must fail the set without a warning, as an older bundle does.");
            bool threw = false;
            try { good.Catalog.HasMeshes(HudTheme.Immersive, null); }
            catch (ArgumentNullException) { threw = true; }
            Assert(threw, "TB34: a null part list must throw ArgumentNullException.");

            string failing = MeshAddress("immersive", "vitals-stamina-rest");
            var bad = ImmersiveMeshHarness();
            bad.Source.MeshFailures[failing] = "vertex 4 has band 3";
            bad.Load();
            bool firstVerdict = bad.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts);
            bool secondVerdict = bad.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts);
            Assert(!firstVerdict && !secondVerdict, "TB34: one part failing the content check must fail the whole set.");
            Assert(FakeThemeSource.CountOf(bad.Source.MeshChecks, failing) == 1,
                "TB34: a failing verdict must be cached, not checked again.");
            Assert(bad.Warnings.Count == 1 && bad.Warnings[0].Contains(failing) && bad.Warnings[0].Contains("vertex 4 has band 3"),
                $"TB34: a failing part must be one warning naming its address and the reason, got [{string.Join(" | ", bad.Warnings)}].");
            bad.Catalog.Unload();
            bad.Load();
            Assert(!bad.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts) && FakeThemeSource.CountOf(bad.Source.MeshChecks, failing) == 2,
                "TB34: a reload must judge each part again.");

            var unloadable = ImmersiveMeshHarness();
            unloadable.Source.Broken.Add(MeshAddress("immersive", "vitals-health-fill"));
            unloadable.Load();
            Assert(!unloadable.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts)
                   && unloadable.Source.MeshCheckCalls == 0 && unloadable.Warnings.Count == 1,
                $"TB34: a part that does not load must fail the set with its one load warning and never reach the content check, got [{string.Join(" | ", unloadable.Warnings)}].");
        }

        // ---------------------------------------------------------------- TB35

        private static void BuildRulesNameEachThemesFontAndMinimumSprites()
        {
            string Sorted(IEnumerable<string> names) => string.Join(", ", names.OrderBy(name => name, StringComparer.Ordinal));
            string[] frameAndMeter = HairlineSprites.Where(name => name != "bracket-corner").ToArray();

            Assert(UiThemesBuildRules.NeedsFont("Hairline"), "TB35: Hairline must need its primary font, so losing it fails the build.");
            Assert(UiThemesBuildRules.NeedsSprites("Hairline"), "TB35: Hairline must need its sprites folder, so losing it fails the build.");
            string hairline = Sorted(UiThemesBuildRules.MinimumSprites("Hairline"));
            Assert(hairline == Sorted(HairlineSprites), $"TB35: Hairline's minimum sprites must be its seven contract sprites, got [{hairline}].");

            Assert(!UiThemesBuildRules.NeedsFont("Immersive"), "TB35: Immersive must need no primary font.");
            Assert(UiThemesBuildRules.NeedsSprites("Immersive"), "TB35: Immersive must import its sprites folder, so its sprite sheet ships.");
            string immersive = Sorted(UiThemesBuildRules.MinimumSprites("Immersive"));
            Assert(immersive == "hud-sprites",
                $"TB35: Immersive's minimum sprites must be exactly hud-sprites, none of the frame and meter sprites, got [{immersive}].");

            Assert(UiThemesBuildRules.NeedsFont("Moonlight"),
                "TB35: a theme folder the rules do not name must need a primary font, so a new theme cannot ship without one.");
            Assert(UiThemesBuildRules.NeedsSprites("Moonlight"),
                "TB35: a theme folder the rules do not name must need its sprites folder, so a new theme cannot ship without one.");
            string moonlight = Sorted(UiThemesBuildRules.MinimumSprites("Moonlight"));
            Assert(moonlight == Sorted(frameAndMeter),
                $"TB35: a theme folder the rules do not name must need the six frame and meter sprites, got [{moonlight}].");

            Assert(!UiThemesBuildRules.NeedsFont(UiThemesBuildRules.SharedTheme),
                "TB35: Shared holds the fallback fonts and the manifest, never a primary font.");
            Assert(!UiThemesBuildRules.NeedsSprites(UiThemesBuildRules.SharedTheme), "TB35: Shared must never need sprites.");
        }

        // ---------------------------------------------------------------- TB36

        // One rule breach at a time against a part that otherwise passes: unreadable, colours missing or short, UV
        // channel 1 missing or short, and a uv2.y that is not exactly band 0, 1, 2 or 3.
        private static void MeshContentRuleRejectsEachBreach()
        {
            float[] bands = { 0f, 1f, 2f, 3f };
            string good = ThemeMeshContent.Failure(true, 4, 4, bands, y => y);
            Assert(good == null, $"TB36: a readable part with a colour and a band 0, 1, 2 or 3 per vertex must pass, got '{good}'.");
            Assert(ThemeMeshContent.Failure(false, 4, 4, bands, y => y) != null, "TB36: an unreadable part must fail.");
            Assert(ThemeMeshContent.Failure(true, 4, 0, bands, y => y) != null, "TB36: a part without colours must fail.");
            Assert(ThemeMeshContent.Failure(true, 4, 3, bands, y => y) != null, "TB36: a part with fewer colours than vertices must fail.");
            Assert(ThemeMeshContent.Failure(true, 4, 4, new[] { 0f, 1f, 2f }, y => y) != null,
                "TB36: a part with fewer UV channel 1 values than vertices must fail.");
            Assert(ThemeMeshContent.Failure(true, 4, 4, (float[])null, y => y) != null, "TB36: a part without UV channel 1 must fail.");
            foreach (float band in new[] { 4f, 1.5f, 0.5f, 2.5f, -1f })
            {
                Assert(ThemeMeshContent.Failure(true, 4, 4, new[] { 0f, 1f, band, 2f }, y => y) != null,
                    $"TB36: a vertex on band {band} must fail; only 0, 1, 2 and 3 are drawn.");
            }
        }

        // ---------------------------------------------------------------- TB37

        // Immersive's sprite sheet is found by its theme and stem alone, and is forgotten by Unload. The shipped fixture
        // must list it; a bundle baked without the sheet fails here.
        private static void ImmersiveSpriteSheetResolvesUnderImmersiveAndShips()
        {
            string sheet = Sprite("immersive", "hud-sprites");
            string row = Line("Immersive", "sprite", sheet);
            var harness = ImmersiveMeshHarness();
            harness.Source.Manifest += row;
            harness.Load();

            Assert(harness.Catalog.TryGetSprite(HudTheme.Immersive, "hud-sprites", out string sprite)
                   && sprite == FakeThemeSource.SpritePrefix + sheet,
                $"TB37: Immersive's 'hud-sprites' must resolve from its manifest address, got '{sprite}'.");
            Assert(!harness.Catalog.TryGetSprite(HudTheme.Hairline, "hud-sprites", out _),
                "TB37: Hairline asking for Immersive's sprite sheet must miss.");

            harness.Catalog.Unload();
            Assert(!harness.Catalog.TryGetSprite(HudTheme.Immersive, "hud-sprites", out _)
                   && !harness.Catalog.TryGetSprite(HudTheme.Hairline, "hud-sprites", out _),
                "TB37: every lookup must be false after Unload, the cached hit included.");

            string[] manifestLines = ShippedBundleFixture.Shipped().Manifest.Split('\n');
            Assert(Array.IndexOf(manifestLines, row.TrimEnd('\n')) >= 0,
                $"TB37: the shipped fixture's manifest must list Immersive's sprite sheet at {sheet}; bake the bundle with the sheet and regenerate the fixture.");
        }

        // ---------------------------------------------------------------- TB41

        // The small warning triangle gates nothing else: a bundle without it still passes every other Immersive part, so
        // the vitals' lines and every other mesh surface keep drawing. TB42 holds the part's own set failing and the
        // shipped fixture listing it.
        private static void SmallWarningTriangleGatesNoOtherPart()
        {
            const string mark = "warning-small-triangle";
            var without = ImmersiveMeshHarness();
            without.Source.Manifest = without.Source.Manifest.Replace(Line("Immersive", "mesh", MeshAddress("immersive", mark)), string.Empty);
            without.Load();
            Assert(without.Catalog.HasMeshes(HudTheme.Immersive, ImmersiveParts.Where(part => part != mark).ToArray()),
                $"TB41: a bundle without '{mark}' must still pass every other Immersive part.");
        }

        // ---------------------------------------------------------------- TB42

        // The failed contract row's triangle is a part of its own: the shipped bundle carries it, and a bundle without it still holds the
        // contract card's eight parts while the triangle's set fails, so the card never waits on it.
        private static void ContractFailedMarkShipsApartFromTheCardsParts()
        {
            const string mark = "warning-small-triangle";
            string[] cardParts = ImmersiveParts.Where(part => part.StartsWith("contract-", StringComparison.Ordinal)).ToArray();
            string row = Line("Immersive", "mesh", MeshAddress("immersive", mark)).TrimEnd('\n');
            string[] manifestLines = ShippedBundleFixture.Shipped().Manifest.Split('\n');
            Assert(Array.IndexOf(manifestLines, row) >= 0,
                $"TB42: the shipped fixture's manifest must list Immersive's '{mark}' mesh at {MeshAddress("immersive", mark)}; bake the bundle with the part and regenerate the fixture.");
            Assert(ImmersiveParts.Contains(mark) && cardParts.Length == 8 && !cardParts.Contains(mark),
                $"TB42: '{mark}' must be one of Immersive's parts and none of the contract card's eight, got {cardParts.Length} contract parts.");

            var older = new Harness();
            older.Source.Manifest = Text(FullLines())
                                    + string.Concat(ImmersiveParts.Where(part => part != mark).Select(part => Line("Immersive", "mesh", MeshAddress("immersive", part))));
            older.Load();
            Assert(older.Catalog.HasMeshes(HudTheme.Immersive, cardParts) && !older.Catalog.HasMeshes(HudTheme.Immersive, new[] { mark })
                   && older.Warnings.Count == 0,
                $"TB42: a bundle without '{mark}' must still pass the contract card's eight parts and fail the triangle's own set, with no warning, got [{string.Join(" | ", older.Warnings)}].");
        }

        private static HudPrefabNode Moved(HudPrefabNode node, string path)
        {
            var moved = new HudPrefabNode(path)
            {
                FontName = node.FontName, FillMethod = node.FillMethod, FillOrigin = node.FillOrigin, IgnoreLayout = node.IgnoreLayout,
                IgnoreParentGroups = node.IgnoreParentGroups, HasController = node.HasController, Parameters = node.Parameters,
            };
            moved.Components.AddRange(node.Components);
            return moved;
        }

        private static HudPrefabNode AddNode(HudPrefabSnapshot snapshot, string path, params string[] components)
        {
            var node = new HudPrefabNode(path);
            node.Components.AddRange(components);
            snapshot.Nodes.Add(node);
            return node;
        }

        // ---------------------------------------------------------------- manifest helpers

        private static string StaticFont(string theme) => $"{Root}{theme}/fonts/{theme}face sdf.asset";

        private static string SourceFont(string theme) => $"{Root}{theme}/fonts/{theme}face.ttf";

        private static string Sprite(string theme, string name) => $"{Root}{theme}/sprites/{name}.png";

        private static string Fallback(string family) => $"{Root}shared/fonts/{family} sdf.asset";

        private static string PrefabAddress(string theme, string key) => $"{Root}{theme}/prefabs/{key.ToLowerInvariant()}.prefab";

        private static string MeshAddress(string theme, string name) => $"{Root}{theme}/mesh/{name}.asset";

        /// <summary>A texture and an animator controller (#1523 authoring kinds) the catalog counts and ignores; the controller's stem equals a prefab key.</summary>
        private static string AuthoringKindLines() =>
            Line("hairline", "texture", $"{Root}hairline/textures/compass-tape.png")
            + Line("hairline", "animator", $"{Root}hairline/animators/vitals.controller");

        /// <summary>
        /// The manifest and bundle for FullLines() plus Hairline's prefabs for <paramref name="keys"/> (the three
        /// Group1Keys by default), each complete unless <paramref name="breach"/> edits its snapshot first.
        /// </summary>
        private static Harness HairlinePrefabHarness(Action<string, HudPrefabSnapshot> breach = null, IEnumerable<string> keys = null)
        {
            var harness = new Harness();
            string manifest = Text(FullLines());
            foreach (string key in keys ?? Group1Keys)
            {
                string address = PrefabAddress("hairline", key);
                HudPrefabSnapshot snapshot = CompleteSnapshot(key);
                breach?.Invoke(key, snapshot);
                harness.Source.Prefabs[address] = snapshot;
                manifest += Line("hairline", "prefab", address);
            }

            harness.Source.Manifest = manifest + AuthoringKindLines();
            return harness;
        }

        /// <summary>The contract manifest (FullLines) plus Immersive's mesh parts, each an address the fake bundle holds and passes.</summary>
        private static Harness ImmersiveMeshHarness()
        {
            var harness = new Harness();
            harness.Source.Manifest = Text(FullLines())
                                      + string.Concat(ImmersiveParts.Select(part => Line("Immersive", "mesh", MeshAddress("immersive", part))));
            return harness;
        }

        /// <summary>A snapshot that satisfies every rule for <paramref name="key"/>, built from the contract's own bind points.</summary>
        private static HudPrefabSnapshot CompleteSnapshot(string key)
        {
            var snapshot = new HudPrefabSnapshot { HasAnimator = true, HasController = true, Parameters = new List<HudPrefabParameter>() };
            foreach (HudPrefabBindPoint bindPoint in HudPrefabContract.BindPoints(key))
            {
                var node = new HudPrefabNode(bindPoint.Path) { FillMethod = bindPoint.FillMethod, FillOrigin = bindPoint.FillOrigin };
                node.Components.AddRange(bindPoint.Components);
                if (bindPoint.Path == string.Empty)
                    node.Components.Add("UnityEngine.Animator");
                if (bindPoint.Components.Contains("TMPro.TextMeshProUGUI"))
                    node.FontName = "IBMPlexMono-Light SDF";
                if (bindPoint.RequiresIgnoreLayout)
                    node.IgnoreLayout = true;
                if (bindPoint.RequiresIgnoreParentGroups)
                    node.IgnoreParentGroups = true;
                snapshot.Nodes.Add(node);
            }

            foreach (HudPrefabParameter parameter in HudPrefabContract.RequiredParameters(key))
                snapshot.Parameters.Add(new HudPrefabParameter(parameter.Name, parameter.Type));

            // Each pooled root's Animator is listed in its bind point row; give it a controller with its own parameter list.
            foreach (HudPrefabPooledRoot pooledRoot in HudPrefabContract.PooledRoots(key))
            {
                HudPrefabNode node = snapshot.Find(pooledRoot.Path);
                node.HasController = true;
                node.Parameters = new List<HudPrefabParameter>();
                foreach (HudPrefabParameter parameter in pooledRoot.Parameters)
                    node.Parameters.Add(new HudPrefabParameter(parameter.Name, parameter.Type));
            }

            return snapshot;
        }

        private static string Line(string theme, string kind, string address) => $"{theme}\t{kind}\t{address}\n";

        private static string Text(IEnumerable<string> lines) => string.Concat(lines);

        /// <summary>The contract manifest: Hairline's static font, source font and 7 sprites (9 lines).</summary>
        private static List<string> FullLines()
        {
            var lines = new List<string>();
            AddTheme(lines, "hairline", HairlineSprites);
            return lines;
        }

        private static void AddTheme(List<string> lines, string theme, string[] sprites)
        {
            lines.Add(Line(theme, "font-static", StaticFont(theme)));
            lines.Add(Line(theme, "font-source", SourceFont(theme)));
            foreach (string sprite in sprites)
                lines.Add(Line(theme, "sprite", Sprite(theme, sprite)));
        }

        private static string[] AttachedTo(FakeThemeSource source, string font)
        {
            foreach (KeyValuePair<string, string[]> attach in source.Attached)
            {
                if (attach.Key == font)
                    return attach.Value;
            }

            return new string[0];
        }

        /// <summary>One catalog over one fake bundle, with its warning and info lines captured.</summary>
        private sealed class Harness
        {
            internal readonly FakeThemeSource Source = new FakeThemeSource();
            internal readonly List<string> Warnings = new List<string>();
            internal readonly List<string> Infos = new List<string>();
            internal readonly UiThemeAssetCatalog<string, string, string, string> Catalog;

            internal Harness()
            {
                Catalog = new UiThemeAssetCatalog<string, string, string, string>(Warnings.Add, Infos.Add);
            }

            internal int OpenCalls { get; private set; }

            internal int RefusedOpens { get; private set; }

            internal void Load(bool fileExists = true) =>
                Catalog.Load(BundlePath, path => fileExists && path == BundlePath, Open);

            /// <summary>Like <c>AssetBundle.LoadFromFile</c>: a bundle that is still open cannot be opened again.</summary>
            private IUiThemeAssetSource<string, string, string, string> Open(string path)
            {
                if (Source.IsOpen)
                {
                    RefusedOpens++;
                    return null;
                }

                OpenCalls++;
                Source.IsOpen = true;
                return Source;
            }
        }
    }
}
