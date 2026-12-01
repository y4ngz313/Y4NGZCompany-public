using System.Globalization;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;

namespace Y4NGZUI
{
    /// <summary>
    /// This frame's glass and key light: the one state behind the <c>visor-glass-field.hlsl</c> globals but the helmet
    /// rig's. <see cref="VisorPostFxPass"/> calls <see cref="Update"/> once per frame it runs stages, then, once the rim
    /// mask and the glass field are drawn, <see cref="Apply"/>, before any stage prepares.
    /// <para>
    /// The glass is <c>[Helmet] Glass Depth</c> (<see cref="Depth"/>, 0 is flat glass) over the glass field the rim mask
    /// pass builds from the live helmet (<see cref="VisorRimMaskPass.RenderField"/>), shaped by
    /// <see cref="VisorGlassDraws.GlassShape"/>. The key light is the sun while it reaches the eye: <c>TimeOfDay</c>'s
    /// direct sun active, brighter than <see cref="MinSunIntensity"/>, above the horizon, and a linecast toward it from
    /// <see cref="VisorRainGate.Eye"/> on <see cref="VisorRainGate.RoomMask"/> hitting nothing (re-run every
    /// <see cref="SunProbeInterval"/> s). Otherwise it is an overhead light leaning toward the eye, in white.
    /// <see cref="SunWeight"/> eases between the two at <see cref="SunWeightRate"/> per second. The key light's strength
    /// follows the surroundings (<see cref="Daylight"/>): full outdoors by day, <see cref="KeyDarkShare"/> in the facility,
    /// in the ship and outdoors at night, eased at <see cref="SurroundingsRate"/> per second; one Info line names the
    /// surroundings when they change.
    /// Client-local presentation: nothing is synced. No allocation.
    /// </para>
    /// </summary>
    internal static class VisorGlassState
    {
        private const float SunProbeInterval = 0.2f; // seconds between the linecasts toward the sun
        private const float SunProbeDistance = 120f; // metres of the linecast toward the sun
        private const float MinSunIntensity = 0.01f; // a dimmer direct sun counts as off
        private const float SunElevationGain = 6f; // the sun weight's target is saturate(height of the direction toward the sun x this)
        private const float SunWeightRate = 2.5f; // sun weight change per second
        private const float MinSunKeyZ = 0.25f; // the sun key's screen z before normalising is at least this, so it always lights the glass from the front
        private const float OverheadKeyZ = 1.6f; // the overhead key's screen z before normalising: mostly toward the eye, leaning to the sky
        private const float SunTintShare = 0.7f; // how much of the sun's own hue tints the key colour
        private const float SunGlintGain = 1.6f; // the key colour's strength in full sun
        private const float KeyDarkShare = 0.35f; // the key light's strength at Daylight 0: a highlight in the dark is about a third as bright as outdoors
        private const float SurroundingsRate = 1f; // Daylight change per second: a full swing takes a second
        private const float DayShare = 0.5f; // outdoors with the sun's daylight at or above this logs as day

        // The surroundings the log line names, by index.
        private const int Ship = 0;
        private const int Facility = 1;
        private const int OutdoorsDay = 2;
        private const int OutdoorsNight = 3;
        private static readonly string[] SurroundingsNames = { "ship", "facility", "outdoors-day", "outdoors-night" };

        private static readonly int FieldId = Shader.PropertyToID("_VisorGlassField");
        private static readonly int FieldScaleId = Shader.PropertyToID("_VisorGlassFieldScale");
        private static readonly int FieldTexelId = Shader.PropertyToID("_VisorGlassFieldTexel");
        private static readonly int ShapeId = Shader.PropertyToID("_VisorGlassShape");
        private static readonly int EdgeId = Shader.PropertyToID("_VisorGlassEdge");
        private static readonly int KeyLightId = Shader.PropertyToID("_VisorKeyLight");
        private static readonly int KeyColorId = Shader.PropertyToID("_VisorKeyColor");

        private static int _updatedFrame = -1;
        // The sun last seen since the reset: the world direction toward it and its tint, kept while the weight eases out.
        private static bool _sunSeen;
        private static Vector3 _sunWorld;
        private static Vector3 _sunTint;
        private static bool _sunProbeStale = true;
        private static float _nextSunProbe;
        private static bool _sunBlocked;
        private static bool _surroundingsFresh = true; // the next update sets Daylight to its target at once
        private static int _loggedSurroundings = -1;

