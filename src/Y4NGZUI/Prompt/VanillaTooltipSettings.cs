using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): how the Vanilla theme poses the stock control-tip lines. Vanilla leaves them as
    /// authored; Straightened removes their tilt in place; Minimal draws them flat and smaller top-right.
    /// </summary>
    internal enum VanillaTooltipType
    {
        Vanilla = 0,
        Straightened = 1,
        Minimal = 2,
    }

    /// <summary>
    /// #1631 (SB1): owns the persisted <c>[Elements] Control Tip Style</c> key. The default, Vanilla, leaves every
    /// stock control-tip line exactly as the game authored it. Read per use, so a save applies at once.
    /// </summary>
    internal static class VanillaTooltipSettings
    {
        internal const string ConfigSection = "Elements";

        internal static ConfigEntry<VanillaTooltipType> Type { get; private set; }

        /// <summary>The saved type; Vanilla while unbound or for a value outside the enum.</summary>
        internal static VanillaTooltipType Current
        {
            get
            {
                VanillaTooltipType type = Type != null ? Type.Value : VanillaTooltipType.Vanilla;
                return type == VanillaTooltipType.Straightened || type == VanillaTooltipType.Minimal
                    ? type
                    : VanillaTooltipType.Vanilla;
            }
        }

        internal static void BindConfig(ConfigFile config)
        {
            if (Type != null || config == null)
                return;

            Type = config.Bind(ConfigSection, "Control Tip Style", VanillaTooltipType.Vanilla,
                "Vanilla theme only. Vanilla keeps the game's tilted control tips; Straightened removes the tilt; "
                + "Minimal shows them flat and smaller in the top-right column.");
        }
    }
}
