using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.ShipSystems.ShipTerminal;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Surface operations. The audience is whoever is still aboard, so the board
    /// is the live crew roster and nothing else.
    ///
    /// The operations, sabotage and escalation pages this used to rotate are
    /// gone (Company#367). Every one of them was a standing page describing
    /// something momentary, which meant the crew had to catch it on the
    /// rotation; the alert belts say the same things when they happen and
    /// interrupt the row to do it. With nobody aboard the feed is empty on
    /// purpose, and the objective belt becomes the surface's idle state.
    /// </summary>
    internal sealed class LandedFeed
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

            MonitorRowLandedContent content = ShipSystemsBootstrap.MonitorRowLandedContent?.Value ??
                MonitorRowLandedContent.Crew;

            if ((content & MonitorRowLandedContent.Crew) != 0)
                MonitorRowCrewPages.Add(_pages, layout, "landed-crew");
            MonitorRowNoticePages.Add(_pages, layout);

            if (MonitorRowDiagnostics.Enabled)
            {
                MonitorRowDiagnostics.Transition(
                    "surface feed",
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
        /// Priority interrupt. One word per screen so an alarm stays readable
        /// even at a glance from across the ship.
        /// </summary>
        internal static MonitorRowCard BuildBatteryCriticalPage(MonitorRowPageLayout layout)
        {
            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(4)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Alert",
                        "BATTERY",
                        MonitorRowGlyph.Battery,
                        null,
                        MonitorRowCardSemantic.Danger),
                    0),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Plain(string.Empty, "UNDER", MonitorRowCardSemantic.Danger),
                    3),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        string.Empty,
                        "ATTACK",
                        MonitorRowGlyph.Warning,
                        null,
                        MonitorRowCardSemantic.Danger),
                    1),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Response",
                        "INTERCEPT",
                        MonitorRowGlyph.Crew,
                        null,
                        MonitorRowCardSemantic.Danger),
                    2)
            };

            return MonitorRowPageBuilder.Compose(
                "battery-critical",
                MonitorRowCardSemantic.Danger,
                layout,
                tiles);
        }
    }

    /// <summary>
    /// Departure. The row narrates the one moment the game never shows the
    /// crew anywhere else: who made it back and what the run was worth.
    /// </summary>
    internal sealed class AscentFeed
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

            AddDebriefPage(layout);
            MonitorRowCrewPages.Add(_pages, layout, "ascent-crew");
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

        private void AddDebriefPage(MonitorRowPageLayout layout)
        {
            CrewAccounting crew = MonitorRowFlightStatus.CountCrew();
            string outcome = MonitorRowFlightStatus.DescribeContractOutcome(out bool contractFailed);
            int hauled = MoonContractState.GetShipScrapValue();
            TimeOfDay time = TimeOfDay.Instance;
            int quota = time != null ? Mathf.RoundToInt(time.profitQuota) : 0;
            int fulfilled = time != null ? Mathf.RoundToInt(time.quotaFulfilled) : 0;

            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(4)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Hauled",
                        "$" + hauled,
                        MonitorRowGlyph.Credits),
                    1),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Quota",
                        "$" + fulfilled + " / $" + quota,
                        MonitorRowGlyph.Credits,
                        "quota"),
                    2),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Contract",
                        outcome,
                        MonitorRowGlyph.Contract,
                        outcome,
                        contractFailed ? MonitorRowCardSemantic.Danger : MonitorRowCardSemantic.Normal),
                    0),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Crew",
                        crew.Describe(),
                        MonitorRowGlyph.Crew,
                        null,
                        crew.Semantic),
                    3)
            };

            _pages.Add(MonitorRowPageBuilder.Compose(
                "ascent-debrief:" + hauled + ":" + fulfilled + ":" + quota + ":" + outcome + ":" + crew.Describe(),
                contractFailed ? MonitorRowCardSemantic.Warning : MonitorRowCardSemantic.Normal,
                layout,
                tiles));
        }
    }

    internal readonly struct CrewAccounting
    {
        internal CrewAccounting(int aboard, int total, int lost)
        {
            Aboard = aboard;
            Total = total;
            Lost = lost;
        }

        internal int Aboard { get; }
        internal int Total { get; }
        internal int Lost { get; }

        internal MonitorRowCardSemantic Semantic => Lost > 0
            ? MonitorRowCardSemantic.Danger
            : Aboard < Total ? MonitorRowCardSemantic.Warning : MonitorRowCardSemantic.Normal;

        internal string Describe()
        {
            if (Lost > 0)
                return Lost + " LOST";
            return Aboard + " / " + Total;
        }
    }

    /// <summary>
    /// The arrival page that marks a change of flight phase. Descent and ascent
    /// are shown by the travelling wipe instead, which is why only touchdown is
    /// still composed from tiles: it is a summary the crew reads, not a
    /// transition they watch.
    /// </summary>
    internal static class MonitorRowFlightStatus
    {
        internal static MonitorRowCard BuildTouchdown(MonitorRowPageLayout layout, StartOfRound round)
        {
            string planet = OrbitFeed.CleanPlanetName(round?.currentLevel?.PlanetName);
            string contract = MoonDataProvider.GetContractLabel(round?.currentLevel);
            string clock = ShipClock24h.GetShipTime24h();
            List<MonitorRowPageTile> tiles = new List<MonitorRowPageTile>(4)
            {
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Navigation", "LANDED", MonitorRowGlyph.Moon),
                    0),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Surface", planet, MonitorRowGlyph.Moon, planet),
                    1),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile("Local Time", clock, MonitorRowGlyph.Clock),
                    3),
                new MonitorRowPageTile(
                    MonitorRowPageBuilder.Tile(
                        "Contract",
                        (contract ?? "NONE").ToUpperInvariant(),
                        MonitorRowGlyph.Contract,
                        contract),
                    2)
            };

            return MonitorRowPageBuilder.Compose(
                "flight-status:LANDED:" + planet + ":" + clock,
                MonitorRowCardSemantic.Normal,
                layout,
                tiles);
        }

        internal static CrewAccounting CountCrew()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                return new CrewAccounting(0, 0, 0);

            int aboard = 0;
            int total = 0;
            int lost = 0;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || !player.isPlayerControlled)
                    continue;

                total++;
                if (player.isPlayerDead)
                {
                    lost++;
                    continue;
                }
                if (player.isInHangarShipRoom || player.isInElevator)
                    aboard++;
            }
            return new CrewAccounting(aboard, total, lost);
        }

        internal static string DescribeContractOutcome(out bool failed)
        {
            failed = false;
            List<MoonContractObjective> objectives = MoonEscalationState.GetActiveObjectives();
            if (objectives == null || objectives.Count == 0)
                objectives = MoonContractState.GetCurrentObjectives();
            if (objectives == null || objectives.Count == 0)
                return "NONE";

            int complete = 0;
            int total = 0;
            for (int i = 0; i < objectives.Count; i++)
            {
                complete += Mathf.Max(0, objectives[i].Complete);
                total += Mathf.Max(0, objectives[i].Total);
                failed |= objectives[i].Failed;
            }

            if (failed)
                return "FAILED";
            if (total > 0 && complete >= total)
                return "COMPLETE";
            return total > 0 ? complete + " / " + total : "ACTIVE";
        }
    }
}
