using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// Rows S1 to S8 and the base-compatible F2a/F2b/F2d. Every row runs the real linked controller,
    /// view model, label classes and Core seams; the only fakes are Unity, vanilla's writes and the overlay.
    /// Each failure message starts with its row id.
    /// </summary>
    internal static class ScanRows
    {
        internal static void Run()
        {
            Program.Row("S1", PoolReuse);
            Program.Row("S2", LateHeaderOrPositionChange);
            Program.Row("S3", TotalValue);
            Program.Row("S4", OverridePrecedenceAndRelease);
            Program.Row("S5", ThirdPartyYield);
            Program.Row("S5b", HotYieldToThirdParty);
            Program.Row("S5c", ThirdPartyModeAndVanillaTransitions);
            Program.Row("S6", HotHandback);
            Program.Row("S7", ConcealmentBalance);
            Program.Row("S8", NodeClassMapping);
            Program.Row("F2a", StockLabelHiddenAfterReactivation);
            Program.Row("F2b", RingsHiddenWhileOwned);
            Program.Row("F2d", ExactHandback);
        }

        private static void Check(bool condition, string message) => Program.That(condition, message);

        private static bool Has(ScanChanges changes, ScanChanges flag) => (changes & flag) == flag;

        private static void PoolReuse()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            ScanNodeProperties wrench = Scenario.NewNode(2);
            ScanNodeProperties bug = Scenario.NewNode(1);
            s.Assign(3, wrench, "Wrench", "Value: $20");
            s.Assign(7, bug, "Hoarding bug", "");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "S1: the first frame with Y4NGZUI owning Scan must be Rendered.");

            ScanViewModel model = s.Overlay.Model;
            Check(model.SlotCount == 13, "S1: a 13-element HUD must get 13 slots.");
            Check(SlotsMirrorElements(s, model), "S1: slot i must mirror scanElements[i] for every pooled element.");
            bool placed = ReferenceEquals(model.Slot(3).Node, wrench) && ReferenceEquals(model.Slot(7).Node, bug);
            for (int i = 0; i < model.SlotCount; i++)
                placed &= i == 3 || i == 7 || model.Slot(i).Node == null;
            Check(placed, "S1: an assigned node must land in the slot of the element vanilla paired it with.");

            // Vanilla frees element 3, then hands it, and element 0, to different nodes.
            s.Free(3);
            s.Frame();
            Check(model.Slot(3).Node == null && !model.Slot(3).Visible
                && Has(s.Overlay.SlotChanges[3], ScanChanges.Visibility),
                "S1: a freed slot must drop its node and be presented hidden.");

            ScanNodeProperties entrance = Scenario.NewNode(0);
            ScanNodeProperties bell = Scenario.NewNode(2);
            s.Assign(3, entrance, "Main entrance", "");
            s.Assign(0, bell, "Brass bell", "Value: $40");
            s.Frame();
            Check(ReferenceEquals(model.Slot(3).Node, entrance) && ReferenceEquals(model.Slot(0).Node, bell)
                && ReferenceEquals(model.Slot(7).Node, bug) && SlotsMirrorElements(s, model),
                "S1: a reassigned slot must hold the new node while every slot still mirrors its own element.");
            Check(Has(s.Overlay.SlotChanges[3], ScanChanges.Text | ScanChanges.Style),
                "S1: a reassigned slot must be presented with Text and Style changes.");

            // Fill the whole pool with different nodes, replacing the occupied elements.
            var nodes = new ScanNodeProperties[13];
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = Scenario.NewNode(i % 3);
                s.Assign(i, nodes[i], "H" + i, "S" + i);
            }

            s.Frame();
            bool filled = true;
            for (int i = 0; i < nodes.Length; i++)
            {
                ScanSlot slot = model.Slot(i);
                filled &= ReferenceEquals(slot.Node, nodes[i]) && slot.Visible
                    && slot.Header == "H" + i && slot.Subtext == "S" + i;
            }

            Check(filled && model.SlotCount == 13,
                "S1: with all 13 elements occupied, slot i must show scanElements[i]'s node and text.");

            // A HUD whose pool is bigger than vanilla's 13 (a mod raised it) is never truncated.
            Scenario big = Scenario.Start(HudTheme.Hairline, 20);
            ScanNodeProperties last = Scenario.NewNode(2);
            big.Assign(19, last, "Last", "Value: $1");
            big.Frame();
            ScanViewModel bigModel = big.Overlay.Model;
            Check(bigModel.SlotCount == 20, "S1: a 20-element HUD must get 20 slots.");
            Check(bigModel.SlotCount > 19 && ReferenceEquals(bigModel.Slot(19).Node, last)
                && ReferenceEquals(bigModel.Slot(19).Element, big.Fixture.Elements[19]) && bigModel.Slot(19).Visible,
                "S1: the twentieth slot must mirror scanElements[19].");
        }

        private static bool SlotsMirrorElements(Scenario s, ScanViewModel model)
        {
            bool mirrored = model.SlotCount == s.Fixture.Elements.Length;
            for (int i = 0; i < model.SlotCount && i < s.Fixture.Elements.Length; i++)
            {
                mirrored &= model.Slot(i).Index == i
                    && ReferenceEquals(model.Slot(i).Element, s.Fixture.Elements[i]);
            }

            return mirrored;
        }

        private static void LateHeaderOrPositionChange()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            ScanNodeProperties node = Scenario.NewNode(2);
            s.Assign(0, node, "Brass bell", "Value: $40");
            s.Frame();
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Text | ScanChanges.Position),
                "S2: the first presentation of an assigned slot must carry its text and position.");

            s.Frame();
            Check(s.Overlay.SlotChanges[0] == ScanChanges.None,
                "S2: an unchanged frame must flag nothing.");

            // Vanilla rewrites both texts every frame; a writer that builds a new, equal string must not churn.
            s.Fixture.Headers[0].text = new string("Brass bell".ToCharArray());
            s.Fixture.Subtexts[0].text = new string("Value: $40".ToCharArray());
            s.Frame();
            Check(s.Overlay.SlotChanges[0] == ScanChanges.None,
                "S2: an equal string in a new reference must not flag Text.");

            // A later writer (another mod, after vanilla) changes the header.
            s.Fixture.Headers[0].text = "Brass bell (heavy)";
            s.Frame();
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Text) && s.Slot(0).Header == "Brass bell (heavy)",
                "S2: a header changed after vanilla must reach the next frame and flag Text.");
            Check(!Has(s.Overlay.SlotChanges[0], ScanChanges.Position),
                "S2: a header change alone must not flag Position.");

            s.Fixture.Subtexts[0].text = "Value: $41";
            s.Frame();
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Text) && s.Slot(0).Subtext == "Value: $41",
                "S2: a subtext changed after vanilla must reach the next frame and flag Text.");

            s.Frame();
            Check(s.Overlay.SlotChanges[0] == ScanChanges.None,
                "S2: the frame after a text change must flag nothing again.");

            var moved = new Vector3(300f, 120f, 0f);
            s.Fixture.Elements[0].position = moved;
            s.Frame();
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Position) && s.Slot(0).Position == moved,
                "S2: an element moved after vanilla must reach the next frame and flag Position.");
            Check(!Has(s.Overlay.SlotChanges[0], ScanChanges.Text),
                "S2: a position change alone must not flag Text.");

            s.Frame();
            Check(s.Overlay.SlotChanges[0] == ScanChanges.None,
                "S2: the frame after a move must flag nothing again.");
        }

        private static void TotalValue()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            f.Info.SetBool("display", false);
            Check(s.Frame() == ScanSurfaceRole.Rendered, "S3: the surface must be Rendered for the total rows.");
            Check(!s.Overlay.Model.Total.Visible,
                "S3: the total must stay hidden while scanInfoAnimator display is false.");

            // Vanilla writes the tally and the display bool after UpdateScanNodes returns, before LateUpdate.
            s.Controller.OnUpdateScanNodes(f.Hud);
            f.Total.text = "$250";
            f.Info.SetBool("display", true);
            var anchor = new Vector3(10f, 20f, 0f);
            f.Total.transform.position = anchor;
            s.Controller.LateTick();

            ScanTotal total = s.Overlay.Model.Total;
            Check(total.Text == "$250",
                "S3: totalValueText written after UpdateScanNodes must be mirrored the same frame.");
            Check(total.Visible && Has(s.Overlay.TotalChanges, ScanChanges.Visibility),
                "S3: the total must become visible with display true and flag Visibility.");
            Check(total.Anchor == anchor && Has(s.Overlay.TotalChanges, ScanChanges.Position),
                "S3: the total anchor must follow the text position and flag Position.");

            s.Frame();
            Check(s.Overlay.TotalChanges == ScanChanges.None, "S3: an unchanged total must flag nothing.");

            var moved = new Vector3(30f, 40f, 0f);
            f.Total.text = "$300";
            f.Total.transform.position = moved;
            s.Frame();
            Check(total.Text == "$300" && Has(s.Overlay.TotalChanges, ScanChanges.Text),
                "S3: a changed total must flag Text with the new value.");
            Check(total.Anchor == moved && Has(s.Overlay.TotalChanges, ScanChanges.Position),
                "S3: a moved total text must move the anchor.");

            f.Info.SetBool("display", false);
            s.Frame();
            Check(!total.Visible && s.Overlay.TotalChanges == ScanChanges.Visibility,
                "S3: display false must hide the total and flag only Visibility.");

            f.Info.SetBool("display", true);
            f.Info.enabled = false;
            s.Frame();
            Check(!total.Visible, "S3: a disabled scanInfoAnimator must hide the total.");
        }

        private static void OverridePrecedenceAndRelease()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            Check(!ScanNodeLabelOverrides.HasReader, "S4: no reader may be attached before any surface renders.");
            ScanNodeProperties node = Scenario.NewNode(2);
            s.Assign(0, node, "Stock H", "Stock S");
            Check(!ScanNodeLabelOverrides.HasReader, "S4: the reader must not attach before the first rendered frame.");
            s.Frame();
            Check(ScanNodeLabelOverrides.HasReader, "S4: the reader must be held while the surface is Rendered.");
            Check(s.Slot(0).Header == "Stock H" && s.Slot(0).Subtext == "Stock S" && !s.Slot(0).HasColorHint,
                "S4: without an override both texts must come from the stock label.");

            var hint = new Color(0.1f, 0.9f, 0.2f, 1f);
            ScanNodeLabelOverrides.Set(node, new ScanNodeLabel("Fuel 40%", null, hint));
            s.Frame();
            ScanSlot slot = s.Slot(0);
            Check(slot.Header == "Fuel 40%", "S4: an override header must beat the stock header.");
            Check(slot.Subtext == "Stock S", "S4: a null override subtext must fall back to the stock subtext.");
            Check(slot.HasColorHint && slot.ColorHint == hint, "S4: the override colour hint must be flagged on the slot.");
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Text | ScanChanges.Style),
                "S4: setting an override must flag Text and Style.");

            s.Frame();
            Check(s.Overlay.SlotChanges[0] == ScanChanges.None, "S4: an unchanged override must flag nothing.");

            ScanNodeLabelOverrides.Set(node, new ScanNodeLabel(null, "Override S"));
            s.Frame();
            Check(slot.Header == "Stock H" && slot.Subtext == "Override S" && !slot.HasColorHint,
                "S4: a subtext-only override must leave the header stock and drop the old hint.");

            ScanNodeLabelOverrides.Clear(node);
            s.Frame();
            Check(slot.Header == "Stock H" && slot.Subtext == "Stock S" && !slot.HasColorHint,
                "S4: clearing the override must fall both texts back to stock.");
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Text),
                "S4: clearing an override must flag Text.");

            ScanNodeLabelOverrides.Set(node, new ScanNodeLabel("Fuel 40%", null, hint));
            s.Frame();
            ScanNodeLabelOverrides.Clear(node);
            s.Frame();
            Check(Has(s.Overlay.SlotChanges[0], ScanChanges.Style) && !slot.HasColorHint,
                "S4: clearing an override with a hint must flag Style.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            Check(!ScanNodeLabelOverrides.HasReader,
                "S4: the reader must be released once the surface stops rendering.");
        }

        private static void ThirdPartyYield()
        {
            foreach (string owner in new[] { "PopleZoo.BetterItemScan", "Saradora.ScanTweaks" })
            {
                Scenario s = Scenario.Start(HudTheme.Hairline, 13, owner);
                s.Assign(0, Scenario.NewNode(2), "Wrench", "Value: $20");
                Component[][] before = s.Fixture.CaptureRootComponents();
                bool yielded = s.Frame() == ScanSurfaceRole.Yielded && s.Frame() == ScanSurfaceRole.Yielded;
                Check(yielded, $"S5: {owner} loaded must leave the scan surface Yielded.");

                bool untouched = s.Fixture.HasRootComponents(before);
                foreach (Transform root in s.Fixture.Roots)
                    untouched &= root.GetComponent<ScanStockConcealer>() == null && root.GetComponent<Canvas>() == null;
                Check(untouched, $"S5: {owner} loaded must leave every root's components unchanged, without a concealer or Canvas.");
                Check(HudSuppressionRegistry.SuppressedGroupCount == 0,
                    $"S5: {owner} loaded must not suppress anything.");
                Check(!ScanNodeLabelOverrides.HasReader, $"S5: {owner} loaded must not attach a label reader.");
                Check(s.TintRequests == 0 && s.PresetTints.Count == 0,
                    $"S5: {owner} loaded must not request a stock tint.");
                Check(s.Overlay.ShowCalls == 0 && s.Overlay.PresentCalls == 0,
                    $"S5: {owner} loaded must never show the overlay.");
            }

            // Control: with the same registrations and neither mod loaded the surface renders, so
            // the rows above fail because of the owner and not because the surface never renders.
            Scenario control = Scenario.Start(HudTheme.Hairline);
            Check(control.Frame() == ScanSurfaceRole.Rendered,
                "S5: with no scan mod loaded the surface must render.");
        }

        private static void HotYieldToThirdParty()
        {
            // A third-party destination gets its scan back untouched, without any preset tint.
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            f.ElementGroups[0].alpha = 0.6f;
            CanvasGroup total = HudFixture.AddGroup(f.TotalBranch, 0.9f);
            Component[][] before = f.CaptureRootComponents();
            var alphas = new float[f.Elements.Length];
            for (int i = 0; i < f.Elements.Length; i++)
            {
                alphas[i] = f.ElementGroups[i].alpha;
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");
            }
            int presetTints = 0;
            StockHudHandback.PresetTint = objects => presetTints++;

            Check(s.Frame() == ScanSurfaceRole.Rendered, "S5b: the surface must be Rendered before the third-party owner loads.");
            bool concealed = !HudFixture.Rendered(f.Total.transform);
            bool untouched = total.alpha == 0.9f;
            for (int i = 0; i < f.Elements.Length; i++)
            {
                concealed &= !HudFixture.Rendered(f.Elements[i]);
                untouched &= f.ElementGroups[i].alpha == alphas[i];
            }
            Check(concealed, "S5b: while Rendered every active stock element and the total must be concealed.");
            Check(untouched, "S5b: concealment must leave every authored group alpha untouched.");

            s.Loaded.Add("PopleZoo.BetterItemScan");
            HudSurfaceOwnership.Resolve();
            UnityEngine.Object.FlushDestroyed();

            Check(s.TintRequests == 0, "S5b: a hot yield to a third party must not request a stock tint.");
            Check(presetTints == 0, "S5b: a hot yield to a third party must not apply the preset tint.");
            bool restored = f.HasRootComponents(before) && total.alpha == 0.9f;
            foreach (Transform root in f.Roots)
            {
                restored &= root.GetComponent<ScanStockConcealer>() == null
                    && root.GetComponent<Canvas>() == null && HudFixture.Rendered(root);
            }
            for (int i = 0; i < f.Elements.Length; i++)
                restored &= f.ElementGroups[i].alpha == alphas[i];
            Check(restored, "S5b: a hot yield must reveal every element and the total with their exact prior components and alphas.");
            Check(!ScanNodeLabelOverrides.HasReader, "S5b: a hot yield must detach the label reader.");
            Check(s.Overlay.HideCalls == 1, "S5b: a hot yield must hide the overlay exactly once.");

            bool yielded = s.Frame() == ScanSurfaceRole.Yielded && s.Frame() == ScanSurfaceRole.Yielded;
            Check(yielded, "S5b: frames after a hot yield must report Yielded.");
            Check(f.HasRootComponents(before) && HudSuppressionRegistry.SuppressedGroupCount == 0
                && s.TintRequests == 0 && presetTints == 0
                && s.Overlay.HideCalls == 1 && s.Overlay.PresentCalls == 1,
                "S5b: frames after a hot yield must conceal, suppress, tint and present nothing.");
        }

        private static void ThirdPartyModeAndVanillaTransitions()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 13, "Saradora.ScanTweaks");
            HudSurfaceMode mode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.ModeProvider = surface =>
                surface == HudSurface.Scan ? mode : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Yielded,
                "S5c: loaded ScanTweaks must own the Auto scan surface.");
            CanvasGroup first = s.Fixture.ElementGroups[0];
            float authoredAlpha = first.alpha;

            mode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Rendered,
                "S5c: Scan On must override a loaded scan mod.");
            int presetTints = 0;
            StockHudHandback.PresetTint = objects =>
            {
                presetTints++;
                bool containsTotal = Array.Exists(objects, item => ReferenceEquals(item, s.Fixture.Total));
                bool containsFirst = Array.Exists(objects, item => ReferenceEquals(item, s.Fixture.Elements[0]));
                Check(containsTotal && containsFirst && StockHudHandback.MayTint(s.Fixture.Total),
                    "S5c: stock preset tint must be scoped to released scan objects.");
            };

            mode = HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Yielded && s.TintRequests == 0
                && presetTints == 0 && HudSuppressionRegistry.SuppressedGroupCount == 0,
                "S5c: On -> third-party Auto must release scan without a stock/preset tint.");
            mode = HudSurfaceMode.Off;
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Stock && presetTints == 0,
                "S5c: Scan Off must return the already released scan to stock without retinting.");
            mode = HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            Check(s.Frame() == ScanSurfaceRole.Rendered,
                "S5c: Scan On must reactivate after Off while the mod stays loaded.");
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            // #1882 C2: under Vanilla OwnerOf answers Stock, but the loaded scan mod keeps the scan: the stock baseline
            // comes back, and neither the stock tint request nor the scoped preset tint runs over its objects.
            Check(s.Frame() == ScanSurfaceRole.Stock && !ScanStockConcealer.Conceals(s.Fixture.Hud)
                && HudSuppressionRegistry.SuppressedGroupCount == 0 && first.alpha == authoredAlpha
                && s.Fixture.TotalBranch.GetComponent<CanvasGroup>() == null,
                "S5c: Vanilla overrides Scan On and restores the stock baseline.");
            Check(s.TintRequests == 0 && presetTints == 0,
                "S5c: that hand-back must not request a stock tint or tint the loaded scan mod's objects.");
            mode = HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Check(s.Frame() == ScanSurfaceRole.Yielded && presetTints == 0,
                "S5c: leaving Vanilla returns Auto ownership to loaded ScanTweaks without extra tint.");
        }

        private static void HotHandback()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            f.ElementGroups[0].alpha = 0.6f;
            f.ElementGroups[1].alpha = 0.8f;
            CanvasGroup total = HudFixture.AddGroup(f.TotalBranch, 0.9f);
            Component[][] before = f.CaptureRootComponents();
            var alphas = new float[f.Elements.Length];
            for (int i = 0; i < f.Elements.Length; i++)
            {
                alphas[i] = f.ElementGroups[i].alpha;
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");
            }

            bool readerAtRequest = true;
            bool concealedAtRequest = true;
            s.OnTintRequested = () =>
            {
                readerAtRequest = ScanNodeLabelOverrides.HasReader;
                concealedAtRequest = ScanStockConcealer.Conceals(f.Hud);
            };
            bool concealedAtTint = true;
            StockHudHandback.PresetTint = objects =>
            {
                concealedAtTint = ScanStockConcealer.Conceals(f.Hud);
                s.Overlay.Log.Add("tint");
                s.PresetTints.Add(objects);
            };

            Check(s.Frame() == ScanSurfaceRole.Rendered, "S6: the surface must be Rendered before the hand-back.");
            bool concealed = true;
            foreach (Transform root in f.Roots)
                concealed &= !HudFixture.Rendered(root);
            Check(concealed, "S6: while Rendered every stock element and the total must be concealed.");
            Check(s.TintRequests == 0, "S6: no stock tint may be requested while Rendered.");

            s.HandBackToVanilla();

            Check(string.Join(",", s.Overlay.Log) == "show,hide,request,tint",
                "S6: a hot hand-back must hide, end concealment, request the stock tint and then apply the preset tint.");
            Check(s.TintRequests == 1, "S6: the stock scan tint must be requested exactly once on hand-back.");
            Check(!readerAtRequest && !ScanNodeLabelOverrides.HasReader,
                "S6: the label reader must be detached before the stock scan is handed back.");
            Check(!concealedAtRequest && !ScanStockConcealer.Conceals(f.Hud),
                "S6: concealment must end before the stock tint is requested, without waiting for deferred destruction.");
            Check(!concealedAtTint && s.PresetTints.Count == 1,
                "S6: the preset tint must run exactly once and only after concealment ends (restore before tint).");
            bool alphasUntouched = total.alpha == 0.9f;
            bool interactive = true;
            for (int i = 0; i < f.Elements.Length; i++)
            {
                alphasUntouched &= f.ElementGroups[i].alpha == alphas[i];
                interactive &= f.ElementGroups[i].interactable && f.ElementGroups[i].blocksRaycasts;
            }
            Check(alphasUntouched, "S6: pre-existing alphas must stay at their pre-concealment values.");
            Check(interactive, "S6: the authored groups must retain their interaction and raycast flags.");
            Check(s.Overlay.HideCalls == 1, "S6: the overlay must be hidden exactly once on hand-back.");

            bool handedBack = s.PresetTints.Count == 1 && s.PresetTints[0].Length == f.Elements.Length + 1;
            if (handedBack)
            {
                object[] objects = s.PresetTints[0];
                for (int i = 0; i < f.Elements.Length; i++)
                    handedBack &= ReferenceEquals(objects[i], f.Elements[i]);
                handedBack &= ReferenceEquals(objects[f.Elements.Length], f.Total);
            }

            Check(handedBack, "S6: the preset tint must receive the 13 elements and the total readout, in that order.");
            Check(!s.Overlay.Model.IsBound && s.Overlay.Model.SlotCount == 0,
                "S6: the model must be cleared on hand-back.");

            Check(s.Frame() == ScanSurfaceRole.Stock, "S6: the frame after a hot hand-back must report Stock.");
            bool revealed = f.HasRootComponents(before);
            foreach (Transform root in f.Roots)
                revealed &= HudFixture.Rendered(root);
            Check(revealed, "S6: after the frame's destroy flush every stock root must render with only its original components.");
            Check(s.Overlay.ShowCalls == 1 && s.Overlay.PresentCalls == 1 && s.TintRequests == 1,
                "S6: a frame under the Vanilla theme must not show, present or tint again.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Check(s.Frame() == ScanSurfaceRole.Rendered && s.Overlay.ShowCalls == 2,
                "S6: switching back to Hairline must render again on the next frame.");
            concealed = true;
            foreach (Transform root in f.Roots)
                concealed &= !HudFixture.Rendered(root);
            Check(concealed && ScanNodeLabelOverrides.HasReader,
                "S6: switching back to Hairline must conceal the stock scan and attach the reader again.");
        }

        private static void ConcealmentBalance()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 4);
            HudFixture first = s.Fixture;
            Canvas existing = first.Elements[1].gameObject.AddComponent<Canvas>();
            Component[][] firstComponents = first.CaptureRootComponents();
            for (int i = 0; i < first.Elements.Length; i++)
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");

            s.Frame();
            s.Frame();
            s.Frame();
            bool balanced = true;
            foreach (Transform root in first.Roots)
            {
                balanced &= HudFixture.ComponentCount<ScanStockConcealer>(root) == 1
                    && HudFixture.ComponentCount<Canvas>(root) == 1
                    && !root.GetComponent<Canvas>().enabled && !HudFixture.Rendered(root);
            }
            Check(balanced, "S7: repeated activation must keep exactly one concealment per root, including the total.");
            Check(ReferenceEquals(first.Elements[1].GetComponent<Canvas>(), existing) && !existing.enabled,
                "S7: a pre-existing Canvas must be reused and disabled, not replaced.");

            // A foreign holder on an authored group must survive the controller's hand-back.
            CanvasGroup shared = first.ElementGroups[3];
            float sharedAlpha = shared.alpha;
            HudSuppressionRegistry.Suppress(shared, "other-holder");

            // A scene reload builds a second HUD; its already-disabled Canvas must stay disabled on release.
            var second = new HudFixture(3);
            Canvas alreadyDisabled = second.TotalBranch.gameObject.AddComponent<Canvas>();
            alreadyDisabled.enabled = false;
            Component[][] secondComponents = second.CaptureRootComponents();
            s.Fixture = second;
            for (int i = 0; i < second.Elements.Length; i++)
                s.Assign(i, Scenario.NewNode(i % 3), "New node " + i, "");
            Check(s.Frame(second) == ScanSurfaceRole.Rendered, "S7: the surface must render on the second HUD.");
            Check(first.HasRootComponents(firstComponents) && existing != null && existing.enabled,
                "S7: rebinding must remove only the first HUD's concealment and restore its existing Canvas.");
            Check(shared != null && HudSuppressionRegistry.IsSuppressed(shared) && shared.alpha == 0f,
                "S7: an authored group another holder suppresses must be kept and remain suppressed.");
            Check(HudSuppressionRegistry.SuppressedGroupCount == 1,
                "S7: after rebinding only the foreign holder may remain in the suppression registry.");
            Check(HudSuppressionRegistry.Release(shared, "other-holder") && shared.alpha == sharedAlpha,
                "S7: the shared group must restore to its first-observer alpha when its last holder releases.");
            bool revealed = true;
            foreach (Transform root in first.Roots)
                revealed &= HudFixture.Rendered(root);
            Check(revealed, "S7: every old HUD root must render once the independent foreign suppression is released.");
            Check(ReferenceEquals(second.TotalBranch.GetComponent<Canvas>(), alreadyDisabled),
                "S7: an already-disabled Canvas must also be reused.");

            // Contracted's StartGame failsafe can clear foreign groups, but cannot undo scan concealment.
            CanvasGroup probe = second.ElementGroups[0];
            float probeAlpha = probe.alpha;
            HudSuppressionRegistry.Suppress(probe, "other-holder");
            HudSuppressionRegistry.ForceRestoreAll("ScanRendererRegression force restore");
            Check(HudSuppressionRegistry.SuppressedGroupCount == 0 && probe.alpha == probeAlpha,
                "S7: ForceRestoreAll must unwind the foreign group suppression (harness precondition).");
            bool stillConcealed = true;
            foreach (Transform root in second.Roots)
                stillConcealed &= !HudFixture.Rendered(root) && !root.GetComponent<Canvas>().enabled;
            Check(stillConcealed, "S7: ForceRestoreAll must leave every scan root concealed without a re-suppression tick.");
            s.Controller.LateTick();
            Check(HudSuppressionRegistry.SuppressedGroupCount == 0 && !HudFixture.Rendered(second.Elements[0]),
                "S7: LateTick must keep concealment independent of the suppression registry.");

            s.Controller.Shutdown();
            int hides = s.Overlay.HideCalls;
            int requests = s.TintRequests;
            s.Controller.Shutdown();
            UnityEngine.Object.FlushDestroyed();
            Check(second.HasRootComponents(secondComponents) && alreadyDisabled != null && !alreadyDisabled.enabled,
                "S7: Shutdown must preserve every original component and the pre-existing Canvas's disabled state.");
            revealed = true;
            foreach (RectTransform element in second.Elements)
                revealed &= HudFixture.Rendered(element);
            Check(revealed && s.Overlay.HideCalls == hides && s.TintRequests == requests,
                "S7: double Shutdown must reveal the elements without hiding or tinting twice.");
            Check(HudSuppressionRegistry.SuppressedGroupCount == 0,
                "S7: Shutdown twice must leave no suppressed group.");
            Check(!ScanNodeLabelOverrides.HasReader && s.Overlay.DestroyCalls >= 1,
                "S7: Shutdown must detach the reader and destroy the overlay.");
        }

        private static void StockLabelHiddenAfterReactivation()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline);
            HudFixture f = s.Fixture;
            s.Assign(0, Scenario.NewNode(0), "CCTV Camera", "facility surveillance");
            Check(HudFixture.Rendered(f.Headers[0].transform) && HudFixture.Rendered(f.HeaderBoxes[0]),
                "F2a: the assigned stock CCTV label must render before the custom surface owns it.");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2a: the custom scan must own the CCTV label.");

            // Vanilla reactivates the slot; ScanNodeFade then writes the authored group in OnEnable and Update.
            f.Elements[0].gameObject.SetActive(false);
            f.Elements[0].gameObject.SetActive(true);
            s.ForeignFade(0, 0f);
            s.ForeignFade(0, 1f);
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2a: reactivation must leave the custom scan Rendered.");
            Check(!HudFixture.Rendered(f.Headers[0].transform),
                "F2a: stock HeaderText must stay hidden after reactivation and the foreign fade reaches one.");
            Check(!HudFixture.Rendered(f.Subtexts[0].transform),
                "F2a: stock SubText must stay hidden after reactivation and the foreign fade reaches one.");
            Check(!HudFixture.Rendered(f.HeaderBoxes[0]) && !HudFixture.Rendered(f.SubBoxes[0]),
                "F2a: both stock text boxes must stay hidden after reactivation and the foreign fade reaches one.");
            Check(s.Slot(0).Visible && s.Slot(0).Header == "CCTV Camera" && s.Slot(0).Subtext == "facility surveillance",
                "F2a: the CCTV label must appear once, from the visible overlay slot only.");
        }

        private static void RingsHiddenWhileOwned()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 4);
            HudFixture f = s.Fixture;
            bool visibleBeforeOwnership = HudFixture.Rendered(f.Total.transform);
            for (int i = 0; i < f.Elements.Length; i++)
            {
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");
                foreach (Transform ring in f.Rings[i])
                    visibleBeforeOwnership &= HudFixture.Rendered(ring);
            }
            Check(visibleBeforeOwnership, "F2b: the assigned stock rings and TotalNum must render before ownership.");
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2b: the custom scan must own the assigned elements.");
            for (int i = 0; i < f.Elements.Length; i++)
            {
                s.AnimatorCircle(i);
                s.ForeignFade(i, 1f);
            }
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2b: foreign alpha writes must not change the custom scan's role.");
            bool ringsHidden = true;
            foreach (Transform[] rings in f.Rings)
            {
                foreach (Transform ring in rings)
                    ringsHidden &= !HudFixture.Rendered(ring);
            }
            Check(ringsHidden, "F2b: every stock ring must stay hidden while owned despite Animator and foreign fade writes.");
            Check(!HudFixture.Rendered(f.Total.transform), "F2b: the stock TotalNum must also stay hidden while owned.");
        }

        private static void ExactHandback()
        {
            Scenario s = Scenario.Start(HudTheme.Hairline, 4);
            HudFixture f = s.Fixture;
            Component[][] before = f.CaptureRootComponents();
            var alphas = new float[f.Elements.Length];
            for (int i = 0; i < f.Elements.Length; i++)
            {
                alphas[i] = f.ElementGroups[i].alpha;
                s.Assign(i, Scenario.NewNode(i % 3), "Node " + i, "");
            }
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2d: the custom scan must own the elements before hand-back.");
            bool untouched = true;
            for (int i = 0; i < f.Elements.Length; i++)
            {
                untouched &= f.ElementGroups[i].alpha == alphas[i];
                s.ForeignFade(i, 1f);
            }
            Check(untouched, "F2d: owning the scan must never write the authored root alphas.");

            s.HandBackToVanilla();
            Check(s.Frame() == ScanSurfaceRole.Stock, "F2d: Vanilla must hand the scan back to stock.");
            Check(f.HasRootComponents(before),
                "F2d: hand-back must restore each root's exact component references and order after the frame flush.");
            bool revealed = HudFixture.Rendered(f.Total.transform);
            untouched = true;
            for (int i = 0; i < f.Elements.Length; i++)
            {
                untouched &= f.ElementGroups[i].alpha == 1f;
                revealed &= HudFixture.Rendered(f.Headers[i].transform);
                foreach (Transform ring in f.Rings[i])
                    revealed &= HudFixture.Rendered(ring);
            }
            Check(untouched, "F2d: hand-back must keep each authored alpha at the last foreign write, not an old snapshot.");
            Check(revealed, "F2d: every assigned stock header, ring and the total must render after hand-back.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            Check(s.Frame() == ScanSurfaceRole.Rendered, "F2d: switching back must re-own the scan.");
            bool concealed = !HudFixture.Rendered(f.Total.transform);
            foreach (Transform root in f.Elements)
                concealed &= !HudFixture.Rendered(root);
            Check(concealed, "F2d: every assigned element and the total must be concealed again after re-owning.");

            s.Controller.Shutdown();
            UnityEngine.Object.FlushDestroyed();
            Check(f.HasRootComponents(before),
                "F2d: Shutdown must again restore each root's exact component references and order.");
            revealed = HudFixture.Rendered(f.Total.transform);
            untouched = true;
            for (int i = 0; i < f.Elements.Length; i++)
            {
                untouched &= f.ElementGroups[i].alpha == 1f;
                revealed &= HudFixture.Rendered(f.Headers[i].transform);
                foreach (Transform ring in f.Rings[i])
                    revealed &= HudFixture.Rendered(ring);
            }
            Check(untouched && revealed, "F2d: Shutdown must leave the last foreign alphas intact and every assigned stock label rendering.");
        }

        private static void NodeClassMapping()
        {
            Check(ScanLabelClasses.FromNodeType(2) == ScanLabelClass.Scrap, "S8: nodeType 2 must map to Scrap.");
            Check(ScanLabelClasses.FromNodeType(1) == ScanLabelClass.Enemy, "S8: nodeType 1 must map to Enemy.");
            Check(ScanLabelClasses.FromNodeType(0) == ScanLabelClass.Location, "S8: nodeType 0 must map to Location.");
            Check(ScanLabelClasses.FromNodeType(7) == ScanLabelClass.Location && ScanLabelClasses.FromNodeType(-1) == ScanLabelClass.Location,
                "S8: an unknown nodeType must read as a location.");
        }
    }
}
