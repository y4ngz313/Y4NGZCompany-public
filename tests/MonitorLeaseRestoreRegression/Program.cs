// MonitorLeaseRestoreRegression — #680.
//
// The failure this pins: with General Improvements active the takeover holds a
// 15-surface whole-wall property-block lease; the quota rewards announcement
// then takes a 3-surface lease over the same wall; and when both have ended two
// upper-row monitors are still showing content that no live lease owns.
//
// The mechanism was that a property-block lease snapshots whatever block is on
// the renderer when it binds, and puts that block back on release. When the
// renderer it binds is already being painted by ANOTHER transient lease, the
// snapshot is that lease's paint — so releasing resurrects a presentation that
// has since ended, permanently, because nothing is left to clear it.
//
// Every check below runs the real GeneralImprovementsMonitorPropertyBlock and
// GeneralImprovementsMonitorLease.

using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Core.Compat;

internal static class Program
{
    private static int _failures;

    private static int Main()
    {
        WholeWallLeaseRestoresEverySurface();
        AnnouncementNarrowsToThreeAndTheRestComeBack();
        ForeignPaintIsNotResurrectedOnRelease();
        LeaseDoesNotStompAnotherLeaseOnRelease();
        UnsampledEmissionIsNeutralisedSoContentIsVisible();
        PerSurfaceLeasePaintsEachSurfaceAndRestoresAll();
        UpdateTexturesClearsThePerSurfaceMap();
        MonitorWallLookupChecks.Run();

        if (_failures > 0)
        {
            Console.WriteLine($"MonitorLeaseRestoreRegression: {_failures} check(s) FAILED.");
            return 1;
        }

        Console.WriteLine("MonitorLeaseRestoreRegression: all checks passed.");
        return 0;
    }

    // ── Scenario builders ────────────────────────────────────────────────────

    private static readonly string[] LitProperties =
    {
        "_MainTex", "_BaseColorMap", "_EmissiveColorMap", "_BaseColor", "_EmissiveColor"
    };

    private static MeshRenderer Screen(string name) =>
        new MeshRenderer(name, new Material($"{name}Mat", LitProperties, Array.Empty<string>()));

    /// <summary>
    /// The wall Test 3 reported: three large lower screens plus twelve upper-row
    /// screens, fifteen surfaces in total, which is exactly what the log line
    /// "GI property-block lease bound 15 visible surface(s)" describes.
    /// </summary>
    private static List<MeshRenderer> BuildWall(out List<MeshRenderer> announcementScreens)
    {
        var large = new List<MeshRenderer>
        {
            Screen("BigMiddle/MScreen"),
            Screen("BigLeft/LScreen"),
            Screen("BigRight/RScreen")
        };

        var wall = new List<MeshRenderer>(large);
        for (int i = 1; i <= 12; i++)
            wall.Add(Screen($"TopGroup/Screen{i}"));

        announcementScreens = large;

        GeneralImprovementsMonitors.WholeWall = new List<(MeshRenderer, int)>();
        foreach (MeshRenderer renderer in wall)
            GeneralImprovementsMonitors.WholeWall.Add((renderer, 0));

        GeneralImprovementsMonitors.AnnouncementMirrored = new List<(MeshRenderer, int)>();
        foreach (MeshRenderer renderer in large)
            GeneralImprovementsMonitors.AnnouncementMirrored.Add((renderer, 0));

        GeneralImprovementsMonitors.AnnouncementPrimary =
            new List<(MeshRenderer, int)> { (large[0], 0) };

        return wall;
    }

    private static bool IsPainted(MeshRenderer renderer, Texture texture)
    {
        MaterialPropertyBlock block = renderer.PeekBlock(0);
        if (block == null) return false;
        return ReferenceEquals(block.GetTexture(Shader.PropertyToID("_BaseColorMap")), texture);
    }

    private static bool IsHandedBackToGi(MeshRenderer renderer)
    {
        MaterialPropertyBlock block = renderer.PeekBlock(0);
        return block == null || block.isEmpty;
    }

    // ── Checks ───────────────────────────────────────────────────────────────

    private static void WholeWallLeaseRestoresEverySurface()
    {
        List<MeshRenderer> wall = BuildWall(out _);
        var takeoverTexture = new Texture("TakeoverRT");

        var lease = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        Assert(lease.Acquire(takeoverTexture, out string detail), "the whole-wall lease binds");
        Assert(lease.BoundCount == 15, $"the whole-wall lease binds 15 surfaces (was {lease.BoundCount})");
        Assert(detail.Contains("15"), "the lease reports its surface count");

        foreach (MeshRenderer renderer in wall)
            Assert(IsPainted(renderer, takeoverTexture), $"'{renderer.name}' is painted during the takeover");

        lease.Release();

        foreach (MeshRenderer renderer in wall)
            Assert(IsHandedBackToGi(renderer), $"'{renderer.name}' is handed back to GI when the takeover ends");
    }

