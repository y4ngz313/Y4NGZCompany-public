using System;
using System.Collections.Generic;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// One crew member reduced to the facts the row needs. Unity-free so the
    /// aboard rule and the page batching are testable without a running game.
    /// </summary>
    internal readonly struct MonitorRowCrewMember
    {
        internal MonitorRowCrewMember(
            string name,
            string id,
            int health,
            bool controlled,
            bool dead,
            bool inShipRoom,
            bool inElevator)
        {
            Name = name ?? string.Empty;
            Id = id ?? string.Empty;
            Health = health;
            IsControlled = controlled;
            IsDead = dead;
            IsInShipRoom = inShipRoom;
            IsInElevator = inElevator;
        }

        internal string Name { get; }
        internal string Id { get; }
        internal int Health { get; }
        internal bool IsControlled { get; }
        internal bool IsDead { get; }
        internal bool IsInShipRoom { get; }
        internal bool IsInElevator { get; }
    }

    /// <summary>
    /// Who the crew pages list, and how they are batched across the physical
    /// screens. In orbit everyone is aboard so the filter changes nothing; on
    /// the surface it is the whole point of the page.
    /// </summary>
    internal static class MonitorRowCrewRoster
    {
        /// <summary>
        /// Aboard is <c>isInHangarShipRoom || isInElevator</c>, reusing the
        /// definition <c>MonitorRowFlightStatus.CountCrew</c> already applies
        /// rather than inventing a second one that could drift from it. A
        /// player riding the elevator is on the ship, not on the surface.
        ///
        /// The dead are excluded outright: a body in the ship is not crew, and
        /// the ascent debrief already counts the lost separately.
        /// </summary>
        internal static bool IsAboard(MonitorRowCrewMember member)
        {
            if (!member.IsControlled || member.IsDead)
                return false;
            return member.IsInShipRoom || member.IsInElevator;
        }

        internal static List<MonitorRowCrewMember> SelectAboard(IList<MonitorRowCrewMember> roster)
        {
            List<MonitorRowCrewMember> aboard = new List<MonitorRowCrewMember>();
            if (roster == null)
                return aboard;

            for (int i = 0; i < roster.Count; i++)
            {
                if (IsAboard(roster[i]))
                    aboard.Add(roster[i]);
            }
            return aboard;
        }

        /// <summary>
        /// Pages needed to show everyone aboard at one crew member per physical
        /// screen. Nobody aboard is zero pages rather than one empty page,
        /// which is what lets the surface rotation fall through to the
        /// objective belt instead of resting on a blank row.
        /// </summary>
        internal static int PageCount(int aboardCount, int faceCount)
        {
            if (aboardCount <= 0 || faceCount <= 0)
                return 0;
            return (aboardCount + faceCount - 1) / faceCount;
        }

        /// <summary>
        /// The half-open range of the aboard roster that one page shows. A
        /// final page that is not full leaves its remaining faces blank rather
        /// than spreading fewer tiles across the whole row: a tile belongs to
        /// the screen it was measured onto.
        /// </summary>
        internal static bool TryGetPageRange(
            int aboardCount,
            int faceCount,
            int page,
            out int start,
            out int count)
        {
            start = 0;
            count = 0;
            if (page < 0 || page >= PageCount(aboardCount, faceCount))
                return false;

            start = page * faceCount;
            count = Math.Min(faceCount, aboardCount - start);
            return true;
        }
    }
}
