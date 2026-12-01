using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.ShipTurretRegression
{
    internal static class VfxProfileChecks
    {
        internal static void SmokeLifetimeIsReadable()
        {
            Check.That(ShipTurretShotVfxProfile.SmokeLifetimeMin >= 1.5f,
                "Smoke must remain visible for at least 1.5 seconds.");
            Check.That(ShipTurretShotVfxProfile.SmokeLifetimeMax <= 2.5f,
                "Smoke must clear within 2.5 seconds.");
            Check.That(ShipTurretShotVfxProfile.SmokeLifetimeMin <= ShipTurretShotVfxProfile.SmokeLifetimeMax,
                "The smoke lifetime range must not be inverted.");
        }

        internal static void SmokeAlphaRisesThenFades()
        {
            float peak = ShipTurretShotVfxProfile.SmokeAlphaPeakTime;
            Check.That(peak > 0f && peak <= 0.1f, "Smoke must reach full opacity in the first tenth of its life.");
            Check.Equal(0f, ShipTurretShotVfxProfile.SmokeAlpha(0f), "Smoke must start transparent.");
            Check.Equal(1f, ShipTurretShotVfxProfile.SmokeAlpha(peak), "Smoke must reach full profile opacity.");
            Check.Equal(0f, ShipTurretShotVfxProfile.SmokeAlpha(1f), "Smoke must end at exactly zero alpha.");
            Check.Equal(0f, ShipTurretShotVfxProfile.SmokeAlpha(-0.1f), "An unstarted puff must be invisible.");
            Check.Equal(0f, ShipTurretShotVfxProfile.SmokeAlpha(1.1f), "An expired puff must stay invisible.");
            float previous = 0f;
            for (int i = 1; i <= 100; i++)
            {
                float alpha = ShipTurretShotVfxProfile.SmokeAlpha(peak * i / 100f);
                Check.That(alpha >= previous && alpha <= 1f, "The initial alpha rise must be monotonic and bounded.");
                previous = alpha;
            }
            previous = 1f;
            for (int i = 1; i <= 100; i++)
            {
                float alpha = ShipTurretShotVfxProfile.SmokeAlpha(peak + (1f - peak) * i / 100f);
                Check.That(alpha <= previous && alpha >= 0f, "Smoke must fade continuously after its peak.");
                previous = alpha;
            }
        }

        internal static void SmokeExpandsThroughItsLife()
        {
            float initial = ShipTurretShotVfxProfile.SmokeSizeMultiplier(0f);
            Check.That(initial > 0f, "Smoke must have a positive birth size.");
            float previous = initial;
            for (int i = 1; i <= 100; i++)
            {
                float size = ShipTurretShotVfxProfile.SmokeSizeMultiplier(i / 100f);
                Check.That(size >= previous, "A dispersing smoke puff must not shrink.");
                previous = size;
            }
            Check.That(previous >= initial * 2f, "Smoke must at least double its birth diameter before expiry.");
            Check.Equal(initial, ShipTurretShotVfxProfile.SmokeSizeMultiplier(-0.1f),
                "Size before birth must clamp to the initial diameter.");
            Check.Equal(previous, ShipTurretShotVfxProfile.SmokeSizeMultiplier(1.1f),
                "Size after expiry must clamp to the final diameter.");
        }

        internal static void DestructionWaitsForEffects()
        {
            Check.That(ShipTurretShotVfxProfile.SmokeDestroyDelay >=
                ShipTurretShotVfxProfile.SmokeEmissionDuration + ShipTurretShotVfxProfile.SmokeLifetimeMax,
                "Destroying the smoke emitter must not truncate its last particle.");
            Check.That(ShipTurretShotVfxProfile.FlashDestroyDelay >=
                ShipTurretShotVfxProfile.FlashEmissionDuration + ShipTurretShotVfxProfile.FlashLifetimeMax,
                "Destroying the flash emitter must not truncate its last particle.");
            Check.That(ShipTurretShotVfxProfile.FlashDestroyDelay >= ShipTurretShotVfxProfile.FlashLightDuration,
                "The flash parent must outlive its child light.");
        }

        internal static void FlashLightIsBrief()
        {
            Check.That(ShipTurretShotVfxProfile.FlashLightDuration > 0f &&
                ShipTurretShotVfxProfile.FlashLightDuration <= 0.1f,
                "The muzzle light must illuminate for at most a tenth of a second.");
            Check.That(ShipTurretShotVfxProfile.FlashLightDuration < ShipTurretShotVfxProfile.SmokeLifetimeMin,
                "Smoke must outlast the muzzle light.");
        }

        internal static void ShaderResolverPrefersHdrp()
        {
            Check.Equal("HDRP/Unlit", ShipTurretShotVfxProfile.Resolve(_ => true),
                "HDRP must win when every candidate is available.");
        }

        internal static void ShaderResolverUsesAvailableFallback()
        {
            Check.Equal("Sprites/Default",
                ShipTurretShotVfxProfile.Resolve(name => name == "Sprites/Default" || name == "Standard"),
                "The always-included transparent fallback must beat Standard when HDRP is unavailable.");
            Check.Equal("Legacy Shaders/Particles/Alpha Blended",
                ShipTurretShotVfxProfile.Resolve(name => name == "Legacy Shaders/Particles/Alpha Blended" || name == "Standard"),
                "The inventoried particle shader must beat the opaque-default last resort.");
            Check.Equal("Unlit/Transparent",
                ShipTurretShotVfxProfile.Resolve(name => name == "Unlit/Transparent" || name == "Standard"),
                "A later transparent candidate must still win when earlier candidates are missing.");
            Check.Equal("Standard", ShipTurretShotVfxProfile.Resolve(name => name == "Standard"),
                "The final material fallback must remain reachable.");
        }

        internal static void ShaderResolverHandlesMissingShaders()
        {
            Check.Equal<string>(null, ShipTurretShotVfxProfile.Resolve(_ => false),
                "No available shader must produce no material, not an invented shader name.");
        }
    }
}
