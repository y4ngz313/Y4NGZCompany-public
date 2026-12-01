using BepInEx.Configuration;

namespace Y4NGZUI
{
    internal static class VisorFogSettings
    {
        internal const string ConfigSection = "Visor FX";
        internal const string StrengthRowId = "y4ngz.ui.visor-fog-strength";
        internal const string StrengthSection = "Visor FX";
        internal const string StrengthKey = "Fog Strength";

        internal static ConfigEntry<bool> VisorFog { get; private set; }

        /// <summary>#1882 (R6-F): [Visor FX] Fog Strength, the multiplier on the visor fog, steam, breath and frost.</summary>
        internal static ConfigEntry<float> FogStrength { get; private set; }

        internal static bool Enabled => VisorFog != null && VisorFog.Value;

        /// <summary>The sanitised Fog Strength (<see cref="VisorFogModel.Strength"/>); <see cref="VisorFogModel.StrengthDefault"/> while unbound.</summary>
        internal static float Strength =>
            FogStrength != null ? VisorFogModel.Strength(FogStrength.Value) : VisorFogModel.StrengthDefault;

        internal static void BindConfig(ConfigFile config)
        {
            if (VisorFog != null || config == null)
                return;

            VisorFog = config.Bind(ConfigSection, "Visor Fog", false,
                "Steam from a burst valve nearby and fog outdoors on foggy moons fog the visor; lights glow through and it clears from the centre; long exposure frosts the edges; standing still indoors fogs the lower glass with your breath. Hidden with Show Visor.");
            FogStrength = config.Bind(StrengthSection, StrengthKey, VisorFogModel.StrengthDefault,
                new ConfigDescription(
                    "Scales the visor fog, steam, breath and frost. 1 is the tuned look, 0 turns them off, 2 doubles them. Needs Visor Fog.",
                    new AcceptableValueRange<float>(VisorFogModel.StrengthMin, VisorFogModel.StrengthMax)));
        }
    }
}
