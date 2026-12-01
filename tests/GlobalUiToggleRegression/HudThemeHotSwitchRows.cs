using System;
using Y4NGZCompany.Experience.UITheme;

namespace GlobalUiToggleRegression
{
    internal static class HudThemeHotSwitchRows
    {
        private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                SwitchingToVanillaAndBackUpdatesEverySurfaceOnce(assert);
                PublishingBeforeFirstResolveKeepsOwnerProbesLazy(assert);
                VanillaOutranksForcedOnCoverage(assert);
                VanillaHairlineVanillaRoundTripReturnsEverySurface(assert);
            }
            finally
            {
                Reset();
            }
        }

        private static void SwitchingToVanillaAndBackUpdatesEverySurfaceOnce(Action<bool, string> assert)
        {
            Reset();
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve(); // Y4NGZUI resolves once at HUD session start.
            assert(AllSurfacesHaveOwner(HudSurfaceOwnerKind.Y4ngzUi),
                $"G1: Hairline must initially give all {Surfaces.Length} HUD surfaces to Y4NGZUI.");

            int ownershipEvents = 0;
            int skinEvents = 0;
            bool skinReadersSawResolvedOwnership = true;
            HudSurfaceOwnership.OwnershipChanged += () => ownershipEvents++;
            UiThemeState.SkinChanged += theme =>
            {
                skinEvents++;
                HudSurfaceOwnerKind expected = theme == HudTheme.Vanilla
                    ? HudSurfaceOwnerKind.Stock : HudSurfaceOwnerKind.Y4ngzUi;
                skinReadersSawResolvedOwnership &= AllSurfacesHaveOwner(expected) && SkinIs(theme);
            };

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(ownershipEvents == 1 && skinEvents == 1,
                "G1: switching to Vanilla must notify ownership and skin readers exactly once.");
            assert(AllSurfacesHaveOwner(HudSurfaceOwnerKind.Stock) && SkinIs(HudTheme.Vanilla),
                $"G1: switching to Vanilla must restore all {Surfaces.Length} stock surfaces and the Vanilla skin.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(ownershipEvents == 2 && skinEvents == 2
                && AllSurfacesHaveOwner(HudSurfaceOwnerKind.Y4ngzUi) && SkinIs(HudTheme.Hairline),
                "G1: switching back to Hairline must reacquire every surface and notify each signal once more.");
            assert(skinReadersSawResolvedOwnership,
                "G1: SkinChanged readers must observe already-resolved ownership and the matching skin.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(ownershipEvents == 2 && skinEvents == 2,
                "G1: republishing the current HUD theme must not raise ownership or skin events.");
        }

        private static void PublishingBeforeFirstResolveKeepsOwnerProbesLazy(Action<bool, string> assert)
        {
            Reset();
            int probeCalls = 0;
            int ownershipEvents = 0;
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "TestHud", () => { probeCalls++; return true; });
            HudSurfaceOwnership.OwnershipChanged += () => ownershipEvents++;

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(probeCalls == 0 && ownershipEvents == 0,
                "G2: publishing a theme before first resolve must not probe plugins or raise OwnershipChanged.");

            HudSurfaceOwner first = HudSurfaceOwnership.OwnerOf(HudSurface.Chat);
            HudSurfaceOwner cached = HudSurfaceOwnership.OwnerOf(HudSurface.Chat);
            assert(first.Kind == HudSurfaceOwnerKind.ThirdParty && first.OwnerId == "TestHud"
                && cached == first && probeCalls == 1 && ownershipEvents == 0,
                "G2: first OwnerOf must resolve once without raising OwnershipChanged and later reads must use the cache.");
        }

        private static void VanillaOutranksForcedOnCoverage(Action<bool, string> assert)
        {
            Reset();
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat
                ? HudSurfaceMode.On : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Stock
                && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
                "G3: Vanilla must leave Chat stock even when coverage is forced On.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
                "G3: leaving Vanilla must restore forced-On Chat ownership to Y4NGZUI.");
        }

        // The real HairlineThemePackage cannot link into this headless project: it needs the Unity
        // theme bundle (UiThemeBundle) for IsThemeComplete and its renderers need UnityEngine/TMP types.
        // The stub keeps the registry contract (theme slot, availability, active package) the row asserts.
        private static void VanillaHairlineVanillaRoundTripReturnsEverySurface(Action<bool, string> assert)
        {
            Reset();
            TestThemePackages.InstallCustomThemes();
            HudSurfaceOwnership.Resolve();
            assert(UiThemeState.RequestedHudTheme == HudTheme.Vanilla && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && HudThemePackages.Active == null && AllSurfacesHaveOwner(HudSurfaceOwnerKind.Stock) && SkinIs(HudTheme.Vanilla),
                "H6-S1: precondition: Vanilla must request and draw Vanilla with no active package and every surface stock.");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            assert(UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiThemeState.CurrentHudTheme == HudTheme.Hairline
                && HudThemePackages.Active != null && HudThemePackages.Active.Theme == HudTheme.Hairline
                && AllSurfacesHaveOwner(HudSurfaceOwnerKind.Y4ngzUi),
                "H6-S1: Vanilla -> Hairline must request and draw Hairline, activate the Hairline package and give every surface to Y4NGZUI.");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            assert(UiThemeState.RequestedHudTheme == HudTheme.Vanilla && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && HudThemePackages.Active == null && SkinIs(HudTheme.Vanilla)
                && AllSurfacesHaveOwner(HudSurfaceOwnerKind.Stock),
                "H6-S1: Hairline -> Vanilla must return the request and the draw to Vanilla, drop the active package and hand every surface back to its stock owner.");
        }

        private static bool AllSurfacesHaveOwner(HudSurfaceOwnerKind expected)
        {
            foreach (HudSurface surface in Surfaces)
            {
                if (HudSurfaceOwnership.OwnerOf(surface).Kind != expected
                    || HudSurfaceOwnership.IsOwnedByY4ngzUi(surface) != (expected == HudSurfaceOwnerKind.Y4ngzUi))
                    return false;
            }
            return true;
        }

        private static bool SkinIs(HudTheme theme) =>
            UiThemeState.CurrentHudTheme == theme
            && ReferenceEquals(UiThemeState.Skin, UiSkin.For(theme, UiThemeState.CurrentPreset));

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }
    }
}
