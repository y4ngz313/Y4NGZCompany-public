using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The Immersive HUD theme: the clock, compass, hotbar, control tips, vitals, utility slot, chat, notification line,
    /// scrap pickup line, planet card, contract card, scan, loading text, Command Net radar, Y4NGZUpgrades' perk row and the
    /// round-end pages (report, XP, fines, quota banners and desk receipt) on the helmet's glass while the frame draws, the
    /// vitals, utility slot and perk row only while the bundle holds their mesh parts (<see cref="MeshParts"/>), the chat only
    /// while it holds the chat's
    /// (<see cref="ChatMeshParts"/>), the notification line and the scrap pickup line only while it holds the warning mark
    /// (<see cref="NoticeMeshParts"/>), the planet card only beside those vitals and while it holds the moon card's
    /// (<see cref="MoonCardParts"/>), the contract card only while it holds the contract card's
    /// (<see cref="ContractCardMeshParts"/>), the scan only while it holds the scan's markers (<see cref="ScanMeshParts"/>)
    /// and the warning mark, the round-end pages only while it holds theirs (<see cref="RoundEndParts"/>), Y4NGZUpgrades'
    /// player menu restyled flat in place (<see cref="VisorPlayerMenuRenderer"/>) while the frame draws, and every other
    /// surface, and these while they are not drawn, left to Vanilla (a null renderer). Registered by <c>UiPlugin</c> beside
    /// Hairline; available exactly while Hairline is, since the frame draws with Hairline's font and its control tips
    /// keep Hairline's ControlTips prefab (its lines and cursor hidden; the frame draws the crosshair).
    /// <para><b>Engine-free.</b> The frame comes in through <see cref="ImmersiveSurfaceRegistry"/> and the bundle through
    /// <see cref="IThemePrefabAssets"/>, so the regression suites compile this file and run its real surface switch.</para>
    /// </summary>
    internal sealed partial class ImmersiveThemePackage : HudThemePackage
    {
        // The mesh parts by name: the vitals' lines that never change, health and stamina each as a fill and a rest, and
        // the utility slot's outline, plain and while the slot is held.
        internal const string VitalsStatic = "vitals-static";
        internal const string HealthFill = "vitals-health-fill";
        internal const string HealthRest = "vitals-health-rest";
        internal const string StaminaFill = "vitals-stamina-fill";
        internal const string StaminaRest = "vitals-stamina-rest";
        internal const string UtilityOutline = "utility-outline";
        internal const string UtilitySelected = "utility-outline-selected";

        /// <summary>Every mesh part the vitals and utility slot draw: the package hands them out only while all of them load and pass.</summary>
        internal static readonly string[] MeshParts =
            { VitalsStatic, HealthFill, HealthRest, StaminaFill, StaminaRest, UtilityOutline, UtilitySelected };

        // The chat's mesh parts by name: the spine and the typing line (both stretched), the newest row's marker and the caret.
        internal const string ChatSpine = "chat-spine";
        internal const string ChatTypingLine = "chat-typing-line";
        internal const string ChatMarker = "chat-marker";
        internal const string ChatCaret = "chat-caret";

        /// <summary>Every mesh part the chat draws: the package hands the chat out only while all of them load and pass.</summary>
        internal static readonly string[] ChatMeshParts = { ChatSpine, ChatTypingLine, ChatMarker, ChatCaret };

        // The moon card's mesh parts by name: the leader line (filled along its uv), the storm bolt beside the weather, the
        // print caret, the wire globe (turned in its own axes) and its flat rim.
        internal const string MoonCardLeader = "moon-card-leader";
        internal const string MoonCardBolt = "moon-card-weather-bolt";
        internal const string MoonCardCaret = "moon-card-caret";
        internal const string MoonCardGlobe = "moon-card-globe";
        internal const string MoonCardRim = "moon-card-globe-rim";

        /// <summary>
        /// Every mesh part the moon card draws: the package hands the planet card out only while all of them load and pass
        /// and it hands out the vitals.
        /// </summary>
        internal static readonly string[] MoonCardParts = { MoonCardLeader, MoonCardBolt, MoonCardCaret, MoonCardGlobe, MoonCardRim };

        // The contract card's mesh parts by name: the line (filled along its uv), its start and end ticks, a checklist row's
        // open, done and failed box, and the title's and the lines' print carets.
        internal const string ContractLine = "contract-line";
        internal const string ContractStartTick = "contract-start-tick";
        internal const string ContractEndTick = "contract-end-tick";
        internal const string ContractBoxOpen = "contract-box-open";
        internal const string ContractBoxDone = "contract-box-done";
        internal const string ContractBoxFailed = "contract-box-failed";
        internal const string ContractCaretTitle = "contract-caret-title";
        internal const string ContractCaretGoal = "contract-caret-goal";

        /// <summary>
        /// Every mesh part the contract card draws: the package hands the contract card out only while all of them load and pass.
        /// A bundle from before the checklist has no boxes, so the frame draws no card, said once in the log.
        /// </summary>
        internal static readonly string[] ContractCardMeshParts =
        {
            ContractLine, ContractStartTick, ContractEndTick, ContractBoxOpen, ContractBoxDone, ContractBoxFailed, ContractCaretTitle,
            ContractCaretGoal,
        };

        private bool _contractPartsLogged; // the package writes the missing-card-part line once

        // The frame hotbar's bar parts: one upright charge tick per place, and one ammo block filled and as an empty outline.
        internal const string ChargeTick0 = "charge-bar-tick-0";
        internal const string ChargeTick1 = "charge-bar-tick-1";
        internal const string ChargeTick2 = "charge-bar-tick-2";
        internal const string ChargeTick3 = "charge-bar-tick-3";
        internal const string ChargeTick4 = "charge-bar-tick-4";
        internal const string ChargeTick5 = "charge-bar-tick-5";
        internal const string ChargeTick6 = "charge-bar-tick-6";
        internal const string ChargeTick7 = "charge-bar-tick-7";
        internal const string ChargeTick8 = "charge-bar-tick-8";
        internal const string ChargeTick9 = "charge-bar-tick-9";
        internal const string AmmoFilled = "ammo-bar-filled-0";
        internal const string AmmoOpen = "ammo-bar-open-0";

        /// <summary>
        /// Every mesh part the frame hotbar's bars draw, the ten ticks in order and then the filled and open block: the
        /// hotbar draws bars only while all of them load and pass (<see cref="DrawsHotbarBars"/>). The round-end page draws
        /// the ten ticks as well, under its own gate (<see cref="RoundEndParts"/>).
        /// </summary>
        internal static readonly string[] HotbarBarParts =
        {
            ChargeTick0, ChargeTick1, ChargeTick2, ChargeTick3, ChargeTick4, ChargeTick5, ChargeTick6, ChargeTick7, ChargeTick8,
            ChargeTick9, AmmoFilled, AmmoOpen,
        };

        /// <summary>
        /// The frame hotbar draws its charge and ammo bars: <paramref name="assets"/> holds every
        /// <see cref="HotbarBarParts"/> entry and each passes. The hotbar asks only here.
        /// </summary>
        internal static bool DrawsHotbarBars(IThemePrefabAssets assets) => assets.HasMeshes(HudTheme.Immersive, HotbarBarParts);

        /// <summary>
        /// The warning mark of the notification line; the pickup line shares its gate, so a bundle without it leaves both
        /// lines Vanilla's. The scan's enemy marker is the same part, named once in <see cref="VisorScanTable.EnemyPart"/>.
        /// </summary>
        internal const string WarningTriangle = VisorScanTable.EnemyPart;

        /// <summary>Every mesh part the two text lines draw, apart from the vitals' <see cref="MeshParts"/>.</summary>
        internal static readonly string[] NoticeMeshParts = { WarningTriangle };

        /// <summary>The small warning mark beside the vitals' weight and CRITICAL INJURY caption.</summary>
        internal const string WarningTriangleSmall = "warning-small-triangle";

        /// <summary>Every mesh part the small warning mark draws, apart from <see cref="MeshParts"/>.</summary>
        internal static readonly string[] WarningTriangleSmallParts = { WarningTriangleSmall };

        /// <summary>
        /// The vitals draw the weight and the CRITICAL INJURY caption: <paramref name="assets"/> holds every
        /// <see cref="WarningTriangleSmallParts"/> entry and each passes. The health and stamina lines draw without it; the
        /// round-end pages draw it under their own gate (<see cref="RoundEndParts"/>).
        /// </summary>
        internal static bool DrawsWarningTriangleSmall(IThemePrefabAssets assets) => assets.HasMeshes(HudTheme.Immersive, WarningTriangleSmallParts);

        /// <summary>
        /// Every mesh part the scan draws apart from the warning mark (an enemy's marker): the scrap ring and the location
        /// diamond, named once in <see cref="VisorScanTable"/>. The package hands the scan out only while all of them and the
        /// mark load and pass.
        /// </summary>
        internal static readonly string[] ScanMeshParts = { VisorScanTable.ScrapPart, VisorScanTable.LocationPart };

        /// <summary>
        /// Every mesh part the round-end pages draw: the charge ticks (the report's collected share), the warning triangle
        /// (the fines row) and the small one (a lost crew member, a failed outcome). The report, XP, fines, quota banner and
        /// desk receipt surfaces are handed out together, only while all of them load and pass.
        /// </summary>
        internal static readonly string[] RoundEndParts =
        {
            ChargeTick0, ChargeTick1, ChargeTick2, ChargeTick3, ChargeTick4, ChargeTick5, ChargeTick6, ChargeTick7, ChargeTick8,
            ChargeTick9, WarningTriangle, WarningTriangleSmall,
        };

        /// <summary>
        /// True from a report that started while the saved theme was Immersive and the frame did not draw (the local player
        /// dead or not in control) until the round is over or the next report's fill: the report, XP and fines stay
        /// Vanilla's for that whole report, the frame's return included. The quota banners and the desk receipt are not held.
        /// </summary>
        internal static bool HoldsRoundEndStock { get; private set; }

        /// <summary>
        /// A report's fill: holds the report, XP and fines on Vanilla's for this report when <paramref name="immersiveSaved"/>
        /// and not <paramref name="frameDraws"/>, and lets go of the last report's hold otherwise.
        /// </summary>
        internal static void OnReportStart(bool immersiveSaved, bool frameDraws) => HoldRoundEndStock(immersiveSaved && !frameDraws);

        /// <summary>The round is over (the ship leaves or resets, or the session ends): lets go of the hold.</summary>
        internal static void OnRoundOver() => HoldRoundEndStock(false);

        // A change of the hold re-reads the active package's renderers, so the surfaces and their owners follow it.
        private static void HoldRoundEndStock(bool hold)
        {
            if (HoldsRoundEndStock == hold)
                return;
            HoldsRoundEndStock = hold;
            HudThemePackages.RefreshRenderers();
        }

        private readonly IThemePrefabAssets _assets;
        private readonly ImmersiveSurfaceRegistry _frame;
        // The frame's clock draws the compass strip: the stock compass hides while that clock holds a live attachment.
        private readonly HudHideOnlyRenderer _compass;
        // The frame's vitals draw the utility slot beside the frame's hotbar row: the stock slot hides while both hold a
        // live attachment.
        private readonly HudHideOnlyRenderer _utility;
        // Y4NGZUpgrades' token strip: its line draws on the frame's XP block, so the strip hides while that block is drawn.
        private readonly VisorRoundEndTokenStripRenderer _tokens = new VisorRoundEndTokenStripRenderer();
        // Y4NGZUpgrades' player menu: restyled in place on its own canvas while the frame draws, never on the glass.
        private readonly VisorPlayerMenuRenderer _menu = new VisorPlayerMenuRenderer();

        /// <summary>The package over <paramref name="assets"/>, handing out <paramref name="frame"/>'s renderers while it draws.</summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal ImmersiveThemePackage(IThemePrefabAssets assets, ImmersiveSurfaceRegistry frame)
            : base(HudTheme.Immersive, "Immersive")
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            _frame = frame ?? throw new ArgumentNullException(nameof(frame));
            _compass = new HudHideOnlyRenderer(() => _frame.Carries(HudSurface.Clock));
            _utility = new HudHideOnlyRenderer(() => _frame.Carries(HudSurface.Vitals) && _frame.Carries(HudSurface.Hotbar));
        }

        /// <summary>Hairline's availability: outside VR, with every Hairline contract prefab complete.</summary>
        public override bool IsAvailable => HairlineThemePackage.CanDraw(_assets);

        /// <summary>
        /// The frame's renderer for the clock, hotbar, control tips, the loading text and the Command Net radar while it draws, for the vitals while it draws and
        /// the bundle holds every <see cref="MeshParts"/> entry, for the chat while it draws and the bundle holds every
        /// <see cref="ChatMeshParts"/> entry, for the notifications and the scrap pickup line while it draws and the bundle
        /// holds every <see cref="NoticeMeshParts"/> entry, for the planet card while it draws, hands out the vitals and
        /// the bundle holds every <see cref="MoonCardParts"/> entry, for the contract card while it draws and the bundle
        /// holds every <see cref="ContractCardMeshParts"/> entry, for the scan while it draws and the bundle holds every
        /// <see cref="ScanMeshParts"/> and <see cref="NoticeMeshParts"/> entry, and for the report, XP, fines, quota banners
        /// and desk receipt while it draws and the bundle holds every <see cref="RoundEndParts"/> entry, the report, XP and
        /// fines only while no report holds them on Vanilla's (<see cref="HoldsRoundEndStock"/>), for Y4NGZUpgrades' perk
        /// row while it hands out the vitals, and for Y4NGZUpgrades' player menu while it draws; the compass's hide-only claim
        /// while it draws the clock, the utility slot's while it draws the vitals, and the token strip's while it draws the XP.
        /// Null for every other surface and for all of these while they are not drawn.
        /// </summary>
        public override HudSurfaceRenderer GetRenderer(HudSurface surface)
        {
            switch (surface)
            {
                case HudSurface.Clock:
                case HudSurface.Hotbar:
                case HudSurface.ControlTips:
                case HudSurface.Loading:
                case HudSurface.Minimap:
                    return _frame.For(surface);
                case HudSurface.Compass:
                    return _frame.For(HudSurface.Clock) != null ? _compass : null;
                case HudSurface.Notifications:
                case HudSurface.ScrapCollected:
                    return Notice(surface);
                case HudSurface.Vitals:
                    return Vitals();
                case HudSurface.Chat:
                    return Chat();
                case HudSurface.PlanetCard:
                    return PlanetCard();
                case HudSurface.ContractCard:
                    return ContractCard();
                case HudSurface.UtilitySlot:
                    return Vitals() != null ? _utility : null;
                case HudSurface.PerkStatus:
                    return Vitals() != null ? _frame.For(surface) : null;
                case HudSurface.Scan:
                    return Scan();
                case HudSurface.PlayerMenu:
                    return _frame.Draws ? _menu : null;
                case HudSurface.RoundReport:
                case HudSurface.XpRank:
                case HudSurface.Fines:
                    return HoldsRoundEndStock ? null : RoundEnd(surface);
                case HudSurface.TokenStrip:
                    return HoldsRoundEndStock || RoundEnd(HudSurface.XpRank) == null ? null : _tokens;
                case HudSurface.Quota:
                case HudSurface.DeskSale:
                    return RoundEnd(surface);
                default:
                    return null;
            }
        }

        private VisorFrameRenderer Notice(HudSurface surface)
        {
            VisorFrameRenderer notice = _frame.For(surface);
            return notice != null && _assets.HasMeshes(HudTheme.Immersive, NoticeMeshParts) ? notice : null;
        }

        private VisorFrameRenderer Scan()
        {
            VisorFrameRenderer scan = _frame.For(HudSurface.Scan);
            return scan != null && _assets.HasMeshes(HudTheme.Immersive, ScanMeshParts)
                && _assets.HasMeshes(HudTheme.Immersive, NoticeMeshParts) ? scan : null;
        }

        private VisorFrameRenderer Vitals()
        {
            VisorFrameRenderer vitals = _frame.For(HudSurface.Vitals);
            return vitals != null && _assets.HasMeshes(HudTheme.Immersive, MeshParts) ? vitals : null;
        }

        private VisorFrameRenderer Chat()
        {
            VisorFrameRenderer chat = _frame.For(HudSurface.Chat);
            return chat != null && _assets.HasMeshes(HudTheme.Immersive, ChatMeshParts) ? chat : null;
        }

        private VisorFrameRenderer ContractCard()
        {
            VisorFrameRenderer card = _frame.For(HudSurface.ContractCard);
            if (card == null)
                return null;
            if (_assets.HasMeshes(HudTheme.Immersive, ContractCardMeshParts))
                return card;
            if (!_contractPartsLogged)
            {
                _contractPartsLogged = true;
                UiPlugin.Log?.LogInfo("[Y4NGZUI] Immersive contract card: the theme bundle lacks a card part (a bundle from before the "
                    + "checklist boxes), so the frame does not draw the contract card.");
            }

            return null;
        }

        private VisorFrameRenderer RoundEnd(HudSurface surface)
        {
            VisorFrameRenderer page = _frame.For(surface);
            return page != null && _assets.HasMeshes(HudTheme.Immersive, RoundEndParts) ? page : null;
        }

        // The vitals' controller draws the card: without the frame's vitals nothing would.
        private VisorFrameRenderer PlanetCard()
        {
            VisorFrameRenderer card = _frame.For(HudSurface.PlanetCard);
            return card != null && Vitals() != null && _assets.HasMeshes(HudTheme.Immersive, MoonCardParts) ? card : null;
        }
    }
}
