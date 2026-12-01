using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H1): the Hairline HUD theme. Registered unconditionally by <c>UiPlugin</c>, and available
    /// only once the theme bundle holds every prefab in <see cref="HudPrefabContract.Keys"/>.
    ///
    /// <para><b>One partial file per slice.</b> Each slice maps its surfaces in its own partial method
    /// (H1 gameplay, H2 events, H3 round end, H4 contracts, H5 upgrades) and never edits another
    /// slice's file. Map with <c>map.Add</c>, so two slices claiming one surface fail loudly.</para>
    ///
    /// <para><b>Engine-free core.</b> This file and <c>HairlineThemePackage.Gameplay.cs</c> read the bundle
    /// and the prefab layer only through <see cref="IThemePrefabAssets"/>, so the regression suites compile them and
    /// run the real availability rule and prefab wiring. Everything that needs the plugin (the bundle-backed
    /// constructor, the code-drawn renderers) lives in the other partial files.</para>
    /// </summary>
    internal sealed partial class HairlineThemePackage : HudThemePackage
    {
        /// <summary>
        /// The prefab keys Hairline needs to be available: every contract key, including the four
        /// ship-screen prefabs whose renderers landed in #1523 G3d.
        /// </summary>
        internal static readonly IReadOnlyList<string> RequiredPrefabKeys = Array.AsReadOnly(new[]
        {
            HudPrefabContract.Vitals, HudPrefabContract.Hotbar, HudPrefabContract.Clock,
            HudPrefabContract.Scan, HudPrefabContract.Notifications, HudPrefabContract.ControlTips, HudPrefabContract.ContractCard,
            HudPrefabContract.Chat, HudPrefabContract.RoundEnd,
            HudPrefabContract.QuotaBanners, HudPrefabContract.DeskSale, HudPrefabContract.PlanetCard, HudPrefabContract.Loading,
            HudPrefabContract.PickupRows, HudPrefabContract.DeathScreen
        });

        private readonly HudRendererCache _renderers;
        private readonly IThemePrefabAssets _assets;

        /// <summary>Maps every slice's surfaces over <paramref name="assets"/>, where the prefabs and their canvas come from.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="assets"/> is null.</exception>
        internal HairlineThemePackage(IThemePrefabAssets assets)
            : base(HudTheme.Hairline, "Hairline")
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            var map = new Dictionary<HudSurface, Func<HudSurfaceRenderer>>();
            RegisterGameplayRenderers(map);
            RegisterChromeRenderers(map);
            RegisterEventRenderers(map);
            RegisterRoundEndRenderers(map);
            RegisterContractRenderers(map);
            RegisterUpgradesRenderers(map);
            _renderers = new HudRendererCache(map);
        }

        /// <summary>
        /// #1523 (S3): true once the theme bundle supplies every required Hairline prefab and each passes the bind-point
        /// contract (which needs the static Hairline font). The code-drawn surfaces fall back on their own
        /// strokes and font without a sprite, so the sprite set no longer gates the theme. LCVR's VR
        /// session keeps the stock HUD instead, without changing the requested theme.
        /// </summary>
        public override bool IsAvailable => CanDraw(_assets);

        /// <summary>One cached renderer per surface; null leaves that surface's vanilla drawing.</summary>
        public override HudSurfaceRenderer GetRenderer(HudSurface surface) => _renderers.Get(surface);

        /// <summary>
        /// Hairline's availability rule over <paramref name="assets"/>, which the Immersive package shares: outside VR,
        /// with every <see cref="RequiredPrefabKeys"/> prefab complete.
        /// </summary>
        internal static bool CanDraw(IThemePrefabAssets assets) => !LcvrSession.InVr
            && assets.IsThemePrefabComplete(HudTheme.Hairline, RequiredPrefabKeys);

        /// <summary>S3: the prefab-drawn vitals, hotbar and clock, and the utility slot and compass they carry.</summary>
        partial void RegisterGameplayRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);

        /// <summary>H1: the code-drawn chat and control tips.</summary>
        partial void RegisterChromeRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);

        /// <summary>H2: event surfaces.</summary>
        partial void RegisterEventRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);

        /// <summary>H3: round-end surfaces.</summary>
        partial void RegisterRoundEndRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);

        /// <summary>H4: Contracted's surfaces.</summary>
        partial void RegisterContractRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);

        /// <summary>H5: Y4NGZUpgrades' surfaces.</summary>
        partial void RegisterUpgradesRenderers(Dictionary<HudSurface, Func<HudSurfaceRenderer>> map);
    }
}
