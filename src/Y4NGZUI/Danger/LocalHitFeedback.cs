using System.Globalization;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>#1789 (S1): every health loss of the local player, once, from the owner-side DamagePlayer hook.</summary>
    internal static class LocalHitFeedback
    {
        // Helmet kicks and knocks closer together than HelmetHitGap.Seconds are skipped, unless one is stronger than the last accepted hit.
        // Without a source on screen, each hit turns the knock by this share of a turn, so hits rarely repeat one.
        private const float KickSeedStep = 0.618034f;
        // Any hit above 0 damage knocks the helmet aside with at least this share of the strongest kick (50 damage and more).
        private const float MinKickStrength = 0.45f;

        private static HelmetHitGap _gap;
        // Whether a hit that neither kicked nor flickered was already logged as skipped, so a burst logs one line.
        private static bool _helmetSkipLogged;
        private static float _kickSeed;

        /// <summary>The one hit seam: the visor blood (S2, now the post-process Blood stage of W5-B) and the W5-C crack stage add their calls here instead of a second DamagePlayer patch.</summary>
        internal static void OnLocalHit(PlayerControllerB player, Vector3? source, int damageNumber, CauseOfDeath causeOfDeath)
        {
            // A lethal hit leaves nothing to warn about; the death sequence owns the screen.
            if (player.isPlayerDead)
                return;

            // #1789 (S2, W5-B): visor blood has its own row and does not depend on Show danger effects.
            VisorBloodStage.Splat(damageNumber, causeOfDeath);
            // #1789 (W5-C): the visor crack level follows every survived own hit, also without Show danger effects.
            VisorCrackStage.OnLocalHit(player, causeOfDeath);
            // While helmet immersion is on, the helmet takes the hit, scaled by damage and without Show danger effects: the
            // helmet is knocked aside, a dull knock sounds and the HUD flickers with a hit sound. The kick and the knock skip a
            // hit inside the gap of the last accepted one, and so do the stock HUD's flicker and its sound; the Immersive
            // frame's flicker and its sound restart on every hit. The hit and skip lines print under the Pilot only.
            if (HudHitDip.Jolts(HelmetSettings.HitJolt, HelmetSettings.Immersion, damageNumber))
            {
                float strength = Mathf.Clamp01(damageNumber / 50f);
                float now = Time.time;
                bool kicks = _gap.Accepts(now, strength);
                string kickText = "skipped";
                float kickStrength = 0f;
                if (kicks)
                {
                    _helmetSkipLogged = false;
                    Vector2 kick = KickDirection(player, source);
                    kickStrength = Mathf.Lerp(MinKickStrength, 1f, strength);
                    HelmetRig.Kick(kick, kickStrength);
                    HelmetAudio.Knock(strength);
                    if (VisorPostFxHost.PilotLines)
                        kickText = string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", kick.x, kick.y);
                }

                HudHitStart flicker = HudHitFlicker.Trigger(strength, kicks);
                if (flicker != HudHitStart.Refused)
                {
                    if (VisorPostFxHost.PilotLines)
                        VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                            "helmet hit damage={0} strength={1:F2} kick={2} kickStrength={3:F2} flicker={4} sound={5} soundSeconds={6:F3} dipStrength={7:F2}",
                            damageNumber, strength, kickText, kickStrength, flicker, HudHitFlicker.Sound,
                            HudThemeAudio.Seconds(HudHitFlicker.Sound), HudHitFlicker.Strength));
                }
                else if (VisorPostFxHost.PilotLines && !_helmetSkipLogged)
                {
                    _helmetSkipLogged = true;
                    VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                        "helmet hit skipped damage={0} strength={1:F2} gapLeft={2:F2}",
                        damageNumber, strength, _gap.Left(now)));
                }
            }
            if (!DangerHudSettings.Enabled)
                return;

            PlayerDangerHud.PulseDamage(damageNumber);
            if (source.HasValue)
                DirectionalDamageHud.ShowFromWorldPosition(player, source.Value, damageNumber);
        }

        // The unit screen direction the hit pushes the helmet (x right, y up): away from the source as the camera sees it,
        // else a direction turned on from the last hit's.
        private static Vector2 KickDirection(PlayerControllerB player, Vector3? source)
        {
            Camera camera = player.gameplayCamera;
            if (source.HasValue && camera != null)
            {
                Vector3 local = camera.transform.InverseTransformPoint(source.Value);
                var away = new Vector2(-local.x, -local.y);
                if (away.sqrMagnitude > 1e-6f)
                    return away.normalized;
            }

            _kickSeed = (_kickSeed + KickSeedStep) % 1f;
            float angle = _kickSeed * 2f * Mathf.PI;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
    }
}
