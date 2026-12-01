using System;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>#1523 H5: the Hairline ink a themed part draws in; the attachments turn each into a color.</summary>
    internal enum HairlineUpgradesInk
    {
        /// <summary>Primary ink.</summary>
        Ink,

        /// <summary>Secondary text and idle strokes.</summary>
        InkDim,

        /// <summary>Selection and emphasis.</summary>
        Accent,

        /// <summary>Critical states.</summary>
        Danger,

        /// <summary>Ink at <see cref="HairlineUpgradesHudLook.GridAlpha"/>: the minimap's range rings and crosshair.</summary>
        Grid,

        /// <summary>Black at <see cref="HairlineUpgradesHudLook.PlateAlpha"/>: the dark, see-through fill behind the map and the token strip.</summary>
        Plate,

        /// <summary>Ink at <see cref="HairlinePlayerMenuLook.MenuDimAlpha"/>: the player menu's secondary text, readable over its busy body.</summary>
        MenuDim,
    }

    /// <summary>#1523 H5: which Upgrades HUD surface a bound root is, by its GameObject name.</summary>
    internal enum HairlineUpgradesHudRoot
    {
        None,
        Minimap,
        AmmoRow,
        TokenStrip,

        /// <summary>#701: Y4NGZUpgrades' perk status row.</summary>
        PerkStatus,
    }

    /// <summary>#1523 H5: a direct child of the Command Net minimap root.</summary>
    internal enum HairlineMinimapPart
    {
        /// <summary>Not a stock child (pooled markers live under the marker layers, never here).</summary>
        Unknown,
        Radar,
        TacticalMarkers,
        NavigationMarkers,

        /// <summary>Stock frame, corner ticks, grid, scanlines and vignette: hidden while themed.</summary>
        StockChrome,
        BootLine,
    }

    /// <summary>#1523 H5: a direct child of BetterArmory's <c>AmmoCounter</c>.</summary>
    internal enum HairlineAmmoPart
    {
        Unknown,
        Plate,
        TitleStrip,
        Rule,
        Header,
        Rounds,
        RevBar,
    }

    /// <summary>#1523 H5: a direct child of BetterArmory's <c>ThrowableWidget</c>.</summary>
    internal enum HairlineThrowablePart
    {
        Unknown,
        Plate,

        /// <summary>The item sprite, tinted Ink.</summary>
        Icon,
        Label,
        ThrowKey,
        Count,
        SwapHint,

        /// <summary>The swap target's sprite.</summary>
        SwapIcon,

        /// <summary>The swap mark between the icons, a text.</summary>
        SwapGlyph,

        /// <summary>The held-kind underline.</summary>
        Rule,
    }

    /// <summary>#1523 H5: a direct child of the XP token strip.</summary>
    internal enum HairlineTokenStripPart
    {
        Unknown,
        Frame,
        Counter,
    }

    /// <summary>
    /// #1523 H5: Hairline's look for three Upgrades HUD surfaces (sheet <c>35_hairline_minimap_ammo_tokens</c>):
    /// the Command Net minimap, BetterArmory's ammo row and the XP token strip. Holds the consumer
    /// GameObject names the attachments find parts by (never a compile reference), the role and ink of
    /// each part, the chrome's names and geometry in 1080p pixels. The ammo part Hairline draws itself is
    /// <c>HairlineAmmoLook</c>.
    ///
    /// <para><b>No north marker.</b> The minimap does not turn with the player, but it is not north-up
    /// either: Command Net renders with the vanilla <c>MapCamera</c>'s authored rotation, whose screen-up
    /// is world (-X, +Z), so world +Z sits 45 degrees clockwise of the top (vanilla turns its own
    /// <c>CompassRose</c> about 44 degrees for the same reason). An <c>N</c> at the top would lie, so the
    /// dial carries none.</para>
    ///
    /// <para>Also the consumer names of Y4NGZUpgrades' perk status row (#701), which both themes dock beside
    /// their vitals and draw no chrome for.</para>
    ///
    /// <para>Engine-free on purpose (no UnityEngine types): <c>GlobalUiToggleRegression</c> links this
    /// file and runs rows H5-HUD1 to H5-HUD3, H5-HUD6 and H5-HUD9 against it.</para>
    /// </summary>
    internal static class HairlineUpgradesHudLook
    {
        // ---------------------------------------------------------------- consumer names: roots

        /// <summary>Y4NGZUpgrades <c>CommandNetPatch.EnsureMinimap</c>.</summary>
        internal const string MinimapRoot = "Y4NGZ_CommandNetMinimap";

        /// <summary>BetterArmory <c>AmmoCounterHud.EnsureCounter</c>: the stretched host of both rows.</summary>
        internal const string AmmoRowRoot = "Y4NGZUpgrades_AmmoCounterHost";

        /// <summary>Y4NGZUpgrades <c>ProgressionXpBarUi.EnsureMarksStrip</c>, under vanilla's <c>LevelUpBox</c>.</summary>
        internal const string TokenStripRoot = "Y4NGZ_TokensGrantedExtension";

        /// <summary>#701: Y4NGZUpgrades <c>PerkStatusSprite.Create</c>, on the vanilla HUD canvas.</summary>
        internal const string PerkStatusRoot = "Y4NGZPerkStatus";

        // ---------------------------------------------------------------- consumer names: minimap

        internal const string MinimapRadar = "VanillaRadarTexture";
        internal const string MinimapTacticalMarkers = "TacticalMarkers";
        internal const string MinimapNavigationMarkers = "NavigationMarkers";
        internal const string MinimapBootLine = "BootLine";

        /// <summary>The stock chrome with a fixed name: the frame edges, the 3x3 grid and the CRT vignette.</summary>
        internal static readonly string[] MinimapStockChromeNames =
        {
            "Top", "Bottom", "Left", "Right", "GridV1", "GridV2", "GridH1", "GridH2", "CrtVignette",
        };

        /// <summary>Numbered stock chrome: <c>CornerTick0..7</c> and <c>Scanline1..10</c>.</summary>
        internal static readonly string[] MinimapStockChromePrefixes = { "CornerTick", "Scanline" };

        // ---------------------------------------------------------------- consumer names: ammo row

        internal const string AmmoCounter = "AmmoCounter";
        internal const string ThrowableWidget = "ThrowableWidget";
        internal const string AmmoPlate = "Plate";
        internal const string AmmoTitleStrip = "TitleStrip";
        internal const string AmmoRule = "Rule";
        internal const string AmmoHeader = "Header";
        internal const string AmmoRounds = "Rounds";
        internal const string AmmoRevBar = "RevBar";

        /// <summary>The rev meter's fill, the only child of <see cref="AmmoRevBar"/>.</summary>
        internal const string AmmoRevFill = "Fill";

        internal const string ThrowableIcon = "Icon";
        internal const string ThrowableLabel = "Label";
        internal const string ThrowableThrowKey = "ThrowKey";
        internal const string ThrowableCount = "Count";
        internal const string ThrowableSwapHint = "SwapHint";
        internal const string ThrowableSwapIcon = "SwapIcon";
        internal const string ThrowableSwapGlyph = "SwapGlyph";

        // ---------------------------------------------------------------- consumer names: token strip

        internal static readonly string[] TokenStripFrameNames = { "FrameTop", "FrameBottom", "FrameLeft", "FrameRight" };
        internal const string TokenStripCounter = "Y4NGZ_TokensGrantedCounter";

        // ---------------------------------------------------------------- consumer names: perk status row (#701)

        /// <summary>The Lone Wolf icon's path under <see cref="PerkStatusRoot"/>.</summary>
        internal const string PerkStatusLoneWolf = "Icons/PerkStatus_LoneWolf";

        /// <summary>The Buddy System icon's path under <see cref="PerkStatusRoot"/>.</summary>
        internal const string PerkStatusBuddySystem = "Icons/PerkStatus_BuddySystem";

        // ---------------------------------------------------------------- owned chrome

        internal const string MinimapPanel = "HairlineMinimapPanel";
        internal const string MinimapMask = "HairlineMinimapMask";
        internal const string MinimapGrid = "HairlineMinimapGrid";
        internal const string MinimapChrome = "HairlineMinimapChrome";
        internal const string MinimapDial = "HairlineMinimapDial";
        internal const string AmmoPartChrome = "HairlineAmmoPart";
        internal const string ThrowableMarks = "HairlineThrowableMarks";
        internal const string AmmoTicker = "HairlineAmmoTicker";
        internal const string TokenStripChrome = "HairlineTokenStripChrome";

        /// <summary>The owned chrome roots (row H5-HUD2 keeps them clear of every consumer name).</summary>
        internal static readonly string[] ChromeNames =
        {
            MinimapPanel, MinimapMask, MinimapGrid, MinimapChrome, MinimapDial,
            AmmoPartChrome, ThrowableMarks, AmmoTicker, TokenStripChrome,
        };

        /// <summary>The prefix every owned object's name starts with; consumer name scans never match it.</summary>
        internal const string ChromePrefix = "Hairline";

        // ---------------------------------------------------------------- inks

        /// <summary>The minimap's range rings' and crosshair's alpha over <see cref="HairlineUpgradesInk.Ink"/>.</summary>
        internal const float GridAlpha = 0.3f;

        /// <summary>The map's and token strip's dark fill: black at this alpha.</summary>
        internal const float PlateAlpha = 0.45f;

        // ---------------------------------------------------------------- dial geometry (1080p px)

        /// <summary>Dial ticks around the map, one every <see cref="DialTickStepDegrees"/>.</summary>
        internal const int DialTickCount = 12;

        internal const float DialTickStepDegrees = 30f;

        /// <summary>A cardinal tick's length inward from the ring.</summary>
        internal const float CardinalTickLengthPx = 7f;

        /// <summary>Every other tick's length inward from the ring.</summary>
        internal const float MinorTickLengthPx = 3.5f;

        /// <summary>The range rings' radii as fractions of the map's radius, inside out.</summary>
        internal static readonly float[] RangeRingFractions = { 1f / 3f, 2f / 3f };

        /// <summary>TMP <c>characterSpacing</c> (em/100) of the letter-spaced Hairline labels.</summary>
        internal const float LabelSpacing = 10f;

        /// <summary>One screen-edge feather of the procedural rings, in 1080p px.</summary>
        internal const float FeatherPx = 1f;

        /// <summary>The range rings' and crosshair's stroke; the ring and ticks take Hairline's 1.5 px stroke.</summary>
        internal const float GridStrokePx = 1f;

        // ---------------------------------------------------------------- token strip geometry (1080p px)

        internal const float TokenBracketArmPx = 10f;
        internal const float TokenRuleInsetPx = 12f;
        internal const float TokenRuleBottomPx = 7f;
        internal const float TokenRuleTickHeightPx = 6f;

        /// <summary>The baseline rule's ticks, as fractions of its length.</summary>
        internal static readonly float[] TokenRuleTickFractions = { 0.25f, 0.5f, 0.75f };

        // ---------------------------------------------------------------- roles

        /// <summary>The surface a bound root is, by its name; <see cref="HairlineUpgradesHudRoot.None"/> for any other.</summary>
        internal static HairlineUpgradesHudRoot ClassifyRoot(string name)
        {
            if (Is(name, MinimapRoot))
                return HairlineUpgradesHudRoot.Minimap;
            if (Is(name, AmmoRowRoot))
                return HairlineUpgradesHudRoot.AmmoRow;
            if (Is(name, TokenStripRoot))
                return HairlineUpgradesHudRoot.TokenStrip;
            if (Is(name, PerkStatusRoot))
                return HairlineUpgradesHudRoot.PerkStatus;
            return HairlineUpgradesHudRoot.None;
        }

        /// <summary>The role of a direct child of the minimap root.</summary>
        internal static HairlineMinimapPart ClassifyMinimapChild(string name)
        {
            if (Is(name, MinimapRadar))
                return HairlineMinimapPart.Radar;
            if (Is(name, MinimapTacticalMarkers))
                return HairlineMinimapPart.TacticalMarkers;
            if (Is(name, MinimapNavigationMarkers))
                return HairlineMinimapPart.NavigationMarkers;
            if (Is(name, MinimapBootLine))
                return HairlineMinimapPart.BootLine;
            if (name == null)
                return HairlineMinimapPart.Unknown;
            if (Array.IndexOf(MinimapStockChromeNames, name) >= 0)
                return HairlineMinimapPart.StockChrome;
            for (int i = 0; i < MinimapStockChromePrefixes.Length; i++)
            {
                if (IsNumbered(name, MinimapStockChromePrefixes[i]))
                    return HairlineMinimapPart.StockChrome;
            }

            return HairlineMinimapPart.Unknown;
        }

        /// <summary>The role of a direct child of <c>AmmoCounter</c>.</summary>
        internal static HairlineAmmoPart ClassifyAmmoChild(string name)
        {
            switch (name)
            {
                case AmmoPlate: return HairlineAmmoPart.Plate;
                case AmmoTitleStrip: return HairlineAmmoPart.TitleStrip;
                case AmmoRule: return HairlineAmmoPart.Rule;
                case AmmoHeader: return HairlineAmmoPart.Header;
                case AmmoRounds: return HairlineAmmoPart.Rounds;
                case AmmoRevBar: return HairlineAmmoPart.RevBar;
                default: return HairlineAmmoPart.Unknown;
            }
        }

        /// <summary>The role of a direct child of <c>ThrowableWidget</c>.</summary>
        internal static HairlineThrowablePart ClassifyThrowableChild(string name)
        {
            switch (name)
            {
                case AmmoPlate: return HairlineThrowablePart.Plate;
                case ThrowableIcon: return HairlineThrowablePart.Icon;
                case ThrowableLabel: return HairlineThrowablePart.Label;
                case ThrowableThrowKey: return HairlineThrowablePart.ThrowKey;
                case ThrowableCount: return HairlineThrowablePart.Count;
                case ThrowableSwapHint: return HairlineThrowablePart.SwapHint;
                case ThrowableSwapIcon: return HairlineThrowablePart.SwapIcon;
                case ThrowableSwapGlyph: return HairlineThrowablePart.SwapGlyph;
                case AmmoRule: return HairlineThrowablePart.Rule;
                default: return HairlineThrowablePart.Unknown;
            }
        }

        /// <summary>The role of a direct child of the token strip.</summary>
        internal static HairlineTokenStripPart ClassifyTokenStripChild(string name)
        {
            if (Is(name, TokenStripCounter))
                return HairlineTokenStripPart.Counter;
            return name != null && Array.IndexOf(TokenStripFrameNames, name) >= 0
                ? HairlineTokenStripPart.Frame
                : HairlineTokenStripPart.Unknown;
        }

        /// <summary>The ink a throwable row part draws in; the plate is hidden and not inked.</summary>
        internal static bool TryThrowableInk(HairlineThrowablePart part, out HairlineUpgradesInk ink)
        {
            switch (part)
            {
                case HairlineThrowablePart.Icon:
                case HairlineThrowablePart.Label:
                case HairlineThrowablePart.Count:
                    ink = HairlineUpgradesInk.Ink;
                    return true;
                case HairlineThrowablePart.SwapIcon:
                case HairlineThrowablePart.SwapGlyph:
                case HairlineThrowablePart.ThrowKey:
                case HairlineThrowablePart.SwapHint:
                    ink = HairlineUpgradesInk.InkDim;
                    return true;
                case HairlineThrowablePart.Rule:
                    ink = HairlineUpgradesInk.Accent;
                    return true;
                default:
                    ink = HairlineUpgradesInk.Ink;
                    return false;
            }
        }

        /// <summary>
        /// The type size, in 1080p px, Hairline sets on a throwable text with TMP auto-size off: the throw key 14,
        /// the count 16, the swap hint 12. False for every other part, which keeps the consumer's size.
        /// </summary>
        internal static bool TryThrowableTypeSize(HairlineThrowablePart part, out float size)
        {
            switch (part)
            {
                case HairlineThrowablePart.ThrowKey:
                    size = 14f;
                    return true;
                case HairlineThrowablePart.Count:
                    size = 16f;
                    return true;
                case HairlineThrowablePart.SwapHint:
                    size = 12f;
                    return true;
                default:
                    size = 0f;
                    return false;
            }
        }

        // ---------------------------------------------------------------- dial

        /// <summary>Whether dial tick <paramref name="index"/> sits on a quarter turn (0, 90, 180, 270 degrees).</summary>
        internal static bool IsCardinalTick(int index) => index % 3 == 0;

        /// <summary>Tick <paramref name="index"/>'s angle, degrees clockwise from the top.</summary>
        internal static float DialTickAngleDegrees(int index) => index * DialTickStepDegrees;

        /// <summary>Tick <paramref name="index"/>'s length inward from the ring, 1080p px.</summary>
        internal static float DialTickLengthPx(int index) => IsCardinalTick(index) ? CardinalTickLengthPx : MinorTickLengthPx;

        /// <summary>
        /// How far the radar texture sits inside the minimap root on each side: half the difference of their
        /// shorter sides. The circular map is inscribed in the radar, not the root, so no flat radar edge shows.
        /// </summary>
        internal static float MapInset(float rootWidth, float rootHeight, float radarWidth, float radarHeight) =>
            Math.Max(0f, (Math.Min(rootWidth, rootHeight) - Math.Min(radarWidth, radarHeight)) * 0.5f);

        /// <summary>The map circle's radius in a rect <paramref name="width"/> by <paramref name="height"/>, <paramref name="inset"/> in from its shorter side.</summary>
        internal static float MapRadius(float width, float height, float inset) =>
            Math.Max(0f, Math.Min(width, height) * 0.5f - inset);

        // ---------------------------------------------------------------- plumbing

        private static bool Is(string name, string expected) => string.Equals(name, expected, StringComparison.Ordinal);

        // A prefix followed by one or more digits and nothing else.
        private static bool IsNumbered(string name, string prefix)
        {
            if (name.Length <= prefix.Length || !name.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            for (int i = prefix.Length; i < name.Length; i++)
            {
                if (name[i] < '0' || name[i] > '9')
                    return false;
            }

            return true;
        }
    }
}
