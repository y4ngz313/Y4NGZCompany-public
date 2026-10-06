// Substitute for production AddComponent<InteractTrigger>() (the editor cannot add Assembly-CSharp plugin
// scripts). Its vanilla per-frame lifecycle needs a local player and HUD, so the fixture skips it.
public class FixtureInteractTrigger : InteractTrigger {}
