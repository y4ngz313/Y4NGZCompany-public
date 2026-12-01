using System;
using System.Collections.Generic;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.DoorCapacitor;
using static Checks;

// #1760 W13-S4: the Door Capacitor effect, driven through the production refit lifecycle the
// way ShipCommandController runs it, against a stand-in scene door. Rows call
// DoorCapacitorDoor.Adopt exactly as the HangarShipDoor.Start postfix does.
internal static class Program
{
    private const float DoorPower = 0.4f;

    private static readonly (string Name, Action Run)[] Rows =
    {
        ("LevelZeroKeepsCapturedBase", LevelZeroKeepsCapturedBase),
        ("LevelsScaleBaseWithoutCompounding", LevelsScaleBaseWithoutCompounding),
        ("ZeroAndHostOfferRestoreBase", ZeroAndHostOfferRestoreBase),
        ("ReplacedDoorTakesCurrentLevel", ReplacedDoorTakesCurrentLevel),
        ("ClientFollowsReplicatedLevel", ClientFollowsReplicatedLevel),
        ("TeardownRestoresBaseAndForgetsDoor", TeardownRestoresBaseAndForgetsDoor),
        ("ZeroOnlyTeardownForgetsDoor", ZeroOnlyTeardownForgetsDoor),
    };

    private static int Main(string[] args)
    {
        string selected = null;
        if (args.Length == 2 && args[0] == "--row") selected = args[1];
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: DoorCapacitorRegression [--row NAME]");
            return 2;
        }

