// Engine-free contract (#1523): linked by tests and copied into the Unity authoring project
// beside asset-pipeline/UiThemesBuild.cs. Keep this file standalone and C# 9 compatible.
using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The shared bind-point, component and Animator rules for HUD prefabs (#1523).</summary>
    public static class HudPrefabContract
    {
        public const string Vitals = "Vitals";
        public const string Hotbar = "Hotbar";
        public const string Clock = "Clock";
        public const string FontPrefix = "IBMPlexMono";
        public const string FillRadial360 = "Radial360";
        public const string FillHorizontal = "Horizontal";
        public const string FillVertical = "Vertical";
        public const string Scan = "Scan";
        public const string Notifications = "Notifications";
        public const string ControlTips = "ControlTips";
        public const string ContractCard = "ContractCard";
        public const string Chat = "Chat";
        public const string RoundEnd = "RoundEnd";
        public const string QuotaBanners = "QuotaBanners";
        public const string DeskSale = "DeskSale";
        public const string PlanetCard = "PlanetCard";
        public const string Loading = "Loading";
        public const string PickupRows = "PickupRows";
        public const string DeathScreen = "DeathScreen";

        /// <summary>Authored Image.fillOrigin for a Horizontal fill that grows from the left (Image.OriginHorizontal.Left) (#1523).</summary>
        public const int FillOriginLeft = 0;

        /// <summary>Authored Image.fillOrigin for a Vertical fill that rises from the bottom (Image.OriginVertical.Bottom) (#1523 wave 1).</summary>
        public const int FillOriginBottom = 0;

        /// <summary>Canonical prefab keys in validation order.</summary>
        public static IReadOnlyList<string> Keys => KeyNames;

        /// <summary>
        /// The only namespaces a component's runtime type may come from, matched exactly: a type's namespace is
        /// its full name before the last '.', so a type without one is never allowed.
        /// </summary>
        public static IReadOnlyList<string> AllowedNamespaces => NamespaceNames;

        /// <summary>Exact child paths in the Vitals prefab (#1523).</summary>
        public static class VitalsPath
        {
            public const string Ring = "Ring";
            public const string Silhouette = "Silhouette";
            public const string SilhouetteFill = "SilhouetteFill";
            public const string HpText = "HpText";
            public const string HpTick = "HpTick";
            public const string WeightText = "WeightText";
            public const string Battery = "Battery";
            public const string BatteryMeter = "Battery/Meter";
            public const string BatteryPct = "Battery/Pct";
            public const string Utility = "Utility";
            public const string UtilityIcon = "Utility/Icon";

            /// <summary>Optional: the hit flash the root Animator's SmallHit and CriticalHit triggers play; the mod never writes it.</summary>
            public const string HitFlash = "HitFlash";

            /// <summary>Optional: the push-to-talk mark beside the ring, shown while vanilla shows its PTTIcon.</summary>
            public const string Mic = "Mic";
        }

        /// <summary>Exact slot and child paths in the Hotbar prefab (#1523).</summary>
        public static class HotbarPath
        {
            public const int SlotCount = 8;
            public const string HandsFull = "HandsFull";
            public const string Frame = "Frame";
            public const string Selected = "Selected";
            public const string Index = "Index";
            public const string Icon = "Icon";

            /// <summary>The root path of an authored slot, from Slot0 through Slot7.</summary>
            public static string Slot(int index) => "Slot" + index;

            /// <summary>The path of a named child in an authored slot.</summary>
            public static string SlotChild(int index, string child) => "Slot" + index + "/" + child;
        }

        /// <summary>Exact child paths in the Clock prefab (#1523).</summary>
        public static class ClockPath
        {
            public const string Container = "Container";
            public const string Compass = "Container/Compass";
            public const string CompassTape = "Container/Compass/Tape";
            public const string Time = "Container/Time";
            public const string ShipLeaving = "Container/ShipLeaving";
        }

        /// <summary>Exact node paths in the Scan prefab (#1523).</summary>
        public static class ScanPath
        {
            public const int NodeCount = 16;
            public const int PinCount = 4;
            public const int BarcodeCount = 8;
            public const string Box = "Box";
            public const string Threat = "Box/Threat";
            public const string Tag = "Tag";
            public const string Name = "Tag/Name";
            public const string Sub = "Tag/Sub";
            public const string Tick = "Tag/Tick";
            public const string Barcode = "Barcode";
            public const string Corners = "Corners";
            public const string Dot = "Dot";
            public const string Chevron = "Chevron";
            public const string Total = "Total";
            public const string RuleUpper = "Total/RuleUpper";
            public const string RuleLower = "Total/RuleLower";

            /// <summary>The pooled root path of a node, from Node0 through Node15.</summary>
            public static string Node(int index) => "Node" + index;

            /// <summary>The pooled root path of a pinned-node marker, from Pin0 through Pin3.</summary>
            public static string Pin(int index) => "Pins/Pin" + index;

            /// <summary>The path of a barcode pattern's image, from Barcode0 through Barcode7.</summary>
            public static string BarcodeSprite(int index) => "Sprites/Barcode" + index;
        }

        /// <summary>Exact lane and card paths in the Notifications prefab (#1523).</summary>
        public static class NotificationPath
        {
            /// <summary>Pooled cards per lane.</summary>
            public const int CardCount = 3;
            public const string Tips = "Tips";
            public const string Globals = "Globals";
            public const string Statuses = "Statuses";
            public const string Header = "Header";
            public const string Body = "Body";
            public const string Badge = "Badge";
            public const string Rule = "Rule";
            public const string RuleL = "RuleL";
            public const string RuleR = "RuleR";
            public const string Tick = "Tick";

            /// <summary>The pooled root path of a Tip card.</summary>
            public static string Tip(int index) => "Tips/Tip" + index;

            /// <summary>The pooled root path of a Global card.</summary>
            public static string Global(int index) => "Globals/Global" + index;

            /// <summary>The pooled root path of a Status card.</summary>
            public static string Status(int index) => "Statuses/Status" + index;
        }

        /// <summary>Exact line and cursor paths in the ControlTips prefab (#1523).</summary>
        public static class ControlTipsPath
        {
            public const int LineCount = 12;
            public const string Lines = "Lines";
            public const string Text = "Text";
            public const string Cursor = "Cursor";
            public const string CursorRing = "Cursor/Ring";
            public const string CursorHold = "Cursor/Hold";
            public const string CursorText = "Cursor/Text";

            /// <summary>The path of an authored line, from Line0 through Line11.</summary>
            public static string Line(int index) => "Lines/Line" + index;
        }

        /// <summary>Exact row paths in the ContractCard prefab (#1523).</summary>
        public static class ContractCardPath
        {
            public const int ObjectiveCount = 4;
            public const string Plate = "Plate";
            public const string Frame = "Frame";
            public const string HeaderDock = "HeaderDock";
            public const string Header = "HeaderDock/Header";
            public const string Icon = "HeaderDock/Header/Icon";
            public const string Title = "HeaderDock/Header/Title";
            public const string Rows = "Rows";
            public const string Side = "Rows/Side";
            public const string Fault = "Rows/Fault";
            public const string Result = "Rows/Result";
            public const string Box = "Box";
            public const string Done = "Done";
            public const string Failed = "Failed";
            public const string Text = "Text";
            public const string Label = "Label";
            public const string BeltDock = "BeltDock";

            /// <summary>The path of an authored objective row, from Objective0 through Objective3.</summary>
            public static string Objective(int index) => "Rows/Objective" + index;
        }

        /// <summary>Exact child paths in the Chat prefab (#1523 wave 1, H1).</summary>
        public static class ChatPath
        {
            public const string Plate = "Plate";
            public const string Rule = "Rule";
            public const string Log = "Log";
            public const string Hint = "Hint";
            public const string Input = "Input";
        }

        /// <summary>
        /// Exact panel and node paths in the RoundEnd prefab (#1523 G3a): the end-of-round screen, one panel shown at a
        /// time (the performance report, fines, XP and rank, fired).
        /// </summary>
        public static class RoundEndPath
        {
            /// <summary>Pooled player rows in the report.</summary>
            public const int RowCount = 4;
            /// <summary>
            /// Pooled meter cells: Cell0..4 in order, Cell5 the grade cell (#1523 G3a-2; under <see cref="Meters"/> since
            /// G3e, the report's footer before).
            /// </summary>
            public const int MeterCellCount = 6;
            /// <summary>The grade cell's index: pinned to the meter strip's right end, its value the large grade glyph.</summary>
            public const int GradeCell = 5;
            public const string Report = "Report";
            public const string Title = "Report/Title";
            /// <summary>
            /// The report's outcome stamp (#1523 G3e; beside the title since G3h): the view writes it, tints it and disables
            /// it when the owner has none.
            /// </summary>
            public const string Outcome = "Report/Outcome";
            /// <summary>The player rows' parent (#1523 G3h: the crew band, one column per player).</summary>
            public const string Rows = "Report/Rows";
            public const string Name = "Name";
            public const string State = "State";
            public const string Notes = "Notes";
            /// <summary>
            /// A row's OPTIONAL shift total (#1523 G3h), at the column's foot. A prefab that authors it takes the column
            /// form of the notes: the view drops vanilla's <c>Notes:</c> heading, moves a closing <c>&gt; Shift total: N XP</c>
            /// line here as <c>SHIFT TOTAL  N XP</c> (disabled without one) and caps the notes by the row count (10 lines
            /// for one row, 8 for two, 6 for three or four; past the cap the last line reads <c>+N more</c>). Without it the
            /// notes stay whole.
            /// </summary>
            public const string Total = "Total";
            /// <summary>The meter strip (#1523 G3e; under the crew band since G3h): the report's figures as equal tiles.</summary>
            public const string Meters = "Report/Meters";
            public const string Label = "Label";
            public const string Value = "Value";
            /// <summary>A meter cell's muted third line under its value (#1523 G3a-3); the view disables it when empty.</summary>
            public const string Qualifier = "Qualifier";
            /// <summary>
            /// The all-dead group, stretched over <see cref="Rows"/> so it covers the rows wherever the report's layout
            /// puts them (#1523 G3e; <c>Report/AllDead</c> before).
            /// </summary>
            public const string AllDead = "Report/Rows/AllDead";
            public const string Survivors = "Report/Rows/AllDead/Survivors";
            public const string Scrap = "Report/Rows/AllDead/Scrap";
            public const string Fines = "Fines";
            public const string FinesTitle = "Fines/Title";
            public const string FinesLine = "Fines/Line";
            public const string FinesTotal = "Fines/Total";
            public const string XpRank = "XpRank";
            public const string Rank = "XpRank/Rank";
            public const string XpValue = "XpRank/Value";
            public const string XpFill = "XpRank/Fill";
            /// <summary>
            /// The XP panel's next-rank line under the bar's right end (#1523 G3h; optional). #1523 G3i: it reads
            /// <c>NEXT: EMPLOYEE  757 XP</c> from the round-end state's next rank and the XP it still needs
            /// (<c>NEXT: EMPLOYEE</c> while that is unknown), and the view keeps it inactive while there is no next rank.
            /// </summary>
            public const string XpNext = "XpRank/Next";
            /// <summary>
            /// The XP panel's shift-gain stamp at the right (#1523 G3h; optional). #1523 G3i: it reads <c>+139 XP</c> or
            /// <c>-20 XP</c> from the round-end state's signed gain, and the view keeps it inactive while the gain is 0.
            /// </summary>
            public const string XpGain = "XpRank/Gain";
            public const string Fired = "Fired";
            public const string FiredTitle = "Fired/Title";
            public const string FiredBody = "Fired/Body";

            /// <summary>The path of an authored player row, from Row0 through Row3.</summary>
            public static string Row(int index) => "Report/Rows/Row" + index;

            /// <summary>The path of an authored meter cell, from Cell0 through Cell5.</summary>
            public static string MeterCell(int index) => "Report/Meters/Cell" + index;
        }

        /// <summary>
        /// The RoundEnd root Animator's OPTIONAL parameters for the report's per-tile reveal (#1523 G3f; a theme authors
        /// them from G3h) and the XP panel's motion (G3h). None is in <see cref="HudPrefabContract.RequiredParameters"/>: a
        /// controller declares any of them or none, and the view skips each one its controller lacks, read once when the
        /// Animator first runs. While <see cref="Revealing"/> is true the tiles not revealed yet sit hidden;
        /// <see cref="Reveal"/>[n] shows tile n and <see cref="Confirm"/>[n] flashes it, n the meter slot (Cell0..4 in
        /// order, then <see cref="RoundEndPath.GradeCell"/>); false (a reveal's end, and every settled card) shows every
        /// bound tile. <see cref="XpShow"/> and <see cref="Promote"/> drive the XP panel; a clip never writes its texts or
        /// the fill's amount.
        /// </summary>
        public static class RoundEndParam
        {
            /// <summary>Bool: true while the report's reveal runs.</summary>
            public const string Revealing = "Revealing";

            /// <summary>Trigger names by meter slot, <c>Reveal0</c> through <c>Reveal5</c>: that tile shows.</summary>
            public static readonly IReadOnlyList<string> Reveal = Array.AsReadOnly(new[]
            {
                "Reveal0", "Reveal1", "Reveal2", "Reveal3", "Reveal4", "Reveal5"
            });

            /// <summary>Trigger names by meter slot, <c>Confirm0</c> through <c>Confirm5</c>: that tile flashes.</summary>
            public static readonly IReadOnlyList<string> Confirm = Array.AsReadOnly(new[]
            {
                "Confirm0", "Confirm1", "Confirm2", "Confirm3", "Confirm4", "Confirm5"
            });

            /// <summary>Trigger (#1523 G3h): the card shows or advances to the XP panel; a theme plays its entrance.</summary>
            public const string XpShow = "XpShow";

            /// <summary>
            /// Trigger (#1523 G3h; G3i rule): once per XP entry, when the rank text changes from one rank to another while
            /// the entry raised the rank and the XP panel is selected (vanilla's level box shakes at that write); never on a
            /// demotion, on another panel, or on the first write a new card makes. A theme stamps the new rank in and
            /// refills the bar.
            /// </summary>
            public const string Promote = "Promote";
        }

        /// <summary>
        /// Exact panel and node paths in the QuotaBanners prefab (#1523 G3c): vanilla's days-left and new-quota banners
        /// (<c>SpecialGraphics/ProfitQuotaMet</c>), one panel shown at a time. The clips own both panels' groups: Show
        /// shows <see cref="DaysLeft"/>, Advance hands over to <see cref="NewQuota"/>.
        /// </summary>
        public static class QuotaBannersPath
        {
            public const string DaysLeft = "DaysLeft";
            public const string DaysLabel = "DaysLeft/Label";
            public const string DaysValue = "DaysLeft/Value";
            public const string NewQuota = "NewQuota";
            public const string QuotaLabel = "NewQuota/Label";
            public const string QuotaValue = "NewQuota/Value";
            /// <summary>The overtime line under the amount; the view deactivates it when there is none.</summary>
            public const string Overtime = "NewQuota/Overtime";
            /// <summary>The QUOTA REACHED! stamp lane over the label: authored text the view only shows or hides.</summary>
            public const string Met = "NewQuota/Met";
        }

        /// <summary>
        /// Exact node paths in the DeskSale prefab (#1523 G3c): the Company desk's sale receipt (vanilla
        /// <c>SpecialHUDGraphics/RewardsScreen</c>). The rows stack in <see cref="List"/>, which scrolls inside the
        /// <see cref="Rows"/> window; the window's RectMask2D clips a list longer than the window.
        /// </summary>
        public static class DeskSalePath
        {
            /// <summary>Pooled receipt rows, the renderer's cap.</summary>
            public const int RowCount = 16;
            public const string Heading = "Heading";
            public const string ScrollHint = "ScrollHint";
            public const string Rows = "Rows";
            public const string List = "Rows/List";
            public const string Name = "Name";
            public const string Value = "Value";
            public const string Total = "Total";
            public const string TotalLabel = "Total/Label";
            public const string TotalValue = "Total/Value";

            /// <summary>The path of an authored receipt row, from Row0 through Row15.</summary>
            public static string Row(int index) => "Rows/List/Row" + index;
        }

        /// <summary>
        /// Exact node paths in the PlanetCard prefab (#1523 G3c): the landing intro card (vanilla
        /// <c>IngamePlayerHUD/TopLeftCorner/CinematicGraphics</c>), anchored at the HUD's top-left under the vitals. Its lines
        /// stack top-down and the card's height follows them, so a longer summary grows it downward.
        /// </summary>
        public static class PlanetCardPath
        {
            public const string HeaderLabel = "Header/Label";
            public const string Name = "Header/Name";
            public const string Summary = "Summary";
            public const string Security = "Security";
            public const string RiskLabel = "Risk/Label";
            public const string RiskValue = "Risk/Value";
        }

        /// <summary>
        /// Exact node paths in the Loading prefab (#1523 G3c): the loading cover (vanilla <c>HUDManager.loadingDarkenScreen</c>
        /// and <c>loadingText</c>). #1523 G3g: a letterbox. The root stretches over its parent; two opaque bands lie along
        /// its top and bottom edges and bleed past its sides and those edges, so they span a 32:9 screen even when the
        /// parent is the 16:9 HUD box. The top band holds the moon and its weather on one line, the bottom band the status.
        /// #1523: the moon's contract name sits at the top band's right edge, outside the band's layout.
        /// </summary>
        public static class LoadingPath
        {
            public const string TopBand = "TopBand";
            public const string BottomBand = "BottomBand";
            public const string Moon = "TopBand/Moon";
            public const string Weather = "TopBand/Weather";
            public const string Contract = "TopBand/Contract";
            public const string Hint = "Hint";
            public const string Status = "Status";
        }

        /// <summary>
        /// Exact node paths in the PickupRows prefab: Hairline's drop-off rows, a row per item dropped off at the ship.
        /// <see cref="Rows"/> is the stack's bottom-right anchor. A row's child paths are relative to its
        /// <see cref="Row"/> root. The images under <c>Sprites</c> are inactive: they are the sprite library, read once at bind.
        /// </summary>
        public static class PickupRowsPath
        {
            /// <summary>Pooled rows: up to four shown and one leaving.</summary>
            public const int RowCount = 5;
            /// <summary>Barcode patterns in the sprite library.</summary>
            public const int BarcodeCount = 8;
            /// <summary>Reveal stages in the sprite library, each a mask sprite and its solid-cell sprite.</summary>
            public const int StageCount = 3;
            public const string Rows = "Rows";
            /// <summary>The row's text and barcode, shown through this node's mask.</summary>
            public const string Reveal = "Reveal";
            public const string Head = "Reveal/Head";
            public const string Name = "Reveal/Name";
            public const string Barcode = "Reveal/Barcode";
            public const string Number = "Reveal/Number";
            /// <summary>The solid cells drawn over the row while it reveals or leaves.</summary>
            public const string Blocks = "Blocks";

            /// <summary>The path of an authored row, from Row0 through Row4.</summary>
            public static string Row(int index) => "Rows/Row" + index;

            /// <summary>The path of a barcode pattern image, from Barcode0 through Barcode7.</summary>
            public static string BarcodeSprite(int index) => "Sprites/Barcode" + index;

            /// <summary>The path of a reveal stage's mask image, from Mask0 through Mask2.</summary>
            public static string MaskSprite(int index) => "Sprites/Mask" + index;

            /// <summary>The path of a reveal stage's solid-cell image, from Blocks0 through Blocks2.</summary>
            public static string BlocksSprite(int index) => "Sprites/Blocks" + index;
        }

        /// <summary>
        /// Exact node paths in the DeathScreen prefab: the local player's death screen over a black field. A log line's child
        /// paths are relative to its <see cref="Line"/> root. Code writes each line's key and value, the cause block, the tag,
        /// the headline and the sub; it shows each line as it prints, puts each rule at its line's y and the cursor on its
        /// row (from the authored line pitch). <see cref="Figure"/> (its pivot on its top edge) gets its height in whole rows
        /// of <see cref="Art"/>; <see cref="ScanLine"/> is anchored to the figure's top edge, authored under the whole figure,
        /// moves up with the reveal edge and is not clipped by the figure's mask. <see cref="Band"/> (a point anchor, centre
        /// pivot) gets its width. The images under <c>Sprites</c> are inactive: they are the barcode library, read once at bind.
        /// </summary>
        public static class DeathScreenPath
        {
            /// <summary>Pooled log lines: twelve fixed lines and four item rows.</summary>
            public const int LineCount = 16;
            /// <summary>The log's rules: under the header and above the closing line.</summary>
            public const int RuleCount = 2;
            /// <summary>Barcode patterns in the sprite library.</summary>
            public const int BarcodeCount = 8;
            public const string Field = "Field";
            public const string Log = "Log";
            public const string Prompt = "Log/Prompt";
            public const string Cursor = "Log/Cursor";
            /// <summary>A line's key, printed whole.</summary>
            public const string Key = "Key";
            /// <summary>A line's value, decoded.</summary>
            public const string Value = "Value";
            public const string CauseLabel = "Cause/Label";
            public const string CauseWord = "Cause/Word";
            public const string CauseWhere = "Cause/Where";
            public const string Figure = "Figure";
            public const string Art = "Figure/Art";
            public const string ScanLine = "Figure/ScanLine";
            public const string TagBarcode = "Tag/Barcode";
            public const string TagName = "Tag/Name";
            public const string Band = "Band";
            public const string Headline = "Headline";
            public const string Sub = "Sub";

            /// <summary>The path of an authored log line, from Line0 through Line15.</summary>
            public static string Line(int index) => "Log/Line" + index;

            /// <summary>The path of a rule, Rule0 or Rule1.</summary>
            public static string Rule(int index) => "Log/Rule" + index;

            /// <summary>The path of a barcode pattern image, from Barcode0 through Barcode7.</summary>
            public static string BarcodeSprite(int index) => "Sprites/Barcode" + index;
        }

        /// <summary>Ordinal Animator parameter names, including optional Hotbar Select (#1523).</summary>
        public static class Param
        {
            public const string SmallHit = "SmallHit";
            public const string CriticalHit = "CriticalHit";
            public const string HealFromCritical = "HealFromCritical";
            public const string GetItem = "GetItem";
            public const string Blink = "blink";
            public const string Select = "Select";
            public const string Visible = "visible";
            public const string Show = "Show";
            public const string Hide = "Hide";
            public const string Warning = "Warning";
            public const string Intro = "Intro";
            public const string Advance = "Advance";
            public const string Urgent = "Urgent";
        }

        // Required components by runtime type full name (Type.FullName), as the capture records them.
        private const string RectTransform = "UnityEngine.RectTransform";
        private const string CanvasGroup = "UnityEngine.CanvasGroup";
        private const string Animator = "UnityEngine.Animator";
        private const string Image = "UnityEngine.UI.Image";
        private const string RawImage = "UnityEngine.UI.RawImage";
        private const string LayoutElement = "UnityEngine.UI.LayoutElement";
        private const string Mask = "UnityEngine.UI.Mask";
        private const string RectMask2D = "UnityEngine.UI.RectMask2D";
        private const string VerticalLayoutGroup = "UnityEngine.UI.VerticalLayoutGroup";
        private const string HorizontalLayoutGroup = "UnityEngine.UI.HorizontalLayoutGroup";
        private const string ContentSizeFitter = "UnityEngine.UI.ContentSizeFitter";
        private const string TextMeshProUGUI = "TMPro.TextMeshProUGUI";

        private static readonly IReadOnlyList<string> KeyNames = Array.AsReadOnly(new[]
        {
            Vitals, Hotbar, Clock, Scan, Notifications, ControlTips, ContractCard, Chat, RoundEnd, QuotaBanners, DeskSale,
            PlanetCard, Loading, PickupRows, DeathScreen
        });

        private static readonly IReadOnlyList<string> NamespaceNames = Array.AsReadOnly(new[]
        {
            "UnityEngine", "UnityEngine.UI", "TMPro"
        });

        // Every notification card's controller declares the same triggers, whichever lane it stacks in.
        private static readonly IReadOnlyList<HudPrefabParameter> CardParameters = Array.AsReadOnly(new[]
        {
            new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
            new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger),
            new HudPrefabParameter(Param.Warning, HudPrefabParameterType.Trigger)
        });

        // Each key's rows as declared, in validation order: a HudPrefabBindPoint, or a Pool that expands in
        // place into its template at every member. BindPointTable and PooledRootTable expand this once.
        private static readonly object[][] DeclaredTable =
        {
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                new HudPrefabBindPoint(VitalsPath.Ring, FillRadial360, Image),
                new HudPrefabBindPoint(VitalsPath.Silhouette, null, Image),
                // The red fill rises inside the outline as health is lost (V1).
                new HudPrefabBindPoint(VitalsPath.SilhouetteFill, FillVertical, FillOriginBottom, false, false, false, Image),
                // A theme may leave out the hit flash (the Animator drives it) and the push-to-talk mark.
                OptionalPoint(VitalsPath.HitFlash, Image),
                OptionalPoint(VitalsPath.Mic, Image),
                new HudPrefabBindPoint(VitalsPath.HpText, null, TextMeshProUGUI),
                new HudPrefabBindPoint(VitalsPath.HpTick, null, Image),
                new HudPrefabBindPoint(VitalsPath.WeightText, null, TextMeshProUGUI),
                new HudPrefabBindPoint(VitalsPath.Battery, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(VitalsPath.BatteryMeter, FillHorizontal, Image),
                new HudPrefabBindPoint(VitalsPath.BatteryPct, null, TextMeshProUGUI),
                new HudPrefabBindPoint(VitalsPath.Utility, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(VitalsPath.UtilityIcon, null, Image)
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                // Slot[n] is active for n < unlocked; locked slots are hidden, never drawn as placeholders.
                new Pool(HotbarPath.Slot, HotbarPath.SlotCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(HotbarPath.Frame, null, Image, CanvasGroup),
                    new HudPrefabBindPoint(HotbarPath.Selected, null, Image, CanvasGroup),
                    new HudPrefabBindPoint(HotbarPath.Index, null, TextMeshProUGUI, CanvasGroup),
                    new HudPrefabBindPoint(HotbarPath.Icon, null, Image)),
                // HandsFull sits inside the slots' layout group; ignoring layout keeps it from taking a slot's place.
                new HudPrefabBindPoint(HotbarPath.HandsFull, null, true, TextMeshProUGUI, CanvasGroup, LayoutElement)
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                // The Animator's visible=false fades Container's own group; the root group is the mod's.
                new HudPrefabBindPoint(ClockPath.Container, null, RectTransform, CanvasGroup),
                // The 360-degree tape scrolls inside this window, so the mask is what keeps it a strip.
                new HudPrefabBindPoint(ClockPath.Compass, null, RectTransform, RectMask2D),
                new HudPrefabBindPoint(ClockPath.CompassTape, null, RawImage),
                new HudPrefabBindPoint(ClockPath.Time, null, TextMeshProUGUI),
                new HudPrefabBindPoint(ClockPath.ShipLeaving, null, Image, CanvasGroup)
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                // A node is its activity alone: the box grows and fades, the tag decodes and the barcode swaps in
                // code, so no pool member carries an Animator.
                new Pool(ScanPath.Node, ScanPath.NodeCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    // The box's strokes stretch with it; the mod sets its size about its centre and fades its group.
                    new HudPrefabBindPoint(ScanPath.Box, null, RectTransform, CanvasGroup),
                    // The threat corners sit authored 6 px outside the box; the mod pulses their group.
                    new HudPrefabBindPoint(ScanPath.Threat, null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ScanPath.Tag, null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ScanPath.Name, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(ScanPath.Sub, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(ScanPath.Tick, null, Image),
                    new HudPrefabBindPoint(ScanPath.Barcode, null, Image)),
                // Inactive images carrying the barcode patterns, read once at bind.
                new Pool(ScanPath.BarcodeSprite, ScanPath.BarcodeCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image)),
                // A pin's group carries its fade; on screen it draws the corners, dot and barcode, at the edge the
                // chevron.
                new Pool(ScanPath.Pin, ScanPath.PinCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ScanPath.Corners, null, RectTransform),
                    new HudPrefabBindPoint(ScanPath.Dot, null, Image),
                    new HudPrefabBindPoint(ScanPath.Chevron, null, RectTransform),
                    new HudPrefabBindPoint(ScanPath.Tag, null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ScanPath.Name, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(ScanPath.Sub, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(ScanPath.Tick, null, Image),
                    new HudPrefabBindPoint(ScanPath.Barcode, null, Image)),
                // A theme may omit the total plate; the renderer then writes nothing there. Its rules scale in
                // from their authored right-edge pivot with the quota bar.
                OptionalPoint(ScanPath.Total, TextMeshProUGUI, CanvasGroup),
                OptionalPoint(ScanPath.RuleUpper, RectTransform),
                OptionalPoint(ScanPath.RuleLower, RectTransform)
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                // Each lane's layout group stacks its cards; the mod only switches cards on and off.
                new HudPrefabBindPoint(NotificationPath.Tips, null, RectTransform, VerticalLayoutGroup),
                new Pool(NotificationPath.Tip, NotificationPath.CardCount, CardParameters,
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup, Animator),
                    new HudPrefabBindPoint(NotificationPath.Header, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(NotificationPath.Body, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(NotificationPath.Badge, null, Image, CanvasGroup),
                    new HudPrefabBindPoint(NotificationPath.Rule, null, Image)),
                new HudPrefabBindPoint(NotificationPath.Globals, null, RectTransform, VerticalLayoutGroup),
                new Pool(NotificationPath.Global, NotificationPath.CardCount, CardParameters,
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup, Animator),
                    new HudPrefabBindPoint(NotificationPath.Body, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(NotificationPath.RuleL, null, Image),
                    new HudPrefabBindPoint(NotificationPath.RuleR, null, Image)),
                new HudPrefabBindPoint(NotificationPath.Statuses, null, RectTransform, VerticalLayoutGroup),
                new Pool(NotificationPath.Status, NotificationPath.CardCount, CardParameters,
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup, Animator),
                    new HudPrefabBindPoint(NotificationPath.Header, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(NotificationPath.Body, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(NotificationPath.Tick, null, Image))
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                new HudPrefabBindPoint(ControlTipsPath.Lines, null, RectTransform, VerticalLayoutGroup),
                // Line[n] is active for n < the composed line count; its group carries the per-line fade.
                new Pool(ControlTipsPath.Line, ControlTipsPath.LineCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ControlTipsPath.Text, null, TextMeshProUGUI)),
                new HudPrefabBindPoint(ControlTipsPath.Cursor, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(ControlTipsPath.CursorRing, null, Image),
                new HudPrefabBindPoint(ControlTipsPath.CursorHold, FillRadial360, Image),
                new HudPrefabBindPoint(ControlTipsPath.CursorText, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group ignores its parents so vanilla's IngamePlayerHUD alpha does not dim the card.
                new HudPrefabBindPoint("", null, null, false, true, false, RectTransform, CanvasGroup),
                // The plate and its frame span the card's width, which the renderer fits to the live lines (#1523 P3).
                new HudPrefabBindPoint(ContractCardPath.Plate, null, RectTransform, Image),
                new HudPrefabBindPoint(ContractCardPath.Frame, null, RectTransform, Image),
                // Stretched over the card and widened on both sides as the plate narrows, so the Intro clip's docked
                // header pose (keyed against the authored plate) lands at the narrowed plate's edge (#1523 P3).
                new HudPrefabBindPoint(ContractCardPath.HeaderDock, null, RectTransform),
                // Icon and Title laid out as one group, which the Intro clip moves from the centred to the docked pose.
                new HudPrefabBindPoint(ContractCardPath.Header, null, RectTransform, HorizontalLayoutGroup, ContentSizeFitter),
                new HudPrefabBindPoint(ContractCardPath.Icon, null, Image),
                new HudPrefabBindPoint(ContractCardPath.Title, null, TextMeshProUGUI),
                // The rows stack under the header and the card's height follows their laid-out size.
                new HudPrefabBindPoint(ContractCardPath.Rows, null, RectTransform, VerticalLayoutGroup, ContentSizeFitter),
                // An objective row: its box, the Done and Failed marks the mod fades in, and its text.
                new Pool(ContractCardPath.Objective, ContractCardPath.ObjectiveCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                    new HudPrefabBindPoint(ContractCardPath.Box, null, Image),
                    new HudPrefabBindPoint(ContractCardPath.Done, null, Image, CanvasGroup),
                    new HudPrefabBindPoint(ContractCardPath.Failed, null, Image, CanvasGroup),
                    new HudPrefabBindPoint(ContractCardPath.Text, null, TextMeshProUGUI)),
                // The side row is an objective row with a label.
                new HudPrefabBindPoint(ContractCardPath.Side, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(Child(ContractCardPath.Side, ContractCardPath.Box), null, Image),
                new HudPrefabBindPoint(Child(ContractCardPath.Side, ContractCardPath.Done), null, Image, CanvasGroup),
                new HudPrefabBindPoint(Child(ContractCardPath.Side, ContractCardPath.Failed), null, Image, CanvasGroup),
                new HudPrefabBindPoint(Child(ContractCardPath.Side, ContractCardPath.Text), null, TextMeshProUGUI),
                new HudPrefabBindPoint(Child(ContractCardPath.Side, ContractCardPath.Label), null, TextMeshProUGUI),
                new HudPrefabBindPoint(ContractCardPath.Fault, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(Child(ContractCardPath.Fault, ContractCardPath.Text), null, TextMeshProUGUI),
                new HudPrefabBindPoint(ContractCardPath.Result, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(Child(ContractCardPath.Result, ContractCardPath.Text), null, TextMeshProUGUI),
                // Contracted's belt rides here; its group shows the belt only while Contracted shows it.
                new HudPrefabBindPoint(ContractCardPath.BeltDock, null, RectTransform, CanvasGroup)
            },
            new object[]
            {
                // The root group carries vanilla's chat alpha, which the consumer mirrors.
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(ChatPath.Plate, null, Image),
                new HudPrefabBindPoint(ChatPath.Rule, null, Image),
                new HudPrefabBindPoint(ChatPath.Log, null, TextMeshProUGUI),
                new HudPrefabBindPoint(ChatPath.Hint, null, TextMeshProUGUI),
                new HudPrefabBindPoint(ChatPath.Input, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group is the clips': Show fades it in and Hide out (#1523 G3a). The mod writes it only to 0:
                // at creation, when a settled Hidden (which writes nothing) finds it drawn (#1523 R1), and while the
                // Animator cannot run (#1523 G3l).
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                // Each panel's group is the mod's panel selector: the shown panel at alpha 1, the others at 0. No clip
                // writes a panel's alpha; Show and Advance move the panels, never a text.
                new HudPrefabBindPoint(RoundEndPath.Report, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(RoundEndPath.Title, null, TextMeshProUGUI),
                // The outcome stamp (#1523 G3e): the view sets its text and tint and disables it when empty.
                new HudPrefabBindPoint(RoundEndPath.Outcome, null, TextMeshProUGUI),
                // The rows stand in the crew band (#1523 G3h: columns; a stack before), so a row past the player count
                // goes inactive and the rest take its room.
                new HudPrefabBindPoint(RoundEndPath.Rows, null, RectTransform),
                new Pool(RoundEndPath.Row, RoundEndPath.RowCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    new HudPrefabBindPoint(RoundEndPath.Name, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(RoundEndPath.State, null, Image),
                    new HudPrefabBindPoint(RoundEndPath.Notes, null, TextMeshProUGUI),
                    OptionalPoint(RoundEndPath.Total, TextMeshProUGUI)),
                // The meter strip's cells stand left to right as equal tiles and a cell past the mod's count goes
                // inactive, the rest widening to fill the strip; Cell5, the grade cell, stays pinned to the right end
                // outside the layout. Each is a label over a value over a muted qualifier the view disables when the mod
                // has none (#1523 G3a-3; the footer until G3e).
                new HudPrefabBindPoint(RoundEndPath.Meters, null, RectTransform, HorizontalLayoutGroup),
                new Pool(RoundEndPath.MeterCell, RoundEndPath.MeterCellCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    new HudPrefabBindPoint(RoundEndPath.Label, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(RoundEndPath.Value, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(RoundEndPath.Qualifier, null, TextMeshProUGUI)),
                // The all-dead flag is this group's alpha; of its two lanes of authored text only Scrap draws (the mod
                // hides Survivors and keeps its colour as the failure tint).
                new HudPrefabBindPoint(RoundEndPath.AllDead, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(RoundEndPath.Survivors, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.Scrap, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.Fines, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(RoundEndPath.FinesTitle, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.FinesLine, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.FinesTotal, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.XpRank, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(RoundEndPath.Rank, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.XpValue, null, TextMeshProUGUI),
                // The XP meter grows from the left as the mod sets the progress.
                new HudPrefabBindPoint(RoundEndPath.XpFill, FillHorizontal, FillOriginLeft, false, false, false, Image),
                // #1523 G3h: the next-rank line and the shift-gain stamp; G3i: inactive while their value is unknown.
                OptionalPoint(RoundEndPath.XpNext, TextMeshProUGUI),
                OptionalPoint(RoundEndPath.XpGain, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.Fired, null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(RoundEndPath.FiredTitle, null, TextMeshProUGUI),
                new HudPrefabBindPoint(RoundEndPath.FiredBody, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group is the clips' alone: Show fades it in, Hide out (#1523 G3c).
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                // The panels' groups are the clips' too: Show shows DaysLeft, Advance cuts it and fades NewQuota in. Each
                // panel stacks its lanes on its centre line, so an inactive lane closes up.
                new HudPrefabBindPoint(QuotaBannersPath.DaysLeft, null, RectTransform, CanvasGroup, VerticalLayoutGroup),
                new HudPrefabBindPoint(QuotaBannersPath.DaysValue, null, TextMeshProUGUI),
                new HudPrefabBindPoint(QuotaBannersPath.DaysLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(QuotaBannersPath.NewQuota, null, RectTransform, CanvasGroup, VerticalLayoutGroup),
                new HudPrefabBindPoint(QuotaBannersPath.Met, null, TextMeshProUGUI),
                new HudPrefabBindPoint(QuotaBannersPath.QuotaLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(QuotaBannersPath.QuotaValue, null, TextMeshProUGUI),
                new HudPrefabBindPoint(QuotaBannersPath.Overtime, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group is the clips' alone: Show fades it in, Hide out (#1523 G3c).
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(DeskSalePath.Heading, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeskSalePath.ScrollHint, null, TextMeshProUGUI),
                // The window clips the list, so a list longer than the window never leaves the plate.
                new HudPrefabBindPoint(DeskSalePath.Rows, null, RectTransform, RectMask2D),
                // The rows stack top-down and the list's height follows them; the mod scrolls it by its position.
                new HudPrefabBindPoint(DeskSalePath.List, null, RectTransform, VerticalLayoutGroup, ContentSizeFitter),
                // Row[n] is active for n < the receipt's line count; inactive rows close up.
                new Pool(DeskSalePath.Row, DeskSalePath.RowCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    new HudPrefabBindPoint(DeskSalePath.Name, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(DeskSalePath.Value, null, TextMeshProUGUI)),
                new HudPrefabBindPoint(DeskSalePath.TotalLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeskSalePath.TotalValue, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group is the clips' alone (#1523 G3c); its lines stack and its height follows them.
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup, VerticalLayoutGroup, ContentSizeFitter),
                new HudPrefabBindPoint(PlanetCardPath.HeaderLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(PlanetCardPath.Name, null, TextMeshProUGUI),
                // The summary wraps at the card's width; each line it adds grows the card.
                new HudPrefabBindPoint(PlanetCardPath.Summary, null, TextMeshProUGUI),
                new HudPrefabBindPoint(PlanetCardPath.Security, null, TextMeshProUGUI, CanvasGroup),
                new HudPrefabBindPoint(PlanetCardPath.RiskLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(PlanetCardPath.RiskValue, null, TextMeshProUGUI)
            },
            new object[]
            {
                // The root group is the clips' alone (#1523 G3c); a looping layer runs the ticker beside the status.
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                // #1523 G3g: opaque, drawn first, along the root's top and bottom edges and past its sides.
                new HudPrefabBindPoint(LoadingPath.TopBand, null, Image),
                new HudPrefabBindPoint(LoadingPath.BottomBand, null, Image),
                new HudPrefabBindPoint(LoadingPath.Moon, null, TextMeshProUGUI),
                new HudPrefabBindPoint(LoadingPath.Weather, null, TextMeshProUGUI),
                new HudPrefabBindPoint(LoadingPath.Contract, null, TextMeshProUGUI),
                new HudPrefabBindPoint(LoadingPath.Hint, null, TextMeshProUGUI),
                new HudPrefabBindPoint(LoadingPath.Status, null, TextMeshProUGUI)
            },
            new object[]
            {
                new HudPrefabBindPoint("", null, RectTransform),
                new HudPrefabBindPoint(PickupRowsPath.Rows, null, RectTransform),
                // A row's Reveal image carries the stage's mask sprite; Blocks carries the stage's solid cells.
                new Pool(PickupRowsPath.Row, PickupRowsPath.RowCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    new HudPrefabBindPoint(PickupRowsPath.Reveal, null, Image, Mask),
                    new HudPrefabBindPoint(PickupRowsPath.Head, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(PickupRowsPath.Name, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(PickupRowsPath.Barcode, null, Image),
                    new HudPrefabBindPoint(PickupRowsPath.Number, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(PickupRowsPath.Blocks, null, Image)),
                new Pool(PickupRowsPath.BarcodeSprite, PickupRowsPath.BarcodeCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image)),
                new Pool(PickupRowsPath.MaskSprite, PickupRowsPath.StageCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image)),
                new Pool(PickupRowsPath.BlocksSprite, PickupRowsPath.StageCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image))
            },
            new object[]
            {
                // The root group is the screen's fade; the root controller is idle and all motion is code.
                new HudPrefabBindPoint("", null, RectTransform, CanvasGroup),
                new HudPrefabBindPoint(DeathScreenPath.Field, null, Image),
                new HudPrefabBindPoint(DeathScreenPath.Log, null, RectTransform),
                new HudPrefabBindPoint(DeathScreenPath.Prompt, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.Cursor, null, TextMeshProUGUI),
                new Pool(DeathScreenPath.Line, DeathScreenPath.LineCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, RectTransform),
                    new HudPrefabBindPoint(DeathScreenPath.Key, null, TextMeshProUGUI),
                    new HudPrefabBindPoint(DeathScreenPath.Value, null, TextMeshProUGUI)),
                new Pool(DeathScreenPath.Rule, DeathScreenPath.RuleCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image)),
                new HudPrefabBindPoint(DeathScreenPath.CauseLabel, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.CauseWord, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.CauseWhere, null, TextMeshProUGUI),
                // The figure's rows show through this rect, cut in whole rows.
                new HudPrefabBindPoint(DeathScreenPath.Figure, null, RectTransform, RectMask2D),
                new HudPrefabBindPoint(DeathScreenPath.Art, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.ScanLine, null, Image),
                new HudPrefabBindPoint(DeathScreenPath.TagBarcode, null, Image),
                new HudPrefabBindPoint(DeathScreenPath.TagName, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.Band, null, Image),
                new HudPrefabBindPoint(DeathScreenPath.Headline, null, TextMeshProUGUI),
                new HudPrefabBindPoint(DeathScreenPath.Sub, null, TextMeshProUGUI),
                new Pool(DeathScreenPath.BarcodeSprite, DeathScreenPath.BarcodeCount, Array.Empty<HudPrefabParameter>(),
                    new HudPrefabBindPoint("", null, Image))
            }
        };

        private static readonly IReadOnlyList<HudPrefabBindPoint>[] BindPointTable = ExpandBindPoints();

        private static readonly IReadOnlyList<HudPrefabParameter>[] ParameterTable =
        {
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.SmallHit, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.CriticalHit, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.HealFromCritical, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.GetItem, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Blink, HudPrefabParameterType.Bool)
            }),
            Array.Empty<HudPrefabParameter>(),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Visible, HudPrefabParameterType.Bool)
            }),
            // Scan, Notifications and ControlTips still need a root controller; it declares nothing the mod sets.
            Array.Empty<HudPrefabParameter>(),
            Array.Empty<HudPrefabParameter>(),
            Array.Empty<HudPrefabParameter>(),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Intro, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Advance, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            // Urgent picks the days rule's colour on its own layer (orange urgent, grey calm); it cuts no clip.
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Advance, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Urgent, HudPrefabParameterType.Bool)
            }),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            Array.AsReadOnly(new[]
            {
                new HudPrefabParameter(Param.Show, HudPrefabParameterType.Trigger),
                new HudPrefabParameter(Param.Hide, HudPrefabParameterType.Trigger)
            }),
            // The drop-off rows are code-driven: the root controller declares nothing the mod sets.
            Array.Empty<HudPrefabParameter>(),
            // So is the death screen.
            Array.Empty<HudPrefabParameter>()
        };

        // Amendment 17: a pooled root carries its own Animator, the only one allowed below the root.
        private static readonly IReadOnlyList<HudPrefabPooledRoot>[] PooledRootTable = ExpandPooledRoots();

        /// <summary>Resolves a case-insensitive prefab key to its canonical spelling.</summary>
        public static bool TryNormalizeKey(string name, out string key)
        {
            int index = FindKey(name);
            key = index < 0 ? null : KeyNames[index];
            return index >= 0;
        }

        /// <summary>The shared bind points for a case-insensitive key, or null for an unknown key.</summary>
        public static IReadOnlyList<HudPrefabBindPoint> BindPoints(string key)
        {
            int index = FindKey(key);
            return index < 0 ? null : BindPointTable[index];
        }

        /// <summary>The required Animator parameters for a key, or null for an unknown key.</summary>
        public static IReadOnlyList<HudPrefabParameter> RequiredParameters(string key)
        {
            int index = FindKey(key);
            return index < 0 ? null : ParameterTable[index];
        }

        /// <summary>
        /// The pooled roots for a key, the only non-root nodes allowed an Animator, each with the parameters
        /// its controller must declare; empty for a key without pools, null for an unknown key.
        /// </summary>
        public static IReadOnlyList<HudPrefabPooledRoot> PooledRoots(string key)
        {
            int index = FindKey(key);
            return index < 0 ? null : PooledRootTable[index];
        }

        /// <summary>Appends ordered completeness failures; true only when no new failure was added.</summary>
        public static bool Check(string key, HudPrefabSnapshot snapshot, List<string> failures)
        {
            int index = FindKey(key);
            if (index < 0)
            {
                failures.Add($"{key}: no bind-point contract");
                return false;
            }

            key = KeyNames[index];
            if (snapshot == null)
            {
                failures.Add($"{key}: prefab did not load as a GameObject");
                return false;
            }

            int initialCount = failures.Count;
            IReadOnlyList<HudPrefabBindPoint> bindPoints = BindPointTable[index];
            for (int i = 0; i < bindPoints.Count; i++)
            {
                HudPrefabBindPoint bindPoint = bindPoints[i];
                HudPrefabNode node = snapshot.Find(bindPoint.Path);
                if (node == null)
                {
                    // A theme may leave an optional point out; one it authors is judged like any other.
                    if (!bindPoint.Optional)
                        failures.Add($"{key}: missing {DisplayPath(bindPoint.Path)}");
                    continue;
                }

                for (int c = 0; c < bindPoint.Components.Count; c++)
                {
                    string component = bindPoint.Components[c];
                    if (!node.Components.Contains(component))
                        failures.Add($"{key}: {DisplayPath(bindPoint.Path)} lacks {ShortName(component)}");
                }

                // The origin is judged only on the required fill method, so a wrong method is one failure.
                if (bindPoint.FillMethod != null &&
                    !string.Equals(node.FillMethod, bindPoint.FillMethod, StringComparison.Ordinal))
                    failures.Add($"{key}: {DisplayPath(bindPoint.Path)} Image is not Filled {bindPoint.FillMethod}");
                else if (bindPoint.FillOrigin.HasValue && node.FillOrigin != bindPoint.FillOrigin)
                    failures.Add($"{key}: {DisplayPath(bindPoint.Path)} Image fill origin is not {bindPoint.FillOrigin.Value}");

                // A missing LayoutElement is already reported above as "lacks LayoutElement".
                if (bindPoint.RequiresIgnoreLayout && node.Components.Contains(LayoutElement) && node.IgnoreLayout != true)
                    failures.Add($"{key}: {DisplayPath(bindPoint.Path)} LayoutElement does not ignore layout");

                // A missing CanvasGroup is already reported above as "lacks CanvasGroup".
                if (bindPoint.RequiresIgnoreParentGroups && node.Components.Contains(CanvasGroup) && node.IgnoreParentGroups != true)
                    failures.Add($"{key}: {DisplayPath(bindPoint.Path)} CanvasGroup does not ignore parent groups");
            }

            if (!snapshot.HasAnimator)
                failures.Add($"{key}: (root) lacks Animator");
            CheckController(key, "", snapshot.HasController, snapshot.Parameters, ParameterTable[index], failures);

            IReadOnlyList<HudPrefabPooledRoot> pooledRoots = PooledRootTable[index];

            for (int i = 0; i < snapshot.Nodes.Count; i++)
            {
                HudPrefabNode node = snapshot.Nodes[i];
                int animators = 0;
                for (int c = 0; c < node.Components.Count; c++)
                {
                    string component = node.Components[c];
                    if (component == null)
                        failures.Add($"{key}: {DisplayPath(node.Path)} has a missing script");
                    else if (!IsAllowedNamespace(component))
                        failures.Add($"{key}: {DisplayPath(node.Path)} has disallowed {component}");
                    else if (component == Animator)
                        animators++;
                }

                // The mod drives the root's Animator and each pooled root's; any other would animate the
                // same rest look out from under it. A pooled root without one already failed its bind point.
                if (animators == 0)
                    continue;
                HudPrefabPooledRoot pooled = node.Path == "" ? null : FindPooledRoot(pooledRoots, node.Path);
                if (node.Path != "" && pooled == null)
                {
                    failures.Add($"{key}: {DisplayPath(node.Path)} has an Animator; only the root may");
                    continue;
                }

                if (animators > 1)
                    failures.Add($"{key}: {DisplayPath(node.Path)} has {animators} Animators; exactly one allowed");
                if (pooled != null)
                    CheckController(key, node.Path, node.HasController, node.Parameters, pooled.Parameters, failures);
            }

            for (int i = 0; i < snapshot.Nodes.Count; i++)
            {
                HudPrefabNode node = snapshot.Nodes[i];
                if (!node.Components.Contains(TextMeshProUGUI))
                    continue;
                if (node.FontName == null)
                    failures.Add($"{key}: {DisplayPath(node.Path)} text has no font");
                else if (!node.FontName.StartsWith(FontPrefix, StringComparison.Ordinal))
                    failures.Add($"{key}: {DisplayPath(node.Path)} font {node.FontName} is not IBMPlexMono*");
            }

            return failures.Count == initialCount;
        }

        /// <summary>Displays the empty root path as (root); child paths are unchanged.</summary>
        public static string DisplayPath(string path) => path == "" ? "(root)" : path;

        // Shared by the root and every pooled root, so both report a controller breach in the same words.
        private static void CheckController(string key, string path, bool hasController, List<HudPrefabParameter> parameters,
            IReadOnlyList<HudPrefabParameter> required, List<string> failures)
        {
            string display = DisplayPath(path);
            if (!hasController)
                failures.Add($"{key}: {display} Animator has no controller");
            if (parameters == null)
            {
                failures.Add($"{key}: {display} Animator parameters could not be read");
                return;
            }

            for (int i = 0; i < required.Count; i++)
            {
                HudPrefabParameter parameter = required[i];
                HudPrefabParameter found = null;
                for (int p = 0; p < parameters.Count; p++)
                {
                    HudPrefabParameter candidate = parameters[p];
                    if (string.Equals(candidate.Name, parameter.Name, StringComparison.Ordinal))
                    {
                        found = candidate;
                        break;
                    }
                }

                if (found == null)
                    failures.Add($"{key}: {display} Animator lacks {parameter.Type} {parameter.Name}");
                else if (found.Type != parameter.Type)
                    failures.Add($"{key}: {display} Animator {parameter.Name} is {found.Type}, expected {parameter.Type}");
            }
        }

        private static HudPrefabPooledRoot FindPooledRoot(IReadOnlyList<HudPrefabPooledRoot> pooledRoots, string path)
        {
            for (int i = 0; i < pooledRoots.Count; i++)
            {
                if (string.Equals(pooledRoots[i].Path, path, StringComparison.Ordinal))
                    return pooledRoots[i];
            }
            return null;
        }

        private static string Child(string parent, string child) => parent + "/" + child;

        // A required component is named in full; its finding names the short type name, as the renderer does.
        private static string ShortName(string fullName) => fullName.Substring(fullName.LastIndexOf('.') + 1);

        // Ordinal and allocation-free: the namespace is everything before the last '.'.
        private static bool IsAllowedNamespace(string fullName)
        {
            int length = fullName.LastIndexOf('.');
            for (int i = 0; i < NamespaceNames.Count; i++)
            {
                string allowed = NamespaceNames[i];
                if (allowed.Length == length && string.CompareOrdinal(fullName, 0, allowed, 0, length) == 0)
                    return true;
            }
            return false;
        }

        private static int FindKey(string name)
        {
            for (int i = 0; i < KeyNames.Count; i++)
            {
                if (string.Equals(name, KeyNames[i], StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        // A bind point a theme may leave out entirely; one it authors is judged like a required one.
        private static HudPrefabBindPoint OptionalPoint(string path, params string[] components) =>
            new HudPrefabBindPoint(path, null, null, false, false, true, components);

        // Each pool lists member 0's template rows in template order, then member 1's, as the renderers bind them.
        private static IReadOnlyList<HudPrefabBindPoint>[] ExpandBindPoints()
        {
            var table = new IReadOnlyList<HudPrefabBindPoint>[DeclaredTable.Length];
            for (int k = 0; k < DeclaredTable.Length; k++)
            {
                var bindPoints = new List<HudPrefabBindPoint>();
                object[] declared = DeclaredTable[k];
                for (int d = 0; d < declared.Length; d++)
                {
                    Pool pool = declared[d] as Pool;
                    if (pool == null)
                    {
                        bindPoints.Add((HudPrefabBindPoint)declared[d]);
                        continue;
                    }

                    for (int m = 0; m < pool.Count; m++)
                    {
                        string member = pool.Member(m);
                        for (int t = 0; t < pool.Template.Length; t++)
                            bindPoints.Add(pool.Template[t].At(member));
                    }
                }
                table[k] = bindPoints.AsReadOnly();
            }
            return table;
        }

        // Only a pool with parameters makes its members Animator pooled roots; any other keeps them a breach.
        private static IReadOnlyList<HudPrefabPooledRoot>[] ExpandPooledRoots()
        {
            var table = new IReadOnlyList<HudPrefabPooledRoot>[DeclaredTable.Length];
            for (int k = 0; k < DeclaredTable.Length; k++)
            {
                var pooledRoots = new List<HudPrefabPooledRoot>();
                object[] declared = DeclaredTable[k];
                for (int d = 0; d < declared.Length; d++)
                {
                    Pool pool = declared[d] as Pool;
                    if (pool == null || pool.Parameters.Count == 0)
                        continue;
                    for (int m = 0; m < pool.Count; m++)
                        pooledRoots.Add(new HudPrefabPooledRoot(pool.Member(m), pool.Parameters));
                }
                table[k] = pooledRoots.AsReadOnly();
            }
            return table;
        }

        // A count-driven pool: Template repeated at Member(0) through Member(Count - 1), with template paths
        // relative to the member ("" is the member itself). Non-empty Parameters make every member an Animator
        // pooled root whose controller declares them.
        private sealed class Pool
        {
            internal readonly Func<int, string> Member;
            internal readonly int Count;
            internal readonly IReadOnlyList<HudPrefabParameter> Parameters;
            internal readonly HudPrefabBindPoint[] Template;

            internal Pool(Func<int, string> member, int count, IReadOnlyList<HudPrefabParameter> parameters,
                params HudPrefabBindPoint[] template)
            {
                Member = member;
                Count = count;
                Parameters = parameters;
                Template = template;
            }
        }
    }

    /// <summary>Required components and optional Image fill mode at one prefab path (#1523).</summary>
    public sealed class HudPrefabBindPoint
    {
        public HudPrefabBindPoint(string path, string fillMethod, params string[] components)
            : this(path, fillMethod, false, components)
        {
        }

        public HudPrefabBindPoint(string path, string fillMethod, bool requiresIgnoreLayout, params string[] components)
            : this(path, fillMethod, null, requiresIgnoreLayout, false, false, components)
        {
        }

        public HudPrefabBindPoint(string path, string fillMethod, int? fillOrigin, bool requiresIgnoreLayout,
            bool requiresIgnoreParentGroups, bool optional, params string[] components)
        {
            Path = path;
            FillMethod = fillMethod;
            FillOrigin = fillOrigin;
            RequiresIgnoreLayout = requiresIgnoreLayout;
            RequiresIgnoreParentGroups = requiresIgnoreParentGroups;
            Optional = optional;
            Components = Array.AsReadOnly(components);
        }

        private HudPrefabBindPoint(HudPrefabBindPoint template, string path)
        {
            Path = path;
            FillMethod = template.FillMethod;
            FillOrigin = template.FillOrigin;
            RequiresIgnoreLayout = template.RequiresIgnoreLayout;
            RequiresIgnoreParentGroups = template.RequiresIgnoreParentGroups;
            Optional = template.Optional;
            Components = template.Components;
        }

        /// <summary>A root-relative child path, or the empty string for the prefab root.</summary>
        public string Path { get; }

        /// <summary>Required components at this path by runtime type full name (Type.FullName).</summary>
        public IReadOnlyList<string> Components { get; }

        /// <summary>Null, or the fill method required on an Image whose type is Filled.</summary>
        public string FillMethod { get; }

        /// <summary>Null, or the Image.fillOrigin required once the fill method matches.</summary>
        public int? FillOrigin { get; }

        /// <summary>Whether this path's LayoutElement must have ignoreLayout set.</summary>
        public bool RequiresIgnoreLayout { get; }

        /// <summary>Whether this path's CanvasGroup must have ignoreParentGroups set.</summary>
        public bool RequiresIgnoreParentGroups { get; }

        /// <summary>Whether a prefab may leave this path out; when it is there it is judged like a required one.</summary>
        public bool Optional { get; }

        // A pool template row placed at one member: "" becomes the member itself, a child path goes under it.
        internal HudPrefabBindPoint At(string member) =>
            new HudPrefabBindPoint(this, Path.Length == 0 ? member : member + "/" + Path);
    }

    /// <summary>Animator parameter types with Unity's numeric values, without an engine dependency (#1523).</summary>
    public enum HudPrefabParameterType
    {
        Float = 1,
        Int = 3,
        Bool = 4,
        Trigger = 9
    }

    /// <summary>An ordinal Animator parameter name and its type (#1523).</summary>
    public sealed class HudPrefabParameter
    {
        public HudPrefabParameter(string name, HudPrefabParameterType type)
        {
            Name = name;
            Type = type;
        }

        public string Name { get; }
        public HudPrefabParameterType Type { get; }
    }

    /// <summary>Engine-free component, font and fill data captured from one prefab node (#1523).</summary>
    public sealed class HudPrefabNode
    {
        public HudPrefabNode(string path)
        {
            Path = path;
        }

        /// <summary>A root-relative child path, or the empty string for the prefab root.</summary>
        public string Path { get; }

        /// <summary>Every component's runtime type full name (Type.FullName); a null entry represents a missing script.</summary>
        public List<string> Components { get; } = new List<string>();

        /// <summary>The TMP font asset name, or null when there is no TMP text or assigned font.</summary>
        public string FontName { get; set; }

        /// <summary>The Image fill method name when its type is Filled; otherwise null.</summary>
        public string FillMethod { get; set; }

        /// <summary>Image.fillOrigin when its type is Filled; otherwise null.</summary>
        public int? FillOrigin { get; set; }

        /// <summary>LayoutElement.ignoreLayout when the node has a LayoutElement; otherwise null.</summary>
        public bool? IgnoreLayout { get; set; }

        /// <summary>CanvasGroup.ignoreParentGroups when the node has a CanvasGroup; otherwise null.</summary>
        public bool? IgnoreParentGroups { get; set; }

        /// <summary>Whether a non-root node's Animator has a controller; false without one. The root's is on the snapshot.</summary>
        public bool HasController { get; set; }

        /// <summary>
        /// A non-root node's Animator controller parameters, or null without an Animator, a controller or a
        /// readable list. The root's are on the snapshot.
        /// </summary>
        public List<HudPrefabParameter> Parameters { get; set; }
    }

    /// <summary>A pooled root: a non-root node with its own Animator and the parameters its controller declares (#1523).</summary>
    public sealed class HudPrefabPooledRoot
    {
        public HudPrefabPooledRoot(string path, IReadOnlyList<HudPrefabParameter> parameters)
        {
            Path = path;
            Parameters = parameters;
        }

        /// <summary>The root-relative path of the pooled root.</summary>
        public string Path { get; }

        /// <summary>The parameters the pooled root's controller must declare, with their types.</summary>
        public IReadOnlyList<HudPrefabParameter> Parameters { get; }
    }

    /// <summary>Engine-free prefab data shared by runtime, authoring validation and tests (#1523).</summary>
    public sealed class HudPrefabSnapshot
    {
        /// <summary>The captured nodes, with the prefab root first.</summary>
        public List<HudPrefabNode> Nodes { get; } = new List<HudPrefabNode>();

        /// <summary>Whether the root has an Animator.</summary>
        public bool HasAnimator { get; set; }

        /// <summary>Whether the root Animator has a controller.</summary>
        public bool HasController { get; set; }

        /// <summary>Controller parameters, or null when they could not be read.</summary>
        public List<HudPrefabParameter> Parameters { get; set; }

        /// <summary>Finds an exact ordinal root-relative path, or returns null when absent.</summary>
        public HudPrefabNode Find(string path)
        {
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (string.Equals(Nodes[i].Path, path, StringComparison.Ordinal))
                    return Nodes[i];
            }
            return null;
        }
    }
}
