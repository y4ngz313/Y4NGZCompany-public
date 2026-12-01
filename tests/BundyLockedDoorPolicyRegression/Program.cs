using Y4NGZCompany.Escalations.Bundy.AI;
using static TestRun;

class Program
{
    static void Check(bool condition, string label) => Assert(condition, label);

    // Every input defaults to "unlock": the host, a door with a trigger, a goal with no complete path, a
    // route frontier 1 m from the door and 5 m from the goal, no other locked door nearer that frontier,
    // and a far side whose route is partial but ends 3 m from the goal (the next locked door of a chain
    // still carves it). Each row changes only what its rule reads.
    static BundyLockedDoorVerdict Decide(
        bool isServer = true,
        bool hasDoorTrigger = true,
        bool hasGoal = true,
        bool goalPathComplete = false,
        float frontierToDoorMetres = 1f,
        bool isNearestDoorToFrontier = true,
        bool farSideRouteComplete = false,
        float farSideEndToGoalMetres = 3f,
        float frontierToGoalMetres = 5f)
    {
        return BundyLockedDoorPolicy.Decide(
            isServer,
            hasDoorTrigger,
            hasGoal,
            goalPathComplete,
            frontierToDoorMetres,
            isNearestDoorToFrontier,
            farSideRouteComplete,
            farSideEndToGoalMetres,
            frontierToGoalMetres);
    }

    static int Main()
    {
        Check(Decide() == BundyLockedDoorVerdict.Unlock,
            "host, door with a trigger, goal unreachable, frontier 1 m from the door, far side partial but nearer the goal " +
            "(the first door of a locked chain) -> unlock");
        Check(Decide(isServer: false) == BundyLockedDoorVerdict.NotHost,
            "a client never unlocks, even when every other input says unlock");
        Check(Decide(hasDoorTrigger: false) == BundyLockedDoorVerdict.NoTrigger,
            "a door without a doorTrigger is never unlocked (vanilla UnlockDoor would leave it half-unlocked)");
        Check(Decide(hasGoal: false) == BundyLockedDoorVerdict.NoGoal,
            "no goal to route to -> no unlock");
        Check(Decide(goalPathComplete: true) == BundyLockedDoorVerdict.GoalReachable,
            "the goal has a complete path without the door (a locked side door he walks past) -> no unlock");
        Check(Decide(frontierToDoorMetres: 2.5f) == BundyLockedDoorVerdict.Unlock,
            "frontier exactly 2.5 m from the door (Blacksite's DoorFrontierMetres) -> unlock");
        Check(Decide(frontierToDoorMetres: 2.51f) == BundyLockedDoorVerdict.NotTheGate,
            "frontier 2.51 m from the door -> not the route's gate");
        Check(Decide(frontierToDoorMetres: float.NaN) == BundyLockedDoorVerdict.NotTheGate,
            "an unmeasured (NaN) frontier is never a gate");
        Check(Decide(frontierToDoorMetres: float.PositiveInfinity) == BundyLockedDoorVerdict.NotTheGate,
            "an infinite frontier distance is never a gate");
        Check(Decide(frontierToDoorMetres: -0.5f) == BundyLockedDoorVerdict.NotTheGate,
            "a negative frontier distance is never a gate");
        Check(Decide(isServer: false, hasDoorTrigger: false) == BundyLockedDoorVerdict.NotHost,
            "precedence: not the host wins over no doorTrigger");
        Check(Decide(isNearestDoorToFrontier: false) == BundyLockedDoorVerdict.NotNearestDoor,
            "another locked door stands nearer the route's frontier (a side door at a junction) -> that one is the gate, not this");
        Check(Decide(farSideEndToGoalMetres: 7f) == BundyLockedDoorVerdict.FarSideNoRoute,
            "the far side's partial route ends farther from the goal than the frontier (a closet) -> no unlock");
        Check(Decide(farSideEndToGoalMetres: 5f) == BundyLockedDoorVerdict.FarSideNoRoute,
            "the far side's partial route ends exactly as far from the goal as the frontier -> no unlock (Blacksite's Better is strict)");
        Check(Decide(farSideEndToGoalMetres: float.NaN) == BundyLockedDoorVerdict.FarSideNoRoute,
            "no route from the far side at all (NaN end distance) -> no unlock");
        Check(Decide(frontierToGoalMetres: float.NaN) == BundyLockedDoorVerdict.FarSideNoRoute,
            "an unmeasured (NaN) frontier-to-goal distance -> no unlock");
        Check(Decide(frontierToGoalMetres: float.PositiveInfinity) == BundyLockedDoorVerdict.FarSideNoRoute,
            "an infinite frontier-to-goal distance is not a measure: any far side would read nearer -> no unlock");
        Check(Decide(farSideEndToGoalMetres: float.NegativeInfinity) == BundyLockedDoorVerdict.FarSideNoRoute,
            "a negative-infinite far-side distance is not a measure -> no unlock");
        Check(Decide(frontierToDoorMetres: float.NaN, isNearestDoorToFrontier: false) == BundyLockedDoorVerdict.NotTheGate,
            "precedence: no measured frontier wins over the nearest-door rule");
        Check(Decide(isNearestDoorToFrontier: false, farSideEndToGoalMetres: float.NaN) == BundyLockedDoorVerdict.NotNearestDoor,
            "precedence: the nearest-door rule wins over the far-side rule");
        Check(Decide(farSideRouteComplete: true, farSideEndToGoalMetres: float.NaN) == BundyLockedDoorVerdict.Unlock,
            "precedence: a far side that reaches the goal wins whatever the distance comparison reads (Reachable beats PartialFrontier)");

        return Exit("Bundy locked door policy");
    }
}