        int ran = 0, failed = 0;
        foreach ((string name, Action run) in Rows)
        {
            if (selected != null && !string.Equals(selected, name, StringComparison.Ordinal)) continue;
            ran++;
            try
            {
                run();
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine("FAIL: " + name + ": " + error.Message);
            }
        }
        if (ran == 0)
        {
            Console.Error.WriteLine("Unknown door capacitor row: " + selected);
            return 2;
        }
        Console.WriteLine($"DoorCapacitorRegression: {ran - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void LevelZeroKeepsCapturedBase()
    {
        const string row = "[1760-W13S4-D1]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor door = NewSceneDoor(17f);

        world.Pass();
        Duration(17f, door, row + " level 0 must leave the door at its own captured base, not a fixed 20.");
        DoorCapacitorDoor.Adopt(door);
        Duration(17f, door, row + " adopting the door at level 0 must keep its captured base.");
        world.Pass();
        Duration(17f, door, row + " a repeated level-0 pass must keep the captured base.");
        Power(door, row);
        world.NoWarnings(row);
    }

    private static void LevelsScaleBaseWithoutCompounding()
    {
        const string row = "[1760-W13S4-D2]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor door = NewSceneDoor(17f);
        float[] expected = { 25.5f, 34f, 42.5f };

        for (int level = 1; level <= 3; level++)
        {
            world.SetLevel(level);
            Duration(expected[level - 1], door, row + $" level {level} must hold the doors {DoorCapacitorRules.DurationMultiplier(level)}x the base.");
            world.Pass();
            Duration(expected[level - 1], door, row + $" applying level {level} twice must not compound the multiplier.");
        }

        DoorCapacitorDoor.Adopt(door);
        Duration(42.5f, door, row + " adopting the tracked door again must not recapture the scaled value as its base.");
        Power(door, row);
        world.NoWarnings(row);
    }

    private static void ZeroAndHostOfferRestoreBase()
    {
        const string row = "[1760-W13S4-D3]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor door = NewSceneDoor(17f);

        world.SetLevel(3);
        Duration(42.5f, door, row + " level 3 must hold the doors 2.5x the base.");
        world.SetLevel(0);
        Duration(17f, door, row + " returning to level 0 must restore the base exactly.");

        world.SetLevel(3);
        world.Offered = false;
        world.Pass();
        Duration(17f, door, row + " an owned level 3 the host no longer offers must run at the base.");
        Require(world.Ledger.LevelOf(ShipUpgradeId.DoorCapacitor) == 3, row + " a disabled offer must keep the owned level in the ledger.");

        world.Offered = true;
        world.Pass();
        Duration(42.5f, door, row + " re-enabling the offer must return the owned level's 2.5x.");
        Power(door, row);
        world.NoWarnings(row);
    }

    private static void ReplacedDoorTakesCurrentLevel()
    {
        const string row = "[1760-W13S4-D4]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor doorA = NewSceneDoor(20f);
        world.SetLevel(2);
        Duration(40f, doorA, row + " level 2 must hold door A at 2x its base.");

        HangarShipDoor doorB = NewSceneDoor(24f);
        Require(doorA == null, row + " door A must read as destroyed once replaced.");
        DoorCapacitorDoor.Adopt(doorB);
        Duration(48f, doorB, row + " a new door adopted at Start must take the current level from its own base with no ledger change.");
        Duration(40f, doorA, row + " a destroyed door must not be written when its replacement is adopted.");
        DoorCapacitorDoor.Adopt(doorB);
        Duration(48f, doorB, row + " adopting the same door again must not compound.");
        world.SetLevel(0);
        Duration(24f, doorB, row + " level 0 must restore the adopted door's own base.");
        Duration(40f, doorA, row + " a destroyed door must not be written by a later pass.");
        Power(doorA, row);
        Power(doorB, row);
        world.NoWarnings(row);

        var next = new DoorWorld(isHost: true);
        HangarShipDoor doorA2 = NewSceneDoor(20f);
        next.SetLevel(2);
        Duration(40f, doorA2, row + " level 2 must hold the second door A at 2x its base.");
        HangarShipDoor doorC = NewSceneDoor(22f);
        next.Pass();
        Duration(44f, doorC, row + " the next pass must find a door that replaced a destroyed one without being adopted.");
        Duration(40f, doorA2, row + " the destroyed door must keep its last value.");
        Power(doorA2, row);
        Power(doorC, row);
        next.NoWarnings(row);
    }

    private static void ClientFollowsReplicatedLevel()
    {
        const string row = "[1760-W13S4-D5]";
        // The previous session left level 3 on its door; the scene then unloaded it.
        var previous = new DoorWorld(isHost: true);
        HangarShipDoor oldDoor = NewSceneDoor(20f);
        previous.SetLevel(3);
        Duration(50f, oldDoor, row + " the previous session's door must run at level 3.");
        oldDoor.Destroyed = true;
        UnityEngine.Object.SceneObject = null;

        // Same module, next session: the client has no host offers until its first snapshot.
        var client = new DoorWorld(isHost: false, newModule: false) { Offered = false };
        client.Lifecycle.ClearLedger();
        HangarShipDoor door = NewSceneDoor(20f);
        DoorCapacitorDoor.Adopt(door);
        Duration(20f, door, row + " a client door starting before the host snapshot must stay at base after the Awake zero pass.");

        client.Offered = true;
        client.Ledger.ReplaceWith(new[] { new RefitLevel(ShipUpgradeId.DoorCapacitor, 1) });
        client.Pass();
        Duration(30f, door, row + " the host's replicated level 1 must hold the client's door 1.5x its base.");

        client.Offered = false;
        client.Lifecycle.ClearLedger();
        Duration(20f, door, row + " disconnect must restore the client's door to its base.");
        Duration(50f, oldDoor, row + " the previous session's destroyed door must not be written.");
        Power(door, row);
        Power(oldDoor, row);
        client.NoWarnings(row);
    }

    private static void TeardownRestoresBaseAndForgetsDoor()
    {
        const string row = "[1760-W13S4-D6]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor door = NewSceneDoor(20f);

        world.SetLevel(2);
        Duration(40f, door, row + " level 2 must hold the door at 2x its base.");
        world.Pass();
        Require(ShipLayoutBootstrap.Registrations.Count == 1, row + " the effect must register its teardown exactly once, however many passes run.");

        var errors = new List<string>();
        int released = ShipLayoutBootstrap.Registrations.ReleaseAll((name, error) => errors.Add(name + ": " + error.Message));
        Require(released == 1 && errors.Count == 0, row + " the module teardown must run the effect's release cleanly: " + string.Join(" | ", errors));
        Duration(20f, door, row + " teardown must restore the live door to its captured base.");
        Power(door, row);

        // The torn-down door stays alive with a value of its own; a new door is the scene's.
        door.doorPowerDuration = 21f;
        var newDoor = new HangarShipDoor { doorPower = DoorPower, doorPowerDuration = 26f };
        UnityEngine.Object.SceneObject = newDoor;
        world.SetLevel(0);
        Duration(26f, newDoor, row + " a level-0 pass after teardown must keep a new door at its base.");
        Duration(21f, door, row + " a level-0 pass after teardown must not touch the forgotten door.");
        world.SetLevel(1);
        Duration(39f, newDoor, row + " after teardown the tracker must follow the new door's own base.");
        Duration(21f, door, row + " after teardown the forgotten door must never be written again.");
        Power(newDoor, row);
        world.NoWarnings(row);
    }

    private static void ZeroOnlyTeardownForgetsDoor()
    {
        const string row = "[1760-W13S4-D7]";
        var world = new DoorWorld(isHost: true);
        HangarShipDoor door = NewSceneDoor(20f);

        // A session that never owns the upgrade still tracks the door it adopted.
        world.Pass();
        DoorCapacitorDoor.Adopt(door);
        world.Pass();
        Duration(20f, door, row + " a level-0 session must leave the adopted door at its base.");

        var errors = new List<string>();
        int released = ShipLayoutBootstrap.Registrations.ReleaseAll((name, error) => errors.Add(name + ": " + error.Message));
        Require(released == 1 && errors.Count == 0, row + " the module teardown must run the effect's release in a level-0 session too: " + string.Join(" | ", errors));
        Duration(20f, door, row + " teardown must leave the level-0 door at its base.");

        door.doorPowerDuration = 21f;
        var newDoor = new HangarShipDoor { doorPower = DoorPower, doorPowerDuration = 26f };
        UnityEngine.Object.SceneObject = newDoor;
        world.Pass();
        Duration(26f, newDoor, row + " a level-0 pass after teardown must keep a new door at its base.");
        Duration(21f, door, row + " a level-0 pass after teardown must not touch the door a zero-only session tracked.");
        world.SetLevel(1);
        Duration(39f, newDoor, row + " after teardown the tracker must follow the new door's own base.");
        Duration(21f, door, row + " after teardown the zero-only session's door must never be written again.");
        Power(door, row);
        Power(newDoor, row);
        world.NoWarnings(row);
    }

    // The tracker is static, so every scenario uses fresh instances: the current scene door is
    // destroyed and replaced by one with the given serialized base.
    private static HangarShipDoor NewSceneDoor(float baseDuration)
    {
        if (UnityEngine.Object.SceneObject is HangarShipDoor current)
            current.Destroyed = true;
        var door = new HangarShipDoor { doorPower = DoorPower, doorPowerDuration = baseDuration };
        UnityEngine.Object.SceneObject = door;
        return door;
    }

    private static void Duration(float expected, HangarShipDoor door, string rule)
    {
        if (door.doorPowerDuration != expected)
            throw new InvalidOperationException($"{rule} Expected {expected}, got {door.doorPowerDuration}.");
    }

    // The capacitor changes how fast the charge drains, never the charge itself.
    private static void Power(HangarShipDoor door, string row)
    {
        if (door.doorPower != DoorPower)
            throw new InvalidOperationException($"{row} doorPower must stay untouched. Expected {DoorPower}, got {door.doorPower}.");
    }

    // One machine's ledger and effect lifecycle, as ShipCommandController wires them.
    private sealed class DoorWorld
    {
        internal readonly RefitLedger Ledger = new RefitLedger();
        internal readonly RefitEffectLifecycle Lifecycle;
        internal bool Offered = true;
        private readonly List<string> _warnings = new List<string>();

        // newModule: a fresh plugin load, as FuelWorld starts one; releases the previous module's
        // teardowns and registers the effect again. false: the same module's next session.
        internal DoorWorld(bool isHost, bool newModule = true)
        {
            RefitEffects.WarningSink = _warnings.Add;
            if (newModule)
            {
                ShipLayoutBootstrap.Registrations.ReleaseAll();
                RefitEffects.Clear();
                int registered = RefitEffects.RegisterFromAssembly(typeof(DoorCapacitorEffect).Assembly);
                Require(registered == 1, $"The assembly scan must register the door capacitor effect alone, registered {registered}.");
            }
            Lifecycle = new RefitEffectLifecycle(Ledger,
                id => Offered && id == ShipUpgradeId.DoorCapacitor,
                () => new RefitEffectContext(isHost, null, null, ShipLayoutType.Vanilla));
        }

        internal void SetLevel(int level)
        {
            Ledger.SetLevel(ShipUpgradeId.DoorCapacitor, level);
            Require(Ledger.LevelOf(ShipUpgradeId.DoorCapacitor) == level, $"The ledger must accept door capacitor level {level}.");
            Pass();
        }

        internal void Pass() => Lifecycle.AfterLedgerChange(null);

        internal void NoWarnings(string row)
        {
            Require(_warnings.Count == 0, row + " the effect must not fail: " + string.Join(" | ", _warnings));
        }
    }
}
