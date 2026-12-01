using UnityEngine;

// #1523 W0a layout harness: the fixture TABLE for UiThemesLayoutCheck. Data only; the engine (UiThemesLayoutCheck.cs)
// binds it to the real Hairline prefabs, forces layout, measures in screen pixels and evaluates the declared checks.
// Every tolerance and every declared set lives here, so tightening or widening a rule is a table edit.
//
// Contents, top to bottom:
//   Screens          the two resolutions (same as UiThemesGroup2Render).
//   Strings          every REAL worst-case string, each with its source `// file:line` in the mod / the vanilla decompile.
//   Scan table       16 nodes as box fractions (fx, fy in [-0.5, 0.5]) plus a screen-pixel offset for the four close pairs.
//   Frames           rest, hurt, lanes, result, scan, intro-0.0, intro-0.3, intro-end, oneline, four-rows: what each frame mounts and binds.
//   Plate rules      which rect a text must stay inside (text-fit): the first rule whose Scope matches an ancestor wins,
//                    the plate is `<ancestor>/<Child>` (or the ancestor itself when Child is empty); no rule -> the region.
//                    Only a text with a plate node is also held to its own rect (x): a free-standing text's rect has no
//                    visible boundary.
//   Regions          the 16:9 `Box` for prefabs mounted in it, the full screen for the prefabs listed in ScreenRegionPrefabs.
//   Check tables     the frames each check runs in, the no-overlap sets, the centred pairs, the square rule, the edge rules,
//                    the gap rules (W1c), the card-width rules (P3), the clear rules (the card has no plate).
//   Tolerances       all in screen px (Tol).
//   Presentation     sheet / overlay / crop sizes.
// Paths are `<PrefabName>/<relative/path>` with `(Clone)` stripped; `*` matches within one path segment. The ContractCard
// host (the object Contracted docks to the canvas corner) is the path `ContractCard host`.
internal static class UiThemesLayoutFixtures
{
    // ---------------------------------------------------------------- screens

