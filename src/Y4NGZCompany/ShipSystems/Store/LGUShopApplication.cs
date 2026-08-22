using System.Collections.Generic;
using System.Linq;
using InteractiveTerminalAPI.UI;
using InteractiveTerminalAPI.UI.Application;
using InteractiveTerminalAPI.UI.Cursor;
using InteractiveTerminalAPI.UI.Page;
using InteractiveTerminalAPI.UI.Screen;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Store
{
    /// <summary>
    /// Top-level shop UI.
    ///
    /// Structure:
    ///   Main screen — vertical list of categories (Tools / Combat / Utility / Cosmetic / Other).
    ///   Player picks one → opens that category's page (paginated if many items).
    ///   Player picks an item → confirmation screen with buy / cancel.
    ///
    /// Categories are user-configurable via the [76 - Shop - Category <Name>] sections in the config file.
    /// Items are dynamically discovered from the live Terminal at app-open time, then bucketed
    /// into categories by substring match. Adding a modded item or weapon doesn't require
    /// rebuilding the DLL — just add a substring to the relevant category's ItemNameMatches.
    /// </summary>
    internal class LGUShopApplication : PageApplication<CursorElement>
    {
        private List<ShopItem> _allItems;
        private Terminal _terminal;
        private bool _onMainMenu;

        public override void Initialization()
        {
            _terminal = Object.FindObjectOfType<Terminal>();
            _allItems = ItemDiscovery.DiscoverItems(_terminal);

            BuildMainCategoryScreen();
        }

        protected override void ScreenExit()
        {
            if (!_onMainMenu)
                BuildMainCategoryScreen();
            else
                base.ScreenExit();
        }

        private void BuildMainCategoryScreen()
        {
            _onMainMenu = true;
            var activeCategories = StoreBootstrap.ShopCfg.GetActiveCategories();
            var elements = new List<CursorElement>();

            // Track which items we've placed so the "Other" bucket only gets unmatched items.
            var assigned = new HashSet<string>();

            // Build each category's page first so the cursor element can reference it.
            var categoryPages = new Dictionary<string, PageCursorElement<CursorElement>>();

            foreach (var cat in activeCategories)
            {
                var matched = _allItems
                    .Where(it => cat.Matches(it.Name))
                    .Where(it => !assigned.Contains(it.Name.ToLowerInvariant()))
                    .ToList();

                foreach (var it in matched)
                    assigned.Add(it.Name.ToLowerInvariant());

                if (matched.Count == 0) continue;

                var page = BuildCategoryPage(cat.DisplayName.Value, cat.Subtitle.Value, cat.Description.Value, matched);
                categoryPages[cat.Name] = page;

                int countInCategory = matched.Count;
                elements.Add(CursorElement.Create(
                    name: TerminalPalette.AccentText($"{cat.DisplayName.Value}  ({countInCategory})"),
                    description: TerminalPalette.DimText($"{cat.Description.Value}\n "),
                    action: () => OpenCategoryPage(page)));
            }

            // Build the "Other" bucket from anything not yet assigned.
            if (StoreBootstrap.ShopCfg.ShowOtherCategory.Value)
            {
                var others = _allItems
                    .Where(it => !assigned.Contains(it.Name.ToLowerInvariant()))
                    .ToList();

                if (others.Count > 0)
                {
                    var otherPage = BuildCategoryPage(
                        "OTHER",
                        "UNCATEGORIZED",
                        "Items not assigned to a defined category.",
                        others);
                    elements.Add(CursorElement.Create(
                        name: TerminalPalette.DimText($"OTHER  ({others.Count})"),
                        description: TerminalPalette.DimText("Uncategorized items.\n "),
                        action: () => OpenCategoryPage(otherPage)));
                }
            }

            // Always include an "Exit" option at the bottom.
            elements.Add(CursorElement.Create(
                name: TerminalPalette.AccentText("EXIT"),
                description: TerminalPalette.DimText("Close the shop."),
                action: () => Object.Destroy(InteractiveTerminalManager.Instance)));

            var cursorMenu = CursorMenu<CursorElement>.Create(
                startingCursorIndex: 0,
                elements: elements.ToArray());

            var headerLines = new List<ITextElement>
            {
                new TextElement { Text = " " },
                new TextElement { Text = TerminalPalette.DimText($"   Credits: ${(_terminal?.groupCredits ?? 0)}") },
                new TextElement { Text = " " },
            };

            if (StoreBootstrap.ShopCfg.ShowYangzFlavorText.Value)
            {
                headerLines.Add(new TextElement
                {
                    Text = TerminalPalette.DimText("   The Company appreciates your continued patronage.")
                });
                headerLines.Add(new TextElement { Text = " " });
            }

            headerLines.Add(cursorMenu);

            var screen = new BoxedScreen
            {
                Title = TerminalPalette.AccentText(StoreBootstrap.ShopCfg.MainTitle.Value),
                elements = headerLines.ToArray(),
            };

            // Wrap the main screen in a single-page PageCursorElement so currentPage is always set.
            // This is the pattern the LGU upgrade store uses for its top-level category picker.
            currentPage = PageCursorElement<CursorElement>.Create(
                startingPageIndex: 0,
                elements: new IScreen[] { screen },
                cursorMenus: new BaseCursorMenu<CursorElement>[] { cursorMenu });
            currentCursorMenu = cursorMenu;
            currentScreen = screen;
        }

        /// <summary>
        /// PageApplication requires this override. Items-per-page is configurable for category pages;
        /// the main category-picker screen has one page anyway so this only affects inner pages.
        /// </summary>
        protected override int GetEntriesPerPage<K>(K[] entries)
        {
            return Mathf.Max(1, StoreBootstrap.ShopCfg.ItemsPerPage.Value);
        }

        /// <summary>
        /// Switches into a category's first page. We can't call SwitchScreen with a
        /// PageCursorElement directly in this version of InteractiveTerminalAPI, so we set
        /// currentPage / currentScreen / currentCursorMenu and use the 3-arg SwitchScreen
        /// overload that does exist.
        /// </summary>
        private void OpenCategoryPage(PageCursorElement<CursorElement> page)
        {
            _onMainMenu = false;
            currentPage = page;
            var screen = page.GetCurrentScreen();
            var menu = page.GetCurrentCursorMenu();
            SwitchScreen(screen, menu, previous: false);
        }

        /// <summary>
        /// Builds a paginated category page. Each page shows up to ItemsPerPage items as cursor
        /// rows; selecting one opens a confirmation screen.
        /// </summary>
        private PageCursorElement<CursorElement> BuildCategoryPage(
            string title, string subtitle, string description, List<ShopItem> items)
        {
            int perPage = Mathf.Max(1, StoreBootstrap.ShopCfg.ItemsPerPage.Value);
            int pageCount = Mathf.Max(1, Mathf.CeilToInt((float)items.Count / perPage));

            var screens = new IScreen[pageCount];
            var cursorMenus = new BaseCursorMenu<CursorElement>[pageCount];

            for (int p = 0; p < pageCount; p++)
            {
                int start = p * perPage;
                int count = Mathf.Min(perPage, items.Count - start);
                var pageItems = items.Skip(start).Take(count).ToList();

                var rowElements = new CursorElement[pageItems.Count];
                for (int i = 0; i < pageItems.Count; i++)
                {
                    var captured = pageItems[i];
                    rowElements[i] = CursorElement.Create(
                        name: FormatItemRow(captured),
                        description: "",
                        action: () => OpenItemConfirmation(captured));
                }

                var menu = CursorMenu<CursorElement>.Create(
                    startingCursorIndex: 0,
                    elements: rowElements);
                cursorMenus[p] = menu;

                screens[p] = new BoxedScreen
                {
                    Title = TerminalPalette.AccentText($"{title} :: {subtitle}"),
                    elements = new ITextElement[]
                    {
                        new TextElement { Text = " " },
                        new TextElement { Text = TerminalPalette.DimText($"   {description}") },
                        new TextElement { Text = " " },
                        new TextElement { Text = TerminalPalette.DimText($"   Credits: ${(_terminal?.groupCredits ?? 0)}    Page {p + 1}/{pageCount}") },
                        new TextElement { Text = " " },
                        menu,
                    },
                };
            }

            return PageCursorElement<CursorElement>.Create(
                startingPageIndex: 0,
                elements: screens,
                cursorMenus: cursorMenus);
        }

        private static string FormatItemRow(ShopItem item)
        {
            // 30-char name + price. Pad-right so prices align in a column.
            string namePart = item.Name.Length > 28
                ? item.Name.Substring(0, 28)
                : item.Name.PadRight(28);
            return TerminalPalette.WhiteText($"  {namePart}  ") + TerminalPalette.DimText($"${item.Price}");
        }

        /// <summary>
        /// Opens the buy / cancel confirmation for a single item.
        /// </summary>
        private void OpenItemConfirmation(ShopItem item)
        {
            var elements = new[]
            {
                CursorElement.Create(
                    name: TerminalPalette.AccentText($"  Purchase  -  ${item.Price}"),
                    description: "",
                    action: () => DoPurchase(item, quantity: 1)),
                CursorElement.Create(
                    name: TerminalPalette.DimText("  Cancel"),
                    description: "",
                    action: () => BuildMainCategoryScreen()),
            };

            var menu = CursorMenu<CursorElement>.Create(
                startingCursorIndex: 0,
                elements: elements);

            var screen = new BoxedScreen
            {
                Title = TerminalPalette.AccentText(item.Name.ToUpperInvariant()),
                elements = new ITextElement[]
                {
                    new TextElement { Text = " " },
                    new TextElement { Text = TerminalPalette.WhiteText($"   Item: {item.Name}") },
                    new TextElement { Text = TerminalPalette.DimText($"   Price: ${item.Price}") },
                    new TextElement { Text = TerminalPalette.DimText($"   Available credits: ${(_terminal?.groupCredits ?? 0)}") },
                    new TextElement { Text = " " },
                    menu,
                },
            };

            SwitchScreen(screen, menu, previous: false);
        }

        private void DoPurchase(ShopItem item, int quantity)
        {
            var result = PurchaseFlow.AttemptBuy(
                _terminal,
                item,
                quantity,
                resolved => OnPurchaseResolved(item, quantity, resolved));
            ShowPurchaseResult(item, quantity, result);
        }

        /// <summary>
        /// A client's order is settled by the host, so the verdict lands a round trip after the
        /// "awaiting confirmation" screen was drawn (#420). Redraw it with the real outcome, but
        /// only while this application is still the one on screen.
        /// </summary>
        private void OnPurchaseResolved(ShopItem item, int quantity, PurchaseFlow.PurchaseResult result)
        {
            if (InteractiveTerminalManager.Instance == null)
                return;

            try
            {
                ShowPurchaseResult(item, quantity, result);
            }
            catch (System.Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"Shop result refresh failed: {ex.Message}");
            }
        }

        private void ShowPurchaseResult(ShopItem item, int quantity, PurchaseFlow.PurchaseResult result)
        {
            string text = PurchaseFlow.ResultToText(result, item, quantity);

            // Show a result screen, then back to the main category list.
            var menu = CursorMenu<CursorElement>.Create(
                startingCursorIndex: 0,
                elements: new[]
                {
                    CursorElement.Create(
                        name: TerminalPalette.AccentText("  Continue Shopping"),
                        description: "",
                        action: () => BuildMainCategoryScreen()),
                    CursorElement.Create(
                        name: TerminalPalette.DimText("  Exit"),
                        description: "",
                        action: () => Object.Destroy(InteractiveTerminalManager.Instance)),
                });

            var screen = new BoxedScreen
            {
                Title = result == PurchaseFlow.PurchaseResult.Success
                    ? TerminalPalette.AccentText("TRANSACTION COMPLETE")
                    : result == PurchaseFlow.PurchaseResult.Pending
                        ? TerminalPalette.AccentText("TRANSACTION PENDING")
                        : TerminalPalette.DimText("TRANSACTION FAILED"),
                elements = new ITextElement[]
                {
                    new TextElement { Text = " " },
                    new TextElement { Text = TerminalPalette.WhiteText($"   {text}") },
                    new TextElement { Text = " " },
                    new TextElement { Text = TerminalPalette.DimText($"   Remaining credits: ${(_terminal?.groupCredits ?? 0)}") },
                    new TextElement { Text = " " },
                    menu,
                },
            };

            SwitchScreen(screen, menu, previous: false);
        }
    }
}