    /// <summary>
    /// #680's acceptance criterion, end to end: 15-surface takeover lease, then a
    /// 3-surface announcement over the same wall, then both end. The rewards are
    /// on the three large monitors and nowhere else while the announcement runs,
    /// and no surface is left painted afterwards.
    /// </summary>
    private static void AnnouncementNarrowsToThreeAndTheRestComeBack()
    {
        List<MeshRenderer> wall = BuildWall(out List<MeshRenderer> large);
        var takeoverTexture = new Texture("TakeoverRT");
        var rewardsTexture = new Texture("RewardsRT");

        var takeover = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        takeover.Acquire(takeoverTexture, out _);

        // The takeover ends before the announcement begins, which is the order
        // TakeoverManager/QuotaUnlockAnnouncement actually run in.
        takeover.Release();

        var announcement = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.AnnouncementMirrored);
        Assert(announcement.Acquire(rewardsTexture, out _), "the announcement lease binds");
        Assert(announcement.BoundCount == 3,
            $"the announcement binds exactly the 3 large monitors (was {announcement.BoundCount})");

        foreach (MeshRenderer renderer in large)
            Assert(IsPainted(renderer, rewardsTexture), $"rewards are on '{renderer.name}'");

        foreach (MeshRenderer renderer in wall)
        {
            if (large.Contains(renderer)) continue;
            Assert(IsHandedBackToGi(renderer),
                $"upper-row screen '{renderer.name}' shows its own content while the rewards play, "
                + "not a leftover from the takeover");
        }

        announcement.Release();

