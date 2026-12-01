using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1614 (S2): run the stock-column composer and text ownership transitions without Unity.
    /// Harmony ordering, cursor-tip preservation and rendered appearance still need game verification.
    /// </summary>
    internal static class StockControlTipsRows
    {
        private const string PlayerMenu = "Player Menu: [P]";
        private const string HoldHack = "Hold hack: [F]";
        private const string EmoteMenu = "Emote Menu : [`]\nRandom Emote : [M]";

        internal static void Run(Action<bool, string> assert)
        {
            OnlyStockUsesTheVanillaColumn(assert);
            StockCompositionKeepsProducerOrder(assert);
            ProviderUsesOnlyStockText(assert);
            VanillaRewriteRestoresOneProviderLine(assert);
            PlacementRespectsStockBoundaries(assert);
            RemovalRepacksInDesiredOrder(assert);
            DirectWritersBackOffUntilVanillaUpdates(assert);
            BackedOffRemovalDoesNotRepack(assert);
            ExistingStockHeadIsNotOwned(assert);
            ArrayChangesAndNullForgetWithoutWriting(assert);
            ReleaseAndForgetRespectOtherWriters(assert);
            ClearanceAppliesOnlyToShownStockLines(assert);
            ClearanceShiftsOnlyBelowTheReservation(assert);
            FullColumnSuffixPreservesTheBase(assert);
            OverflowUsesTheLastFill(assert);
            ForceChangeTextDoesNotCauseBackOff(assert);
            PayloadCartRestoresOnlyOurLostText(assert);
            ForeignProducerTextIsNotOwned(assert);
            ANewStockDuplicateRemovesOurCopy(assert);
            SlotZeroWritersDoNotCauseBackOff(assert);
            CartRelocationReclaimsAndDeduplicates(assert);
            ReclaimedSuffixPreservesItsBase(assert);
            ReleaseReclaimsWithoutAnotherSync(assert);
            ForeignSuffixTailSurvivesRemoval(assert);
            ForeignFillTailLosesOnlyItsSeparator(assert);
            MultilineForeignPresencePreventsOwnership(assert);
            MultilineForeignCopyRemovesOurCopy(assert);
            BackedOffRemovalKeepsOtherLinesInTheSlot(assert);
            ChangedBaseReanchorsTheOwnedSuffix(assert);
            PrependedBaseReanchorsTheOwnedFill(assert);
            WholeSlotRewriteReaddsTheProducer(assert);
            ReanchoredFillStillUsesNormalPlacement(assert);
            RemovedBaseConvertsOwnedSuffixToFill(assert);
            RemovedBasePreservesSuffixTail(assert);
        }

        private static void OnlyStockUsesTheVanillaColumn(Action<bool, string> assert)
        {
            assert(PromptPresentationPolicy.UsesStockColumn(HudSurfaceOwner.Stock),
                "ST1: the Stock owner must use vanilla's own column.");
            assert(!PromptPresentationPolicy.UsesStockColumn(HudSurfaceOwner.Y4ngzUi),
                "ST1: the Y4ngzUi owner must not use the stock producer column.");
            assert(!PromptPresentationPolicy.UsesStockColumn(HudSurfaceOwner.ThirdParty("OtherControlTipsHud")),
                "ST1: a ThirdParty owner must not use the stock producer column.");
        }

        private static void StockCompositionKeepsProducerOrder(Action<bool, string> assert)
        {
            const string persistentFirst = "  Hold hack: [F]  ";
            const string persistentSecond = "Activate tablet: [G]";
            const string tablet = "Inspect tablet: [V]";
            const string camera = "Exit camera: [Q]";
            const string cursor = "Open door: [E]";
            const string external = "Spectate: [R]";
            const string raw = "Drop : [G]";
            int playerMenuCalls = 0;
            var composer = new PromptComposer(10, text => text?.Trim(), _ => false, text => "rewritten " + text);
            var input = new PromptCompositionInput
            {
                Owner = HudSurfaceOwner.Stock,
                Cursor = cursor,
                External = new List<TextMeshProUGUI> { new TextMeshProUGUI { text = external } },
                Raw = new[] { new TextMeshProUGUI { text = raw } },
                Persistent = new Dictionary<string, string>
                {
                    ["second-key"] = persistentFirst,
                    ["first-key"] = persistentSecond,
                    ["duplicate"] = persistentFirst,
                    ["blank"] = " \t "
                },
                PlayerMenu = () =>
                {
                    playerMenuCalls++;
                    return PlayerMenu;
                },
                PostKeys = new List<string> { "tablet", "camera" },
                PostBlocks = new Dictionary<string, string[]>
                {
                    ["camera"] = new[] { camera, persistentSecond, camera },
                    ["tablet"] = new[] { tablet, PlayerMenu, string.Empty }
                }
            };
            var rows = new string[10];
            Array.Fill(rows, "stale overlay row");
            int count = composer.ComposeStockColumn(in input, rows);
            assert(count == 5,
                "ST2: stock composition must keep exactly five distinct non-blank producer lines.");
            assert(rows[0] == persistentFirst && rows[1] == persistentSecond,
                "ST2: persistent values must retain dictionary enumeration order and authored whitespace.");
            assert(rows[2] == PlayerMenu && playerMenuCalls == 1,
                "ST2: the player-menu provider must run once after the persistent lines.");
            assert(rows[3] == tablet && rows[4] == camera,
                "ST2: post blocks must follow PostKeys order rather than dictionary order, without duplicate producer lines.");
            assert(Array.IndexOf(rows, cursor) < 0,
                "ST2: cursor text must never enter the stock producer composition.");
            assert(Array.IndexOf(rows, external) < 0,
                "ST2: external source text must never enter the stock producer composition.");
            assert(Array.IndexOf(rows, raw) < 0 && Array.IndexOf(rows, "rewritten " + raw) < 0,
                "ST2: raw control tips must never enter or be rewritten into the stock producer composition.");
            assert(AllEmpty(rows, count),
                "ST2: stock composition must clear every unused output slot.");

            input.Owner = HudSurfaceOwner.Y4ngzUi;
            Array.Fill(rows, "stale stock row");
            count = composer.ComposeStockColumn(in input, rows);
            assert(count == 0 && AllEmpty(rows, 0),
                "ST2: Y4ngzUi ownership must return zero stock rows and clear the complete output buffer.");
            assert(playerMenuCalls == 1,
                "ST2: Y4ngzUi stock composition must not invoke the player-menu provider.");

            input.Owner = HudSurfaceOwner.ThirdParty("OtherControlTipsHud");
            Array.Fill(rows, "stale stock row");
            count = composer.ComposeStockColumn(in input, rows);
            assert(count == 0 && AllEmpty(rows, 0),
                "ST2: ThirdParty ownership must return zero stock rows and clear the complete output buffer.");
            assert(playerMenuCalls == 1,
                "ST2: ThirdParty stock composition must not invoke the player-menu provider.");
        }

        private static void ProviderUsesOnlyStockText(Action<bool, string> assert)
        {
            int playerMenuCalls = 0;
            var composer = new PromptComposer(4, text => text?.Trim(), _ => false, text => text);
            var input = new PromptCompositionInput
            {
                Owner = HudSurfaceOwner.Stock,
                PlayerMenu = () =>
                {
                    playerMenuCalls++;
                    return PlayerMenu;
                }
            };
            var rows = new string[4];
            Array.Fill(rows, "stale overlay row");
            int overlayCount = composer.Compose(in input, rows, out bool availableAction);
            assert(overlayCount == 0 && AllEmpty(rows, 0),
                "ST3: a Stock player-menu provider must produce no overlay rows and erase stale overlay text.");
            assert(!availableAction && playerMenuCalls == 0,
                "ST3: the Stock overlay must neither report an action nor invoke the player-menu provider.");
            int stockCount = composer.ComposeStockColumn(in input, rows);
            assert(stockCount == 1 && rows[0] == PlayerMenu && playerMenuCalls == 1,
                "ST3: the same provider must produce its line once through stock composition.");

            var lines = new TextMeshProUGUI[3];
            var fonts = new TMP_FontAsset[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                fonts[i] = new TMP_FontAsset();
                lines[i] = new TextMeshProUGUI
                {
                    text = i == 0 ? "Drop : [G]" : string.Empty,
                    enabled = i % 2 == 0,
                    fontSize = 19f + i,
                    font = fonts[i],
                    fontStyle = (FontStyles)(i + 1),
                    color = new Color(0.1f * i, 0.2f * i, 0.3f * i, 0.4f + 0.1f * i),
                    rotationZ = -3f - i
                };
            }
            var stock = new PromptStockTipLines(lines.Length);
            bool written = stock.Sync(lines, rows, stockCount, true);
            assert(written && lines[1].text == PlayerMenu && lines[0].text == "Drop : [G]",
                "ST3: the provider must occupy stock slot 1 without changing vanilla's line 0.");
            AssertStockAppearance(lines, fonts, "Sync", assert);
            bool released = stock.Release(lines);
            assert(released && lines[1].text == string.Empty && lines[0].text == "Drop : [G]",
                "ST3: release must remove the provider text without clearing vanilla's line 0.");
            AssertStockAppearance(lines, fonts, "Release", assert);
        }

        private static void VanillaRewriteRestoresOneProviderLine(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            bool written = stock.Sync(lines, desired, desired.Length, true);
            assert(written && lines[1].text == PlayerMenu,
                "ST4: the player-menu provider must initially append in stock slot 1.");
            assert(lines[0].text == "Drop : [G]",
                "ST4: initial placement must preserve vanilla's drop line.");

            // #1614 (S2): ChangeControlTip(0, ..., clearAllOther: true) replaces the head and clears the column.
            lines[0].text = "Use : [E]";
            for (int i = 1; i < lines.Length; i++)
                lines[i].text = string.Empty;
            written = stock.Sync(lines, desired, desired.Length, true);
            assert(written && lines[1].text == PlayerMenu && !stock.BackedOff,
                "ST4: a vanilla tip rewrite must restore the provider in slot 1 without backing off.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST4: the next unchanged sync must write no text.");
            assert(CountText(lines, PlayerMenu) == 1 && stock.OwnedCount == 1,
                "ST4: vanilla rewrites and steady syncs must leave exactly one owned player-menu line.");
            assert(stock.Sync(lines, desired, 0, false) && lines[1].text == string.Empty,
                "ST4: desiredCount zero must clear the provider even when its old value remains in the input buffer.");
            assert(lines[0].text == "Use : [E]" && stock.OwnedCount == 0,
                "ST4: producer removal must retain vanilla's new head and release ownership.");
        }

        private static void PlacementRespectsStockBoundaries(Action<bool, string> assert)
        {
            var desired = new[] { PlayerMenu, HoldHack };
            TextMeshProUGUI[] empty = Lines("", "", "");
            var stock = new PromptStockTipLines(empty.Length);
            assert(stock.Sync(empty, desired, 1, true) && empty[1].text == PlayerMenu,
                "ST5: an all-empty stock column must begin producer placement at slot 1.");
            assert(empty[0].text == string.Empty && stock.OwnedCount == 1,
                "ST5: an empty slot 0 must never be written or owned.");

            TextMeshProUGUI[] gaps = Lines("Drop : [G]", "", "Scan : [RMB]", "", "");
            stock = new PromptStockTipLines(gaps.Length);
            assert(stock.Sync(gaps, desired, desired.Length, true) && gaps[3].text == PlayerMenu && gaps[4].text == HoldHack,
                "ST5: two producers must append in desired order after the last non-blank stock line.");
            assert(gaps[1].text == string.Empty && gaps[2].text == "Scan : [RMB]",
                "ST5: placement must neither fill an earlier hole nor overwrite stock text.");
            assert(!stock.Sync(gaps, desired, desired.Length, false),
                "ST5: already-present producers must remain write-free even when the column is now full.");

            TextMeshProUGUI[] blanks = Lines(" \t ", null, "\r\n", "");
            stock = new PromptStockTipLines(blanks.Length);
            assert(stock.Sync(blanks, desired, desired.Length, true) && blanks[1].text == PlayerMenu && blanks[2].text == "\r\n" + HoldHack,
                "ST5: null and whitespace text must count as blank slots and remain verbatim before the fill.");
            assert(blanks[0].text == " \t ",
                "ST5: even whitespace in slot 0 must remain untouched.");
            assert(stock.Release(blanks) && blanks[1].text == null && blanks[2].text == "\r\n",
                "ST5: release must restore even null and whitespace bases exactly.");

            TextMeshProUGUI[] missing = Lines("Drop : [G]", "", "", "");
            missing[1] = null;
            stock = new PromptStockTipLines(missing.Length);
            assert(stock.Sync(missing, desired, desired.Length, true) && missing[2].text == PlayerMenu && missing[3].text == HoldHack,
                "ST5: placement must skip null text objects without losing desired order.");

            TextMeshProUGUI[] limited = Lines("Drop : [G]", "", "", "outside capacity");
            stock = new PromptStockTipLines(2);
            assert(stock.Sync(limited, desired, desired.Length, true) && limited[1].text == PlayerMenu + "\n" + HoldHack && stock.OwnedCount == 1,
                "ST5: capacity must bound placement, with overflow sharing the last tracked fill.");
            assert(!stock.Sync(limited, desired, desired.Length, false),
                "ST5: overflow in the last tracked slot must remain write-free in steady state.");
            assert(limited[2].text == string.Empty && limited[3].text == "outside capacity",
                "ST5: slots at or above capacity must never be written.");

            TextMeshProUGUI[] duplicates = Lines("Drop : [G]", "", "", "");
            stock = new PromptStockTipLines(duplicates.Length);
            var repeated = new[] { PlayerMenu, PlayerMenu, null, " \t ", HoldHack, HoldHack, "player menu: [P]" };
            assert(stock.Sync(duplicates, repeated, repeated.Length, true)
                && duplicates[1].text == PlayerMenu && duplicates[2].text == HoldHack && duplicates[3].text == "player menu: [P]",
                "ST5: placement must skip blank and exact duplicate desired lines while preserving ordinally distinct text.");
            assert(stock.OwnedCount == 3,
                "ST5: repeated desired values must not claim extra slots.");
        }

        private static void RemovalRepacksInDesiredOrder(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "");
            var stock = new PromptStockTipLines(lines.Length);
            var desired = new[] { PlayerMenu, HoldHack };
            stock.Sync(lines, desired, desired.Length, true);
            assert(lines[1].text == PlayerMenu && lines[2].text == HoldHack,
                "ST5: the initial producer block must follow desired order.");
            desired[0] = HoldHack;
            assert(stock.Sync(lines, desired, 1, false) && lines[1].text == HoldHack && lines[2].text == string.Empty,
                "ST5: removing the first producer must repack the survivor into its slot without a gap.");
            assert(stock.OwnedCount == 1 && lines[0].text == "Drop : [G]",
                "ST5: repacking must retain exactly the survivor's ownership and preserve the stock head.");
        }

        private static void DirectWritersBackOffUntilVanillaUpdates(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "");
            var desired = new[] { PlayerMenu, HoldHack };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = string.Empty;
                lines[2].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
            }
            assert(!stock.Sync(lines, desired, desired.Length, false) && stock.BackedOff,
                "ST5: later non-vanilla syncs must remain backed off and write-free.");
            assert(lines[1].text == string.Empty && lines[2].text == string.Empty && lines[3].text == string.Empty,
                "ST5: sustained clearing must leave the contextual column blank once backed off.");

            lines[0].text = "Scan : [RMB]";
            lines[1].text = string.Empty;
            assert(stock.Sync(lines, desired, desired.Length, true) && !stock.BackedOff,
                "ST5: the next vanilla update must end back-off and resume producer placement.");
            assert(lines[1].text == PlayerMenu && lines[2].text == HoldHack && stock.OwnedCount == 2,
                "ST5: vanilla recovery must re-add both producers in order.");
        }

        private static void BackedOffRemovalDoesNotRepack(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "", "");
            var desired = new[] { PlayerMenu, HoldHack, "Exit tablet: [V]" };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
            }
            var remaining = new[] { PlayerMenu, "Exit tablet: [V]" };
            assert(stock.Sync(lines, remaining, remaining.Length, false) && stock.BackedOff,
                "ST5: producer removal must still clear intact owned text during back-off.");
            assert(lines[1].text == string.Empty && lines[2].text == string.Empty && lines[3].text == "Exit tablet: [V]" && stock.OwnedCount == 1,
                "ST5: backed-off removal must not repack the surviving producer or restore the missing one.");
            assert(stock.Release(lines) && lines[3].text == string.Empty && !stock.BackedOff && stock.OwnedCount == 0,
                "ST5: release must clear intact survivors and end back-off.");
            assert(!stock.Release(lines) && lines[0].text == "Drop : [G]",
                "ST5: repeated release must be write-free and leave stock text alone.");
        }

        private static void ExistingStockHeadIsNotOwned(Action<bool, string> assert)
        {
            var desired = new[] { PlayerMenu };

            TextMeshProUGUI[] head = Lines(PlayerMenu, "", "");
            var stock = new PromptStockTipLines(head.Length);
            assert(!stock.Sync(head, desired, desired.Length, true) && stock.OwnedCount == 0,
                "ST5: an identical slot-0 line must prevent a duplicate without becoming owned.");
            assert(!stock.Release(head) && head[0].text == PlayerMenu && head[1].text == string.Empty,
                "ST5: release must never clear the matching stock head.");
        }

        private static void ArrayChangesAndNullForgetWithoutWriting(Action<bool, string> assert)
        {
            TextMeshProUGUI[] oldLines = Lines("Drop : [G]", "", "");
            TextMeshProUGUI[] newLines = Lines("Scan : [RMB]", "", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(oldLines.Length);
            stock.Sync(oldLines, desired, desired.Length, true);
            desired[0] = HoldHack;
            assert(stock.Sync(newLines, desired, desired.Length, false) && newLines[1].text == HoldHack && !stock.BackedOff,
                "ST5: a new stock array must start fresh ownership without back-off.");
            assert(oldLines[0].text == "Drop : [G]" && oldLines[1].text == PlayerMenu,
                "ST5: switching arrays must never clear or rewrite the old array.");
            newLines[1].text = "Push cart : [E]";
            stock.Sync(newLines, desired, desired.Length, false);
            assert(!stock.Sync(null, desired, desired.Length, false) && stock.OwnedCount == 0 && !stock.BackedOff,
                "ST5: a null stock array must forget ownership and end back-off without writing.");
            assert(newLines[1].text == "Push cart : [E]" && oldLines[1].text == PlayerMenu,
                "ST5: null-array hand-back must leave both previous columns unchanged.");

            stock.Sync(oldLines, desired, desired.Length, true);
            assert(oldLines[2].text == HoldHack && stock.OwnedCount == 1,
                "ST5: returning to a forgotten array must append after its now-unowned existing text.");
            assert(!stock.Sync(null, desired, desired.Length, false) && oldLines[2].text == HoldHack && stock.OwnedCount == 0,
                "ST5: losing an intact array must forget its owned slot without clearing its text.");
            assert(!stock.Sync(oldLines, desired, 0, false) && oldLines[2].text == HoldHack,
                "ST5: an empty desired set must not reclaim or clear a slot forgotten by a null array.");
        }

        private static void ReleaseAndForgetRespectOtherWriters(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "other mod");
            var desired = new[] { PlayerMenu, HoldHack };
            var stock = new PromptStockTipLines(3);
            stock.Sync(lines, desired, desired.Length, true);
            lines[1].text = "Push cart : [E]";
            assert(stock.Release(lines) && lines[2].text == string.Empty,
                "ST5: release must clear a still-intact owned line.");
            assert(lines[0].text == "Drop : [G]" && lines[1].text == "Push cart : [E]" && lines[3].text == "other mod",
                "ST5: release must preserve slot 0, an overwritten owned slot and every unowned slot.");
            assert(stock.OwnedCount == 0 && !stock.BackedOff,
                "ST5: release must forget every ownership record and end back-off.");

            lines = Lines("Drop : [G]", "", "", "");
            stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
            }
            assert(stock.BackedOff && stock.OwnedCount == 1,
                "ST5: losing one producer must retain ownership of another intact producer during back-off.");
            stock.Forget();
            assert(stock.OwnedCount == 0 && !stock.BackedOff && lines[2].text == HoldHack,
                "ST5: Forget must drop ownership and back-off without writing intact producer text.");
            assert(!stock.Release(lines) && lines[2].text == HoldHack,
                "ST5: release after Forget must leave the former producer untouched.");
        }

        private static void ClearanceAppliesOnlyToShownStockLines(Action<bool, string> assert)
        {
            assert(PromptStockColumnPolicy.Applies(HudSurfaceOwner.Stock, VanillaTooltipType.Vanilla, HudTheme.Vanilla),
                "ST6: the Stock owner's tilted Vanilla column must clear the contract card.");
            assert(PromptStockColumnPolicy.Applies(HudSurfaceOwner.Stock, VanillaTooltipType.Straightened, HudTheme.Vanilla),
                "ST6: the Stock owner's Straightened column must clear the contract card.");
            assert(!PromptStockColumnPolicy.Applies(HudSurfaceOwner.Stock, VanillaTooltipType.Minimal, HudTheme.Vanilla),
                "ST6: Minimal hides the stock lines and places its own labels, so the stock column must not move.");
            assert(PromptStockColumnPolicy.Applies(HudSurfaceOwner.Stock, VanillaTooltipType.Minimal, HudTheme.Hairline),
                "ST6: under another theme a saved Minimal does not apply, so the shown Stock column must clear the card.");
            VanillaTooltipType[] types = { VanillaTooltipType.Vanilla, VanillaTooltipType.Straightened, VanillaTooltipType.Minimal };
            for (int i = 0; i < types.Length; i++)
            {
                assert(!PromptStockColumnPolicy.Applies(HudSurfaceOwner.Y4ngzUi, types[i], HudTheme.Vanilla),
                    $"ST6: the Y4ngzUi owner must keep the stock lines authored under {types[i]}.");
                assert(!PromptStockColumnPolicy.Applies(HudSurfaceOwner.ThirdParty("OtherControlTipsHud"), types[i], HudTheme.Vanilla),
                    $"ST6: a ThirdParty owner must keep the stock lines authored under {types[i]}.");
            }
        }

        private static void ClearanceShiftsOnlyBelowTheReservation(Action<bool, string> assert)
        {
            const float columnTop = 147f;
            const float units = 0.5f;
            assert(PromptStockColumnPolicy.LocalShift(0f, columnTop, units) == 0f,
                "ST7: without a reservation (no card) the column must stay authored.");
            assert(PromptStockColumnPolicy.LocalShift(100f, columnTop, units) == 0f
                && PromptStockColumnPolicy.LocalShift(columnTop, columnTop, units) == 0f,
                "ST7: a reservation at or above the column's top must not move it.");
            assert(Math.Abs(PromptStockColumnPolicy.LocalShift(400f, columnTop, units) - 126.5f) < 0.0001f,
                "ST7: a 400-unit reservation over a 147-unit column top must move it 253 reference units (126.5 local).");
            float[] unusable = { float.NaN, float.PositiveInfinity, -1f };
            for (int i = 0; i < unusable.Length; i++)
            {
                float bad = unusable[i];
                assert(PromptStockColumnPolicy.LocalShift(bad, columnTop, units) == 0f,
                    $"ST7: a reservation of {bad} must not move the column.");
                assert(PromptStockColumnPolicy.LocalShift(400f, bad, units) == 0f,
                    $"ST7: a measured column top of {bad} must not move the column.");
                assert(PromptStockColumnPolicy.LocalShift(400f, columnTop, bad) == 0f,
                    $"ST7: {bad} local units per reference unit must not move the column.");
            }

            assert(Math.Abs(PromptStockColumnPolicy.ColumnTop1080(1080f - 147f, 1080f) - columnTop) < 0.001f
                && Math.Abs(PromptStockColumnPolicy.ColumnTop1080(1440f - 196f, 1440f) - columnTop) < 0.001f,
                "ST7: the same screen fraction must give the same reference column top at 1080p and 1440p.");
            assert(PromptStockColumnPolicy.LocalShift(400f, PromptStockColumnPolicy.ColumnTop1080(900f, 0f), units) == 0f,
                "ST7: a zero-height screen must not move the column.");
            assert(PromptStockColumnPolicy.LocalUnitsPer1080(1080f, 0f) == 0f
                && PromptStockColumnPolicy.LocalUnitsPer1080(1080f, -2.6f) == 0f,
                "ST7: a degenerate or flipped parent projection must not move the column.");
            assert(Math.Abs(PromptStockColumnPolicy.LocalUnitsPer1080(1440f, 2f) - PromptStockColumnPolicy.LocalUnitsPer1080(1080f, 1.5f)) < 0.0001f,
                "ST7: parent units per reference unit must not depend on the screen height for the same screen fraction.");
        }

        private static void FullColumnSuffixPreservesTheBase(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Walk : [W/A/S/D]", "Sprint: [Shift]", "Scan : [RMB]", EmoteMenu);
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            assert(stock.Sync(lines, desired, desired.Length, true),
                "ST8: a full column must append producer text.");
            assert(lines[3].text == EmoteMenu + "\n" + PlayerMenu,
                "ST8: the producer must follow both TooManyEmotes lines in slot 3.");
            assert(lines[0].text == "Walk : [W/A/S/D]",
                "ST8: suffix placement must preserve slot 0.");
            assert(lines[1].text == "Sprint: [Shift]",
                "ST8: suffix placement must preserve slot 1.");
            assert(lines[2].text == "Scan : [RMB]",
                "ST8: suffix placement must preserve slot 2.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST8: an unchanged suffix must write nothing.");
            assert(stock.Sync(lines, desired, 0, false),
                "ST8: removing the producer must remove its suffix.");
            assert(lines[3].text == EmoteMenu,
                "ST8: suffix removal must restore the exact TooManyEmotes text.");
            stock.Sync(lines, desired, desired.Length, true);
            assert(stock.Release(lines),
                "ST8: Release must remove an intact suffix.");
            assert(lines[3].text == EmoteMenu,
                "ST8: Release must restore a suffixed slot's exact Base.");
        }

        private static void OverflowUsesTheLastFill(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("A", "B", "C", "");
            var desired = new[] { "P1", "P2" };
            var stock = new PromptStockTipLines(lines.Length);
            assert(stock.Sync(lines, desired, desired.Length, true),
                "ST8: two producers must fit in the one remaining slot.");
            assert(lines[3].text == "P1\nP2",
                "ST8: overflow must follow the last fill without a leading newline.");
            assert(stock.OwnedCount == 1,
                "ST8: a multi-line fill must own one slot, not one slot per producer.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST8: an unchanged multi-line fill must write nothing.");
        }

        private static void ForceChangeTextDoesNotCauseBackOff(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Walk : [W/A/S/D]", "Sprint: [Shift]", "Scan : [RMB]", EmoteMenu);
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 1; frame <= 5; frame++)
            {
                lines[3].text = EmoteMenu;
                assert(stock.Sync(lines, desired, desired.Length, false),
                    $"ST8: ForceChangeText frame {frame} must restore the suffix in the same Sync.");
                assert(lines[3].text == EmoteMenu + "\n" + PlayerMenu,
                    $"ST8: ForceChangeText frame {frame} must end with the suffix intact.");
                assert(!stock.BackedOff,
                    $"ST8: ForceChangeText frame {frame} must not cause back-off.");
            }
        }

        private static void PayloadCartRestoresOnlyOurLostText(Action<bool, string> assert)
        {
            for (int run = 0; run < 2; run++)
            {
                TextMeshProUGUI[] lines = Lines("Push cart : [E]", "", "", "");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                assert(lines[1].text == PlayerMenu,
                    "ST8: the cart snapshot must start with our slot-1 fill.");
                for (int frame = 1; frame <= 10; frame++)
                {
                    for (int i = 1; i < lines.Length; i++)
                        lines[i].text = string.Empty;
                    bool wrote = stock.Sync(lines, desired, desired.Length, false);
                    assert(wrote == (frame < 8),
                        $"ST8: cart frame {frame} must stop additions at the eighth consecutive disturbance.");
                    assert(stock.BackedOff == (frame >= 8),
                        $"ST8: cart frame {frame} must back off only from the eighth disturbed frame onward.");
                    assert(lines[1].text == (frame < 8 ? PlayerMenu : string.Empty),
                        $"ST8: cart frame {frame} must leave slot 1 blank once backed off.");
                    assert(lines[2].text == string.Empty,
                        $"ST8: cart frame {frame} must leave slot 2 blank.");
                    assert(lines[3].text == string.Empty,
                        $"ST8: cart frame {frame} must leave slot 3 blank.");
                }
                lines[1].text = PlayerMenu;
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST8: restoring our cart snapshot must reclaim it without a write.");
                assert(stock.OwnedCount == 1,
                    "ST8: our restored cart snapshot must regain one ownership record.");
                assert(stock.BackedOff,
                    "ST8: snapshot restoration must not end back-off.");
                if (run == 0)
                {
                    assert(stock.Sync(lines, desired, 0, false),
                        "ST8: a removed producer must clear its restored snapshot while backed off.");
                    assert(stock.BackedOff,
                        "ST8: producer removal alone must leave back-off active.");
                }
                else
                {
                    assert(stock.Release(lines),
                        "ST8: Release must clear our reclaimed cart snapshot.");
                    assert(!stock.BackedOff,
                        "ST8: Release must forget back-off.");
                }
                assert(lines[1].text == string.Empty,
                    "ST8: removing or releasing the reclaimed cart snapshot must leave no stale producer.");
                assert(stock.OwnedCount == 0,
                    "ST8: removing or releasing the reclaimed cart snapshot must drop its record.");
                assert(lines[0].text == "Push cart : [E]",
                    "ST8: cart cleanup must never write slot 0.");
            }
        }

        private static void ForeignProducerTextIsNotOwned(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", PlayerMenu, "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            assert(!stock.Sync(lines, desired, desired.Length, true),
                "ST8: foreign identical producer text must prevent a duplicate without writing.");
            assert(stock.OwnedCount == 0,
                "ST8: foreign identical text must never acquire an ownership record.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST8: removing a producer must not clear someone else's identical text.");
            assert(lines[2].text == PlayerMenu,
                "ST8: foreign identical text must survive producer removal.");
        }

        private static void ANewStockDuplicateRemovesOurCopy(Action<bool, string> assert)
        {
            // Slot 0 and an ordinary foreign slot must both win over our own copy.
            foreach (int foreignSlot in new[] { 0, 2 })
            {
                TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                lines[foreignSlot].text = PlayerMenu;
                assert(stock.Sync(lines, desired, desired.Length, true),
                    $"ST8: a new foreign copy in slot {foreignSlot} must remove our duplicate.");
                assert(lines[1].text == string.Empty,
                    "ST8: our duplicate must be cleared when another slot gains the same text.");
                assert(lines[foreignSlot].text == PlayerMenu,
                    $"ST8: duplicate removal must preserve foreign slot {foreignSlot}.");
                assert(CountText(lines, PlayerMenu) == 1,
                    "ST8: producer text must appear exactly once after a foreign copy arrives.");
                assert(stock.OwnedCount == 0,
                    "ST8: duplicate removal must not transfer ownership to the foreign copy.");
            }
        }

        private static void SlotZeroWritersDoNotCauseBackOff(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop : [G]", "", "", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 1; frame <= 20; frame++)
            {
                string head = "CCTV view " + frame;
                lines[0].text = head;
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    $"ST8: slot-0-only writer frame {frame} must not trigger any ledger write.");
                assert(!stock.BackedOff,
                    $"ST8: slot-0-only writer frame {frame} must never cause back-off.");
                assert(lines[0].text == head,
                    $"ST8: slot-0-only writer frame {frame} must retain its own text.");
                assert(lines[1].text == PlayerMenu,
                    $"ST8: slot-0-only writer frame {frame} must leave our fill intact.");
            }
        }

        private static void CartRelocationReclaimsAndDeduplicates(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop", "Use", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            assert(lines[2].text == PlayerMenu,
                "ST9a: the producer must initially follow Use in slot 2.");
            var snapshot = new[] { lines[0].text, lines[1].text, lines[2].text };
            for (int frame = 1; frame <= 8; frame++)
            {
                lines[1].text = string.Empty;
                lines[2].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
                if (frame == 1)
                    snapshot[1] = lines[1].text; // The cart also snapshots the relocated producer.
            }
            assert(stock.BackedOff,
                "ST9a: sustained cart clearing must back off after relocation.");
            for (int i = 0; i < lines.Length; i++)
                lines[i].text = snapshot[i];
            assert(stock.Sync(lines, desired, desired.Length, false),
                "ST9a: reclaiming both cart snapshots must remove the later duplicate.");
            assert(CountLine(lines, PlayerMenu) == 1,
                "ST9a: restored copies must collapse to one producer line.");
            assert(lines[1].text == PlayerMenu,
                "ST9a: the earlier reclaimed slot must retain the producer.");
            assert(lines[2].text == string.Empty,
                "ST9a: the later reclaimed slot must restore its blank Base.");
            assert(lines[0].text == "Drop",
                "ST9a: reclaiming duplicate snapshots must preserve the stock head.");
            assert(stock.BackedOff,
                "ST9a: reclaiming snapshots must not end back-off.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST9g: a settled relocated producer must require no second write.");
            assert(stock.Sync(lines, desired, 0, false),
                "ST9a: removing the desired producer must clear the remaining reclaimed copy.");
            assert(CountLine(lines, PlayerMenu) == 0,
                "ST9a: producer removal must leave no restored producer line.");
            assert(lines[1].text == string.Empty,
                "ST9a: the relocated producer must restore its recorded blank Base, not resurrect the cart's lost Use.");
            assert(lines[2].text == string.Empty,
                "ST9a: the original producer slot must remain at its recorded blank Base.");
            assert(lines[0].text == "Drop",
                "ST9a: removing reclaimed copies must preserve Drop.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST9g: removed cart copies must require no second write.");
        }

        private static void ReclaimedSuffixPreservesItsBase(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop", "Use");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            string snapshot = lines[1].text;
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = "Use";
                stock.Sync(lines, desired, desired.Length, false);
            }
            lines[1].text = snapshot;
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST9a: a restored suffix must be reclaimed without writing.");
            assert(stock.Sync(lines, desired, 0, false),
                "ST9a: removing a reclaimed suffix must write its Base back.");
            assert(lines[1].text == "Use",
                "ST9a: a suffix record must preserve its own nonblank Use Base.");
            assert(lines[0].text == "Drop",
                "ST9a: reclaimed suffix removal must preserve Drop.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST9g: a removed reclaimed suffix must require no second write.");
        }

        private static void ReleaseReclaimsWithoutAnotherSync(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
            }
            assert(stock.BackedOff,
                "ST9b: the release fixture must reach back-off before snapshot restoration.");
            lines[1].text = PlayerMenu;
            assert(stock.Release(lines),
                "ST9b: Release must reclaim and remove a restored snapshot without an intervening Sync.");
            assert(lines[1].text == string.Empty,
                "ST9b: direct Release after restoration must leave no stale producer.");
            assert(stock.OwnedCount == 0,
                "ST9b: direct Release after restoration must forget ownership.");
            assert(!stock.BackedOff,
                "ST9b: direct Release after restoration must forget back-off.");
            assert(lines[0].text == "Drop",
                "ST9b: direct Release after restoration must preserve slot 0.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST9g: a released restored snapshot must require no subsequent write.");
        }

        private static void ForeignSuffixTailSurvivesRemoval(Action<bool, string> assert)
        {
            for (int release = 0; release < 2; release++)
            {
                TextMeshProUGUI[] lines = Lines("A", "B", "C", "D");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                lines[3].text = "D\n" + PlayerMenu + "\nQ";
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST9c: adopting a foreign suffix tail must not rewrite intact producer text.");
                assert(CountLine(lines, PlayerMenu) == 1,
                    "ST9c: foreign suffix extension must leave exactly one producer.");
                assert(!stock.BackedOff,
                    "ST9c: a foreign tail must not trigger back-off.");
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST9g: an unchanged foreign suffix tail must require no second write.");
                bool wrote = release == 0 ? stock.Sync(lines, desired, 0, false) : stock.Release(lines);
                assert(wrote,
                    "ST9c: producer removal or Release must remove the owned suffix.");
                assert(lines[3].text == "D\nQ",
                    "ST9c: suffix removal must preserve the foreign Base and Tail.");
                assert(!stock.Sync(lines, desired, 0, false),
                    "ST9g: a removed suffix with a foreign tail must require no second write.");
            }
        }

        private static void ForeignFillTailLosesOnlyItsSeparator(Action<bool, string> assert)
        {
            for (int release = 0; release < 2; release++)
            {
                TextMeshProUGUI[] lines = Lines("A", "");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                lines[1].text = PlayerMenu + "\nQ";
                bool wrote = release == 0 ? stock.Sync(lines, desired, 0, false) : stock.Release(lines);
                assert(wrote,
                    "ST9d: removing or releasing a fill must remove the producer before its foreign tail.");
                assert(lines[1].text == "Q",
                    "ST9d: a foreign tail must lose its separator when a blank-Base fill is removed.");
                assert(lines[0].text == "A",
                    "ST9d: fill removal must preserve slot 0.");
                assert(!stock.Sync(lines, desired, 0, false),
                    "ST9g: a removed fill with a foreign tail must require no second write.");
            }
        }

        private static void MultilineForeignPresencePreventsOwnership(Action<bool, string> assert)
        {
            foreach (int foreignSlot in new[] { 0, 2 })
            {
                TextMeshProUGUI[] lines = Lines("Drop", "", "");
                string foreign = (foreignSlot == 0 ? "Drop" : "Emote") + "\n" + PlayerMenu;
                lines[foreignSlot].text = foreign;
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                assert(!stock.Sync(lines, desired, desired.Length, true),
                    $"ST9e: a producer line inside foreign slot {foreignSlot} must prevent a write.");
                assert(stock.OwnedCount == 0,
                    "ST9e: multiline foreign presence must not grant ownership.");
                assert(CountLine(lines, PlayerMenu) == 1,
                    "ST9e: multiline foreign presence must leave exactly one producer line.");
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST9g: unchanged multiline foreign presence must require no second write.");
                assert(!stock.Sync(lines, desired, 0, false),
                    "ST9e: producer removal must not erase a foreign multiline slot.");
                assert(lines[foreignSlot].text == foreign,
                    "ST9e: foreign multiline text must survive producer removal verbatim.");
            }
        }

        private static void MultilineForeignCopyRemovesOurCopy(Action<bool, string> assert)
        {
            foreach (int foreignSlot in new[] { 0, 2 })
            {
                TextMeshProUGUI[] lines = Lines("Drop", "", "");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                string foreign = (foreignSlot == 0 ? "Drop" : "Emote") + "\n" + PlayerMenu;
                lines[foreignSlot].text = foreign;
                assert(stock.Sync(lines, desired, desired.Length, false),
                    $"ST9e: a new producer line inside foreign slot {foreignSlot} must remove our copy.");
                assert(lines[1].text == string.Empty,
                    "ST9e: multiline foreign presence must remove the owned duplicate.");
                assert(lines[foreignSlot].text == foreign,
                    "ST9e: removing our copy must leave the foreign multiline copy untouched.");
                assert(CountLine(lines, PlayerMenu) == 1,
                    "ST9e: a newly arrived multiline foreign copy must leave exactly one producer.");
                assert(stock.OwnedCount == 0,
                    "ST9e: duplicate removal must not acquire ownership of foreign multiline text.");
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST9g: a removed multiline duplicate must require no second write.");
            }
        }

        private static void BackedOffRemovalKeepsOtherLinesInTheSlot(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("Drop", "", "");
            var desired = new[] { "P", "Q", "R" };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            assert(lines[1].text == "P",
                "ST9f: the first producer must occupy the first fill slot.");
            assert(lines[2].text == "Q\nR",
                "ST9f: overflow must put the remaining producers in the last fill.");
            for (int frame = 0; frame < 8; frame++)
            {
                lines[1].text = string.Empty;
                stock.Sync(lines, desired, desired.Length, false);
            }
            assert(stock.BackedOff,
                "ST9f: disturbing only the first fill must eventually back off.");
            var remaining = new[] { "P", "R" };
            assert(stock.Sync(lines, remaining, remaining.Length, false),
                "ST9f: removing one line of an intact backed-off fill must write.");
            assert(lines[2].text == "R",
                "ST9f: per-line filtering must retain R when Q leaves the same slot.");
            assert(lines[1].text == string.Empty,
                "ST9f: partial removal must not re-add the missing producer.");
            assert(stock.BackedOff,
                "ST9f: partial removal must not end back-off.");
            assert(lines[0].text == "Drop",
                "ST9f: partial removal must preserve the stock head.");
            assert(!stock.Sync(lines, remaining, remaining.Length, false),
                "ST9g: a partially filtered backed-off fill must require no second write.");
        }

        private static void ChangedBaseReanchorsTheOwnedSuffix(Action<bool, string> assert)
        {
            for (int release = 0; release < 3; release++)
            {
                TextMeshProUGUI[] lines = Lines("A", "B");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                assert(lines[1].text == "B\n" + PlayerMenu,
                    "ST10a: a full column must initially append the producer to B.");
                lines[1].text = "B\n" + PlayerMenu + "\nQ";
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST10a: adding the foreign tail must not rewrite the producer.");
                lines[1].text = "C\n" + PlayerMenu + "\nQ";
                if (release < 2)
                {
                    assert(!stock.Sync(lines, desired, desired.Length, false),
                        "ST10a: changing only the Base must re-anchor without writing.");
                    assert(!stock.BackedOff,
                        "ST10a: re-anchoring a suffix must not back off.");
                    assert(stock.OwnedCount == 1,
                        "ST10a: the re-anchored suffix must remain owned.");
                    assert(lines[1].text == "C\n" + PlayerMenu + "\nQ",
                        "ST10a: re-anchoring must leave the current foreign text intact.");
                    assert(!stock.Sync(lines, desired, desired.Length, false),
                        "ST10a: a settled re-anchored suffix must require no second write.");
                }
                bool wrote = release == 0 ? stock.Sync(lines, desired, 0, false) : stock.Release(lines);
                assert(wrote,
                    "ST10a: removal or Release must remove the re-anchored suffix, even without another Sync.");
                assert(lines[1].text == "C\nQ",
                    "ST10a: removal must retain the current Base and foreign Tail.");
                assert(stock.OwnedCount == 0,
                    "ST10a: removing the re-anchored suffix must release ownership.");
                assert(lines[0].text == "A",
                    "ST10a: re-anchoring and removal must not touch slot 0.");
                assert(!stock.Sync(lines, desired, 0, false),
                    "ST10a: a removed re-anchored suffix must require no second write.");
            }
        }

        private static void PrependedBaseReanchorsTheOwnedFill(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("A", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            assert(lines[1].text == PlayerMenu,
                "ST10b: the producer must initially fill the blank slot.");
            lines[1].text = "X\n" + PlayerMenu;
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10b: prepending a Base must convert the fill to a suffix without writing.");
            assert(!stock.BackedOff,
                "ST10b: re-anchoring a fill must not back off.");
            assert(stock.OwnedCount == 1,
                "ST10b: a re-anchored fill must remain owned.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10b: a settled re-anchored fill must require no second write.");
            assert(stock.Sync(lines, desired, 0, false),
                "ST10b: removing the producer must remove the converted suffix.");
            assert(lines[1].text == "X",
                "ST10b: converted-fill removal must not leave a trailing newline.");
            assert(lines[0].text == "A",
                "ST10b: re-anchoring a fill must preserve slot 0.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST10b: a removed re-anchored fill must require no second write.");
        }

        private static void WholeSlotRewriteReaddsTheProducer(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("A", "B");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            lines[1].text = "Emote Menu : [`]";
            assert(stock.Sync(lines, desired, desired.Length, true),
                "ST10c: a whole-slot rewrite must lose the old record and re-add the producer.");
            assert(lines[1].text == "Emote Menu : [`]\n" + PlayerMenu,
                "ST10c: the re-added producer must follow the replacement Base.");
            assert(CountLine(lines, PlayerMenu) == 1,
                "ST10c: a whole-slot rewrite must leave exactly one producer line.");
            assert(stock.OwnedCount == 1,
                "ST10c: the re-added suffix must be owned.");
            assert(!stock.BackedOff,
                "ST10c: a vanilla whole-slot rewrite must not back off.");
            assert(lines[0].text == "A",
                "ST10c: a whole-slot rewrite must preserve slot 0.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10c: a settled whole-slot rewrite must require no second write.");
        }

        private static void ReanchoredFillStillUsesNormalPlacement(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("A", "", "");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            lines[1].text = "X\n" + PlayerMenu;
            assert(stock.Sync(lines, desired, desired.Length, false),
                "ST10d: a re-anchored producer must still repack into the blank after the new stock Base.");
            assert(lines[1].text == "X",
                "ST10d: repacking must preserve the new Base without a trailing newline.");
            assert(lines[2].text == PlayerMenu,
                "ST10d: the producer must move into the next blank slot.");
            assert(stock.OwnedCount == 1,
                "ST10d: the repacked producer must remain owned once.");
            assert(!stock.BackedOff,
                "ST10d: re-anchoring and normal repacking must not back off.");
            assert(lines[0].text == "A",
                "ST10d: normal repacking must preserve slot 0.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10d: a settled repacked producer must require no second write.");
        }

        private static void RemovedBaseConvertsOwnedSuffixToFill(Action<bool, string> assert)
        {
            TextMeshProUGUI[] lines = Lines("A", "B");
            var desired = new[] { PlayerMenu };
            var stock = new PromptStockTipLines(lines.Length);
            stock.Sync(lines, desired, desired.Length, true);
            assert(lines[1].text == "B\n" + PlayerMenu,
                "ST10e: a full column must initially append the producer to B.");
            lines[1].text = PlayerMenu;
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10e: removing the Base and separator must re-anchor the producer without writing.");
            assert(stock.OwnedCount == 1,
                "ST10e: a suffix converted to a fill must remain owned.");
            assert(!stock.BackedOff,
                "ST10e: removing the Base and separator must not back off.");
            assert(lines[1].text == PlayerMenu,
                "ST10e: converting a suffix to a fill must preserve its current text.");
            assert(!stock.Sync(lines, desired, desired.Length, false),
                "ST10e: a settled converted fill must require no second write.");
            assert(stock.Sync(lines, desired, 0, false),
                "ST10e: removing the producer must clear the converted fill.");
            assert(lines[1].text == "",
                "ST10e: converted-fill removal must leave the slot empty.");
            assert(stock.OwnedCount == 0,
                "ST10e: removing the converted fill must release ownership.");
            assert(lines[0].text == "A",
                "ST10e: converting and removing a suffix must preserve slot 0.");
            assert(!stock.Sync(lines, desired, 0, false),
                "ST10e: a removed converted fill must require no second write.");
        }

        private static void RemovedBasePreservesSuffixTail(Action<bool, string> assert)
        {
            for (int release = 0; release < 3; release++)
            {
                TextMeshProUGUI[] lines = Lines("A", "B");
                var desired = new[] { PlayerMenu };
                var stock = new PromptStockTipLines(lines.Length);
                stock.Sync(lines, desired, desired.Length, true);
                assert(lines[1].text == "B\n" + PlayerMenu,
                    "ST10f: a full column must initially append the producer to B.");
                lines[1].text = "B\n" + PlayerMenu + "\nQ";
                assert(!stock.Sync(lines, desired, desired.Length, false),
                    "ST10f: adding a foreign Tail must not rewrite the producer.");
                lines[1].text = PlayerMenu + "\nQ";
                if (release < 2)
                {
                    assert(!stock.Sync(lines, desired, desired.Length, false),
                        "ST10f: removing the Base and separator must re-anchor without writing.");
                    assert(stock.OwnedCount == 1,
                        "ST10f: the converted fill must retain ownership before its foreign Tail.");
                    assert(!stock.BackedOff,
                        "ST10f: converting a suffix with a foreign Tail must not back off.");
                    assert(lines[1].text == PlayerMenu + "\nQ",
                        "ST10f: re-anchoring must preserve both the producer and its foreign Tail.");
                    assert(!stock.Sync(lines, desired, desired.Length, false),
                        "ST10f: a settled converted fill with a Tail must require no second write.");
                }
                bool wrote = release == 0 ? stock.Sync(lines, desired, 0, false) : stock.Release(lines);
                assert(wrote,
                    "ST10f: removal or Release must remove the converted fill, even without another Sync.");
                assert(lines[1].text == "Q",
                    "ST10f: removing the converted fill must preserve the foreign Tail without its separator.");
                assert(stock.OwnedCount == 0,
                    "ST10f: removing the converted fill must release ownership.");
                assert(lines[0].text == "A",
                    "ST10f: converting a suffix with a Tail must preserve slot 0.");
                assert(!stock.Sync(lines, desired, 0, false),
                    "ST10f: a removed converted fill with a Tail must require no second write.");
            }
        }

        private static void AssertStockAppearance(TextMeshProUGUI[] lines, object[] fonts, string operation,
            Action<bool, string> assert)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                assert(lines[i].enabled == (i % 2 == 0),
                    $"ST3: {operation} must preserve stock slot {i}'s enabled state.");
                assert(lines[i].fontSize == 19f + i,
                    $"ST3: {operation} must preserve stock slot {i}'s font size.");
                assert(ReferenceEquals(lines[i].font, fonts[i]),
                    $"ST3: {operation} must preserve stock slot {i}'s font.");
                assert(lines[i].fontStyle == (FontStyles)(i + 1),
                    $"ST3: {operation} must preserve stock slot {i}'s font style.");
                Color color = lines[i].color;
                assert(color.r == 0.1f * i && color.g == 0.2f * i && color.b == 0.3f * i && color.a == 0.4f + 0.1f * i,
                    $"ST3: {operation} must preserve stock slot {i}'s color.");
                assert(lines[i].rotationZ == -3f - i,
                    $"ST3: {operation} must preserve stock slot {i}'s rotation.");
            }
        }

        internal static TextMeshProUGUI[] Lines(params string[] texts)
        {
            var lines = new TextMeshProUGUI[texts.Length];
            for (int i = 0; i < texts.Length; i++)
                lines[i] = new TextMeshProUGUI { text = texts[i] };
            return lines;
        }

        private static bool AllEmpty(string[] rows, int start)
        {
            for (int i = start; i < rows.Length; i++)
            {
                if (rows[i] != string.Empty)
                    return false;
            }
            return true;
        }

        private static int CountLine(TextMeshProUGUI[] lines, string text)
        {
            int count = 0;
            foreach (TextMeshProUGUI line in lines)
            {
                if (line == null || line.text == null)
                    continue;
                foreach (string part in line.text.Split('\n'))
                {
                    if (string.Equals(part, text, StringComparison.Ordinal))
                        count++;
                }
            }
            return count;
        }

        private static int CountText(TextMeshProUGUI[] lines, string text)
        {
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && string.Equals(lines[i].text, text, StringComparison.Ordinal))
                    count++;
            }
            return count;
        }
    }
}
