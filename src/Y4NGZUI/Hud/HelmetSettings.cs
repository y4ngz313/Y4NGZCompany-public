using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// The <c>[Helmet]</c> keys: Helmet Immersion (the master over every other key here and the breath's puff on the
    /// glass, <see cref="Immersion"/>), the visor glass (Glass Depth, the master over the glass and the helmet's sway; the
    /// rim, the wear and the glare), the hit jolt and the helmet's own sounds. Helmet Immersion and Glass Depth are the
    /// Helmet immersion and Glass depth rows in the settings page's Visor and damage section; the other keys are config-only.
    /// Every accessor reads its entry per use, so a change applies at once, and returns the key's default while unbound;
    /// a float reads NaN as its default and clamps to its range.
    /// </summary>
    internal static class HelmetSettings
    {
        internal const string ConfigSection = "Helmet";
        internal const string ImmersionRowId = "y4ngz.ui.helmet-immersion";
        internal const string GlassDepthRowId = "y4ngz.ui.glass-depth";

        /// <summary>The deepest Glass Depth.</summary>
        internal const float MaxDepth = 2f;

        private const float Normal = 1f; // a strength's default: the tuned look or full volume
        private const float StrengthMax = 2f; // a strength's top: twice the tuned look
        private const float SoundVolumeDefault = 0.5f; // Helmet Sound by default
        private const float GlareThresholdMin = 0.3f; // the lowest Glare Threshold: dim lights glare
        private const float GlareThresholdMax = 4f; // the highest Glare Threshold: only the brightest lights glare

        /// <summary>Helmet Immersion, the entry the Helmet immersion row edits; null while unbound.</summary>
        internal static ConfigEntry<bool> ImmersionEntry { get; private set; }

        /// <summary>Glass Depth, the entry the Glass depth row edits; null while unbound.</summary>
        internal static ConfigEntry<float> GlassDepthEntry { get; private set; }

        private static ConfigEntry<float> _glare;
        private static ConfigEntry<float> _soundVolume;
        private static ConfigEntry<bool> _hitJolt;
        private static ConfigEntry<float> _rimSheen;
        private static ConfigEntry<float> _rimBend;
        private static ConfigEntry<float> _glassWear;
        private static ConfigEntry<float> _helmetSway;
        private static ConfigEntry<float> _glareThreshold;
        private static ConfigEntry<float> _breathVolume;
        private static ConfigEntry<float> _knockVolume;
        private static ConfigEntry<float> _muffle;

        private static bool _immersiveVisorAsked;
        private static bool _immersiveVisor;
        private static int _immersionLogged = -1; // the state the last helmet immersion line named: -1 none yet, 0 off, 1 on

        /// <summary>
        /// Helmet immersion is on: the one gate of the Glass stage, the helmet rig, the hit jolt (the helmet's knock aside,
        /// the HUD flicker and the knock sound), the HUD's flicker while the fear screen effect shows on the Vanilla and
        /// Hairline HUD, the breath and its puff on the glass and the
        /// muffle. On with the Helmet immersion row on, Show Visor on, not in VR and without ImmersiveVisor
        /// (<see cref="ImmersionOffReason"/>). Read per use, so a change applies at once, mid-round included; one
        /// <c>[VisorPostFx] helmet immersion on</c> or <c>off (reason)</c> line on the first read and on every change.
        /// ImmersiveVisor is looked up in BepInEx's plugin table once, on the first read (a tick or a patch, after every
        /// plugin loaded).
        /// </summary>
        internal static bool Immersion
        {
            get
            {
                if (!_immersiveVisorAsked)
                {
                    _immersiveVisorAsked = true;
                    _immersiveVisor = Chainloader.PluginInfos.ContainsKey(VisorPostFxCoexistence.ImmersiveVisorGuid);
                }
                string off = ImmersionOffReason(ImmersionEntry == null || ImmersionEntry.Value, !VisorSettings.HidesVisor,
                    LcvrSession.InVr, _immersiveVisor);
                int on = off == null ? 1 : 0;
                if (on != _immersionLogged)
                {
                    _immersionLogged = on;
                    UiPlugin.Log?.LogInfo(off == null
                        ? "[VisorPostFx] helmet immersion on"
                        : "[VisorPostFx] helmet immersion off (" + off + ")");
                }
                return off == null;
            }
        }

        /// <summary>
        /// Why helmet immersion is off, the first of: the Helmet immersion row off ("row"), Show Visor off ("Show visor"),
        /// in VR ("VR"), ImmersiveVisor loaded ("ImmersiveVisor"); null while it is on.
        /// </summary>
        internal static string ImmersionOffReason(bool row, bool showVisor, bool inVr, bool immersiveVisor) =>
            !row ? "row" : !showVisor ? "Show visor" : inVr ? "VR" : immersiveVisor ? "ImmersiveVisor" : null;

        /// <summary>Glass Depth, 0..<see cref="MaxDepth"/>: 0 flat glass, 1 the tuned glass.</summary>
        internal static float GlassDepth => Read(GlassDepthEntry, Normal, 0f, MaxDepth);

        /// <summary>Glare, 0..2: 0 off, 1 the tuned glare.</summary>
        internal static float Glare => Read(_glare, Normal, 0f, StrengthMax);

        /// <summary>Helmet Sound, 0..1, the volume of every helmet sound.</summary>
        internal static float SoundVolume => Read(_soundVolume, SoundVolumeDefault, 0f, 1f);

        /// <summary>Hit Jolt: a hit knocks the helmet aside, flickers the HUD and sounds a knock on the helmet; on while unbound.</summary>
        internal static bool HitJolt => _hitJolt == null || _hitJolt.Value;

        /// <summary>Rim Sheen, 0..2: the sliding sheen across the glass and the bevel line along the frame; 0 off, 1 the tuned sheen, 2 strong.</summary>
        internal static float RimSheen => Read(_rimSheen, Normal, 0f, StrengthMax);

        /// <summary>Rim Bend, 0..2: the magnifying bend with a faint colour edge in the glass's lip along the frame; 0 no bend, 1 the tuned bend, 2 strong.</summary>
        internal static float RimBend => Read(_rimBend, Normal, 0f, StrengthMax);

        /// <summary>Glass Wear, 0..2: the smudges, scratches, dust and grime the light catches on the glass; 0 hidden, 1 the tuned wear.</summary>
        internal static float GlassWear => Read(_glassWear, Normal, 0f, StrengthMax);

        /// <summary>Helmet Sway, 0..2: the helmet's motion in proportion (a turn's trail, the breath, the step bob, a landing's dip, a hit's jolt); 0 holds it still, 1 the tuned motion.</summary>
        internal static float HelmetSway => Read(_helmetSway, Normal, 0f, StrengthMax);

        /// <summary>Glare Threshold, 0.3..4: a multiplier of the tuned brightness a light needs to glare; 1 the tuned threshold, lower glares more easily.</summary>
        internal static float GlareThreshold => Read(_glareThreshold, Normal, GlareThresholdMin, GlareThresholdMax);

        /// <summary>Breath Volume, 0..1, a share of <see cref="SoundVolume"/>.</summary>
        internal static float BreathVolume => Read(_breathVolume, Normal, 0f, 1f);

        /// <summary>Knock Volume, 0..1, a share of <see cref="SoundVolume"/>.</summary>
        internal static float KnockVolume => Read(_knockVolume, Normal, 0f, 1f);

        /// <summary>Muffle, 0..1: 0 off, 1 outside sound and voice chat fully dulled.</summary>
        internal static float Muffle => Read(_muffle, 0f, 0f, 1f);

        internal static void BindConfig(ConfigFile config)
        {
            if (ImmersionEntry != null || config == null)
                return;

            ImmersionEntry = config.Bind(ConfigSection, "Helmet Immersion", true,
                "The helmet around your view: the curved glass and its glare, the helmet's sway, the hit jolt, the HUD's flicker when you are scared, your breathing and its fog on the glass and the muffle. Off leaves rain, blood, cracks and fog on flat glass and every helmet sound silent.");
            GlassDepthEntry = Bind(config, "Glass Depth", Normal, 0f, MaxDepth,
                "How deep the curved visor glass is: it darkens, tints and bends the view along the helmet's brow and chin and slides a sheen across it. 0 is flat glass, and the helmet only trails your turns slightly as in the base game; 1 is normal and 2 is bold.");
            _glare = Bind(config, "Glare", Normal, 0f, StrengthMax,
                "How strongly bright lights glare across the visor: 0 turns the glare off, 1 is normal and 2 doubles it.");
            _soundVolume = Bind(config, "Helmet Sound", SoundVolumeDefault, 0f, 1f,
                "Volume of all the helmet's own sounds, your breathing and the knocks: 0 mutes them and 1 plays them at full volume.");
            _hitJolt = config.Bind(ConfigSection, "Hit Jolt", true,
                "A hit knocks the helmet aside, flickers the HUD and sounds a knock on the helmet. Off removes all three.");
            _rimSheen = Bind(config, "Rim Sheen", Normal, 0f, StrengthMax,
                "How strongly the glass reflects: a soft sheen that slides along the glass's edge as you turn and the thin bright line where the glass meets the helmet's brow and chin, lit by the light around you. 0 turns both off, 1 is normal and 2 is strong. Needs Glass Depth above 0.");
            _rimBend = Bind(config, "Rim Bend", Normal, 0f, StrengthMax,
                "How much the glass's edge along the helmet's brow and chin magnifies the view behind it, with a faint colour edge: 0 keeps the view straight, 1 is normal and 2 is strong. Values above 1 only add when Glass Depth is below 1. Needs Glass Depth above 0.");
            _glassWear = Bind(config, "Glass Wear", Normal, 0f, StrengthMax,
                "How visible the smudges, scratches, dust and grime on the visor glass are where a bright light catches them: in a glare and, faintly, under the sheen. In flat light the glass looks clean. 0 hides them, 1 is normal and 2 doubles them.");
            _helmetSway = Bind(config, "Helmet Sway", Normal, 0f, StrengthMax,
                "How much the helmet moves: it trails your turns and settles, breathes while you stand, bobs with your steps, dips when you land and jolts when you get hit. 0 holds it still, 1 is normal and 2 doubles it.");
            _glareThreshold = Bind(config, "Glare Threshold", Normal, GlareThresholdMin, GlareThresholdMax,
                "A multiplier of how bright a light must be before it glares on the visor: 1 is the tuned threshold, lower values let dimmer lights glare (down to 0.3) and higher values let only the brightest lights glare (up to 4).");
            _breathVolume = Bind(config, "Breath Volume", Normal, 0f, 1f,
                "Volume of your breathing inside the helmet, as a share of Helmet Sound: 0 mutes it and 1 plays it at the Helmet Sound volume. You hear it for a few seconds after running out of stamina twice within 30 seconds; at 0 your breath still shows as a puff of fog on the lower glass on each exhale.");
            _knockVolume = Bind(config, "Knock Volume", Normal, 0f, 1f,
                "Volume of the knock when something hits your helmet, as a share of Helmet Sound: 0 mutes it and 1 plays it at the Helmet Sound volume. Needs Hit Jolt on.");
            _muffle = Bind(config, "Muffle", 0f, 0f, 1f,
                "How much the helmet dulls the sound outside it, voice chat included: 0 leaves everything clear and 1 makes it sound heard through the helmet.");
        }

        private static ConfigEntry<float> Bind(ConfigFile config, string key, float defaultValue, float min, float max, string description) =>
            config.Bind(ConfigSection, key, defaultValue,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

        private static float Read(ConfigEntry<float> entry, float defaultValue, float min, float max)
        {
            if (entry == null)
                return defaultValue;

            float value = entry.Value;
            if (float.IsNaN(value))
                return defaultValue;
            return value < min ? min : value > max ? max : value;
        }
    }
}