        foreach (MeshRenderer renderer in wall)
            Assert(IsHandedBackToGi(renderer),
                $"'{renderer.name}' is back on GI content once the announcement ends");
    }

    /// <summary>
    /// The mechanism itself, isolated. A second lease binds over a first lease's
    /// live paint — the fuel readout on Screen9 and the takeover's whole-wall
    /// lease really do overlap this way — and on release the surface must go to
    /// General Improvements, never back to the first lease's texture.
    /// </summary>
    private static void ForeignPaintIsNotResurrectedOnRelease()
    {
        BuildWall(out _);
        MeshRenderer screen = GeneralImprovementsMonitors.WholeWall[7].renderer;

        var firstTexture = new Texture("FuelReadout");
        var secondTexture = new Texture("TakeoverRT");

        var first = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        first.Acquire(firstTexture, out _);
        Assert(IsPainted(screen, firstTexture), "the first lease paints the screen");

        var second = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        Assert(second.Acquire(secondTexture, out string detail), "the second lease binds over the first");
        Assert(detail.Contains("taken from another live lease"),
            $"the second lease reports the handover (detail was '{detail}')");
        Assert(IsPainted(screen, secondTexture), "the second lease's content is what is on screen");

        first.Release();
        second.Release();

        Assert(IsHandedBackToGi(screen),
            "a screen whose lease was displaced goes back to GI, not back to the displaced lease's texture");
    }

    /// <summary>
    /// The displaced lease must not undo the winner's paint when it releases —
    /// the surface is not its to hand back any more.
    /// </summary>
    private static void LeaseDoesNotStompAnotherLeaseOnRelease()
    {
        BuildWall(out _);
        MeshRenderer screen = GeneralImprovementsMonitors.WholeWall[3].renderer;

        var firstTexture = new Texture("FuelReadout");
        var secondTexture = new Texture("TakeoverRT");

        var first = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        first.Acquire(firstTexture, out _);

        var second = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        second.Acquire(secondTexture, out _);

        first.Release();

        Assert(IsPainted(screen, secondTexture),
            "the still-live lease keeps the screen after the displaced one releases");
    }

    /// <summary>
    /// #668's CRT-static half. On a material whose emissive-map keyword is off,
    /// the emissive map is never sampled, so the material's own emissive colour
    /// is the only thing the face emits — GI's flat green, flooding out the base
    /// map that is carrying the picture. The lease must neutralise it.
    /// </summary>
    private static void UnsampledEmissionIsNeutralisedSoContentIsVisible()
    {
        var unsampled = new MeshRenderer(
            "NoEmissiveKeyword",
            new Material("Lit", LitProperties, Array.Empty<string>()));
        var sampled = new MeshRenderer(
            "EmissiveKeyword",
            new Material("Lit", LitProperties, new[] { "_EMISSIVE_COLOR_MAP" }));

        GeneralImprovementsMonitors.WholeWall = new List<(MeshRenderer, int)>
        {
            (unsampled, 0), (sampled, 0)
        };

        var texture = new Texture("StaticRT");
        var lease = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        lease.Acquire(texture, out _);

        int emissive = Shader.PropertyToID("_EmissiveColor");
        Color unsampledEmission = unsampled.PeekBlock(0).GetColor(emissive);
        Color sampledEmission = sampled.PeekBlock(0).GetColor(emissive);

        Assert(unsampledEmission.r == 0f && unsampledEmission.g == 0f && unsampledEmission.b == 0f,
            $"emission is killed where the map is not sampled (was {unsampledEmission})");
        Assert(sampledEmission.r > 1f,
            $"emission still carries the content where the map IS sampled (was {sampledEmission})");

        lease.Release();
        Assert(IsHandedBackToGi(unsampled) && IsHandedBackToGi(sampled),
            "both materials are handed back on release");
    }

    /// <summary>
    /// #662. The per-surface overload: binding i takes the map's entry i and
    /// every binding past the map's end takes the shared primary, on the same
    /// 15-surface wall the whole-wall lease binds. Restore is unchanged — a
    /// per-monitor takeover must hand every face back to GI exactly as a
    /// single-source one does.
    /// </summary>
    private static void PerSurfaceLeasePaintsEachSurfaceAndRestoresAll()
    {
        List<MeshRenderer> wall = BuildWall(out _);
        var primary = new Texture("PrimaryRT");
        var perSurface = new List<Texture>();
        for (int i = 0; i < 5; i++) perSurface.Add(new Texture($"ExtraRT{i}"));

        var lease = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        Assert(lease.Acquire(primary, perSurface, out _), "the per-surface lease binds");
        Assert(lease.BoundCount == 15,
            $"the per-surface lease still binds all 15 surfaces (was {lease.BoundCount})");

        for (int i = 0; i < wall.Count; i++)
        {
            Texture expected = i < perSurface.Count ? perSurface[i] : primary;
            Assert(IsPainted(wall[i], expected),
                $"surface {i} ('{wall[i].name}') carries {expected}");
        }

        lease.Release();

        foreach (MeshRenderer renderer in wall)
            Assert(IsHandedBackToGi(renderer),
                $"'{renderer.name}' is handed back to GI after a per-monitor takeover");
    }

    /// <summary>
    /// #662. The CRT flash and the static fallback repaint the wall through the
    /// single-texture <c>UpdateTexture</c>, and they must cover EVERY face — a
    /// surface still showing its own video through the channel change is the
    /// defect. The plural <c>UpdateTextures</c> is how a live plan changes its
    /// map instead.
    /// </summary>
    private static void UpdateTexturesClearsThePerSurfaceMap()
    {
        List<MeshRenderer> wall = BuildWall(out _);
        var primary = new Texture("PrimaryRT");
        var perSurface = new List<Texture> { new Texture("ExtraRT0"), new Texture("ExtraRT1") };

        var lease = new GeneralImprovementsMonitorLease(
            GeneralImprovementsMonitorLease.SurfaceSet.WholeWall);
        lease.Acquire(primary, perSurface, out _);
        Assert(IsPainted(wall[1], perSurface[1]), "the map is live before the flash");

        var flash = new Texture("CRTWhite");
        lease.UpdateTexture(flash);
        foreach (MeshRenderer renderer in wall)
            Assert(IsPainted(renderer, flash),
                $"'{renderer.name}' takes the whole-wall flash, not its per-monitor video");

        var replacement = new List<Texture> { null, new Texture("ExtraRT1b") };
        lease.UpdateTextures(primary, replacement);
        Assert(IsPainted(wall[0], primary), "a null map entry falls back to the primary");
        Assert(IsPainted(wall[1], replacement[1]), "the replacement map entry is applied");
        Assert(IsPainted(wall[9], primary), "surfaces past the map's end stay on the primary");

        lease.Release();
        foreach (MeshRenderer renderer in wall)
            Assert(IsHandedBackToGi(renderer), $"'{renderer.name}' is handed back to GI");
    }

    internal static void Assert(bool condition, string description)
    {
        if (condition)
        {
            Console.WriteLine($"  PASS  {description}");
            return;
        }
        _failures++;
        Console.WriteLine($"  FAIL  {description}");
    }
}