        /// <summary>
        /// The sanitised <c>[Helmet] Glass Depth</c> of the last <see cref="Update"/>, 0..<see cref="HelmetSettings.MaxDepth"/>;
        /// 0 while helmet immersion is off.
        /// </summary>
        internal static float Depth { get; private set; }

        /// <summary><c>_VisorKeyLight</c>: xyz the unit direction toward the light in screen space (x right, y up, z toward the eye), w <see cref="SunWeight"/>.</summary>
        internal static Vector4 KeyLight { get; private set; } = new Vector4(0f, 0f, 1f, 0f);

        /// <summary><c>_VisorKeyColor</c>: rgb the key colour (white without sun) times the surroundings' strength (<see cref="Daylight"/>), a <see cref="SunWeight"/>.</summary>
        internal static Vector4 KeyColour { get; private set; } = new Vector4(1f, 1f, 1f, 0f);

        /// <summary>How much the key light is the sun, 0..1.</summary>
        internal static float SunWeight { get; private set; }

        /// <summary>
        /// How daylit the surroundings are, 0..1: outdoors the height of the sun (as the sun weight's target, without the
        /// linecast) however dim the weather makes it, 0 under an eclipse; 0 in the facility and the ship. The key colour
        /// is times <c>lerp(</c><see cref="KeyDarkShare"/><c>, 1, this)</c>.
        /// </summary>
        internal static float Daylight { get; private set; }

        /// <summary>
        /// Once per frame of the pass, before <see cref="Apply"/>: the Glass Depth (0, flat glass, while helmet immersion
        /// is off) and the key light for <paramref name="camera"/> eased by <paramref name="deltaTime"/>. A second call in
        /// the same frame changes nothing.
        /// </summary>
        internal static void Update(PlayerControllerB local, Camera camera, float deltaTime)
        {
            int frame = Time.frameCount;
            if (frame == _updatedFrame || camera == null)
                return;

            _updatedFrame = frame;
            Depth = HelmetSettings.Immersion ? HelmetSettings.GlassDepth : 0f;
            UpdateLight(local, camera, deltaTime);
        }

        /// <summary>
        /// Sets the glass globals on <paramref name="cmd"/>: the glass <paramref name="field"/> (black for flat glass) with
        /// its scale (1, 1, <see cref="Depth"/>, <paramref name="aspect"/>) and its texel size (for the field's B-spline
        /// read), the shape for the helmet's on-screen <paramref name="helmetScale"/>, the reads along the helmet's edge
        /// for <paramref name="rimMask"/>'s size and the key light.
        /// </summary>
        internal static void Apply(CommandBuffer cmd, Texture field, Texture rimMask, float aspect, float helmetScale)
        {
            float width = Mathf.Max(1, field.width);
            float height = Mathf.Max(1, field.height);
            cmd.SetGlobalTexture(FieldId, field);
            cmd.SetGlobalVector(FieldScaleId, new Vector4(1f, 1f, Depth, aspect));
            cmd.SetGlobalVector(FieldTexelId, new Vector4(width, height, 1f / width, 1f / height));
            cmd.SetGlobalVector(ShapeId, VisorGlassDraws.GlassShape(Depth, helmetScale));
            cmd.SetGlobalVector(EdgeId, VisorGlassDraws.EdgeReads(rimMask.height));
            cmd.SetGlobalVector(KeyLightId, KeyLight);
            cmd.SetGlobalVector(KeyColorId, KeyColour);
        }

        /// <summary>Round end, revive, disconnect, teardown: no sun, so the key light starts overhead; the next update sets the surroundings at once and logs them.</summary>
        internal static void Reset()
        {
            SunWeight = 0f;
            _sunSeen = false;
            _sunProbeStale = true;
            _sunBlocked = false;
            _surroundingsFresh = true;
            _loggedSurroundings = -1;
            _updatedFrame = -1;
        }

