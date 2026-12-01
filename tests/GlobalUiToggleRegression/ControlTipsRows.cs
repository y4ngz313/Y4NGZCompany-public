using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Hud;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 S5: drive the production prompt/hold/reticle policies against Core's local
    /// ownership and skin state. These fake stock objects count actual suppression claims;
    /// Unity hierarchy, Harmony patch order and rendered pixels require game verification.
    /// </summary>
    internal static class ControlTipsRows
    {
        private const string ForeignOwner = "OtherControlTipsHud";

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                LocalBindingsRefreshOnRebindAndDevice(assert);
                ComposerKeepsIndependentProducers(assert);
                NeverDropsRawRowsUntilACriticalPrompt(assert);
                RewriteReachesOnlyVanillaWrittenLines(assert);
                HoldSamplesTheLateSource(assert);
                StockClaimsHandBackOnEveryOwnerChange(assert);
                ChromeChangesOnlyReticleStroke(assert);
                PromptFitsContractedReservation(assert);
                PresetTintRespectsPromptAndRawOwnership(assert);
                ScopedHandbackTintsOnlyStockHold(assert);
                ControlTipsRootPicksTheView(assert);
                PrefabRowBudgetStaysInRange(assert);
                PrefabReplayKeepsTheComposerHead(assert);
                PrefabColumnFollowsTheReservation(assert);
                VanillaClaimHoldsWhileBoundAndHandsBack(assert);
                TipRowsCarryTheLocalBind(assert);
                BracketKeysCarryTheirBind(assert);
                HoldLinesKeepTheirMark(assert);
                ColumnFollowsTheControlTipsSetting(assert);
                HairlineLinesFollowTheIdleFadeRow(assert);
                ACriticalPromptHoldsTheTipsFades(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void LocalBindingsRefreshOnRebindAndDevice(Action<bool, string> assert)
        {
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                var local = new InputActionAsset();
                InputAction discard = local.AddAction("Discard",
                    new InputBinding("<Keyboard>/g", "G"),
                    new InputBinding("<Gamepad>/buttonEast", "B"));
                local.AddAction("ActivateItem",
                    new InputBinding("<Mouse>/leftButton", "LMB"),
                    new InputBinding("<Gamepad>/rightTrigger", "RT"));
                // The game binds ItemSecondaryUse to Q and ItemTertiaryUse to E; the tips' [Q] and [D-pad down] name the
                // first, [E] and [D-pad up] the second.
                local.AddAction("ItemSecondaryUse",
                    new InputBinding("<Keyboard>/z", "Z"),
                    new InputBinding("<Gamepad>/dpad/right", "D-pad right"));
                local.AddAction("ItemTertiaryUse",
                    new InputBinding("2DVector", "WASD", composite: true),
                    new InputBinding("<Keyboard>/w", "W", part: true),
                    new InputBinding("<Keyboard>/s", "S", part: true),
                    new InputBinding("<Keyboard>/a", "A", part: true),
                    new InputBinding("<Keyboard>/d", "D", part: true),
                    new InputBinding("<Keyboard>/f", "F"),
                    new InputBinding("<Gamepad>/dpad/left", "D-pad left"));
                InputAction pingScan = local.AddAction("PingScan",
                    new InputBinding("<Mouse>/rightButton", "RMB"),
                    new InputBinding("<Gamepad>/rightShoulder", "RB"));
                bool initial = ControlTipBindingGlyphs.Refresh(local, false);
                string keyboard = ControlTipBindingGlyphs.Rewrite("Use scanner: [E]");
                string freeForm = new string("Open hatch: [K] and [E]".ToCharArray());
                string unchanged = ControlTipBindingGlyphs.Rewrite(freeForm);
                assert(initial && keyboard == "Use scanner: [F]" && ReferenceEquals(unchanged, freeForm),
                    "CT1: local keyboard binding F of ItemTertiaryUse must outrank composite WASD for [E] and leave free-form bracketed prompts untouched.");
                string keyboardQ = ControlTipBindingGlyphs.Rewrite("Use scanner: [Q]");
                assert(keyboardQ == "Use scanner: [Z]",
                    $"CT1: [Q] must take ItemSecondaryUse's keyboard binding, not ItemTertiaryUse's ({keyboardQ}).");

                // Vanilla's idle scan line is untranslated HUD prefab text; its [RMB] names PingScan.
                string idleScan = ControlTipBindingGlyphs.Rewrite("Scan : [RMB]");
                InputBinding scanRebind = pingScan.bindings[0];
                scanRebind.display = "MMB";
                scanRebind.effectivePath = "<Mouse>/middleButton";
                pingScan.bindings[0] = scanRebind;
                InputSystem.NotifyBindingChanged(pingScan);
                bool scanRebound = ControlTipBindingGlyphs.Refresh(local, false);
                string reboundScan = ControlTipBindingGlyphs.Rewrite("Scan : [RMB]");
                string heldUse = ControlTipBindingGlyphs.Rewrite("Use item : [LMB]");
                string heldScanner = ControlTipBindingGlyphs.Rewrite("Scan : [LMB]");
                assert(idleScan == "Scan : [RMB]" && scanRebound && reboundScan == "Scan : [MMB]"
                    && heldUse == "Use item : [LMB]" && heldScanner == "Scan : [LMB]",
                    $"CT1: the idle scan tip must name PingScan, not ActivateItem, and follow its rebind while held-item [LMB] tips keep ActivateItem (idle {idleScan}, rebound {reboundScan}, held {heldUse}, {heldScanner}).");

                InputBinding rebind = discard.bindings[0];
                rebind.display = "V";
                rebind.effectivePath = "<Keyboard>/v";
                discard.bindings[0] = rebind;
                var unrelated = new InputActionAsset();
                unrelated.AddAction("Discard", new InputBinding("<Keyboard>/z", "Z"));
                InputSystem.NotifyBindingChanged(unrelated);
                bool unrelatedChanged = ControlTipBindingGlyphs.Refresh(local, false);
                string stillCached = ControlTipBindingGlyphs.Rewrite("Drop scrap: [G]");
                InputSystem.NotifyBindingChanged(discard);
                bool rebound = ControlTipBindingGlyphs.Refresh(local, false);
                string newGlyph = ControlTipBindingGlyphs.Rewrite("Drop scrap: [G]");
                assert(!unrelatedChanged && stillCached == "Drop scrap: [G]" && rebound
                    && newGlyph == "Drop scrap: [V]",
                    $"CT1: only local BoundControlsChanged invalidates cached bindings (old {stillCached}, new {newGlyph}).");

                bool deviceChanged = ControlTipBindingGlyphs.Refresh(local, true);
                string gamepad = ControlTipBindingGlyphs.Rewrite("Drop scrap: [B]");
                assert(deviceChanged && gamepad == "Drop scrap: [B]",
                    $"CT1: game last-used-controller flag must select pad glyphs ({gamepad}).");
                string padScan = ControlTipBindingGlyphs.Rewrite("Scan : [RMB]");
                string padSwing = ControlTipBindingGlyphs.Rewrite("Swing : [Y]");
                assert(padScan == "Scan : [RB]" && padSwing == "Swing : [RT]",
                    $"CT1: on a controller the idle scan tip must take PingScan's pad binding while a held-item tip takes ActivateItem's ({padScan}, {padSwing}).");
                string padUp = ControlTipBindingGlyphs.Rewrite("Use scanner: [D-pad up]");
                string padDown = ControlTipBindingGlyphs.Rewrite("Use scanner: [D-pad down]");
                assert(padUp == "Use scanner: [D-pad left]" && padDown == "Use scanner: [D-pad right]",
                    $"CT1: on a controller [D-pad up] must take ItemTertiaryUse's pad binding and [D-pad down] ItemSecondaryUse's ({padUp}, {padDown}).");

                InputBinding replacementPad = discard.bindings[1];
                replacementPad.display = "Circle";
                discard.bindings[1] = replacementPad;
                InputSystem.NotifyDeviceChanged();
                bool updatedPad = ControlTipBindingGlyphs.Refresh(local, true);
                string swappedPad = ControlTipBindingGlyphs.Rewrite("Drop scrap: [B]");
                assert(updatedPad && swappedPad == "Drop scrap: [Circle]",
                    $"CT1: an in-use device replacement must refresh its effective pad display ({swappedPad}).");

                var replacement = new InputActionAsset();
                replacement.AddAction("Discard", new InputBinding("<Keyboard>/x", "X"));
                bool swapped = ControlTipBindingGlyphs.Refresh(replacement, false);
                string nextPlayer = ControlTipBindingGlyphs.Rewrite("Drop scrap: [G]");
                assert(swapped && nextPlayer == "Drop scrap: [X]",
                    $"CT1: switching local action assets must rebuild bindings instead of retaining a previous player's glyph ({nextPlayer}).");

                var unscanned = new InputActionAsset();
                unscanned.AddAction("ActivateItem",
                    new InputBinding("<Mouse>/leftButton", "LMB"),
                    new InputBinding("<Gamepad>/rightTrigger", "RT"));
                ControlTipBindingGlyphs.Refresh(unscanned, false);
                string missingAction = ControlTipBindingGlyphs.Rewrite("Scan : [RMB]");
                unscanned.AddAction("PingScan", new InputBinding("<Mouse>/rightButton", "RMB"));
                ControlTipBindingGlyphs.Refresh(unscanned, true);
                string missingPad = ControlTipBindingGlyphs.Rewrite("Scan : [RMB]");
                assert(missingAction == "Scan : [RMB]" && missingPad == "Scan : [RMB]",
                    $"CT1: an unresolved PingScan (no action, or no binding for the device in use) must keep vanilla's [RMB] instead of ActivateItem's key ({missingAction}, {missingPad}).");
            }
            finally
            {
                ControlTipBindingGlyphs.Shutdown();
            }
        }

        private static void ComposerKeepsIndependentProducers(Action<bool, string> assert)
        {
            Reset();
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.ControlTips, ForeignOwner);
            bool foreignLoaded = false;
            HudSurfaceOwnership.PluginLoadedProbe = id => id == ForeignOwner && foreignLoaded;
            HudSurfaceMode mode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.ControlTips ? mode : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            const string rawTip = "[E] Pick up";
            const string cursor = "[E] Open door";
            const string persistent = "[F] Activate tablet";
            const string external = "[Q] Turret bypass";
            const string spectator = "[R] Spectate";
            const string playerMenu = "[P] Player menu";
            const string post = "[V] Exit camera";
            var externalSource = new TextMeshProUGUI { text = external + "\n" + spectator };
            var externalSources = new List<TextMeshProUGUI> { externalSource };
            var rawSource = new TextMeshProUGUI { text = rawTip };
            var rawLines = new[] { rawSource };
            var provenance = new ControlTipProvenance();
            provenance.ChangeControlTip(rawLines, 0, false, 0);
            var persistentRows = new Dictionary<string, string> { ["tablet"] = persistent };
            var postKeys = new List<string> { "camera" };
            var postBlocks = new Dictionary<string, string[]> { ["camera"] = new[] { post } };
            var composer = new PromptComposer(12, text => text?.Trim(), _ => false,
                text => text.Replace("[E]", "<E>", StringComparison.Ordinal));
            int playerMenuCalls = 0;
            var input = new PromptCompositionInput
            {
                Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                Cursor = cursor,
                External = externalSources,
                Raw = rawLines,
                Provenance = provenance,
                Persistent = persistentRows,
                PlayerMenu = () =>
                {
                    playerMenuCalls++;
                    return playerMenu;
                },
                PostKeys = postKeys,
                PostBlocks = postBlocks
            };
            var rows = new string[12];
            int count = composer.Compose(in input, rows, out bool available);
            assert(input.Owner.Kind == HudSurfaceOwnerKind.Y4ngzUi && count == 7 && available
                && rows[0] == cursor && rows[1] == external && rows[2] == spectator
                && rows[3] == "<E> Pick up" && rows[4] == persistent
                && rows[5] == playerMenu && rows[6] == post,
                "CT2: live composer must order cursor, external, raw, persistent, player-menu and post producers, rewriting only the raw row.");

            mode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            input.Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips);
            int callsBeforeStock = playerMenuCalls;
            Array.Fill(rows, "stale overlay row");
            count = composer.Compose(in input, rows, out available);
            assert(input.Owner.Kind == HudSurfaceOwnerKind.Stock && count == 0 && !available
                && Array.TrueForAll(rows, row => row == string.Empty) && playerMenuCalls == callsBeforeStock,
                "CT2: with ControlTips stock, the overlay must clear every row without reporting an action or invoking the player-menu provider.");

            mode = HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            input.Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips);
            Array.Fill(rows, "stale overlay row");
            count = composer.Compose(in input, rows, out available);
            assert(input.Owner.Kind == HudSurfaceOwnerKind.Stock && count == 0 && !available
                && Array.TrueForAll(rows, row => row == string.Empty) && playerMenuCalls == callsBeforeStock,
                "CT2: Vanilla theme must clear every overlay row without reporting an action or invoking the player-menu provider.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            foreignLoaded = true;
            HudSurfaceOwnership.Resolve();
            input.Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips);
            count = composer.Compose(in input, rows, out available);
            assert(input.Owner.Kind == HudSurfaceOwnerKind.ThirdParty && count == 6 && rows[1] == external
                && rows[3] == persistent && rows[4] == playerMenu && rows[5] == post,
                "CT2: foreign ownership must keep registered prompts without mirroring foreign stock tip rows.");

            foreignLoaded = false;
            HudSurfaceOwnership.Resolve();
            input.Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips);
            input.Cursor = rawTip;
            count = composer.Compose(in input, rows, out available);
            assert(count == 6 && rows[0] == rawTip && rows[1] == external && rows[3] == persistent,
                "CT2: a cursor matching the raw source wins deduplication and must not gain raw-only glyph rewriting.");

            input.Cursor = cursor;
            rawSource.text = "[G] Drop scrap";
            externalSource.text = external + "\n[R] Spectate elsewhere";
            persistentRows["tablet"] = "[F] Power tablet";
            count = composer.Compose(in input, rows, out available);
            assert(count == 7 && rows[2] == "[R] Spectate elsewhere"
                && rows[3] == "[G] Drop scrap" && rows[4] == "[F] Power tablet",
                "CT2: live producer changes must appear on the next composition, including changed source text.");

            externalSources.Clear();
            persistentRows.Clear();
            postKeys.Clear();
            postBlocks.Clear();
            input.Raw = Array.Empty<TextMeshProUGUI>();
            input.PlayerMenu = null;
            input.Cursor = null;
            count = composer.Compose(in input, rows, out available);
            assert(count == 0 && !available && rows[0] == string.Empty,
                "CT2: removing all registered producers and source hints must clear the stack without cached ghosts.");
        }

        // The keycap rewrite reaches a raw control-tip line only while it holds a text vanilla last wrote there: what
        // ChangeControlTip, ChangeControlTipMultiple or the HUD start put there, or the text the last ChangeControlTip's
        // coroutine writes into its line on each of the five frames after it (after that frame's Update). A clear or
        // multiple write on that line inside those frames leaves both texts vanilla's until the window ends, then only the
        // one written last; a line another mod wrote straight into the HUD's text is still shown, with its own keys.
        private static void RewriteReachesOnlyVanillaWrittenLines(Action<bool, string> assert)
        {
            Reset();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                var local = new InputActionAsset();
                local.AddAction("Discard", new InputBinding("<Keyboard>/v", "V"));
                local.AddAction("ItemSecondaryUse", new InputBinding("<Keyboard>/z", "Z"));
                local.AddAction("ItemTertiaryUse", new InputBinding("<Keyboard>/x", "X"));
                ControlTipBindingGlyphs.Refresh(local, false);

                const string stashQ = "Open Company Stash : [Q]";
                const string stashG = "Open Company Stash : [G]";
                const string stashB = "Open Company Stash : [B]";
                const string stashMouse = "Open Company Stash : [Left Mouse]";
                var lines = new TextMeshProUGUI[4];
                for (int i = 0; i < lines.Length; i++)
                    lines[i] = new TextMeshProUGUI { text = string.Empty };
                var provenance = new ControlTipProvenance();
                var composer = new PromptComposer(12, text => text?.Trim(), _ => false, ControlTipBindingGlyphs.Rewrite);
                var input = new PromptCompositionInput
                {
                    Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    Raw = lines,
                    Provenance = provenance,
                };
                var rows = new string[12];
                string Composed(int frame)
                {
                    input.Frame = frame;
                    int count = composer.Compose(in input, rows, out _);
                    return string.Join(" | ", rows, 0, count);
                }

                lines[0].text = "Reload : [E]";
                provenance.ChangeControlTip(lines, 0, false, 10);
                lines[1].text = stashQ;
                lines[2].text = stashG;
                lines[3].text = stashB;
                string direct = Composed(11);
                assert(input.Owner.Kind == HudSurfaceOwnerKind.Y4ngzUi
                    && direct == $"Reload : [X] | {stashQ} | {stashG} | {stashB}",
                    $"CT2b: a line set through ChangeControlTip must be rewritten to its bound key while lines another mod wrote directly stay as written, still shown (got '{direct}').");

                lines[3].text = stashMouse;
                string directMouse = Composed(11);
                lines[3].text = stashB;
                assert(directMouse == $"Reload : [X] | {stashQ} | {stashG} | {stashMouse}",
                    $"CT2b: a line another mod wrote directly naming Interact on the left mouse button, [Left Mouse], must stay as written (got '{directMouse}').");

                provenance.ChangeControlTip(lines, 1, false, 20);
                string again = Composed(21);
                assert(again == $"Reload : [X] | Open Company Stash : [Z] | {stashG} | {stashB}",
                    $"CT2b: a later ChangeControlTip on a directly written line's index must make it vanilla's again, rewritten (got '{again}').");

                lines[0].text = "Drop Rifle : [G]";
                lines[1].text = "Fire : [E]";
                provenance.ChangeControlTipMultiple(lines, new[] { "Fire : [E]" }, true, 100);
                string multiple = Composed(101);
                assert(multiple == $"Drop Rifle : [V] | Fire : [X] | {stashG} | {stashB}",
                    $"CT2b: ChangeControlTipMultiple must record the drop line and each line it wrote, not the lines past them (got '{multiple}').");

                lines[2].text = "Use : [E]";
                lines[3].text = string.Empty;
                lines[1].text = string.Empty;
                lines[0].text = string.Empty;
                provenance.ChangeControlTip(lines, 2, true, 200);
                lines[0].text = "Mod tip : [E]";
                string cleared = Composed(201);
                assert(cleared == "Mod tip : [E] | Use : [X]",
                    $"CT2b: ChangeControlTip with clearAllOther must record the emptied lines as empty, so a mod's later text there stays as written (got '{cleared}').");

                // Each sequence below is one HUD: blank lines and no record, then ChangeControlTip on line 0 at frame 10,
                // whose coroutine writes its text back into line 0 on frames 11 to 15.
                void Begin(string forced)
                {
                    for (int i = 0; i < lines.Length; i++)
                        lines[i].text = string.Empty;
                    provenance = new ControlTipProvenance();
                    input.Provenance = provenance;
                    lines[0].text = forced;
                    provenance.ChangeControlTip(lines, 0, false, 10);
                }

                const string safetyQ = "Safety : [Q]";
                Begin(safetyQ);
                lines[0].text = string.Empty;
                provenance.Clear(12);
                lines[0].text = safetyQ;
                string restored = Composed(13);
                lines[0].text = stashQ;
                string directInside = Composed(13);
                assert(restored == "Safety : [Z]" && directInside == stashQ,
                    $"CT2b: a ClearControlTips inside the coroutine's frames must keep its restored text rewritten while a mod's own text on that line stays as written (restored '{restored}', direct '{directInside}').");

                Begin("Reload : [E]");
                lines[0].text = string.Empty;
                provenance.Clear(20);
                lines[0].text = "Reload : [E]";
                string afterWindow = Composed(21);
                assert(afterWindow == "Reload : [E]",
                    $"CT2b: a ClearControlTips after the coroutine's last frame must forget every record, so a mod's text equal to the old tip stays as written (got '{afterWindow}').");

                const string firstText = "Reload : [E]";
                const string multipleText = "Drop Rifle : [G]";
                // Frame 12: ChangeControlTipMultiple writes line 0; the coroutine writes it back after frame 12's Update or
                // on frame 13, so a composition between the two reads the Multiple text.
                Begin(firstText);
                lines[0].text = multipleText;
                provenance.ChangeControlTipMultiple(lines, null, true, 12);
                string multipleWrote = Composed(12);
                assert(multipleWrote == "Drop Rifle : [V]",
                    $"CT2b: a ChangeControlTipMultiple inside the coroutine's frames must have its own text rewritten while the line holds it, before the coroutine's next write (got '{multipleWrote}').");
                lines[0].text = firstText;
                string coroutineRestore = Composed(13);
                assert(multipleWrote == "Drop Rifle : [V]" && coroutineRestore == "Reload : [X]",
                    $"CT2b: after ChangeControlTip then ChangeControlTipMultiple on the same line, both the Multiple text and the coroutine's restore must be rewritten (got '{multipleWrote}' then '{coroutineRestore}').");
                string forcedFinal = Composed(16);
                lines[0].text = multipleText;
                string staleMultiple = Composed(17);
                assert(forcedFinal == "Reload : [X]" && staleMultiple == multipleText,
                    $"CT2b: after the coroutine's last frame the forced text it wrote over an earlier Multiple must stay rewritten, and a mod's text equal to that Multiple text must stay as written (got '{forcedFinal}' then '{staleMultiple}').");

                // Frame 15, after the coroutine's last write (a caller in a coroutine or LateUpdate): the line keeps the
                // Multiple text for good.
                Begin(firstText);
                lines[0].text = multipleText;
                provenance.ChangeControlTipMultiple(lines, null, true, 15);
                string lastFrameInside = Composed(15);
                string lastFrameAfter = Composed(16);
                lines[0].text = firstText;
                string lastFrameOldTip = Composed(17);
                assert(lastFrameInside == "Drop Rifle : [V]" && lastFrameAfter == "Drop Rifle : [V]" && lastFrameOldTip == firstText,
                    $"CT2b: a ChangeControlTipMultiple on the coroutine's last frame after its last write must keep its text rewritten, and the forced text must no longer be vanilla's on that line (got '{lastFrameInside}', '{lastFrameAfter}' then '{lastFrameOldTip}').");

                // Frame 15 in Update, as EquipItem's ClearControlTips then ChangeControlTipMultiple: the coroutine's last
                // write follows and its text stays for good.
                Begin(firstText);
                lines[0].text = string.Empty;
                provenance.Clear(15);
                lines[0].text = multipleText;
                provenance.ChangeControlTipMultiple(lines, null, true, 15);
                lines[0].text = firstText;
                string updateForced = Composed(16);
                lines[0].text = multipleText;
                string updateMultiple = Composed(17);
                assert(updateForced == "Reload : [X]" && updateMultiple == multipleText,
                    $"CT2b: a ClearControlTips and ChangeControlTipMultiple on the coroutine's last frame before its last write must leave the forced text vanilla's after the window, and a mod's text equal to the Multiple text as written (got '{updateForced}' then '{updateMultiple}').");

                Begin(firstText);
                lines[0].text = multipleText;
                provenance.ChangeControlTipMultiple(lines, null, true, 20);
                string multipleAfter = Composed(21);
                lines[0].text = firstText;
                string oldTip = Composed(21);
                assert(multipleAfter == "Drop Rifle : [V]" && oldTip == "Reload : [E]",
                    $"CT2b: a ChangeControlTipMultiple after the coroutine's last frame must record its own text only (got '{multipleAfter}' then '{oldTip}').");

                Begin(firstText);
                lines[1].text = "Reload : [Q]";
                provenance.ChangeControlTip(lines, 1, false, 11);
                lines[0].text = string.Empty;
                provenance.Clear(12);
                lines[0].text = firstText;
                string moved = Composed(13);
                assert(moved == "Reload : [E] | Reload : [Z]",
                    $"CT2b: a later ChangeControlTip must replace the forced slot, so only its line is restored (got '{moved}').");

                lines[0].text = "Reload : [E]";
                lines[1].text = "Reload : [Q]";
                input.Provenance = null;
                string none = Composed(13);
                assert(none == "Reload : [E] | Reload : [Q]",
                    $"CT2b: with no provenance no raw line is rewritten (got '{none}').");

                var hud = new[] { new TextMeshProUGUI { text = "Scan : [RMB]" }, new TextMeshProUGUI { text = string.Empty } };
                var seeded = new ControlTipProvenance();
                seeded.Reset(hud);
                assert(seeded.Holds(0, "Scan : [RMB]", 0) && !seeded.Holds(0, "Scan : [LMB]", 0) && seeded.Holds(1, string.Empty, 0),
                    "CT2b: a new HUD must record the prefab's own line text as vanilla's, compared exactly.");
            }
            finally
            {
                ControlTipBindingGlyphs.Shutdown();
                Reset();
            }
        }

        // #1631 (SB1): [Elements] Control Tips under a theme that owns ControlTips. Never drops only the raw control-tip
        // rows (the cursor and producer prompts stay), a critical prompt brings them back as Vanilla would and its end
        // drops them again; Vanilla and Always keep them.
        private static void NeverDropsRawRowsUntilACriticalPrompt(Action<bool, string> assert)
        {
            if (ControlTipsVisibility.Mode == null)
            {
                var config = new ConfigFile(Path.Combine(Path.GetTempPath(), "ControlTipsRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
                {
                    SaveOnConfigSet = false,
                };
                ControlTipsVisibility.BindConfig(config);
            }
            ConfigFile settings = ControlTipsVisibility.Mode.ConfigFile;
            bool save = settings.SaveOnConfigSet;
            ControlTipsMode saved = ControlTipsVisibility.Mode.Value;
            settings.SaveOnConfigSet = false;
            HudCriticalPrompt.Clear();
            try
            {
                Reset();
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                HudSurfaceOwnership.Resolve();
                const string escape = "Mash [E] to escape (40%)";
                const string cursor = "[E] Open door";
                const string post = "[V] Exit camera";
                var composer = new PromptComposer(12, text => text?.Trim(), _ => false, text => text);
                var input = new PromptCompositionInput
                {
                    Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    Cursor = cursor,
                    Raw = new[] { new TextMeshProUGUI { text = escape } },
                    PostKeys = new List<string> { "camera" },
                    PostBlocks = new Dictionary<string, string[]> { ["camera"] = new[] { post } },
                };
                var rows = new string[12];

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
                input.HideRawControlTips = ControlTipsVisibility.HidesTips;
                int hidden = composer.Compose(in input, rows, out _);
                bool rawDropped = input.Owner.Kind == HudSurfaceOwnerKind.Y4ngzUi && hidden == 2
                    && rows[0] == cursor && rows[1] == post;

                HudCriticalPrompt.Begin("cook-fallback");
                input.HideRawControlTips = ControlTipsVisibility.HidesTips;
                int shown = composer.Compose(in input, rows, out _);
                bool rawBack = shown == 3 && rows[0] == cursor && rows[1] == escape && rows[2] == post;

                HudCriticalPrompt.End("cook-fallback");
                input.HideRawControlTips = ControlTipsVisibility.HidesTips;
                bool droppedAgain = composer.Compose(in input, rows, out _) == 2 && rows[1] == post;
                assert(rawDropped && rawBack && droppedAgain,
                    "SB1-C13a-themed: Never must drop only the raw control-tip rows, include them while a critical prompt is up and drop them again when it ends.");

                bool kept = true;
                foreach (ControlTipsMode mode in new[] { ControlTipsMode.Vanilla, ControlTipsMode.Always })
                {
                    ControlTipsVisibility.Mode.Value = mode;
                    input.HideRawControlTips = ControlTipsVisibility.HidesTips;
                    kept &= composer.Compose(in input, rows, out _) == 3 && rows[1] == escape;
                }
                assert(kept, "SB1-C13a-themed: Vanilla and Always must keep the raw control-tip rows.");
            }
            finally
            {
                HudCriticalPrompt.Clear();
                ControlTipsVisibility.Mode.Value = saved;
                settings.SaveOnConfigSet = save;
                Reset();
            }
        }

        private static void HoldSamplesTheLateSource(Action<bool, string> assert)
        {
            // Sample the actual mutable HUD image path that HoldRingRenderer.Tick reads.
            var hud = new HUDManager
            {
                holdFillAmount = 0.1f,
                holdInteractionFillAmount = new Image { fillAmount = 0.1f }
            };
            HoldRingSample sample = HoldRingSource.Sample(hud, true, true, 0.8f);
            hud.holdInteractionFillAmount.fillAmount = 0.73f;
            HoldRingSample late = HoldRingSource.Sample(hud, true, true, 0.55f);
            assert(sample.Visible && late.Visible && sample.Fill == 0.1f && late.Fill == 0.73f
                && late.Alpha == 0.55f && hud.holdFillAmount == 0.1f,
                $"CT3: a late direct HUD Image fill write must change the mirrored fill/alpha (fill {late.Fill}, alpha {late.Alpha}).");

            Image original = hud.holdInteractionFillAmount;
            hud.holdInteractionFillAmount = new Image { fillAmount = 0.41f };
            HoldRingSample replacement = HoldRingSource.Sample(hud, true, true, 0.6f);
            assert(replacement.Visible && replacement.Fill == 0.41f && original.fillAmount == 0.73f,
                "CT3: replacing the HUD hold Image must replace the source rather than retain the old image.");

            hud.holdFillAmount = 0f;
            hud.holdInteractionFillAmount.fillAmount = 0.35f;
            HoldRingSample fading = HoldRingSource.Sample(hud, true, true, 0.2f);
            HoldRingSample ended = HoldRingSource.Sample(hud, true, true, 0f);
            HoldRingSample hidden = HoldRingSource.Sample(hud, true, false, 0.55f);
            HoldRingSample stock = HoldRingSource.Sample(hud, false, true, 0.55f);
            hud.holdInteractionFillAmount.gameObject.activeInHierarchy = false;
            HoldRingSample inactive = HoldRingSource.Sample(hud, true, true, 0.55f);
            assert(fading.Visible && fading.Fill == 0.35f && fading.Alpha == 0.2f
                && !ended.Visible && !hidden.Visible && !stock.Visible
                && !inactive.Visible,
                "CT3: a fading hold remains mirrored until fade ends; HUD hide, owner loss and inactive source hide immediately.");
        }

        private static void StockClaimsHandBackOnEveryOwnerChange(Action<bool, string> assert)
        {
            Reset();
            const string ownerId = "ForeignHoldHud";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.ControlTips, ownerId);
            bool foreignLoaded = false;
            HudSurfaceOwnership.PluginLoadedProbe = id => id == ownerId && foreignLoaded;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
            var tip = new StockObject();
            var hold = new StockObject();
            var objects = new[] { tip, hold };
            var registry = new RefCountedSuppressionRegistry<StockObject>("control-tips");
            var outside = new StockObject();
            int tintCalls = 0;
            bool unbalancedTint = false;
            StockHudHandback.PresetTint = scoped =>
            {
                tintCalls++;
                if (tip.State != "stock" || hold.State != "stock" || StockHudHandback.MayTint(outside))
                    unbalancedTint = true;
                for (int i = 0; i < scoped.Length; i++)
                {
                    if (StockHudHandback.MayTint(scoped[i]))
                        ((StockObject)scoped[i]).State = "tinted";
                }
            };
            var claims = new PromptStockClaims<StockObject>(
                o =>
                {
                    o.Suppressed++;
                    o.State = "owned";
                    registry.Suppress(o, "y4ngzui-control-tips", target => target.Hidden,
                        (target, snapshot) => target.Hidden = true);
                },
                o =>
                {
                    o.Released++;
                    o.State = "stock";
                    registry.Release(o, "y4ngzui-control-tips",
                        (target, snapshot) => target.Hidden = (bool)snapshot);
                });
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            assert(tip.Suppressed == 2 && hold.Suppressed == 2 && tip.Released == 0 && hold.Released == 0,
                "CT4: the owned tip and hold must each be reasserted on refresh, not dropped by the registry round-start failsafe.");
            registry.Suppress(hold, "foreign-holder", target => target.Hidden,
                (target, snapshot) => target.Hidden = true);

            foreignLoaded = true;
            HudSurfaceOwnership.Resolve();
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.ThirdParty
                && tip.Released == 1 && hold.Released == 1
                && !tip.Hidden && hold.Hidden && registry.HolderCount(hold) == 1,
                "CT4: yielding to a foreign owner must release Y4NGZUI tip/hold claims but preserve the foreign hold suppression.");
            registry.Release(hold, "foreign-holder", (target, snapshot) => target.Hidden = (bool)snapshot);
            foreignLoaded = false;
            HudSurfaceOwnership.Resolve();
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            assert(tip.Suppressed == 3 && hold.Suppressed == 3 && tip.Released == 2 && hold.Released == 2,
                "CT4: hot-switching to Vanilla must hand back reacquired tip and hold claims.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            claims.Sync(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ControlTips), objects);
            claims.Release(); // shutdown/session or replaced HUD
            claims.Release(); // idempotent on repeat reset
            assert(tip.Suppressed == 4 && hold.Suppressed == 4
                && tip.Released == 3 && hold.Released == 3 && tintCalls == 3
                && !tip.Hidden && !hold.Hidden && registry.SuppressedCount == 0
                && !unbalancedTint && outside.State == null
                && tip.State == "tinted" && hold.State == "tinted",
                "CT4: stock handback must restore before preset tint, scope tint to released graphics, and release each claim exactly once.");
        }

        // #1523 (T1): the unthemed chrome and a theme's chrome restyle the stroke only.
        private static void ChromeChangesOnlyReticleStroke(Action<bool, string> assert)
        {
            Reset();
            var geometry = new ReticleSegment[ReticleGeometry.PoolSize];
            const float providerRadius = 18f;
            // A provider-chosen shotgun (rather than fallback pistol) is kept through a chrome switch.
            int count = ReticleGeometry.BuildWeapon(ReticleShape.Shotgun, providerRadius, geometry, 0);
            ReticleSegment original = geometry[0];
            ReticleChrome first = ReticleChrome.Unthemed(new UnityEngine.Color(0f, 0f, 1f, 1f));
            ReticleSegment firstDraw = first.ApplyStroke(original);
            ReticleChrome themed = ReticleChrome.Themed(UnityEngine.Color.white, new UnityEngine.Color(1f, 0f, 0f, 1f), 3f);
            ReticleSegment themedDraw = themed.ApplyStroke(original);
            int after = ReticleGeometry.BuildWeapon(ReticleShape.Shotgun, providerRadius, geometry, 0);
            assert(count == 6 && after == count && original.X != 0f
                && geometry[0].X == original.X && geometry[0].Y == original.Y
                && firstDraw.X == original.X && themedDraw.X == original.X
                && firstDraw.Y == original.Y && themedDraw.Y == original.Y
                && firstDraw.RotationDegrees == original.RotationDegrees && themedDraw.RotationDegrees == original.RotationDegrees,
                "CT5: a chrome switch must preserve provider shotgun segment count, radius, placement and angle.");
            assert(first.StrokeScale == 1f && firstDraw.Width == original.Width && firstDraw.Height == original.Height,
                "CT5: the unthemed chrome must keep the provider's authored shotgun stroke.");
        }

        private static void PromptFitsContractedReservation(Action<bool, string> assert)
        {
            Reset();
            const float viewportWidth = 1920f;
            const float contractedEdge = 404f;
            float baseTop = PromptPresentationPolicy.BaseTop;
            float reservedTop = PromptPresentationPolicy.StackTop(baseTop, contractedEdge);
            float releasedTop = PromptPresentationPolicy.StackTop(baseTop, 0f);
            float rightEdge = viewportWidth - PromptPresentationPolicy.RightMargin;
            float leftEdge = rightEdge - PromptPresentationPolicy.ColumnWidth;
            assert(PromptPresentationPolicy.ColumnWidth <= 460f && leftEdge >= 1460f && rightEdge <= 1896f,
                $"CT6: 1080-unit Contracted lane must retain max 460 width and right 24 margin (x {leftEdge}..{rightEdge}).");
            assert(reservedTop >= contractedEdge && reservedTop > baseTop && releasedTop == baseTop,
                $"CT6: active card must push prompts below its reserved top, then return to resting top ({reservedTop} -> {releasedTop}).");
        }

        private static void PresetTintRespectsPromptAndRawOwnership(Action<bool, string> assert)
        {
            Reset();
            HudSurfaceOwner stock = HudSurfaceOwner.Stock;
            HudSurfaceOwner owned = HudSurfaceOwner.Y4ngzUi;
            HudSurfaceOwner foreign = HudSurfaceOwner.ThirdParty(ForeignOwner);
            assert(PromptPresentationPolicy.BlocksPresetTint(true, false, stock)
                && PromptPresentationPolicy.BlocksPresetTint(true, false, owned)
                && PromptPresentationPolicy.BlocksPresetTint(true, false, foreign)
                && PromptPresentationPolicy.BlocksPresetTint(false, true, owned)
                && PromptPresentationPolicy.BlocksPresetTint(false, true, foreign)
                && !PromptPresentationPolicy.BlocksPresetTint(false, true, stock)
                && !PromptPresentationPolicy.BlocksPresetTint(false, false, owned)
                && !PromptPresentationPolicy.BlocksPresetTint(false, false, foreign),
                "CT7: preset tint must skip the prompt-owned subtree and nonstock raw tip/hold targets without blocking unrelated HUD or stock targets.");
        }

        private static void ScopedHandbackTintsOnlyStockHold(Action<bool, string> assert)
        {
            Reset();
            var hold = new StockObject { State = "owned" };
            var unrelated = new StockObject { State = "owned" };
            int callbacks = 0;
            bool stockRestoredBeforeTint = false;
            bool leakedScopeOrOwnership = false;
            StockHudHandback.PresetTint = _ =>
            {
                callbacks++;
                bool tintHold = PromptPresentationPolicy.ShouldTintStockHold(HudSurfaceOwner.Stock, hold);
                if (callbacks == 1)
                {
                    stockRestoredBeforeTint = hold.State == "stock" && tintHold;
                    if (tintHold)
                        hold.State = "tinted";
                }
                else if (tintHold)
                {
                    leakedScopeOrOwnership = true;
                }
                if (PromptPresentationPolicy.ShouldTintStockHold(HudSurfaceOwner.Stock, unrelated)
                    && callbacks == 1)
                    leakedScopeOrOwnership = true;
                if (PromptPresentationPolicy.ShouldTintStockHold(HudSurfaceOwner.Y4ngzUi, hold)
                    || PromptPresentationPolicy.ShouldTintStockHold(HudSurfaceOwner.ThirdParty(ForeignOwner), hold)
                    || PromptPresentationPolicy.ShouldTintStockHold(HudSurfaceOwner.Stock, null))
                    leakedScopeOrOwnership = true;
            };
            StockHudHandback.HandBack(new object[] { hold }, () => hold.State = "stock");
            StockHudHandback.HandBack(new object[] { unrelated }, () => unrelated.State = "stock");
            assert(callbacks == 2 && stockRestoredBeforeTint && !leakedScopeOrOwnership
                && hold.State == "tinted" && unrelated.State == "stock",
                "CT8: only the stock-owned hold in the active handback scope may tint, after its stock color is restored.");
        }

        // #1523 (S10): Hairline's ControlTips renderer serves two consumer views. The reticle's root keeps its
        // code chrome even were it the prompt host too (the prefab's stock claim would hide the reticle).
        private static void ControlTipsRootPicksTheView(Action<bool, string> assert)
        {
            assert(PromptPresentationPolicy.RootView(reticleRoot: true, promptHost: false) == ControlTipsRootView.Reticle
                && PromptPresentationPolicy.RootView(reticleRoot: true, promptHost: true) == ControlTipsRootView.Reticle,
                "CT9: a CombatReticleHud root must get the reticle attachment, never the prompt's prefab.");
            assert(PromptPresentationPolicy.RootView(reticleRoot: false, promptHost: true) == ControlTipsRootView.Prompt,
                "CT9: the prompt overlay's host must get the ControlTips prefab view.");
            assert(PromptPresentationPolicy.RootView(reticleRoot: false, promptHost: false) == ControlTipsRootView.None,
                "CT9: a root that is neither view must keep its own drawing.");
        }

        // The prefab column never runs into the Tips stack: a row is kept only while its caps clear the stack's ink.
        private static void PrefabRowBudgetStaysInRange(Action<bool, string> assert)
        {
            const float box = PromptPrefabReplay.AuthoredBoxHeight;
            bool inRange = true;
            bool monotone = true;
            int previous = int.MaxValue;
            for (float top = -2000f; top <= 2000f; top += 3.7f)
            {
                int budget = PromptPrefabReplay.RowBudget(top, box);
                inRange &= budget >= 1 && budget <= PromptPrefabReplay.MaxRows;
                monotone &= budget <= previous;
                previous = budget;
            }
            assert(inRange, "CT10: the row budget must stay within 1..MaxRows for any column top.");
            assert(monotone, "CT10: a lower column top (a bigger reservation) must never yield a larger row budget.");

            int unknown = PromptPrefabReplay.RowBudget(float.NaN, box);
            int buried = PromptPrefabReplay.RowBudget(box, box);
            assert(unknown == 1 && buried == 1,
                $"CT10: a NaN column top and a column buried under the stack must read as one row (got {unknown} and {buried}).");

            // Row n stays while its caps bottom is at or above the stack's ink top, and goes once they cross it.
            float inkTop = box - PromptPrefabReplay.TipsStackInkTopAboveBottom;
            bool boundary = true;
            for (int n = 2; n <= PromptPrefabReplay.MaxRows; n++)
            {
                float edge = inkTop - PromptPrefabReplay.LineInkBottom - (n - 1) * PromptPrefabReplay.LinePitch;
                boundary &= PromptPrefabReplay.RowBudget(edge - 0.01f, box) >= n
                    && PromptPrefabReplay.RowBudget(edge + 0.01f, box) < n;
            }
            assert(boundary, "CT10: each row must stay while its caps clear the stack's ink and go once they cross it.");
        }

        // Lines whose rows pass the budget are the composer's lowest-priority tail: they go inactive whole, in order,
        // the head stays, and a steady frame never toggles a line it measured before.
        private static void PrefabReplayKeepsTheComposerHead(Action<bool, string> assert)
        {
            var lines = new string[PromptPrefabReplay.MaxLines];
            for (int i = 0; i < lines.Length; i++)
                lines[i] = "Line " + i;
            var rows = new PromptPrefabReplay.RowMemory();
            var tipRows = new ControlTipRow[PromptPrefabReplay.MaxLines];
            var view = new RecordingControlTipsView();
            var shown = new HoldRingSample(0.4f, 0.7f);
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, lines.Length, 8, 0.6f, 1f, 0.6f, 0f, PromptCursorState.Active,
                new UnityEngine.Vector2(12f, -30f), shown, "Grab : [E]");
            bool head = true;
            for (int i = 0; i < 8; i++)
                head &= view.Active[i] && view.Text[i] == lines[i] && view.Alpha[i] == 0.6f;
            bool tail = !view.Active[8] && !view.Active[9] && !view.Active[10] && !view.Active[11];
            assert(head && tail,
                "CT10: with 12 one-row lines and a budget of 8 rows, lines 0-7 must stay active at the overlay's alpha and 8-11 go inactive.");
            assert(view.CursorWrites == 1 && view.CursorVisible && view.CursorHold == 0.4f
                && view.CursorPoint.x == 12f && view.CursorPoint.y == -30f && view.CursorText == "Grab : [E]",
                "CT10: an active cursor must be shown at its point with the hold sample's fill and the cursor tip text.");

            view.LineWrites = 0;
            view.Flips = 0;
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, lines.Length, 8, 0.6f, 1f, 0.6f, 0f, PromptCursorState.Active,
                new UnityEngine.Vector2(12f, -30f), shown, "Grab : [E]");
            assert(view.LineWrites == PromptPrefabReplay.MaxLines && view.Flips == 0,
                $"CT10: a steady frame must write each line once and turn none on or off, the measured overflow included (writes {view.LineWrites}, flips {view.Flips}).");

            // Wrapped lines: rows add up in order and the first line that would pass the budget ends the column.
            lines[0] = "Long 0";
            lines[2] = "Long 2";
            view = new RecordingControlTipsView { Wrap = text => text.StartsWith("Long", StringComparison.Ordinal) ? 2 : 1 };
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 5, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            bool exact = view.Active[0] && view.Active[1] && view.Active[2] && !view.Active[3] && !view.Active[4];
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 4, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            bool whole = view.Active[0] && view.Active[1] && !view.Active[2] && !view.Active[3] && !view.Active[4];
            assert(exact && whole,
                $"CT10: wrapped lines must fill the row budget in order, never a half line, and a line that fits after one that does not must stay off (exact {exact}, whole {whole}).");

            view.Flips = 0;
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 5, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 5, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            assert(view.Flips == 1 && view.Active[2] && !view.Active[3],
                $"CT10: a column given room again must bring back exactly the line that fits, from the rows it measured before, and then hold (flips {view.Flips}).");

            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 1, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            assert(view.Active[0] && !view.Active[1],
                "CT10: the head line must show even when its rows alone pass the budget, as a column with no room always kept it.");

            // A new view (a theme switch) is measured afresh: the old view wrapped "Long 2" to two rows, which would
            // keep it off in a three-row budget; the new one draws every line in one.
            view = new RecordingControlTipsView();
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 5, 3, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            assert(view.Active[0] && view.Active[1] && view.Active[2] && !view.Active[3],
                "CT10: a new view must be measured with its own wrap, never the rows remembered from the old one.");

            lines[0] = "Line 0";
            lines[1] = "   ";
            lines[2] = "Line 2";
            view = new RecordingControlTipsView();
            PromptPrefabReplay.Replay(view, rows, lines, tipRows, 3, 8, 1f, 1f, 1f, 0f, PromptCursorState.Hidden,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
            assert(view.Active[0] && !view.Active[1] && view.Active[2] && !view.Active[3]
                && view.Text[3] == string.Empty && view.Text[11] == string.Empty,
                "CT10: a blank line and every line past the composed count must be inactive and empty.");
            assert(!view.CursorVisible && view.CursorHold == 0f && view.CursorText == string.Empty,
                "CT10: a hidden cursor must hide, and a stale completed hold (alpha 0) must show no fill.");
        }

        // The host moves Lines down to the shared stack's reservation (1080-reference units from the canvas
        // top) and never above its authored top.
        private static void PrefabColumnFollowsTheReservation(Action<bool, string> assert)
        {
            float authored = PromptPrefabReplay.LinesTop;
            // 1920x1080: the Expand canvas is 900 x 506.25 u; 2560x1080: 1066.67 x 450 u.
            const float sixteenNine = PromptPrefabReplay.AuthoredBoxHeight / 1080f;
            const float wide = 450f / 1080f;
            // Any reservation below the authored top (here twice its depth, so the narrower 21:9 box still sits
            // below it), and a letter-box inset smaller than its push.
            const float push = PromptPrefabReplay.LinesTop;
            const float inset = push / 2f;
            float dockedReference = (authored + push) / sixteenNine;
            float none = PromptPrefabReplay.ColumnTop(0f, sixteenNine, 0f);
            float high = PromptPrefabReplay.ColumnTop(authored / sixteenNine / 2f, sixteenNine, 0f);
            float insetNone = PromptPrefabReplay.ColumnTop(0f, sixteenNine, inset);
            assert(none == authored && high == authored && insetNone == authored,
                $"CT11: with no reservation below it the column must stay at its authored top {authored} (got {none}, {high}, {insetNone}).");

            float docked = PromptPrefabReplay.ColumnTop(dockedReference, sixteenNine, 0f);
            float letterboxed = PromptPrefabReplay.ColumnTop(dockedReference, sixteenNine, inset);
            float ultrawide = PromptPrefabReplay.ColumnTop(dockedReference, wide, 0f);
            assert(Math.Abs(docked - (authored + push)) < 1e-3f
                && Math.Abs(letterboxed - (authored + push - inset)) < 1e-3f
                && Math.Abs(ultrawide - dockedReference * wide) < 1e-3f,
                $"CT11: a reservation must move the column to it in the box's units (docked {docked}, letter-boxed {letterboxed}, 21:9 {ultrawide}).");
        }

        // Vanilla's cursor icon and hold outline are hidden only while the prefab draws: claimed once,
        // reasserted while held, handed back on unbind, and a new HUD's object replaces the old one's claim.
        private static void VanillaClaimHoldsWhileBoundAndHandsBack(Action<bool, string> assert)
        {
            var log = new List<string>();
            var claim = new PromptVanillaClaim<StockObject>(
                target => { target.Suppressed++; log.Add("claim " + target.State); },
                target => { target.Suppressed++; log.Add("reassert " + target.State); },
                target => { target.Released++; log.Add("release " + target.State); });
            var icon = new StockObject { State = "icon" };
            var next = new StockObject { State = "next" };

            claim.Sync(false, icon);
            bool idle = log.Count == 0 && claim.Target == null;
            claim.Sync(true, icon);
            claim.Sync(true, icon);
            assert(idle && log.Count == 2 && log[0] == "claim icon" && log[1] == "reassert icon"
                && ReferenceEquals(claim.Target, icon),
                "CT12: the icon must be claimed only while bound, once, then reasserted each sync.");

            claim.Sync(true, next);
            assert(log.Count == 4 && log[2] == "release icon" && log[3] == "claim next",
                "CT12: a new HUD's object must hand the old claim back before it is claimed.");

            claim.Sync(true, null);
            claim.Sync(true, icon);
            claim.Sync(false, icon);
            claim.Release();
            claim.Sync(false, icon);
            assert(log.Count == 7 && log[4] == "release next" && log[5] == "claim icon" && log[6] == "release icon"
                && claim.Target == null && icon.Suppressed == 3 && icon.Released == 2
                && next.Suppressed == 1 && next.Released == 1,
                $"CT12: a lost object or an unbind must hand the claim back exactly once ({string.Join(", ", log)}).");
        }

        // A view that draws key pictures gets each composed line as its label, its key, its hold and the local bind
        // behind the key, for every line whatever the row budget.
        private static void TipRowsCarryTheLocalBind(Action<bool, string> assert)
        {
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                ControlTipRow drop = ControlTipBindingGlyphs.Describe("Drop shotgun : [G]");
                assert(drop.Label == "Drop shotgun" && drop.Token == "G" && !drop.Hold,
                    $"CT13: 'Drop shotgun : [G]' must split into the label 'Drop shotgun' and the key G, not held ('{drop.Label}', '{drop.Token}', {drop.Hold}).");
                ControlTipRow inspect = ControlTipBindingGlyphs.Describe("Inspect: [Z]");
                assert(inspect.Label == "Inspect" && inspect.Token == "Z",
                    $"CT13: 'Inspect: [Z]' must split into 'Inspect' and Z ('{inspect.Label}', '{inspect.Token}').");
                ControlTipRow charge = ControlTipBindingGlyphs.Describe("Charge : [LMB] (Hold)");
                assert(charge.Label == "Charge" && charge.Token == "LMB" && charge.Hold,
                    $"CT13: a line ending in (Hold) must mark its key held ('{charge.Label}', '{charge.Token}', {charge.Hold}).");
                ControlTipRow emote = ControlTipBindingGlyphs.Describe("Emote Wheel : [`]");
                assert(emote.Label == "Emote Wheel" && emote.Token == "`",
                    $"CT13: the backtick key must come through as its own key ('{emote.Label}', '{emote.Token}').");
                ControlTipRow swap = ControlTipBindingGlyphs.Describe("Switch gun : [LEFT/RIGHT]");
                assert(swap.Label == "Switch gun" && swap.Token == "LEFT/RIGHT",
                    $"CT13: a key naming two keys must come through as written ('{swap.Label}', '{swap.Token}').");
                ControlTipRow mash = ControlTipBindingGlyphs.Describe("Mash [E] to escape (40%)");
                ControlTipRow full = ControlTipBindingGlyphs.Describe("Hands full");
                assert(mash.Token == null && mash.Label == "Mash [E] to escape (40%)" && !mash.Hold && mash.Path == null
                    && full.Token == null && full.Label == "Hands full" && !full.Hold && full.Path == null,
                    $"CT13: a line whose key is not at its end, and a line with no key, must stay whole as the label with no key ('{mash.Label}', '{mash.Token}'; '{full.Label}', '{full.Token}').");

                var local = new InputActionAsset();
                InputAction discard = local.AddAction("Discard",
                    new InputBinding("<Keyboard>/g", "G"),
                    new InputBinding("<Gamepad>/buttonEast", "B"));
                local.AddAction("ActivateItem",
                    new InputBinding("<Mouse>/leftButton", "LMB"),
                    new InputBinding("<Gamepad>/rightTrigger", "RT"));
                ControlTipBindingGlyphs.Refresh(local, false);
                const string raw = "Drop shotgun : [G]";
                ControlTipRow keyboard = ControlTipBindingGlyphs.Describe(ControlTipBindingGlyphs.Rewrite(raw));
                assert(keyboard.Token == "G" && keyboard.Path == "<Keyboard>/g" && !keyboard.Pad,
                    $"CT13: with Discard on G the drop tip must name the keyboard's G key ('{keyboard.Token}', '{keyboard.Path}', pad {keyboard.Pad}).");

                ControlTipRow coloured = ControlTipBindingGlyphs.Describe("<color=#FF0000>" + raw + "</color>");
                assert(coloured.Label == keyboard.Label && coloured.Token == keyboard.Token && coloured.Path == keyboard.Path
                    && coloured.Hold == keyboard.Hold && coloured.Pad == keyboard.Pad,
                    $"CT13: a colour-tagged tip must read as the same tip without its tags ('{coloured.Label}', '{coloured.Token}', '{coloured.Path}').");
                ControlTipRow recoloured = ControlTipBindingGlyphs.Describe("<color=#00FF00>" + raw + "</color>");
                assert(ReferenceEquals(recoloured.Label, coloured.Label) && ReferenceEquals(recoloured.Token, coloured.Token),
                    "CT13: the same tip in another colour must reuse the label and key strings it was described with, not split them again.");

                var composer = new PromptComposer(PromptPrefabReplay.MaxLines, text => text?.Trim(), _ => false, text => text);
                var composed = new string[PromptPrefabReplay.MaxLines];
                var input = new PromptCompositionInput
                {
                    Owner = HudSurfaceOwner.Y4ngzUi,
                    Cursor = "Grab : [E]",
                    Persistent = new Dictionary<string, string> { ["tablet"] = "Activate tablet : [F]" }
                };
                composer.Compose(in input, composed, out _);
                bool cursorLed = composer.CursorLine && composed[0] == "Grab : [E]";
                input.Cursor = null;
                composer.Compose(in input, composed, out bool available);
                assert(cursorLed && !composer.CursorLine && available && composed[0] == "Activate tablet : [F]",
                    $"CT13: line 0 must count as the cursor tip only while the cursor text leads it, not whenever a registered prompt offers an action (led {cursorLed}, then {composer.CursorLine}, action {available}).");
                ControlTipRow grab = ControlTipBindingGlyphs.Describe("Grab : [E]");
                ControlTipRow marked = grab.AsCursor();
                assert(marked.Cursor && !grab.Cursor && ReferenceEquals(marked.Label, grab.Label)
                    && ReferenceEquals(marked.Token, grab.Token) && marked.Path == grab.Path,
                    "CT13: the cursor mark must keep the row's label, key and path and leave the cached row unmarked.");

                ControlTipRow literal = ControlTipBindingGlyphs.Describe("Open menu : [TAB]");
                assert(literal.Token == "TAB" && literal.Path == null,
                    $"CT13: a key no bind stands behind ([TAB]) must carry no path ('{literal.Path}').");

                InputBinding rebind = discard.bindings[0];
                rebind.display = "H";
                rebind.effectivePath = "<Keyboard>/h";
                discard.bindings[0] = rebind;
                InputSystem.NotifyBindingChanged(discard);
                bool rebound = ControlTipBindingGlyphs.Refresh(local, false);
                ControlTipRow moved = ControlTipBindingGlyphs.Describe(ControlTipBindingGlyphs.Rewrite(raw));
                assert(rebound && moved.Token == "H" && moved.Path == "<Keyboard>/h" && !moved.Pad,
                    $"CT13: after a rebind to H the same drop tip, with no new pickup, must name the H key ('{moved.Token}', '{moved.Path}').");

                // Enter and numpad Enter show the same name: only the path tells the two keys apart.
                rebind.display = "Enter";
                rebind.effectivePath = "<Keyboard>/enter";
                discard.bindings[0] = rebind;
                InputSystem.NotifyBindingChanged(discard);
                ControlTipBindingGlyphs.Refresh(local, false);
                string enterLine = "<color=#00FF00>" + ControlTipBindingGlyphs.Rewrite(raw) + "</color>";
                ControlTipRow enter = ControlTipBindingGlyphs.Describe(enterLine);
                rebind.effectivePath = "<Keyboard>/numpadEnter";
                discard.bindings[0] = rebind;
                InputSystem.NotifyBindingChanged(discard);
                bool pathOnly = ControlTipBindingGlyphs.Refresh(local, false);
                ControlTipRow numpad = ControlTipBindingGlyphs.Describe(ControlTipBindingGlyphs.Rewrite(raw));
                ControlTipRow numpadColoured = ControlTipBindingGlyphs.Describe(enterLine);
                assert(pathOnly && enter.Path == "<Keyboard>/enter" && numpad.Token == "Enter"
                    && numpad.Path == "<Keyboard>/numpadEnter" && numpadColoured.Path == "<Keyboard>/numpadEnter",
                    $"CT13: a rebind between two keys of the same name must still move the drop tip, coloured or not, to the new key ('{enter.Path}' to '{numpad.Path}', coloured '{numpadColoured.Path}').");

                bool flipped = ControlTipBindingGlyphs.Refresh(local, true);
                ControlTipRow pad = ControlTipBindingGlyphs.Describe(ControlTipBindingGlyphs.Rewrite(raw));
                assert(flipped && pad.Token == "B" && pad.Path == "<Gamepad>/buttonEast" && pad.Pad,
                    $"CT13: on a controller the drop tip must name the pad's B button ('{pad.Token}', '{pad.Path}', pad {pad.Pad}).");

                var lines = new string[PromptPrefabReplay.MaxLines];
                var tipRows = new ControlTipRow[PromptPrefabReplay.MaxLines];
                for (int i = 0; i < lines.Length; i++)
                {
                    lines[i] = "Tip " + i + " : [B]";
                    tipRows[i] = ControlTipBindingGlyphs.Describe(lines[i]);
                }
                var memory = new PromptPrefabReplay.RowMemory();
                var drawn = new RecordingTipRowsView();
                const float entrance = 0.5f;
                const float idle = 0.8f;
                const float quiet = 2.5f;
                HudOpacity.Store(0.5f);
                bool once = true;
                for (int replay = 0; replay < 2; replay++)
                {
                    drawn.ActiveWrites = 0;
                    PromptPrefabReplay.Replay(drawn, memory, lines, tipRows, lines.Length, 8, PromptPrefabReplay.LineAlpha(entrance, idle, new ControlTipIdle()),
                        entrance, idle, quiet, PromptCursorState.Active, new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
                    once &= drawn.RowsCalls == replay + 1 && drawn.RowsCount == PromptPrefabReplay.MaxLines
                        && ReferenceEquals(drawn.Rows, tipRows) && drawn.CursorWritesAtRows == replay && drawn.CursorWrites == replay + 1;
                }
                assert(once,
                    $"CT13: a view that draws key pictures must get all twelve lines' rows once per replay, before the cursor, past an 8-row budget (calls {drawn.RowsCalls}, count {drawn.RowsCount}).");
                assert(drawn.ActiveWrites == 8 && drawn.ActiveLines == 8,
                    $"CT13: the rows must not change the budget: exactly 8 of the twelve lines are written active (writes {drawn.ActiveWrites}, active {drawn.ActiveLines}).");
                assert(drawn.Entrance == entrance && drawn.Idle == idle && drawn.Quiet == quiet,
                    $"CT13: the entrance and inactivity fades must reach the view apart, not multiplied, with the overlay's quiet seconds beside them (entrance {drawn.Entrance}, idle {drawn.Idle}, quiet {drawn.Quiet}).");
                assert(Math.Abs(drawn.LineAlpha - 0.2f) <= 1e-6f,
                    $"CT13: at HUD opacity 0.5 the lines must take the overlay's line alpha, the entrance 0.5 times the idle 0.8 with the opacity taken once, 0.2 (got {drawn.LineAlpha}; 0.4 is no opacity, 0.1 the opacity twice).");

                var plain = new RecordingControlTipsView();
                PromptPrefabReplay.Replay(plain, new PromptPrefabReplay.RowMemory(), lines, tipRows, lines.Length, 8, 1f, 1f, 1f, 0f,
                    PromptCursorState.Active, new UnityEngine.Vector2(0f, 0f), new HoldRingSample(1f, 0f), null);
                int plainActive = 0;
                for (int i = 0; i < PromptPrefabReplay.MaxLines; i++)
                    plainActive += plain.Active[i] ? 1 : 0;
                assert(plainActive == 8 && plain.Active[7] && !plain.Active[8] && plain.CursorWrites == 1,
                    $"CT13: a view without key pictures must replay its lines and cursor as before (active {plainActive}, cursor writes {plain.CursorWrites}).");
            }
            finally
            {
                HudOpacity.Store(1f);
                ControlTipBindingGlyphs.Shutdown();
            }
        }

        // A bind on [ or ] is written between the line's own brackets, "[[]" and "[]]"; the line must still split into its
        // label and that one bracket on the bind's path, so the column draws the bracket's word cap beside the label, which
        // ends in (HOLD) for a held line.
        private static void BracketKeysCarryTheirBind(Action<bool, string> assert)
        {
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                var local = new InputActionAsset();
                local.AddAction("Discard", new InputBinding("<Keyboard>/leftBracket", "["));
                local.AddAction("ItemTertiaryUse", new InputBinding("<Keyboard>/rightBracket", "]"));
                ControlTipBindingGlyphs.Refresh(local, false);

                (string Raw, string Line, string Label, string Token, string Path, bool Hold, string Word)[] binds =
                {
                    ("Drop shotgun : [G]", "Drop shotgun : [[]", "Drop shotgun", "[", "<Keyboard>/leftBracket", false, "L BRACKET"),
                    ("Drop shotgun : [G] (Hold)", "Drop shotgun : [[] (Hold)", "Drop shotgun", "[", "<Keyboard>/leftBracket", true, "L BRACKET"),
                    ("Reload : [E]", "Reload : []]", "Reload", "]", "<Keyboard>/rightBracket", false, "R BRACKET"),
                    ("Reload : [E] (Hold)", "Reload : []] (Hold)", "Reload", "]", "<Keyboard>/rightBracket", true, "R BRACKET"),
                };
                var rows = new ControlTipRow[binds.Length];
                for (int i = 0; i < binds.Length; i++)
                {
                    var (raw, line, label, token, path, hold, _) = binds[i];
                    string rewritten = ControlTipBindingGlyphs.Rewrite(raw);
                    assert(rewritten == line,
                        $"CT14: '{raw}' with its action bound to {path} must be rewritten to '{line}' (got '{rewritten}').");
                    ControlTipRow split = ControlTipBindingGlyphs.Describe(rewritten);
                    rows[i] = split;
                    assert(split.Label == label && split.Token == token && split.Path == path && split.Hold == hold && !split.Pad,
                        $"CT14: '{line}' must split into the label '{label}' and the key '{token}' on {path}, hold {hold} "
                        + $"(got '{split.Label}', '{split.Token ?? "(no key)"}', '{split.Path ?? "(no path)"}', hold {split.Hold}).");
                }

                var column = new Y4NGZUI.Themes.Immersive.VisorTipColumn();
                column.Set(rows, 0, rows.Length, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
                assert(column.Count == binds.Length, $"CT14: the four bracket lines must make four rows (got {column.Count}).");
                for (int i = 0; i < binds.Length && i < column.Count; i++)
                {
                    ref readonly var shown = ref column.Row(i);
                    string label = binds[i].Label.ToUpperInvariant() + (binds[i].Hold ? " (HOLD)" : string.Empty);
                    assert(shown.Label.Text == label && shown.HasPicture
                        && shown.Picture.Cell == Y4NGZUI.Themes.Immersive.VisorTipCell.Keycap && shown.Picture.Text.Text == binds[i].Word,
                        $"CT14: '{binds[i].Line}' must draw the row {label} with the {binds[i].Word} key cap, not a label-only row "
                        + $"(got {shown.Label.Text} with {VisorTipRows.Shown(in shown)}).");
                }

                ControlTipRow drop = ControlTipBindingGlyphs.Describe("Drop : [G]");
                assert(drop.Label == "Drop" && drop.Token == "G" && !drop.Hold,
                    $"CT14: 'Drop : [G]' beside the bracket binds must still split into 'Drop' and G (got '{drop.Label}', '{drop.Token ?? "(no key)"}', hold {drop.Hold}).");
                foreach (string whole in new[] { "Mash [E] to escape (40%)", "Press [[] to open", "Press []] to open" })
                {
                    ControlTipRow mid = ControlTipBindingGlyphs.Describe(whole);
                    assert(mid.Label == whole && mid.Token == null && !mid.Hold && mid.Path == null,
                        $"CT14: '{whole}', whose key is not at its end, must stay whole as the label with no key (got '{mid.Label}', '{mid.Token ?? "(no key)"}').");
                }
            }
            finally
            {
                ControlTipBindingGlyphs.Shutdown();
            }
        }

        // The game writes a held item's hold action with (Hold) after its key: the Maneater baby's tool tip
        // 'Rock : [RMB] (Hold)', which HUDManager writes as [LMB] on a keyboard. Through the overlay's rewrite and split, the
        // column's row reads the label and (HOLD) beside the key cap of the player's bind, before and after a rebind; the
        // line without (Hold) has no mark, and a hold line with empty brackets reads its label and (HOLD) with no picture.
        private static void HoldLinesKeepTheirMark(Action<bool, string> assert)
        {
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                var local = new InputActionAsset();
                InputAction activate = local.AddAction("ActivateItem", new InputBinding("<Keyboard>/f", "F"));
                ControlTipBindingGlyphs.Refresh(local, false);

                const string held = "Rock : [LMB] (Hold)";
                const string tapped = "Rock : [LMB]";
                (string Key, string Path)[] binds = { ("F", "<Keyboard>/f"), ("V", "<Keyboard>/v") };
                var column = new Y4NGZUI.Themes.Immersive.VisorTipColumn();
                for (int b = 0; b < binds.Length; b++)
                {
                    var (key, path) = binds[b];
                    string after = b == 0 ? string.Empty : " after the rebind";
                    if (b > 0)
                    {
                        InputBinding rebind = activate.bindings[0];
                        rebind.display = key;
                        rebind.effectivePath = path;
                        activate.bindings[0] = rebind;
                        InputSystem.NotifyBindingChanged(activate);
                        bool rebound = ControlTipBindingGlyphs.Refresh(local, false);
                        assert(rebound, $"CT15: a rebind of ActivateItem to {key} must refresh the tips' binds (refreshed {rebound}).");
                    }

                    string heldLine = ControlTipBindingGlyphs.Rewrite(held);
                    string tappedLine = ControlTipBindingGlyphs.Rewrite(tapped);
                    ControlTipRow[] rows = { ControlTipBindingGlyphs.Describe(heldLine), ControlTipBindingGlyphs.Describe(tappedLine) };
                    assert(heldLine == "Rock : [" + key + "] (Hold)" && rows[0].Hold && rows[0].Token == key && rows[0].Path == path
                        && tappedLine == "Rock : [" + key + "]" && !rows[1].Hold && rows[1].Token == key && rows[1].Path == path,
                        $"CT15: with ActivateItem on {key}{after}, '{held}' must be rewritten to 'Rock : [{key}] (Hold)' and split held on {path}, and '{tapped}' to 'Rock : [{key}]' not held "
                        + $"(got '{heldLine}', hold {rows[0].Hold}, '{rows[0].Token ?? "(no key)"}', '{rows[0].Path ?? "(no path)"}'; '{tappedLine}', hold {rows[1].Hold}, '{rows[1].Path ?? "(no path)"}').");

                    bool changed = column.Set(rows, 0, rows.Length, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
                    ref readonly var hold = ref column.Row(0);
                    ref readonly var tap = ref column.Row(1);
                    assert(changed && column.Count == 2 && hold.Label.Text == "ROCK (HOLD)" && hold.HasPicture
                        && hold.Picture.Cell == Y4NGZUI.Themes.Immersive.VisorTipCell.Keycap && hold.Picture.Text.Text == key,
                        $"CT15: with ActivateItem on {key}{after} the held line must draw the row ROCK (HOLD) beside the {key} key cap "
                        + $"(got changed {changed}, {column.Count} rows, '{hold.Label.Text}' with {VisorTipRows.Shown(in hold)}).");
                    assert(tap.Label.Text == "ROCK" && tap.HasPicture
                        && tap.Picture.Cell == Y4NGZUI.Themes.Immersive.VisorTipCell.Keycap && tap.Picture.Text.Text == key,
                        $"CT15: with ActivateItem on {key}{after} the same line without (Hold) must draw ROCK with no mark beside the {key} key cap "
                        + $"(got '{tap.Label.Text}' with {VisorTipRows.Shown(in tap)}).");
                }

                const string keyless = "Rock : [] (Hold)";
                ControlTipRow blank = ControlTipBindingGlyphs.Describe(ControlTipBindingGlyphs.Rewrite(keyless));
                bool laid = column.Set(new[] { blank }, 0, 1, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
                ref readonly var alone = ref column.Row(0);
                assert(blank.Label == "Rock" && blank.Token == string.Empty && blank.Hold && laid && column.Count == 1
                    && alone.Label.Text == "ROCK (HOLD)" && !alone.HasPicture,
                    $"CT15: '{keyless}', a hold line whose key shows nothing, must split held with an empty token and draw the row ROCK (HOLD) with no picture "
                    + $"(got '{blank.Label}', '{blank.Token ?? "(no key)"}', hold {blank.Hold}; changed {laid}, {column.Count} rows, '{alone.Label.Text}' with {VisorTipRows.Shown(in alone)}).");
            }
            finally
            {
                ControlTipBindingGlyphs.Shutdown();
            }
        }

        // [Elements] Control Tips on the Immersive column, through what the overlay and the attachment run: the composer
        // with Y4NGZUI's owner, ControlTipBindingGlyphs.Describe of each composed line with the cursor line marked, then
        // VisorTipColumn.Set from past the cursor line, which the cursor tip draws. Never drops the raw vanilla rows and
        // keeps the cursor, producer and player-menu rows, and a critical prompt brings the raw rows back; Vanilla draws
        // every row and the Idle Fade row runs; Always draws every row, holds the overlay's inactivity fade at 1 and resolves
        // the Idle Fade row to Never. The overlay's inactivity fade (PromptPrefabReplay.IdleAlpha) keeps its rule.
        private static void ColumnFollowsTheControlTipsSetting(Action<bool, string> assert)
        {
            using var settings = new VisorTipRows.IdleFadeScope();
            HudCriticalPrompt.Clear();
            ControlTipBindingGlyphs.Shutdown();
            ControlTipBindingGlyphs.Initialize();
            try
            {
                Reset();
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                HudSurfaceOwnership.Resolve();
                const string raw = "Scan : [RMB]";
                const string cursor = "Open door : [E]";
                const string menu = "Player Menu : [P]";
                const string post = "Exit camera : [V]";
                const string all = "SCAN, PLAYER MENU, EXIT CAMERA";
                const string kept = "PLAYER MENU, EXIT CAMERA";
                var composer = new PromptComposer(12, text => text?.Trim(), _ => false, text => text);
                var input = new PromptCompositionInput
                {
                    Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    Cursor = cursor,
                    Raw = new[] { new TextMeshProUGUI { text = raw } },
                    PlayerMenu = () => menu,
                    PostKeys = new List<string> { "camera" },
                    PostBlocks = new Dictionary<string, string[]> { ["camera"] = new[] { post } },
                };
                var lines = new string[12];
                var rows = new ControlTipRow[12];
                var column = new Y4NGZUI.Themes.Immersive.VisorTipColumn();

                // One composition under the saved mode, laid out as the attachment lays it out with the cursor tip shown:
                // the column's labels, top row first.
                string Labels()
                {
                    input.HideRawControlTips = ControlTipsVisibility.HidesTips;
                    int count = composer.Compose(in input, lines, out _);
                    for (int i = 0; i < rows.Length; i++)
                        rows[i] = ControlTipBindingGlyphs.Describe(lines[i]);
                    if (composer.CursorLine)
                        rows[0] = rows[0].AsCursor();
                    int start = count > 0 && rows[0].Cursor ? 1 : 0;
                    column.Set(rows, start, count - start, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
                    var labels = new string[column.Count];
                    for (int i = 0; i < labels.Length; i++)
                        labels[i] = column.Row(i).Label.Text;
                    return string.Join(", ", labels);
                }

                assert(input.Owner.Kind == HudSurfaceOwnerKind.Y4ngzUi,
                    $"CT16: the column's rows must be composed under Y4NGZUI's ControlTips owner (got {input.Owner.Kind}).");

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
                settings.Set(true, HudIdleMode.Follow, 4f, 0.3f, 0.5f);
                string vanilla = Labels();
                bool cursorLine = lines[0] == cursor && composer.CursorLine;
                var idleRow = new ControlTipIdle();
                float quiet = 0f;
                for (int i = 0; i < 36; i++)
                {
                    quiet += 0.125f;
                    idleRow.Step(0.125f, quiet, 1f, column.Count);
                }
                float rested = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f,
                    PromptPrefabReplay.IdleAlpha(quiet, true, ControlTipsVisibility.Pinned), idleRow);
                assert(vanilla == all && cursorLine && rested == 0.3f,
                    $"CT16: [Elements] Control Tips Vanilla must draw every row on the column, {all}, keep the cursor line for the cursor tip, and let the Idle Fade row rest the column at 0.3 after 4.5 s of quiet with an action on offer (got '{vanilla}', cursor line {cursorLine}, alpha {rested}).");

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
                string never = Labels();
                bool cursorKept = lines[0] == cursor && composer.CursorLine;
                HudCriticalPrompt.Begin("cook-fallback");
                string critical = Labels();
                HudCriticalPrompt.End("cook-fallback");
                string after = Labels();
                assert(never == kept && cursorKept && critical == all && after == kept,
                    $"CT16: [Elements] Control Tips Never must drop the raw vanilla rows from the column and keep the cursor line and the player-menu and producer rows ({kept}), bring the raw rows back while a critical prompt is up ({all}) and drop them again when it ends (got '{never}', cursor kept {cursorKept}, '{critical}', '{after}').");

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
                settings.Set(true, HudIdleMode.Hide, 4f, 0.3f, 0.5f);
                string always = Labels();
                bool held = PromptPrefabReplay.IdleAlpha(10f, false, ControlTipsVisibility.Pinned) == 1f;
                HudIdleMode mode = ControlTipIdle.Mode;
                assert(always == all && held && mode == HudIdleMode.Never,
                    $"CT16: [Elements] Control Tips Always must draw every row on the column ({all}), hold the overlay's inactivity fade at 1 after 10 s of quiet with no action on offer, and resolve the Idle Fade row to Never under Control tips Hide (got '{always}', fade held {held}, mode {mode}).");

                bool fade = PromptPrefabReplay.IdleAlpha(0f, false, false) == 1f && PromptPrefabReplay.IdleAlpha(3f, false, false) == 1f
                    && Math.Abs(PromptPrefabReplay.IdleAlpha(3.275f, false, false) - 0.5f) <= 1e-4f
                    && PromptPrefabReplay.IdleAlpha(3.6f, false, false) == 0f
                    && PromptPrefabReplay.IdleAlpha(10f, true, false) == 1f && PromptPrefabReplay.IdleAlpha(10f, false, true) == 1f;
                bool clock = PromptPrefabReplay.QuietSeconds(-1f, 5f) == 0f && PromptPrefabReplay.QuietSeconds(2f, 5f) == 3f
                    && PromptPrefabReplay.QuietSeconds(6f, 5f) == 0f;
                assert(fade && clock,
                    $"CT16: the overlay's inactivity fade must stay 1 through 3 s of quiet, pass 0.5 at 3.275 s on a smooth step and be 0 at 3.6 s, held at 1 by an action on offer or by Always; the quiet time must be 0 before any activity and never negative (fade {fade}, quiet time {clock}).");
            }
            finally
            {
                HudCriticalPrompt.Clear();
                ControlTipBindingGlyphs.Shutdown();
                Reset();
            }
        }

        private const float HairlineFrame = 0.125f;
        private const string HairlineCursorText = "Open door : [E]";
        private static readonly string[] HairlineLines = { "Scan : [RMB]", "Drop shotgun : [G]", "Player Menu : [P]" };

        // The Idle Fade "Control tips" row on Hairline's lines through what the overlay runs once a replay: ControlTipIdle.Step
        // on the overlay's quiet time, the ControlTips layer and the composed line count, then PromptPrefabReplay.LineAlpha
        // into PromptPrefabReplay.Replay. Frames of 1/8 s with the defaults (Delay 4, Resting Opacity 0.3, Fade 0.5). The
        // lines' alpha without the row is the HUD opacity of the entrance and inactivity fades' product.
        private static void HairlineLinesFollowTheIdleFadeRow(Action<bool, string> assert)
        {
            using var settings = new VisorTipRows.IdleFadeScope();
            HudCriticalPrompt.Clear();
            try
            {
                foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide })
                {
                    settings.Set(false, mode, 4f, 0.3f, 0.5f);
                    ControlTipIdle off = HairlineQuiet(48);
                    assert(ControlTipIdle.Mode == HudIdleMode.Never && HairlineUnchanged(off),
                        $"CT17: with Fade HUD when idle off, Control tips {mode} must leave Hairline's lines at their alpha without the row, the HUD opacity of the entrance and inactivity fades' product, bit for bit after 6 s of quiet (got {HairlineAlpha(off)}).");
                }

                foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Fade })
                {
                    settings.Set(true, mode, 4f, 0.3f, 0.5f);
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    HairlineIdle(row, ref quiet, 31);
                    float before = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 3);
                    float mid = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 2);
                    float rest = HairlineAlpha(row);
                    RecordingControlTipsView view = HairlineReplay(row, quiet);
                    bool replayed = view.Active[0] && view.Active[1] && view.Active[2]
                        && view.Alpha[0] == 0.3f && view.Alpha[1] == 0.3f && view.Alpha[2] == 0.3f;
                    assert(before == 1f && Math.Abs(mid - 0.65f) <= 1e-5f && rest == 0.3f && replayed,
                        $"CT17: Control tips {mode} with the defaults (Delay 4, Resting Opacity 0.3, Fade 0.5) must keep Hairline's lines at 1 through 3.875 s of quiet, blend them to 0.65 halfway through the fade at 4.25 s and replay every line at rest 0.3 from 4.5 s (got {before}, {mid}, {rest}, replayed {view.Alpha[0]}, {view.Alpha[1]}, {view.Alpha[2]}).");
                }

                settings.Set(true, HudIdleMode.Never, 4f, 0.3f, 0.5f);
                ControlTipIdle vanilla = HairlineQuiet(48);
                assert(ControlTipIdle.Mode == HudIdleMode.Never && HairlineUnchanged(vanilla),
                    $"CT17: Control tips Vanilla (Never) with Fade HUD when idle on must leave Hairline's lines at their alpha without the row, bit for bit, after 6 s of quiet (got {HairlineAlpha(vanilla)}).");

                settings.Set(true, HudIdleMode.Hide, 4f, 0.3f, 0.5f);
                {
                    ControlTipIdle halfHidden = HairlineQuiet(34);
                    float quiet = 0f;
                    var hidden = new ControlTipIdle();
                    HairlineIdle(hidden, ref quiet, 36);
                    RecordingControlTipsView gone = HairlineReplay(hidden, quiet);
                    assert(Math.Abs(HairlineAlpha(halfHidden) - 0.5f) <= 1e-6f && HairlineAlpha(hidden) == 0f && gone.Active[0] && gone.Alpha[0] == 0f,
                        $"CT17: Control tips Hide must blend Hairline's lines to 0.5 halfway through the fade at 4.25 s and replay them hidden, alpha 0, from 4.5 s (got {HairlineAlpha(halfHidden)}, {HairlineAlpha(hidden)}, replayed {gone.Alpha[0]}).");
                    assert(gone.CursorVisible && gone.CursorText == HairlineCursorText && gone.CursorHold == 0.6f,
                        $"CT17: lines hidden by Control tips Hide must leave the cursor tip and the hold ring as they are: the same replay shows the cursor with its text and the hold fill 0.6 (got visible {gone.CursorVisible}, text '{gone.CursorText}', hold {gone.CursorHold}).");
                }

                ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
                ControlTipIdle pinned = HairlineQuiet(48);
                assert(ControlTipIdle.Mode == HudIdleMode.Never && HairlineUnchanged(pinned),
                    $"CT17: [Elements] Control Tips = Always must keep Hairline's lines from fading under Control tips Hide: the row resolves to Never and the lines show their alpha without the row, bit for bit, after 6 s of quiet (mode {ControlTipIdle.Mode}, got {HairlineAlpha(pinned)}).");
                ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;

                settings.Set(true, HudIdleMode.Follow, 4f, 0.3f, 0.5f);
                {
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    HairlineIdle(row, ref quiet, 36);
                    HudOpacity.Store(0.5f);
                    float dimmed = HairlineAlpha(row);
                    HudOpacity.Store(1f);
                    float low = PromptPrefabReplay.LineAlpha(1f, 0.2f, row);
                    assert(Math.Abs(dimmed - 0.15f) <= 1e-6f && low == 0.2f,
                        $"CT17: Hairline's lines at rest 0.3 must show 0.15 at HUD opacity 0.5, the opacity taken once (0.3 is no opacity, 0.075 the opacity twice), and lines the overlay shows at 0.2, below the rest, must stay at 0.2, never raised (got {dimmed}, {low}).");

                    quiet = 0f;
                    HairlineIdle(row, ref quiet, 1);
                    float waking = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 3);
                    float awake = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 27);
                    float held = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 5);
                    float again = HairlineAlpha(row);
                    assert(Math.Abs(waking - 0.475f) <= 1e-5f && awake == 1f && held == 1f && again == 0.3f,
                        $"CT17: the overlay's activity must start the quiet time of Hairline's lines over and wake them as the stock tips wake, by 1 / Fade Seconds: from rest 0.475 an eighth of a second later, 1 after 0.5 s, still 1 at 3.875 s and at rest 0.3 again at 4.5 s (got {waking}, {awake}, {held}, {again}).");

                    row.Wake();
                    HairlineIdle(row, ref quiet, 4);
                    float woken = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 27);
                    float stays = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 5);
                    float rests = HairlineAlpha(row);
                    assert(woken == 1f && stays == 1f && rests == 0.3f,
                        $"CT17: a change of the composed lines must wake Hairline's lines the same way while the overlay stays quiet: 1 after 0.5 s, still 1 at 3.875 s, at rest 0.3 at 4.5 s (got {woken}, {stays}, {rests}).");
                }

                foreach ((string what, float tipsLayer, int lineCount) in new[] { ("hidden ControlTips layer", 0f, 3), ("stack with no line", 1f, 0) })
                {
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    HairlineIdle(row, ref quiet, 36);
                    HairlineIdle(row, ref quiet, 1, tipsLayer, lineCount);
                    float cleared = row.Weight;
                    HairlineIdle(row, ref quiet, 31);
                    float held = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 5);
                    float again = HairlineAlpha(row);
                    assert(cleared == 0f && held == 1f && again == 0.3f,
                        $"CT17: a {what} must clear the quiet time of Hairline's lines and wake them at once, so shown again they stay at 1 through 3.875 s and rest at 0.3 at 4.5 s (got weight {cleared}, then {held}, {again}).");
                }

                // A critical prompt is a raw control-tip line like any other and holds the lines and the column at 1 for as
                // long as it is up, whatever the Idle Fade row says; its Begin and its End are the overlay's activity
                // (HudCriticalPrompt.Changed), so the tips rest again counted from the End.
                settings.Set(true, HudIdleMode.Hide, 4f, 0.3f, 0.5f);
                Reset();
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                HudSurfaceOwnership.Resolve();
                const string escapeText = "Mash [E] to escape (40%)";
                var composer = new PromptComposer(12, text => text?.Trim(), _ => false, text => text);
                var escape = new PromptCompositionInput
                {
                    Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    Raw = new[] { new TextMeshProUGUI { text = escapeText } },
                };
                var stack = new string[12];
                foreach (ControlTipsMode tips in new[] { ControlTipsMode.Vanilla, ControlTipsMode.Never })
                {
                    const string critical = "control-tips-idle-row";
                    ControlTipsVisibility.Mode.Value = tips;
                    float quiet = 0f;
                    var row = new ControlTipIdle();
                    HairlineIdle(row, ref quiet, 36);
                    float rested = HairlineAlpha(row);
                    HudCriticalPrompt.Begin(critical);
                    escape.HideRawControlTips = ControlTipsVisibility.HidesTips;
                    int count = composer.Compose(in escape, stack, out bool action);
                    quiet = 0f;
                    row.Wake();
                    HairlineIdle(row, ref quiet, 36);
                    float atDelay = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 44);
                    float held = HairlineAlpha(row);
                    float column = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                    bool up = HudCriticalPrompt.Active;
                    HudIdleMode whileUp = ControlTipIdle.Mode;
                    HudCriticalPrompt.End(critical);
                    quiet = 0f;
                    row.Wake();
                    HairlineIdle(row, ref quiet, 31);
                    float afterEnd = HairlineAlpha(row);
                    HairlineIdle(row, ref quiet, 5);
                    float restsAgain = HairlineAlpha(row);
                    float columnRests = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                    assert(rested == 0f && count == 1 && stack[0] == escapeText && !action && up && whileUp == HudIdleMode.Never
                        && atDelay == 1f && held == 1f && column == 1f
                        && ControlTipIdle.Mode == HudIdleMode.Hide && afterEnd == 1f && restsAgain == 0f && columnRests == 0f,
                        $"CT17: a critical prompt holds Hairline's lines and the column under Control tips Hide with [Elements] Control Tips {tips}: it is a raw control-tip line, composed alone with no action on offer, the Idle Fade row resolves to Never while it is up, and the lines stay at 1 at 4.5 s and 10 s of quiet, the column too; after it ends they stay at 1 through 3.875 s and rest at alpha 0 at 4.5 s, counted from the end (got rest {rested}, lines {count} '{stack[0]}', action {action}, up {up}, mode while up {whileUp}, {atDelay}, {held}, column {column}, after the end {afterEnd}, {restsAgain}, column {columnRests}, mode {ControlTipIdle.Mode}).");
                }
            }
            finally
            {
                HudOpacity.Store(1f);
                HudCriticalPrompt.Clear();
                Reset();
            }
        }

        // A critical prompt keeps the control tips fully visible for as long as it applies, under every [Elements] Control
        // Tips mode but Always, which holds them anyway: the overlay's inactivity fade (CT18), the Idle Fade row on
        // Hairline's lines and on the column (CT19), a hidden layer and HUD opacity still winning (CT20) and two owners
        // (CT21). The overlay wakes on the prompt's Begin and End, so a quiet time counts from the End. Frames of 1/8 s.
        private static void ACriticalPromptHoldsTheTipsFades(Action<bool, string> assert)
        {
            using var settings = new VisorTipRows.IdleFadeScope();
            HudCriticalPrompt.Clear();
            try
            {
                foreach (ControlTipsMode tips in new[] { ControlTipsMode.Vanilla, ControlTipsMode.Never })
                {
                    const string owner = "critical-hold-rows";
                    ControlTipsVisibility.Mode.Value = tips;
                    settings.Set(true, HudIdleMode.Follow, 4f, 0.3f, 0.5f);

                    // CT18: the overlay's inactivity fade, on its own clock (QuietSeconds from the last activity).
                    float fadeOut = PromptPrefabReplay.InactivityDelay + PromptPrefabReplay.InactivityFadeDuration;
                    bool idleBefore = PromptPrefabReplay.IdleAlpha(fadeOut, false, ControlTipsVisibility.Pinned) <= 1e-6f;
                    HudCriticalPrompt.Begin(owner);
                    float lastActivity = 100f;
                    bool heldAtFadeOut = PromptPrefabReplay.IdleAlpha(
                        PromptPrefabReplay.QuietSeconds(lastActivity, lastActivity + fadeOut), false, ControlTipsVisibility.Pinned) == 1f;
                    bool heldLong = PromptPrefabReplay.IdleAlpha(
                        PromptPrefabReplay.QuietSeconds(lastActivity, lastActivity + 10f), false, ControlTipsVisibility.Pinned) == 1f;
                    HudCriticalPrompt.End(owner);
                    lastActivity = 110f;
                    float atThree = PromptPrefabReplay.IdleAlpha(
                        PromptPrefabReplay.QuietSeconds(lastActivity, lastActivity + 3f), false, ControlTipsVisibility.Pinned);
                    float atTimedOut = PromptPrefabReplay.IdleAlpha(
                        PromptPrefabReplay.QuietSeconds(lastActivity, lastActivity + 3.55f), false, ControlTipsVisibility.Pinned);
                    assert(idleBefore && heldAtFadeOut && heldLong && atThree == 1f && atTimedOut <= 1e-6f,
                        $"CT18: with [Elements] Control Tips {tips}, a critical prompt must hold the overlay's inactivity fade at 1 past {fadeOut} s and 10 s of quiet, and once it ends count the quiet from the end: still 1 at 3 s after it, 0 at 3.55 s (before {idleBefore}, held {heldAtFadeOut}, {heldLong}, after the end {atThree}, {atTimedOut}).");

                    // CT19: the Idle Fade row under each mode, Hairline's lines and the column.
                    foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Hide })
                    {
                        settings.Set(true, mode, 4f, 0.3f, 0.5f);
                        float rest = mode == HudIdleMode.Hide ? 0f : 0.3f;
                        float quiet = 0f;
                        var row = new ControlTipIdle();
                        HairlineIdle(row, ref quiet, 36);
                        float rested = HairlineAlpha(row);
                        HudCriticalPrompt.Begin(owner);
                        HudIdleMode whileUp = ControlTipIdle.Mode;
                        quiet = 0f;
                        row.Wake();
                        HairlineIdle(row, ref quiet, 36);
                        float linesAtDelay = HairlineAlpha(row);
                        float columnAtDelay = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                        HairlineIdle(row, ref quiet, 44);
                        float lines = HairlineAlpha(row);
                        float column = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                        bool noWeight = row.Weight == 0f;
                        HudCriticalPrompt.End(owner);
                        quiet = 0f;
                        row.Wake();
                        HairlineIdle(row, ref quiet, 31);
                        float linesAfter = HairlineAlpha(row);
                        float columnAfter = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                        HairlineIdle(row, ref quiet, 5);
                        float linesRest = HairlineAlpha(row);
                        float columnRest = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                        assert(rested == rest && whileUp == HudIdleMode.Never && linesAtDelay == 1f && columnAtDelay == 1f
                            && lines == 1f && column == 1f && noWeight && linesAfter == 1f && columnAfter == 1f
                            && linesRest == rest && columnRest == rest && ControlTipIdle.Mode == ControlTipIdle.Resolve(mode, true, false),
                            $"CT19: with [Elements] Control Tips {tips} and Control tips {mode}, a critical prompt must keep Hairline's lines and the column at 1 with no rest at 4.5 s and 10 s of quiet, and after it ends they must stay at 1 through 3.875 s and rest at {rest} at 4.5 s, counted from the end (before {rested}, mode while up {whileUp}, lines {linesAtDelay}, {lines}, column {columnAtDelay}, {column}, weight {row.Weight}, after the end {linesAfter}, {columnAfter}, {linesRest}, {columnRest}, mode {ControlTipIdle.Mode}).");

                        // CT20: while it holds, a hidden layer still gives 0 and HUD opacity still caps the alpha.
                        HudCriticalPrompt.Begin(owner);
                        quiet = 0f;
                        row.Wake();
                        HairlineIdle(row, ref quiet, 80);
                        HudOpacity.Store(0.5f);
                        float cappedLines = HairlineAlpha(row);
                        float cappedColumn = Y4NGZUI.Themes.Immersive.VisorTipColumn.GroupAlpha(1f, 1f, 1f, row);
                        HudOpacity.Store(1f);
                        HairlineIdle(row, ref quiet, 1, 0f, 3);
                        float hiddenWeight = row.Weight;
                        HairlineIdle(row, ref quiet, 1);
                        float shownAgain = HairlineAlpha(row);
                        HudCriticalPrompt.End(owner);
                        assert(Math.Abs(cappedLines - 0.5f) <= 1e-6f && Math.Abs(cappedColumn - 0.5f) <= 1e-6f
                            && hiddenWeight == 0f && shownAgain == 1f,
                            $"CT20: with [Elements] Control Tips {tips} and Control tips {mode}, a critical prompt must leave a hidden ControlTips layer clearing the row and HUD opacity 0.5 capping Hairline's lines and the column at 0.5, never raised to 1 (got lines {cappedLines}, column {cappedColumn}, weight {hiddenWeight}, shown again {shownAgain}).");

                        // CT21: two owners; the hold stays when the first ends and ends with the last.
                        const string second = "critical-hold-rows-second";
                        quiet = 0f;
                        row.Clear();
                        HudCriticalPrompt.Begin(owner);
                        HudCriticalPrompt.Begin(second);
                        HairlineIdle(row, ref quiet, 36);
                        HudCriticalPrompt.End(owner);
                        bool stillUp = HudCriticalPrompt.Active && ControlTipsVisibility.Pinned && ControlTipIdle.Mode == HudIdleMode.Never;
                        HairlineIdle(row, ref quiet, 44);
                        float firstEnded = HairlineAlpha(row);
                        float overlay = PromptPrefabReplay.IdleAlpha(quiet, false, ControlTipsVisibility.Pinned);
                        HudCriticalPrompt.End(second);
                        bool released = !HudCriticalPrompt.Active && !ControlTipsVisibility.Pinned && ControlTipIdle.Mode == ControlTipIdle.Resolve(mode, true, false);
                        quiet = 0f;
                        row.Wake();
                        HairlineIdle(row, ref quiet, 31);
                        float lastEndedAt = HairlineAlpha(row);
                        HairlineIdle(row, ref quiet, 5);
                        float lastEndedRest = HairlineAlpha(row);
                        assert(stillUp && firstEnded == 1f && overlay == 1f && released && lastEndedAt == 1f && lastEndedRest == rest,
                            $"CT21: with [Elements] Control Tips {tips} and Control tips {mode}, two critical prompts must keep the tips at 1 when the first ends and until the last ends, then rest at {rest} 4.5 s after it (still up {stillUp}, {firstEnded}, overlay {overlay}, released {released}, {lastEndedAt}, {lastEndedRest}).");
                    }
                }
            }
            finally
            {
                HudOpacity.Store(1f);
                HudCriticalPrompt.Clear();
            }
        }

        // A new Idle Fade row on Hairline's lines after <frames> quiet frames.
        private static ControlTipIdle HairlineQuiet(int frames)
        {
            float quiet = 0f;
            var row = new ControlTipIdle();
            HairlineIdle(row, ref quiet, frames);
            return row;
        }

        // <frames> replays of 1/8 s with no activity, the overlay's quiet time running on.
        private static void HairlineIdle(ControlTipIdle row, ref float quiet, int frames, float layer = 1f, int lines = 3)
        {
            for (int i = 0; i < frames; i++)
            {
                quiet += HairlineFrame;
                row.Step(HairlineFrame, quiet, layer, lines);
            }
        }

        // The lines' alpha at both fades 1.
        private static float HairlineAlpha(ControlTipIdle row) => PromptPrefabReplay.LineAlpha(1f, 1f, row);

        // The lines at their alpha without the row, bit for bit, at HUD opacity 1 and 0.5.
        private static bool HairlineUnchanged(ControlTipIdle row)
        {
            bool same = true;
            foreach (float opacity in new[] { 1f, 0.5f })
            {
                HudOpacity.Store(opacity);
                foreach ((float entrance, float idle) in new[] { (1f, 1f), (0.6f, 0.5f), (1f, 0.2f) })
                    same &= BitConverter.SingleToInt32Bits(PromptPrefabReplay.LineAlpha(entrance, idle, row))
                        == BitConverter.SingleToInt32Bits(HudOpacity.Apply(entrance * idle));
            }
            HudOpacity.Store(1f);
            return same;
        }

        // One replay of the three lines at the overlay's line alpha, the cursor up with its text and a hold at 0.6.
        private static RecordingControlTipsView HairlineReplay(ControlTipIdle row, float quiet)
        {
            var view = new RecordingControlTipsView();
            PromptPrefabReplay.Replay(view, new PromptPrefabReplay.RowMemory(), HairlineLines, new ControlTipRow[HairlineLines.Length],
                HairlineLines.Length, 8, PromptPrefabReplay.LineAlpha(1f, 1f, row), 1f, 1f, quiet, PromptCursorState.Active,
                new UnityEngine.Vector2(0f, 0f), new HoldRingSample(0.6f, 1f), HairlineCursorText);
            return view;
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            StockHudHandback.PresetTint = null;
        }

        private sealed class StockObject
        {
            internal int Suppressed;
            internal int Released;
            internal string State;
            internal bool Hidden;
        }

        /// <summary>
        /// Core's ControlTips attachment as the replay sees it: each line's last write, and the rows an active line's
        /// text wraps to (<see cref="Wrap"/>; 0 for an inactive line, as Core reports it).
        /// </summary>
        private sealed class RecordingControlTipsView : IHudControlTipsView
        {
            internal readonly string[] Text = new string[PromptPrefabReplay.MaxLines];
            internal readonly float[] Alpha = new float[PromptPrefabReplay.MaxLines];
            internal readonly bool[] Active = new bool[PromptPrefabReplay.MaxLines];
            internal Func<string, int> Wrap = _ => 1;
            internal int LineWrites;
            // Lines turned on or off, over every write.
            internal int Flips;
            internal int CursorWrites;
            internal bool CursorVisible;
            internal UnityEngine.Vector2 CursorPoint;
            internal float CursorHold;
            internal string CursorText;

            public void SetLine(int index, string text, float alpha, bool active)
            {
                LineWrites++;
                if (Active[index] != active)
                    Flips++;
                Text[index] = text;
                Alpha[index] = alpha;
                Active[index] = active;
            }

            public void SetCursor(bool visible, UnityEngine.Vector2 point, float hold, string text)
            {
                CursorWrites++;
                CursorVisible = visible;
                CursorPoint = point;
                CursorHold = hold;
                CursorText = text;
            }

            public int LineRows(int index) => Active[index] ? Wrap(Text[index]) : 0;
        }

        /// <summary>
        /// A ControlTips attachment that also draws key pictures: its active line writes and their alpha, one row per
        /// line, and each <see cref="IVisorTipRows.SetRows"/> call with its fades, the quiet seconds and the cursor writes it
        /// came after.
        /// </summary>
        private sealed class RecordingTipRowsView : IHudControlTipsView, IVisorTipRows
        {
            private readonly bool[] _active = new bool[PromptPrefabReplay.MaxLines];
            internal int ActiveWrites;
            internal float LineAlpha;
            internal int RowsCalls;
            internal int RowsCount;
            internal ControlTipRow[] Rows;
            internal float Entrance;
            internal float Idle;
            internal float Quiet;
            internal int CursorWrites;
            internal int CursorWritesAtRows;

            internal int ActiveLines => Array.FindAll(_active, active => active).Length;

            public void SetLine(int index, string text, float alpha, bool active)
            {
                _active[index] = active;
                if (!active)
                    return;
                ActiveWrites++;
                LineAlpha = alpha;
            }

            public void SetRows(ControlTipRow[] rows, int count, float entrance, float idle, float quiet, PromptCursorState cursor)
            {
                RowsCalls++;
                Rows = rows;
                RowsCount = count;
                Entrance = entrance;
                Idle = idle;
                Quiet = quiet;
                CursorWritesAtRows = CursorWrites;
            }

            public void SetCursor(bool visible, UnityEngine.Vector2 point, float hold, string text) => CursorWrites++;

            public int LineRows(int index) => _active[index] ? 1 : 0;
        }
    }
}
