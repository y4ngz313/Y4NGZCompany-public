// The editor cannot add components whose script lives in the game's Assembly-CSharp.dll plugin; production
// AddComponent<EnemyAICollisionDetect>() calls (the Security Drone hitbox, #1878) are redirected to this
// no-override subclass, so vanilla's Hit, mainScript and GetComponent<EnemyAICollisionDetect>() lookups are unchanged.
public class FixtureEnemyAICollisionDetect : EnemyAICollisionDetect {}
