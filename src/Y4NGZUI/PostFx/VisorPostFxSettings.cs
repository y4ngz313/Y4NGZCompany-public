using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>The visor post-process developer views (<c>[Visor FX] Visor Debug View</c>).</summary>
    internal enum VisorDebugView
    {
        /// <summary>The normal picture; the debug stage is off.</summary>
        Final = 0,

        /// <summary>The copied camera frame tinted cyan: proves the copy and the chain reach the camera.</summary>
        Frame = 1,

        /// <summary>The rain height map's red channel in blue.</summary>
        RainHeight = 2,

        /// <summary>The helmet rim mask's red channel in magenta.</summary>
        RimMask = 3,
    }

    /// <summary>
    /// #1789 (W5-A): owns the persisted <c>[Visor FX] Visor Debug View</c> key, a developer view of the visor
    /// post-process, and the one-shot <c>[Visor FX] Visor Debug Breath</c> key, which starts a helmet breath
    /// (<see cref="TakeDebugBreath"/>). Both bind only under the pilot (<see cref="PilotConfigReload.IsPilotRun"/>,
    /// <c>Y4NGZ_PILOT=1</c>), so a player's cfg never holds them; the keys appear in a profile after a pilot launch.
    /// Unbound, <see cref="DebugView"/> is Final and the debug stage stays off. The default, Final, leaves the debug stage
    /// off. Read per tick, so a config reload applies at once. Deliberately has no settings row.
    /// </summary>
    internal static class VisorPostFxSettings
    {
        internal const string ConfigSection = "Visor FX";

        internal static ConfigEntry<VisorDebugView> DebugViewEntry { get; private set; }

        internal static ConfigEntry<bool> DebugBreathEntry { get; private set; }

        /// <summary>The saved view; Final while unbound or for a value outside the enum.</summary>
        internal static VisorDebugView DebugView
        {
            get
            {
                VisorDebugView view = DebugViewEntry != null ? DebugViewEntry.Value : VisorDebugView.Final;
                return view >= VisorDebugView.Final && view <= VisorDebugView.RimMask ? view : VisorDebugView.Final;
            }
        }

        internal static void BindConfig(ConfigFile config)
        {
            if (DebugViewEntry != null || config == null || !PilotConfigReload.IsPilotRun())
                return;

            DebugViewEntry = config.Bind(ConfigSection, "Visor Debug View", VisorDebugView.Final,
                "Developer view of the visor post-process, not a player setting. Final is the normal picture. Frame tints "
                + "the copied frame cyan, RainHeight shows the rain height map in blue, RimMask shows the helmet rim mask "
                + "in magenta.");
            DebugBreathEntry = config.Bind(ConfigSection, "Visor Debug Breath", false,
                "Developer trigger, not a player setting. Set to true to start one helmet breath as if the stamina had run "
                + "out twice; it reads back false once taken.");
        }

        /// <summary>True once per set of <c>Visor Debug Breath</c>: reads the entry and sets it back to false. False while unbound.</summary>
        internal static bool TakeDebugBreath()
        {
            if (DebugBreathEntry == null || !DebugBreathEntry.Value)
                return false;

            DebugBreathEntry.Value = false;
            return true;
        }
    }
}
