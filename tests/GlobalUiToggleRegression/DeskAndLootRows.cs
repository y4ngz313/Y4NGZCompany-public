using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (S7): executes the linked desk, loot and popup models. Popup inputs are the
    /// identities vanilla currently exposes, never a test-owned queue or lifetime clock.
    /// Transition outputs prove the renderer's decisions, not Unity claim application or visuals.
    /// </summary>
    internal static class DeskAndLootRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ReceiptSurvivesSourceMutationAndClear(assert);
                ReceiptGroupsByTypeRatherThanDisplayName(assert);
                ReceiptKeepsCapturedBuyingRate(assert);
                ReceiptUsesAuthoritativeCredits(assert);
                ReceiptKeepsVanillaCreditingEligibility(assert);
                ReceiptRejectsSupersededCapture(assert);
                ReceiptResetRejectsOutstandingCapture(assert);
                DeskOwnerLossHandsBackMidSale(assert);
                VanillaKeepsDeskLootAndPopupStock(assert);
                PopupSlotsExpireIndependently(assert);
                PopupReuseRejectsOlderChildren(assert);
                PopupAttachesToAnInflightModel(assert);
                PopupResetRejectsPreviousRoundChildren(assert);
                HologramsCannotBecomeChromeTargets(assert);
                PopupOwnerLossHandsBackOnlyLiveClaims(assert);
                PopupThirdPartyHandbackDoesNotRetint(assert);
            }
            finally
            {
                ResetOwnership();
            }
        }

        private static void ReceiptSurvivesSourceMutationAndClear(Action<bool, string> assert)
        {
            var items = new List<DeskSaleItem>
            {
                new DeskSaleItem(101, 1, "Axle", true, 17),
                new DeskSaleItem(101, 1, "Axle", true, 23),
                new DeskSaleItem(202, 2, "Lamp", true, 61),
            };
            var snapshot = new DeskSaleSnapshot(items, 0.6f);
            var model = new DeskSaleReceiptModel();
            DeskSalePending pending = model.Begin(9, snapshot);
            items[0] = new DeskSaleItem(999, 3, "Replacement", false, 9999);
            items.Add(new DeskSaleItem(404, 4, "Late item", true, 700));
            items.Clear();
            bool presented = model.Present(pending, 79, 10f);
            Check(assert, presented && model.Active.Snapshot.ItemCount == 3
                && model.Active.Snapshot.LineCount == 2 && model.Active.Snapshot.EligibleValue == 101
                && HasLine(model.Active.Snapshot, 101, "Axle", 2, 40)
                && HasLine(model.Active.Snapshot, 202, "Lamp", 1, 61),
                "DL01: a receipt must retain captured item names, counts and values after the desk items are replaced and cleared.");
        }

        private static void ReceiptGroupsByTypeRatherThanDisplayName(Action<bool, string> assert)
        {
            var snapshot = new DeskSaleSnapshot(new[]
            {
                new DeskSaleItem(11, 1, "Cog", true, 13),
                new DeskSaleItem(22, 2, "Cog", true, 29),
                new DeskSaleItem(11, 1, "Cog", true, 17),
                new DeskSaleItem(33, 3, "Bell", true, 41),
            }, 1f);
            Check(assert, snapshot.ItemCount == 4 && snapshot.LineCount == 3
                && HasLine(snapshot, 11, "Cog", 2, 30)
                && HasLine(snapshot, 22, "Cog", 1, 29)
                && HasLine(snapshot, 33, "Bell", 1, 41),
                "DL02: the receipt must combine repeated item types without merging different types that share a display name.");
        }

        private static void ReceiptKeepsCapturedBuyingRate(Action<bool, string> assert)
        {
            DeskSaleSnapshot snapshot = OneItemSnapshot(101, 0.635f);
            Check(assert, snapshot.BuyingRate == 0.635f && HasNumbers(snapshot.FormatTotal(79), 101m, 63.5m, 79m),
                "DL03: the receipt must display the captured buying rate as 63.5 percent without rounding it to a whole percent.");
        }

        private static void ReceiptUsesAuthoritativeCredits(Action<bool, string> assert)
        {
            var model = new DeskSaleReceiptModel();
            bool shown = model.Present(model.Begin(9, OneItemSnapshot(101, 0.6f)), 79, 10f);
            Check(assert, shown && model.Active.CreditsEarned == 79
                && HasNumbers(model.Active.TotalText, 101m, 60m, 79m),
                "DL04: the receipt must show the authoritative 79 credits, not a recomputed item-value times buying-rate estimate.");
        }

        private static void ReceiptKeepsVanillaCreditingEligibility(Action<bool, string> assert)
        {
            var snapshot = new DeskSaleSnapshot(new[]
            {
                new DeskSaleItem(11, 1, "Scrap", true, 40),
                new DeskSaleItem(14, 14, "Apparatus", false, 80),
                new DeskSaleItem(22, 2, "Tool", false, 900),
            }, 1f);
            bool apparatusCredited = false;
            bool toolIgnored = false;
            for (int i = 0; i < snapshot.LineCount; i++)
            {
                DeskSaleLine line = snapshot.GetLine(i);
                if (line.TypeKey == 14)
                    apparatusCredited = line.EarnsCredits;
                if (line.TypeKey == 22)
                    toolIgnored = !line.EarnsCredits;
            }
            Check(assert, snapshot.ItemCount == 3 && snapshot.EligibleValue == 120
                && apparatusCredited && toolIgnored,
                "DL05: receipt credit eligibility must include apparatus item 14 but must not count ordinary non-scrap tools.");
        }

        private static void ReceiptRejectsSupersededCapture(Action<bool, string> assert)
        {
            var model = new DeskSaleReceiptModel();
            DeskSalePending stale = model.Begin(9, OneItemSnapshot(10));
            DeskSalePending current = model.Begin(9, OneItemSnapshot(20));
            DeskSalePending otherDesk = model.Begin(10, OneItemSnapshot(30));
            bool rejected = !model.Present(stale, 10, 1f) && model.Active == null;
            bool latestAccepted = model.Present(current, 20, 2f)
                && model.Active.Snapshot.EligibleValue == 20;
            bool otherAccepted = model.Present(otherDesk, 30, 3f)
                && model.Active.Snapshot.EligibleValue == 30;
            bool duplicateRejected = !model.Present(otherDesk, 30, 4f) && model.Active == null;
            Check(assert, rejected && latestAccepted && otherAccepted && duplicateRejected,
                "DL06: superseded or consumed sale captures must fall back to stock without invalidating an independent desk's pending sale.");
        }

        private static void ReceiptResetRejectsOutstandingCapture(Action<bool, string> assert)
        {
            var model = new DeskSaleReceiptModel();
            DeskSalePending previousRound = model.Begin(9, OneItemSnapshot(10));
            model.Reset();
            DeskSalePending nextRound = model.Begin(9, OneItemSnapshot(20));
            bool staleRejected = !model.Present(previousRound, 10, 1f);
            bool nextAccepted = model.Present(nextRound, 20, 2f);
            Check(assert, staleRejected && nextAccepted && model.Active.CreditsEarned == 20
                && model.Active.Snapshot.EligibleValue == 20,
                "DL07: reset must reject an outstanding previous-round sale even when the same desk starts a new sale.");
        }

        private static void DeskOwnerLossHandsBackMidSale(Action<bool, string> assert)
        {
            StartOwned();
            var model = new DeskSaleReceiptModel();
            model.Present(model.Begin(9, OneItemSnapshot(101)), 79, 10f);
            var rewards = new StockGraphic();
            var otherSurface = new StockGraphic { Suppressed = true, Tint = 99 };
            var claims = new DeskSaleStockClaims<StockGraphic>(
                new[] { rewards }, new object[] { rewards },
                target => { target.Suppressed = true; target.Tint = 2; },
                target => { target.Suppressed = false; target.Tint = 0; target.Releases++; },
                StockHudHandback.HandBack);
            bool tintedAfterRestore = false;
            StockHudHandback.PresetTint = targets =>
            {
                tintedAfterRestore = !rewards.Suppressed && rewards.Tint == 0;
                foreach (StockGraphic graphic in new[] { rewards, otherSurface })
                {
                    if (StockHudHandback.MayTint(graphic))
                        graphic.Tint = 7;
                }
            };
            claims.Sync(DeskCanPresent(model, 10.5f));
            bool started = claims.Held && rewards.Suppressed;

            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.DeskSale
                ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            bool hidden = !DeskCanPresent(model, 11f);
            claims.Sync(!hidden);
            claims.Sync(!hidden);
            bool restored = !claims.Held && !rewards.Suppressed && rewards.Releases == 1
                && rewards.Tint == 7 && tintedAfterRestore;

            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            bool resumed = DeskCanPresent(model, 11.5f) && model.Active.StartedAt == 10f;
            bool expired = !DeskCanPresent(model, 10f + DeskSaleReceiptModel.LifetimeSeconds);
            Check(assert, started && hidden && restored && resumed && expired
                && otherSurface.Suppressed && otherSurface.Tint == 99 && otherSurface.Releases == 0,
                "DL08: losing desk ownership mid-sale must restore stock before tint exactly once, hide the receipt and preserve its original expiry.");
        }

        private static void VanillaKeepsDeskLootAndPopupStock(Action<bool, string> assert)
        {
            StartOwned();
            HudSurfaceOwnership.ModeProvider = surface => HudSurfaceMode.On;
            HudSurfaceOwnership.Resolve();
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            HudSurfaceOwnership.Resolve();
            Check(assert, HudSurfaceOwnership.OwnerOf(HudSurface.DeskSale).Kind == HudSurfaceOwnerKind.Stock && PopupStock,
                "DL15: Vanilla must return desk and scrap popup ownership to stock even when all coverage modes are On.");
        }

        private static void PopupSlotsExpireIndependently(Action<bool, string> assert)
        {
            var model = new ScrapCollectedSlotModel<object>();
            var first = new object();
            var second = new object();
            var third = new object();
            model.Displayed(0, first);
            model.Displayed(1, second);
            model.Displayed(2, third);
            ScrapCollectedSlotTransition a = model.Update(0, first, true, false, true);
            ScrapCollectedSlotTransition b = model.Update(1, second, true, false, true);
            ScrapCollectedSlotTransition c = model.Update(2, third, true, false, true);
            bool allShown = a.Show && a.Claim && b.Show && b.Claim && c.Show && c.Claim;

            // Vanilla destroys only the first model; no elapsed-time assumption participates.
            ScrapCollectedSlotTransition expired = model.Update(0, null, true, false, true);
            b = model.Update(1, second, true, false, true);
            c = model.Update(2, third, true, false, true);
            Check(assert, allShown && !expired.Show && expired.Release && !expired.TintOnHandback
                && b.Show && !b.Claim && !b.Release && c.Show && !c.Claim && !c.Release,
                "DL16: destroying one live popup model must release only its slot while the other two stay visible.");
        }

        private static void PopupReuseRejectsOlderChildren(Action<bool, string> assert)
        {
            var model = new ScrapCollectedSlotModel<object>();
            var oldChild = new object();
            var replacement = new object();
            model.Displayed(0, oldChild);
            bool firstShown = model.Visible(0, oldChild, true);
            model.Displayed(0, replacement);
            bool replacementShown = model.Visible(0, replacement, true);

            // The new child is destroyed before the old child finishes Unity's deferred teardown.
            bool oldChildRejected = !model.Visible(0, oldChild, true);
            bool retiredStaysHidden = !model.Visible(0, replacement, true);
            model.Displayed(0, replacement);
            bool nextDisplayShown = model.Visible(0, replacement, true);
            Check(assert, firstShown && replacementShown && oldChildRejected && retiredStaysHidden && nextDisplayShown,
                "DL17: a reused popup slot must retire a mismatched old child and show again only after a new vanilla display.");
        }

        private static void PopupAttachesToAnInflightModel(Action<bool, string> assert)
        {
            var model = new ScrapCollectedSlotModel<object>();
            var alreadyDisplayed = new object();
            ScrapCollectedSlotTransition empty = model.Update(1, null, true, false, true);
            ScrapCollectedSlotTransition attached = model.Update(1, alreadyDisplayed, true, false, true);
            Check(assert, !empty.Show && !empty.Claim && attached.Show && attached.Claim && !attached.Release,
                "DL18: attaching after vanilla starts a popup must adopt its live model without another display event.");
        }

        private static void PopupResetRejectsPreviousRoundChildren(Action<bool, string> assert)
        {
            var model = new ScrapCollectedSlotModel<object>();
            var oldChild = new object();
            var nextRoundChild = new object();
            model.Displayed(2, oldChild);
            bool started = model.Visible(2, oldChild, true);
            model.Clear();
            bool oldHidden = !model.Visible(2, oldChild, true);
            model.Displayed(2, nextRoundChild);
            Check(assert, started && oldHidden && model.Visible(2, nextRoundChild, true),
                "DL19: a round reset must not resurrect an old popup child but must accept the next round's vanilla display.");
        }

        private static void HologramsCannotBecomeChromeTargets(Action<bool, string> assert)
        {
            bool modelProtected = !ScrapCollectedChromeTarget.ClaimCanvasGroup(true, false)
                && !ScrapCollectedChromeTarget.HideGraphicOnly(true, false)
                && !ScrapCollectedChromeTarget.ClaimCanvasGroup(true, true)
                && !ScrapCollectedChromeTarget.HideGraphicOnly(true, true);
            bool parentPreservesModel = !ScrapCollectedChromeTarget.ClaimCanvasGroup(false, true)
                && ScrapCollectedChromeTarget.HideGraphicOnly(false, true);
            bool ordinaryChrome = ScrapCollectedChromeTarget.ClaimCanvasGroup(false, false)
                && !ScrapCollectedChromeTarget.HideGraphicOnly(false, false);
            Check(assert, modelProtected && parentPreservesModel && ordinaryChrome,
                "DL20: holograms and their descendants must never be chrome targets, and ancestor chrome must not hide the model.");
        }

        private static void PopupOwnerLossHandsBackOnlyLiveClaims(Action<bool, string> assert)
        {
            StartOwned();
            var model = new ScrapCollectedSlotModel<object>();
            var first = new object();
            var second = new object();
            model.Displayed(0, first);
            model.Displayed(1, second);
            ScrapCollectedSlotTransition a = model.Update(0, first, PopupOwned, false, true);
            ScrapCollectedSlotTransition b = model.Update(1, second, PopupOwned, false, true);
            bool started = a.Show && a.Claim && b.Show && b.Claim;

            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.ScrapCollected
                ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            HudSurfaceOwnership.Resolve();
            a = model.Update(0, first, PopupOwned, PopupStock, true);
            b = model.Update(1, second, PopupOwned, PopupStock, true);
            ScrapCollectedSlotTransition unused = model.Update(2, null, PopupOwned, PopupStock, true);
            bool handedBack = !a.Show && a.Release && a.TintOnHandback
                && !b.Show && b.Release && b.TintOnHandback && !unused.Release;
            ScrapCollectedSlotTransition repeated = model.Update(0, first, PopupOwned, PopupStock, true);

            HudSurfaceOwnership.ModeProvider = null;
            HudSurfaceOwnership.Resolve();
            ScrapCollectedSlotTransition resumed = model.Update(0, first, PopupOwned, PopupStock, true);
            Check(assert, started && handedBack && !repeated.Release && resumed.Show && resumed.Claim
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeskSale),
                "DL21: losing popup ownership mid-display must hide and hand back each claimed slot once without retiring the live model.");
        }

        private static void PopupThirdPartyHandbackDoesNotRetint(Action<bool, string> assert)
        {
            StartOwned();
            const string popupOwner = "Regression.PopupOwner";
            var model = new ScrapCollectedSlotModel<object>();
            var child = new object();
            model.Displayed(0, child);
            ScrapCollectedSlotTransition started = model.Update(0, child, PopupOwned, false, true);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == popupOwner;
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.ScrapCollected, popupOwner);
            ScrapCollectedSlotTransition handedBack = model.Update(0, child, PopupOwned, PopupStock, true);
            Check(assert, started.Show && started.Claim && !handedBack.Show && handedBack.Release
                && !handedBack.TintOnHandback,
                "DL22: handing an active popup to a third-party owner must release stock claims without applying our preset tint.");
        }

        private static bool HasLine(DeskSaleSnapshot snapshot, int type, string name, int count, long value)
        {
            for (int i = 0; i < snapshot.LineCount; i++)
            {
                DeskSaleLine line = snapshot.GetLine(i);
                if (line.TypeKey == type)
                    return line.Name == name && line.Count == count && line.Value == value;
            }
            return false;
        }

        private static DeskSaleSnapshot OneItemSnapshot(int value, float rate = 1f) =>
            new DeskSaleSnapshot(new[] { new DeskSaleItem(11, 1, "Cog", true, value) }, rate);

        private static bool HasNumbers(string text, params decimal[] expected)
        {
            MatchCollection matches = Regex.Matches(text, @"-?\d+(?:\.\d+)?", RegexOptions.CultureInvariant);
            if (matches.Count != expected.Length)
                return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (!decimal.TryParse(matches[i].Value, NumberStyles.Number, CultureInfo.InvariantCulture,
                        out decimal actual) || actual != expected[i])
                    return false;
            }
            return true;
        }

        private static bool DeskCanPresent(DeskSaleReceiptModel model, float now) =>
            model.CanPresent(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.DeskSale), true, true, false, now);

        private sealed class StockGraphic
        {
            internal bool Suppressed;
            internal int Tint;
            internal int Releases;
        }

        private static bool PopupOwned => HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ScrapCollected);
        private static bool PopupStock => HudSurfaceOwnership.OwnerOf(HudSurface.ScrapCollected).Kind == HudSurfaceOwnerKind.Stock;

        private static void StartOwned()
        {
            ResetOwnership();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
        }

        private static void ResetOwnership()
        {
            StockHudHandback.PresetTint = null;
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        private static void Check(Action<bool, string> assert, bool passed, string message)
        {
            assert(passed, message);
            if (passed)
                Console.WriteLine("PASS: " + message);
        }
    }
}