        private static void UpdateLight(PlayerControllerB local, Camera camera, float deltaTime)
        {
            float target = 0f;
            TimeOfDay timeOfDay = TimeOfDay.Instance;
            Light sun = timeOfDay != null && timeOfDay.currentDayTimeStarted ? timeOfDay.sunDirect : null;
            // The sun's height is the daylight whatever the weather dims it to; only a sun that shines is the key light.
            Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.zero;
            float day = toSun.y > 0f && timeOfDay.currentLevelWeather != LevelWeatherType.Eclipsed
                ? Mathf.Clamp01(toSun.y * SunElevationGain)
                : 0f;
            if (day > 0f && sun.isActiveAndEnabled && sun.intensity > MinSunIntensity)
            {
                _sunSeen = true;
                _sunWorld = toSun;
                _sunTint = Tint(sun.color.linear);
                if (SunReachesEye(local, camera, toSun))
                    target = day;
            }
            else
            {
                _sunProbeStale = true;
            }

            SunWeight = Mathf.MoveTowards(SunWeight, target, deltaTime > 0f ? SunWeightRate * deltaTime : 0f);
            UpdateSurroundings(local, timeOfDay, day, deltaTime);

            Quaternion toView = Quaternion.Inverse(camera.transform.rotation);
            Vector3 up = toView * Vector3.up;
            Vector3 key = new Vector3(up.x, up.y, OverheadKeyZ).normalized;
            Vector3 colour = Vector3.one;
            float weight = SunWeight;
            if (weight > 0f && _sunSeen)
            {
                Vector3 view = toView * _sunWorld;
                Vector3 sunKey = new Vector3(view.x, view.y, Mathf.Max(Mathf.Abs(view.z), MinSunKeyZ)).normalized;
                key = Vector3.Lerp(key, sunKey, weight).normalized;
                colour = Vector3.Lerp(Vector3.one, _sunTint * SunGlintGain, weight);
            }

            colour *= Mathf.Lerp(KeyDarkShare, 1f, Daylight);
            KeyLight = new Vector4(key.x, key.y, key.z, weight);
            KeyColour = new Vector4(colour.x, colour.y, colour.z, weight);
        }

        /// <summary>
        /// Eases <see cref="Daylight"/> toward this frame's surroundings: the facility when the local player is inside the
        /// factory, the ship while <c>TimeOfDay.insideLighting</c> is on otherwise (vanilla turns it on in both), else
        /// outdoors with the sun's <paramref name="day"/>. Logs one line when the surroundings change.
        /// </summary>
        private static void UpdateSurroundings(PlayerControllerB local, TimeOfDay timeOfDay, float day, float deltaTime)
        {
            bool facility = local != null && local.isInsideFactory;
            bool inside = facility || timeOfDay == null || timeOfDay.insideLighting;
            float daylight = inside ? 0f : day;
            if (_surroundingsFresh)
            {
                _surroundingsFresh = false;
                Daylight = daylight;
            }
            else
            {
                Daylight = Mathf.MoveTowards(Daylight, daylight, deltaTime > 0f ? SurroundingsRate * deltaTime : 0f);
            }

            int surroundings = facility ? Facility : inside ? Ship : day >= DayShare ? OutdoorsDay : OutdoorsNight;
            if (surroundings == _loggedSurroundings)
                return;

            _loggedSurroundings = surroundings;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "key light surroundings={0} keyStrength={1:F2}", SurroundingsNames[surroundings], Mathf.Lerp(KeyDarkShare, 1f, daylight)));
        }

        /// <summary>Nothing on the Room layer between the eye and the sun, re-checked every <see cref="SunProbeInterval"/> s.</summary>
        private static bool SunReachesEye(PlayerControllerB local, Camera camera, Vector3 toSun)
        {
            float now = Time.time;
            if (_sunProbeStale || now >= _nextSunProbe)
            {
                _sunProbeStale = false;
                _nextSunProbe = now + SunProbeInterval;
                Vector3 eye = local != null ? VisorRainGate.Eye(local) : camera.transform.position;
                _sunBlocked = Physics.Linecast(eye, eye + toSun * SunProbeDistance, VisorRainGate.RoomMask, QueryTriggerInteraction.Ignore);
            }

            return !_sunBlocked;
        }

        /// <summary>The key tint of a sun of linear colour <paramref name="c"/>: white blended <see cref="SunTintShare"/> toward its hue at full brightness.</summary>
        private static Vector3 Tint(Color c)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            Vector3 hue = max > 0f ? new Vector3(c.r / max, c.g / max, c.b / max) : Vector3.one;
            return Vector3.Lerp(Vector3.one, hue, SunTintShare);
        }
    }
}
