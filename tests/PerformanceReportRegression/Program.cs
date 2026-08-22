using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace PerformanceReportRegression
{
    internal static class Program
    {
        private static int Main()
        {
            PreservesQuietPlayerGap();
            ExpandsForLargePlayerIndex();
            IgnoresInvalidPlayerIndex();
            FormatsVanillaNotesHeader();
            UsesOneForwardOnlyEndgameAnimatorPass();
            OwnsTheXpPopupEntranceAndExitFade();
            AcceptsExternalPlayerNoteContributions();
            DecoratesNoteLinesWithCrossPluginXpAmounts();
            KeepsTheShortenedNoteCatalogInBudget();
            KeepsItemSalesPercentagesWideEnough();
            VerifiesEventDrivenUiThemeOwnership();
            KeepsLedgerLayoutTunableInOnePlace();
            ColorsLedgerValuesByTheirEffectOnTheQuota();
            RendersNotesAtTheLargerSizeWithASafeBullet();
            KeepsEveryBorrowedReportSurfaceRestorable();
            ReadsAsOneFamilyOfCellsInsideTheVanillaPanel();
            Console.WriteLine("Performance report regression tests passed.");
            return 0;
        }

        // The endgame clip is held at speed 0 for the whole XP hold window, so the
        // level box can only animate in or out through a fade we drive ourselves.
        private static void OwnsTheXpPopupEntranceAndExitFade()
        {
            string root = FindRepositoryRoot();
            string reportUi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractPerformanceReportUi.cs"));

            Assert(reportUi.Contains("EnsureXpPopupFadeGroup(hud)", StringComparison.Ordinal),
                "XP popup must own a CanvasGroup it can fade.");
            Assert(reportUi.Contains("if (group == _xpPopupFadeGroup)", StringComparison.Ordinal),
                "The owned fade must be excluded from the XP visibility gate, or the entrance never arms.");
            Assert(reportUi.Contains("RestoreXpPopupFadeGroup();", StringComparison.Ordinal),
                "The owned fade must be handed back so a killed sequence cannot hide the box forever.");

            int pause = reportUi.IndexOf("PauseXpPopupAnimatorAtValueStart(hud, plan);", StringComparison.Ordinal);
            int fadeIn = reportUi.IndexOf("yield return FadeXpPopup(hud, 0f, 1f);", StringComparison.Ordinal);
            Assert(pause >= 0 && fadeIn > pause,
                "The entrance fade must run after the animator is frozen, or the held clip overwrites it.");

            int fadeOut = reportUi.IndexOf("yield return FadeXpPopup(hud, _xpPopupFadeGroup", StringComparison.Ordinal);
            int exitAnimator = reportUi.IndexOf("yield return PlayXpPopupExitAnimator(hud, plan);", StringComparison.Ordinal);
            Assert(fadeOut >= 0 && exitAnimator > fadeOut,
                "The exit fade must finish before the endgame animator is released to close.");
        }

        // Sibling plugins put employee facts in the Notes column instead of drawing
        // their own overlay onto the report canvas.
        private static void AcceptsExternalPlayerNoteContributions()
        {
            string root = FindRepositoryRoot();
            string roundStats = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));

            Assert(roundStats.Contains("AddExternalNoteCandidates(candidates, stats, ref order);", StringComparison.Ordinal),
                "Contributed notes must be offered as note candidates.");
            Assert(roundStats.Contains("NoteCategory.EmployeeRecord", StringComparison.Ordinal),
                "Contributed notes need their own category so they cannot evict contract facts.");
            Assert(roundStats.Contains("MaximumExternalNotePriority", StringComparison.Ordinal),
                "Contributed note priority must be clamped below the built-in fact tiers.");
            Assert(roundStats.Contains("PerformanceReportNoteContributions.Clear(reason);", StringComparison.Ordinal),
                "Contributed notes must not leak across rounds.");

            PerformanceReportNoteContributions.Clear();
            Assert(PerformanceReportNoteContributions.ForPlayer(0).Count == 0, "Cleared contributions should be empty.");
            PerformanceReportNoteContributions.Contribute(0, 60, "* Defused two live bombs during the operation.");
            PerformanceReportNoteContributions.Contribute(-1, 60, "* Rejected.");
            PerformanceReportNoteContributions.Contribute(0, 60, "   ");
            Assert(PerformanceReportNoteContributions.ForPlayer(0).Count == 1,
                "Only well-formed contributions for a real player slot should be kept.");
            Assert(PerformanceReportNoteContributions.ForPlayer(3).Count == 0,
                "Contributions must not bleed into other player slots.");
            PerformanceReportNoteContributions.Clear();
        }

        // #470. Upgrades tells the report what an action was worth; the report appends
        // " (+N XP)" to the line it was already going to write. The seam must be inert
        // when nobody registers, and must never invent a line of its own.
        private static void DecoratesNoteLinesWithCrossPluginXpAmounts()
        {
            PerformanceReportXpAmounts.Clear();
            Assert(PerformanceReportXpAmounts.IsEmpty,
                "A cleared sink must report itself empty.");

            const string scrapLine = "* Delivered $402 in scrap.";
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered),
                    scrapLine),
                "With no amounts recorded the line must come back untouched, character for character.");

            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered, 45);
            Assert(!PerformanceReportXpAmounts.IsEmpty, "A recorded amount must make the sink non-empty.");
            Assert(PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered)
                    == "* Delivered $402 in scrap. (+45 XP)",
                "The recorded amount must decorate its own line.");

            // Right player only.
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 1, PerformanceReportXpAmounts.LineKeys.ScrapDelivered),
                    scrapLine),
                "An amount recorded for slot 0 must not decorate slot 1.");
            // Right line only.
            Assert(ReferenceEquals(
                    PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.CombatKills),
                    scrapLine),
                "An amount recorded for one line key must not decorate another.");
            // An unrecognised key is ignored, not rejected: a newer Upgrades against an
            // older Company degrades to plain prose.
            PerformanceReportXpAmounts.RecordAmount(0, "not.a.real.line", 900);
            Assert(PerformanceReportXpAmounts.Decorate(scrapLine, 0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered)
                    == "* Delivered $402 in scrap. (+45 XP)",
                "An unrecognised line key must be ignored, never folded onto a known line.");
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.CombatKills) == 0,
                "An unknown key must not leak onto another line.");

            // Repeat grants for one line sum into a single suffix.
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered, 5);
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.ScrapDelivered) == 50,
                "Repeat grants for the same line must sum.");

            // Junk input is dropped rather than thrown.
            PerformanceReportXpAmounts.RecordAmount(-1, PerformanceReportXpAmounts.LineKeys.CombatKills, 10);
            PerformanceReportXpAmounts.RecordAmount(0, "   ", 10);
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.CombatKills, 0);
            PerformanceReportXpAmounts.RecordAmount(0, PerformanceReportXpAmounts.LineKeys.CombatKills, -10);
            Assert(PerformanceReportXpAmounts.AmountFor(0, PerformanceReportXpAmounts.LineKeys.CombatKills) == 0,
                "Non-positive amounts must never produce a suffix.");

            Assert(PerformanceReportXpAmounts.SubObjective("SurveyDronePlaced") == "subobjective.surveydroneplaced",
                "Sub-objective keys are the lower-cased event kind name behind a stable prefix.");
            Assert(PerformanceReportXpAmounts.SubObjective(null) == string.Empty,
                "A missing kind name must not produce a half-formed key.");

            PerformanceReportXpAmounts.Clear();
            Assert(PerformanceReportXpAmounts.IsEmpty && PerformanceReportXpAmounts.AmountFor(0,
                       PerformanceReportXpAmounts.LineKeys.ScrapDelivered) == 0,
                "Clear must drop every amount so nothing leaks into the next round.");

            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundStats = File.ReadAllText(Path.Combine(shared, "MoonContractRoundStats.cs"));

            Assert(roundStats.Contains("PerformanceReportXpAmounts.Clear(reason);", StringComparison.Ordinal),
                "XP amounts must be dropped on the round reset, next to the note contributions.");

            // The cap covers the whole rendered line: a decorated candidate spends part of the
            // budget on its suffix.
            Assert(roundStats.Contains("int budget = NoteWordLimit - CountWords(suffix);", StringComparison.Ordinal),
                "A decorated line must reserve its suffix out of the word budget before capping the prose.");
            Assert(roundStats.Contains(
                    "string normalized = EnforceNoteWordLimit(NormalizeNoteBullet(text), budget) + suffix;",
                    StringComparison.Ordinal),
                "The prose must be re-bulleted, capped against the reduced budget, then decorated.");

            BudgetsTheXpSuffixOutOfUnboundedExternalNotes();

            // The ruling on #470: crew-wide contract outcomes get no per-player line, so
            // they must stay unnamed by DescribeSubObjective and undecorated.
            Assert(!roundStats.Contains("ContractProgressionEventKind.ContractCompleted", StringComparison.Ordinal)
                   && !roundStats.Contains("ContractProgressionEventKind.ContractFailed", StringComparison.Ordinal),
                "Contract completion and failure must remain without a per-player note to decorate.");

            // #406 kinds must reach the report at all before they can be decorated.
            foreach (string kind in new[]
                     {
                         "ContainmentBreachWaveSurvived", "ShadowRaidHardDriveRecovered",
                         "WasteDisposalRepaired", "PestControlCapture"
                     })
            {
                Assert(roundStats.Contains("ContractProgressionEventKind." + kind, StringComparison.Ordinal),
                    $"DescribeSubObjective must label {kind}, or the reward never shows in the report.");
            }
        }

        // A contributed note is the one note text this repo does not author, and
        // PerformanceReportNoteContributions only trims it - it never counts words. Capping
        // it at twelve and THEN appending the suffix rendered fourteen words. The two source
        // assertions above pin the production code to the rule this exercises: cap the prose
        // at twelve minus the suffix, then decorate.
        private static void BudgetsTheXpSuffixOutOfUnboundedExternalNotes()
        {
            PerformanceReportXpAmounts.Clear();
            PerformanceReportNoteContributions.Clear();

            const string twelveWordNote =
                "* Retrieved Aldo's body from the far side of the main facility";
            PerformanceReportNoteContributions.Contribute(2, 60, twelveWordNote);
            Assert(WordCount(twelveWordNote) == 12, "The fixture must sit exactly on the old cap.");

            PerformanceReportXpAmounts.RecordAmount(2, PerformanceReportXpAmounts.LineKeys.EmployeeRecord, 45);

            string contributed = PerformanceReportNoteContributions.ForPlayer(2)[0].Text;
            int amount = PerformanceReportXpAmounts.AmountFor(2, PerformanceReportXpAmounts.LineKeys.EmployeeRecord);
            Assert(amount == 45, "The contributed note's slot must find its recorded amount.");

            string suffix = PerformanceReportXpAmounts.FormatSuffix(amount);
            int budget = 12 - WordCount(suffix);
            Assert(budget == 10, "A two-word suffix must leave ten words of prose.");

            string rendered = CapWords(contributed, budget) + suffix;
            Assert(WordCount(rendered) <= 12,
                $"A decorated external note rendered at {WordCount(rendered)} words: '{rendered}'.");
            Assert(rendered.EndsWith(" (+45 XP)", StringComparison.Ordinal),
                "Truncation must not cost the note its decoration.");

            // Undecorated, the same note keeps the full twelve.
            PerformanceReportXpAmounts.Clear();
            int plainBudget = 12 - WordCount(string.Empty);
            Assert(CapWords(contributed, plainBudget) == twelveWordNote,
                "An undecorated line must still be allowed all twelve words.");

            PerformanceReportNoteContributions.Clear();
            PerformanceReportXpAmounts.Clear();
        }

        private static int WordCount(string text)
        {
            return string.IsNullOrWhiteSpace(text)
                ? 0
                : text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static string CapWords(string text, int limit)
        {
            string[] words = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length <= limit ? text : string.Join(" ", words, 0, limit);
        }

        // The prose was shortened so a decorated line still fits the HUD. Parse the frozen
        // catalog out of the source and measure it the way BuildNoteCatalogAudit does
        // (which cannot run here - it needs UnityEngine).
        private static void KeepsTheShortenedNoteCatalogInBudget()
        {
            string root = FindRepositoryRoot();
            string roundStats = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));

            int start = roundStats.IndexOf("NoteCatalogSamples =", StringComparison.Ordinal);
            Assert(start >= 0, "The frozen note catalog must still exist.");
            int open = roundStats.IndexOf('{', start);
            int close = roundStats.IndexOf("};", open, StringComparison.Ordinal);
            Assert(open > 0 && close > open, "The note catalog literal must be parseable.");

            var samples = new List<string>();
            foreach (string raw in roundStats.Substring(open, close - open).Split('\n'))
            {
                string line = raw.Trim();
                if (!line.StartsWith("\"", StringComparison.Ordinal))
                    continue;

                int end = line.IndexOf('"', 1);
                if (end > 1)
                    samples.Add(line.Substring(1, end - 1));
            }

            Assert(samples.Count >= 20, $"Expected the full catalog, parsed {samples.Count}.");

            int total = 0;
            int max = 0;
            foreach (string sample in samples)
            {
                int words = sample.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
                total += words;
                max = Math.Max(max, words);
                Assert(words <= 7, $"Catalog stem over the seven-word budget: '{sample}' ({words}).");
            }

            // Two words of decoration on the longest stem must still clear the hard cap.
            Assert(max + 2 <= 12, $"A decorated worst-case line would exceed the twelve-word cap ({max} + 2).");
            double average = total / (double)samples.Count;
            Assert(average <= 6.0, $"The catalog is still wordy: average {average:0.00} words.");

            // The old wordy register must be gone from the authoring sites too.
            foreach (string phrase in new[]
                     {
                         "in scrap value to the ship", "hostile creature", "during the operation",
                         "reached extraction", "official cause remains unknown"
                     })
            {
                Assert(!roundStats.Contains(phrase, StringComparison.Ordinal),
                    $"Wordy stem '{phrase}' survived the shortening.");
            }
        }

        // Vanilla sizes itemSalesPercentages once and then indexes it blind. A shop
        // item added afterwards throws out of PassTimeToNextDay, killing EndOfGame
        // before SetShipReadyToLand - which strands the ship with routing denied.
        private static void KeepsItemSalesPercentagesWideEnough()
        {
            int[] vanilla = { 100, 90, 100, 80, 100 }; // 3 items + 2 vehicles

            Assert(TerminalSalesMath.BuildExpanded(vanilla, 3, 2) == null,
                "An already-wide array must not be rebuilt.");

            int[] afterTwoNewItems = TerminalSalesMath.BuildExpanded(vanilla, 5, 2);
            Assert(afterTwoNewItems != null && afterTwoNewItems.Length == 7,
                "The array must cover every item and vehicle.");
            Assert(afterTwoNewItems[1] == 90 && afterTwoNewItems[3] == 80,
                "Known percentages must survive the widening.");
            Assert(afterTwoNewItems[5] == 100 && afterTwoNewItems[6] == 100,
                "New slots default to full price.");

            int[] appended = TerminalSalesMath.BuildWithAppendedItem(vanilla, 3, 2);
            Assert(appended.Length == 6, "Appending one item adds exactly one slot.");
            Assert(appended[1] == 90, "Item percentages before the insert stay put.");
            Assert(appended[3] == 100, "The appended item starts at full price.");
            Assert(appended[4] == 80 && appended[5] == 100,
                "Vehicle percentages shift up with their block instead of being overwritten.");

            int[] fromEmpty = TerminalSalesMath.BuildWithAppendedItem(null, 0, 0);
            Assert(fromEmpty.Length == 1 && fromEmpty[0] == 100,
                "A null array must still produce a usable slot for the new item.");
        }

        private static void PreservesQuietPlayerGap()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                4,
                new[]
                {
                    new IndexedPerformanceNote(0, "host facts"),
                    new IndexedPerformanceNote(1, string.Empty),
                    new IndexedPerformanceNote(2, "third-player facts")
                });

            Assert(slots.Count == 4, "Expected all four HUD slots.");
            Assert(slots[0] == "host facts", "Host note moved slots.");
            Assert(slots[1] == string.Empty, "Quiet player slot was compacted away.");
            Assert(slots[2] == "third-player facts", "Third player's note shifted to the wrong name.");
            Assert(slots[3] == null, "Missing player slot should remain untouched.");
        }

        private static void ExpandsForLargePlayerIndex()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                2,
                new[] { new IndexedPerformanceNote(5, "sixth-player facts") });

            Assert(slots.Count == 6, "MoreCompany-sized player index was truncated.");
            Assert(slots[5] == "sixth-player facts", "Expanded player slot lost its note.");
        }

        private static void IgnoresInvalidPlayerIndex()
        {
            IReadOnlyList<string> slots = PerformanceReportNoteSlots.Build(
                2,
                new[] { new IndexedPerformanceNote(-1, "invalid") });

            Assert(slots.Count == 2, "Invalid index changed slot count.");
            Assert(slots[0] == null && slots[1] == null, "Invalid note was assigned to a player.");
        }

        private static void FormatsVanillaNotesHeader()
        {
            Assert(PerformanceReportNoteSlots.FormatHudText(string.Empty) == "Notes: \n",
                "Quiet player should retain the vanilla Notes header.");
            Assert(PerformanceReportNoteSlots.FormatHudText("* Delivered scrap") == "Notes: \n* Delivered scrap",
                "Generated facts should render under the vanilla Notes header.");
        }

        private static void UsesOneForwardOnlyEndgameAnimatorPass()
        {
            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string reportUi = File.ReadAllText(Path.Combine(shared, "ContractPerformanceReportUi.cs"));
            string patches = File.ReadAllText(Path.Combine(shared, "MoonContractPatches.cs"));

            Assert(!reportUi.Contains("animator.SetTrigger(plan.AnimatorTriggerName);", StringComparison.Ordinal),
                "XP replay must not retrigger displayStats.");
            Assert(!reportUi.Contains("animator.Play(stateHash, 0, 0f);", StringComparison.Ordinal),
                "XP replay must not restart the full report state at normalized zero.");
            Assert(!reportUi.Contains("SetLevelUpCanvasGroupsVisible", StringComparison.Ordinal),
                "XP replay must not force all report ancestor canvas groups visible.");
            Assert(!reportUi.Contains("FastForwardEndgameStatsAnimatorToClose", StringComparison.Ordinal),
                "The shared endgame animator must never close and then rewind for XP.");
            Assert(!reportUi.Contains("SuppressPerformanceReportDuringXpReplay", StringComparison.Ordinal),
                "The live report must remain the same instance while its animator advances into XP.");
            Assert(reportUi.Contains("ContinueEndgameStatsAnimatorIntoXpEntrance", StringComparison.Ordinal),
                "XP sequencing must attach to the active endgame animator pass.");
            Assert(reportUi.Contains("currentNormalizedTime < plan.EntranceStartNormalized", StringComparison.Ordinal),
                "The endgame animator may only seek forward to the XP entrance.");
            Assert(reportUi.Contains("animator.Play(plan.AnimatorStateHash, 0, plan.EntranceStartNormalized);", StringComparison.Ordinal),
                "The single allowed seek must target the XP entrance in the active pass.");
            Assert(!reportUi.Contains("animator.Play(plan.AnimatorStateHash, 0, plan.ValueStartNormalized);", StringComparison.Ordinal),
                "Pausing for XP values must not resample or rewind the endgame state.");
            Assert(reportUi.Contains("Func<bool> externalPresentationActive = null", StringComparison.Ordinal),
                "Company sequencer must wait for the real Upgrades presentation lifecycle.");
            Assert(reportUi.Contains("Time.realtimeSinceStartup - visibleSince >= plan.EntranceSeconds", StringComparison.Ordinal),
                "XP replay must remain visible through the complete entrance interval before pausing.");
            Assert(reportUi.Contains("IsXpRectOnScreen(levelUpBox, canvas)", StringComparison.Ordinal),
                "XP replay visibility must reject an off-screen active hierarchy.");
            Assert(!reportUi.Contains("return animator != null && animator.gameObject.activeInHierarchy;", StringComparison.Ordinal),
                "An active level animator alone must not count as a visible XP popup.");
            Assert(patches.Contains("Coalesced duplicate delayed Y4NGZUpgrades XP/token UI request", StringComparison.Ordinal),
                "Duplicate delayed XP requests must be coalesced.");
            Assert(patches.Contains("WaitForXpPopupSequence(hud, IsUpgradesPresentationActive)", StringComparison.Ordinal),
                "Company sequencer must poll Upgrades presentation completion before exit.");
            Assert(patches.Contains("MarkPresentationWindowReady", StringComparison.Ordinal),
                "Company must resolve the Upgrades readiness handoff.");

            int entranceWait = patches.IndexOf(
                "yield return ContractPerformanceReportUi.WaitForXpPopupEntrance(hud);",
                StringComparison.Ordinal);
            int readySignal = patches.IndexOf("MarkUpgradesPresentationWindowReady(hud);", StringComparison.Ordinal);
            int showRoundXp = patches.IndexOf("_showRoundXpMethod.Invoke", StringComparison.Ordinal);
            Assert(entranceWait >= 0 && readySignal > entranceWait && showRoundXp > readySignal,
                "Visible entrance, readiness handoff, and Upgrades playback must occur in that order.");
        }


        private static void VerifiesEventDrivenUiThemeOwnership()
        {
            string root = FindRepositoryRoot();
            string reportUi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractPerformanceReportUi.cs"));
            Assert(reportUi.Contains("private static Color NeutralColor => UiTheme.Accent", StringComparison.Ordinal),
                "Performance report neutral color must come from UiTheme.");
            Assert(reportUi.Contains("UiTheme.ThemeChanged += OnThemeChanged", StringComparison.Ordinal),
                "A live performance report must react to theme changes.");
            Assert(reportUi.Contains("_activeReportRow", StringComparison.Ordinal),
                "Performance report theme refresh must stay scoped to its active row.");
            Assert(!reportUi.Contains("new Color(1f, 0.2f, 0.05f", StringComparison.Ordinal),
                "Legacy hardcoded orange remains in the performance report.");

            string terminalPalette = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "ShipTerminal", "TerminalPalette.cs"));
            Assert(terminalPalette.Contains("UiTheme.Accent", StringComparison.Ordinal),
                "Terminal rich-text accent must come from the local UiTheme.");
            Assert(!terminalPalette.Contains("#00FF00FF", StringComparison.Ordinal),
                "Terminal focus mode still hardcodes vanilla green.");

            string hotbarEffect = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Experience", "UITheme", "HotbarThemeMeshEffect.cs"));
            string polish = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Experience", "UITheme", "VanillaUiThemePolish.cs"));
            Assert(hotbarEffect.Contains("BaseMeshEffect", StringComparison.Ordinal),
                "Hotbar theming must run after the Animator in the mesh pipeline.");
            Assert(!polish.Contains("ReapplyHotbarAfterAnimatorSettles", StringComparison.Ordinal),
                "Hotbar theming must not race the Animator with delayed color writes.");

            string motion = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Experience", "UITheme", "GameplayHudMotion.cs"));
            Assert(!motion.Contains("willRenderCanvases", StringComparison.Ordinal),
                "HUD compatibility layout must not sample every canvas render.");
            Assert(!motion.Contains("FindObjectsOfTypeAll", StringComparison.Ordinal),
                "HUD compatibility layout must not sweep optional Elads behaviours.");
        }
        // #553. The row is built programmatically with no prefab, so its geometry lives only
        // in source literals. They were spread across the placement, the cell solver and the
        // text builder, which is what made the row impossible to resize. Guard that they are
        // named, that they are in one place, and that the resize actually happened.
        private static void KeepsLedgerLayoutTunableInOnePlace()
        {
            string reportUi = ReadReportUi();

            int layout = reportUi.IndexOf("private static class ReportLayout", StringComparison.Ordinal);
            Assert(layout >= 0, "The ledger's layout numbers must live in one named place.");

            foreach (string name in new[]
                     {
                         "RowHeightMin", "RowHeightMax", "RowWidthMin", "RowWidthMax",
                         "CellWidthPerRowHeight", "CellWidthScale", "CellGap",
                         "HeadingMinY", "PrimaryMinY", "QualifierMinY",
                         "HeadingFontSize", "PrimaryFontSize", "QualifierFontSize",
                     })
            {
                Assert(reportUi.Contains("internal const float " + name, StringComparison.Ordinal),
                    $"Layout constant {name} must be named rather than inlined.");
            }

            // The clamp the row is actually placed with, raised from the old 42..82.
            Assert(reportUi.Contains("ReportLayout.RowHeightMin,", StringComparison.Ordinal)
                   && reportUi.Contains("ReportLayout.RowHeightMax);", StringComparison.Ordinal),
                "The row height clamp must read from the named constants.");
            Assert(reportUi.Contains("internal const float RowHeightMin = 56f;", StringComparison.Ordinal)
                   && reportUi.Contains("internal const float RowHeightMax = 110f;", StringComparison.Ordinal),
                "The ledger row must keep its raised height clamp.");
            Assert(!reportUi.Contains("42f, 82f", StringComparison.Ordinal),
                "The old 42..82 row clamp must be gone.");

            // Cell width has to be tunable without changing the row height.
            Assert(reportUi.Contains("CellWidthForRowHeight", StringComparison.Ordinal)
                   && reportUi.Contains("CellWidthPerRowHeight * CellWidthScale", StringComparison.Ordinal),
                "Cell width must carry its own scale rather than being fixed to height * 0.92.");
            Assert(!reportUi.Contains("rowHeight * 0.92f", StringComparison.Ordinal)
                   && !reportUi.Contains("height * 0.92f", StringComparison.Ordinal),
                "The hardcoded height*0.92 cell width must be gone.");

            // The taller row must not eat into the player boxes the animator owns.
            int bandTop = reportUi.IndexOf("float bandTop = lowerBounds.MaxY", StringComparison.Ordinal);
            int centerY = reportUi.IndexOf("float centerY = bandTop - height * 0.5f;", StringComparison.Ordinal);
            Assert(bandTop >= 0 && centerY > bandTop,
                "Row growth must be anchored to the top of the vanilla bottom band and extend downward.");
            Assert(!reportUi.Contains("float centerY = (lowerBounds.MinY + lowerBounds.MaxY) * 0.5f;", StringComparison.Ordinal),
                "A row centred on the measured band grows upward into the player boxes as it gets taller.");
        }

        // #554. Colour is the only thing carrying the sign convention, so it may never be a
        // literal, and every mod-owned object under the row has to be reachable by the theme
        // pass - the pass matches on GameObject name, so an unregistered name silently keeps
        // whatever hue it was born with when the player switches theme mid-report.
        private static void ColorsLedgerValuesByTheirEffectOnTheQuota()
        {
            string reportUi = ReadReportUi();

            Assert(reportUi.Contains("private static Color PenaltyValueColor => UiTheme.Danger;", StringComparison.Ordinal)
                   && reportUi.Contains("private static Color BenefitValueColor => UiTheme.Accent;", StringComparison.Ordinal)
                   && reportUi.Contains("private static Color NeutralValueColor => UiTheme.Muted;", StringComparison.Ordinal),
                "Valence colors must be UiTheme lookups, never literal hues.");
            Assert(reportUi.Contains("ReportValence.Penalty", StringComparison.Ordinal)
                   && reportUi.Contains("box.IsIncrease ? ReportValence.Penalty : ReportValence.Benefit", StringComparison.Ordinal),
                "A modifier that raises the quota must resolve as a penalty.");

            // The theme pass matches names; the names must be the ones the builders use.
            int theme = reportUi.IndexOf("private static void ApplyActiveReportTheme()", StringComparison.Ordinal);
            Assert(theme >= 0, "The report must still re-theme itself in one place.");
            string themeBody = reportUi.Substring(theme);
            foreach (string token in new[]
                     {
                         "HeadingTextName", "QualifierTextName", "ConnectorNamePrefix", "CellFrameNamePrefix",
                     })
            {
                Assert(themeBody.IndexOf(token, StringComparison.Ordinal) >= 0,
                    $"Objects named with {token} must be re-colored when the theme changes.");
            }
            Assert(themeBody.Contains("ActiveReportPrimaryValues.TryGetValue", StringComparison.Ordinal),
                "A primary value's valence hue must be re-derived on a theme change, not flattened.");
            // The old prefix never matched the frames it was meant to match.
            Assert(!reportUi.Contains("\"LGU_QuotaReportCell_\"", StringComparison.Ordinal),
                "The cell frame prefix must be the one the frames are actually named with.");

            // Unified anatomy: one dominant primary per cell, connectors between the steps.
            Assert(reportUi.Contains("PrimaryTextName", StringComparison.Ordinal)
                   && !reportUi.Contains("\"Amount\",", StringComparison.Ordinal)
                   && !reportUi.Contains("\"Middle\",", StringComparison.Ordinal),
                "Every cell must use the shared heading/primary/qualifier bands.");
            Assert(reportUi.Contains("ConnectorResult", StringComparison.Ordinal)
                   && reportUi.Contains("right.Kind == ReportPerformanceBoxKind.RevisedQuota", StringComparison.Ordinal),
                "The revised-quota cell must be introduced by the result connector.");
            Assert(reportUi.Contains("visual.Connector.gameObject.SetActive(visible)", StringComparison.Ordinal),
                "A connector must reveal with the cell it points at, not ahead of the sequence.");

            // The grade cell's restated "FINAL" line is gone.
            string roundEnd = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundEndState.cs"));
            Assert(!reportUi.Contains("Detail = \"FINAL\"", StringComparison.Ordinal),
                "The grade cell must not restate FINAL under its letter.");
            // #556 reversed #554's casualties layout: every cell now leads with its effect on
            // the quota, so the body count is the qualifier and the percent is the value.
            Assert(!roundEnd.Contains("PrimaryIsCount", StringComparison.Ordinal)
                   && !reportUi.Contains("PrimaryIsCount", StringComparison.Ordinal),
                "A cell that leads with a count instead of its quota effect breaks the row's one reading order.");
            Assert(roundEnd.Contains("Qualifier = dead == 1", StringComparison.Ordinal)
                   && roundEnd.Contains("\" CASUALTIES\"", StringComparison.Ordinal),
                "The casualties cell must state its body count in the qualifier band.");
            Assert(roundEnd.Contains("QualifierCarriesValence = true", StringComparison.Ordinal),
                "The band carrying the body count must carry the danger hue with it.");
            Assert(!roundEnd.Contains("MiddleText = \"0 CASUALTIES\"", StringComparison.Ordinal),
                "CASUALTIES over '0 CASUALTIES' was the redundancy this cell was rebuilt to drop.");
            // The suffix existed only to label the casualties percent; the heading does that.
            Assert(!reportUi.Contains("ValueSuffix", StringComparison.Ordinal),
                "An inline value suffix restates the heading directly above it.");
        }

        // #556. The row has to read as one family of cells and as part of the vanilla panel
        // around it. Three separate things carry that: the bottom band is a full statement
        // rather than fine print, a cell with nothing to say says nothing (never dashes), and
        // the strip redraws the vanilla CRT surfaces its own scrub mask covers up.
        private static void ReadsAsOneFamilyOfCellsInsideTheVanillaPanel()
        {
            string reportUi = ReadReportUi();

            // One weight for the value and the fact behind it.
            Assert(reportUi.Contains("internal const float QualifierFontSize = PrimaryFontSize;", StringComparison.Ordinal),
                "The qualifier band must render at the primary's own size, not as a footnote to it.");
            Assert(!reportUi.Contains("QualifierFontSize = 6.4f", StringComparison.Ordinal),
                "The old 6.4pt fine-print qualifier must be gone.");
            // Bands may not overlap, and the qualifier must be at least as tall as the primary.
            AssertBandsStack(reportUi);

            // No dash placeholder anywhere a qualifier is resolved or restored.
            Assert(reportUi.Contains("item.MiddleText.text = ResolveQualifierText(item.Box);", StringComparison.Ordinal),
                "The qualifier band must be restored verbatim from the resolver.");
            Assert(!reportUi.Contains("\"----\"", StringComparison.Ordinal),
                "A cell with no qualifier must render nothing, not a row of dashes.");
            Assert(reportUi.Contains("bool hasQualifier = !string.IsNullOrWhiteSpace(qualifier);", StringComparison.Ordinal)
                   && reportUi.Contains("if (hasQualifier)", StringComparison.Ordinal),
                "A cell with no qualifier must not build a bottom band at all.");
            Assert(reportUi.Contains("SoloPrimaryMinY", StringComparison.Ordinal)
                   && reportUi.Contains("internal const float PrimaryFontSizeRevisedQuota = 24f;", StringComparison.Ordinal),
                "The revised quota gives the whole lower block to its figure, which is what makes it dominant.");

            // The underline-and-ticks accent covered the band it sat on.
            Assert(!reportUi.Contains("CreateFinalQuotaAccent", StringComparison.Ordinal)
                   && !reportUi.Contains("FinalQuotaAccentUnderline", StringComparison.Ordinal),
                "The revised-quota accent bar drew over the cell's own bottom band and must not come back.");

            // The vanilla surfaces the scrub mask hides.
            Assert(reportUi.Contains("PerformanceReportSurfaceSprites.PrimeFromVanilla", StringComparison.Ordinal)
                   && reportUi.Contains("CreateScanlineOverlay(rect);", StringComparison.Ordinal),
                "The row must redraw the CRT wash its opaque scrub mask covers.");
            Assert(reportUi.Contains("PerformanceReportSurfaceSprites.GetDistressSprite(true)", StringComparison.Ordinal)
                   && reportUi.Contains("PerformanceReportSurfaceSprites.VanillaBoxFrameSprite", StringComparison.Ordinal),
                "Cell borders must wear like the vanilla box outlines, preferring vanilla's own sprite.");

            // Both new surfaces are Images under the row, so both must be reachable by name
            // from the theme pass or they keep the hue they were born with.
            int theme = reportUi.IndexOf("private static void ApplyActiveReportTheme()", StringComparison.Ordinal);
            Assert(theme >= 0, "The report must still re-theme itself in one place.");
            string themeBody = reportUi.Substring(theme);
            Assert(themeBody.Contains("ScanlineOverlayName", StringComparison.Ordinal)
                   && themeBody.Contains("CellFrameSliceName", StringComparison.Ordinal),
                "The scanline overlay and the sliced cell frame must be re-colored on a theme change.");
            // The overlay's branch must be tested before the generic "Scanline" sweep match,
            // or the row-wide wash is painted with the per-cell active accent.
            int overlayBranch = themeBody.IndexOf("name == ScanlineOverlayName", StringComparison.Ordinal);
            int sweepBranch = themeBody.IndexOf("name.IndexOf(\"Scanline\"", StringComparison.Ordinal);
            Assert(overlayBranch >= 0 && sweepBranch > overlayBranch,
                "The row wash must be matched before the per-cell sweep, which shares the word 'Scanline'.");

            // The generated tiles are built once and cached; a per-report texture allocation
            // is a leak the report cannot see.
            string sprites = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared",
                "PerformanceReportSurfaceSprites.cs"));
            Assert(sprites.Contains("if (_primed || reportRoot == null)", StringComparison.Ordinal),
                "The vanilla sprite search must run once, and must not consume a null hierarchy as a result.");
            foreach (string field in new[]
                     {
                         "_proceduralScanlineSprite", "_horizontalDistressSprite", "_verticalDistressSprite",
                     })
            {
                Assert(sprites.Contains("if (" + field + " == null)", StringComparison.Ordinal),
                    $"{field} must be created once and cached, never per report.");
            }
            Assert(sprites.Contains("new System.Random(horizontal ? DistressSeed", StringComparison.Ordinal),
                "The grain must be seeded, or the borders flicker between rounds instead of looking worn.");

            // The notes column keeps its size and gains room instead.
            Assert(reportUi.Contains("internal const float NoteFontSizeMax = 10.5f;", StringComparison.Ordinal),
                "The note cap stays at 10.5pt - the overlap fix is space, not smaller type.");
            Assert(reportUi.Contains("text.margin = new Vector4(0f, 0f, 0f, ReportLayout.NoteBottomMargin);",
                       StringComparison.Ordinal),
                "The note label must hold a bottom margin so its last line clears the vanilla box rule.");
            Assert(!reportUi.Contains("NoteRectBottomReclaim", StringComparison.Ordinal),
                "Reclaiming the bottom edge is what pushed the last note line onto the box boundary.");
            Assert(reportUi.Contains("text.overflowMode = TextOverflowModes.Ellipsis;", StringComparison.Ordinal),
                "A fourth wrapped line must ellipsize rather than overflow the box.");
        }

        /// <summary>
        /// The three cell bands are normalized fractions of one cell, so they are only correct
        /// relative to each other. Parse them out and check they stack without overlapping.
        /// </summary>
        private static void AssertBandsStack(string reportUi)
        {
            float qualifierMin = ParseLayoutConstant(reportUi, "QualifierMinY");
            float qualifierMax = ParseLayoutConstant(reportUi, "QualifierMaxY");
            float primaryMin = ParseLayoutConstant(reportUi, "PrimaryMinY");
            float primaryMax = ParseLayoutConstant(reportUi, "PrimaryMaxY");
            float headingMin = ParseLayoutConstant(reportUi, "HeadingMinY");

            Assert(qualifierMin > 0f && qualifierMax <= primaryMin,
                $"The qualifier band overlaps the primary ({qualifierMax:0.###} > {primaryMin:0.###}).");
            Assert(primaryMax <= headingMin,
                $"The primary band overlaps the heading ({primaryMax:0.###} > {headingMin:0.###}).");
            Assert(qualifierMax - qualifierMin >= (primaryMax - primaryMin) * 0.95f,
                "The bottom band renders at the primary's font size, so it must be about as tall as the primary band.");
        }

        private static float ParseLayoutConstant(string source, string name)
        {
            string token = "internal const float " + name + " = ";
            int start = source.IndexOf(token, StringComparison.Ordinal);
            Assert(start >= 0, $"Layout constant {name} must be named rather than inlined.");
            start += token.Length;
            int end = source.IndexOf(';', start);
            Assert(end > start, $"Layout constant {name} must have a parseable literal value.");
            string literal = source.Substring(start, end - start).Trim().TrimEnd('f');
            Assert(float.TryParse(literal, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value),
                $"Layout constant {name} must be a plain literal, parsed '{literal}'.");
            return value;
        }

        // #555. The notes were fine print. Bigger type is the point, and the bullet has to be
        // a glyph we can be sure the vanilla bitmap report font actually has.
        private static void RendersNotesAtTheLargerSizeWithASafeBullet()
        {
            string reportUi = ReadReportUi();
            Assert(reportUi.Contains("internal const float NoteFontSizeMax = 10.5f;", StringComparison.Ordinal)
                   && reportUi.Contains("text.fontSizeMax = ReportLayout.NoteFontSizeMax;", StringComparison.Ordinal),
                "The note autosize cap must be raised and read from the named constant.");
            Assert(!reportUi.Contains("7.2f", StringComparison.Ordinal),
                "The old 7.2pt note cap must be gone.");
            Assert(reportUi.Contains("ReclaimNoteRectPadding", StringComparison.Ordinal)
                   && reportUi.Contains("NoteRectMaxReclaim", StringComparison.Ordinal),
                "Widening the note rect must be bounded, because the apply pass retries.");

            string roundStats = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));
            Assert(roundStats.Contains("internal const string NoteBullet = \">\";", StringComparison.Ordinal),
                "The note bullet must be ASCII: an unverified glyph renders as a blank box on every line.");
            foreach (char exotic in new[] { '▸', '•', '›', '⇒' })
            {
                Assert(roundStats.IndexOf(exotic) < 0,
                    $"Note authoring must not emit U+{(int)exotic:X4}; the report font atlas is unverified.");
            }

            // Number-first phrasing: an economy stem leads with its figure, not with a verb.
            foreach (string stem in new[] { "$206 scrap delivered.", "2 hostiles killed.", "540 steps covered." })
            {
                Assert(roundStats.Contains(stem, StringComparison.Ordinal),
                    $"The catalog must carry the number-first stem '{stem}'.");
            }
            foreach (string old in new[] { "Delivered $", "Killed {FormatCount", "Covered {FormatCount(stats.StepsTaken, \"step\")}." })
            {
                Assert(!roundStats.Contains(old, StringComparison.Ordinal),
                    $"Verb-first phrasing '{old}' survived the rewrite.");
            }

            // Economy outranks combat, which outranks the presence lines.
            Assert(roundStats.Contains("NoteCategory.ScrapContribution,\r\n                    100,", StringComparison.Ordinal)
                   || roundStats.Contains("NoteCategory.ScrapContribution,\n                    100,", StringComparison.Ordinal),
                "Scrap must be the top-priority note so the slot reads economy first.");
            Assert(roundStats.Contains("NoteCategory.Combat,\r\n                84,", StringComparison.Ordinal)
                   || roundStats.Contains("NoteCategory.Combat,\n                84,", StringComparison.Ordinal),
                "Combat must sit between the paid objectives and the presence lines.");

            // The external contribution seam still works and still gets the new bullet size.
            PerformanceReportNoteContributions.Clear();
            PerformanceReportNoteContributions.Contribute(1, 60, "> Monitored ship cameras for 4m 12s.");
            Assert(PerformanceReportNoteContributions.ForPlayer(1).Count == 1
                   && PerformanceReportNoteContributions.ForPlayer(1)[0].Text.Contains("Monitored ship cameras"),
                "A sibling plugin's contributed line must survive the note rework verbatim.");
            PerformanceReportNoteContributions.Clear();
        }

        // The ledger borrows three things it does not own: the vanilla note labels, the shared
        // qualifier band the sequence blanks, and the reading order of the notes slot. Each one
        // was handed back incorrectly (or not at all), and none of it is visible in a single
        // frame of the report - only in the round, or the report, that comes after.
        private static void KeepsEveryBorrowedReportSurfaceRestorable()
        {
            string reportUi = ReadReportUi();
            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string roundEnd = File.ReadAllText(Path.Combine(shared, "MoonContractRoundEndState.cs"));
            string roundStats = File.ReadAllText(Path.Combine(shared, "MoonContractRoundStats.cs"));
            string contributions = File.ReadAllText(Path.Combine(shared, "PerformanceReportNoteContributions.cs"));

            // The pre-pass blanks the qualifier band for every cell, so every branch of the
            // sequence has to put it back - and put it back through the same resolver the
            // builder used, or a box that qualifies itself only through Qualifier (SCRAP's
            // "DELIVERED", the exact-credit directive's) renders one frame and stays blank.
            int prePass = reportUi.IndexOf("item.MiddleText.text = string.Empty;", StringComparison.Ordinal);
            int restore = reportUi.IndexOf("RestoreQualifierBand(item);", StringComparison.Ordinal);
            Assert(prePass >= 0 && restore > prePass,
                "The blanked qualifier band must be restored by the sequence that blanked it.");
            Assert(reportUi.Contains("item.MiddleText.text = ResolveQualifierText(item.Box);", StringComparison.Ordinal),
                "The qualifier band must be restored from the resolver, not from raw MiddleText.");
            Assert(!reportUi.Contains("item.MiddleText.text = string.IsNullOrWhiteSpace(item.Box.MiddleText)",
                       StringComparison.Ordinal),
                "Restoring the band from box.MiddleText skips every box that only sets Qualifier.");

            // The note labels are the vanilla report's, and it renders again without a
            // contract. Everything written to them has to be snapshotted once and given back.
            Assert(reportUi.Contains("CaptureNoteLabelState(text);", StringComparison.Ordinal)
                   && reportUi.Contains("RestoreNoteLabelStates();", StringComparison.Ordinal),
                "Borrowed note labels must be snapshotted on first touch and handed back in Restore.");
            Assert(reportUi.Contains("if (note == null || NoteLabelStates.ContainsKey(note))", StringComparison.Ordinal),
                "The snapshot must be idempotent: the apply pass retries, and pass two would record our own writes.");
            Assert(reportUi.Contains("noteRect.offsetMin = new Vector2(original.OffsetMin.x - side, original.OffsetMin.y);",
                       StringComparison.Ordinal)
                   && reportUi.Contains("noteRect.offsetMax = new Vector2(original.OffsetMax.x + side, original.OffsetMax.y + top);",
                       StringComparison.Ordinal),
                "The note rect reclaim must be measured from the label's original offsets, not from wherever it now sits.");
            Assert(!reportUi.Contains("-ReportLayout.NoteRectMaxReclaim)", StringComparison.Ordinal),
                "Clamping the absolute offset drifts across retries and shrinks a rect another HUD mod inset further.");

            // Dead crew are the report's one hard color rule: see docs/UI_PRESENTATION_GUIDELINES.md.
            Assert(roundEnd.Contains("Valence = dead > 0 ? ReportValence.Penalty : ReportValence.Neutral,",
                       StringComparison.Ordinal),
                "The casualties cell's valence must come from the body count, not from whether a fine was applied.");

            // The Detail band was deleted, so anything still assigned to it never renders.
            Assert(!roundEnd.Contains("Detail = \"BURN CREDIT\"", StringComparison.Ordinal)
                   && roundEnd.Contains("Qualifier = \"BURN CREDIT\",", StringComparison.Ordinal),
                "The exact-credit directive must attribute its credit in the qualifier band that still exists.");

            // The slot is capped at three lines, so priority decides what is shown at all.
            // A death line evicted by three economy lines reads as though the player survived.
            Assert(roundStats.Contains("NoteCategory.Survival, 120,", StringComparison.Ordinal),
                "A death line must outrank every economy line, or Take(MaxNotesPerPlayer) can drop it.");
            Assert(roundStats.Contains("NoteCategory.Survival,\r\n                    118,", StringComparison.Ordinal)
                   || roundStats.Contains("NoteCategory.Survival,\n                    118,", StringComparison.Ordinal),
                "A disconnection line must survive the same eviction a death line does.");
            Assert(!roundStats.Contains("Sits below Combat (80)", StringComparison.Ordinal),
                "The external-note ceiling comment must name Combat's real priority.");

            // One slot, one bullet. Text this repo did not author still passes through verbatim
            // behind the current glyph rather than carrying the pre-#555 "* ".
            Assert(roundStats.Contains("private static string NormalizeNoteBullet(string text)", StringComparison.Ordinal)
                   && roundStats.Contains("return trimmed.Length == 0 ? string.Empty : NoteBullet + \" \" + trimmed;",
                       StringComparison.Ordinal),
                "Note lines must be re-bulleted at assembly so one slot never mixes two bullet glyphs.");
            Assert(!contributions.Contains("start with \"* \"", StringComparison.Ordinal),
                "The external contribution contract must document the bullet the report actually renders.");

            // Two accessors for one hue is two places to forget when the palette moves.
            foreach (string dead in new[]
                     {
                         "Color SuccessColor", "Color FailureColor", "Color CellQualifierColor", "Color ConnectorColor",
                     })
            {
                Assert(!reportUi.Contains(dead, StringComparison.Ordinal),
                    $"{dead} duplicated a live accessor and must not come back.");
            }
        }

        private static string ReadReportUi()
        {
            return File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractPerformanceReportUi.cs"));
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                // In a git worktree .git is a file, not a directory. Requiring a
                // directory walks straight past the worktree into the main
                // checkout and asserts against whatever that tree happens to
                // have checked out.
                string gitPath = Path.Combine(current.FullName, ".git");
                if ((Directory.Exists(gitPath) || File.Exists(gitPath))
                    && Directory.Exists(Path.Combine(current.FullName, "src", "Y4NGZCompany", "Contracts", "_Shared")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("Repository root not found.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
