using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1614 (S5): owns the persisted <c>[Elements] Pickup And Scan Feedback</c> key. Default true: the weight
    /// counter and the new-scrap box pulse on a pickup and the stock scan markers fade in. Off restores whatever
    /// a pulse had scaled or tinted and leaves scan markers at full alpha. Read per use, so a save applies at once.
    /// Every theme.
    /// </summary>
    internal static class HudFeedbackSettings
    {
        internal const string ConfigSection = "Elements";

        internal static ConfigEntry<bool> PickupAndScanFeedback { get; private set; }

        /// <summary>The feedback is on; false while unbound.</summary>
        internal static bool Enabled => PickupAndScanFeedback != null && PickupAndScanFeedback.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (PickupAndScanFeedback != null || config == null)
                return;

            PickupAndScanFeedback = config.Bind(ConfigSection, "Pickup And Scan Feedback", true,
                "Briefly pulses the weight counter and the new-scrap box when you pick up scrap, and fades scan markers in.");
        }
    }
}
