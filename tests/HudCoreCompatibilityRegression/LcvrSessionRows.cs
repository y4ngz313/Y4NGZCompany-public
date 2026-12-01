using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;

internal static class LcvrSessionRows
{
    private const string Guid = "io.daxcess.lcvr";
    private static readonly HudColorPreset[] Presets =
    {
        HudColorPreset.Default, HudColorPreset.Green, HudColorPreset.Blue, HudColorPreset.Signal, HudColorPreset.Mint,
    };

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            SessionMode(check, "C2-VR-ABSENT", false, false);
            SessionMode(check, "C2-VR-FLAT", true, false);
            SessionMode(check, "C2-VR-ACTIVE", true, true);
            foreach (HudTheme saved in new[] { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive })
            {
                OneVrLine(check, "C2-VR-ONE-LINE-" + saved, saved, inVr: true, immersiveVisor: false);
                OneVrLine(check, "C2-VR-ONE-LINE-FLAT-" + saved, saved, inVr: false, immersiveVisor: false);
                OneVrLine(check, "C2-VR-ONE-LINE-IMMERSIVE-" + saved, saved, inVr: true, immersiveVisor: true);
            }
            InvalidContract(check, "C2-VR-MISSING-TYPE", _ => null);
            InvalidContract(check, "C2-VR-MISSING-PROPERTY", _ => typeof(MissingProperty));
            InvalidContract(check, "C2-VR-WRONG-TYPE", _ => typeof(WrongPropertyType));
            InvalidContract(check, "C2-VR-INSTANCE-PROPERTY", _ => typeof(InstanceProperty));
            InvalidContract(check, "C2-VR-PRIVATE-GETTER", _ => typeof(PrivateGetter));
            InvalidContract(check, "C2-VR-THROWING-GETTER", _ => typeof(ThrowingGetter));
            InvalidContract(check, "C2-VR-THROWING-LOOKUP", _ => throw new InvalidOperationException("fixture lookup"));
        }
        finally
        {
            LcvrProbeFixture.Absent();
            HudThemeContractRows.Reset();
        }
    }

    // Whatever theme is saved, a VR session logs exactly one VR line across every producer (the session, the HUD theme
    // fallback notice, the visor host); ImmersiveVisor's own line is unchanged and is not a VR line. Hairline and
    // Immersive share one availability, so in VR neither package draws.
    private static void OneVrLine(Action<bool, string> check, string row, HudTheme saved, bool inVr, bool immersiveVisor)
    {
        HudThemeContractRows.Reset();
        var plugins = new HashSet<string>(StringComparer.Ordinal) { Guid };
        if (immersiveVisor)
            plugins.Add(VisorPostFxCoexistence.ImmersiveVisorGuid);
        Session.InVr = inVr;
        Session.Reads = 0;
        var infoLines = new List<string>();
        LcvrProbeFixture.Configure(plugins.Contains, _ => typeof(Session), null, infoLines.Add);

        var assets = new CatalogThemePrefabAssets(HudThemeFallbackRows.LoadHairline(new List<string>(), null));
        var package = new HairlineThemePackage(assets);
        var immersive = new ImmersiveThemePackage(assets, new ImmersiveSurfaceRegistry(() => false, Array.Empty<VisorFrameRenderer>()));
        var lines = new List<string>();
        var notice = new HudThemeFallbackNotice(lines.Add);
        UiThemeState.PublishHudTheme(saved);
        HudThemePackages.Register(package);
        HudThemePackages.Register(immersive);
        check(package.IsAvailable == !inVr && immersive.IsAvailable == !inVr
            && ReferenceEquals(HudThemePackages.Active, saved == HudTheme.Hairline && !inVr ? (HudThemePackage)package
                : saved == HudTheme.Immersive && !inVr ? immersive : null),
            row + ": Hairline and Immersive are unavailable exactly in VR, and the saved theme's package draws only outside it.");
        notice.Observe();
        var hostLines = new List<string>();
        if (!VisorPostFxCoexistence.StagesAllowed(plugins.Contains))
        {
            string hostLine = VisorPostFxCoexistence.LogLine(plugins.Contains);
            if (hostLine != null)
                hostLines.Add(hostLine);
        }
        for (int i = 0; i < 8; i++)
        {
            HudThemePackages.Refresh();
            notice.Observe();
        }

        check(lines.Count == 0 && (inVr ? infoLines.Count == 1 && infoLines[0] == LcvrSession.VrLine : infoLines.Count == 0),
            row + ": the VR line is logged once by the session, never by the fallback notice, whatever theme is saved.");
        check(immersiveVisor
                ? hostLines.Count == 1 && hostLines[0] == VisorPostFxCoexistence.DetectedLogLine
                : hostLines.Count == 0,
            row + ": the visor host logs only ImmersiveVisor's own line, never a VR one.");
    }

    private static void SessionMode(Action<bool, string> check, string row, bool loaded, bool inVr)
    {
        HudThemeContractRows.Reset();
        var plugins = new HashSet<string>(StringComparer.Ordinal);
        if (loaded)
            plugins.Add(Guid);
        int presenceReads = 0, typeReads = 0;
        var warnings = new List<string>();
        var infoLines = new List<string>();
        Session.InVr = inVr;
        Session.Reads = 0;
        LcvrProbeFixture.Configure(guid =>
        {
            presenceReads++;
            return plugins.Contains(guid);
        }, name =>
        {
            typeReads++;
            check(name == "LCVR.Managers.VRSession", row + ": resolve the exact optional type name.");
            return typeof(Session);
        }, warnings.Add, infoLines.Add);

        var catalogWarnings = new List<string>();
        var catalog = HudThemeFallbackRows.LoadHairline(catalogWarnings, null);
        var package = new HairlineThemePackage(new CatalogThemePrefabAssets(catalog));
        var lines = new List<string>();
        var notice = new HudThemeFallbackNotice(lines.Add);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudThemePackages.Register(package);
        notice.Observe();

        check(package.IsAvailable == !inVr && HudThemePackages.IsAvailable(HudTheme.Hairline) == !inVr,
            row + ": complete Hairline prefabs are unavailable only in an active VR session.");
        check(UiThemeState.CurrentHudTheme == (inVr ? HudTheme.Vanilla : HudTheme.Hairline)
            && UiThemeState.RequestedHudTheme == HudTheme.Hairline,
            row + ": the effective fallback does not rewrite the requested Hairline theme.");
        foreach (HudColorPreset preset in Presets)
        {
            UiThemeState.Publish(preset);
            check(UiThemeState.CurrentPreset == (inVr ? preset : HudColorPreset.Default),
                row + ": effective Vanilla honors " + preset + ", while Hairline keeps its own palette.");
        }
        if (inVr)
        {
            foreach (HudSurface surface in Enum.GetValues<HudSurface>())
                check(HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock,
                    row + ": VR leaves " + surface + " stock.");
        }
        // The visor host's once-log, as DecideCoexistence writes it: only an ImmersiveVisor cause logs there.
        var hostLines = new List<string>();
        if (!VisorPostFxCoexistence.StagesAllowed(plugins.Contains))
        {
            string hostLine = VisorPostFxCoexistence.LogLine(plugins.Contains);
            if (hostLine != null)
                hostLines.Add(hostLine);
        }
        check(VisorPostFxCoexistence.StagesAllowed(plugins.Contains) == !inVr
            && VisorPostFxCoexistence.StagesAllowed(null) == !inVr,
            row + ": all visor stages step aside only in VR, including with no presence callback.");
        check(hostLines.Count == 0, row + ": the visor host logs nothing when VR (not ImmersiveVisor) is the cause.");

        // A fake mode/plugin change after initialization must not turn a startup decision into a live probe.
        Session.InVr = !inVr;
        plugins.Clear();
        if (!loaded)
            plugins.Add(Guid);
        for (int i = 0; i < 16; i++)
        {
            HudThemePackages.Refresh();
            notice.Observe();
            check(LcvrProbeFixture.InVr == inVr && package.IsAvailable == !inVr,
                row + ": the process keeps its cached startup mode.");
        }
        check(presenceReads == 1 && typeReads == (loaded ? 1 : 0) && Session.Reads == (loaded ? 1 : 0),
            row + ": one presence read and, only when loaded, one reflection/getter read.");
        check(warnings.Count == 0 && catalogWarnings.Count == 0,
            row + ": a valid mode and complete prefab catalog produce no warnings.");
        check(lines.Count == 0, row + ": the HUD theme fallback notice stays silent when VR is the cause.");
        check(inVr ? infoLines.Count == 1 && infoLines[0] == LcvrSession.VrLine && lines.Count + hostLines.Count == 0
                : infoLines.Count == 0 && lines.Count + hostLines.Count == 0,
            row + ": in VR exactly one VR line comes from all producers together, once across repeated resolves; flat and absent log none.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        notice.Observe();
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Vanilla
            && lines.Count + infoLines.Count + hostLines.Count == (inVr ? 1 : 0), row + ": an explicitly saved Vanilla theme never adds a fallback line.");
        foreach (HudColorPreset preset in Presets)
        {
            UiThemeState.Publish(preset);
            check(UiThemeState.CurrentPreset == preset, row + ": Vanilla retains preset " + preset + ".");
        }
    }

    private static void InvalidContract(Action<bool, string> check, string row, Func<string, Type> resolve)
    {
        var plugins = new HashSet<string>(StringComparer.Ordinal) { Guid };
        var warnings = new List<string>();
        int lookups = 0;
        LcvrProbeFixture.Configure(plugins.Contains, name =>
        {
            lookups++;
            return resolve(name);
        }, warnings.Add);
        bool anyVr = false;
        for (int i = 0; i < 16; i++)
            anyVr |= LcvrProbeFixture.InVr;
        check(!anyVr && lookups == 1 && warnings.Count == 1
            && warnings[0].StartsWith("LethalCompanyVR VR session probe failed (", StringComparison.Ordinal),
            row + ": a missing, malformed or throwing optional API is non-VR with exactly one warning.");
    }

    private static class Session
    {
        internal static bool InVr;
        internal static int Reads;
        public static bool InVR { get { Reads++; return InVr; } }
    }

    private sealed class MissingProperty { }
    private static class WrongPropertyType { public static string InVR => "true"; }
    private sealed class InstanceProperty { public bool InVR => true; }
    private static class PrivateGetter { public static bool InVR { private get; set; } }
    private static class ThrowingGetter { public static bool InVR => throw new InvalidOperationException("fixture getter"); }
}
