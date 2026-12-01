namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The local player's colour preset, applied under the Vanilla HUD theme. Values are persisted by
    /// number in some consumers, so a retired value is never reused and the others keep their numbers.
    /// </summary>
    public enum HudColorPreset
    {
        /// <summary>Colour preset Vanilla: the stock HUD's own colours; the shared palette is the Vanilla table.</summary>
        Default = 0,

        // 1 was Orange (retired #1523 S1; a persisted value migrates to Vanilla). Never reuse.

        Green = 2,
        Blue = 3,

        /// <summary>The Signal preset (#1882): off-white primary, signal-orange secondary. Appended so the others keep their numbers.</summary>
        Signal = 4,

        /// <summary>The Mint preset (#1882): mint primary, violet secondary. Appended so the others keep their numbers.</summary>
        Mint = 5
    }

    /// <summary>The one definition of a valid <see cref="HudColorPreset"/> that every normalization shares.</summary>
    internal static class HudColorPresets
    {
        /// <summary>The number of slots a table indexed by preset value needs; slot 1 stays unused.</summary>
        internal const int SlotCount = (int)HudColorPreset.Mint + 1;

        /// <summary>True for Default, Green, Blue, Signal and Mint; false for the retired 1 and every other value.</summary>
        internal static bool IsDefined(HudColorPreset preset) =>
            preset == HudColorPreset.Default || preset == HudColorPreset.Green || preset == HudColorPreset.Blue
            || preset == HudColorPreset.Signal || preset == HudColorPreset.Mint;

        /// <summary>Returns <paramref name="preset"/> when it is defined, otherwise Default (colour preset Vanilla).</summary>
        internal static HudColorPreset Normalize(HudColorPreset preset) => IsDefined(preset) ? preset : HudColorPreset.Default;
    }
}
