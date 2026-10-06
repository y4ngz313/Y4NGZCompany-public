// Unity's editor cannot AddComponent the shipped Assembly-CSharp MonoBehaviour directly.
// As in BlacksiteLandingCombatChecks, retain the real base type and all its behavior.
public sealed class FixtureScanNode : ScanNodeProperties
{
}
