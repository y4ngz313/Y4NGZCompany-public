using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Store
{
    /// <summary>
    /// Reads the user-configurable category definitions.
    ///
    /// Format: each category is one config entry, value is a comma-separated list of item-name
    /// substrings. An item matches a category if its in-game name contains any of the listed
    /// substrings (case-insensitive).
    ///
    /// First-match-wins: an item is placed in the first category whose list it matches. So order
    /// the categories by specificity (most specific first) for deterministic placement.
    ///
    /// Items that don't match any category go into the "Other" bucket automatically.
    /// </summary>
    public class ShopConfig
    {
        public List<ShopCategory> Categories { get; }
        public ConfigEntry<string> CategoryOrder { get; }
        public ConfigEntry<bool> ShowOtherCategory { get; }
        public ConfigEntry<int> ItemsPerPage { get; }
        public ConfigEntry<string> MainTitle { get; }
        public ConfigEntry<bool> ShowYangzFlavorText { get; }

        public ShopConfig(ConfigFile config)
        {
            const string DisplaySection = "75 - Shop - Display";
            const string CategoriesSection = "76 - Shop - Categories";

            ItemsPerPage = config.Bind(
                DisplaySection, "ItemsPerPage", 10,
                "How many items to show per scroll page within a category. Default: 10.");

            MainTitle = config.Bind(
                DisplaySection, "MainTitle", "FORTUNE-93 // EMPLOYEE PROVISIONS",
                "Title shown at the top of the main category-picker screen.");

            ShowYangzFlavorText = config.Bind(
                DisplaySection, "ShowYangzFlavorText", true,
                "Show Y4NGZ flavor lines on the main screen and category descriptions.");

            ShowOtherCategory = config.Bind(
                CategoriesSection, "ShowOtherCategory", false,
                "Show an 'Other' category for items not matched by any defined category. " +
                "If false, unmatched items are silently hidden — only useful if you've defined " +
                "categories that cover everything.");
            if (ShowOtherCategory.Value)
                ShowOtherCategory.Value = false;

            CategoryOrder = config.Bind(
                CategoriesSection, "CategoryOrder",
                "Tools,Combat,Utility,Furniture,Cosmetic",
                "Comma-separated list of category names in display order. Each name listed here " +
                "must have a matching `[76 - Shop - Category <Name>]` section below. Names not listed here " +
                "won't appear in the shop.");

            Categories = new List<ShopCategory>();

            // Default categories. Users can edit these by name in the config file after first run.
            // Substrings are matched case-insensitively against item names from the vanilla terminal.

            DefineCategory(config, "Tools", subtitle: "STANDARD ISSUE",
                description: "Standard-issue gear. The Company expects these to be returned in working order.",
                items: "flashlight,pro-flashlight,walkie,walkie-talkie,shovel,extension ladder,boombox,radar-booster,radar booster");

            DefineCategory(config, "Combat", subtitle: "OFFENSIVE LOADOUT",
                description: "Offensive equipment. Use of lethal force on hostile fauna is encouraged.",
                items: "stun grenade,zap gun,shotgun,kitchen knife,knife,yield sign,stop sign,gun");

            DefineCategory(config, "Utility", subtitle: "AUXILIARY EQUIPMENT",
                description: "Mission-critical support gear. Item availability subject to clearance.",
                items: "jetpack,tzp-inhalant,tzp,inhalant,key,lockpicker,lockpick,spray paint,spraypaint,mapper");

            DefineCategory(config, "Furniture", subtitle: "SHIP FURNITURE",
                description: "Company-approved ship decor and furniture.",
                items: "bunk,table,television,tv,toilet,shower,romantic,record player,record,cozy,lights,light,poster,painting,plush,rug,decor,furniture");

            DefineCategory(config, "Cosmetic", subtitle: "EMPLOYEE EXPRESSION",
                description: "Approved morale items. Limited stock. No refunds.",
                items: "suit,hat,cosmetic,clothing");
        }

        private void DefineCategory(ConfigFile config, string name, string subtitle, string description, string items)
        {
            var section = $"76 - Shop - Category {name}";

            var enabled = config.Bind(
                section, "Enabled", true,
                $"Whether the {name} category should appear in the shop.");

            var displayName = config.Bind(
                section, "DisplayName", name.ToUpperInvariant(),
                "Text shown on the main category-picker screen.");

            var subtitleEntry = config.Bind(
                section, "Subtitle", subtitle,
                "Header text shown when this category is open.");

            var descriptionEntry = config.Bind(
                section, "Description", description,
                "Flavor text shown on the category page.");

            var itemMatches = config.Bind(
                section, "ItemNameMatches", items,
                "Comma-separated list of substrings to match against item names. " +
                "Case-insensitive. An item belongs to this category if its name contains any substring here. " +
                "First-match-wins across categories — list more-specific items first within a single category, " +
                "and order categories by specificity in CategoryOrder.");

            Categories.Add(new ShopCategory
            {
                Name = name,
                Enabled = enabled,
                DisplayName = displayName,
                Subtitle = subtitleEntry,
                Description = descriptionEntry,
                ItemNameMatches = itemMatches,
            });
        }

        /// <summary>
        /// Returns categories filtered to only those that are enabled, ordered by CategoryOrder.
        /// </summary>
        public List<ShopCategory> GetActiveCategories()
        {
            var orderList = CategoryOrder.Value
                .Split(',')
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();

            var byName = Categories
                .Where(c => c.Enabled.Value)
                .ToDictionary(c => c.Name, c => c);

            var result = new List<ShopCategory>();
            foreach (var name in orderList)
            {
                if (byName.TryGetValue(name, out var cat))
                    result.Add(cat);
            }
            return result;
        }
    }

    public class ShopCategory
    {
        public string Name;
        public ConfigEntry<bool> Enabled;
        public ConfigEntry<string> DisplayName;
        public ConfigEntry<string> Subtitle;
        public ConfigEntry<string> Description;
        public ConfigEntry<string> ItemNameMatches;

        public IEnumerable<string> GetMatchSubstrings()
        {
            return ItemNameMatches.Value
                .Split(',')
                .Select(s => s.Trim().ToLowerInvariant())
                .Where(s => !string.IsNullOrEmpty(s));
        }

        public bool Matches(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return false;
            var lower = itemName.ToLowerInvariant();
            foreach (var sub in GetMatchSubstrings())
            {
                if (lower.Contains(sub)) return true;
            }
            return false;
        }
    }
}
