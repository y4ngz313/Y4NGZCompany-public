namespace Y4NGZUI
{
    /// <summary>The class a scan label presents as; the values are vanilla's <c>ScanNodeProperties.nodeType</c>.</summary>
    internal enum ScanLabelClass
    {
        /// <summary>A general node: a location, a door, the ship (nodeType 0 and anything unknown).</summary>
        Location = 0,

        /// <summary>A creature (nodeType 1).</summary>
        Enemy = 1,

        /// <summary>Scrap (nodeType 2).</summary>
        Scrap = 2
    }

    /// <summary>Reads a scan label's class from vanilla's node type; engine-free, so ScanRendererRegression links it.</summary>
    internal static class ScanLabelClasses
    {
        // #1523 (S10): the Scan prefab contract's own node classes (IHudScanView.SetNodeClass), not vanilla's
        // nodeType: scrap 0, utility and anything else 1, a creature 2; the theme colors each.
        private const int PrefabScrapClass = 0;
        private const int PrefabOtherClass = 1;
        private const int PrefabDangerClass = 2;

        /// <summary>Maps vanilla's node type onto a label class; unknown types read as a location.</summary>
        internal static ScanLabelClass FromNodeType(int nodeType)
        {
            switch (nodeType)
            {
                case 2:
                    return ScanLabelClass.Scrap;
                case 1:
                    return ScanLabelClass.Enemy;
                default:
                    return ScanLabelClass.Location;
            }
        }

        /// <summary>
        /// #1523 (S10): the Scan prefab's contract class for a label: scrap 0, a creature 2, a location and
        /// anything else 1.
        /// </summary>
        internal static int ToPrefabClass(ScanLabelClass labelClass)
        {
            switch (labelClass)
            {
                case ScanLabelClass.Scrap:
                    return PrefabScrapClass;
                case ScanLabelClass.Enemy:
                    return PrefabDangerClass;
                default:
                    return PrefabOtherClass;
            }
        }
    }
}
