using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.Scan
{
    /// <summary>Scan node roles; values are explicit and never renumbered.</summary>
    public enum ScanNodeRole
    {
        /// <summary>Held items and scrap-like pickups: 13 m / 1 m.</summary>
        Pickup = 0,
        /// <summary>Fixed objectives and fixtures: 20 m / 1 m.</summary>
        Fixture = 1,
        /// <summary>Small wall objects (CCTV camera, access button): 8 m / 0 m.</summary>
        SmallFixture = 2,
        /// <summary>Enemies: 32 m / 1 m.</summary>
        Enemy = 3,
        /// <summary>Giant enemies: 64 m / 1 m.</summary>
        GiantEnemy = 4,
    }

    /// <summary>
    /// Single owner of scan node range, line of sight, node type, creature scan id and layer. Every Contracted and
    /// LethalCCTV scan node goes through <see cref="Apply"/>; nodes always require line of sight. Only Core's pinned
    /// nodes (<see cref="PinnedScanNodes"/>: the timed objective pin and Hairline hold-pins) are drawn without a line-of-sight check, and their behaviour is unchanged.
    /// </summary>
    public static class ScanNodePolicy
    {
        /// <summary>Layer used when the "ScanNode" layer name is not defined.</summary>
        public const int FallbackLayer = 22;

        /// <summary>Vanilla nodeType: point of interest.</summary>
        public const int PointOfInterest = 0;

        /// <summary>Vanilla nodeType: danger.</summary>
        public const int Danger = 1;

        /// <summary>Vanilla nodeType: scrap.</summary>
        public const int Scrap = 2;

        private static int _layer = -1;

        /// <summary>The "ScanNode" layer, resolved on first use and cached; <see cref="FallbackLayer"/> when undefined.</summary>
        public static int Layer
        {
            get
            {
                if (_layer < 0)
                {
                    int found = LayerMask.NameToLayer("ScanNode");
                    _layer = found < 0 ? FallbackLayer : found;
                }
                return _layer;
            }
        }

        /// <summary>Maximum scan range in metres for a role.</summary>
        public static int MaxRange(ScanNodeRole role)
        {
            switch (role)
            {
                case ScanNodeRole.Pickup: return 13;
                case ScanNodeRole.Fixture: return 20;
                case ScanNodeRole.SmallFixture: return 8;
                case ScanNodeRole.Enemy: return 32;
                case ScanNodeRole.GiantEnemy: return 64;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
        }

        /// <summary>Minimum scan range in metres for a role.</summary>
        public static int MinRange(ScanNodeRole role)
        {
            switch (role)
            {
                case ScanNodeRole.Pickup: return 1;
                case ScanNodeRole.Fixture: return 1;
                case ScanNodeRole.SmallFixture: return 0;
                case ScanNodeRole.Enemy: return 1;
                case ScanNodeRole.GiantEnemy: return 1;
                default: throw new ArgumentOutOfRangeException(nameof(role), role, null);
            }
        }

        /// <summary>Sets layer, texts, ranges, mandatory line of sight, node type and creature id; leaves scrapValue, colliders, tag, name and position alone.</summary>
        public static void Apply(ScanNodeProperties node, ScanNodeRole role, int nodeType, string headerText, string subText, int creatureScanID = -1)
        {
            if (node == null) return;
            int max = MaxRange(role);
            int min = MinRange(role);
            node.gameObject.layer = Layer;
            node.headerText = headerText;
            node.subText = subText;
            node.maxRange = max;
            node.minRange = min;
            node.requiresLineOfSight = true;
            node.nodeType = nodeType;
            node.creatureScanID = creatureScanID;
        }
    }
}
