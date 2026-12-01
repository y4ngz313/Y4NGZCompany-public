using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (S2): the hotbar renderer's engine-free core. Drives the production
    /// <see cref="HotbarViewModel{TSprite}"/>, <see cref="HotbarStockClaims{T}"/> and
    /// <see cref="HotbarSurfaceGate"/> (linked) with a fake vanilla HUD whose slot arrays are replaced
    /// the way HotbarPlus replaces them, and through Core's real theme publisher and ownership resolver.
    /// </summary>
    internal static class HotbarRendererRows
    {
        private const string HotbarPlus = "FlipMods.HotbarPlus";
        private const float PulseSeconds = HotbarViewModel<Sprite>.PulseSeconds;

        // A neutral content style for rows about mirroring, selection and pulses (the unthemed one);
        // HB4 checks an upper-case look's re-casing, HB8 that no style touches item art.
        private static readonly HotbarContentStyle Plain = HotbarContentStyle.Verbatim;
        private static readonly HotbarContentStyle Upper = new HotbarContentStyle(true, 1f, false);
        private static readonly HotbarContentStyle[] Styles =
        {
            Plain, Upper, new HotbarContentStyle(false, 0.5f, true), new HotbarContentStyle(true, 0.25f, true),
        };

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                SlotCountFollowsLiveArrays(assert);
                SelectionMirrorsSelectedSlot(assert);
                OnlyDropAndPlacePulse(assert);
                HandsFullFollowsTheSourceWhileOwned(assert);
                UtilitySlotIsIndependentOfVitalsAndHotbar(assert);
                HandsFullHasOneOwner(assert);
                OwnerLossHandsBackExactlyThatGroup(assert);
                ItemArtworkIsVerbatimInEveryStyle(assert);
                HotbarUnlockedSlotsComeFromUpgradesNotTheFrameArray(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void SlotCountFollowsLiveArrays(Action<bool, string> assert)
        {
            var source = new Source(4);
            var vm = new HotbarViewModel<Sprite>();
            source.Fill(0, new Sprite());
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1f);
            assert(vm.SlotCount == 4 && vm.KeyNumbersShown,
                $"HB1: four live slots must give SlotCount 4 with key numbers (got {vm.SlotCount}, {vm.KeyNumbersShown}).");

            // HotbarPlus replaces both arrays with new, longer ones.
            source.Resize(6);
            source.Fill(5, new Sprite());
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1.1f);
            bool labelsNull = true;
            for (int i = 0; i < 6; i++)
                labelsNull &= vm.GetSlot(i).KeyLabel == null;
            assert(vm.SlotCount == 6 && !vm.KeyNumbersShown && labelsNull,
                $"HB1: six live slots must give SlotCount 6, no key numbers and null labels (got {vm.SlotCount}, "
                + $"{vm.KeyNumbersShown}, labels null {labelsNull}).");
            assert(vm.GetSlot(5).Occupied && vm.GetSlot(0).Occupied,
                "HB1: the grown arrays must be mirrored live, both the slot only they hold and the item kept in slot 0.");
            assert(NoneOccupiedFrom(vm, 6),
                "HB1: no slot beyond the grown count may report occupied.");

            // And back to four new arrays: the two extra slots and their items are gone.
            source.Resize(4);
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1.2f);
            string labels = vm.GetSlot(0).KeyLabel + "," + vm.GetSlot(1).KeyLabel + ","
                + vm.GetSlot(2).KeyLabel + "," + vm.GetSlot(3).KeyLabel;
            assert(vm.SlotCount == 4 && vm.KeyNumbersShown && labels == "1,2,3,4",
                $"HB1: back at four live slots the labels must be exactly 1,2,3,4 (got {vm.SlotCount}, {labels}).");
            assert(NoneOccupiedFrom(vm, 4),
                "HB1: no slot beyond the shrunk count may report occupied.");
        }

        private static void SelectionMirrorsSelectedSlot(Action<bool, string> assert)
        {
            var source = new Source(4);
            var vm = new HotbarViewModel<Sprite>();

            source.SelectedSlot = 2;
            vm.Refresh(source, HotbarWriter.Switch, true, true, Plain, Plain, 1f);
            assert(SelectedMask(vm) == "0010" && !vm.Utility.Selected,
                $"HB2: SelectedSlot 2 must select only slot 2 (got {SelectedMask(vm)}, utility {vm.Utility.Selected}).");

            source.SelectedSlot = 50;
            vm.Refresh(source, HotbarWriter.Switch, true, true, Plain, Plain, 1.1f);
            assert(SelectedMask(vm) == "0000" && vm.Utility.Selected,
                $"HB2: SelectedSlot 50 must select the utility slot and no main slot (got {SelectedMask(vm)}, "
                + $"utility {vm.Utility.Selected}).");

            source.SelectedSlot = 7;
            vm.Refresh(source, HotbarWriter.Switch, true, true, Plain, Plain, 1.2f);
            assert(SelectedMask(vm) == "0000" && !vm.Utility.Selected,
                $"HB2: SelectedSlot 7 with four slots must select nothing (got {SelectedMask(vm)}, "
                + $"utility {vm.Utility.Selected}).");
        }

        private static void OnlyDropAndPlacePulse(Action<bool, string> assert)
        {
            var source = new Source(4);
            var vm = new HotbarViewModel<Sprite>();
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1f);

            // GrabObjectClientRpc fills the slot through SwitchToItemSlot(slot, item).
            var flashlight = new Sprite();
            source.Fill(1, flashlight);
            vm.Refresh(source, HotbarWriter.Grab, true, true, Plain, Plain, 1.1f);
            HotbarSlotView<Sprite> grabbed = vm.GetSlot(1);
            assert(grabbed.Occupied && ReferenceEquals(grabbed.Sprite, flashlight) && grabbed.Pulse == 0f,
                $"HB3: a Grab fill must occupy slot 1 with the stock sprite and no pulse (occupied {grabbed.Occupied}, "
                + $"pulse {grabbed.Pulse}).");

            source.SelectedSlot = 1;
            vm.Refresh(source, HotbarWriter.Switch, true, true, Plain, Plain, 1.2f);
            assert(MaxPulse(vm) == 0f, $"HB3: a Switch must start no pulse (max pulse {MaxPulse(vm)}).");

            // DiscardHeldObject disabled the icon before SetObjectAsNoLongerHeld runs.
            const float dropTime = 2f;
            source.Empty(1);
            vm.Refresh(source, HotbarWriter.Drop, true, true, Plain, Plain, dropTime);
            HotbarSlotView<Sprite> dropped = vm.GetSlot(1);
            assert(!dropped.Occupied && dropped.Pulse == 1f,
                $"HB3: a Drop must empty slot 1 and pulse it at 1 (occupied {dropped.Occupied}, pulse {dropped.Pulse}).");

            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, dropTime + PulseSeconds * 0.5f);
            float half = vm.GetSlot(1).Pulse;
            assert(half > 0f && half < 1f, $"HB3: half-way through the pulse it must be between 0 and 1 (got {half}).");

            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, dropTime + PulseSeconds);
            float atEnd = vm.GetSlot(1).Pulse;
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, dropTime + PulseSeconds + 0.1f);
            float after = vm.GetSlot(1).Pulse;
            assert(atEnd == 0f && after == 0f,
                $"HB3: the pulse must be 0 at and after PulseSeconds (got {atEnd}, {after}).");

            // DestroyItemInSlot empties a slot without the player dropping anything.
            source.Fill(2, new Sprite());
            vm.Refresh(source, HotbarWriter.Grab, true, true, Plain, Plain, 3f);
            source.Empty(2);
            vm.Refresh(source, HotbarWriter.Destroy, true, true, Plain, Plain, 3.1f);
            assert(!vm.GetSlot(2).Occupied && MaxPulse(vm) == 0f,
                $"HB3: a Destroy transition must start no pulse (max pulse {MaxPulse(vm)}).");

            // PlaceGrabbableObject of the utility item.
            source.FillUtility(new Sprite());
            vm.Refresh(source, HotbarWriter.Grab, true, true, Plain, Plain, 4f);
            source.EmptyUtility();
            vm.Refresh(source, HotbarWriter.Place, true, true, Plain, Plain, 4.1f);
            assert(!vm.Utility.Occupied && vm.Utility.Pulse == 1f && MaxSlotPulse(vm) == 0f,
                $"HB3: a Place of the utility item must pulse the utility slot alone (utility pulse {vm.Utility.Pulse}, "
                + $"main max {MaxSlotPulse(vm)}).");
        }

        private static void HandsFullFollowsTheSourceWhileOwned(Action<bool, string> assert)
        {
            const string stockText = "[Hands full]";
            var source = new Source(4) { HandsFullText = stockText };
            var vm = new HotbarViewModel<Sprite>();

            source.IsHandsFull = true;
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1f);
            bool shownOwned = vm.HandsFullShown;
            source.IsHandsFull = false;
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1.1f);
            bool hiddenOwned = !vm.HandsFullShown;
            source.IsHandsFull = true;
            vm.Refresh(source, HotbarWriter.Frame, false, true, Plain, Plain, 1.2f);
            bool hiddenNotOwned = !vm.HandsFullShown;
            assert(shownOwned && hiddenOwned && hiddenNotOwned,
                $"HB4: HANDS FULL must follow holdingTwoHandedItem while Hotbar is owned and hide when it is not "
                + $"(owned+full {shownOwned}, owned+empty hidden {hiddenOwned}, not owned hidden {hiddenNotOwned}).");

            vm.Refresh(source, HotbarWriter.Frame, true, true, Upper, Upper, 1.4f);
            assert(vm.HandsFullText == "[HANDS FULL]",
                $"HB4: under an upper-case look the HANDS FULL text must be upper case (got '{vm.HandsFullText}').");

            source.HandsFullText = "[Hands occupied]";
            vm.Refresh(source, HotbarWriter.Frame, true, true, Upper, Upper, 1.5f);
            assert(vm.HandsFullText == "[HANDS OCCUPIED]",
                $"HB4: a changed source text must be re-cased (got '{vm.HandsFullText}').");
        }

        private static void UtilitySlotIsIndependentOfVitalsAndHotbar(Action<bool, string> assert)
        {
            Reset();
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Vitals
                ? HudSurfaceMode.Off : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            assert(!HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals) && HotbarSurfaceGate.UtilitySlotOwned,
                "HB5: with Vitals stock the utility slot must stay owned by Y4NGZUI.");

            var source = new Source(4);
            var utilityItem = new Sprite();
            source.FillUtility(utilityItem);
            var vm = new HotbarViewModel<Sprite>();
            var stock = new Stock(4);
            var claims = new HotbarStockClaims<StockObject>(Suppress, Release, HandBackNow);
            RefreshFromGate(vm, source, 1f);
            claims.Sync(HotbarSurfaceGate.HotbarOwned, HotbarSurfaceGate.UtilitySlotOwned, stock);
            assert(vm.UtilityDrawn && vm.Utility.Occupied && ReferenceEquals(vm.Utility.Sprite, utilityItem)
                && vm.UtilityAlpha > 0f,
                $"HB5: with Vitals stock the renderer must still draw the utility slot (drawn {vm.UtilityDrawn}, "
                + $"alpha {vm.UtilityAlpha}).");
            assert(claims.MainClaimCount == stock.MainCount && claims.UtilityClaimCount == stock.UtilityCount,
                $"HB5: owning both surfaces must claim every stock object (main {claims.MainClaimCount}/"
                + $"{stock.MainCount}, utility {claims.UtilityClaimCount}/{stock.UtilityCount}).");

            HudSurfaceOwnership.PluginLoadedProbe = id => id == HotbarPlus;
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Hotbar, HotbarPlus);
            HudSurfaceOwnership.Resolve();
            RefreshFromGate(vm, source, 1.1f);
            claims.Sync(HotbarSurfaceGate.HotbarOwned, HotbarSurfaceGate.UtilitySlotOwned, stock);
            assert(!vm.HotbarDrawn && vm.UtilityDrawn && vm.Utility.Occupied,
                $"HB5: yielding Hotbar to {HotbarPlus} must stop drawing the row and keep drawing the utility slot "
                + $"(hotbar {vm.HotbarDrawn}, utility {vm.UtilityDrawn}).");
            assert(claims.MainClaimCount == 0 && claims.UtilityClaimCount == stock.UtilityCount
                && stock.AllMain(o => o.Released == 1) && stock.AllUtility(o => o.Suppressed == 1 && o.Released == 0),
                $"HB5: yielding Hotbar must hand back the main claims and keep the utility claims (main "
                + $"{claims.MainClaimCount}, utility {claims.UtilityClaimCount}).");
        }

        private static void HandsFullHasOneOwner(Action<bool, string> assert)
        {
            var kinds = new[] { HudSurfaceOwnerKind.Stock, HudSurfaceOwnerKind.Y4ngzUi, HudSurfaceOwnerKind.ThirdParty };
            foreach (HudSurfaceOwnerKind hotbar in kinds)
            {
                foreach (HudSurfaceOwnerKind notifications in kinds)
                {
                    Reset();
                    HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Hotbar ? ModeFor(hotbar)
                        : surface == HudSurface.Notifications ? ModeFor(notifications) : HudSurfaceMode.Auto;
                    HudSurfaceOwnership.PluginLoadedProbe = id => id == HotbarPlus || id == "TestNotificationsHud";
                    HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Hotbar, HotbarPlus);
                    HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Notifications, "TestNotificationsHud");
                    UiThemeState.PublishHudTheme(HudTheme.Hairline);
                    HudSurfaceOwnership.Resolve();

                    string combo = $"Hotbar {hotbar}, Notifications {notifications}";
                    assert(HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar).Kind == hotbar
                        && HudSurfaceOwnership.OwnerOf(HudSurface.Notifications).Kind == notifications,
                        $"HB6: the fixture must resolve {combo}.");

                    var source = new Source(4) { IsHandsFull = true, HandsFullText = "[Hands full]" };
                    var vm = new HotbarViewModel<Sprite>();
                    RefreshFromGate(vm, source, 1f);
                    bool renderer = vm.HandsFullShown;
                    bool route = StatusTextCoverageGate.HandsFullNoticeActive;

                    assert(!(renderer && route),
                        $"HB6: HANDS FULL must have one owner, but with {combo} both the renderer and the "
                        + "Notifications route show it.");
                    assert(renderer == (hotbar == HudSurfaceOwnerKind.Y4ngzUi),
                        $"HB6: with {combo} the renderer must show HANDS FULL iff Y4NGZUI owns Hotbar (shown {renderer}).");
                    assert(route == (notifications == HudSurfaceOwnerKind.Y4ngzUi && hotbar != HudSurfaceOwnerKind.Y4ngzUi),
                        $"HB6: with {combo} the Notifications route must be active iff Y4NGZUI owns Notifications and "
                        + $"not Hotbar (active {route}).");
                }
            }
        }

        private static void OwnerLossHandsBackExactlyThatGroup(Action<bool, string> assert)
        {
            var stock = new Stock(4);
            var created = new List<StockObject>(stock.Everything());
            int suppressCalls = 0;
            int releaseCalls = 0;
            var handBacks = new List<object[]>();
            var releasedByRestore = new List<int>();
            var claims = new HotbarStockClaims<StockObject>(
                o => { suppressCalls++; o.Suppressed++; },
                o => { releaseCalls++; o.Released++; },
                (objects, restore) =>
                {
                    handBacks.Add((object[])objects.Clone());
                    int before = releaseCalls;
                    restore();
                    releasedByRestore.Add(releaseCalls - before);
                });

            claims.Sync(true, true, stock);
            assert(created.TrueForAll(o => o.Suppressed == 1 && o.Released == 0) && handBacks.Count == 0,
                "HB7: owning both groups must suppress every live stock object exactly once.");

            int suppressBefore = suppressCalls;
            int releaseBefore = releaseCalls;
            claims.Sync(true, true, stock);
            assert(suppressCalls == suppressBefore && releaseCalls == releaseBefore,
                "HB7: a repeated Sync with nothing changed must call neither suppress nor release.");

            // Deeper Pockets / HotbarPlus: new arrays, two frames and two icons longer.
            StockObject[] grown = stock.Grow(2);
            created.AddRange(grown);
            claims.Sync(true, true, stock);
            assert(suppressCalls == suppressBefore + 4 && releaseCalls == releaseBefore
                && Array.TrueForAll(grown, o => o.Suppressed == 1) && created.TrueForAll(o => o.Suppressed == 1),
                $"HB7: growing the arrays must suppress only the four new objects (suppress calls "
                + $"{suppressCalls - suppressBefore}, release calls {releaseCalls - releaseBefore}).");

            // A rebuilt icon array that no longer holds the last icon releases it.
            StockObject dropped = stock.Icons[stock.Icons.Length - 1];
            StockObject replacement = stock.ReplaceLastIcon();
            created.Add(replacement);
            claims.Sync(true, true, stock);
            assert(dropped.Released == 1 && replacement.Suppressed == 1 && releaseCalls == releaseBefore + 1,
                $"HB7: an object dropped from a replaced array must be released once (released {dropped.Released}, "
                + $"replacement suppressed {replacement.Suppressed}).");

            // Losing Hotbar mid-round hands back the main group alone.
            var heldMain = new List<StockObject>(stock.MainObjects());
            claims.Sync(false, true, stock);
            bool exactlyMain = handBacks.Count == 1 && SameSet(handBacks[0], heldMain);
            assert(exactlyMain && releasedByRestore.Count == 1 && releasedByRestore[0] == heldMain.Count,
                $"HB7: losing Hotbar must hand back exactly the {heldMain.Count} held main objects once, released by "
                + $"restore (hand-backs {handBacks.Count}, exact {exactlyMain}).");
            assert(heldMain.TrueForAll(o => o.Released == 1) && stock.AllUtility(o => o.Released == 0)
                && claims.MainClaimCount == 0 && claims.UtilityClaimCount == stock.UtilityCount,
                "HB7: losing Hotbar must release each main object once and leave the utility claims untouched.");

            claims.ReleaseAll();
            bool exactlyUtility = handBacks.Count == 2 && SameSet(handBacks[1], new List<StockObject>(stock.UtilityObjects()));
            assert(exactlyUtility && stock.AllUtility(o => o.Released == 1) && claims.UtilityClaimCount == 0,
                $"HB7: ReleaseAll must hand back the utility claims (hand-backs {handBacks.Count}, exact {exactlyUtility}).");

            assert(created.TrueForAll(o => o.Suppressed == o.Released) && suppressCalls == releaseCalls,
                $"HB7: suppress and release must balance for every object (suppress {suppressCalls}, release {releaseCalls}).");

            suppressBefore = suppressCalls;
            releaseBefore = releaseCalls;
            int handBacksBefore = handBacks.Count;
            claims.Sync(false, false, stock);
            claims.ReleaseAll();
            assert(suppressCalls == suppressBefore && releaseCalls == releaseBefore && handBacks.Count == handBacksBefore,
                "HB7: a repeated Sync after everything is handed back must make no calls.");
        }

        private static void ItemArtworkIsVerbatimInEveryStyle(Action<bool, string> assert)
        {
            var colors = new[]
            {
                new Color(0.2f, 0.6f, 0.9f, 0.8f), new Color(0.9f, 0.1f, 0.3f, 1f),
                new Color(0.4f, 0.4f, 0.1f, 0.5f), new Color(0.05f, 0.7f, 0.2f, 0.9f),
            };
            var utilityColor = new Color(0.7f, 0.3f, 0.6f, 0.75f);
            var source = new Source(4);
            var sprites = new Sprite[4];
            for (int i = 0; i < 4; i++)
            {
                sprites[i] = new Sprite();
                source.Fill(i, sprites[i], colors[i]);
            }
            var utilitySprite = new Sprite();
            source.FillUtility(utilitySprite, utilityColor);

            for (int s = 0; s < Styles.Length; s++)
            {
                HotbarContentStyle style = Styles[s];
                var vm = new HotbarViewModel<Sprite>();
                vm.Refresh(source, HotbarWriter.Frame, true, true, style, style, 1f);
                bool verbatim = ReferenceEquals(vm.Utility.Sprite, utilitySprite) && Same(vm.Utility.IconColor, utilityColor);
                for (int i = 0; i < 4; i++)
                {
                    HotbarSlotView<Sprite> slot = vm.GetSlot(i);
                    verbatim &= ReferenceEquals(slot.Sprite, sprites[i]) && Same(slot.IconColor, colors[i]);
                }
                assert(verbatim,
                    $"HB8: under content style {s} (upper {style.UpperCase}, opacity {style.Opacity}) every item icon must keep "
                    + $"the stock sprite and color (slot 0 color {Describe(vm.GetSlot(0).IconColor)}, utility "
                    + $"{Describe(vm.Utility.IconColor)}).");
            }
        }

        // #1523 (S3): the Hotbar prefab's counts. Deeper Pockets extends the frame array to every slot it
        // can unlock, so the frame array gives the physical count and Y4NGZUpgrades the unlocked one.
        private static void HotbarUnlockedSlotsComeFromUpgradesNotTheFrameArray(Action<bool, string> assert)
        {
            var source = new Source(8);
            var vm = new HotbarViewModel<Sprite>();
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1f);
            HotbarSlotCounts.Resolve(vm.SlotCount, 6, out int physical, out int unlocked);
            assert(physical == 8 && unlocked == 6,
                $"HB9: 8 live frames with Upgrades reporting 6 must give 8 physical / 6 unlocked (got {physical}/{unlocked}).");

            source.Resize(4);
            vm.Refresh(source, HotbarWriter.Frame, true, true, Plain, Plain, 1.1f);
            HotbarSlotCounts.Resolve(vm.SlotCount, null, out physical, out unlocked);
            assert(physical == 4 && unlocked == 4,
                $"HB9: vanilla's 4 frames with Upgrades absent must give 4 physical / 4 unlocked (got {physical}/{unlocked}).");

            HotbarSlotCounts.Resolve(4, 7, out physical, out unlocked);
            assert(physical == 4 && unlocked == 4,
                $"HB9: Upgrades reporting more than the physical slots must clamp to physical (got {physical}/{unlocked}).");

            HotbarSlotCounts.Resolve(8, -2, out physical, out unlocked);
            assert(physical == 8 && unlocked == 0,
                $"HB9: Upgrades reporting fewer than 0 slots must clamp to 0 (got {physical}/{unlocked}).");

            HotbarSlotCounts.Resolve(0, 4, out physical, out unlocked);
            assert(physical == 0 && unlocked == 0,
                $"HB9: a missing frame array must give no physical and no unlocked slot (got {physical}/{unlocked}).");
        }

        private static void RefreshFromGate(HotbarViewModel<Sprite> vm, Source source, float now)
        {
            HotbarContentStyle style = HotbarContentStyle.Verbatim;
            vm.Refresh(source, HotbarWriter.Frame, HotbarSurfaceGate.HotbarOwned, HotbarSurfaceGate.UtilitySlotOwned,
                style, style, now);
        }

        private static HudSurfaceMode ModeFor(HudSurfaceOwnerKind kind)
        {
            switch (kind)
            {
                case HudSurfaceOwnerKind.Stock:
                    return HudSurfaceMode.Off;
                case HudSurfaceOwnerKind.Y4ngzUi:
                    return HudSurfaceMode.On;
                default:
                    return HudSurfaceMode.Auto; // with a registered, loaded known owner
            }
        }

        private static bool NoneOccupiedFrom(HotbarViewModel<Sprite> vm, int first)
        {
            for (int i = first; i < first + 4; i++)
            {
                if (vm.GetSlot(i).Occupied)
                    return false;
            }
            return true;
        }

        private static string SelectedMask(HotbarViewModel<Sprite> vm)
        {
            var mask = new char[vm.SlotCount];
            for (int i = 0; i < mask.Length; i++)
                mask[i] = vm.GetSlot(i).Selected ? '1' : '0';
            return new string(mask);
        }

        private static float MaxSlotPulse(HotbarViewModel<Sprite> vm)
        {
            float max = 0f;
            for (int i = 0; i < vm.SlotCount; i++)
                max = Math.Max(max, vm.GetSlot(i).Pulse);
            return max;
        }

        private static float MaxPulse(HotbarViewModel<Sprite> vm)
        {
            return Math.Max(MaxSlotPulse(vm), vm.Utility.Pulse);
        }

        private static bool SameSet(object[] actual, List<StockObject> expected)
        {
            if (actual.Length != expected.Count)
                return false;
            foreach (StockObject o in expected)
            {
                if (Array.IndexOf(actual, o) < 0)
                    return false;
            }
            return true;
        }

        private static bool Same(Color a, Color b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        private static string Describe(Color c)
        {
            return $"({c.r:0.###}, {c.g:0.###}, {c.b:0.###}, {c.a:0.###})";
        }

        private static void Suppress(StockObject o) => o.Suppressed++;

        private static void Release(StockObject o) => o.Released++;

        private static void HandBackNow(object[] objects, Action restore) => restore();

        private static void Reset()
        {
            StockHudHandback.PresetTint = null;
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }

        /// <summary>A stock item sprite; identity is all the renderer may use.</summary>
        private sealed class Sprite { }

        /// <summary>One stock <c>Image</c> icon.</summary>
        private sealed class Icon
        {
            internal bool Enabled;
            internal Sprite Sprite;
            internal Color Color = Color.white;
        }

        /// <summary>The vanilla HUD fields the renderer reads; arrays are replaced, never resized in place.</summary>
        private sealed class Source : IHotbarSource<Sprite>
        {
            private object[] _frames;
            private Icon[] _icons;
            private readonly Icon _utility = new Icon();

            internal Source(int slots)
            {
                Resize(slots);
            }

            public int SlotCount => _frames == null ? 0 : _frames.Length;
            public int SelectedSlot { get; set; }
            public bool IsUtilityIconShown => _utility.Enabled && _utility.Sprite != null;
            public Sprite UtilitySprite => _utility.Sprite;
            public Color UtilityIconColor => _utility.Color;
            public string UtilityKeyText => "[Q]";
            public bool IsHandsFull { get; set; }
            public string HandsFullText { get; set; }
            public float InventoryAlpha => 1f;

            public bool IsSlotIconShown(int slot)
            {
                return slot >= 0 && slot < _icons.Length && _icons[slot] != null
                    && _icons[slot].Enabled && _icons[slot].Sprite != null;
            }

            public Sprite GetSlotSprite(int slot) => _icons[slot].Sprite;

            public Color GetSlotIconColor(int slot) => _icons[slot].Color;

            // New array instances every time, keeping the icons that still fit, as HotbarPlus does.
            internal void Resize(int slots)
            {
                var frames = new object[slots];
                var icons = new Icon[slots];
                for (int i = 0; i < slots; i++)
                {
                    frames[i] = new object();
                    icons[i] = _icons != null && i < _icons.Length ? _icons[i] : new Icon();
                }
                _frames = frames;
                _icons = icons;
            }

            internal void Fill(int slot, Sprite sprite) => Fill(slot, sprite, Color.white);

            internal void Fill(int slot, Sprite sprite, Color color)
            {
                _icons[slot].Enabled = true;
                _icons[slot].Sprite = sprite;
                _icons[slot].Color = color;
            }

            internal void Empty(int slot) => _icons[slot].Enabled = false;

            internal void FillUtility(Sprite sprite) => FillUtility(sprite, Color.white);

            internal void FillUtility(Sprite sprite, Color color)
            {
                _utility.Enabled = true;
                _utility.Sprite = sprite;
                _utility.Color = color;
            }

            internal void EmptyUtility() => _utility.Enabled = false;
        }

        /// <summary>One stock hotbar object our renderer suppresses, with its claim counts.</summary>
        private sealed class StockObject
        {
            internal int Suppressed;
            internal int Released;
        }

        /// <summary>The stock hotbar objects: frames + icons + holdingTwoHandedItem, and the utility trio.</summary>
        private sealed class Stock : IHotbarStockObjects<StockObject>
        {
            internal StockObject[] Frames;
            internal StockObject[] Icons;
            internal readonly StockObject HandsFull = new StockObject();
            internal readonly StockObject[] Utility = { new StockObject(), new StockObject(), new StockObject() };

            internal Stock(int slots)
            {
                Frames = New(slots);
                Icons = New(slots);
            }

            public int MainCount => Frames.Length + Icons.Length + 1;

            public StockObject GetMain(int index)
            {
                if (index < Frames.Length)
                    return Frames[index];
                index -= Frames.Length;
                return index < Icons.Length ? Icons[index] : HandsFull;
            }

            public int UtilityCount => Utility.Length;

            public StockObject GetUtility(int index) => Utility[index];

            internal IEnumerable<StockObject> MainObjects()
            {
                for (int i = 0; i < MainCount; i++)
                    yield return GetMain(i);
            }

            internal IEnumerable<StockObject> UtilityObjects() => Utility;

            internal IEnumerable<StockObject> Everything()
            {
                foreach (StockObject o in MainObjects())
                    yield return o;
                foreach (StockObject o in Utility)
                    yield return o;
            }

            internal bool AllMain(Predicate<StockObject> match) => new List<StockObject>(MainObjects()).TrueForAll(match);

            internal bool AllUtility(Predicate<StockObject> match) => Array.TrueForAll(Utility, match);

            // New, longer arrays keeping the existing objects; returns the added frames and icons.
            internal StockObject[] Grow(int extra)
            {
                StockObject[] frames = Extend(Frames, extra);
                StockObject[] icons = Extend(Icons, extra);
                var added = new StockObject[extra * 2];
                Array.Copy(frames, Frames.Length, added, 0, extra);
                Array.Copy(icons, Icons.Length, added, extra, extra);
                Frames = frames;
                Icons = icons;
                return added;
            }

            // A rebuilt icon array whose last entry is a new object.
            internal StockObject ReplaceLastIcon()
            {
                var icons = (StockObject[])Icons.Clone();
                icons[icons.Length - 1] = new StockObject();
                Icons = icons;
                return icons[icons.Length - 1];
            }

            private static StockObject[] Extend(StockObject[] current, int extra)
            {
                StockObject[] extended = New(current.Length + extra);
                Array.Copy(current, extended, current.Length);
                return extended;
            }

            private static StockObject[] New(int count)
            {
                var objects = new StockObject[count];
                for (int i = 0; i < count; i++)
                    objects[i] = new StockObject();
                return objects;
            }
        }
    }
}
