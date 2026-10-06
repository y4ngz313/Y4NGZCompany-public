// Models a mod item that bypasses vanilla Start while retaining the real NetworkBehaviour base.
public sealed class RegistryFixtureItem : GrabbableObject
{
    public override void Start() { }
    public override void Update() { }
}