    internal static readonly Vector2Int[] Screens = { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) };

    // ---------------------------------------------------------------- tolerances (screen px)

    internal static class Tol
    {
        // text-fit, own rect (x; texts with a plate node only): glyph ink inside its own rect horizontally. Glyph overhang
        // (negative bearing) of a mono face is below one px; two px keeps every failure a defect a human can see.
        internal const float InkInRectPx = 2f;
        // text-fit, plate: glyph ink inside its declared plate.
        internal const float InkInPlatePx = 1.5f;
        // contain: graphic (rect / ink) inside its region.
        internal const float ContainPx = 1f;
        // no-overlap: an intersection (of two graphics) counts only when BOTH its width and its height exceed this.
        internal const float OverlapPx = 1f;
        // centred: per axis (spec: 1 px).
        internal const float CentredPx = 1f;
        // square: |w - h| (spec: 1 px).
        internal const float SquarePx = 1f;
        // edge: per compared edge (spec: 1 px).
        internal const float EdgePx = 1f;
        // visibility: effective alpha must exceed this, and a rect must be wider and taller than MinExtentPx.
        internal const float MinAlpha = 0.01f;
        internal const float MinExtentPx = 0.01f;
        // Projection self-check: the camera's world -> screen mapping must match the stage's own scale within this.
        internal const float ProjectionPx = 0.5f;
    }

    // ---------------------------------------------------------------- presentation

    internal static class Look
    {
        internal const float OutlinePx = 2f;            // red outline of a failing rect
        internal const float CrossArmPx = 7f;           // half length of a centre cross
        // Failure tags: ids only (`F12`, merged per element per frame as `F12 F19`), red on a dark backing. Placed at the
        // first candidate around the failing rect (above-left, above-right, below-left, below-right, left-middle,
        // right-middle, then the same set TagStepPx further out, up to TagSteps times) inside the tile and clear of
        // earlier tags and of every visible TMP ink; a tag that does not touch its box gets a LeaderPx red leader.
        internal const float TagFontPx = 12f;
        internal const float TagPadPx = 2f;
        internal const float TagStepPx = 14f;
        internal const int TagSteps = 6;
        internal const float LeaderPx = 1f;
        internal const float CaptionPx = 36f;           // caption strip above each contact-sheet tile
        internal const float CaptionFontPx = 22f;
        internal const float LegendFontPx = 14f;
        internal const float LegendLinePx = 18f;
        internal const float LegendMarginPx = 8f;
        internal const int CropMarginPx = 80;
        // #1523 G3g: three columns (two until the 29th sheet cell): Unity's 16384 px texture limit holds 14 rows of
        // 1116 px cells, so two columns stopped at 28 cells.
        internal const int SheetColumns = 3;
    }

    // ---------------------------------------------------------------- data shapes

    internal sealed class NodeData
    {
        public string Header, Sub;
        public int Class;               // 0 scrap, 1 location, 2 enemy
        public float Fx, Fy;            // fractions of the box, -0.5 .. 0.5
        public Vector2 OffsetPx;        // screen px, y down; non-zero for the partner of a close pair
    }

    internal sealed class TipData { public string Header, Body; public bool Warning; }

    internal sealed class StatusData { public string Header, Body; }

    internal sealed class VitalsData
    {
        public string Hp, Weight, Pct;
        public int Health;
        public float Ring, Charge, SilhouetteFill;   // SilhouetteFill: the missing-HP fraction (fillAmount)
        public bool Battery, Blink;     // Blink: sample the BatteryLow clip at 0, as UiThemesGroup1Render does
        public bool Mic;                // the push-to-talk glyph beside the ring is shown
        public float HitSeconds = -1f;  // >= 0: sample the SmallHit clip there (the damage flash over the silhouette)
    }

    // Chat (H1): the log (vanilla's history, rich text) and the hint line under it.
    internal sealed class ChatData { public string Log, Hint; }

    // RoundEnd (G3a): the panel the view shows (the other three at alpha 0) and what it writes there. A row's State names
    // the Hairline sprite that stands in for vanilla's state icon (vanilla's art is not in the authoring project). G3h:
    // Notes and Total as the view writes a column (HudRoundEndPrefabAttachment.SplitColumnNotes: vanilla's heading
    // dropped, the shift total split off, the notes capped); Total null or empty leaves its node inactive.
    internal sealed class RoundRowData { public string Name, Notes, Total, State; }

    // G3a-2: a footer cell as IHudRoundEndView.SetFooterCells takes it: a caption over its value; IsGrade puts it in Cell5.
    // G3a-3: the muted Qualifier under the value, its node inactive when null or empty. G3e: drawn as a meter tile.
    internal sealed class FooterCellData { public string Label, Value, Qualifier; public bool IsGrade; }

    internal sealed class RoundEndData
    {
        public string Panel = "Report";     // Report, Fines, XpRank or Fired
        public string Title;
        public string Outcome;              // G3e: the stamp (IHudRoundEndView.SetOutcome); null or empty = inactive
        public bool OutcomeSuccess;         // the stamp's authored tint when true, AllDead/Survivors' when false
        public FooterCellData[] Cells;      // the grade cell in Cell5, the others in Cell0.., every other cell inactive
        public RoundRowData[] Rows;         // Row0.. active, the rest inactive
        public bool AllDead;
        public string FinesTitle, FinesLine, FinesTotal;
        public string Rank, Xp;
        public float Fill;
        public string Gain, Next;           // G3h: the XP panel's optional stamp and next-rank line; null or empty = inactive
        public string FiredTitle, FiredBody;
    }

    // QuotaBanners (G3c): what IHudQuotaBannersView writes, then the cue the frame shows sampled at its end: Show (the days
    // banner) or, with NewQuota set, Advance (the new quota). Overtime null or empty: its lane inactive. Met: the stamp lane
    // active (as authored) or not.
    internal sealed class QuotaData
    {
        public bool NewQuota;
        public string Days, DaysLabel;
        public bool Urgent;
        public string QuotaLabel, Quota, Overtime;
        public bool Met;
    }

    // DeskSale (G3c): what IHudDeskSaleView writes (Row0.. active with a name and a value, the rest inactive; the scroll
    // hint inactive when null), the list's scroll fraction, then Show sampled at its end.
    internal sealed class DeskData
    {
        public string Heading, Hint, TotalLabel, Total;
        public string[] Names, Values;
        public float Scroll;
    }

    // PlanetCard (G3c): what IHudPlanetCardView writes, then Show sampled at its end.
    internal sealed class PlanetData
    {
        public string Label, Name, Summary, RiskLabel, Risk;
    }

    // Loading (G3c): what IHudLoadingView writes (the hint inactive when null; #1523 G3g: the moon, and the weather
    // inactive when null; the contract name inactive when null), then Show sampled at its end.
    internal sealed class LoadingData
    {
        public string Status, Hint, Moon, Weather, Contract;
    }

    internal sealed class CardData
    {
        public string Title;
        public string Kind = "containmentbreach";   // the contract-<kind> icon sprite
        public string[] Objectives;     // bound to Rows/Objective0..; objectives not listed are hidden
        public int Done;                // the first `Done` objectives are done
        public string Side, Fault, Result;   // null = row hidden
        public float IntroSeconds = -1f;     // >= 0: sample the Intro clip there (clamped to its length)
    }

    // #1523 W8-2: a card that shows its belt only after it has settled once (the escalation). It binds EarlyObjective as its
    // single objective; the frame then writes the card's Objectives[0], shows the belt (the stand-in's Belt text, dock alpha 1)
    // and settles again, as Contracted re-reads the prefab renderer's height when the belt changes.
    internal sealed class EscalationData
    {
        public string EarlyObjective, Belt;
    }

    internal sealed class FrameData
    {
        public string Name;
        public VitalsData Vitals;       // null = Vitals not mounted
        public int HotbarSlots;         // 0 = Hotbar not mounted
        public bool HandsFull;          // P1: Hotbar/HandsFull shown (alpha 1); false = its authored alpha 0
        public bool Clock;
        public CardData Card;
        public string[] TipLines;       // ControlTips lines, null = ControlTips not mounted
        public string CursorText;
        public TipData[] Tips;
        public string[] Globals;
        public StatusData[] Statuses;
        public bool Scan;
        public ChatData Chat;           // null = Chat not mounted
        public string Belt;             // the AlertBelt stand-in's text in ContractCard/BeltDock, dock shown; null = dock at its authored alpha 0
        public RoundEndData RoundEnd;   // null = RoundEnd not mounted
        public QuotaData Quota;         // null = QuotaBanners not mounted
        public DeskData Desk;           // null = DeskSale not mounted
        public PlanetData Planet;       // null = PlanetCard not mounted
        public LoadingData Loading;     // null = Loading not mounted
        public EscalationData Escalation;   // null = the card never escalates; the dock follows Belt
    }

    // Rect: the element's rect. Ink: a TMP's ink. InkSubtree / VisualSubtree: one union box over the subtree.
    // Graphics: every visible graphic of the subtree on its own (Image / RawImage by drawn rect, TMP by ink).
    internal enum Kind { Rect, Ink, InkSubtree, VisualSubtree, Graphics }

    internal sealed class Operand
    {
        public string Path;             // pattern; every match is one element
        public Kind Kind;
        public Operand Also;            // union with this operand (first match of its pattern); box kinds only, not Graphics
    }

    // A pair (left element, right element) fails when any graphic of one intersects any graphic of the other beyond
    // Tol.OverlapPx: one line per failing pair, naming the graphic pair with the largest intersection. Every kind but
    // Graphics is one graphic per element.
    internal sealed class OverlapSet
    {
        public string Name;
        public string[] Frames;
        public Operand[] Left;
        public Operand[] Right;         // null: Left is compared pairwise within itself
        public bool SkipSameFirstWildcard;   // `Slot2/Selected` may cover `Slot2/Frame` (own slot allowed)
    }

    internal sealed class CentredPair
    {
        public string Subject; public Kind SubjectKind;
        public string Reference; public Kind ReferenceKind;
        public string Axes;             // "x", "y" (#1523 G3e) or "xy"
        public string[] Frames;
    }

    internal sealed class SquareRule { public string[] Paths; public string[] Frames; }

    internal enum EdgeMode { RightInset, MatchRect, RegionCentre, InsideX, InsideY, CoverTop, CoverBottom }

    internal sealed class EdgeRule
    {
        public string Path; public Kind Kind;
        public EdgeMode Mode;
        public float InsetPx;           // RightInset: element right == region right - InsetPx
                                        // InsideY: the floor between the element and Against's top and bottom edges
                                        // CoverTop / CoverBottom: the band's depth into its region
        public string Against;          // MatchRect: the element's rect must equal this element's rect
                                        // InsideX (#1523 G3a-2): the element's left and right edges lie within this element's rect
                                        // InsideY (#1523 G3e): its top and bottom edges lie at least InsetPx inside this element's rect
                                        // RegionCentre (#1523 G3a): the element's centre == its region's centre, both axes;
                                        // #1523 G3k: plus OffsetPx, and its size == SizePx when that is set (1080p px, x
                                        // right, y down, scaled with the canvas: 1.125 times at 2560x1080)
                                        // CoverTop / CoverBottom (#1523 G3g): an opaque, visible graphic whose rect spans its
                                        // region's width and holds its top (bottom) edge, its inner edge InsetPx into the
                                        // region; contain skips it (it lies past the region by design)
        public Vector2 OffsetPx, SizePx;
        public string[] Frames;
        public bool Scaled;             // RightInset only: InsetPx is 1080p px scaled with the canvas to this screen (as RegionCentre's OffsetPx), not screen px (#1523)
    }

    // gap (#1523 W1c): the clear distance from A's far edge to B's near edge along Axis ("x": A left of B; "y": A above
    // B, screen y down). MinPx >= 0: the gap is at least MinPx (a floor, no tolerance). MaxPx >= 0 (P1): the gap is at
    // most MaxPx (a ceiling, no tolerance). EqualTo: the gap equals the gap of the named rule, measured earlier in the
    // same frame, within Tol.EdgePx. Paths are exact; an inactive end skips.
    internal sealed class GapRule
    {
        public string Name;
        public string A; public Kind AKind;
        public string B; public Kind BKind;
        public string Axis;
        public float MinPx = -1f;
        public float MaxPx = -1f;
        public string EqualTo;
        public string[] Frames;
    }

    internal sealed class PlateRule { public string Scope, Child; }

    // text (#1523 P1): the element's TMP text equals Expected (ordinal), for a label the mod never writes, so the authored
    // text is what players see. The path is exact; the element must be active and visible in each listed frame.
    internal sealed class TextRule { public string Path, Expected; public string[] Frames; }

    // mask (#1523 G3c): the element carries an enabled RectMask2D and its rect lies inside Plate's (Tol.ContainPx), so what
    // it clips never leaves the plate. Paths are exact. Text-fit, contain and Graphics operands judge a masked graphic as
    // drawn (clipped), and a graphic the mask hides entirely is not drawn.
    internal sealed class MaskRule { public string Path, Plate; public string[] Frames; }

    // cap (#1523 G3c-2, G3c-3): the element's cap height as drawn (its font's H at its first visible glyph's scale, projected
    // to the screen) equals Of's within TolPx. Paths are exact; both must be active and visible in each listed frame.
    internal sealed class CapRule { public string Path, Of; public float TolPx; public string[] Frames; }

    // card-width: the drawn card's width W in 1080p px equals the rule's ExpectWidthPx, a point on the Step grid
    // between MinWidth and PlateWidth. The card has no padding: every visible text under Scopes ends at or inside its right
    // edge (slack >= 0). A rule that expects less than PlateWidth (no line wraps) also bounds the slack: slack <= Step +
    // Tol.InkInRectPx, so the card is no more than one step wider than its widest line (and the last glyph's bearing).
    // Tolerance Tol.EdgePx on the floor and the width. Plate names the card's drawn rect (Frame).
    internal sealed class CardWidthRule { public string Plate; public string[] Scopes; public float ExpectWidthPx; public string[] Frames; }

    // plate-contains-rows: the card's drawn rect (Frame) reaches at least the bottom of Rows plus the card's
    // authored bottom margin (the Header's top inset, HudContractCardPrefabRenderer's margin; 0), within Tol.EdgePx: the height
    // Contracted gives the host (Plate and Frame stretch to it) holds every row. Text is a row's text that must have wrapped to
    // at least MinLines lines (TMP lineCount), so the frame cannot pass because the row happened to fit on one line (MinLines 0 =
    // no wrap rule). Plate names the drawn rect.
    internal sealed class CardContainRule { public string Card, Plate, Rows, Text; public int MinLines; public string[] Frames; }

    // clear: the element, when active, draws nothing: no enabled graphic on it has an effective alpha above zero (the card's
    // Plate keeps the card's rect and has no fill). Paths are exact.
    internal sealed class ClearRule { public string Path; public string[] Frames; }

    // ---------------------------------------------------------------- strings (worst-case, real)

    // Steam names are at most 32 characters; the player-body scan header is "Body of " + the name.
    internal const string PlayerName = "CompanyEmployeeNumberTwelveThree";   // PlayerControllerB.cs:7049-7050
    internal const int PlayerNameLength = 32;

    internal static readonly string[] Objectives4 =
    {
        // DefuseContract.cs:301 + :276-280 (done). Layout stress: Contracted publishes at most 3 rows; these are its 4 longest real rows.
        "Ask Field Support on the ship which explosive is armed \u00B7 DETONATION \u00B7 05:00",
        // LguContractObjectiveLines.cs:95-117
        "Locate the device \u00B7 SERIAL \u00B7 PENDING \u00B7 DEADLINE \u00B7 05:00",
        // PestControlContract.cs:142
        "Lure a monster onto the platform and drop the cage",
        // LguContractObjectiveLines.cs:73-84
        "Place the ritual items \u00B7 DEMON \u00B7 POLTERGEIST 0/3",
    };

    internal static readonly string[] Objectives2 =
    {
        // DefuseContract.cs:275-304, ContractHudCardSource.cs:169-176 (reachable Defuse advance; row 0 done)
        "Locate the armed explosive \u00B7 DETONATION \u00B7 05:00",
        "Ask Field Support on the ship which explosive is armed \u00B7 DETONATION \u00B7 05:00",
    };

    // MoonContractCatalog.cs:56, ContractHUDManager.cs:1462-1478
    internal const string TitleRest = "CONTAINMENT BREACH";
    // ContractResultNotification.cs:20
    internal const string TitleResult = "CONTAINMENT BREACH \u00B7 SUCCESSFUL";
    // SideObjectiveCopyTable.cs:127
    internal const string Side = "Stabilise the water pressure 0/3";
    // ContractHudCardSource.cs:192-194, SideObjectiveLocalPolicy.cs:25; prefix FAILURE per the 2026-10-23 playtest wording
    // (Lawson, D5), which slice P2 sets in that constant.
    internal const string Fault = "FAILURE \u00B7 SHIP POWER: Install the battery outside";
    // MoonContractRoundEndState.cs:1411-1434 (5 lines)
    internal const string Result =
        "QUOTA REDUCED \u00B7 $1234\nNEW QUOTA \u00B7 $12345\nCASUALTIES \u00B7 4 casualties: -80% (0 bodies recovered)\n" +
        "FINE TOTAL \u00B7 DUE: $9876\nCREDITS \u00B7 $12345 -> $2469 (-$9876)";

    // The 2026-10-23 playtest's one-line card (04-contract-card-wide.png). MoonContractCatalog.cs:102,
    // WasteDisposalContract.cs:243.
    internal const string TitleOneLine = "WASTE DISPOSAL";
    internal const string ObjectiveOneLine = "Locate the waste incinerator";

    // The two-lines-belt frame's Pest Control card: the title is MoonContractCatalog.cs:102; the objective is the
    // capture row, PestControlObjectiveLines.cs:32-33 with the counter ContractHudObjectivePresentation.cs:121 appends from
    // 2 captures up (the A-tier count of 3, ContractRiskBalanceSchemas.cs:66), 54 glyphs, which wraps to two lines in the 560 px
    // card's 536 px text column (the layout log's ink: 10.13 px a glyph); the one-line objective is
    // PestControlObjectiveLines.cs:31, the card's text before the escalation belt rises.
    internal const string TitlePestControl = "PEST CONTROL";
    internal const string ObjectivePestTrap = "Lure a monster onto the platform and drop the cage 0/3";
    internal const string ObjectivePestLocate = "Locate the containment cage";
    // WasteDisposalContract.cs:252, :255 (its counter is ContractHudObjectivePresentation.cs:121's done/total), :260 and
    // MoonContractState.cs:218: Waste Disposal's four rows, the first done.
    internal static readonly string[] ObjectivesFour =
    {
        "Locate the waste incinerator",
        "Load scrap into the chamber 2/5",
        "Start the burn cycle",
        "Return to orbit",
    };

    // #1523 P3: Core's width rule (src/Y4NGZCore/Experience/UITheme/HudContractCardWidth.cs), 1080p px, recorded once
    // for the card-width rules. The card has no padding, so a width is its widest line.
    internal static class CardWidth
    {
        internal const float StepPx = 40f;
        internal const float MinWidthPx = 320f;
        internal const float PlateWidthPx = 560f;
    }

    // The prompt clearance between the card's bottom and the control tips (ContractHUDManager.cs:125 LiveCardPromptClearance),
    // screen px (both screens are 1080 px high).
    internal const float PromptClearancePx = 18f;

    // #1523 G3e: Core's chat width step (src/Y4NGZCore/Experience/UITheme/HudChatWidth.cs), 1080p px; BindChat repeats
    // the rule, at most UiThemesGroup3Author.ChatMaxWidth.
    internal static class ChatWidth
    {
        internal const float StepPx = 16f;
    }

    // ControlTips, Line0..Line11 top to bottom.
    internal static readonly string[] TipLines =
    {
        "[ At least two players needed to start! ]",   // StartMatchLever.cs:342
        "(Cannot hold until ship has landed)",         // PlayerControllerB.cs:7887
        "Drop Congregation long knife : [G]",          // HUDManager.cs:3156 + mod item names
        "Drop Congregation drumstick : [G]",           // HUDManager.cs:3156 + mod item names
        "Drop Small Caliber Rounds : [G]",             // HUDManager.cs:3156 + mod item names
        "Drop Blacksite stun baton : [G]",             // HUDManager.cs:3156 + mod item names
        "Drop near Shadow Raid container",             // BreachDrillItemRegistry.cs:214
        "Drop Homemade flashbang : [G]",               // HUDManager.cs:3156
        "Turn safety off: [D-pad down]",               // ShotgunItem.cs:389, HUDManager.cs:3174
        "Drop Extension ladder : [G]",                 // HUDManager.cs:3156
        "Drop Magnifying glass : [G]",                 // HUDManager.cs:3156
        "Throw grenade: [R-Trigger]",                  // StunGrenadeItem.cs:36
    };

    internal const string CursorText = "[ At least two players needed to start! ]";   // StartMatchLever.cs:342

    // Notifications (vanilla file:line from the decompile).
    internal static readonly TipData[] Tips =
    {
        // Terminal.cs:1481
        new TipData { Header = "Welcome back!", Body = "You have been reimbursed for your previously bought tools. If you want them back, you will have to buy them.", Warning = false },
        // StormyWeather.cs:249,257
        new TipData { Header = "ALERT!", Body = "Drop your metallic items now! A static charge has been detected. You have seconds left to live.", Warning = true },
        // PlayerControllerB.cs:2621
        new TipData { Header = "Equipped to utility belt!", Body = "Press TAB to select the utility belt. This can only hold one-handed tools.", Warning = false },
    };

    // Displayed body = "NOTICE" + two spaces + text (NotificationThemeRules.cs:39,86-95).
    internal static readonly string[] Globals =
    {
        "NOTICE  Found journal entry: 'Sounds behind the wall'",   // HUDManager.cs:2084,2112
        "NOTICE  New creature data sent to terminal!",             // HUDManager.cs:2029,2057
        "NOTICE  Found journal entry: 'Swing of things'",          // HUDManager.cs:2084
    };

    internal static readonly StatusData[] Statuses =
    {
        new StatusData { Header = "HIGH FEVER DETECTED!!!", Body = "FOREIGN BODIES DETECTED!!!\nIRREGULAR BRAINWAVE DETECTED!!!" },   // CadaverGrowthAI.cs:1584
        new StatusData { Header = "HEALTH RISK!", Body = "Air filter overwhelmed by particulates;\n\nFilter quality: 100%" },         // CadaverGrowthAI.cs:1315
        new StatusData { Header = "HEALTH RISK!", Body = "Air filter overwhelmed by particulates;\n\nFilter inoperative!" },          // CadaverGrowthAI.cs:1311
    };

    // Chat: vanilla's two history formats (HUDManager.cs:1089): a player line (name: 'message') and a system line. The
    // longest name (PlayerName) and a 50-character message (the chat field's limit, not in the decompile); vanilla keeps
    // 4 lines (HUDManager.cs:1078), here 2 so the log stays clear of 3 statuses. Vanilla wraps the name and the message
    // in colour tags; they change no glyph metric, and text-fit counts raw characters, so the fixture leaves them out.
    internal const string ChatHint = "Press \"/\" to talk.";

    internal static readonly ChatData Chat = new ChatData
    {
        Log = PlayerName + ": 'Is anyone still inside? The ship leaves at midnight'\n" +
              PlayerName + " was left behind.",
        Hint = ChatHint,
    };

    // G3e (2026-10-24 playtest): the chat alone over the vitals, the hotbar and the clock. Join: two short lines, so the
    // box narrows to the wider one. Long: one 120-character line (a modded chat field or a long system line; vanilla's
    // stops at 50), wider than the box at its widest (UiThemesGroup3Author.ChatMaxWidth), so it wraps there. Stack:
    // vanilla's four history lines at their longest (the longest name and a 50-character message), the last the
    // 120-character line; each wraps once.
    private const string ChatLong = PlayerName + ": 'Two of us are pinned down by the fire exit, bring the shovel and all the flashlights'";
    internal static readonly ChatData ChatJoin = new ChatData { Log = "Lawson joined the ship.\nLawson: 'hi'", Hint = ChatHint };
    internal static readonly ChatData ChatLongLine = new ChatData { Log = ChatLong, Hint = ChatHint };
    internal static readonly ChatData ChatStack = new ChatData
    {
        Log = PlayerName + ": 'Ship is full, heading back to the terminal room!!!'\n" +
              PlayerName + ": 'Bracken by the main entrance, take the side door!!'\n" +
              PlayerName + ": 'Who has the key? Locked door by the north stairs!!'\n" +
              ChatLong,
        Hint = ChatHint,
    };

    // RoundEnd (G3a). The rows come from Company's report preview sample (src/Y4NGZCompany/Contracts/_Shared/
    // PerformanceReportPreviewSample.cs, `Sample:` below): its names, Coroner's cause and its ledger row's sources. G3h:
    // each in the column form the view writes (HudRoundEndPrefabAttachment.SplitColumnNotes): no "Notes:" heading,
    // Contracted's ledger lines as PerformanceReportXpLedger composes them ("> " + label + ": N XP", a label shortened to
    // one line, then "> Other: N XP"; PerformanceReportXpLedger.cs:259-297) and the closing "> Shift total: N XP" moved
    // to Total, the notes capped at 6 lines for four players and 8 for two ("+N more" past the cap).
    private const string CoronerCause =
        "Cause of Death:\n* Dragged off into the dark by a Bracken while carrying the apparatus back out.";             // Sample:67-68
    // Sample:177-203's ledger row: its six largest sources, recorded order, then the remainder (#1201 hides the crew share).
    private const string LedgerLines =
        "> Containment Breach: 120 XP\n> Survived the third: 45 XP\n> $1,284 scrap delivered: 80 XP\n> 3 hostiles killed: 36 XP\n" +
        "> Recovered a crewmate's: 25 XP\n> 8m 12s inside the: 18 XP\n> Other: 74 XP";
    private const string LedgerTotal = "SHIFT TOTAL  428 XP";

    internal static readonly RoundRowData[] ReportRows4 =
    {
        // The ledger slot (Sample:213) under the longest Steam name: seven lines, capped at six.
        new RoundRowData { Name = PlayerName, State = "card-done", Total = LedgerTotal,
            Notes = "> Containment Breach: 120 XP\n> Survived the third: 45 XP\n> $1,284 scrap delivered: 80 XP\n> 3 hostiles killed: 36 XP\n> Recovered a crewmate's: 25 XP\n+2 more" },
        // Coroner's two-line cause over six sources (eight lines): capped at six.
        new RoundRowData { Name = "Mira Castellanos-Whitfield", State = "card-failed", Total = "SHIFT TOTAL  112 XP",                   // Sample:233-238
            Notes = CoronerCause + "\n> $120 scrap delivered: 25 XP\n> Planted 3 survey beacons: 45 XP\n> 2 hostiles killed: 24 XP\n+3 more" },
        new RoundRowData { Name = "Dex", State = "card-done", Total = "SHIFT TOTAL  140 XP",                                             // Sample:248-254
            Notes = "> $206 scrap delivered: 45 XP\n> Planted 3 survey beacons: 45 XP\n> 2m 37s through the: 10 XP\n> Survived the shift: 32 XP\n> Other: 8 XP" },
        new RoundRowData { Name = "xX_NightShiftJanitor_Xx", State = "card-warning", Total = "SHIFT TOTAL  6 XP",                         // Sample:264-269
            Notes = "> Died outside; cause unknown.\n> 1m 12s inside the: 6 XP" },
    };

    // G3h: two players, under the two-player cap of 8: the whole ledger, and Coroner's cause over three sources.
    internal static readonly RoundRowData[] ReportRows2 =
    {
        new RoundRowData { Name = PlayerName, State = "card-done", Total = LedgerTotal, Notes = LedgerLines },
        new RoundRowData { Name = "Mira Castellanos-Whitfield", State = "card-failed", Total = "SHIFT TOTAL  76 XP",
            Notes = CoronerCause + "\n> $120 scrap delivered: 25 XP\n> Planted 3 survey beacons: 45 XP\n> Other: 6 XP" },
    };

    // G3h: the 2026-10-25 playtest's one-player Contracted report (report-contracted-g3e.png) under the longest Steam name.
    internal static readonly RoundRowData[] ReportRows1 =
    {
        new RoundRowData { Name = PlayerName, State = "card-done", Total = "SHIFT TOTAL  139 XP",
            Notes = "> Found $390 of scrap: 21 XP\n> Delivered $342: 86 XP\n> Survived the shift: 32 XP" },
    };

    // G3h: a vanilla report: vanilla's three notes at most (HUDManager.cs:2531), its longest (StartOfRound.cs:3148-3174),
    // and no shift total.
    internal static readonly RoundRowData[] ReportRows1Vanilla =
    {
        new RoundRowData { Name = PlayerName, State = "card-done",
            Notes = "* The laziest employee.\n* The most paranoid employee.\n* Sustained the most injuries." },
    };

    // Everyone dead: the preview's death line (Sample:237). G3e: a solo wipe, one column shorter than the all-dead lanes,
    // so the band's room is Rows' minimum height and the lanes must still fit their cover.
    internal static readonly RoundRowData[] AllDeadRows =
    {
        new RoundRowData { Name = PlayerName, Notes = "> Died outside; cause unknown.", State = "card-failed" },
    };

    internal const string ReportTitle = "PERFORMANCE REPORT";   // vanilla's header (the prefab's authored text); a consumer may rewrite it
    // G3e: Contracted's themed title is the contract's name, its outcome on the stamp (ContractPerformanceReportUi.
    // RoundEndTitle and RoundEndOutcome); the name and outcome are the 2026-10-24 playtest's.
    internal const string ContractTitle = "BLACKOUT AUDIT", OutcomeSuccess = "SUCCESSFUL", OutcomeFailure = "FAILURE";
    // #1684: a grade is one letter, S A B C D F, vanilla's (HUDManager.cs:2548-2591: F with every player dead, B at score 1,
    // S at 3) and the host's alike (PerformanceReportGrade.cs:21). Each is one 0.6 em advance in the monospaced Plex face,
    // so the top grade stands in for any.
    internal const string GradeTop = "S", GradeSample = "B", GradeLowest = "F";

    // G3a-2: Contracted replaces vanilla's collected line and grade with its own bottom row. #1684 S5: five cells, SCRAP,
    // CONTRACT, CASUALTIES, QUOTA and GRADE, so the view fills Cell0..3 and the pinned Cell5 and leaves Cell4 inactive
    // (HudRoundEndPrefabRenderer.ReplayReport). Each plain cell is the legacy row's heading, value and qualifier band
    // (ContractPerformanceReportUi.FillRoundEndFooterCells, ResolveQualifierText): SCRAP over RECOVERED
    // (ContractPerformanceReportUi.CreateCollectedBox); CONTRACT a word, SUCCESS, FAILURE or NONE, and CASUALTIES the
    // death count, neither with a qualifier (PerformanceReportCells.cs:21-48); QUOTA the revised quota with none (:51-67);
    // the grade cell never carries one (ReplayReport). The widest values: the themed cells' format
    // (ContractPerformanceReportUi.FormatFinalAmount: "collected/total" and the quota bare, no currency mark) at five
    // digits, a late-run quota; FAILURE, as wide as SUCCESS; and a crew's casualty count.
    internal static readonly FooterCellData[] FooterCellsWidest =
    {
        new FooterCellData { Label = "SCRAP", Value = "12450/13300", Qualifier = "RECOVERED" },
        new FooterCellData { Label = "CONTRACT", Value = "FAILURE" },
        new FooterCellData { Label = "CASUALTIES", Value = "3" },
        new FooterCellData { Label = "QUOTA", Value = "13300" },
        new FooterCellData { Label = "GRADE", Value = GradeTop, IsGrade = true },
    };

    // G3e: the 2026-10-24 playtest's Contracted report (report-contracted.png): four cells and the grade. #1684: in the
    // five-cell row's words, its grade the host's rule on those figures (scrap 0/1330 -1, no deaths +1, success +1: B).
    internal static readonly FooterCellData[] FooterCellsContract =
    {
        new FooterCellData { Label = "SCRAP", Value = "0/1330", Qualifier = "RECOVERED" },
        new FooterCellData { Label = "CONTRACT", Value = "SUCCESS" },
        new FooterCellData { Label = "CASUALTIES", Value = "0" },
        new FooterCellData { Label = "QUOTA", Value = "160" },
        new FooterCellData { Label = "GRADE", Value = "B", IsGrade = true },
    };

    // G3e: a vanilla report (HudRoundEndVanillaSource): vanilla's collected line, "numerator / denominator" with no
    // qualifier, and its grade letter.
    internal static readonly FooterCellData[] FooterCellsVanilla =
    {
        new FooterCellData { Label = "COLLECTED", Value = "12450 / 13300" },
        new FooterCellData { Label = "GRADE", Value = GradeSample, IsGrade = true },
    };

    internal static readonly FooterCellData[] FooterCellsAllDead =
    {
        new FooterCellData { Label = "COLLECTED", Value = "0 / 1690" },
        new FooterCellData { Label = "GRADE", Value = GradeLowest, IsGrade = true },
    };

    // The other panels. The fines are the CASUALTIES and FINE TOTAL values of the contract card's Result fixture
    // (MoonContractRoundEndState.cs:1411-1434), as vanilla's penalty line and total carry them. The fines header, the rank
    // and XP counter and the fired lines are uncited placeholders (no decompile in this slice): plausible worst cases.
    internal const string FinesTitle = "FINES";
    internal const string FinesLine = "4 casualties: -80%\n(0 bodies recovered)";
    internal const string FinesTotal = "DUE: $9876";
    internal const string Rank = "PART-TIMER";
    internal const string Xp = "1,243 / 2,000 XP";
    internal const float XpFill = 0.73f;
    // G3h: the gain stamp (the 2026-10-25 playtest's 1-player shift total) and the next-rank line in the brief's shape.
    internal const string XpGain = "+139 XP";
    internal const string XpNext = "NEXT: EMPLOYEE  757 XP";
    internal const string FiredTitle = "YOU ARE FIRED.";
    internal const string FiredBody = "Days on the job: 12\nScrap value collected: $4,512\nEmployees lost: 7\nSteps taken: 21,040";

    // QuotaBanners (G3c). The captions and the overtime line are uncited placeholders (no decompile in this slice): the
    // days caption in the "DAYS LEFT" style, vanilla's new-quota label, and an overtime line in the shape vanilla is
    // believed to print (unverified). The amounts are the brief's worst cases: two digits of days, a seven-figure quota.
    internal const string DaysUrgent = "1", DaysCalm = "12", DaysLabel = "DAYS LEFT";
    internal const string QuotaLabel = "NEW PROFIT QUOTA", QuotaWorst = "$1,234,567";
    internal const string Overtime = "Overtime bonus: $1,234,567";
    internal const string QuotaMet = "QUOTA REACHED!";

    // DeskSale (G3c). 16 rows (the renderer's cap) of vanilla scrap names, longest first, each at the brief's worst value.
    // The names are recalled, not cited (no decompile in this slice), as are the heading, the scroll hint and the total's
    // caption (placeholders); the total is the 16 values' sum.
    internal static readonly string[] DeskNames16 =
    {
        "Homemade flashbang", "Magnifying glass", "Whoopie cushion", "Cookie mold pan", "Perfume bottle", "Steering wheel",
        "Jar of pickles", "Kitchen knife", "Laser pointer", "Cash register", "V-type engine", "Rubber Ducky",
        "Plastic fish", "Chemical jug", "Garbage lid", "Control pad",
    };
    internal const string DeskValue = "$9,999", DeskTotal16 = "$159,984";
    internal const string DeskHeading = "SALE", DeskHint = "MORE ITEMS BELOW", DeskTotalLabel = "TOTAL";
    // desk-16 is sampled half scrolled, so the window clips a row at its top and its bottom.
    internal const float DeskScroll = 0.5f;

    // PlanetCard (G3c; #1523 G3g: vanilla copy). The view writes vanilla's header split at its caption
    // (StartOfRound.cs:2907, "CELESTIAL BODY: " + PlanetName), the moon's LevelDescription (:2909) and its riskLevel (:2910)
    // under the mod's HAZARD LEVEL: caption. Each moon's name, description and risk are its SelectableLevel's
    // (AssetRipperOutput/ExportedProject/Assets/MonoBehaviour/<Moon>Level.asset, lines 20-23). planet-card carries
    // Experimentation, the widest vanilla name, whose CONDITIONS line wraps at 1920 px (hazard D); planet-card-short
    // Embrion, every line one line (hazard S).
    internal const string PlanetLabel = "CELESTIAL BODY:", PlanetRiskLabel = "HAZARD LEVEL:";
    internal const string PlanetNameLong = "41 Experimentation", PlanetRiskLong = "D";
    internal const string PlanetSummaryLong = "POPULATION: Abandoned\nCONDITIONS: Arid. Thick haze, worsened by industrial artifacts.\nFAUNA: Dominated by a few species.";
    internal const string PlanetNameShort = "5 Embrion", PlanetRiskShort = "S";
    internal const string PlanetSummaryShort = "POPULATION: Abandoned\nCONDITIONS: Desolate, made of amethyst.\nFAUNA: Embrion is devoid of biological life.";

    // Loading (G3c; #1523 G3g: the letterbox). The status is vanilla's loading text: LOADING WORLD... (StartOfRound.cs:
    // 831-832) and the seed line (RoundManager.cs:1179-1180) at eight digits. The moon is PlanetName as the presenter
    // writes it (the prefab sets it in upper case) and the weather the presenter's words for currentWeather: the widest,
    // DUST CLOUDS, beside the widest name; CLEAR (None) beside the shortest. The hint stays empty, as the presenter leaves it.
    // The contract name is DisplayName in upper case: the longest Contracted catalogue name (CONTAINMENT BREACH, 18
    // characters) beside the longest moon and weather, and the no-contract name (SALVAGE) beside the shortest.
    internal const string LoadingWorld = "LOADING WORLD...", LoadingSeed = "Random seed: 12345678";
    internal const string LoadingMoonLong = "41 Experimentation", LoadingWeatherLong = "DUST CLOUDS";
    internal const string LoadingMoonShort = "5 Embrion", LoadingWeatherShort = "CLEAR";
    internal const string LoadingContractLong = "CONTAINMENT BREACH", LoadingContractShort = "SALVAGE";

    // Hotbar icons, slots 0-2, from Assets/LethalCompany/Game/Textures/Sprites/<name>.asset (left disabled when the asset does not load).
    internal const string IconFolder = "Assets/LethalCompany/Game/Textures/Sprites/";
    internal static readonly string[] HotbarIcons = { "FlashlightIcon", "ShovelIcon", "KeyIcon" };

    internal const string ClockTime = "11:59 PM";
    internal const float ClockTapeU = 90f / 360f;

    // Contracted's AlertBelt stand-in in ContractCard/BeltDock (#1523 W1c brief item 3, sample text). Coordinator ruling: one
    // phrase of the sample, so the dock chrome is checked against a line that fits; the live marquee overflows behind
    // Contracted's mask. Drawn in the card's row face (RowSize), an assumption, not Contracted's measured belt size.
    internal const string BeltSample = "STRANGER \u00B7 SURVIVE THE HUNT";

    // The game's tips height budget (W1b PromptPrefabReplay hides the first line whose rows do not fit, and every line
    // after it; IHudControlTipsView.LineRows). Coordinator ruling (W1c): the budget runs from the tips column top to the
    // top of the lanes under the column, less this gap (screen px at 1080). The formula is read from the brief, not
    // W1b's code; the 12-line fixture is a stress state, so its tail hides where the lanes leave no room.
    internal const float TipsLaneGapPx = 8f;

    // ---------------------------------------------------------------- scan

    // `Value $n` per ScanPrefabRules.cs:85-92. Total: vanilla clamps the total at 10000 (HUDManager.cs:1740-1741).
    internal const string ScanTotal = "TOTAL $10000";

    // Grid columns fx = -0.40, -0.15, 0.10, 0.35; rows fy = 0.30, 0.05, -0.20, each a node's centre. Nodes 1, 3, 5, 7 are the
    // partners of the four CLOSE PAIRS (0-1, 2-3, 4-5, 6-7): same anchor as their pair mate, offset in screen px (+20,0),
    // (0,+20 down), (+14,+14), (-20,0), so the tag layout has to move their tags apart.
    // The player-body node sits alone at (-0.45, -0.40); its 40-char header is the widest tag.
    internal static readonly NodeData[] ScanNodes =
    {
        new NodeData { Header = "Homemade flashbang", Sub = "Value $999", Class = 0, Fx = -0.40f, Fy = 0.30f },
        new NodeData { Header = "Magnifying glass", Sub = "Value $999", Class = 0, Fx = -0.40f, Fy = 0.30f, OffsetPx = new Vector2(20f, 0f) },
        new NodeData { Header = "Whoopie cushion", Sub = "Value $999", Class = 0, Fx = -0.15f, Fy = 0.30f },
        new NodeData { Header = "Perfume bottle", Sub = "Value $999", Class = 0, Fx = -0.15f, Fy = 0.30f, OffsetPx = new Vector2(0f, 20f) },
        new NodeData { Header = "Jar of pickles", Sub = "Value $999", Class = 0, Fx = 0.10f, Fy = 0.30f },
        new NodeData { Header = "Steering wheel", Sub = "Value $999", Class = 0, Fx = 0.10f, Fy = 0.30f, OffsetPx = new Vector2(14f, 14f) },
        new NodeData { Header = "Cash register", Sub = "Value $999", Class = 0, Fx = 0.35f, Fy = 0.30f },
        new NodeData { Header = "Laser pointer", Sub = "Value $999", Class = 0, Fx = 0.35f, Fy = 0.30f, OffsetPx = new Vector2(-20f, 0f) },
        new NodeData { Header = "V-type engine", Sub = "Value $999", Class = 0, Fx = -0.40f, Fy = 0.05f },
        new NodeData { Header = "Large axle", Sub = "Value $999", Class = 0, Fx = -0.15f, Fy = 0.05f },
        new NodeData { Header = "Bunker Spider", Sub = "", Class = 2, Fx = 0.10f, Fy = 0.05f },
        new NodeData { Header = "Hoarding bug", Sub = "", Class = 2, Fx = 0.35f, Fy = 0.05f },
        new NodeData { Header = "SHIP BATTERY", Sub = "apparatus required", Class = 1, Fx = -0.40f, Fy = -0.20f },          // ExternalBatteryStation.Visuals.cs:557-559
        new NodeData { Header = "MAIN ENTRANCE", Sub = "", Class = 1, Fx = -0.15f, Fy = -0.20f },
        new NodeData { Header = "CCTV Camera", Sub = "facility surveillance", Class = 1, Fx = 0.10f, Fy = -0.20f },        // CCTVCamera.cs:158,171
        new NodeData { Header = "Body of " + PlayerName, Sub = "Cause of death: Electrocution", Class = 1, Fx = -0.45f, Fy = -0.40f },   // PlayerControllerB.cs:7049-7050
    };

    // ---------------------------------------------------------------- frames

    internal const string FrameRest = "rest", FrameHurt = "hurt", FrameLanes = "lanes", FrameResult = "result", FrameScan = "scan";
    internal const string FrameIntro0 = "intro-0.0", FrameIntro3 = "intro-0.3", FrameIntroEnd = "intro-end", FrameOneLine = "oneline";
    internal const string FrameReport4 = "report4", FrameReport2Contract = "report2-contract", FrameReport1Contract = "report1-contract";
    internal const string FrameReport1Vanilla = "report1-vanilla", FrameAllDead = "report-alldead";
    internal const string FrameFines = "fines", FrameXpRank = "xprank", FrameFired = "fired";
    // G3h: the XP panel as a Core without the next-rank and gain sources draws it (both lines disabled).
    internal const string FrameXpRankBare = "xprank-bare";
    internal const string FrameQuotaUrgent = "quota-days-urgent", FrameQuotaCalm = "quota-days-calm", FrameQuotaNew = "quota-new";
    internal const string FrameDesk16 = "desk-16", FrameDesk3 = "desk-3";
    internal const string FramePlanetLong = "planet-card", FramePlanetShort = "planet-card-short";
    internal const string FrameLoadingWorld = "loading-world", FrameLoadingSeed = "loading-seed";
    internal const string FrameChatJoin = "chat-join", FrameChatLong = "chat-long", FrameChatStack = "chat-stack";
    // The Pest Control card settled with a one-line objective, then given the 54-glyph capture row and the belt.
    internal const string FrameTwoLinesWithBelt = "two-lines-belt";
    // The four-row Waste Disposal card with the control tips: tall enough that the tips' authored top reaches it.
    internal const string FrameFourRows = "four-rows";

    // G3c: UiThemesGroup3ShipScreens' gaps (px at 1080p), recorded once for the gap rules: the lanes' layout spacing, and
    // the floor between each panel's top hairline and its first lane's ink.
    internal static class ShipPx
    {
        internal const float LaneGap = 8f, RuleClear = 16f;
    }

    // G3c: DeskSale's floors (px at 1080p): a rule's clearance to the ink beside it and between two text lines, both
    // judged on ink, and the authored 7 px (heading rule) and 8 px (total rule) between a rule and the rows window.
    internal static class DeskPx
    {
        internal const float RuleClear = 6f, LineGap = 4f, WindowGap = 7f;
    }

    // G3c: PlanetCard's floors (px at 1080p): the card's lines are 10 px apart by layout, and every line keeps at least 6 px
    // of ink clear of the next line or rule; the plate sits at least 16 px under the vitals' lowest graphic (18 authored).
    // #1523 G3g: the hazard stamp keeps at least 16 px of ink clear of the summary (24 authored between the summary's wrap
    // margin and the stamp's rect) and its ink stays at least the card's 20 px padding inside the frame, less tolerance.
    internal static class PlanetPx
    {
        internal const float LineClear = 6f, HudClear = 16f, StampClear = 16f, Pad = 20f;
    }

    // #1523 G3g: Loading's letterbox (screen px; both frames are 1080 px high). Each band reaches 14 % of the screen's
    // height into it (151.2 px); every text and the ticker keep at least 24 px clear of the band's inner edge; the dot
    // keeps at least 8 px of ink clear of the moon and the weather; the status keeps at least 48 px clear of the ticker.
    // The contract name's rect ends Inset in from the screen's right edge, mirroring the Moon's left inset (Inset is
    // 64 px at 1080p, scaled with the canvas to the screen), and keeps at least ContractClear px of ink clear of the weather.
    internal static class LoadingPx
    {
        internal const float BandPx = 151.2f, BandClear = 24f, LineClear = 8f, StatusClear = 48f, ContractClear = 48f, Inset = 64f;
    }

    // G3a: UiThemesGroup3Author's RoundEnd gaps (px at 1080p; they grow with the canvas scale at 2560x1080, so floors
    // hold at both screens), recorded once for the gap rules: between the report's rules, rows and columns, the meter
    // tiles and their lines (G3a-2 cells; G3e: the stamp's band gap, the tiles' gap, the bottom padding) and the panels'
    // stacks. G3h: a crew column's line gap (name, rule, notes, total), the state icon's gap to the name and the columns'
    // gap (the tiles'). #1523 G3k: the XP card (UiThemesGroup3Author.XpCardCentre and XpCardSize, vanilla's LevelUpBox
    // rounded; y down here), the gap round its bar and the floor between the card's edges and its ink (authored about
    // 27 px over the rank's caps and 28 under the counter's baseline, less a descender).
    internal static class RoundEndPx
    {
        internal const float RuleGap = 10f, RowGap = 14f, ColGap = 16f, LaneGap = 8f, StackGap = 16f, CellLine = 4f;
        internal const float BandGap = 12f, TileGap = 24f, PadV = 28f;
        internal const float ColumnLine = 8f, IconGap = 12f;
        internal const float XpGap = 10f, XpPad = 24f;
        internal static readonly Vector2 XpCardCentre = new Vector2(439f, 109f), XpCardSize = new Vector2(594f, 118f);
    }

    private static VitalsData VitalsRest() => new VitalsData { Hp = "100 HP", Weight = "0 lb", Pct = "", Health = 100, Ring = 1f, Charge = 0f, SilhouetteFill = 0f, Battery = false, Blink = false };

    // Hurt: speaking (mic on) and 0.05 s into a small hit, where the flash peaks.
    private static VitalsData VitalsHurt() => new VitalsData { Hp = "62 HP", Weight = "48 lb", Pct = "12%", Health = 62, Ring = 0.6f, Charge = 0.12f, SilhouetteFill = 0.38f, Battery = true, Blink = true, Mic = true, HitSeconds = 0.05f };

    private static CardData CardRest() => new CardData { Title = TitleRest, Objectives = Objectives4, Done = 1, Side = Side, Fault = Fault };

    private static CardData CardTwo(float intro) => new CardData { Title = TitleRest, Objectives = Objectives2, Done = 1, IntroSeconds = intro };

    internal static readonly FrameData[] Frames =
    {
        new FrameData { Name = FrameRest, Vitals = VitalsRest(), HotbarSlots = 4, HandsFull = true, Clock = true, Card = CardRest(), TipLines = TipLines, CursorText = CursorText, Belt = BeltSample },
        new FrameData { Name = FrameHurt, Vitals = VitalsHurt(), HotbarSlots = 8, HandsFull = true, Clock = true, TipLines = TipLines, Tips = Tips, Globals = Globals, Statuses = Statuses, Chat = Chat },
        new FrameData { Name = FrameLanes, Vitals = VitalsRest(), HotbarSlots = 8, Clock = true, Card = CardTwo(-1f), TipLines = TipLines, Tips = Tips, Globals = Globals, Statuses = Statuses, Chat = Chat, Belt = BeltSample },
        // The result state publishes the result title and the Result row only: rows, side and fault are hidden.
        new FrameData { Name = FrameResult, Vitals = VitalsRest(), HotbarSlots = 4, Clock = true,
            Card = new CardData { Title = TitleResult, Objectives = new string[0], Result = Result } },
        new FrameData { Name = FrameScan, Scan = true },
        // Intro clip sampled at 0, 0.3 and past its end (clamped to the clip length).
        new FrameData { Name = FrameIntro0, Card = CardTwo(0f) },
        new FrameData { Name = FrameIntro3, Card = CardTwo(0.3f) },
        new FrameData { Name = FrameIntroEnd, Card = CardTwo(1000f) },
        // A one-objective card, the belt shown, and the control tips (which stay below the card's prompt clearance).
        new FrameData { Name = FrameOneLine, Belt = BeltSample, TipLines = TipLines,
            Card = new CardData { Title = TitleOneLine, Kind = "wastedisposal", Objectives = new[] { ObjectiveOneLine } } },
        // Four rows: Waste Disposal's whole list with the tips, which the card's prompt clearance pushes down.
        new FrameData { Name = FrameFourRows, TipLines = TipLines,
            Card = new CardData { Title = TitleOneLine, Kind = "wastedisposal", Objectives = ObjectivesFour, Done = 1 } },
        // #1523 W8-2: the card settles on one line, then the objective that wraps and the belt arrive and it settles again.
        new FrameData { Name = FrameTwoLinesWithBelt, Escalation = new EscalationData { EarlyObjective = ObjectivePestLocate, Belt = BeltSample },
            Card = new CardData { Title = TitlePestControl, Kind = "pestcontrol", Objectives = new[] { ObjectivePestTrap } } },
        // G3a: the end-of-round screen alone, one frame per panel state (Show and Advance sampled at their ends). G3e:
        // report4 is a failed contract with every cell and the longest rows; report1-contract the playtest's successful
        // contract with one row; report1-vanilla and report-alldead (a solo wipe) vanilla reports (no stamp, the collected
        // line and grade). G3h: report2-contract two crew columns under every cell; report4's columns hit the 6-line cap.
        new FrameData { Name = FrameReport4, RoundEnd = new RoundEndData
            { Title = ContractTitle, Outcome = OutcomeFailure, OutcomeSuccess = false, Rows = ReportRows4, Cells = FooterCellsWidest } },
        new FrameData { Name = FrameReport2Contract, RoundEnd = new RoundEndData
            { Title = ContractTitle, Outcome = OutcomeSuccess, OutcomeSuccess = true, Rows = ReportRows2, Cells = FooterCellsWidest } },
        new FrameData { Name = FrameReport1Contract, RoundEnd = new RoundEndData
            { Title = ContractTitle, Outcome = OutcomeSuccess, OutcomeSuccess = true, Rows = ReportRows1, Cells = FooterCellsContract } },
        new FrameData { Name = FrameReport1Vanilla,
            RoundEnd = new RoundEndData { Title = ReportTitle, Rows = ReportRows1Vanilla, Cells = FooterCellsVanilla } },
        new FrameData { Name = FrameAllDead,
            RoundEnd = new RoundEndData { Title = ReportTitle, Rows = AllDeadRows, Cells = FooterCellsAllDead, AllDead = true } },
        new FrameData { Name = FrameFines, RoundEnd = new RoundEndData { Panel = "Fines", FinesTitle = FinesTitle, FinesLine = FinesLine, FinesTotal = FinesTotal } },
        new FrameData { Name = FrameXpRank, RoundEnd = new RoundEndData { Panel = "XpRank", Rank = Rank, Xp = Xp, Fill = XpFill, Gain = XpGain, Next = XpNext } },
        new FrameData { Name = FrameXpRankBare, RoundEnd = new RoundEndData { Panel = "XpRank", Rank = Rank, Xp = Xp, Fill = XpFill } },
        new FrameData { Name = FrameFired, RoundEnd = new RoundEndData { Panel = "Fired", FiredTitle = FiredTitle, FiredBody = FiredBody } },
        // G3c: the quota banners alone: the days banner urgent (one digit) and calm (two digits), and the new quota with
        // every lane on (the stamp, the worst amount, the overtime line).
        new FrameData { Name = FrameQuotaUrgent, Quota = new QuotaData { Days = DaysUrgent, DaysLabel = DaysLabel, Urgent = true } },
        new FrameData { Name = FrameQuotaCalm, Quota = new QuotaData { Days = DaysCalm, DaysLabel = DaysLabel } },
        new FrameData { Name = FrameQuotaNew,
            Quota = new QuotaData { NewQuota = true, QuotaLabel = QuotaLabel, Quota = QuotaWorst, Overtime = Overtime, Met = true } },
        // G3c: the desk receipt alone: 16 rows half scrolled with the scroll hint, and 3 rows without it.
        new FrameData { Name = FrameDesk16, Desk = new DeskData { Heading = DeskHeading, Hint = DeskHint, Names = DeskNames16, Values = Repeat(DeskValue, 16),
            TotalLabel = DeskTotalLabel, Total = DeskTotal16, Scroll = DeskScroll } },
        new FrameData { Name = FrameDesk3, Desk = new DeskData { Heading = DeskHeading, Names = new[] { DeskNames16[0], DeskNames16[1], DeskNames16[2] },
            Values = Repeat(DeskValue, 3), TotalLabel = DeskTotalLabel, Total = "$29,997" } },
        // G3c: the landing card beside the vitals and the clock (#1523 G3g: Experimentation, its CONDITIONS line wrapping;
        // Embrion, every line one line).
        new FrameData { Name = FramePlanetLong, Vitals = VitalsRest(), Clock = true,
            Planet = new PlanetData { Label = PlanetLabel, Name = PlanetNameLong, Summary = PlanetSummaryLong, RiskLabel = PlanetRiskLabel, Risk = PlanetRiskLong } },
        new FrameData { Name = FramePlanetShort, Vitals = VitalsRest(), Clock = true,
            Planet = new PlanetData { Label = PlanetLabel, Name = PlanetNameShort, Summary = PlanetSummaryShort, RiskLabel = PlanetRiskLabel, Risk = PlanetRiskShort } },
        // #1523 G3g: the letterbox alone, the hint empty: the first loading text beside the widest name and weather, and
        // the longest seed line beside the shortest.
        new FrameData { Name = FrameLoadingWorld, Loading = new LoadingData { Status = LoadingWorld, Moon = LoadingMoonLong, Weather = LoadingWeatherLong, Contract = LoadingContractLong } },
        new FrameData { Name = FrameLoadingSeed, Loading = new LoadingData { Status = LoadingSeed, Moon = LoadingMoonShort, Weather = LoadingWeatherShort, Contract = LoadingContractShort } },
        // G3e: the chat over the vitals, the hotbar and the clock: two short lines, one 120-character line, four lines;
        // the two at the widest box with HANDS FULL up, which shares the chat's height.
        new FrameData { Name = FrameChatJoin, Vitals = VitalsRest(), HotbarSlots = 4, Clock = true, Chat = ChatJoin },
        new FrameData { Name = FrameChatLong, Vitals = VitalsRest(), HotbarSlots = 4, HandsFull = true, Clock = true, Chat = ChatLongLine },
        new FrameData { Name = FrameChatStack, Vitals = VitalsRest(), HotbarSlots = 4, HandsFull = true, Clock = true, Chat = ChatStack },
    };

    private static string[] Repeat(string value, int count)
    {
        var values = new string[count];
        for (int n = 0; n < count; n++) values[n] = value;
        return values;
    }

    // ---------------------------------------------------------------- regions and plates

    // Prefabs whose region is the full screen (the ContractCard host docks to the canvas corner, as Contracted does; the
    // Loading cover stretches over the canvas, as GameplayHudHost's LoadingLayer, and its bands span the screen).
    internal static readonly string[] ScreenRegionPrefabs = { "ContractCard", "Loading" };

    internal static readonly PlateRule[] Plates =
    {
        // W1c: the belt stand-in stays on the dock's own plate (listed first: the first matching scope wins).
        new PlateRule { Scope = "ContractCard/BeltDock", Child = "" },
        new PlateRule { Scope = "ContractCard", Child = "Frame" },
        new PlateRule { Scope = "Notifications/Tips/Tip*", Child = "" },
        new PlateRule { Scope = "Notifications/Globals/Global*", Child = "" },
        new PlateRule { Scope = "Notifications/Statuses/Status*", Child = "" },
        new PlateRule { Scope = "Scan/Node*/Tag", Child = "" },
        new PlateRule { Scope = "Hotbar/Slot*", Child = "" },
        new PlateRule { Scope = "Chat", Child = "Plate" },
        // G3a: the all-dead lanes stay on their opaque cover (listed first: the first matching scope wins); every other
        // RoundEnd text on the plate.
        new PlateRule { Scope = "RoundEnd/Report/Rows/AllDead", Child = "Plate" },
        // #1523 G3k: every other RoundEnd text on its own panel's plate (the XP panel's is its card).
        new PlateRule { Scope = "RoundEnd/*", Child = "Plate" },
        // G3c: every banner text on the banners' plate.
        new PlateRule { Scope = "QuotaBanners", Child = "Plate" },
        new PlateRule { Scope = "DeskSale", Child = "Plate" },
        new PlateRule { Scope = "PlanetCard", Child = "Plate" },
        // #1523 G3g: the moon and the weather on the top band (listed first: the first matching scope wins), the status
        // on the bottom band.
        new PlateRule { Scope = "Loading/TopBand", Child = "" },
        new PlateRule { Scope = "Loading", Child = "BottomBand" },
    };

    // ---------------------------------------------------------------- check tables

    private static readonly string[] AllFrames =
    {
        FrameRest, FrameHurt, FrameLanes, FrameResult, FrameScan, FrameIntro0, FrameIntro3, FrameIntroEnd, FrameOneLine, FrameFourRows, FrameTwoLinesWithBelt,
        FrameReport4, FrameReport2Contract, FrameReport1Contract, FrameReport1Vanilla, FrameAllDead, FrameFines, FrameXpRank, FrameXpRankBare,
        FrameFired, FrameQuotaUrgent, FrameQuotaCalm, FrameQuotaNew, FrameDesk16, FrameDesk3, FramePlanetLong, FramePlanetShort, FrameLoadingWorld,
        FrameLoadingSeed,
        FrameChatJoin, FrameChatLong, FrameChatStack,
    };

    // Frames that mount the hotbar and the clock.
    private static readonly string[] HudFrames = { FrameRest, FrameHurt, FrameLanes, FrameResult };

    // P1: frames that show HANDS FULL over the hotbar, one per slot count (rest: 4 slots; hurt: 8 slots, with the lanes).
    private static readonly string[] HandsFullFrames = { FrameRest, FrameHurt };

    // G3a: the RoundEnd frames, and the ones that show the report (G3e: the ones with a contract stamp, the two vanilla;
    // G3h: the two with several crew columns, and the ones whose columns carry a shift total; the two XP frames).
    private static readonly string[] RoundEndFrames =
    {
        FrameReport4, FrameReport2Contract, FrameReport1Contract, FrameReport1Vanilla, FrameAllDead, FrameFines, FrameXpRank, FrameXpRankBare, FrameFired,
    };
    private static readonly string[] ReportFrames = { FrameReport4, FrameReport2Contract, FrameReport1Contract, FrameReport1Vanilla, FrameAllDead };
    private static readonly string[] StampFrames = { FrameReport4, FrameReport2Contract, FrameReport1Contract };
    private static readonly string[] VanillaReportFrames = { FrameReport1Vanilla, FrameAllDead };
    private static readonly string[] MultiColumnFrames = { FrameReport4, FrameReport2Contract };
    private static readonly string[] TotalFrames = StampFrames;
    private static readonly string[] XpFrames = { FrameXpRank, FrameXpRankBare };

    // G3c: the quota frames, and the two that show the days banner.
    private static readonly string[] QuotaFrames = { FrameQuotaUrgent, FrameQuotaCalm, FrameQuotaNew };
    private static readonly string[] DaysFrames = { FrameQuotaUrgent, FrameQuotaCalm };
    private static readonly string[] DeskFrames = { FrameDesk16, FrameDesk3 };
    private static readonly string[] PlanetFrames = { FramePlanetLong, FramePlanetShort };
    private static readonly string[] LoadingFrames = { FrameLoadingWorld, FrameLoadingSeed };
    private static readonly string[] ChatFrames = { FrameChatJoin, FrameChatLong, FrameChatStack };

    // text-fit: every frame except the two intro frames whose Title is mid-animation by design.
    internal static readonly string[] TextFitFrames =
    {
        FrameRest, FrameHurt, FrameLanes, FrameResult, FrameScan, FrameIntroEnd, FrameOneLine, FrameFourRows, FrameTwoLinesWithBelt,
        FrameReport4, FrameReport2Contract, FrameReport1Contract, FrameReport1Vanilla, FrameAllDead, FrameFines, FrameXpRank, FrameXpRankBare,
        FrameFired, FrameQuotaUrgent, FrameQuotaCalm, FrameQuotaNew, FrameDesk16, FrameDesk3, FramePlanetLong, FramePlanetShort, FrameLoadingWorld,
        FrameLoadingSeed,
        FrameChatJoin, FrameChatLong, FrameChatStack,
    };

    // contain: all frames.
    internal static readonly string[] ContainFrames = AllFrames;

    internal static readonly OverlapSet[] OverlapSets =
    {
        new OverlapSet
        {
            // G3e: the fitted chat box, at its widest and tallest, clear of the hotbar and the vitals.
            Name = "chat-vs-hud", Frames = ChatFrames,
            Left = new[] { new Operand { Path = "Chat", Kind = Kind.Graphics } },
            Right = new[]
            {
                new Operand { Path = "Hotbar", Kind = Kind.Graphics },
                new Operand { Path = "Vitals", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            Name = "scan-labels", Frames = new[] { FrameScan },
            Left = new[] { new Operand { Path = "Scan/Node*/Tag", Kind = Kind.Rect } },
        },
        new OverlapSet
        {
            Name = "tips-vs-card", Frames = new[] { FrameRest, FrameLanes, FrameOneLine, FrameFourRows },
            Left = new[] { new Operand { Path = "ControlTips/Lines/Line*/Text", Kind = Kind.Ink } },
            Right = new[]
            {
                new Operand { Path = "ContractCard host", Kind = Kind.Rect, Also = new Operand { Path = "ContractCard", Kind = Kind.VisualSubtree } },
            },
        },
        new OverlapSet
        {
            // Graphic by graphic: a lane's union box is L-shaped, so two lanes' boxes can overlap with no graphic touching.
            Name = "tips-vs-lanes", Frames = new[] { FrameHurt, FrameLanes },
            Left = new[] { new Operand { Path = "ControlTips/Lines/Line*/Text", Kind = Kind.Ink } },
            Right = new[]
            {
                new Operand { Path = "Notifications/Tips", Kind = Kind.Graphics },
                new Operand { Path = "Notifications/Globals", Kind = Kind.Graphics },
                new Operand { Path = "Notifications/Statuses", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            Name = "lanes", Frames = new[] { FrameHurt, FrameLanes },
            Left = new[]
            {
                new Operand { Path = "Notifications/Tips", Kind = Kind.Graphics },
                new Operand { Path = "Notifications/Globals", Kind = Kind.Graphics },
                new Operand { Path = "Notifications/Statuses", Kind = Kind.Graphics },
                new Operand { Path = "Hotbar", Kind = Kind.Graphics },
                new Operand { Path = "Chat", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            // The interact cursor text against every control-tip line, in every frame where both are visible.
            Name = "cursor-vs-lines", Frames = AllFrames,
            Left = new[] { new Operand { Path = "ControlTips/Cursor/Text", Kind = Kind.Ink } },
            Right = new[] { new Operand { Path = "ControlTips/Lines/Line*/Text", Kind = Kind.Ink } },
        },
        new OverlapSet
        {
            Name = "hotbar-highlight", Frames = new[] { FrameRest, FrameHurt, FrameLanes, FrameResult },
            Left = new[] { new Operand { Path = "Hotbar/Slot*/Selected", Kind = Kind.Rect } },
            Right = new[] { new Operand { Path = "Hotbar/Slot*/Frame", Kind = Kind.Rect } },
            SkipSameFirstWildcard = true,
        },
        new OverlapSet
        {
            // G3a: report rows against each other, graphic by graphic (a row's own state, name, notes and rule excepted).
            Name = "report-rows", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*", Kind = Kind.Graphics } },
        },
        new OverlapSet
        {
            // G3a: the rows stay inside the room under the title block (G3e: under the stamp and the meter strip; G3h:
            // between the title row and the meters rule).
            Name = "report-rows-vs-frame", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*", Kind = Kind.Graphics } },
            Right = new[]
            {
                new Operand { Path = "RoundEnd/Report/Title", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/TitleRule", Kind = Kind.Rect },
                new Operand { Path = "RoundEnd/Report/Outcome", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/Meters", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Report/MetersRule", Kind = Kind.Rect },
            },
        },
        new OverlapSet
        {
            // G3h: the title row: the title clear of the stamp beside it.
            Name = "report-title-stamp", Frames = StampFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Title", Kind = Kind.Ink } },
            Right = new[] { new Operand { Path = "RoundEnd/Report/Outcome", Kind = Kind.Ink } },
        },
        new OverlapSet
        {
            // G3a: within a row, the state icon, the name and the notes stand apart. G3h: down a column, the state icon
            // and the name, the name's rule, the notes and the shift total.
            Name = "report-row-columns", Frames = ReportFrames,
            Left = new[]
            {
                new Operand { Path = "RoundEnd/Report/Rows/Row*/State", Kind = Kind.Rect },
                new Operand { Path = "RoundEnd/Report/Rows/Row*/Name", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/Rows/Row*/NameRule", Kind = Kind.Rect },
            },
            Right = new[]
            {
                new Operand { Path = "RoundEnd/Report/Rows/Row*/Notes", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/Rows/Row*/Total", Kind = Kind.Ink },
            },
        },
        new OverlapSet
        {
            Name = "report-notes-total", Frames = TotalFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*/Notes", Kind = Kind.Ink } },
            Right = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*/Total", Kind = Kind.Ink } },
        },
        new OverlapSet
        {
            Name = "report-state-name", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*/State", Kind = Kind.Rect } },
            Right = new[] { new Operand { Path = "RoundEnd/Report/Rows/Row*/Name", Kind = Kind.Ink } },
        },
        new OverlapSet
        {
            // G3a-2: the meter tiles (G3e) against each other, graphic by graphic: a value too wide for its tile runs
            // into the next tile's rule.
            Name = "report-meter-cells", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Meters/Cell*", Kind = Kind.Graphics } },
        },
        new OverlapSet
        {
            // G3a-2: every caption clear of every value, its own cell's included.
            Name = "report-meter-lines", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Meters/Cell*/Label", Kind = Kind.Ink } },
            Right = new[] { new Operand { Path = "RoundEnd/Report/Meters/Cell*/Value", Kind = Kind.Ink } },
        },
        new OverlapSet
        {
            // G3a-3: every qualifier clear of every caption and value, its own cell's included.
            Name = "report-meter-qualifiers", Frames = ReportFrames,
            Left = new[] { new Operand { Path = "RoundEnd/Report/Meters/Cell*/Qualifier", Kind = Kind.Ink } },
            Right = new[]
            {
                new Operand { Path = "RoundEnd/Report/Meters/Cell*/Label", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/Meters/Cell*/Value", Kind = Kind.Ink },
            },
        },
        new OverlapSet
        {
            Name = "alldead-lanes", Frames = new[] { FrameAllDead },
            Left = new[]
            {
                new Operand { Path = "RoundEnd/Report/Rows/AllDead/Survivors", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/Report/Rows/AllDead/Scrap", Kind = Kind.Ink },
            },
        },
        new OverlapSet
        {
            // G3a: each stacked panel's texts and rule apart (the XP fill and its segment gaps lie on its track by design:
            // the track stands in; G3h: the gain stamp beside the rank, the next-rank line beside the counter). #1523 G3k:
            // named one by one, as each panel's own plate lies under all of them.
            Name = "panel-stacks", Frames = new[] { FrameFines, FrameXpRank, FrameXpRankBare, FrameFired },
            Left = new[]
            {
                new Operand { Path = "RoundEnd/Fines/Title", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fines/Rule", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fines/Line", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fines/Total", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fired/Title", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fired/Rule", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/Fired/Body", Kind = Kind.Graphics },
                new Operand { Path = "RoundEnd/XpRank/Rank", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/XpRank/Gain", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/XpRank/Track", Kind = Kind.Rect },
                new Operand { Path = "RoundEnd/XpRank/Value", Kind = Kind.Ink },
                new Operand { Path = "RoundEnd/XpRank/Next", Kind = Kind.Ink },
            },
        },
        new OverlapSet
        {
            // G3c: each banner's lanes and hairline apart, graphic by graphic (the hidden panel draws nothing).
            Name = "quota-lanes", Frames = QuotaFrames,
            Left = new[]
            {
                new Operand { Path = "QuotaBanners/DaysLeft/*", Kind = Kind.Graphics },
                new Operand { Path = "QuotaBanners/NewQuota/*", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            // G3c: the receipt rows against each other as drawn (the window clips them).
            Name = "desk-rows", Frames = DeskFrames,
            Left = new[] { new Operand { Path = "DeskSale/Rows/List/Row*", Kind = Kind.Graphics } },
        },
        new OverlapSet
        {
            // G3c: the drawn rows stay clear of the receipt's frame: heading, hint, rules and total.
            Name = "desk-rows-vs-frame", Frames = DeskFrames,
            Left = new[] { new Operand { Path = "DeskSale/Rows/List/Row*", Kind = Kind.Graphics } },
            Right = new[]
            {
                new Operand { Path = "DeskSale/Heading", Kind = Kind.Ink },
                new Operand { Path = "DeskSale/ScrollHint", Kind = Kind.Ink },
                new Operand { Path = "DeskSale/HeadRule", Kind = Kind.Rect },
                new Operand { Path = "DeskSale/TotalRule", Kind = Kind.Rect },
                new Operand { Path = "DeskSale/Total", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            // G3c: within a row the name stands clear of the value, and the total's caption of its figure.
            Name = "desk-columns", Frames = DeskFrames,
            Left = new[]
            {
                new Operand { Path = "DeskSale/Rows/List/Row*/Name", Kind = Kind.Graphics },
                new Operand { Path = "DeskSale/Total/Label", Kind = Kind.Ink },
            },
            Right = new[]
            {
                new Operand { Path = "DeskSale/Rows/List/Row*/Value", Kind = Kind.Graphics },
                new Operand { Path = "DeskSale/Total/Value", Kind = Kind.Ink },
            },
        },
        new OverlapSet
        {
            // G3c: the landing card stands clear of the vitals and the clock at its longest.
            Name = "planet-vs-hud", Frames = PlanetFrames,
            Left = new[] { new Operand { Path = "PlanetCard", Kind = Kind.Graphics } },
            Right = new[]
            {
                new Operand { Path = "Vitals", Kind = Kind.Graphics },
                new Operand { Path = "Clock", Kind = Kind.Graphics },
            },
        },
        new OverlapSet
        {
            // G3c: within a line the caption stands clear of its value.
            Name = "planet-captions", Frames = PlanetFrames,
            Left = new[]
            {
                new Operand { Path = "PlanetCard/Header/Label", Kind = Kind.Ink },
                new Operand { Path = "PlanetCard/Risk/Label", Kind = Kind.Ink },
            },
            Right = new[]
            {
                new Operand { Path = "PlanetCard/Header/Name", Kind = Kind.Ink },
                new Operand { Path = "PlanetCard/Risk/Value", Kind = Kind.Ink },
            },
        },
    };

    internal static readonly CentredPair[] CentredPairs =
    {
        // The silhouette sits in the ring: rect centres, both axes.
        new CentredPair { Subject = "Vitals/Silhouette", SubjectKind = Kind.Rect, Reference = "Vitals/Ring", ReferenceKind = Kind.Rect, Axes = "xy", Frames = new[] { FrameRest, FrameHurt } },
        // The time text sits on the compass axis (the compass window's centre x).
        new CentredPair { Subject = "Clock/Container/Time", SubjectKind = Kind.Ink, Reference = "Clock/Container/Compass", ReferenceKind = Kind.Rect, Axes = "x", Frames = new[] { FrameRest } },
        // The header (icon rect + title ink) is centred on the card while the Intro runs; nothing visible fails with `no-ink`.
        new CentredPair { Subject = "ContractCard/HeaderDock/Header", SubjectKind = Kind.VisualSubtree, Reference = "ContractCard", ReferenceKind = Kind.Rect, Axes = "x", Frames = new[] { FrameIntro0, FrameIntro3 } },
        // W1c: the clock column shares one centre axis, the compass strip's (the window): the caret (the needle over the
        // heading letter), the tape (its heading index), the time (above) and the rule.
        new CentredPair { Subject = "Clock/Container/Compass/Caret", SubjectKind = Kind.Rect, Reference = "Clock/Container/Compass", ReferenceKind = Kind.Rect, Axes = "x", Frames = HudFrames },
        new CentredPair { Subject = "Clock/Container/Compass/Tape", SubjectKind = Kind.Rect, Reference = "Clock/Container/Compass", ReferenceKind = Kind.Rect, Axes = "x", Frames = HudFrames },
        new CentredPair { Subject = "Clock/Container/Rule", SubjectKind = Kind.Rect, Reference = "Clock/Container/Compass", ReferenceKind = Kind.Rect, Axes = "x", Frames = HudFrames },
        // P1 (2026-10-23 playtest): HANDS FULL sits on the slot row's centre axis (the root's rect is the row: its width
        // follows the active slots) for 4 and 8 slots. G3e (2026-10-24 playtest): it lies on the row, its caps' middle on
        // the slots' centre line.
        new CentredPair { Subject = "Hotbar/HandsFull", SubjectKind = Kind.Ink, Reference = "Hotbar", ReferenceKind = Kind.Rect, Axes = "x", Frames = HandsFullFrames },
        new CentredPair { Subject = "Hotbar/HandsFull", SubjectKind = Kind.Ink, Reference = "Hotbar/Slot0", ReferenceKind = Kind.Rect, Axes = "y", Frames = HandsFullFrames },
        // G3a: the XP meter sits on the plate's centre, and the all-dead lanes on their cover's centre axis.
        // G3h: the bar spans the plate's content on its centre line (x). #1523 G3k: the plate is the XP card.
        new CentredPair { Subject = "RoundEnd/XpRank/Track", SubjectKind = Kind.Rect, Reference = "RoundEnd/XpRank/Plate", ReferenceKind = Kind.Rect, Axes = "x", Frames = XpFrames },
        new CentredPair { Subject = "RoundEnd/XpRank/Fill", SubjectKind = Kind.Rect, Reference = "RoundEnd/XpRank/Track", ReferenceKind = Kind.Rect, Axes = "xy", Frames = XpFrames },
        new CentredPair { Subject = "RoundEnd/XpRank/Segments", SubjectKind = Kind.Rect, Reference = "RoundEnd/XpRank/Track", ReferenceKind = Kind.Rect, Axes = "xy", Frames = XpFrames },
        new CentredPair { Subject = "RoundEnd/Report/Rows/AllDead/Survivors", SubjectKind = Kind.Ink, Reference = "RoundEnd/Report/Rows/AllDead/Plate", ReferenceKind = Kind.Rect, Axes = "x", Frames = new[] { FrameAllDead } },
    };

    // Square check on the Frame (the resting brackets; W1c: Selected stretches over the same slot rect).
    internal static readonly SquareRule[] SquareRules =
    {
        new SquareRule { Paths = new[] { "Hotbar/Slot*/Frame" }, Frames = new[] { FrameRest, FrameHurt } },
    };

    internal static readonly EdgeRule[] EdgeRules =
    {
        // G4 points 2/9, C1 mock-up: the drawn card's right edge is 24 px in from the screen edge (P3: at every fitted width).
        new EdgeRule { Path = "ContractCard/Frame", Kind = Kind.Rect, Mode = EdgeMode.RightInset, InsetPx = 24f, Frames = new[] { FrameRest, FrameLanes, FrameResult, FrameIntroEnd, FrameOneLine, FrameFourRows } },
        // The control tips' column (the lines' advance edge) ends 24 px in from the box edge; ink is ragged by the last
        // glyph's right bearing (coordinator ruling msg_9bfca04bd51a, option B).
        new EdgeRule { Path = "ControlTips/Lines", Kind = Kind.Rect, Mode = EdgeMode.RightInset, InsetPx = 24f, Frames = new[] { FrameRest, FrameHurt, FrameLanes } },
        // W1c: the equipped slot's highlight (bind point Selected: the orange brackets, the fill and the number) is drawn
        // exactly over its slot's rect, so no part of it reaches past the bracket bounds.
        HighlightInSlot(0), HighlightInSlot(1), HighlightInSlot(2), HighlightInSlot(3),
        HighlightInSlot(4), HighlightInSlot(5), HighlightInSlot(6), HighlightInSlot(7),
        // G3a: the RoundEnd plate sits centre-screen: its centre on the box's, both axes (its size follows the canvas
        // scale, 1500 px wide (G3e; 1120 before) at 1920x1080 and 1.125 times that at 2560x1080, and G3e its height the
        // report's, so no fixed inset holds; the contain check keeps it inside the box at both screens). #1523 G3k: the
        // report's, the fines' and the fired panel's own plates (each shows only on its panel).
        new EdgeRule { Path = "RoundEnd/*/Plate", Kind = Kind.Rect, Mode = EdgeMode.RegionCentre, Frames = new[] {
            FrameReport4, FrameReport2Contract, FrameReport1Contract, FrameReport1Vanilla, FrameAllDead, FrameFines, FrameFired } },
        // #1523 G3k: the XP card sits where vanilla's LevelUpBox does, at its size; its ink keeps the card's padding.
        new EdgeRule { Path = "RoundEnd/XpRank/Plate", Kind = Kind.Rect, Mode = EdgeMode.RegionCentre, OffsetPx = RoundEndPx.XpCardCentre,
            SizePx = RoundEndPx.XpCardSize, Frames = XpFrames },
        new EdgeRule { Path = "RoundEnd/XpRank", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideY, InsetPx = RoundEndPx.XpPad - Tol.EdgePx, Against = "RoundEnd/XpRank/Plate", Frames = XpFrames },
        // G3a-2: every meter tile (G3e), the right-pinned grade tile included, stays inside the plate's side padding:
        // within the meters rule's ends, which stand EndPad in from the plate at either screen. The stamp likewise,
        // within the title rule's.
        new EdgeRule { Path = "RoundEnd/Report/Meters/Cell*", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideX, Against = "RoundEnd/Report/MetersRule", Frames = ReportFrames },
        new EdgeRule { Path = "RoundEnd/Report/Outcome", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/Report/TitleRule", Frames = StampFrames },
        // G3h: the title and every crew column likewise; the meter strip, now last, ends inside the plate at least the
        // bottom padding above its bottom edge (report4: four columns at the notes cap).
        new EdgeRule { Path = "RoundEnd/Report/Title", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/Report/TitleRule", Frames = ReportFrames },
        // G3h: the XP panel's texts stay within the bar's ends (the rank and the counter from its left end, the stamp and
        // the next-rank line to its right end).
        new EdgeRule { Path = "RoundEnd/XpRank/Rank", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/XpRank/Track", Frames = XpFrames },
        new EdgeRule { Path = "RoundEnd/XpRank/Value", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/XpRank/Track", Frames = XpFrames },
        new EdgeRule { Path = "RoundEnd/XpRank/Gain", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/XpRank/Track", Frames = new[] { FrameXpRank } },
        new EdgeRule { Path = "RoundEnd/XpRank/Next", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "RoundEnd/XpRank/Track", Frames = new[] { FrameXpRank } },
        new EdgeRule { Path = "RoundEnd/Report/Rows/Row*", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideX, Against = "RoundEnd/Report/TitleRule", Frames = ReportFrames },
        new EdgeRule { Path = "RoundEnd/Report/Meters", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideY, InsetPx = RoundEndPx.PadV - Tol.EdgePx, Against = "RoundEnd/Report/Plate", Frames = ReportFrames },
        // G3c: the banners' plate sits centre-screen, its centre on the box's.
        new EdgeRule { Path = "QuotaBanners/Plate", Kind = Kind.Rect, Mode = EdgeMode.RegionCentre, Frames = QuotaFrames },
        // #1523 G3g: the letterbox's bands span the screen along its top and bottom edges, each 14 % of its height deep;
        // the moon, the weather and the contract name sit inside the top band, the status and the ticker inside the
        // bottom band, each clear of the band's inner edge (the contain check keeps them on the screen, past the bands'
        // outer bleed); the contract name's rect ends LoadingPx.Inset in from the screen's right edge, mirroring the
        // Moon's left inset (64 px at 1080p, scaled with the canvas: Scaled).
        new EdgeRule { Path = "Loading/TopBand", Kind = Kind.Rect, Mode = EdgeMode.CoverTop, InsetPx = LoadingPx.BandPx, Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/BottomBand", Kind = Kind.Rect, Mode = EdgeMode.CoverBottom, InsetPx = LoadingPx.BandPx, Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/TopBand/Moon", Kind = Kind.Ink, Mode = EdgeMode.InsideY, InsetPx = LoadingPx.BandClear, Against = "Loading/TopBand", Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/TopBand/Weather", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideY, InsetPx = LoadingPx.BandClear, Against = "Loading/TopBand", Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/TopBand/Contract", Kind = Kind.Ink, Mode = EdgeMode.InsideY, InsetPx = LoadingPx.BandClear, Against = "Loading/TopBand", Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/TopBand/Contract", Kind = Kind.Rect, Mode = EdgeMode.RightInset, InsetPx = LoadingPx.Inset, Scaled = true, Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/Status", Kind = Kind.Ink, Mode = EdgeMode.InsideY, InsetPx = LoadingPx.BandClear, Against = "Loading/BottomBand", Frames = LoadingFrames },
        new EdgeRule { Path = "Loading/Ticker", Kind = Kind.Rect, Mode = EdgeMode.InsideY, InsetPx = LoadingPx.BandClear, Against = "Loading/BottomBand", Frames = LoadingFrames },
        // #1523 G3g: the hazard stamp stays inside the card's frame, its padding clear of the frame's bottom and right.
        new EdgeRule { Path = "PlanetCard/Risk", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideX, Against = "PlanetCard/Plate", Frames = PlanetFrames },
        new EdgeRule { Path = "PlanetCard/Risk", Kind = Kind.InkSubtree, Mode = EdgeMode.InsideY, InsetPx = PlanetPx.Pad - Tol.EdgePx, Against = "PlanetCard/Plate", Frames = PlanetFrames },
        // G3c: every receipt row's value column ends inside the rows window (the plate's side padding).
        new EdgeRule { Path = "DeskSale/Rows/List/Row*/Value", Kind = Kind.Ink, Mode = EdgeMode.InsideX, Against = "DeskSale/Rows", Frames = DeskFrames },
    };

    private static EdgeRule HighlightInSlot(int n) => new EdgeRule
    {
        Path = "Hotbar/Slot" + n + "/Selected", Kind = Kind.VisualSubtree, Mode = EdgeMode.MatchRect, Against = "Hotbar/Slot" + n, Frames = HudFrames,
    };

    internal static readonly GapRule[] GapRules =
    {
        // W1c: equal gaps between consecutive slots (every gap equals Slot0 -> Slot1).
        SlotGap(0), SlotGap(1), SlotGap(2), SlotGap(3), SlotGap(4), SlotGap(5), SlotGap(6),
        // W1c: the caret stands clear of the tape (the heading letter's ink starts 2 texels, 1.4 px, inside the tape's
        // rect), and the time's ink clear of the tape. Authored at 6 px and 8 px (1080p).
        new GapRule { Name = "caret-heading", A = "Clock/Container/Compass/Caret", AKind = Kind.Rect, B = "Clock/Container/Compass/Tape", BKind = Kind.Rect, Axis = "y", MinPx = 5f, Frames = HudFrames },
        new GapRule { Name = "strip-time", A = "Clock/Container/Compass/Tape", AKind = Kind.Rect, B = "Clock/Container/Time", BKind = Kind.Ink, Axis = "y", MinPx = 7f, Frames = HudFrames },
        // One blank row between the last primary objective and the side block: the stack's 6 px row gap plus the Side row's
        // 10 px top padding (the divider's room); the floor is that 16 px less the edge tolerance. `rest` is the frame that
        // shows the side row (4 objectives: Objective3 is the last).
        new GapRule { Name = "side-block", A = "ContractCard/Rows/Objective3", AKind = Kind.InkSubtree, B = "ContractCard/Rows/Side", BKind = Kind.InkSubtree, Axis = "y", MinPx = 16f - Tol.EdgePx, Frames = new[] { FrameRest } },
        // The control tips start PromptClearancePx under the card's bottom (the prompt top Contracted reserves). Four rows reach
        // the tips' authored top (158.7 px at 1920, 178.6 px at 2560; the card's bottom is 172 px), so the tips are pushed to
        // exactly the clearance on both screens; the cards that end above the tips keep them where they are, which only a floor holds.
        new GapRule { Name = "prompt-push", A = "ContractCard/Frame", AKind = Kind.Rect, B = "ControlTips/Lines/Line0", BKind = Kind.Rect, Axis = "y", MinPx = PromptClearancePx - Tol.EdgePx, MaxPx = PromptClearancePx + Tol.EdgePx, Frames = new[] { FrameFourRows } },
        new GapRule { Name = "prompt-clear", A = "ContractCard/Frame", AKind = Kind.Rect, B = "ControlTips/Lines/Line0", BKind = Kind.Rect, Axis = "y", MinPx = PromptClearancePx - Tol.EdgePx, Frames = new[] { FrameRest, FrameLanes, FrameOneLine } },
        // G3a: the title, the rows and the name and notes columns keep their authored gaps (floors: authored less the edge
        // tolerance). G3h: top-down, the title row (the title and the stamp beside it, both over the title rule), the crew
        // band, the meters rule and the meter strip, each its authored gap from the one above; down a column, the name,
        // its rule, the notes and the shift total; across the band, each column's ink a tile gap clear of the next
        // column's rule; and every shift total on one foot, the band's bottom gap over the meters rule.
        new GapRule { Name = "report-title-rule", A = "RoundEnd/Report/Title", AKind = Kind.Ink, B = "RoundEnd/Report/TitleRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.RuleGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-stamp-rule", A = "RoundEnd/Report/Outcome", AKind = Kind.Ink, B = "RoundEnd/Report/TitleRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.RuleGap - Tol.EdgePx, Frames = StampFrames },
        new GapRule { Name = "report-title-stamp", A = "RoundEnd/Report/Title", AKind = Kind.Ink, B = "RoundEnd/Report/Outcome", BKind = Kind.Ink, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = StampFrames },
        new GapRule { Name = "report-rule-rows", A = "RoundEnd/Report/TitleRule", AKind = Kind.Rect, B = "RoundEnd/Report/Rows/Row0", BKind = Kind.InkSubtree, Axis = "y", MinPx = RoundEndPx.BandGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-rows-rule", A = "RoundEnd/Report/Rows/Row0", AKind = Kind.InkSubtree, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.BandGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-row3-rule", A = "RoundEnd/Report/Rows/Row3", AKind = Kind.InkSubtree, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.BandGap - Tol.EdgePx, Frames = new[] { FrameReport4 } },
        new GapRule { Name = "report-rule-meters", A = "RoundEnd/Report/MetersRule", AKind = Kind.Rect, B = "RoundEnd/Report/Meters", BKind = Kind.InkSubtree, Axis = "y", MinPx = RoundEndPx.BandGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-state-name", A = "RoundEnd/Report/Rows/Row0/State", AKind = Kind.Rect, B = "RoundEnd/Report/Rows/Row0/Name", BKind = Kind.Ink, Axis = "x", MinPx = RoundEndPx.IconGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-name-rule", A = "RoundEnd/Report/Rows/Row0/Name", AKind = Kind.Ink, B = "RoundEnd/Report/Rows/Row0/NameRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.ColumnLine - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-rule-notes", A = "RoundEnd/Report/Rows/Row0/NameRule", AKind = Kind.Rect, B = "RoundEnd/Report/Rows/Row0/Notes", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.ColumnLine - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-notes-total", A = "RoundEnd/Report/Rows/Row0/Notes", AKind = Kind.Ink, B = "RoundEnd/Report/Rows/Row0/Total", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.ColumnLine - Tol.EdgePx, Frames = TotalFrames },
        new GapRule { Name = "report-row0-row1", A = "RoundEnd/Report/Rows/Row0", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Rows/Row1", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = MultiColumnFrames },
        new GapRule { Name = "report-row1-row2", A = "RoundEnd/Report/Rows/Row1", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Rows/Row2", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = new[] { FrameReport4 } },
        new GapRule { Name = "report-row2-row3", A = "RoundEnd/Report/Rows/Row2", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Rows/Row3", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = new[] { FrameReport4 } },
        new GapRule { Name = "report-total0-foot", A = "RoundEnd/Report/Rows/Row0/Total", AKind = Kind.Ink, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.BandGap - Tol.EdgePx, MaxPx = 3f * RoundEndPx.BandGap, Frames = TotalFrames },
        new GapRule { Name = "report-total1-foot", A = "RoundEnd/Report/Rows/Row1/Total", AKind = Kind.Ink, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", EqualTo = "report-total0-foot", Frames = MultiColumnFrames },
        new GapRule { Name = "report-total2-foot", A = "RoundEnd/Report/Rows/Row2/Total", AKind = Kind.Ink, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", EqualTo = "report-total0-foot", Frames = new[] { FrameReport4 } },
        new GapRule { Name = "report-total3-foot", A = "RoundEnd/Report/Rows/Row3/Total", AKind = Kind.Ink, B = "RoundEnd/Report/MetersRule", BKind = Kind.Rect, Axis = "y", EqualTo = "report-total0-foot", Frames = new[] { FrameReport4 } },
        // G3a-2/G3e: each tile's ink ends at least TileGap before the next active tile's rule (an inactive cell skips; a
        // value wider than its tile fails here), the last one before the grade tile's, and each caption sits over its value.
        // #1684 S5: Contracted's row fills Cell0..3 and the grade (Cell4 unused), so Cell3 is the last before the grade.
        new GapRule { Name = "report-cell0-cell1", A = "RoundEnd/Report/Meters/Cell0", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Meters/Cell1", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-cell1-cell2", A = "RoundEnd/Report/Meters/Cell1", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Meters/Cell2", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-cell2-cell3", A = "RoundEnd/Report/Meters/Cell2", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Meters/Cell3", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-cell3-grade", A = "RoundEnd/Report/Meters/Cell3", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Meters/Cell5", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = StampFrames },
        new GapRule { Name = "report-cell0-grade", A = "RoundEnd/Report/Meters/Cell0", AKind = Kind.InkSubtree, B = "RoundEnd/Report/Meters/Cell5", BKind = Kind.InkSubtree, Axis = "x", MinPx = RoundEndPx.TileGap - Tol.EdgePx, Frames = VanillaReportFrames },
        new GapRule { Name = "report-cell0-lines", A = "RoundEnd/Report/Meters/Cell0/Label", AKind = Kind.Ink, B = "RoundEnd/Report/Meters/Cell0/Value", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.CellLine - Tol.EdgePx, Frames = ReportFrames },
        new GapRule { Name = "report-grade-lines", A = "RoundEnd/Report/Meters/Cell5/Label", AKind = Kind.Ink, B = "RoundEnd/Report/Meters/Cell5/Value", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.CellLine - Tol.EdgePx, Frames = ReportFrames },
        // G3a-3: a qualifier sits under its value (#1684: the contract frames bind one on SCRAP alone, Contracted's only
        // qualified cell; the vanilla frames none).
        new GapRule { Name = "report-cell0-qualifier", A = "RoundEnd/Report/Meters/Cell0/Value", AKind = Kind.Ink, B = "RoundEnd/Report/Meters/Cell0/Qualifier", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.CellLine - Tol.EdgePx, Frames = StampFrames },
        // G3a: the all-dead lanes stack, NO SURVIVORS over ALL SCRAP LOST.
        new GapRule { Name = "alldead-lanes", A = "RoundEnd/Report/Rows/AllDead/Survivors", AKind = Kind.Ink, B = "RoundEnd/Report/Rows/AllDead/Scrap", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.LaneGap - Tol.EdgePx, Frames = new[] { FrameAllDead } },
        // G3a: the stacked panels keep their gaps: fines title, rule, line, total; fired title, rule, body; XP rank, meter, value.
        new GapRule { Name = "fines-title-rule", A = "RoundEnd/Fines/Title", AKind = Kind.Ink, B = "RoundEnd/Fines/Rule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.StackGap - Tol.EdgePx, Frames = new[] { FrameFines } },
        new GapRule { Name = "fines-rule-line", A = "RoundEnd/Fines/Rule", AKind = Kind.Rect, B = "RoundEnd/Fines/Line", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.StackGap - Tol.EdgePx, Frames = new[] { FrameFines } },
        new GapRule { Name = "fines-line-total", A = "RoundEnd/Fines/Line", AKind = Kind.Ink, B = "RoundEnd/Fines/Total", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.StackGap - Tol.EdgePx, Frames = new[] { FrameFines } },
        new GapRule { Name = "fired-title-rule", A = "RoundEnd/Fired/Title", AKind = Kind.Ink, B = "RoundEnd/Fired/Rule", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.StackGap - Tol.EdgePx, Frames = new[] { FrameFired } },
        new GapRule { Name = "fired-rule-body", A = "RoundEnd/Fired/Rule", AKind = Kind.Rect, B = "RoundEnd/Fired/Body", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.StackGap - Tol.EdgePx, Frames = new[] { FrameFired } },
        // G3h: the rank row, the bar and the counter row keep the bar's gap above and below it; the gain stamp sits on
        // the rank's row, the next-rank line on the counter's. #1523 G3k: the card's gap.
        new GapRule { Name = "xp-rank-meter", A = "RoundEnd/XpRank/Rank", AKind = Kind.Ink, B = "RoundEnd/XpRank/Track", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.XpGap - Tol.EdgePx, Frames = XpFrames },
        new GapRule { Name = "xp-gain-meter", A = "RoundEnd/XpRank/Gain", AKind = Kind.Ink, B = "RoundEnd/XpRank/Track", BKind = Kind.Rect, Axis = "y", MinPx = RoundEndPx.XpGap - Tol.EdgePx, Frames = new[] { FrameXpRank } },
        new GapRule { Name = "xp-meter-value", A = "RoundEnd/XpRank/Track", AKind = Kind.Rect, B = "RoundEnd/XpRank/Value", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.XpGap - Tol.EdgePx, Frames = XpFrames },
        new GapRule { Name = "xp-meter-next", A = "RoundEnd/XpRank/Track", AKind = Kind.Rect, B = "RoundEnd/XpRank/Next", BKind = Kind.Ink, Axis = "y", MinPx = RoundEndPx.XpGap - Tol.EdgePx, Frames = new[] { FrameXpRank } },
        // G3c: each banner's first lane clears its top hairline, and its lanes keep the stack's spacing top-down.
        new GapRule { Name = "quota-rule-days", A = "QuotaBanners/DaysLeft/Rule", AKind = Kind.Rect, B = "QuotaBanners/DaysLeft/Value", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.RuleClear, Frames = DaysFrames },
        new GapRule { Name = "quota-days-label", A = "QuotaBanners/DaysLeft/Value", AKind = Kind.Ink, B = "QuotaBanners/DaysLeft/Label", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.LaneGap - Tol.EdgePx, Frames = DaysFrames },
        new GapRule { Name = "quota-rule-met", A = "QuotaBanners/NewQuota/Rule", AKind = Kind.Rect, B = "QuotaBanners/NewQuota/Met", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.RuleClear, Frames = new[] { FrameQuotaNew } },
        new GapRule { Name = "quota-met-label", A = "QuotaBanners/NewQuota/Met", AKind = Kind.Ink, B = "QuotaBanners/NewQuota/Label", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.LaneGap - Tol.EdgePx, Frames = new[] { FrameQuotaNew } },
        new GapRule { Name = "quota-label-value", A = "QuotaBanners/NewQuota/Label", AKind = Kind.Ink, B = "QuotaBanners/NewQuota/Value", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.LaneGap - Tol.EdgePx, Frames = new[] { FrameQuotaNew } },
        new GapRule { Name = "quota-value-overtime", A = "QuotaBanners/NewQuota/Value", AKind = Kind.Ink, B = "QuotaBanners/NewQuota/Overtime", BKind = Kind.Ink, Axis = "y", MinPx = ShipPx.LaneGap - Tol.EdgePx, Frames = new[] { FrameQuotaNew } },
        // G3c: the receipt's hairlines keep their floors: the hint clears the heading rule, the rule the rows window, the
        // window the total rule, the total rule the total, and the total the double underline.
        new GapRule { Name = "desk-heading-hint", A = "DeskSale/Heading", AKind = Kind.Ink, B = "DeskSale/ScrollHint", BKind = Kind.Ink, Axis = "y", MinPx = DeskPx.LineGap, Frames = new[] { FrameDesk16 } },
        new GapRule { Name = "desk-hint-rule", A = "DeskSale/ScrollHint", AKind = Kind.Ink, B = "DeskSale/HeadRule", BKind = Kind.Rect, Axis = "y", MinPx = DeskPx.RuleClear, Frames = new[] { FrameDesk16 } },
        new GapRule { Name = "desk-heading-rule", A = "DeskSale/Heading", AKind = Kind.Ink, B = "DeskSale/HeadRule", BKind = Kind.Rect, Axis = "y", MinPx = DeskPx.RuleClear, Frames = DeskFrames },
        new GapRule { Name = "desk-rule-window", A = "DeskSale/HeadRule", AKind = Kind.Rect, B = "DeskSale/Rows", BKind = Kind.Rect, Axis = "y", MinPx = DeskPx.WindowGap - Tol.EdgePx, Frames = DeskFrames },
        new GapRule { Name = "desk-window-rule", A = "DeskSale/Rows", AKind = Kind.Rect, B = "DeskSale/TotalRule", BKind = Kind.Rect, Axis = "y", MinPx = DeskPx.WindowGap - Tol.EdgePx, Frames = DeskFrames },
        new GapRule { Name = "desk-rule-total", A = "DeskSale/TotalRule", AKind = Kind.Rect, B = "DeskSale/Total", BKind = Kind.InkSubtree, Axis = "y", MinPx = DeskPx.RuleClear, Frames = DeskFrames },
        new GapRule { Name = "desk-total-underline", A = "DeskSale/Total", AKind = Kind.InkSubtree, B = "DeskSale/Underline0", BKind = Kind.Rect, Axis = "y", MinPx = DeskPx.LineGap, Frames = DeskFrames },
        // G3c: the landing card's lines stack top-down clear of each other: the header, its rule, the summary, the risk.
        new GapRule { Name = "planet-under-vitals", A = "Vitals", AKind = Kind.VisualSubtree, B = "PlanetCard/Plate", BKind = Kind.Rect, Axis = "y", MinPx = PlanetPx.HudClear, Frames = PlanetFrames },
        new GapRule { Name = "planet-header-rule", A = "PlanetCard/Header", AKind = Kind.InkSubtree, B = "PlanetCard/HeaderRule", BKind = Kind.Rect, Axis = "y", MinPx = PlanetPx.LineClear, Frames = PlanetFrames },
        new GapRule { Name = "planet-rule-summary", A = "PlanetCard/HeaderRule", AKind = Kind.Rect, B = "PlanetCard/Summary", BKind = Kind.Ink, Axis = "y", MinPx = PlanetPx.LineClear, Frames = PlanetFrames },
        // #1523 G3g: the hazard stamp stands clear of the summary beside it, its caption over the grade.
        new GapRule { Name = "planet-summary-stamp", A = "PlanetCard/Summary", AKind = Kind.Ink, B = "PlanetCard/Risk", BKind = Kind.InkSubtree, Axis = "x", MinPx = PlanetPx.StampClear, Frames = PlanetFrames },
        new GapRule { Name = "planet-stamp-label-grade", A = "PlanetCard/Risk/Label", AKind = Kind.Ink, B = "PlanetCard/Risk/Value", BKind = Kind.Ink, Axis = "y", MinPx = PlanetPx.LineClear, Frames = PlanetFrames },
        // #1523 G3g: the letterbox's title line: the dot between the moon and the weather, clear of both; the contract
        // name on the right, clear of the weather; the status clear of the ticker on its right.
        new GapRule { Name = "loading-moon-dot", A = "Loading/TopBand/Moon", AKind = Kind.Ink, B = "Loading/TopBand/Weather/Dot", BKind = Kind.Ink, Axis = "x", MinPx = LoadingPx.LineClear, Frames = LoadingFrames },
        new GapRule { Name = "loading-dot-weather", A = "Loading/TopBand/Weather/Dot", AKind = Kind.Ink, B = "Loading/TopBand/Weather", BKind = Kind.Ink, Axis = "x", MinPx = LoadingPx.LineClear, Frames = LoadingFrames },
        new GapRule { Name = "loading-weather-contract", A = "Loading/TopBand/Weather", AKind = Kind.InkSubtree, B = "Loading/TopBand/Contract", BKind = Kind.Ink, Axis = "x", MinPx = LoadingPx.ContractClear, Frames = LoadingFrames },
        new GapRule { Name = "loading-status-ticker", A = "Loading/Status", AKind = Kind.Ink, B = "Loading/Ticker", BKind = Kind.Rect, Axis = "x", MinPx = LoadingPx.StatusClear, Frames = LoadingFrames },
    };

    internal static readonly TextRule[] TextRules =
    {
        // P1 (2026-10-23 playtest): the side objective's label reads OPTIONAL and the card's separator (Lawson's wording,
        // D5; separator by coordinator ruling).
        new TextRule { Path = "ContractCard/Rows/Side/Label", Expected = "OPTIONAL \u00B7", Frames = new[] { FrameRest } },
        // G3a: the all-dead lanes are the prefab's own text (the view never writes them).
        new TextRule { Path = "RoundEnd/Report/Rows/AllDead/Survivors", Expected = "NO SURVIVORS", Frames = new[] { FrameAllDead } },
        new TextRule { Path = "RoundEnd/Report/Rows/AllDead/Scrap", Expected = "ALL SCRAP LOST", Frames = new[] { FrameAllDead } },
        // G3c: the stamp lane is the prefab's own text (the view only shows or hides it).
        new TextRule { Path = "QuotaBanners/NewQuota/Met", Expected = QuotaMet, Frames = new[] { FrameQuotaNew } },
    };

    // G3c: the receipt's rows window clips inside the plate at both screens.
    internal static readonly MaskRule[] MaskRules =
    {
        new MaskRule { Path = "DeskSale/Rows", Plate = "DeskSale/Plate", Frames = DeskFrames },
    };

    // #1523 G3g (G3c-3 matched the risk line to the name): the stamp's HAZARD LEVEL: caption reads at the CELESTIAL BODY:
    // caption's size, its cap height theirs; the name (40 px) and the grade (64 px) stand above both.
    internal static readonly CapRule[] CapRules =
    {
        new CapRule { Path = "PlanetCard/Risk/Label", Of = "PlanetCard/Header/Label", TolPx = 1f, Frames = PlanetFrames },
    };

    // card-width (#1523 P3). Each card's width is named. Rest (4 objectives, side, fault), lanes (Objectives2[1]) and result
    // (its CASUALTIES line) each hold a line that reaches PlateWidth, which wraps there and leaves a ragged edge, so they sit
    // at PlateWidth with no ceiling. The one-line card fits at the 320 px minimum (its widest ink ends about 11 px inside
    // the card) and the four-row card's counter row sets 360 (about 20 px inside), both under the one-step ceiling, so
    // reverting either to PlateWidth fails. The belt is not text the card fits. Plate is the drawn card, Frame.
    private static readonly string[] CardTextScopes = { "ContractCard/HeaderDock", "ContractCard/Rows" };

    internal static readonly CardWidthRule[] CardWidthRules =
    {
        new CardWidthRule { Plate = "ContractCard/Frame", Scopes = CardTextScopes, ExpectWidthPx = CardWidth.PlateWidthPx, Frames = new[] { FrameRest, FrameLanes, FrameResult } },
        new CardWidthRule { Plate = "ContractCard/Frame", Scopes = CardTextScopes, ExpectWidthPx = CardWidth.MinWidthPx, Frames = new[] { FrameOneLine } },
        new CardWidthRule { Plate = "ContractCard/Frame", Scopes = CardTextScopes, ExpectWidthPx = 360f, Frames = new[] { FrameFourRows } },
    };

    // plate-contains-rows. Text-fit already holds the ink inside the card; this rule holds the card's rect against
    // the height rule itself, and asserts the objective wrapped so the frame covers a row that takes two lines.
    internal static readonly CardContainRule[] CardContainRules =
    {
        new CardContainRule { Card = "ContractCard", Plate = "ContractCard/Frame", Rows = "ContractCard/Rows", Text = "ContractCard/Rows/Objective0/Text", MinLines = 2, Frames = new[] { FrameTwoLinesWithBelt } },
    };

    // clear: the card has no plate. Its Plate node keeps the card's rect (Core fits its width) and draws nothing, in every
    // frame that mounts the card.
    internal static readonly ClearRule[] ClearRules =
    {
        new ClearRule { Path = "ContractCard/Plate", Frames = new[] { FrameRest, FrameLanes, FrameResult, FrameIntro0, FrameIntro3, FrameIntroEnd, FrameOneLine, FrameFourRows, FrameTwoLinesWithBelt } },
    };

    private static GapRule SlotGap(int n) => new GapRule
    {
        Name = "slot-gap-" + n, A = "Hotbar/Slot" + n, AKind = Kind.Rect, B = "Hotbar/Slot" + (n + 1), BKind = Kind.Rect, Axis = "x",
        EqualTo = n == 0 ? null : "slot-gap-0", Frames = HudFrames,
    };
}
