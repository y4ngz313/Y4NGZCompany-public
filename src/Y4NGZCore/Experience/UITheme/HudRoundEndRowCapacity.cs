using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Optional on a <see cref="HudSurfaceRenderer"/> bound to <see cref="HudSurface.RoundReport"/>: how many crew rows the
    /// renderer's report draws. A renderer without it draws <see cref="HudRoundEndRowCapacity.Default"/>.
    /// </summary>
    public interface IHudRoundEndRowCapacity
    {
        /// <summary>
        /// The crew rows the report draws; <see cref="HudRoundEndRowCapacity.Current"/> clamps it to
        /// <see cref="HudRoundEndRowCapacity.Default"/>..<see cref="HudRoundEndRowCapacity.Max"/>.
        /// </summary>
        int MaxReportRows { get; }
    }

    /// <summary>
    /// How many crew rows a round-end report imports (<see cref="HudRoundEndVanillaSource.ReadReport"/>) before it goes
    /// back to stock whole (<see cref="HudRoundEndVanillaSource.HandsReportToStock"/>). The report renderer may declare
    /// more through <see cref="IHudRoundEndRowCapacity"/>; the declaration counts only while the report's owner honours
    /// it: Y4NGZUI itself, or a known owner that called <see cref="DeclareOwner"/>. A known owner that never declares
    /// keeps <see cref="Default"/>, so its report, and Y4NGZUI's pages beside it, go to stock past that many rows.
    /// Client-local presentation; main-thread API like <see cref="HudThemePackages"/>.
    /// </summary>
    public static class HudRoundEndRowCapacity
    {
        /// <summary>The rows a report draws unless its renderer declares more.</summary>
        public const int Default = 4;

        /// <summary>The most rows a renderer may declare: MoreCompany's largest crew, and <see cref="HudRoundEndState"/>'s bound.</summary>
        public const int Max = 50;

        private static readonly List<string> DeclaredOwners = new List<string>(1);

        /// <summary>
        /// Says the known owner <paramref name="ownerId"/> (its <see cref="HudSurfaceOwnership.RegisterKnownOwner"/> id,
        /// compared ordinal-ignore-case) imports and draws as many rows as the report renderer declares. A blank id and a
        /// repeat change nothing.
        /// </summary>
        public static void DeclareOwner(string ownerId)
        {
            if (!string.IsNullOrWhiteSpace(ownerId) && !IsDeclared(ownerId))
                DeclaredOwners.Add(ownerId);
        }

        /// <summary>
        /// <see cref="Default"/>, unless the active renderer for <see cref="HudSurface.RoundReport"/>
        /// (<see cref="HudThemePackages.RendererFor"/>) implements <see cref="IHudRoundEndRowCapacity"/> and that surface's
        /// owner (<see cref="HudSurfaceOwnership.OwnerOf"/>) is Y4NGZUI or a third party that called
        /// <see cref="DeclareOwner"/>: then the renderer's <see cref="IHudRoundEndRowCapacity.MaxReportRows"/> clamped to
        /// <see cref="Default"/>..<see cref="Max"/>. Read at report reads and binds; allocation-free.
        /// </summary>
        public static int Current
        {
            get
            {
                if (!(HudThemePackages.RendererFor(HudSurface.RoundReport) is IHudRoundEndRowCapacity renderer))
                    return Default;

                HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.RoundReport);
                if (owner.Kind != HudSurfaceOwnerKind.Y4ngzUi
                    && !(owner.Kind == HudSurfaceOwnerKind.ThirdParty && IsDeclared(owner.OwnerId)))
                    return Default;

                int rows = renderer.MaxReportRows;
                return rows < Default ? Default : rows > Max ? Max : rows;
            }
        }

        /// <summary>Forgets every declared owner, for off-engine harnesses; the shipped runtime never calls it.</summary>
        public static void ResetForTests() => DeclaredOwners.Clear();

        private static bool IsDeclared(string ownerId)
        {
            for (int i = 0; i < DeclaredOwners.Count; i++)
            {
                if (string.Equals(DeclaredOwners[i], ownerId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
