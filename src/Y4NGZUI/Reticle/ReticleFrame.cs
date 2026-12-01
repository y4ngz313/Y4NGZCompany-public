namespace Y4NGZUI
{
    /// <summary>
    /// What the combat reticle would draw this frame, handed to a theme drawer that draws it instead
    /// (<see cref="IReticleThemeDrawer"/>). Segments are in reticle units (y up, rotations counterclockwise):
    /// [0 .. WeaponCount) the weapon's, then [WeaponCount .. WeaponCount + TargetCount) the target cue's, then
    /// [WeaponCount + TargetCount .. + MarkCount) the always-on centre mark's, drawn only with neither of the others.
    /// The array is the reticle's own buffer: read it inside the call, never keep it. Engine-free.
    /// </summary>
    internal readonly struct ReticleFrame
    {
        /// <summary>The reticle's segment buffer, valid only during the call it arrives in.</summary>
        internal readonly ReticleSegment[] Segments;

        /// <summary>The weapon's family; its segments are [0 .. WeaponCount).</summary>
        internal readonly ReticleShape WeaponShape;

        internal readonly int WeaponCount;

        /// <summary>The target cue's shape; its segments are [WeaponCount .. WeaponCount + TargetCount).</summary>
        internal readonly ReticleShape TargetShape;

        internal readonly int TargetCount;

        /// <summary>The weapon's alpha over its settled alpha: 1 settled, above 1 during a fire pulse, below while it fades.</summary>
        internal readonly float WeaponShare;

        /// <summary>The cue's alpha over its settled alpha (active or disabled): 1 settled, below while it fades.</summary>
        internal readonly float TargetShare;

        /// <summary>The weapon's inner radius in units, fire and hit pulses and an open stream included; meaningful only with weapon segments.</summary>
        internal readonly float WeaponRadius;

        /// <summary>
        /// The weapon's inner radius in units at rest: the provider's or the family's fixed radius, none of the fire
        /// feedback (fire pulse, hit pulse, open stream) added; meaningful only with weapon segments.
        /// </summary>
        internal readonly float RestRadius;

        /// <summary>The hit marker's strength, 1 at the hit and 0 once it is over.</summary>
        internal readonly float HitStrength;

        /// <summary>The hit marker's scale about the centre: 0.9 at the hit, growing to 1.34.</summary>
        internal readonly float HitScale;

        /// <summary>The reticle root's turret focus fade, 1 unfaded.</summary>
        internal readonly float Fade;

        /// <summary>The always-on centre mark's segment count; its segments follow the cue's.</summary>
        internal readonly int MarkCount;

        internal ReticleFrame(ReticleSegment[] segments, ReticleShape weaponShape, int weaponCount, ReticleShape targetShape,
            int targetCount, float weaponShare, float targetShare, float weaponRadius, float restRadius, float hitStrength,
            float hitScale, float fade, int markCount = 0)
        {
            Segments = segments;
            WeaponShape = weaponShape;
            WeaponCount = weaponCount;
            TargetShape = targetShape;
            TargetCount = targetCount;
            WeaponShare = weaponShare;
            TargetShare = targetShare;
            WeaponRadius = weaponRadius;
            RestRadius = restRadius;
            HitStrength = hitStrength;
            HitScale = hitScale;
            Fade = fade;
            MarkCount = markCount;
        }

        /// <summary>True while the cue is the disabled interactable's.</summary>
        internal bool TargetDisabled => TargetShape == ReticleShape.DisabledInteractable;
    }

    /// <summary>
    /// A ControlTips theme that draws the combat reticle itself (<see cref="IReticleThemeHost.SetThemeDrawer"/>). While
    /// it is set the reticle computes everything as before but draws none of its own bars; it hands every frame it
    /// would draw to <see cref="DrawReticle"/> and calls <see cref="ClearReticle"/> whenever it stops showing.
    /// </summary>
    internal interface IReticleThemeDrawer
    {
        void DrawReticle(in ReticleFrame frame);

        void ClearReticle();
    }
}
