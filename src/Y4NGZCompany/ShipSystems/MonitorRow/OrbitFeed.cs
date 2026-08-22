using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Orbit narrates the save, not the moon being orbited. Route cost,
    /// clearance, risk and weather are decisions, and decisions are made at the
    /// custom terminal that owns browsing; a wall board is read at a glance
    /// from across the room, so it carries the run's totals and who is aboard.
    /// </summary>
    internal sealed class OrbitFeed
    {
        private readonly List<MonitorRowCard> _pages = new List<MonitorRowCard>();
        private int _nextIndex;

        internal int Count => _pages.Count;

        internal void Rebuild(MonitorRowPageLayout layout)
        {
            int previousIndex = _nextIndex;
            _pages.Clear();
            if (layout == null || !layout.IsValid)
                return;

            MonitorRowOrbitContent content = ShipSystemsBootstrap.MonitorRowOrbitContent?.Value ??
                (MonitorRowOrbitContent.Save | MonitorRowOrbitContent.Crew);

            if ((content & MonitorRowOrbitContent.Save) != 0)
                AddSavePage(layout);
            if ((content & MonitorRowOrbitContent.Crew) != 0)
                MonitorRowCrewPages.Add(_pages, layout, "orbit-crew");
            MonitorRowNoticePages.Add(_pages, layout);

            if (MonitorRowDiagnostics.Enabled)
            {
                MonitorRowDiagnostics.Transition(
                    "orbit feed",
                    content + " -> " + MonitorRowDiagnostics.DescribePages(_pages));
            }

            _nextIndex = _pages.Count > 0 ? previousIndex % _pages.Count : 0;
        }

        internal bool TryGetNextReady(MonitorRowCardCache cache, out Texture texture)
        {
            texture = null;
            if (cache == null || _pages.Count == 0)
                return false;

            MonitorRowCard page = _pages[_nextIndex];
            texture = cache.Request(page);
            if (texture != null)
                _nextIndex = (_nextIndex + 1) % _pages.Count;
            return texture != null;
        }

        /// <summary>
        /// The run so far, on one page. Three of the four values already had a
        /// source; moons visited needed a ledger, because nothing in the game
        /// tracks it.
        /// </summary>
        private void AddSavePage(MonitorRowPageLayout layout)
        {
            TimeOfDay time = TimeOfDay.Instance;
            Terminal terminal = Object.FindObjectOfType<Terminal>();
            int quotas = time != null ? Mathf.Max(0, time.timesFulfilledQuota) : 0;
            int moons = MonitorRowMoonsVisited.Count;
            int credits = terminal != null ? terminal.groupCredits : 0;
            int scrap = Mathf.Max(0, MoonContractState.GetShipScrapValue());

            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(4)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Quotas Completed",
                        quotas.ToString(),
                        MonitorRowGlyph.Contract),
                    0),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Moons Visited",
                        moons.ToString(),
                        MonitorRowGlyph.Moon),
                    1),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Credits", "$" + credits, MonitorRowGlyph.Credits),
                    2),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Scrap", "$" + scrap, MonitorRowGlyph.Shop),
                    3)
            };

            _pages.Add(MonitorRowPageBuilder.Compose(
                "orbit-save:" + quotas + ":" + moons + ":" + credits + ":" + scrap,
                MonitorRowCardSemantic.Normal,
                layout,
                tiles));
        }

        /// <summary>
        /// Mirrors <c>MoonRouteInfo.DisplayName</c>: the numeric catalogue
        /// prefix is dead weight on a screen this small.
        /// </summary>
        internal static string CleanPlanetName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "UNKNOWN";

            string trimmed = value.Trim();
            int firstSpace = trimmed.IndexOf(' ');
            if (firstSpace > 0)
            {
                bool allDigits = true;
                for (int i = 0; i < firstSpace; i++)
                {
                    if (char.IsDigit(trimmed[i]))
                        continue;
                    allDigits = false;
                    break;
                }
                if (allDigits)
                    trimmed = trimmed.Substring(firstSpace + 1).Trim();
            }

            return string.IsNullOrWhiteSpace(trimmed) ? "UNKNOWN" : trimmed.ToUpperInvariant();
        }
    }

    /// <summary>
    /// Crew roster pages, shared by the orbit and surface feeds. The page lists
    /// the players aboard and nobody else: in orbit that is everyone, so the
    /// filter is invisible there, and on the surface it is the whole reason the
    /// page is worth a screen.
    /// </summary>
    internal static class MonitorRowCrewPages
    {
        internal static void Add(
            List<MonitorRowCard> pages,
            MonitorRowPageLayout layout,
            string keyPrefix)
        {
            if (layout == null || !layout.IsValid)
                return;

            List<MonitorRowCrewMember> roster = ReadRoster();
            List<MonitorRowCrewMember> aboard = MonitorRowCrewRoster.SelectAboard(roster);
            int faces = layout.FaceCount;
            int pageCount = MonitorRowCrewRoster.PageCount(aboard.Count, faces);

            if (MonitorRowDiagnostics.Enabled)
            {
                MonitorRowDiagnostics.Transition(
                    keyPrefix + " roster",
                    MonitorRowDiagnostics.DescribeAboard(aboard, roster.Count));
            }

            // Nobody aboard emits no page at all rather than an empty one, so
            // the surface rotation falls through to the objective belt instead
            // of resting on a blank row.
            for (int page = 0; page < pageCount; page++)
            {
                if (!MonitorRowCrewRoster.TryGetPageRange(
                        aboard.Count,
                        faces,
                        page,
                        out int start,
                        out int count))
                {
                    break;
                }

                List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(count);
                for (int i = 0; i < count; i++)
                {
                    MonitorRowCrewMember member = aboard[start + i];
                    tiles.Add(new MonitorRowPageTile(
                        MonitorRowPageBuilder.Tile(
                            "In Ship",
                            member.Name,
                            MonitorRowGlyph.Crew,
                            member.Id,
                            member.Health <= 40
                                ? MonitorRowCardSemantic.Warning
                                : MonitorRowCardSemantic.Normal),
                        i));
                }

                pages.Add(MonitorRowPageBuilder.Compose(
                    keyPrefix + ":" + page,
                    MonitorRowCardSemantic.Normal,
                    layout,
                    tiles));
            }
        }

        private static List<MonitorRowCrewMember> ReadRoster()
        {
            List<MonitorRowCrewMember> roster = new List<MonitorRowCrewMember>();
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return roster;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null)
                    continue;

                roster.Add(new MonitorRowCrewMember(
                    player.playerUsername,
                    player.playerClientId.ToString(),
                    player.health,
                    player.isPlayerControlled,
                    player.isPlayerDead,
                    player.isInHangarShipRoom,
                    player.isInElevator));
            }
            return roster;
        }
    }

    /// <summary>Company PA lines, split across the row on word boundaries.</summary>
    internal static class MonitorRowNoticePages
    {
        internal static void Add(List<MonitorRowCard> pages, MonitorRowPageLayout layout)
        {
            string configured = ShipSystemsBootstrap.MonitorRowPaAnnouncements?.Value;
            if (string.IsNullOrWhiteSpace(configured) || layout == null || !layout.IsValid)
                return;

            string[] lines = configured.Split(
                new[] { '|' },
                System.StringSplitOptions.RemoveEmptyEntries);
            int count = Mathf.Min(lines.Length, 8);
            for (int i = 0; i < count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;

                string[] chunks = MonitorRowPageBuilder.SplitAcross(line, layout.FaceCount);
                List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(layout.FaceCount);
                for (int c = 0; c < chunks.Length; c++)
                {
                    tiles.Add(new MonitorRowPageTile(
                        new MonitorRowTile
                        {
                            Label = c == 0 ? "Company PA" : string.Empty,
                            Value = chunks[c].ToUpperInvariant(),
                            Icon = c == 0 ? MonitorRowGlyphs.Get(MonitorRowGlyph.Credits, "company-pa") : null,
                            Semantic = MonitorRowCardSemantic.Muted
                        },
                        c));
                }

                pages.Add(MonitorRowPageBuilder.Compose(
                    "company-pa:" + i,
                    MonitorRowCardSemantic.Muted,
                    layout,
                    tiles));
            }
        }
    }
}
