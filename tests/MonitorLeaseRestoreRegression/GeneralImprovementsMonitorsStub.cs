// The lease's one dependency, modelled rather than compiled.
//
// The real GeneralImprovementsMonitors is a reflection bridge into another mod's
// assembly plus StartOfRound lookups: nothing about it is decidable off-engine,
// and nothing about it is what #680 is about. What the lease actually consumes
// is two lists of (renderer, materialIndex) — the whole wall, and the
// announcement row — so that is what this provides, under test control.

using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    internal static class GeneralImprovementsMonitors
    {
        internal static List<(MeshRenderer renderer, int materialIndex)> WholeWall =
            new List<(MeshRenderer, int)>();

        internal static List<(MeshRenderer renderer, int materialIndex)> AnnouncementPrimary =
            new List<(MeshRenderer, int)>();

        internal static List<(MeshRenderer renderer, int materialIndex)> AnnouncementMirrored =
            new List<(MeshRenderer, int)>();

        internal static List<(MeshRenderer renderer, int materialIndex)> EnumerateAllSurfaces() =>
            new List<(MeshRenderer, int)>(WholeWall);

        internal static List<(MeshRenderer renderer, int materialIndex)> EnumerateAnnouncementSurfaces(bool mirror) =>
            new List<(MeshRenderer, int)>(mirror ? AnnouncementMirrored : AnnouncementPrimary);
    }
}
