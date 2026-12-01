using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The stock nodes of vanilla's battery readout, by index, which the frame hotbar hides together while it draws its
    /// bars (<see cref="VisorFrameHotbarAttachment.DrawsBars"/>) and hands back together: the lit icon and meter
    /// (<c>HUDManager.batteryIcon</c> and <c>batteryMeter</c>) and the unlit gauge <c>BatteriesOff</c>, a sibling copy
    /// under vanilla's corner (<c>TopLeftCorner</c>, the <c>PlayerInfo</c> group) that nothing in vanilla hides, so it
    /// shows at all times, alone while no battery item lights the icon and meter drawn over it.
    /// </summary>
    internal static class VisorBatteryStock
    {
        internal const int Icon = 0;
        internal const int Meter = 1;
        internal const int Gauge = 2;

        /// <summary>The number of nodes.</summary>
        internal const int Count = 3;

        /// <summary>Each node's name, by index.</summary>
        internal static readonly string[] Names = { "BatteryIcon", "BatteryMeter", "BatteriesOff" };

        /// <summary>Where the gauge sits under the corner.</summary>
        internal const string GaugePath = "BatteriesOff";

        /// <summary>
        /// Node <paramref name="node"/> of the readout: the icon, the meter, or the gauge under <paramref name="corner"/>;
        /// null for a node whose source is null, a corner without the gauge, or an index out of range.
        /// </summary>
        internal static Transform Find(int node, Transform icon, Transform meter, Transform corner)
        {
            switch (node)
            {
                case Icon:
                    return icon;
                case Meter:
                    return meter;
                case Gauge:
                    return corner != null ? corner.Find(GaugePath) : null;
                default:
                    return null;
            }
        }
    }
}
