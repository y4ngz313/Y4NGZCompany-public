using System;
using System.Collections.Generic;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive player menu's engine-free model: the width, the place rule and its ledger-routed placement with the width write
    /// (<see cref="VisorPlayerMenuWidth"/>, <see cref="VisorPlayerMenuPlace"/>, <see cref="VisorPlayerMenuPlacement"/>), the look by
    /// role and state (<see cref="VisorPlayerMenuLook"/>), every bind point of the live menu decided or left stock on purpose, and the
    /// clearances the flat build depends on.
    /// </summary>
    internal static partial class ImmersivePlayerMenuRows
    {
        private const float PlaceTolerance = 0.05f;
        private const float WidePinned = 1684f; // the width rule's width on the authored frame
        private const int StateCount = 1 << 10;

        internal static void Run(Action<bool, string> assert)
        {
            Style(assert);
            EveryPartAndTextHasADecision(assert);
            AccentIsForHeadersValuesAndBlueSelect(assert);
            PerkNodesAreBlueOnlyOnHoverOrFocus(assert);
            WarningIsForWhatTheWalletCannotPay(assert);
            Place2560(assert);
            PlaceOtherScreens(assert);
            MenuScaleScalesThePanel(assert);
            FitSettles(assert);
            BadInputKeepsThePlace(assert);
            ScaleIsUniformWhateverTheWidth(assert);
            LiveWidthHolds(assert);
            UnchangedPlaceWritesNothing(assert);
            PlacementRestoresStock(assert);
            ThrowingWriteRestoresTheRest(assert);
            WidthNeedsTheMarker(assert);
            WidthContractWithUpgrades(assert);
            WidthRestoresTheFirstStock(assert);
            FirstPlaceWritesTheWidth(assert);
            CloneOfStyledTemplateRestoresTemplateStock(assert);
            RecordRowPicturesTakeFrameInk(assert);
            UnknownNamesStayStock(assert);
            FlatPanelClearances(assert);
            EveryBindPointIsDecidedOrStockOnPurpose(assert);
            RunBendState(assert);
            RunBend(assert);
            RunBendSettle(assert);
        }

        // ---------------------------------------------------------------------------------------------- state sweep

        private static VisorMenuState StateOf(int mask) => new VisorMenuState
        {
            Selected = (mask & 1) != 0,
            Hovered = (mask & 2) != 0,
            Focused = (mask & 4) != 0,
            Complete = (mask & 8) != 0,
            Locked = (mask & 16) != 0,
            CannotAfford = (mask & 32) != 0,
            Disabled = (mask & 64) != 0,
            Danger = (mask & 128) != 0,
            Dim = (mask & 256) != 0,
            PerkNode = (mask & 512) != 0,
        };

        private static bool HasKind(in VisorMenuPartLook look, VisorMenuInkKind kind) =>
            look.Image.Kind == kind || look.Outline.Kind == kind || look.Rule.Kind == kind || look.Bracket.Kind == kind || look.Bar.Kind == kind;

        // ------------------------------------------------------------------------------------------------------ IPM-H1

        private static void Style(Action<bool, string> assert)
        {
            assert(ImmersiveStyle.Accent.r == 0x82 && ImmersiveStyle.Accent.g == 0xC6 && ImmersiveStyle.Accent.b == 0xFF && ImmersiveStyle.Accent.a == 255,
                "IPM-H1: Accent must be #82C6FF.");
            assert(ImmersiveStyle.Plate.r == 0x06 && ImmersiveStyle.Plate.g == 0x11 && ImmersiveStyle.Plate.b == 0x19 && ImmersiveStyle.Plate.a == 255,
                "IPM-H1: Plate must be #061119.");
        }

        // ------------------------------------------------------------------------------------------------------ IPM-C1

        private static void EveryPartAndTextHasADecision(Action<bool, string> assert)
        {
            var failures = new List<string>();
            foreach (PlayerMenuPart part in Enum.GetValues(typeof(PlayerMenuPart)))
            {
                try
                {
                    for (int mask = 0; mask < StateCount; mask++)
                    {
                        VisorMenuPartLook look = VisorPlayerMenuLook.Part(part, "Sample", "SampleParent", StateOf(mask));
                        bool none = look.Image.Kind == VisorMenuInkKind.None;
                        if (none != (part == PlayerMenuPart.Skip))
                        {
                            failures.Add($"{part} (state {mask}) image is {look.Image}: only Skip draws nothing");
                            break;
                        }
                    }
                }
                catch (Exception e)
                {
                    failures.Add($"{part}: {e.GetType().Name}: {e.Message}");
                }
            }

            foreach (PlayerMenuText role in Enum.GetValues(typeof(PlayerMenuText)))
            {
                try
                {
                    for (int mask = 0; mask < StateCount; mask++)
                    {
                        VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, "Sample", "SampleParent", StateOf(mask));
                        if (look.Ink.Kind == VisorMenuInkKind.None || look.FitFloor < VisorPlayerMenuLook.NodeNameFitFloorSize)
                        {
                            failures.Add($"{role} (state {mask}) ink {look.Ink}, floor {look.FitFloor}");
                            break;
                        }
                    }
                }
                catch (Exception e)
                {
                    failures.Add($"{role}: {e.GetType().Name}: {e.Message}");
                }
            }

            // The default arm is the guard that makes a new enum member fail: an undefined member must throw, not fall through.
            bool partThrows = Throws(() => VisorPlayerMenuLook.Part((PlayerMenuPart)999, "Sample", "SampleParent", default));
            bool textThrows = Throws(() => VisorPlayerMenuLook.Text((PlayerMenuText)999, "Sample", "SampleParent", default));
            assert(failures.Count == 0 && partThrows && textThrows,
                "IPM-C1: every part and text role needs an Immersive decision, and an undefined one must throw (part throws=" + partThrows
                + ", text throws=" + textThrows + "): " + string.Join("; ", failures));
        }

        private static bool Throws(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        }

        // ------------------------------------------------------------------------------------------------------ IPM-B1

        private enum TextClass
        {
            Header,
            Value,
            Plain,
        }

        // name, parent, class: the runtime names of the export's menu (Gui/PlayerMenuPaths.cs and the round 1 part-name map).
        private static readonly (string Name, string Parent, TextClass Class)[] TextFixtures =
        {
            ("FileTitle", "EmployeeFileCell", TextClass.Header),
            ("PerformanceTitle", "PerformanceHeader", TextClass.Header),
            ("CollectionTitle", "CollectionHeader", TextClass.Header),
            ("AmmunitionTitle", "AmmunitionHeader", TextClass.Header),
            ("Name", "NameHdr", TextClass.Header),
            ("Title", "Card", TextClass.Header),
            ("Currency", "BankCell", TextClass.Value),
            ("RankXp", "RankCell", TextClass.Value),
            ("Price", "Open", TextClass.Value),
            ("Chip", "TreeNode_pallbearer", TextClass.Value),
            ("BadgePrice", "Badge", TextClass.Value),
            ("LevelCost", "LevelRow_1", TextClass.Value),
            ("Value", "PerformanceRow_kills", TextClass.Value),
            ("PerformanceRoundSummary", "PerformanceHeader", TextClass.Value),
            ("Count", "CollectionRow_suits", TextClass.Value),
            ("CollectionTotal", "CollectionHead", TextClass.Value),
            ("Amount", "AmmoSummaryRow_shells", TextClass.Value),
            ("Status", "CosCard_hat", TextClass.Value),
            ("Right", "Suit_green", TextClass.Value),
            ("NodeCaption", "TreeNode_pallbearer", TextClass.Value),
            ("Label", "ModeContent", TextClass.Plain),
            ("Label", "PurchaseBtn", TextClass.Plain),
            ("Label", "CloseBtn", TextClass.Plain),
            ("Hint", "FooterBand", TextClass.Plain),
            ("Desc", "DetailView", TextClass.Plain),
            ("Lore", "DetailView", TextClass.Plain),
            ("MetricPair", "Metric_TIER", TextClass.Plain),
            ("PlayerName", "BankCell", TextClass.Plain),
            ("RankName", "RankCell", TextClass.Plain),
            ("SummaryHeader", "DescScroll", TextClass.Plain),
            ("LevelsHeader", "DescScroll", TextClass.Plain),
            ("RankStatus", "RankCell", TextClass.Plain),
            ("NameLine1", "TreeNode_pallbearer", TextClass.Plain),
            ("NameLine2", "TreeNode_pallbearer", TextClass.Plain),
            ("Label", "CosmeticFilter_ALL", TextClass.Plain),
            ("Label", "TreeTab_enforcer", TextClass.Plain),
            ("PurchaseNotice", "DetailView", TextClass.Plain),
        };

        private static readonly (string Name, string Parent)[] PartFixtures =
        {
            ("Panel", "Canvas"), ("Header", "Panel"), ("Footer", "Panel"), ("ModeRail", "Panel"), ("DetailView", "Panel"),
            ("TreeNode_pallbearer", "Tree"), ("SkillNode_armor", "Tree"), ("CosCard_hat", "Grid"), ("Icon", "TreeNode_pallbearer"),
            ("ModeIcon", "Mode_Upgrades"), ("Underline", "TreeTab_enforcer"), ("TreeTab_enforcer", "Tabs"), ("CosmeticFilter_ALL", "Filters"),
            ("EmployeeFileCell", "Header"), ("PurchaseBtn", "DetailView"), ("KeyboardFocusRing", "PurchaseBtn"), ("PlayerPreviewTexture", "Preview"),
            ("Unknown", "Nowhere"),
        };

        private static void AccentIsForHeadersValuesAndBlueSelect(Action<bool, string> assert)
        {
            var failures = new List<string>();
            foreach (PlayerMenuPart part in Enum.GetValues(typeof(PlayerMenuPart)))
            {
                for (int mask = 0; mask < StateCount; mask++)
                {
                    VisorMenuState s = StateOf(mask);
                    VisorMenuPartLook look = VisorPlayerMenuLook.Part(part, "Sample", "SampleParent", s);
                    if (HasKind(look, VisorMenuInkKind.Accent) && part != PlayerMenuPart.Underline && !VisorPlayerMenuLook.BlueSelect(s))
                        failures.Add($"part {part} state {mask} takes Accent without blue select");
                }
            }

            foreach ((string name, string parent) in PartFixtures)
            {
                for (int mask = 0; mask < StateCount; mask++)
                {
                    VisorMenuState s = StateOf(mask);
                    PlayerMenuPart part = VisorPlayerMenuLook.Classify(name, parent);
                    VisorMenuPartLook look = VisorPlayerMenuLook.Part(part, name, parent, s);
                    if (HasKind(look, VisorMenuInkKind.Accent) && part != PlayerMenuPart.Underline && !VisorPlayerMenuLook.BlueSelect(s))
                        failures.Add($"'{parent}/{name}' ({part}) state {mask} takes Accent without blue select");
                }
            }

            foreach (PlayerMenuText role in Enum.GetValues(typeof(PlayerMenuText)))
            {
                foreach ((string name, string parent, TextClass kind) in TextFixtures)
                {
                    for (int mask = 0; mask < StateCount; mask++)
                    {
                        VisorMenuState s = StateOf(mask);
                        VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, name, parent, s);
                        bool accent = look.Ink.Kind == VisorMenuInkKind.Accent || look.MarkedInk.Kind == VisorMenuInkKind.Accent;
                        bool wallet = name == "Currency" || name == "RankXp";
                        bool allowed = kind == TextClass.Header
                            || (kind == TextClass.Value && (s.Complete || s.Locked || (!wallet && (s.Danger || s.CannotAfford)) ? !accent : true))
                            || (kind == TextClass.Plain && VisorPlayerMenuLook.BlueSelect(s) && (role == PlayerMenuText.Label || role == PlayerMenuText.Tab));
                        // A value or header is Accent by its name; a plain text is Accent only as a blue-select label or tab.
                        bool must = kind == TextClass.Header
                            || (kind == TextClass.Value && !s.Complete && !s.Locked && (wallet || !(s.Danger || s.CannotAfford)));
                        if ((accent && !allowed) || (kind != TextClass.Plain && must && !accent))
                            failures.Add($"text {role} '{parent}/{name}' state {mask}: ink {look.Ink}, marked {look.MarkedInk} (accent={accent}, allowed={allowed})");
                    }
                }
            }

            // Blue select takes Accent: a selected rail item or tab card, in outline, wash and text.
            var selected = new VisorMenuState { Selected = true };
            VisorMenuPartLook card = VisorPlayerMenuLook.Of("CosCard_hat", "Grid", selected);
            if (card.Outline.Kind != VisorMenuInkKind.Accent || card.Image.Kind != VisorMenuInkKind.Accent)
                failures.Add($"a selected card must draw an Accent outline and wash (outline {card.Outline}, image {card.Image})");
            if (VisorPlayerMenuLook.Text(PlayerMenuText.Tab, "Label", "ModeContent", selected).Ink.Kind != VisorMenuInkKind.Accent)
                failures.Add("a selected tab's label must be Accent");
            if (VisorPlayerMenuLook.Part(PlayerMenuPart.Underline, "Underline", "TreeTab_enforcer", default).Image.Kind != VisorMenuInkKind.Accent)
                failures.Add("the active segment's underline must be Accent");

            assert(failures.Count == 0, "IPM-B1: Accent only for headers, values, the underline and blue select (" + failures.Count + " differ): "
                + string.Join("; ", failures.GetRange(0, Math.Min(6, failures.Count))));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-B2

        private static void PerkNodesAreBlueOnlyOnHoverOrFocus(Action<bool, string> assert)
        {
            const string node = "TreeNode_pallbearer";
            var failures = new List<string>();

            void Check(string what, VisorMenuState s, bool blue, float outline, float icon)
            {
                VisorMenuPartLook card = VisorPlayerMenuLook.Of(node, "Tree", s);
                VisorMenuPartLook iconLook = VisorPlayerMenuLook.Of("Icon", node, s);
                VisorMenuTextLook name = VisorPlayerMenuLook.Text(PlayerMenuText.Label, "NameLine1", node, s);
                // The wash is the backing's (the plate under the accent wash); the node's own graphic carries none.
                bool cardAccent = card.Outline.Kind == VisorMenuInkKind.Accent
                    && VisorPlayerMenuLook.Of("Plate", node, s).Image.Kind == VisorMenuInkKind.PlateWash
                    && card.Image.Kind == VisorMenuInkKind.Hidden;
                bool iconAccent = iconLook.Image.Kind == VisorMenuInkKind.Accent;
                bool nameAccent = name.Ink.Kind == VisorMenuInkKind.Accent;
                if (cardAccent != blue || iconAccent != blue || nameAccent != blue)
                    failures.Add($"{what}: accent card={cardAccent} icon={iconAccent} name={nameAccent}, expected {blue}");
                if (outline > 0f && !(card.Outline.Kind == VisorMenuInkKind.Frame && card.Outline.Level == outline))
                    failures.Add($"{what}: outline {card.Outline}, expected Frame@{outline}");
                if (icon > 0f && !(iconLook.Image.Kind == VisorMenuInkKind.Frame && iconLook.Image.Level == icon))
                    failures.Add($"{what}: icon {iconLook.Image}, expected Frame@{icon}");
            }

            Check("selected alone", new VisorMenuState { PerkNode = true, Selected = true }, false, VisorPlayerMenuLook.TileNormal, VisorPlayerMenuLook.LabelNormal);
            Check("hovered", new VisorMenuState { PerkNode = true, Hovered = true }, true, 0f, 0f);
            Check("focused", new VisorMenuState { PerkNode = true, Focused = true }, true, 0f, 0f);
            Check("selected and hovered", new VisorMenuState { PerkNode = true, Selected = true, Hovered = true }, true, 0f, 0f);
            Check("locked", new VisorMenuState { PerkNode = true, Locked = true }, false, 0.2f, 0.3f);
            Check("owned", new VisorMenuState { PerkNode = true, Complete = true }, false, 0.5f, 0.75f);

            // Anything that is not a perk node reads selected alone as blue select.
            VisorMenuPartLook tab = VisorPlayerMenuLook.Of("TreeTab_enforcer", "Tabs", new VisorMenuState { Selected = true });
            VisorMenuPartLook rail = VisorPlayerMenuLook.Of("ModeIcon", "Mode_Upgrades", new VisorMenuState { Selected = true });
            if (tab.Outline.Kind != VisorMenuInkKind.Accent || rail.Image.Kind != VisorMenuInkKind.Accent)
                failures.Add($"a selected tab or rail item must be Accent (tab outline {tab.Outline}, rail icon {rail.Image})");

            assert(failures.Count == 0, "IPM-B2: a perk-tree node is blue only while hovered or focused: " + string.Join("; ", failures));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-B3

        private static void WarningIsForWhatTheWalletCannotPay(Action<bool, string> assert)
        {
            var failures = new List<string>();
            var broke = new VisorMenuState { CannotAfford = true };
            var danger = new VisorMenuState { Danger = true };

            void Text(string what, PlayerMenuText role, string name, string parent, VisorMenuState s, VisorMenuInkKind expected)
            {
                VisorMenuInkKind actual = VisorPlayerMenuLook.Text(role, name, parent, s).Ink.Kind;
                if (actual != expected)
                    failures.Add($"{what}: {actual}, expected {expected}");
            }

            Text("open row price, unaffordable", PlayerMenuText.Label, "Price", "Open", broke, VisorMenuInkKind.Warning);
            Text("open row price, affordable", PlayerMenuText.Label, "Price", "Open", default, VisorMenuInkKind.Accent);
            Text("node chip, unaffordable", PlayerMenuText.Label, "Chip", "TreeNode_pallbearer", broke, VisorMenuInkKind.Warning);
            Text("badge price in the Danger tone", PlayerMenuText.Label, "BadgePrice", "Badge", danger, VisorMenuInkKind.Warning);
            Text("suit list price, unaffordable", PlayerMenuText.Label, "Right", "Suit_green", broke, VisorMenuInkKind.Warning);
            Text("suit list price, affordable", PlayerMenuText.Label, "Right", "Suit_green", default, VisorMenuInkKind.Accent);
            Text("suit purchase label, unaffordable", PlayerMenuText.Action, "Label", "PurchaseBtn", broke, VisorMenuInkKind.Warning);
            Text("purchase label, affordable", PlayerMenuText.Action, "Label", "PurchaseBtn", default, VisorMenuInkKind.Frame);
            Text("purchase notice, Danger tone", PlayerMenuText.Label, "PurchaseNotice", "DetailView", danger, VisorMenuInkKind.Warning);
            Text("wallet keeps its ink through a refusal", PlayerMenuText.Label, "Currency", "BankCell", danger, VisorMenuInkKind.Accent);
            Text("next rank xp keeps its ink through a refusal", PlayerMenuText.Label, "RankXp", "RankCell", broke, VisorMenuInkKind.Accent);

            if (VisorPlayerMenuLook.MetricValueInk("COST", broke).Kind != VisorMenuInkKind.Warning)
                failures.Add("a suit status band's cost the wallet cannot pay must be Warning");
            if (VisorPlayerMenuLook.MetricValueInk("COST", default).Kind != VisorMenuInkKind.Accent)
                failures.Add("a cost the wallet can pay must be Accent");
            if (VisorPlayerMenuLook.MetricValueInk("TIER", default).Kind != VisorMenuInkKind.Frame)
                failures.Add("a metric value other than a cost must be frame ink");

            VisorMenuPartLook action = VisorPlayerMenuLook.Part(PlayerMenuPart.Action, "PurchaseBtn", "DetailView", broke);
            if (action.Outline.Kind != VisorMenuInkKind.Frame || action.Outline.Level != VisorPlayerMenuLook.ActionCannotAfford)
                failures.Add($"an unaffordable action's outline must be Frame@0.3 (got {action.Outline})");
            VisorMenuPartLook border = VisorPlayerMenuLook.Part(PlayerMenuPart.MarkerOutline, "RefusalBorder", "Card", danger);
            VisorMenuPartLook bar = VisorPlayerMenuLook.Part(PlayerMenuPart.Glyph, "RefusalBar", "Card", danger);
            if (border.Image.Kind != VisorMenuInkKind.Warning || bar.Image.Kind != VisorMenuInkKind.Warning)
                failures.Add($"a Danger border and accent bar must be Warning (border {border.Image}, bar {bar.Image})");

            // Warning only where the wallet cannot pay or the tone is Danger.
            foreach (PlayerMenuPart part in Enum.GetValues(typeof(PlayerMenuPart)))
            {
                for (int mask = 0; mask < StateCount; mask++)
                {
                    VisorMenuState s = StateOf(mask);
                    if (!s.Danger && !s.CannotAfford && HasKind(VisorPlayerMenuLook.Part(part, "Sample", "SampleParent", s), VisorMenuInkKind.Warning))
                        failures.Add($"part {part} state {mask} is Warning without Danger or CannotAfford");
                }
            }

            foreach (PlayerMenuText role in Enum.GetValues(typeof(PlayerMenuText)))
            {
                foreach ((string name, string parent, TextClass _) in TextFixtures)
                {
                    for (int mask = 0; mask < StateCount; mask++)
                    {
                        VisorMenuState s = StateOf(mask);
                        VisorMenuTextLook look = VisorPlayerMenuLook.Text(role, name, parent, s);
                        if (!s.Danger && !s.CannotAfford && (look.Ink.Kind == VisorMenuInkKind.Warning || look.MarkedInk.Kind == VisorMenuInkKind.Warning))
                            failures.Add($"text {role} '{parent}/{name}' state {mask} is Warning without Danger or CannotAfford");
                    }
                }
            }

            assert(failures.Count == 0, "IPM-B3: Warning for a price the wallet cannot pay and the Danger tone only (" + failures.Count + " differ): "
                + string.Join("; ", failures.GetRange(0, Math.Min(6, failures.Count))));
        }

        // ------------------------------------------------------------------------------------------- places (P1 to P5)

        private struct Screen
        {
            internal float Width, Height, MapX, MapY, Gain;
        }

        // The frame at the screen's size: frame point (1280, 648) at map (MapX, MapY) (screen px, y up), Gain screen px per frame px.
        private static Screen Frame(float width, float height, float gain, float offsetX = 0f) => new Screen
        {
            Width = width,
            Height = height,
            Gain = gain,
            MapX = offsetX + VisorPlayerMenuPlace.CentreX * gain,
            MapY = height - VisorPlayerMenuPlace.CentreY * gain,
        };

        // The width rule's width on the authored frame (gains 1, no pull), the panel's width in the place rows: uniform gains give the
        // same width at any size.
        internal static readonly float Wide = VisorPlayerMenuWidth.Target(1f, 1f, new float[VisorFrameFit.Groups], out _);

        private static bool Update(VisorPlayerMenuPlace place, in Screen s, float panelScale) =>
            place.Update(s.MapX, s.MapY, s.Gain, s.Gain, Wide, s.Width, s.Height, panelScale);

        // The drawn panel in screen px, y down, from the place's output, the panel's width and its scale: left, top, right, bottom, and
        // px per unit.
        private static float[] Drawn(VisorPlayerMenuPlace place, in Screen s, float panelScale, float panelWidth)
        {
            float perUnit = place.ScaleFactor * panelScale;
            float centreX = s.Width / 2f + place.PositionX * place.ScaleFactor;
            float centreYDown = s.Height / 2f - place.PositionY * place.ScaleFactor;
            float halfW = panelWidth / 2f * perUnit;
            float halfH = VisorPlayerMenuPlace.PanelHeight / 2f * perUnit;
            return new[] { centreX - halfW, centreYDown - halfH, centreX + halfW, centreYDown + halfH, perUnit };
        }

        private static float[] Drawn(VisorPlayerMenuPlace place, in Screen s, float panelScale) => Drawn(place, s, panelScale, Wide);

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

        private static string Numbers(float[] drawn) =>
            $"x {drawn[0]:0.###} to {drawn[2]:0.###}, y {drawn[1]:0.###} to {drawn[3]:0.###}, {drawn[4]:0.####} px per unit";

        // Where the glass draws the drawn panel `d`'s top and bottom edges (Drawn's output, px, y down) on screen `s`: the highest top
        // and the lowest bottom across the panel's width. The map is the product's (VisorMenuBendMap) from the screen's probes; the rule
        // bends only y, linearly between its rim columns, so the extremes stand at the panel's ends and the columns between them.
        private static void BentExtents(in Screen s, float[] d, out float top, out float bottom)
        {
            if (VisorMenuBendMap.Classify(true, s.MapX, s.MapY, s.Gain, s.Gain, out VisorMenuBendMap map) != VisorMenuBendMapKind.Good)
                throw new InvalidOperationException("no good map for the screen");

            float height = s.Height, flatTop = height - d[1], flatBottom = height - d[3]; // canvas px, y up
            float highest = float.MaxValue, lowest = float.MinValue;

            void At(float x)
            {
                highest = Math.Min(highest, height - map.BendY(x, flatTop));
                lowest = Math.Max(lowest, height - map.BendY(x, flatBottom));
            }

            At(d[0]);
            At(d[2]);
            map.Columns(d[0], d[2], out int first, out int last);
            for (int i = first; i <= last; i++)
                At(map.ColumnX(i));

            top = highest;
            bottom = lowest;
        }

        // How far the bent panel leaves screen `s` at the top and at the bottom, px; 0 inside.
        private static void BentOff(in Screen s, float[] d, out float top, out float bottom)
        {
            BentExtents(s, d, out float bentTop, out float bentBottom);
            top = Math.Max(0f, -bentTop);
            bottom = Math.Max(0f, bentBottom - s.Height);
        }

        // The panel's anchored y at 2560x1440 (gains 1, L 1): (720 - CentreY) / PxPerUnit.
        private const float Position2560Y = 33.2564f;

        private static void Place2560(Action<bool, string> assert)
        {
            Screen s = Frame(2560f, 1440f, 1f);
            var place = new VisorPlayerMenuPlace();
            bool changed = Update(place, s, 1f);
            float[] d = Drawn(place, s, 1f);
            assert(changed && place.HasPlace && Near(place.ScaleFactor, 0.9532f, 1e-5f) && Near(place.PositionX, 0f, 1e-3f)
                && Near(place.PositionY, Position2560Y, 0.005f),
                $"IPM-P1: 2560x1440, gains 1, L 1 must give factor 0.9532 and position (0, {Position2560Y}) (got {place.ScaleFactor}, ({place.PositionX}, {place.PositionY})).");

            // The rule's own rect: Wide x 900 units at 0.9532 centred on frame point (1280, 688.3).
            assert(Wide == WidePinned && Near(d[0], 477.41f, PlaceTolerance) && Near(d[2], 2082.59f, PlaceTolerance) && Near(d[1], 259.36f, PlaceTolerance)
                && Near(d[3], 1117.24f, PlaceTolerance),
                $"IPM-P1: at the width rule's {Wide} units (pinned {WidePinned}) the drawn panel must be x 477.41 to 2082.59, y 259.36 to 1117.24: " + Numbers(d));
            assert(Near(d[0], VisorPlayerMenuPlace.FlatLeft(Wide), PlaceTolerance) && Near(d[2], VisorPlayerMenuPlace.FlatRight(Wide), PlaceTolerance)
                && Near(d[1], VisorPlayerMenuPlace.FlatTop, PlaceTolerance) && Near(d[3], VisorPlayerMenuPlace.FlatBottom, PlaceTolerance),
                "IPM-P1: the drawn panel must match the flat rect the clearances are pinned to: " + Numbers(d));

            // The glass bends the flat panel's top edge up and its bottom edge down (VisorMenuBendMap): the drawn extents are pinned.
            BentExtents(s, d, out float bentTop, out float bentBottom);
            assert(bentTop < d[1] && bentBottom > d[3] && Near(bentTop, 200.73f, PlaceTolerance) && Near(bentBottom, 1196.63f, PlaceTolerance),
                $"IPM-P1: 2560x1440 bent: the panel's top edge must be drawn up to y 200.73 and its bottom edge down to y 1196.63 (flat {d[1]:0.###} and {d[3]:0.###}; got {bentTop:0.###} and {bentBottom:0.###}).");
        }

        private static void PlaceOtherScreens(Action<bool, string> assert)
        {
            Screen hd = Frame(1920f, 1080f, 0.75f);
            var place = new VisorPlayerMenuPlace();
            Update(place, hd, 1f);
            float[] d = Drawn(place, hd, 1f);
            assert(Near(d[4], 0.7149f, 1e-4f) && Near(d[0], 358.05f, PlaceTolerance) && Near(d[2], 1561.95f, PlaceTolerance)
                && Near(d[1], 194.52f, PlaceTolerance) && Near(d[3], 837.93f, PlaceTolerance),
                "IPM-P2: 1920x1080 must draw x 358.05 to 1561.95, y 194.52 to 837.93 at 0.7149 px per unit: " + Numbers(d));
            assert(Near(d[0], VisorPlayerMenuPlace.FlatLeft(Wide) * 0.75f, PlaceTolerance) && Near(d[2], VisorPlayerMenuPlace.FlatRight(Wide) * 0.75f, PlaceTolerance)
                && Near(d[1], VisorPlayerMenuPlace.FlatTop * 0.75f, PlaceTolerance) && Near(d[3], VisorPlayerMenuPlace.FlatBottom * 0.75f, PlaceTolerance),
                "IPM-P2: 1920x1080 must match the flat rect scaled by 0.75: " + Numbers(d));
            BentExtents(hd, d, out float hdTop, out float hdBottom);
            assert(hdTop < d[1] && hdBottom > d[3] && Near(hdTop, 150.55f, PlaceTolerance) && Near(hdBottom, 897.48f, PlaceTolerance),
                $"IPM-P2: 1920x1080 bent: the top edge must be drawn up to y 150.55 and the bottom edge down to y 897.48 (flat {d[1]:0.###} and {d[3]:0.###}; got {hdTop:0.###} and {hdBottom:0.###}).");

            Screen wide = Frame(3440f, 1440f, 1f, 440f);
            place = new VisorPlayerMenuPlace();
            Update(place, wide, 1f);
            d = Drawn(place, wide, 1f);
            assert(Near(place.PositionX, 0f, 1e-3f) && Near(d[0], 917.41f, PlaceTolerance) && Near(d[2], 2522.59f, PlaceTolerance)
                && Near(d[0], VisorPlayerMenuPlace.FlatLeft(Wide) + 440f, PlaceTolerance) && Near(d[2], VisorPlayerMenuPlace.FlatRight(Wide) + 440f, PlaceTolerance),
                "IPM-P2: 3440x1440 with the frame centred (x offset 440) must draw x 917.41 to 2522.59 with position x 0: " + Numbers(d)
                + $", position x {place.PositionX}");
            BentExtents(wide, d, out float wideTop, out float wideBottom);
            assert(wideTop < d[1] && wideBottom > d[3] && Near(wideTop, 200.73f, PlaceTolerance) && Near(wideBottom, 1196.63f, PlaceTolerance),
                $"IPM-P2: 3440x1440 bent: the top edge must be drawn up to y 200.73 and the bottom edge down to y 1196.63 (flat {d[1]:0.###} and {d[3]:0.###}; got {wideTop:0.###} and {wideBottom:0.###}).");
        }

        // Menu Scale about the flat rect's centre: the menu's own fit gives L from the canvas the factor makes, and the drawn px per unit
        // is PxPerUnit * g * L. 0.75 shrinks the panel, 1.25 and 1.5 enlarge it, and the whole panel stays on screen: where the frame
        // centre leaves no room the panel moves inward to the screen's edge.
        private static void MenuScaleScalesThePanel(Action<bool, string> assert)
        {
            // MovesFrom: the Menu Scale from which the frame centre leaves too little room and the panel moves inward.
            var cases = new (string Name, Screen Screen, float MovesFrom)[]
            {
                ("2560x1440", Frame(2560f, 1440f, 1f), float.MaxValue),
                ("1920x1080", Frame(1920f, 1080f, 0.75f), float.MaxValue),
                ("2560x1200 (a short screen)", Frame(2560f, 1200f, 1f), 1.25f),
                ("2560x1440, frame centre 400 px left", Frame(2560f, 1440f, 1f, -400f), 1.25f),
                ("3840x2160", Frame(3840f, 2160f, 1.5f), float.MaxValue),
            };

            foreach (var c in cases)
            {
                foreach (float scale in new[] { 0.75f, 1f, 1.25f, 1.5f })
                {
                    var place = new VisorPlayerMenuPlace();
                    Update(place, c.Screen, scale);
                    float l = MenuFit(scale, Wide, c.Screen.Width / place.ScaleFactor, c.Screen.Height / place.ScaleFactor);
                    Update(place, c.Screen, l);
                    float[] d = Drawn(place, c.Screen, l);
                    float flat = VisorPlayerMenuPlace.PxPerUnit * c.Screen.Gain;
                    bool onScreen = d[0] >= -0.01f && d[2] <= c.Screen.Width + 0.01f && d[1] >= -0.01f && d[3] <= c.Screen.Height + 0.01f;
                    bool atFrameCentre = Near((d[0] + d[2]) / 2f, c.Screen.MapX, 1e-2f) && Near((d[1] + d[3]) / 2f, c.Screen.Height - c.Screen.MapY, 1e-2f);
                    assert(Near(d[4], flat * l, 1e-4f) && onScreen && atFrameCentre == (scale < c.MovesFrom)
                        && (scale == 1f ? Near(l, 1f, 1e-5f) && Near(d[4], flat, 1e-4f) : scale < 1f ? d[4] < flat : l > 1f && d[4] > flat),
                        $"IPM-P3: {c.Name} at Menu Scale {scale}: L {l:0.####} (flat {flat:0.####} px per unit), on screen {onScreen}, at the frame centre {atFrameCentre} "
                        + $"(moves from {c.MovesFrom}): " + Numbers(d));

                    // The menu's own fit keeps the flat panel on screen; the glass then lifts the top corners and drops the bottom ones. Where
                    // that leaves the screen is pinned (Q4): at Menu Scale 1.5, and at 1.25 on the short screen, where the flat panel moves
                    // inward to the screen's edge; every other case stays on screen.
                    BentOff(c.Screen, d, out float offTop, out float offBottom);
                    (float pinnedTop, float pinnedBottom) = BentOffPins.TryGetValue((c.Name, scale), out (float, float) pin) ? pin : (0f, 0f);
                    assert(Near(offTop, pinnedTop, 0.1f) && Near(offBottom, pinnedBottom, 0.1f),
                        $"IPM-P3: {c.Name} at Menu Scale {scale}: the bent panel must leave the screen by {pinnedTop} px at the top and {pinnedBottom} px at the bottom "
                        + $"(got {offTop:0.###} and {offBottom:0.###}).");
                }
            }
        }

        // The menu's own fit from its panel's rect, Gui/PurchaseMenu.Navigation.cs FittedMenuScale (export): min(MenuScale, max(0.1,
        // min((canvasW - 40) / panel width, (canvasH - 40) / 900))) with the canvas the screen over the scaler's scale factor.
        private static float MenuFit(float menuScale, float panelWidth, float canvasWidth, float canvasHeight) =>
            Math.Min(menuScale, Math.Max(0.1f, Math.Min((canvasWidth - 40f) / panelWidth, (canvasHeight - 40f) / VisorPlayerMenuPlace.PanelHeight)));

        // IPM-P3: how far the bent panel leaves a screen at a Menu Scale, px at the top and at the bottom; a case not listed stays on screen.
        private static readonly Dictionary<(string, float), (float Top, float Bottom)> BentOffPins = new Dictionary<(string, float), (float, float)>
        {
            [("2560x1440", 1.5f)] = (48.16f, 13.97f),
            [("1920x1080", 1.5f)] = (36.12f, 10.48f),
            [("2560x1200 (a short screen)", 1.25f)] = (0f, 95.93f),
            [("2560x1200 (a short screen)", 1.5f)] = (55.85f, 95.93f),
            [("2560x1440, frame centre 400 px left", 1.5f)] = (48.16f, 13.97f),
            [("3840x2160", 1.5f)] = (72.23f, 20.95f),
        };

        // IPM-P4: where the glass draws the settled panel's top and bottom edges, px y down, by screen and Menu Scale.
        private static readonly Dictionary<(string, float), (float Top, float Bottom)> BentSettled = new Dictionary<(string, float), (float, float)>
        {
            [("4:3 1920x1440", 0.75f)] = (336.69f, 1067.97f), [("4:3 1920x1440", 1f)] = (200.73f, 1196.63f), [("4:3 1920x1440", 1.5f)] = (111.75f, 1285.35f),
            [("portrait 1080x1920", 0.75f)] = (629.96f, 1219.29f), [("portrait 1080x1920", 1f)] = (629.96f, 1219.29f), [("portrait 1080x1920", 1.5f)] = (629.96f, 1219.29f),
            [("tiny window 1280x720", 0.75f)] = (168.34f, 533.98f), [("tiny window 1280x720", 1f)] = (100.37f, 598.32f), [("tiny window 1280x720", 1.5f)] = (-24.08f, 726.98f),
        };

        private static void FitSettles(Action<bool, string> assert)
        {
            var cases = new (string Name, Screen Screen, float[] Scales)[]
            {
                ("4:3 1920x1440", Frame(1920f, 1440f, 1f, -320f), new[] { 0.75f, 1f, 1.5f }),
                ("portrait 1080x1920", Frame(1080f, 1920f, 1920f / 1440f, 540f - VisorPlayerMenuPlace.CentreX * 1920f / 1440f),
                    new[] { 0.75f, 1f, 1.5f }),
                ("tiny window 1280x720", Frame(1280f, 720f, 0.5f), new[] { 0.75f, 1f, 1.5f }),
            };

            foreach (var c in cases)
            {
                foreach (float scale in c.Scales)
                {
                    var place = new VisorPlayerMenuPlace();
                    float l = scale;
                    var steps = new List<float>();
                    for (int frame = 0; frame < 20; frame++)
                    {
                        Update(place, c.Screen, l);
                        float next = MenuFit(scale, Wide, c.Screen.Width / place.ScaleFactor, c.Screen.Height / place.ScaleFactor);
                        steps.Add(next - l);
                        l = next;
                    }

                    bool settled = true;
                    bool monotone = true;
                    float sign = 0f;
                    for (int i = 0; i < steps.Count; i++)
                    {
                        if (i >= 10 && Math.Abs(steps[i]) >= 1e-4f)
                            settled = false;
                        if (steps[i] != 0f)
                        {
                            if (sign != 0f && Math.Sign(steps[i]) != Math.Sign(sign))
                                monotone = false;
                            sign = steps[i];
                        }
                    }

                    Update(place, c.Screen, l);
                    float canvasW = c.Screen.Width / place.ScaleFactor;
                    float canvasH = c.Screen.Height / place.ScaleFactor;
                    float[] d = Drawn(place, c.Screen, l);
                    float margin = 20f * place.ScaleFactor;
                    bool inside = d[0] >= -0.01f && d[2] <= c.Screen.Width + 0.01f && d[1] >= -0.01f && d[3] <= c.Screen.Height + 0.01f
                        && (d[2] - d[0]) <= c.Screen.Width - 2f * margin + 0.01f && (d[3] - d[1]) <= c.Screen.Height - 2f * margin + 0.01f;
                    bool atMost = l <= scale + 1e-5f;
                    bool fourThree = !c.Name.StartsWith("4:3", StringComparison.Ordinal) || (scale <= 1f ? Near(l, scale, 1e-4f) : l > 1f);
                    assert(settled && monotone && atMost && inside && fourThree,
                        $"IPM-P4: {c.Name} at Menu Scale {scale}: settled={settled} monotone={monotone} L={l:0.####} (<= M: {atMost}) inside={inside} "
                        + $"({Numbers(d)}; canvas {canvasW:0.#}x{canvasH:0.#}) 4:3 L==M up to 1 and enlarged above it={fourThree}");

                    // The glass then draws the settled flat panel's top and bottom edges at these y: the bent bounds, pinned.
                    BentExtents(c.Screen, d, out float bentTop, out float bentBottom);
                    (float pinnedTop, float pinnedBottom) = BentSettled[(c.Name, scale)];
                    assert(Near(bentTop, pinnedTop, 0.1f) && Near(bentBottom, pinnedBottom, 0.1f),
                        $"IPM-P4: {c.Name} at Menu Scale {scale}: the bent panel must be drawn from y {pinnedTop} to y {pinnedBottom} (flat {d[1]:0.###} to {d[3]:0.###}; "
                        + $"got {bentTop:0.###} to {bentBottom:0.###}).");
                }
            }
        }

        private static void BadInputKeepsThePlace(Action<bool, string> assert)
        {
            var place = new VisorPlayerMenuPlace();
            bool beforeAny = place.Update(float.NaN, 0f, 1f, 1f, Wide, 2560f, 1440f, 1f) | place.Update(1280f, 792f, 0f, 1f, Wide, 2560f, 1440f, 1f);
            assert(!beforeAny && !place.HasPlace && place.ScaleFactor == 0f && place.PositionX == 0f && place.PositionY == 0f,
                "IPM-P5: before a good input there is no place and bad input changes nothing.");

            Screen s = Frame(2560f, 1440f, 1f);
            Update(place, s, 1f);
            float factor = place.ScaleFactor, x = place.PositionX, y = place.PositionY;
            float w = Wide, nan = float.NaN, inf = float.PositiveInfinity;
            var bad = new (string Name, float[] Args)[]
            {
                ("gainX 0", new[] { s.MapX, s.MapY, 0f, 1f, w, 2560f, 1440f, 1f }),
                ("gainY negative", new[] { s.MapX, s.MapY, 1f, -1f, w, 2560f, 1440f, 1f }),
                ("gainX NaN", new[] { s.MapX, s.MapY, nan, 1f, w, 2560f, 1440f, 1f }),
                ("gainY infinity", new[] { s.MapX, s.MapY, 1f, inf, w, 2560f, 1440f, 1f }),
                ("width 0", new[] { s.MapX, s.MapY, 1f, 1f, 0f, 2560f, 1440f, 1f }),
                ("width negative", new[] { s.MapX, s.MapY, 1f, 1f, -w, 2560f, 1440f, 1f }),
                ("width NaN", new[] { s.MapX, s.MapY, 1f, 1f, nan, 2560f, 1440f, 1f }),
                ("width infinity", new[] { s.MapX, s.MapY, 1f, 1f, inf, 2560f, 1440f, 1f }),
                ("screen width 0", new[] { s.MapX, s.MapY, 1f, 1f, w, 0f, 1440f, 1f }),
                ("screen height negative", new[] { s.MapX, s.MapY, 1f, 1f, w, 2560f, -1f, 1f }),
                ("L 0", new[] { s.MapX, s.MapY, 1f, 1f, w, 2560f, 1440f, 0f }),
                ("L NaN", new[] { s.MapX, s.MapY, 1f, 1f, w, 2560f, 1440f, nan }),
                ("L infinity", new[] { s.MapX, s.MapY, 1f, 1f, w, 2560f, 1440f, inf }),
                ("map NaN", new[] { nan, s.MapY, 1f, 1f, w, 2560f, 1440f, 1f }),
                ("map infinity", new[] { s.MapX, -inf, 1f, 1f, w, 2560f, 1440f, 1f }),
            };

            foreach (var b in bad)
            {
                bool changed = place.Update(b.Args[0], b.Args[1], b.Args[2], b.Args[3], b.Args[4], b.Args[5], b.Args[6], b.Args[7]);
                bool finite = IsFinite(place.ScaleFactor) && IsFinite(place.PositionX) && IsFinite(place.PositionY);
                assert(!changed && place.HasPlace && place.ScaleFactor == factor && place.PositionX == x && place.PositionY == y && finite,
                    $"IPM-P5: {b.Name} must hold the last good place and report no change (changed={changed}, factor {place.ScaleFactor}, "
                    + $"position ({place.PositionX}, {place.PositionY})).");
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // One factor for both axes whatever the width: at uniform and unequal gains the place rule gives the stock, the wide and the
        // widest panel the same scale factor, PxPerUnit * min(gainX, gainY), and, the panel fitting the screen, the same position, so
        // a wider panel is only wider, never stretched or moved.
        private static void ScaleIsUniformWhateverTheWidth(Action<bool, string> assert)
        {
            Screen s = Frame(2560f, 1440f, 1f);
            var failures = new List<string>();
            foreach ((float gainX, float gainY) in new[] { (1f, 1f), (1.24f, 1f), (0.93f, 1f), (1f, 1.3f) })
            {
                var stock = new VisorPlayerMenuPlace();
                stock.Update(s.MapX, s.MapY, gainX, gainY, VisorPlayerMenuWidth.StockWidth, s.Width, s.Height, 1f);
                foreach (float width in new[] { VisorPlayerMenuWidth.StockWidth, Wide, VisorPlayerMenuWidth.WidestWidth })
                {
                    var place = new VisorPlayerMenuPlace();
                    place.Update(s.MapX, s.MapY, gainX, gainY, width, s.Width, s.Height, 1f);
                    if (!Near(place.ScaleFactor, VisorPlayerMenuPlace.PxPerUnit * Math.Min(gainX, gainY), 1e-6f) || place.ScaleFactor != stock.ScaleFactor
                        || place.PositionX != stock.PositionX || place.PositionY != stock.PositionY)
                        failures.Add($"gains ({gainX}, {gainY}) at {width} units: factor {place.ScaleFactor}, position ({place.PositionX}, {place.PositionY})");
                }
            }

            assert(failures.Count == 0, "IPM-P6: the scale factor and the position must not depend on the width: " + string.Join("; ", failures));
        }

        // The live width (VisorPlayerMenuWidth.Update): stock until a good input, held through bad input, at the target at once when the
        // target narrows, so the side floor holds on every frame, and at most a quantum behind it while it widens, so a pull that
        // wobbles across a quantum's edge moves it once.
        private static void LiveWidthHolds(Action<bool, string> assert)
        {
            int tips = (int)VisorFrameGroup.ControlTips;
            var rule = new VisorPlayerMenuWidth();
            var pulls = new float[VisorFrameFit.Groups];
            bool bad = rule.Update(0f, 1f, pulls) | rule.Update(1f, -1f, pulls) | rule.Update(float.NaN, 1f, pulls) | rule.Update(1f, float.PositiveInfinity, pulls)
                | rule.Update(1f, 1f, null) | rule.Update(1f, 1f, new float[1]);
            pulls[tips] = float.NaN;
            bad |= rule.Update(1f, 1f, pulls);
            pulls[tips] = 0f;
            bool first = rule.Update(1f, 1f, pulls);
            bool again = rule.Update(1f, 1f, pulls);
            assert(!bad && first && !again && rule.Width == Wide,
                $"IPM-W1: bad input must keep the stock width (moved {bad}), the first good input must move it to {Wide} (moved {first}, at {rule.Width}) "
                + $"and the same input again must not (moved {again}).");

            // A unit four times as wide across as down puts every side far past WidestWidth: the width stops at the last quantum under
            // it, on the grid, live as from the target.
            var capped = new VisorPlayerMenuWidth();
            capped.Update(4f, 1f, pulls);
            float cap = VisorPlayerMenuWidth.Target(4f, 1f, pulls, out _);
            assert(capped.Width == cap && cap <= VisorPlayerMenuWidth.WidestWidth && cap > VisorPlayerMenuWidth.WidestWidth - VisorPlayerMenuWidth.Quantum
                && (cap - VisorPlayerMenuWidth.StockWidth) % VisorPlayerMenuWidth.Quantum == 0f,
                $"IPM-W1: a width past {VisorPlayerMenuWidth.WidestWidth} must stop at the last quantum under it (target {cap}, live {capped.Width}).");

            // A zoom: the tips pulled in by up to 60 px and back out, an eighth of a px a frame.
            var broken = new List<string>();
            int narrowings = 0, widenings = 0;
            for (int frame = 0; frame <= 960; frame++)
            {
                pulls[tips] = -60f * (1f - Math.Abs(frame - 480) / 480f);
                float before = rule.Width;
                rule.Update(1f, 1f, pulls);
                float target = VisorPlayerMenuWidth.Target(1f, 1f, pulls, out _);
                narrowings += rule.Width < before ? 1 : 0;
                widenings += rule.Width > before ? 1 : 0;
                if (rule.Width > target || target - rule.Width > VisorPlayerMenuWidth.Quantum || (rule.Width - VisorPlayerMenuWidth.StockWidth) % VisorPlayerMenuWidth.Quantum != 0f)
                    broken.Add($"frame {frame}, pull {pulls[tips]:0.###}: width {rule.Width}, target {target}");
            }

            assert(broken.Count == 0 && narrowings > 0 && widenings > 0,
                $"IPM-W1: through a zoom the live width must stay a whole number of quanta from the stock width, never past the target and at most "
                + $"{VisorPlayerMenuWidth.Quantum} units under it ({narrowings} narrowings, {widenings} widenings, ends at {rule.Width} of {Wide}): "
                + string.Join("; ", broken.GetRange(0, Math.Min(8, broken.Count))));

            // The tips pull at which the target first reaches the wide width, then, from the wide width, a wobble of 0.4 px (about 0.84
            // units) across it.
            rule = new VisorPlayerMenuWidth();
            pulls[tips] = 0f;
            rule.Update(1f, 1f, pulls);
            float lo = -20f, hi = 0f;
            for (int i = 0; i < 40; i++)
            {
                pulls[tips] = (lo + hi) / 2f;
                if (VisorPlayerMenuWidth.Target(1f, 1f, pulls, out _) < Wide)
                    lo = pulls[tips];
                else
                    hi = pulls[tips];
            }

            pulls[tips] = hi;
            VisorPlayerMenuWidth.Target(1f, 1f, pulls, out VisorFrameGroup binding);
            int moves = 0;
            for (int frame = 0; frame < 40; frame++)
            {
                pulls[tips] = hi + (frame % 2 == 0 ? -0.4f : 0.4f);
                moves += rule.Update(1f, 1f, pulls) ? 1 : 0;
            }

            assert(binding == VisorFrameGroup.ControlTips && moves == 1 && rule.Width == Wide - VisorPlayerMenuWidth.Quantum,
                $"IPM-W1: a tips pull wobbling 0.4 px across the edge at {hi:0.###} px ({binding} limits it) must narrow the width once and hold it "
                + $"(moved {moves} times in 40 frames, at {rule.Width}).");
        }

        // ----------------------------------------------------------------------------------------- placement on fakes

        private sealed class FakeTargets : IVisorPlayerMenuTargets
        {
            // The consumer's own scaler and panel before the theme writes: what a restore hands back.
            internal const int StockMode = 1;
            internal const float StockFactor = 1.7f;
            internal static readonly VisorMenuPoint StockPosition = new VisorMenuPoint(5f, 6f);
            internal static readonly string StockText = $"mode {StockMode}, factor {StockFactor} and position ({StockPosition.X}, {StockPosition.Y})";

            private int _mode = StockMode;
            private float _factor = StockFactor;
            private VisorMenuPoint _position = StockPosition;
            private float _width = VisorPlayerMenuWidth.StockWidth;

            internal int Writes;
            internal int WidthWrites;
            internal bool ThrowOnPosition;

            // The scaler's mode and factor and the panel's position are the consumer's again.
            internal bool PlaceAtStock => _mode == StockMode && _factor == StockFactor && _position.Equals(StockPosition);

            internal string PlaceText => $"mode {_mode}, factor {_factor}, position ({_position.X}, {_position.Y})";

            public object Scaler { get; } = new object();

            public object Panel { get; } = new object();

            public bool ScalerAlive => true;

            public bool PanelAlive => true;

            public int ScaleMode
            {
                get => _mode;
                set
                {
                    Writes++;
                    _mode = value;
                }
            }

            public float ScaleFactor
            {
                get => _factor;
                set
                {
                    Writes++;
                    _factor = value;
                }
            }

            public VisorMenuPoint Position
            {
                get => _position;
                set
                {
                    if (ThrowOnPosition)
                        throw new InvalidOperationException("the panel was destroyed");
                    Writes++;
                    _position = value;
                }
            }

            public float Width
            {
                get => _width;
                set
                {
                    WidthWrites++;
                    _width = value;
                }
            }
        }

        // A first place writes the scaler's mode and factor and the panel's position, and nothing else, at the stock, the wide and the
        // widest width: the panel's size stays the menu's own. Where the drawn panel fits the screen, a new width moves nothing the
        // placement writes.
        private static void UnchangedPlaceWritesNothing(Action<bool, string> assert)
        {
            Screen s = Frame(2560f, 1440f, 1f);
            foreach (float width in new[] { VisorPlayerMenuWidth.StockWidth, Wide, VisorPlayerMenuWidth.WidestWidth })
            {
                var targets = new FakeTargets();
                var placement = new VisorPlayerMenuPlacement(new HudStockRestoreLedger(), targets);
                bool first = placement.Update(s.MapX, s.MapY, 1f, 1f, width, s.Width, s.Height, 1f);
                int writes = targets.Writes;
                bool second = placement.Update(s.MapX, s.MapY, 1f, 1f, width, s.Width, s.Height, 1f);
                bool otherWidth = placement.Update(s.MapX, s.MapY, 1f, 1f, width == Wide ? VisorPlayerMenuWidth.StockWidth : Wide, s.Width, s.Height, 1f);
                assert(first && writes == 3 && !second && !otherWidth && targets.Writes == writes,
                    $"IPM-T1: at {width} units a first place writes mode, factor and position once ({writes} writes), the same input again and the "
                    + $"same place at another width write nothing (second reported {second}, other width {otherWidth}, {targets.Writes} writes).");
            }

            // Nothing is written before a good place.
            var fresh = new FakeTargets();
            bool bad = new VisorPlayerMenuPlacement(new HudStockRestoreLedger(), fresh).Update(float.NaN, 0f, 1f, 1f, Wide, 2560f, 1440f, 1f);
            assert(!bad && fresh.Writes == 0, $"IPM-T1: a bad first input must write nothing ({fresh.Writes} writes).");
        }

        // Leaving Immersive for a theme that builds no placement (Vanilla, Hairline) hands the menu back: RestoreAll returns the stock
        // mode, factor and position after places at the wide, the stock and the widest width, and the placement never held the size.
        private static void PlacementRestoresStock(Action<bool, string> assert)
        {
            var ledger = new HudStockRestoreLedger();
            var targets = new FakeTargets();
            var placement = new VisorPlayerMenuPlacement(ledger, targets);
            Screen a = Frame(2560f, 1440f, 1f);
            Screen b = Frame(1920f, 1080f, 0.75f);
            Screen c = Frame(3440f, 1440f, 1f, 440f);

            placement.Update(a.MapX, a.MapY, a.Gain, a.Gain, Wide, a.Width, a.Height, 1f);
            bool themed = targets.ScaleMode == VisorPlayerMenuPlacement.ConstantPixelSize && Near(targets.ScaleFactor, VisorPlayerMenuPlace.PxPerUnit, 1e-5f)
                && Near(targets.Position.Y, Position2560Y, 0.005f);
            placement.Update(b.MapX, b.MapY, b.Gain, b.Gain, VisorPlayerMenuWidth.StockWidth, b.Width, b.Height, 1f);
            placement.Update(c.MapX, c.MapY, c.Gain, c.Gain, VisorPlayerMenuWidth.WidestWidth, c.Width, c.Height, 1.5f);
            bool moved = Near(targets.ScaleFactor, VisorPlayerMenuPlace.PxPerUnit, 1e-5f);

            int failures = ledger.RestoreAll();
            assert(themed && moved && failures == 0 && targets.PlaceAtStock,
                $"IPM-R1: apply, move twice across widths, RestoreAll must hand back the stock {FakeTargets.StockText} (themed={themed}, moved={moved}, "
                + $"failures={failures}, got {targets.PlaceText}).");
        }

        private static void ThrowingWriteRestoresTheRest(Action<bool, string> assert)
        {
            var ledger = new HudStockRestoreLedger();
            var targets = new FakeTargets { ThrowOnPosition = true };
            var placement = new VisorPlayerMenuPlacement(ledger, targets);
            Screen s = Frame(2560f, 1440f, 1f);

            bool wrote = placement.Update(s.MapX, s.MapY, 1f, 1f, Wide, s.Width, s.Height, 1f);
            bool scalerThemed = targets.ScaleMode == VisorPlayerMenuPlacement.ConstantPixelSize && Near(targets.ScaleFactor, VisorPlayerMenuPlace.PxPerUnit, 1e-5f);
            assert(wrote && scalerThemed && ledger.Failures == 1,
                $"IPM-R2: the scaler is written and the throwing panel write is counted once (wrote={wrote}, scaler themed={scalerThemed}, failures={ledger.Failures}).");

            // A failed write is tried again on the next frame even though the place did not move.
            targets.ThrowOnPosition = false;
            bool retried = placement.Update(s.MapX, s.MapY, 1f, 1f, Wide, s.Width, s.Height, 1f);
            bool positioned = Near(targets.Position.Y, Position2560Y, 0.005f);
            bool quiet = !placement.Update(s.MapX, s.MapY, 1f, 1f, Wide, s.Width, s.Height, 1f);
            assert(retried && positioned && quiet, $"IPM-R2: a failed write must be retried once on the next frame (retried={retried}, positioned={positioned}, then quiet={quiet}).");

            // The throw as the only write: the scaler goes back to stock and the panel is untouched.
            ledger = new HudStockRestoreLedger();
            targets = new FakeTargets { ThrowOnPosition = true };
            placement = new VisorPlayerMenuPlacement(ledger, targets);
            placement.Update(s.MapX, s.MapY, 1f, 1f, Wide, s.Width, s.Height, 1f);
            ledger.RestoreAll();
            assert(targets.PlaceAtStock,
                $"IPM-R2: after the panel write threw, RestoreAll must return the scaler to stock and leave the panel ({targets.PlaceText}).");
        }

        // IPM-R6: only a placed panel that carries the width marker takes the width. Without the marker (a menu that does not lay out
        // its columns for the width), or with it on a panel the place rule does not position, the placement never writes the width and
        // the panel keeps its own 1500 units while the place still applies at it. The marker itself is an empty object both themes'
        // looks leave stock: no part, no line. Hairline and Vanilla build no placement, the width's only writer.
        private static void WidthNeedsTheMarker(Action<bool, string> assert)
        {
            Screen s = Frame(2560f, 1440f, 1f);
            var pulls = new float[VisorFrameFit.Groups];
            foreach ((string name, bool placesPanel, bool marker) in new[] { ("no marker", true, false), ("marker on a panel not placed", false, true) })
            {
                var targets = new FakeTargets();
                var placement = new VisorPlayerMenuPlacement(new HudStockRestoreLedger(), targets, placesPanel, marker);
                bool widened = placement.UpdateWidth(1f, 1f, pulls);
                bool placed = placement.Update(s.MapX, s.MapY, 1f, 1f, targets.Width, s.Width, s.Height, 1f);
                int writes = placesPanel ? 3 : 2;
                assert(!widened && targets.WidthWrites == 0 && targets.Width == VisorPlayerMenuWidth.StockWidth && placed && targets.Writes == writes,
                    $"IPM-R6: {name}: the width must never be written (moved {widened}, {targets.WidthWrites} width writes, width {targets.Width}) while the "
                    + $"place still writes its {writes} values ({targets.Writes} writes).");
            }

            VisorMenuPartLook look = VisorPlayerMenuLook.Of(PlayerMenuParts.WidthReflow, PlayerMenuParts.Panel, default);
            bool stock = VisorPlayerMenuLook.Classify(PlayerMenuParts.WidthReflow, PlayerMenuParts.Panel) == PlayerMenuPart.None
                && PlayerMenuParts.Classify(PlayerMenuParts.WidthReflow, PlayerMenuParts.Panel) == PlayerMenuPart.None
                && look.Image.Kind == VisorMenuInkKind.Stock && !Inks(look.Outline) && !Inks(look.Rule) && !Inks(look.Bracket) && !Inks(look.Bar);
            assert(stock, $"IPM-R6: the width marker under the panel must classify None under both themes and draw nothing (image {look.Image}, outline "
                + $"{look.Outline}, rule {look.Rule}, bracket {look.Bracket}, bar {look.Bar}).");
        }

        // IPM-R9: the two values the width shares with Y4NGZUpgrades, pinned as literals here as Upgrades pins its own: the widest width
        // and the marker's name. Upgrades' PlayerMenuReflow holds the same values by value, so a change to either is a change in both repos.
        private static void WidthContractWithUpgrades(Action<bool, string> assert) =>
            assert(VisorPlayerMenuWidth.WidestWidth == 1875f && PlayerMenuParts.WidthReflow == "WidthReflow",
                $"IPM-R9: the widest width must be 1875 units (got {VisorPlayerMenuWidth.WidestWidth}) and the marker must be named WidthReflow (got "
                + $"{PlayerMenuParts.WidthReflow}): Y4NGZUpgrades' PlayerMenuReflow holds the same values, and both must change together.");

        // IPM-R7: the panel's width goes back to the width it had before the theme's first write, whatever happened in between.
        private static void WidthRestoresTheFirstStock(Action<bool, string> assert)
        {
            const float stock = VisorPlayerMenuWidth.StockWidth;
            const int writeAndRestore = 2; // one placement's width writes to its panel over an attach and the detach
            Screen s = Frame(2560f, 1440f, 1f);
            var pulls = new float[VisorFrameFit.Groups];

            // One write, then the detach.
            var ledger = new HudStockRestoreLedger();
            var targets = new FakeTargets();
            bool wrote = new VisorPlayerMenuPlacement(ledger, targets, true, true).UpdateWidth(1f, 1f, pulls);
            float written = targets.Width;
            int failures = ledger.RestoreAll();
            assert(wrote && written == Wide && failures == 0 && targets.Width == stock,
                $"IPM-R7: one write of {Wide} (wrote {wrote}, {written}) must be handed back as {stock} at the detach (got {targets.Width}, {failures} failures).");

            // Several widths as the tips are pulled in and back out, each followed by the place at the live width, as the tick runs them:
            // the detach hands back the first stock, never a width between.
            ledger = new HudStockRestoreLedger();
            targets = new FakeTargets();
            var placement = new VisorPlayerMenuPlacement(ledger, targets, true, true);
            var widths = new List<float>();
            float[] steps = { 0f, -10f, -20f, -40f, -20f }; // the tips' pulls, each one far enough to move the width
            foreach (float pull in steps)
            {
                pulls[(int)VisorFrameGroup.ControlTips] = pull;
                if (placement.UpdateWidth(1f, 1f, pulls))
                    widths.Add(targets.Width);
                placement.Update(s.MapX, s.MapY, 1f, 1f, targets.Width, s.Width, s.Height, 1f);
            }

            pulls[(int)VisorFrameGroup.ControlTips] = 0f;
            failures = ledger.RestoreAll();
            assert(widths.Count == steps.Length && failures == 0 && targets.Width == stock && targets.PlaceAtStock,
                $"IPM-R7: after {widths.Count} widths ({string.Join(", ", widths)}) of {steps.Length} the detach must hand back width {stock}, "
                + $"{FakeTargets.StockText} (got width {targets.Width}, {targets.PlaceText}, {failures} failures).");

            // A rebuild while open: the slot disposes the old attachment, whose ledger hands its panel back, then a fresh attachment takes
            // the stock of its panel (the same one, or the rebuilt shell's) and writes the width again.
            var oldTargets = new FakeTargets();
            var oldLedger = new HudStockRestoreLedger();
            new VisorPlayerMenuPlacement(oldLedger, oldTargets, true, true).UpdateWidth(1f, 1f, pulls);
            oldLedger.RestoreAll();
            var rebuilt = new List<string>();
            foreach ((string name, FakeTargets panel) in new[] { ("the same panel", oldTargets), ("a rebuilt panel", new FakeTargets()) })
            {
                var newLedger = new HudStockRestoreLedger();
                bool newWrote = new VisorPlayerMenuPlacement(newLedger, panel, true, true).UpdateWidth(1f, 1f, pulls);
                float newWritten = panel.Width;
                newLedger.RestoreAll();
                if (!newWrote || newWritten != Wide || panel.Width != stock)
                    rebuilt.Add($"{name}: wrote {newWrote}, {newWritten}, handed back {panel.Width}");
            }

            assert(oldTargets.WidthWrites == 2 * writeAndRestore && rebuilt.Count == 0,
                $"IPM-R7: after a rebuild while open the fresh placement must write {Wide} and hand back {stock}, on the old panel and on a rebuilt one "
                + $"({oldTargets.WidthWrites} writes to the old panel of {2 * writeAndRestore}): " + string.Join("; ", rebuilt));

            // A theme switch while open: the slot detaches Immersive before it attaches the next theme, which builds no placement, so
            // the panel shows the stock width from then on.
            ledger = new HudStockRestoreLedger();
            targets = new FakeTargets();
            placement = new VisorPlayerMenuPlacement(ledger, targets, true, true);
            placement.UpdateWidth(1f, 1f, pulls);
            placement.Update(s.MapX, s.MapY, 1f, 1f, targets.Width, s.Width, s.Height, 1f);
            ledger.RestoreAll();
            assert(targets.Width == stock && targets.WidthWrites == writeAndRestore,
                $"IPM-R7: a theme switch while open must leave the panel at {stock} after one write and its restore (width {targets.Width}, "
                + $"{targets.WidthWrites} width writes of {writeAndRestore}).");
        }

        // IPM-R8: the attachment places the menu once while it attaches, before the menu's bind returns (VisorPlayerMenuAttachment.Build
        // calls Place before it subscribes the tick), so the menu's re-flow right after the bind already reads the theme's width. That
        // first place is the width and then the place at the panel's live width: on a fresh placement with a good map and the marker,
        // the panel holds the rule's width after that one pass, and the place is the one for that width (the frame stands 500 px right,
        // so the wide panel is moved inside the screen where the stock one is not).
        private static void FirstPlaceWritesTheWidth(Action<bool, string> assert)
        {
            Screen s = Frame(2560f, 1440f, 1f, 500f);
            var targets = new FakeTargets();
            var placement = new VisorPlayerMenuPlacement(new HudStockRestoreLedger(), targets, true, true);
            bool widened = placement.UpdateWidth(1f, 1f, new float[VisorFrameFit.Groups]);
            bool placed = placement.Update(s.MapX, s.MapY, 1f, 1f, targets.Width, s.Width, s.Height, 1f);
            var wide = new VisorPlayerMenuPlace();
            wide.Update(s.MapX, s.MapY, 1f, 1f, Wide, s.Width, s.Height, 1f);
            var stock = new VisorPlayerMenuPlace();
            stock.Update(s.MapX, s.MapY, 1f, 1f, VisorPlayerMenuWidth.StockWidth, s.Width, s.Height, 1f);
            bool atWide = targets.Position.Equals(new VisorMenuPoint(wide.PositionX, wide.PositionY)) && wide.PositionX != stock.PositionX;
            assert(widened && placed && targets.Width == Wide && targets.WidthWrites == 1 && targets.Writes == 3 && atWide,
                $"IPM-R8: the first pass must leave the panel at {Wide} (width {targets.Width}, {targets.WidthWrites} width writes, moved {widened}) and "
                + $"write the place for that width (placed {placed}, {targets.Writes} writes; position x {targets.Position.X:0.###}, at {Wide} "
                + $"{wide.PositionX:0.###}, at {VisorPlayerMenuWidth.StockWidth} {stock.PositionX:0.###}).");
        }

        // A clone of a styled template: the plain field stands for a text's style, spacing, sprite, enabled or active.
        private sealed class Cell
        {
            internal int Value;
        }

        private static void CloneOfStyledTemplateRestoresTemplateStock(Action<bool, string> assert)
        {
            const int Stock = 3;
            const int Boost = 10;
            var template = new Cell { Value = Stock };
            var templateLedger = new HudStockRestoreLedger();
            templateLedger.Apply(template, "v", () => template.Value, v => template.Value = v, s => s + Boost, () => true);
            int markStock = Stock;
            int markThemed = template.Value;

            // Instantiate: the clone starts with the themed value and the template's mark; its ledger's first read takes the seed.
            var clone = new Cell { Value = template.Value };
            var cloneLedger = new HudStockRestoreLedger();
            bool claimed = false;
            int Read()
            {
                if (claimed)
                    return clone.Value;
                claimed = true;
                return VisorMenuStockSeed.First(clone.Value, true, markStock, markThemed);
            }

            cloneLedger.Apply(clone, "v", Read, v => clone.Value = v, s => s + Boost, () => true);
            bool themed = clone.Value == Stock + Boost;
            cloneLedger.ReapplyAll();
            bool steady = clone.Value == Stock + Boost;
            cloneLedger.RestoreAll();
            templateLedger.RestoreAll();
            assert(markThemed == Stock + Boost && themed && steady && clone.Value == Stock && template.Value == Stock,
                $"IPM-R3: a clone that starts with the themed value must be handed the template's stock {Stock} at detach (themed={themed}, steady={steady}, "
                + $"clone {clone.Value}, template {template.Value}).");

            // Without the seed the clone's ledger reads the themed value as stock and keeps it (what the seed prevents).
            var unseeded = new Cell { Value = markThemed };
            var unseededLedger = new HudStockRestoreLedger();
            unseededLedger.Apply(unseeded, "v", () => unseeded.Value, v => unseeded.Value = v, s => s + Boost, () => true);
            unseededLedger.RestoreAll();
            assert(unseeded.Value == markThemed, "IPM-R3: the control clone without a seed must keep the themed value " + markThemed + " (got " + unseeded.Value + ").");

            // A consumer write after cloning differs from the themed value: no seed, the live value is the stock.
            var written = new Cell { Value = 7 };
            var writtenLedger = new HudStockRestoreLedger();
            bool writtenClaimed = false;
            int ReadWritten()
            {
                if (writtenClaimed)
                    return written.Value;
                writtenClaimed = true;
                return VisorMenuStockSeed.First(written.Value, true, markStock, markThemed);
            }

            writtenLedger.Apply(written, "v", ReadWritten, v => written.Value = v, s => s + Boost, () => true);
            bool writtenThemed = written.Value == 7 + Boost;
            writtenLedger.RestoreAll();
            assert(writtenThemed && written.Value == 7,
                $"IPM-R3: a clone whose live value differs from the template's themed value must keep its own value as stock (themed={writtenThemed}, got {written.Value}).");

            // The rule: a seed only for a key the mark has and while the live value is the themed one; null counts as a value.
            assert(VisorMenuStockSeed.First(13, true, 3, 13) == 3 && VisorMenuStockSeed.First(7, true, 3, 13) == 7
                && VisorMenuStockSeed.First(13, false, 3, 13) == 13
                && VisorMenuStockSeed.Owed<string>(null, true, null) && !VisorMenuStockSeed.Owed<string>("x", true, null)
                && !VisorMenuStockSeed.Owed(13, false, 13),
                "IPM-R3: the seed applies only to a key the mark has, while the live value equals the themed one.");
        }

        // -------------------------------------------------------------------------------------------------- IPM-M1

        private static void UnknownNamesStayStock(Action<bool, string> assert)
        {
            // A menu tree with every second stock name missing and names this theme never heard of added.
            var tree = new List<(string Name, string Parent)>();
            for (int i = 0; i < PlayerMenuParts.StockNames.Length; i += 2)
                tree.Add((PlayerMenuParts.StockNames[i], "Panel"));
            string[] unknown = { "BrandNewWidget", "Tree_Node_1", "Icon2", "x", "" };
            foreach (string name in unknown)
                tree.Add((name, "SomeParent"));
            tree.Add((VisorPlayerMenuLook.TreeNodePrefix + "pallbearer", "Tree"));

            var failures = new List<string>();
            int decisions = 0;
            foreach ((string name, string parent) in tree)
            {
                try
                {
                    VisorMenuPartLook look = VisorPlayerMenuLook.Of(name, parent, default);
                    decisions++;
                    bool isUnknown = Array.IndexOf(unknown, name) >= 0 && parent == "SomeParent";
                    if (isUnknown && (VisorPlayerMenuLook.Classify(name, parent) != PlayerMenuPart.None || look.Image.Kind != VisorMenuInkKind.Stock))
                        failures.Add($"unknown '{name}' must classify None and stay Stock (image {look.Image})");
                }
                catch (Exception e)
                {
                    failures.Add($"'{parent}/{name}': {e.GetType().Name}: {e.Message}");
                }
            }

            bool node = VisorPlayerMenuLook.Classify(VisorPlayerMenuLook.TreeNodePrefix + "pallbearer", "Tree") == PlayerMenuPart.Card
                && VisorPlayerMenuLook.Classify("SkillNode_armor", "Tree") == PlayerMenuPart.Card
                && VisorPlayerMenuLook.Classify(VisorPlayerMenuLook.ChromePrefix + "BracketTL", "TreeNode_pallbearer") == PlayerMenuPart.Skip;
            assert(failures.Count == 0 && decisions == tree.Count && node,
                $"IPM-M1: one decision per present object, unknown names Stock, nothing throws ({decisions}/{tree.Count}; tree node is a Card: {node}): "
                + string.Join("; ", failures));
        }

        // -------------------------------------------------------------------------------------------------- IPM-K1

        // The distance from (x, y) to the flat rect of a panel `width` units wide, grown by `grow`.
        private static float Gap(float width, float x, float y, float grow) => BoxGap(width, x, y, x, y, grow);

        // The distance from the box (left, top, right, bottom) to the flat rect of a panel `width` units wide, grown by `grow`.
        private static float BoxGap(float width, float left, float top, float right, float bottom, float grow)
        {
            float dx = Math.Max(Math.Max(VisorPlayerMenuPlace.FlatLeft(width) - grow - right, left - (VisorPlayerMenuPlace.FlatRight(width) + grow)), 0f);
            float dy = Math.Max(Math.Max(VisorPlayerMenuPlace.FlatTop - grow - bottom, top - (VisorPlayerMenuPlace.FlatBottom + grow)), 0f);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // An element's gap to the wide flat rect and to that rect grown by the outline's reach, each pinned: above or below the panel
        // (`plain`) the gap keeps the plain floor, beside it the grown gap keeps the side floor.
        private static void Pin(Action<bool, string> assert, string element, bool plain, float gap, float pinned, float grown, float pinnedGrown)
        {
            bool floor = grown >= VisorPlayerMenuWidth.SideFloor && (!plain || gap >= VisorPlayerMenuWidth.PlainFloor);
            assert(floor && Near(gap, pinned, 0.1f) && Near(grown, pinnedGrown, 0.1f),
                $"IPM-K1: {element} at {Wide} units: gap to the rect {gap:0.###} (pinned {pinned}) and to the rect grown by {VisorPlayerMenuWidth.Reach} "
                + $"{grown:0.###} (pinned {pinnedGrown}); " + (plain ? $"above or below the panel the gap must stay at {VisorPlayerMenuWidth.PlainFloor} px or more and "
                : "beside the panel ") + $"the grown one at {VisorPlayerMenuWidth.SideFloor} px or more.");
        }

        // An element above or below the panel keeps the gap it had to the stock rect: the width does not reach it.
        private static void Unchanged(Action<bool, string> assert, string element, float wide, float stock) =>
            assert(Near(wide, stock, 1e-3f),
                $"IPM-K1: {element} stands above or below the panel, so its gap at {Wide} units ({wide:0.###}) must be its gap at the stock width ({stock:0.###}).");

        // The authored frame at the 2560x1440 reference (gains 1): canvas px are frame px with y flipped about the frame's height, so the
        // product's map (VisorMenuBendMap) draws a frame point where the glass puts it on the reference screen.
        private static readonly VisorMenuBendMap AuthoredMap = AuthoredBendMap();

        private static VisorMenuBendMap AuthoredBendMap()
        {
            if (VisorMenuBendMap.Classify(true, VisorPlayerMenuPlace.CentreX, VisorFrameRim.FrameHeight - VisorPlayerMenuPlace.CentreY, 1f, 1f,
                out VisorMenuBendMap map) != VisorMenuBendMapKind.Good)
                throw new InvalidOperationException("no authored map");
            return map;
        }

        // The frame y (down) at which the glass draws the flat frame point (x, y).
        private static float BentFrameY(float x, float y) => VisorFrameRim.FrameHeight - AuthoredMap.BendY(x, VisorFrameRim.FrameHeight - y);

        // The flat panel `width` units wide as the glass draws it on the authored frame, grown by `grow` frame px: for each column across
        // it (a quarter px apart) the y the top and the bottom edge are drawn at (the ends' columns past the panel take the end's).
        private sealed class BentPanel
        {
            private const float Step = 0.25f;
            private readonly float _left, _right;
            private readonly float[] _top, _bottom;

            internal BentPanel(float width, float grow)
            {
                float left = VisorPlayerMenuPlace.FlatLeft(width), right = VisorPlayerMenuPlace.FlatRight(width);
                _left = left - grow;
                _right = right + grow;
                int count = (int)Math.Ceiling((_right - _left) / Step) + 1;
                _top = new float[count];
                _bottom = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float edge = Math.Min(Math.Max(X(i), left), right);
                    _top[i] = BentFrameY(edge, VisorPlayerMenuPlace.FlatTop) - grow;
                    _bottom[i] = BentFrameY(edge, VisorPlayerMenuPlace.FlatBottom) + grow;
                }
            }

            private float X(int index) => Math.Min(_left + index * Step, _right);

            /// <summary>
            /// The distance from the box to the panel; minus how far the box stands into it (a column within half a step of the box counts):
            /// its deepest vertical overlap with a column, or for a point or a line the distance to the column's nearer edge.
            /// </summary>
            internal float Clearance(float left, float top, float right, float bottom)
            {
                const float half = Step / 2f;
                float gap = float.MaxValue, depth = 0f;
                for (int i = 0; i < _top.Length; i++)
                {
                    float x = X(i);
                    float dx = Math.Max(Math.Max(left - x, x - right), 0f);
                    float dy = Math.Max(Math.Max(_top[i] - bottom, top - _bottom[i]), 0f);
                    gap = Math.Min(gap, (float)Math.Sqrt(dx * dx + dy * dy));
                    if (dx <= half && dy == 0f)
                        depth = Math.Max(depth, bottom - top > 0.05f ? Math.Min(bottom, _bottom[i]) - Math.Max(top, _top[i])
                            : Math.Min(top - _top[i], _bottom[i] - bottom));
                }

                return depth > 0.05f ? -depth : gap;
            }
        }

        private static readonly Dictionary<(float, float), BentPanel> BentPanels = new Dictionary<(float, float), BentPanel>();

        private static BentPanel PanelAt(float width, float grow)
        {
            if (!BentPanels.TryGetValue((width, grow), out BentPanel panel))
                BentPanels[(width, grow)] = panel = new BentPanel(width, grow);
            return panel;
        }

        // The least clearance of the boxes (left, top, right, bottom) to the bent panel `width` units wide, grown by `grow`.
        private static float BentClearance(float width, float grow, List<(float Left, float Top, float Right, float Bottom)> boxes)
        {
            BentPanel panel = PanelAt(width, grow);
            float least = float.MaxValue;
            foreach ((float left, float top, float right, float bottom) in boxes)
                least = Math.Min(least, panel.Clearance(left, top, right, bottom));
            return least;
        }

        private static float BentClearance(float width, float grow, float left, float top, float right, float bottom) =>
            PanelAt(width, grow).Clearance(left, top, right, bottom);

        // The least gap of the boxes to the flat rect `width` units wide, grown by `grow`.
        private static float FlatClearance(float width, float grow, List<(float Left, float Top, float Right, float Bottom)> boxes)
        {
            float least = float.MaxValue;
            foreach ((float left, float top, float right, float bottom) in boxes)
                least = Math.Min(least, BoxGap(width, left, top, right, bottom, grow));
            return least;
        }

        // An element's clearance to the bent panel and to the bent panel grown by the outline's reach, each pinned (a negative one is the
        // deepest overlap). `never` marks an element the glass must not reach.
        private static void PinBent(Action<bool, string> assert, string element, float width, bool never, float bent, float pinnedBent, float grown,
            float pinnedGrown, string detail = "")
        {
            assert(Near(bent, pinnedBent, 0.1f) && Near(grown, pinnedGrown, 0.1f) && (!never || bent > 0f),
                $"IPM-K1: {element} at {width} units against the bent panel: clearance {bent:0.###} (pinned {pinnedBent}) and to the panel grown by "
                + $"{VisorPlayerMenuWidth.Reach} {grown:0.###} (pinned {pinnedGrown})" + (never ? "; the glass must not reach it." : ".") + detail);
        }

        // The renderer's tail segments (VisorFrameHotbarRenderer.TailSteps, private): a tail is drawn as 12 straight pieces.
        private const int HotbarTailSteps = 12;

        // A bar, a prompt or a spare as one slot shows it: the gauge, the width of its number, a prompt's measured parts, and the spare.
        private sealed class HotbarState
        {
            internal string Name;
            internal VisorHotbarGauge Gauge;
            internal float Number; // the number's measured width
            internal float Word, Key, KeyMin, Count; // a pull prompt's parts
            internal int Spare = -1;
            internal float SpareWidth;
        }

        // Every state the hotbar draws a bar, a number, a prompt or a spare in: one to three digits, ten ticks and blocks, a low charge's
        // mark, an empty gun, the PULL prompt at its narrowest (no key, one-digit pulls) and its widest (the longest key, 999 of 999
        // pulls) and the spare count at one and three digits. Widths are the frame font's default advance at the bars' cap.
        private static List<HotbarState> HotbarStates()
        {
            float digit = ImmersiveStyle.DefaultAdvancePerCap * VisorFrameHotbarBars.NumberCap;
            float word = 4f * digit + 3f * VisorFrameHotbarBars.PullSpacing;
            var key = new VisorKeyPicture();
            key.SetLabel("MIDDLEBUTTON", false, true, VisorTipRows.Mono, VisorTipRows.Ellipsis);
            return new List<HotbarState>
            {
                new HotbarState { Name = "charge 100 (three digits)", Gauge = VisorHotbarGauge.OfCharge(1f), Number = 3f * digit },
                new HotbarState { Name = "charge 50 (two digits)", Gauge = VisorHotbarGauge.OfCharge(0.5f), Number = 2f * digit },
                new HotbarState { Name = "charge 19, low (mark)", Gauge = VisorHotbarGauge.OfCharge(0.19f), Number = 2f * digit },
                new HotbarState { Name = "charge 1, low (mark, one digit)", Gauge = VisorHotbarGauge.OfCharge(0.01f), Number = digit },
                new HotbarState { Name = "ammo blocks 2 of 2", Gauge = VisorHotbarGauge.OfAmmo(2, 2), Number = digit },
                new HotbarState { Name = "ammo blocks 0 of 9, empty", Gauge = VisorHotbarGauge.OfAmmo(0, 9), Number = digit },
                new HotbarState { Name = "ammo ticks 12 of 12", Gauge = VisorHotbarGauge.OfAmmo(12, 12), Number = 2f * digit },
                new HotbarState { Name = "ammo ticks 999 of 999 with a 999 spare", Gauge = VisorHotbarGauge.OfAmmo(999, 999), Number = 3f * digit, Spare = 999, SpareWidth = 3f * digit },
                new HotbarState { Name = "pull narrowest (no key, 0/1)", Gauge = VisorHotbarGauge.OfPull(0, 1), Word = word, Count = 3f * digit },
                new HotbarState { Name = "pull widest (longest key, 998/999)", Gauge = VisorHotbarGauge.OfPull(998, 999), Word = word, Key = key.Width, KeyMin = key.MinWidth, Count = 7f * digit },
                new HotbarState { Name = "spare 0 alone", Gauge = VisorHotbarGauge.None, Spare = 0, SpareWidth = digit },
                new HotbarState { Name = "spare 999 alone", Gauge = VisorHotbarGauge.None, Spare = 999, SpareWidth = 3f * digit },
            };
        }

        // The frame hotbar over every slot count, 1 to MaxSlots, from the product's own geometry, as boxes (left, top, right, bottom), frame
        // px y down. `structure`: each cell's top corners, each cap's tick top and its tail at HotbarTailSteps pieces. `bars`: per state
        // with every slot set to it, each slot's bar, number and prompt (VisorFrameHotbarBars.Place, the box it grows to, mark included)
        // and spare (PlaceSpare). `hands`: HANDS FULL with the shift its bars give it (HandsShift), once with no bar. The hotbar stands
        // below the panel, so a bar's or a spare's box is its top line: the nearest part.
        private static void HotbarParts(List<(float Left, float Top, float Right, float Bottom)> structure,
            List<(float Left, float Top, float Right, float Bottom)> bars, List<(float Left, float Top, float Right, float Bottom)> hands,
            string onlyState = null, int onlySlots = 0)
        {
            List<HotbarState> states = HotbarStates();
            float handsWidth = VisorFrameHotbarModel.HandsFullText.Length * ImmersiveStyle.DefaultAdvancePerCap * VisorFrameHotbarModel.HandsFullCap;
            for (int slots = 1; slots <= VisorFrameHotbarModel.MaxSlots; slots++)
            {
                if (onlySlots != 0 && slots != onlySlots)
                    continue;
                VisorFrameHotbarModel row = VisorHotbarBarRows.Row(slots, 0, true);
                row.SetHandsWidth(handsWidth);
                for (int i = 0; i < row.Count; i++)
                {
                    row.CellTop(i, out float leftTop, out float rightTop);
                    structure.Add((row.Cell(i).Left, leftTop, row.Cell(i).Left, leftTop));
                    structure.Add((row.Cell(i).Right, rightTop, row.Cell(i).Right, rightTop));
                }

                foreach (VisorFrameCap cap in new[] { row.LeftCap, row.RightCap })
                {
                    structure.Add((cap.X, cap.TickTop, cap.X, cap.TickTop));
                    for (int k = 0; k <= HotbarTailSteps; k++)
                    {
                        VisorFrameLayout.TailPoint(cap, k / (float)HotbarTailSteps, out float x, out float y, out _);
                        structure.Add((x, y, x, y));
                    }
                }

                void Hands(VisorFrameHotbarBars shown)
                {
                    float baseline = row.HandsFullBaseline() + shown.HandsShift(row);
                    hands.Add((VisorFrameLayout.CentreX - handsWidth / 2f, baseline - VisorFrameHotbarModel.HandsFullCap, VisorFrameLayout.CentreX + handsWidth / 2f, baseline));
                }

                Hands(new VisorFrameHotbarBars());
                foreach (HotbarState state in states)
                {
                    if (onlyState != null && state.Name != onlyState)
                        continue;

                    var shown = new VisorFrameHotbarBars();
                    shown.SetMarkDrawn(true);
                    for (int slot = 0; slot < row.Count; slot++)
                    {
                        shown.Set(slot, state.Gauge);
                        shown.SetSpare(slot, state.Spare);
                        shown.SetNumberWidth(slot, state.Number);
                        shown.SetPromptWidths(slot, state.Word, state.Key, state.KeyMin, state.Count);
                    }

                    for (int slot = 0; slot < row.Count; slot++)
                    {
                        if (shown.Place(row, slot, out VisorHotbarBarPlace place))
                        {
                            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue;
                            VisorFrameHotbarBars.Grow(place, ref left, ref top, ref right);
                            bars.Add((left, top, right, top));
                        }

                        if (shown.PlaceSpare(row, slot, out float spareRight, out float baseline, out float slope))
                        {
                            float spareLeft = spareRight - state.SpareWidth, leftBaseline = baseline - slope * state.SpareWidth;
                            bars.Add((spareLeft, Math.Min(baseline, leftBaseline) - VisorFrameHotbarBars.NumberCap, spareRight, Math.Max(baseline, leftBaseline)));
                        }
                    }

                    Hands(shown);
                }
            }
        }

        // The states and slot counts at which the hotbar's bars come nearest the panel `width` units wide grown by `grow` (the bent one, or
        // the flat rect): the three least clearances, one per state, "state at N slots: x px".
        private static string HotbarWorst(float width, float grow, bool bent)
        {
            var worst = new List<(float Clearance, string Where)>();
            foreach (HotbarState state in HotbarStates())
            {
                (float Clearance, string Where) least = (float.MaxValue, null);
                for (int slots = 1; slots <= VisorFrameHotbarModel.MaxSlots; slots++)
                {
                    var bars = new List<(float Left, float Top, float Right, float Bottom)>();
                    HotbarParts(new List<(float, float, float, float)>(), bars, new List<(float, float, float, float)>(), state.Name, slots);
                    float clearance = bent ? BentClearance(width, grow, bars) : FlatClearance(width, grow, bars);
                    if (clearance < least.Clearance)
                        least = (clearance, $"{state.Name} at {slots} slots: {clearance:0.###} px");
                }

                worst.Add(least);
            }

            worst.Sort((a, b) => a.Clearance.CompareTo(b.Clearance));
            return string.Join("; ", worst.GetRange(0, 3).ConvertAll(w => w.Where));
        }

        private static List<(float Left, float Top, float Right, float Bottom)> Boxes(params (float Left, float Top, float Right, float Bottom)[] boxes) =>
            new List<(float Left, float Top, float Right, float Bottom)>(boxes);

        private static (float Left, float Top, float Right, float Bottom) Dot(float x, float y) => (x, y, x, y);

        // The objective card's whole cover box against the flat and the bent panel at `width` units, each pinned (a negative bent number is the
        // overlap the glass adds): the pins hold the card's cover as the product has it. The numbers passed in are B8b typed card pins.
        private static void PinCard(Action<bool, string> assert, float width, float pinnedFlat, float pinnedBent, float pinnedBentGrown)
        {
            List<(float Left, float Top, float Right, float Bottom)> card = Boxes((VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop,
                VisorContractCardTable.CoverRight, VisorContractCardTable.CoverBottom));
            float flat = FlatClearance(width, 0f, card);
            assert(Near(flat, pinnedFlat, 0.1f),
                $"IPM-K1: objective (whole cover box) at {width} units: gap to the flat rect {flat:0.###} (pinned {pinnedFlat}).");
            PinBent(assert, "objective (whole cover box)", width, false, BentClearance(width, 0f, card), pinnedBent,
                BentClearance(width, VisorPlayerMenuWidth.Reach, card), pinnedBentGrown);
        }

        private static void FlatPanelClearances(Action<bool, string> assert)
        {
            const float reach = VisorPlayerMenuWidth.Reach, stock = VisorPlayerMenuWidth.StockWidth;

            // Compass, VisorFrameLayout.cs: StripLeft/StripRight (x), CompassBaseY (the brow line plus TopLineGap), the lowest ink under
            // the baseline (the lower rail's bottom edge, LowerRailGap + LowerRailWidth / 2, below LetterRowTop + LetterCap, a compass
            // letter's), and the clock's text bottom from PlaceClock (TextTop + ClockCap) at a nominal 140 px text. The strip's shear
            // is ignored, so the figure is the strip's bottom edge.
            float under = Math.Max(VisorFrameLayout.LetterRowTop + VisorFrameLayout.LetterCap,
                VisorFrameLayout.LowerRailGap + VisorFrameLayout.LowerRailWidth / 2f);
            float lowest = float.MinValue, lowestX = 0f;
            for (float x = VisorFrameLayout.StripLeft; x <= VisorFrameLayout.StripRight; x += 0.5f)
            {
                float bottom = VisorFrameLayout.CompassBaseY(x) + under;
                if (bottom > lowest)
                {
                    lowest = bottom;
                    lowestX = x;
                }
            }

            VisorFrameClock clock = VisorFrameLayout.PlaceClock(140f);
            float clockX = clock.TextLeft + 70f, clockBottom = clock.TextTop + VisorFrameLayout.ClockCap;
            float Compass(float width, float grow) => Math.Min(Gap(width, lowestX, lowest, grow), Gap(width, clockX, clockBottom, grow));
            Pin(assert, "compass (letters and clock)", true, Compass(Wide, 0f), 45.84f, Compass(Wide, reach), 40.14f);
            Unchanged(assert, "compass (letters and clock)", Compass(Wide, 0f), Compass(stock, 0f));
            var compass = Boxes(Dot(lowestX, lowest), Dot(clockX, clockBottom));
            PinBent(assert, "compass (letters and clock)", Wide, false, BentClearance(Wide, 0f, compass), 47.56f, BentClearance(Wide, reach, compass), 41.86f);

            // Objective, Tables/VisorContractCardTable.cs: the lowest a card line sits, the fourth (MaxLines) one row pitch under three
            // rows, at TextLeft, the nearest point of its text (the line rises to the right). Descenders (about 4 px) are not a constant.
            float beltX = VisorContractCardTable.TextLeft;
            float slope = (VisorContractCardTable.LineRightY - VisorContractCardTable.LineLeftY) / (VisorContractCardTable.LineRightX - VisorContractCardTable.LineLeftX);
            float beltY = VisorContractCardTable.LineLeftY + slope * (beltX - VisorContractCardTable.LineLeftX) + VisorContractCardTable.RowFirstBelow
                + (VisorContractCardTable.MaxLines - 1) * VisorContractCardTable.RowPitch;
            // The card's numbers below (B8b typed card pins) are computed from VisorContractCardTable and the product's bend map; only the
            // expected clearances are typed. A negative bent one is how deep the panel stands over the point.
            // The belt point and the cover box moved with the card's rows (#1954), measured on the merged head.
            // B8b typed card pin
            Pin(assert, "objective (belt baseline)", false, Gap(Wide, beltX, beltY, 0f), 47.00f, Gap(Wide, beltX, beltY, reach), 40.79f);
            var belt = Boxes(Dot(beltX, beltY));
            // B8b typed card pin
            PinBent(assert, "objective (belt baseline)", Wide, false, BentClearance(Wide, 0f, belt), 7.05f, BentClearance(Wide, reach, belt), 1.35f);

            // The same card's cover box (CoverLeft, CoverBottom): the box its light covers, with descenders and a 14.5 px halo. The panel's
            // corner reaches past it, so the gap is the one down to the panel's top.
            // B8b typed card pin
            Pin(assert, "objective (cover box)", false, Gap(Wide, VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverBottom, 0f), 27.36f,
                Gap(Wide, VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverBottom, reach), 21.66f);
            var cover = Boxes(Dot(VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverBottom));
            // B8b typed card pin
            PinBent(assert, "objective (cover box)", Wide, false, BentClearance(Wide, 0f, cover), -22.51f, BentClearance(Wide, reach, cover), -28.20f);

            // The whole box, at the width the rule gives on the authored frame and at the widest it allows: the card is the surface the
            // bent panel reaches at Menu Scale 1; the overlap is the depth the panel stands over its cover box (B8b typed card pins).
            PinCard(assert, Wide, 27.36f, -23.78f, -29.48f);
            PinCard(assert, (float)Math.Floor(VisorPlayerMenuWidth.WidestWidth / VisorPlayerMenuWidth.Quantum) * VisorPlayerMenuWidth.Quantum,
                27.36f, -27.99f, -33.69f);

            // Vitals, VisorVitalsTexts.cs: the box every vitals item may draw in (CoverRight, CoverBottom: the icon's edge and the weight's
            // baseline, edge reach and feather included): a lower bound for health, stamina, weight and the HP text.
            float vitals = Gap(Wide, VisorVitalsTexts.CoverRight, VisorVitalsTexts.CoverBottom, 0f);
            Pin(assert, "vitals (cover box)", true, vitals, 127.01f, Gap(Wide, VisorVitalsTexts.CoverRight, VisorVitalsTexts.CoverBottom, reach), 121.31f);
            Unchanged(assert, "vitals (cover box)", vitals, Gap(stock, VisorVitalsTexts.CoverRight, VisorVitalsTexts.CoverBottom, 0f));
            var vitalsBox = Boxes(Dot(VisorVitalsTexts.CoverRight, VisorVitalsTexts.CoverBottom));
            PinBent(assert, "vitals (cover box)", Wide, false, BentClearance(Wide, 0f, vitalsBox), 78.77f, BentClearance(Wide, reach, vitalsBox), 73.10f);

            // Control tips: the width rule's own cover (VisorPlayerMenuWidth.TipsCover, VisorTipColumn.Bounds of the widest rows with
            // every label and key at the table's most) keeps the side floor, and its left edge is the widest the table allows. The same
            // rows measured by the monospace stand-in stand inside it.
            VisorPlayerMenuWidth.Side tips = VisorPlayerMenuWidth.TipsCover();
            Pin(assert, "control tips (widest cover)", false, BoxGap(Wide, tips.Left, tips.Top, tips.Right, tips.Bottom, 0f), 13.71f,
                BoxGap(Wide, tips.Left, tips.Top, tips.Right, tips.Bottom, reach), 8.01f);
            var tipsBox = Boxes((tips.Left, tips.Top, tips.Right, tips.Bottom));
            PinBent(assert, "control tips (widest cover)", Wide, false, BentClearance(Wide, 0f, tipsBox), 13.71f, BentClearance(Wide, reach, tipsBox), 8.01f);
            float widestLeft = VisorTipsTable.RightEdge - VisorTipsTable.KeyTextMaxWidth - VisorTipsTable.KeyPadding - VisorTipsTable.LabelGap
                - VisorTipsTable.LabelMaxWidth - VisorTipsTable.CoverMargin;
            var column = new VisorTipColumn();
            column.Set(VisorPlayerMenuWidth.WidestTips(), 0, VisorTipsTable.MaxRows, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
            column.Bounds(out float monoLeft, out float monoTop, out float monoRight, out float monoBottom);
            assert(Near(tips.Left, widestLeft, 1e-3f) && monoLeft >= tips.Left && monoTop >= tips.Top && monoRight <= tips.Right + 1e-3f
                && monoBottom <= tips.Bottom + 1e-3f,
                $"IPM-K1: the tips' widest cover must reach the table's widest row, left edge {widestLeft:0.###} (RightEdge - KeyTextMaxWidth - KeyPadding - "
                + $"LabelGap - LabelMaxWidth - CoverMargin; got {tips.Left:0.###}), and hold the stand-in's box ({monoLeft:0.###}, {monoTop:0.###}, "
                + $"{monoRight:0.###}, {monoBottom:0.###} in {tips.Left:0.###}, {tips.Top:0.###}, {tips.Right:0.###}, {tips.Bottom:0.###}; left "
                + $"{monoLeft - tips.Left:0.###} px inside).");

            // Radar, Tables/VisorRadarTable.cs: Left, Top, Right and Bottom grown by CoverMargin.
            float radarLeft = VisorRadarTable.Left - VisorRadarTable.CoverMargin, radarTop = VisorRadarTable.Top - VisorRadarTable.CoverMargin;
            float radarRight = VisorRadarTable.Right + VisorRadarTable.CoverMargin, radarBottom = VisorRadarTable.Bottom + VisorRadarTable.CoverMargin;
            Pin(assert, "radar (cover box)", false, BoxGap(Wide, radarLeft, radarTop, radarRight, radarBottom, 0f), 74.29f,
                BoxGap(Wide, radarLeft, radarTop, radarRight, radarBottom, reach), 68.59f);
            var radarBox = Boxes((radarLeft, radarTop, radarRight, radarBottom));
            PinBent(assert, "radar (cover box)", Wide, false, BentClearance(Wide, 0f, radarBox), 74.29f, BentClearance(Wide, reach, radarBox), 68.59f);

            // Hotbar, from the product's own parts over 1 to VisorFrameHotbarModel.MaxSlots slots (HotbarParts): the cells' top corners, each
            // cap's tick top and its tail at the renderer's 12 pieces; every bar, number, prompt and spare in each state the bars draw; HANDS
            // FULL with the shift its bars give it. The cells, caps and HANDS FULL must stay clear of the bent panel; the bars' widest
            // PULL prompt does not, and its overlap is pinned (the open menu may cover a HUD piece at its corners).
            var structure = new List<(float Left, float Top, float Right, float Bottom)>();
            var bars = new List<(float Left, float Top, float Right, float Bottom)>();
            var hands = new List<(float Left, float Top, float Right, float Bottom)>();
            HotbarParts(structure, bars, hands);
            float cellGap = FlatClearance(Wide, 0f, structure), stockCellGap = FlatClearance(stock, 0f, structure);
            float handsGap = FlatClearance(Wide, 0f, hands), stockHandsGap = FlatClearance(stock, 0f, hands);
            float barsGap = FlatClearance(Wide, 0f, bars), stockBarsGap = FlatClearance(stock, 0f, bars);
            Pin(assert, "hotbar (cells and caps)", true, cellGap, 82.82f, FlatClearance(Wide, reach, structure), 77.12f);
            Pin(assert, "hotbar (HANDS FULL top)", true, handsGap, 45.82f, FlatClearance(Wide, reach, hands), 40.12f);
            float barsGrown = FlatClearance(Wide, reach, bars);
            assert(Near(barsGap, 6.85f, 0.1f) && Near(barsGrown, 1.15f, 0.1f),
                $"IPM-K1: hotbar (bars, numbers, prompts and spares in every state) at {Wide} units: gap to the rect {barsGap:0.###} (pinned 6.85) and to the rect grown "
                + $"by {reach} {barsGrown:0.###} (pinned 1.15); nearest: {HotbarWorst(Wide, 0f, false)}.");
            Unchanged(assert, "hotbar (cells and caps)", cellGap, stockCellGap);
            Unchanged(assert, "hotbar (HANDS FULL top)", handsGap, stockHandsGap);
            Unchanged(assert, "hotbar (bars, numbers, prompts and spares in every state)", barsGap, stockBarsGap);
            PinBent(assert, "hotbar (cells and caps)", Wide, true, BentClearance(Wide, 0f, structure), 83.16f, BentClearance(Wide, reach, structure), 77.46f);
            PinBent(assert, "hotbar (HANDS FULL top)", Wide, true, BentClearance(Wide, 0f, hands), 41.72f, BentClearance(Wide, reach, hands), 36.04f);
            PinBent(assert, "hotbar (bars, numbers, prompts and spares in every state)", Wide, false, BentClearance(Wide, 0f, bars), -10.45f,
                BentClearance(Wide, reach, bars), -16.16f, "; nearest: " + HotbarWorst(Wide, 0f, true));
        }

        // ------------------------------------------------------------------------------------------------------ IPM-A1

        private enum Bind
        {
            Image,
            Picture,
            Text,
            Container,
        }

        // Every bind point of the live menu (the contract table's rows with a non-empty sets column, export upgrades-main-1f3cc14f,
        // unchanged on Upgrades origin/main b5175faf) as the walk meets it: its name and its parent's name at runtime (a prefab root as
        // the menu instantiates or renames it, a template row by its first clone's name) and what it carries; repeats dropped.
        private static readonly (string Name, string Parent, Bind Kind)[] BindPoints =
        {
            // PlayerMenuShell
            ("Y4NGZMenu", null, Bind.Container),
            ("Overlay", "Y4NGZMenu", Bind.Image),
            ("Panel", "Y4NGZMenu", Bind.Image),
            ("Header", "Panel", Bind.Image),
            ("BorderFrame", "Header", Bind.Image),
            ("EmployeeFileCell", "Header", Bind.Image),
            ("RoundedBorder", "EmployeeFileCell", Bind.Image),
            ("FileTitle", "EmployeeFileCell", Bind.Text),
            ("RoundedBorder", "KeyboardFocusRing", Bind.Image),
            ("RankCell", "Header", Bind.Image),
            ("RoundedBorder", "RankCell", Bind.Image),
            ("RankName", "RankCell", Bind.Text),
            ("ProgBg", "RankCell", Bind.Image),
            ("ProgFill", "ProgBg", Bind.Image),
            ("RankXp", "RankCell", Bind.Text),
            ("BankCell", "Header", Bind.Image),
            ("RoundedBorder", "BankCell", Bind.Image),
            ("Currency", "BankCell", Bind.Text),
            ("PlayerName", "BankCell", Bind.Text),
            ("ThemeButton", "Panel", Bind.Image),
            ("Brush", "PaintbrushGlyph", Bind.Image),
            ("CloseBtn", "Panel", Bind.Image),
            ("Label", "CloseBtn", Bind.Text),
            ("BodyShell", "Panel", Bind.Image),
            ("Gutter_Left", "Scanlines", Bind.Image),
            ("Gutter_Right", "Scanlines", Bind.Image),
            ("Gutter_Top", "Scanlines", Bind.Image),
            ("Gutter_Bottom", "Scanlines", Bind.Image),
            ("Gutter_Footer", "Scanlines", Bind.Image),
            ("Gutter_Rail", "Scanlines", Bind.Image),
            ("Gutter_Inspector", "Scanlines", Bind.Image),
            ("BorderFrame", "BodyShell", Bind.Image),
            ("ModeRail", "BodyShell", Bind.Image),
            ("RoundedBorder", "ModeRail", Bind.Image),
            ("EmployeeFileView", "BodyShell", Bind.Image),
            ("ListView", "BodyShell", Bind.Image),
            ("TreeArea", "ListView", Bind.Container),
            ("TabStrip", "TreeArea", Bind.Image),
            ("TreeGlass", "TreeArea", Bind.Image),
            ("RowPlates", "TreeArea", Bind.Container),
            ("RowPlate_1", "RowPlates", Bind.Container),
            ("Plate", "RowPlate_1", Bind.Image),
            ("Frame", "RowPlate_1", Bind.Image),
            ("Open", "RowPlate_1", Bind.Container),
            ("Price", "Open", Bind.Text),
            ("Unit", "Open", Bind.Text),
            ("Locked", "RowPlate_1", Bind.Container),
            ("Price", "Locked", Bind.Text),
            ("Unit", "Locked", Bind.Text),
            ("LockGlyph", "Locked", Bind.Image),
            ("HaveGate", "Locked", Bind.Text),
            ("RowPlate_2", "RowPlates", Bind.Container),
            ("Plate", "RowPlate_2", Bind.Image),
            ("Frame", "RowPlate_2", Bind.Image),
            ("Open", "RowPlate_2", Bind.Container),
            ("Locked", "RowPlate_2", Bind.Container),
            ("RowPlate_3", "RowPlates", Bind.Container),
            ("Plate", "RowPlate_3", Bind.Image),
            ("Frame", "RowPlate_3", Bind.Image),
            ("Open", "RowPlate_3", Bind.Container),
            ("Locked", "RowPlate_3", Bind.Container),
            ("RowPlate_4", "RowPlates", Bind.Container),
            ("Plate", "RowPlate_4", Bind.Image),
            ("Frame", "RowPlate_4", Bind.Image),
            ("Open", "RowPlate_4", Bind.Container),
            ("Locked", "RowPlate_4", Bind.Container),
            ("LinesDim", "TreeArea", Bind.Container),
            ("Line_1", "LinesDim", Bind.Image),
            ("LinesLit", "TreeArea", Bind.Container),
            ("Line_1", "LinesLit", Bind.Image),
            ("Nodes", "TreeArea", Bind.Container),
            ("FocusTag", "TreeArea", Bind.Container),
            ("Plate", "FocusTag", Bind.Image),
            ("Frame", "FocusTag", Bind.Image),
            ("Label", "FocusTag", Bind.Text),
            ("GeneralHeading", "TreeArea", Bind.Text),
            ("TreeTabs", "ListView", Bind.Container),
            ("UpgradesPage", "ListView", Bind.Container),
            ("HeadingStrip", "UpgradesPage", Bind.Image),
            ("HeadingText", "UpgradesPage", Bind.Text),
            ("Viewport", "UpgradesPage", Bind.Image),
            ("Content", "Viewport", Bind.Container),
            ("ScrollTrack", "UpgradesPage", Bind.Image),
            ("ScrollHandle", "ScrollTrack", Bind.Image),
            ("DetailView", "BodyShell", Bind.Image),
            ("TradeView", "BodyShell", Bind.Image),
            ("TradeScroll", "TradeView", Bind.Image),
            ("VScrollbar", "TradeScroll", Bind.Image),
            ("Handle", "SlidingArea", Bind.Image),
            ("PlayerLevelView", "BodyShell", Bind.Image),
            ("CosmeticFilters", "PlayerLevelView", Bind.Container),
            ("CosScroll", "CosContentArea", Bind.Image),
            ("CardGrid", "Content", Bind.Container),
            ("VScrollbar", "CosScroll", Bind.Image),
            ("FooterBand", "BodyShell", Bind.Image),
            ("RoundedBorder", "FooterBand", Bind.Image),
            ("Hint", "FooterBand", Bind.Text),
            ("PopupLayer", "Panel", Bind.Container),
            // RailItem
            ("Mode_UPGRADES", "ModeRail", Bind.Image),
            ("BorderFrame", "Mode_UPGRADES", Bind.Image),
            ("Label", "ModeContent", Bind.Text),
            ("ModeIcon", "ModeContent", Bind.Image),
            // TreeTab
            ("TreeTab_Combat", "TreeTabs", Bind.Image),
            ("RoundedBorder", "TreeTab_Combat", Bind.Image),
            ("Label", "TreeTab_Combat", Bind.Text),
            ("TreeTabActiveUnderline", "TreeTab_Combat", Bind.Image),
            // TreeNodeLarge
            ("TreeNode_pallbearer", "Nodes", Bind.Image),
            ("Plate", "TreeNode_pallbearer", Bind.Image),
            ("Frame", "TreeNode_pallbearer", Bind.Image),
            ("Icon", "TreeNode_pallbearer", Bind.Picture),
            ("NameLine1", "TreeNode_pallbearer", Bind.Text),
            ("NameLine2", "TreeNode_pallbearer", Bind.Text),
            ("Pips", "TreeNode_pallbearer", Bind.Container),
            ("Pip_1", "Pips", Bind.Image),
            ("Pip_2", "Pips", Bind.Image),
            ("Pip_3", "Pips", Bind.Image),
            ("Pip_4", "Pips", Bind.Image),
            ("Pip_5", "Pips", Bind.Image),
            ("Pip_6", "Pips", Bind.Image),
            ("Check", "TreeNode_pallbearer", Bind.Image),
            ("Chip", "TreeNode_pallbearer", Bind.Text),
            ("Lock", "TreeNode_pallbearer", Bind.Image),
            ("Link", "TreeNode_pallbearer", Bind.Image),
            ("KeyboardFocusRing", "TreeNode_pallbearer", Bind.Container),
            ("PurchaseFlash", "TreeNode_pallbearer", Bind.Image),
            // TreeNodeSmall
            ("TreeNode_ironlung", "Nodes", Bind.Image),
            ("Plate", "TreeNode_ironlung", Bind.Image),
            ("Frame", "TreeNode_ironlung", Bind.Image),
            ("Icon", "TreeNode_ironlung", Bind.Picture),
            ("Pips", "TreeNode_ironlung", Bind.Container),
            ("Badge", "TreeNode_ironlung", Bind.Container),
            ("BadgePlate", "Badge", Bind.Image),
            ("BadgeFrame", "Badge", Bind.Image),
            ("BadgePrice", "Badge", Bind.Text),
            ("BadgeCheck", "Badge", Bind.Image),
            ("BadgeLock", "Badge", Bind.Image),
            ("Link", "TreeNode_ironlung", Bind.Image),
            ("KeyboardFocusRing", "TreeNode_ironlung", Bind.Container),
            ("PurchaseFlash", "TreeNode_ironlung", Bind.Image),
            // ListRow
            ("Row_pallbearer", "Content", Bind.Image),
            ("RowDepth", "Row_pallbearer", Bind.Image),
            ("RowSelectedFill", "Row_pallbearer", Bind.Image),
            ("RowSelectedRail", "Row_pallbearer", Bind.Image),
            ("RowSelectedOutline", "Row_pallbearer", Bind.Image),
            ("Name", "Row_pallbearer", Bind.Text),
            ("ProgressPips", "Row_pallbearer", Bind.Container),
            ("Pip_0", "ProgressPips", Bind.Image),
            ("Pip_1", "ProgressPips", Bind.Image),
            ("Pip_2", "ProgressPips", Bind.Image),
            ("Pip_3", "ProgressPips", Bind.Image),
            ("Pip_4", "ProgressPips", Bind.Image),
            ("Pip_5", "ProgressPips", Bind.Image),
            ("Pip_6", "ProgressPips", Bind.Image),
            ("Pip_7", "ProgressPips", Bind.Image),
            ("Right", "Row_pallbearer", Bind.Text),
            ("SendBtn", "Row_pallbearer", Bind.Image),
            ("Label", "SendBtn", Bind.Text),
            ("PurchaseFlash", "Row_pallbearer", Bind.Image),
            // GroupHeader
            ("EmoteTier_COMMON", "Content", Bind.Image),
            ("TierAccent", "EmoteTier_COMMON", Bind.Image),
            ("TierDepth", "EmoteTier_COMMON", Bind.Image),
            ("TierLabel", "EmoteTier_COMMON", Bind.Text),
            ("TierCount", "EmoteTier_COMMON", Bind.Text),
            // CosmeticCard
            ("CosCard_hat", "CardGrid", Bind.Image),
            ("BorderFrame", "CosCard_hat", Bind.Image),
            ("IconPane", "CosCard_hat", Bind.Image),
            ("Icon", "IconPane", Bind.Picture),
            ("NoIcon", "IconPane", Bind.Text),
            ("Name", "CosCard_hat", Bind.Text),
            ("Status", "CosCard_hat", Bind.Text),
            ("PurchaseFlash", "CosCard_hat", Bind.Image),
            // InspectorPanel
            ("PlayerPreview", "InspectorPanel(Clone)", Bind.Image),
            ("PreviewSurface", "PlayerPreview", Bind.Image),
            ("PlayerPreviewTexture", "PreviewSurface", Bind.Picture),
            ("PreviewOffline", "PreviewSurface", Bind.Text),
            ("NameHdr", "InspectorPanel(Clone)", Bind.Image),
            ("NameAccent", "NameHdr", Bind.Image),
            ("Name", "NameHdr", Bind.Text),
            ("RankStatus", "InspectorPanel(Clone)", Bind.Text),
            ("StatusBand", "InspectorPanel(Clone)", Bind.Image),
            ("MetricLine", "StatusBand", Bind.Text),
            ("InspectorMessage", "InspectorPanel(Clone)", Bind.Text),
            ("DescScroll", "InspectorPanel(Clone)", Bind.Image),
            ("SummaryHeader", "Content", Bind.Text),
            ("Summary", "Content", Bind.Text),
            ("RequiresBlock", "Content", Bind.Container),
            ("RequiresHeading", "RequiresBlock", Bind.Text),
            ("RequiresRow_1", "RequiresBlock", Bind.Container),
            ("Diamond", "RequiresRow_1", Bind.Image),
            ("Name", "RequiresRow_1", Bind.Text),
            ("State", "RequiresRow_1", Bind.Text),
            ("Stats", "Content", Bind.Text),
            ("AbilityStatus", "Content", Bind.Text),
            ("AbilityControls", "Content", Bind.Text),
            ("Desc", "Content", Bind.Text),
            ("Lore", "Content", Bind.Text),
            ("DescriptionFootnote", "Content", Bind.Text),
            ("LevelsHeader", "Content", Bind.Text),
            ("LevelRows", "Content", Bind.Container),
            ("LevelRow_1", "LevelRows", Bind.Image),
            ("LevelRowAccent", "LevelRow_1", Bind.Image),
            ("LevelDiamond_1", "LevelRow_1", Bind.Image),
            ("LevelDiamondNumber", "LevelDiamond_1", Bind.Text),
            ("LevelCost", "LevelRow_1", Bind.Text),
            ("LevelEffect", "LevelRow_1", Bind.Text),
            ("VScrollbar", "DescScroll", Bind.Image),
            ("EmployeeFileScroll", "InspectorPanel(Clone)", Bind.Image),
            ("CollectionPanel", "Content", Bind.Image),
            ("BorderFrame", "CollectionPanel", Bind.Image),
            ("CollectionTitle", "CollectionHead", Bind.Text),
            ("CollectionTotal", "CollectionHead", Bind.Text),
            ("CollectionRow_1", "CollectionPanel", Bind.Container),
            ("Label", "CollectionRow_1", Bind.Text),
            ("Count", "CollectionRow_1", Bind.Text),
            ("CollectionBar", "CollectionRow_1", Bind.Image),
            ("CollectionFill", "CollectionBar", Bind.Image),
            ("AmmunitionPanel", "Content", Bind.Image),
            ("BorderFrame", "AmmunitionPanel", Bind.Image),
            ("AmmunitionTitle", "AmmunitionPanel", Bind.Text),
            ("AmmoSummaryRow_1", "AmmunitionPanel", Bind.Container),
            ("Bullet", "AmmoSummaryRow_1", Bind.Image),
            ("Label", "AmmoSummaryRow_1", Bind.Text),
            ("Amount", "AmmoSummaryRow_1", Bind.Text),
            ("VScrollbar", "EmployeeFileScroll", Bind.Image),
            ("PurchaseBtn", "InspectorPanel(Clone)", Bind.Image),
            ("RoundedBorder", "PurchaseBtn", Bind.Image),
            ("Label", "PurchaseBtn", Bind.Text),
            ("PurchaseNotice", "InspectorPanel(Clone)", Bind.Text),
            // EmployeeFile
            ("PerformanceHeader", "EmployeeFile(Clone)", Bind.Image),
            ("BorderFrame", "PerformanceHeader", Bind.Image),
            ("PerformanceTitle", "PerformanceHeader", Bind.Text),
            ("PerformanceRoundSummary", "PerformanceHeader", Bind.Text),
            ("PerformanceScroll", "EmployeeFile(Clone)", Bind.Image),
            ("RecordSection_1", "Content", Bind.Image),
            ("Chevron", "RecordSection_1", Bind.Container),
            ("Base", "Chevron", Bind.Image),
            ("Side", "Chevron", Bind.Image),
            ("Label", "RecordSection_1", Bind.Text),
            ("StatCount", "RecordSection_1", Bind.Text),
            ("Underline", "RecordSection_1", Bind.Image),
            ("PerformanceRow_1", "Content", Bind.Image),
            ("RecordRail", "PerformanceRow_1", Bind.Image),
            ("IconPane", "PerformanceRow_1", Bind.Image),
            ("Label", "PerformanceRow_1", Bind.Text),
            ("Context", "PerformanceRow_1", Bind.Text),
            ("Value", "PerformanceRow_1", Bind.Text),
            ("Leader", "PerformanceRow_1", Bind.Text),
            ("VScrollbar", "PerformanceScroll", Bind.Image),
            // Popup
            ("Popup(Clone)", "PopupLayer", Bind.Container),
            ("Dismiss", "Popup(Clone)", Bind.Image),
            ("Card", "Popup(Clone)", Bind.Image),
            ("BorderFrame", "Card", Bind.Image),
            ("AccentBar", "Card", Bind.Image),
            ("Title", "Card", Bind.Text),
            ("Body", "Card", Bind.Text),
            ("Buttons", "Card", Bind.Container),
            ("OkBtn", "Buttons", Bind.Image),
            ("Label", "OkBtn", Bind.Text),
            // Tooltip
            ("Tooltip(Clone)", "PopupLayer", Bind.Image),
            ("BorderFrame", "Tooltip(Clone)", Bind.Image),
            ("Title", "Tooltip(Clone)", Bind.Text),
            ("Body", "Tooltip(Clone)", Bind.Text),
            // ThemePicker
            ("ThemeDismiss", "ThemePicker(Clone)", Bind.Image),
            ("ThemeDropdown", "ThemePicker(Clone)", Bind.Image),
            ("BorderFrame", "ThemeDropdown", Bind.Image),
            ("ThemeCaption", "ThemeDropdown", Bind.Text),
            ("ThemeRow_1", "ThemeDropdown", Bind.Image),
            ("BorderFrame", "ThemeRow_1", Bind.Image),
            ("Swatch", "ThemeRow_1", Bind.Image),
            ("Label", "ThemeRow_1", Bind.Text),
            ("ThemeCurrent", "ThemeRow_1", Bind.Image),
        };

        // The Employee File performance row's picture and the marker standing in for it: decided under a record row, listed nowhere.
        private static readonly (string Name, string Parent, Bind Kind)[] RecordBindPoints =
        {
            ("Icon", "IconPane", Bind.Picture),
            ("IconMarker", "IconPane", Bind.Text),
        };

        private static void EveryBindPointIsDecidedOrStockOnPurpose(Action<bool, string> assert)
        {
            var failures = new List<string>();
            CheckBindPoints(BindPoints, false, failures);
            CheckBindPoints(RecordBindPoints, true, failures);
            foreach (string entry in VisorPlayerMenuLook.StockOnPurpose)
            {
                if (!Array.Exists(BindPoints, point => NamesBindPoint(entry, point.Name, point.Parent))
                    && !Array.Exists(RecordBindPoints, point => NamesBindPoint(entry, point.Name, point.Parent)))
                {
                    failures.Add($"{entry}: names no bind point");
                }
            }

            assert(failures.Count == 0,
                $"IPM-A1: each of the live menu's {BindPoints.Length + RecordBindPoints.Length} bind points must take a decision or be stock on purpose, never both, "
                + "and every stock-on-purpose entry must name one: " + string.Join("; ", failures));
        }

        private static void CheckBindPoints((string Name, string Parent, Bind Kind)[] points, bool recordRow, List<string> failures)
        {
            var state = new VisorMenuState { RecordRow = recordRow };
            foreach ((string name, string parent, Bind kind) in points)
            {
                bool decided;
                if (kind == Bind.Text)
                {
                    decided = Inks(VisorPlayerMenuLook.Text(VisorPlayerMenuLook.TextRole(name, parent), name, parent, state).Ink);
                }
                else
                {
                    VisorMenuPartLook look = VisorPlayerMenuLook.Of(name, parent, state);
                    // A container has no graphic to ink: only the strokes the attachment adds decide it.
                    decided = (kind != Bind.Container && Inks(look.Image))
                        || Inks(look.Outline) || Inks(look.Rule) || Inks(look.Bracket) || Inks(look.Bar);
                }

                bool stock = VisorPlayerMenuLook.IsStockOnPurpose(name, parent, recordRow);
                if (decided == stock)
                    failures.Add($"{parent ?? "-"}/{name} ({kind}{(recordRow ? ", record row" : string.Empty)}): {(decided ? "decided and stock on purpose" : "neither decided nor stock on purpose")}");
            }
        }

        // -------------------------------------------------------------------------------------------------- IPM-I1

        private static void RecordRowPicturesTakeFrameInk(Action<bool, string> assert)
        {
            var frame = new VisorMenuInk(VisorMenuInkKind.Frame, 0.75f);
            var stockInk = new VisorMenuInk(VisorMenuInkKind.Stock, 1f);
            var record = new VisorMenuState { RecordRow = true };
            var recordLocked = new VisorMenuState { RecordRow = true, Locked = true, Complete = true, CannotAfford = true };
            var other = default(VisorMenuState);

            // A performance row's icon and marker are Frame 0.75 at every state.
            bool icon = VisorPlayerMenuLook.Of("Icon", "IconPane", record).Image.Equals(frame)
                && VisorPlayerMenuLook.Of("Icon", "IconPane", recordLocked).Image.Equals(frame);
            PlayerMenuText markerRole = VisorPlayerMenuLook.TextRole("IconMarker", "IconPane");
            bool marker = VisorPlayerMenuLook.Text(markerRole, "IconMarker", "IconPane", record).Ink.Equals(frame)
                && VisorPlayerMenuLook.Text(markerRole, "IconMarker", "IconPane", recordLocked).Ink.Equals(frame);
            assert(icon && marker,
                $"IPM-I1: a performance row's icon and marker must take Frame 0.75 (icon={icon}, marker={marker}).");

            // A cosmetic or collection card's thumbnail, and any other picture under a record row, stay stock.
            bool thumbnail = VisorPlayerMenuLook.Of("Icon", "IconPane", other).Image.Equals(stockInk)
                && VisorPlayerMenuLook.IsStockOnPurpose("Icon", "IconPane")
                && VisorPlayerMenuLook.Text(markerRole, "IconMarker", "IconPane", other).Ink.Equals(stockInk);
            bool elsewhere = VisorPlayerMenuLook.Of("Icon", "Elsewhere", record).Image.Equals(stockInk)
                && !VisorPlayerMenuLook.IsStockOnPurpose("Icon", "IconPane", recordRow: true);
            assert(thumbnail && elsewhere,
                $"IPM-I1: a cosmetic card's thumbnail stays stock and listed, a picture outside the performance icon pane is untouched (thumbnail={thumbnail}, elsewhere={elsewhere}).");
        }

        private static bool Inks(in VisorMenuInk ink) => ink.Kind != VisorMenuInkKind.None && ink.Kind != VisorMenuInkKind.Stock;

        // One stock-on-purpose entry read apart from the look: parent/name, * for any parent, a trailing _ for a name prefix.
        private static bool NamesBindPoint(string entry, string name, string parent)
        {
            int slash = entry.IndexOf('/');
            string entryParent = entry.Substring(0, slash);
            string entryName = entry.Substring(slash + 1);
            return (entryParent == "*" || entryParent == parent)
                && (entryName.EndsWith("_", StringComparison.Ordinal) ? name.StartsWith(entryName, StringComparison.Ordinal) : name == entryName);
        }
    }
}
