// The isolated Unity harness compiles the production site checks unchanged. Only the
// game's facility mask is supplied here; Unity provides the real physics and NavMesh.

public class StartOfRound
{
    public static StartOfRound Instance;
    public int collidersAndRoomMaskAndDefault;
}
