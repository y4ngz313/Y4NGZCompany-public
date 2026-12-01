namespace Y4NGZCompany.Escalations.Bundy
{
    internal static class BundyAudioNoiseRules
    {
        internal const float LoudRangeMeters = 18f;
        internal const float DefaultRangeMeters = 8f;

        // Door cues raise no audible noise, so the door saw stays silent to other enemies.
        internal static float NoiseRange(BundyAudioCue cue, bool isVocal)
        {
            switch (cue)
            {
                case BundyAudioCue.DoorKick:
                case BundyAudioCue.DoorBreakaway:
                case BundyAudioCue.DoorLand:
                    return 0f;
                case BundyAudioCue.Throw:
                case BundyAudioCue.ChainsawBasicAttack:
                case BundyAudioCue.ChainsawFinisherDamage:
                case BundyAudioCue.ChainsawRev:
                case BundyAudioCue.ChainsawPullStart:
                case BundyAudioCue.ChainsawWallImpact:
                case BundyAudioCue.PlayerHit:
                    return LoudRangeMeters;
                default:
                    return isVocal ? LoudRangeMeters : DefaultRangeMeters;
            }
        }
    }
}
