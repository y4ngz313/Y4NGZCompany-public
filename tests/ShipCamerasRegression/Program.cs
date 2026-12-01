using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.ShipCameras;

internal static class Program
{
    private const string CctvGuid = "com.y4ngz.company.lethalcctv";
    private static string _row;
    private static readonly (string Id, string Name, Action Run)[] Rows =
    {
        ("S7b-R1", "MissingCctvHidesAndRefusesPurchase", MissingCctvHidesAndRefusesPurchase),
        ("S7b-R2", "InstalledCctvOffersSinglePurchase", InstalledCctvOffersSinglePurchase),
        ("S7b-R3", "BuildsAllPropsBeforeRegistering", BuildsAllPropsBeforeRegistering),
        ("S7b-R4", "UnregistersAllFeedsBeforeDestroying", UnregistersAllFeedsBeforeDestroying),
        ("S7b-R5", "FreshClientHasNoLocalCameras", FreshClientHasNoLocalCameras),
        ("S7b-R6", "ReparentRemovesOldRigBeforeBuilding", ReparentRemovesOldRigBeforeBuilding),
        ("S7b-R7", "NullParentRemovesOwnedRig", NullParentRemovesOwnedRig),
        ("S7b-R8", "UnheldFeedsAreNeverUnregistered", UnheldFeedsAreNeverUnregistered),
        ("S7b-R9", "UnavailablePrefabIsNotRetried", UnavailablePrefabIsNotRetried),
        ("S7b-R10", "HostEnabledControlsEffectiveLevel", HostEnabledControlsEffectiveLevel),
    };

    private static int Main(string[] args)
    {
        string selected = null;
        if (args.Length == 2 && args[0] == "--row") selected = args[1];
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: ShipCamerasRegression [--row NAME_OR_ID]");
            return 2;
        }

        int ran = 0, failed = 0;
        foreach ((string id, string name, Action run) in Rows)
        {
            if (selected != null && selected != id && selected != name) continue;
            _row = id;
            ran++;
            try
            {
                run();
                Console.WriteLine($"PASS: [{id}] {name}");
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine($"FAIL: [{id}] {name}: {error.Message}");
            }
        }
        if (ran == 0)
        {
            Console.Error.WriteLine("Unknown ship cameras row: " + selected);
            return 2;
        }
        Console.WriteLine($"ShipCamerasRegression: {ran - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void MissingCctvHidesAndRefusesPurchase()
    {
        // Exercise the shipped catalogue: changing its required GUID must fail this row.
        using (RefitModPresence.OverrideForTests(guid => guid != CctvGuid))
        {
            ShipUpgradeDefinition definition = Cameras();
            Check(!Offers().Any(offer => offer.Id == ShipUpgradeId.ShipCameras), "absent CCTV must hide the offer");
            Check(Purchase(definition, 0, 1) == ShipUpgradePurchaseResult.ModNotInstalled, "absent CCTV must refuse the purchase");
            Check(definition.MissingModText == "REQUIRES LETHALCCTV MOD.", "missing-mod refusal must name LethalCCTV");
        }
    }

    private static void InstalledCctvOffersSinglePurchase()
    {
        using (RefitModPresence.OverrideForTests(guid => guid == CctvGuid))
        {
            ShipUpgradeDefinition definition = Cameras();
            RefitOffer[] offers = Offers().Where(offer => offer.Id == ShipUpgradeId.ShipCameras).ToArray();
            Check(offers.Length == 1 && offers[0].Price == 300, "installed CCTV must offer cameras for 300 credits");
            Check(Purchase(definition, 0, 1) == ShipUpgradePurchaseResult.Success, "level 0 to 1 purchase must succeed");
            Check(Purchase(definition, 1, 2) == ShipUpgradePurchaseResult.NotAvailable, "a second camera level must not be sold");
        }
    }

    private static void BuildsAllPropsBeforeRegistering()
    {
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        var parent = new Parent("A");
        rig.Apply(1, parent);
        Events(scene, BuildEvents("A"));
        scene.Events.Clear();
        rig.Apply(1, parent);
        Events(scene);
    }

    private static void UnregistersAllFeedsBeforeDestroying()
    {
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        var parent = new Parent("A");
        rig.Apply(1, parent);
        scene.Events.Clear();
        rig.Apply(0, parent);
        Events(scene, RemoveEvents("A"));
        scene.Events.Clear();
        rig.Apply(0, parent);
        Events(scene);
    }

    private static void FreshClientHasNoLocalCameras()
    {
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        rig.Apply(0, new Parent("client"));
        rig.Apply(0, null);
        Events(scene);
    }

    private static void ReparentRemovesOldRigBeforeBuilding()
    {
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        rig.Apply(1, new Parent("A"));
        scene.Events.Clear();
        rig.Apply(1, new Parent("B"));
        Events(scene, RemoveEvents("A").Concat(BuildEvents("B")).ToArray());
    }

    private static void NullParentRemovesOwnedRig()
    {
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        rig.Apply(1, new Parent("A"));
        scene.Events.Clear();
        rig.Apply(1, null);
        Events(scene, RemoveEvents("A"));
    }

    private static void UnheldFeedsAreNeverUnregistered()
    {
        var scene = new RecordingScene { RegisteredMask = 0 };
        var rig = new ShipCameraRig(scene);
        var parent = new Parent("A");
        rig.Apply(1, parent);
        Events(scene, BuildEvents("A"));
        scene.Events.Clear();
        rig.Apply(0, parent);
        Events(scene, "destroy:A:0", "destroy:A:1", "destroy:A:2", "destroy:A:3");

        // Mixed outcomes must preserve per-root ownership, not an all-or-none flag.
        scene.RegisteredMask = 5;
        rig.Apply(1, parent);
        scene.Events.Clear();
        rig.Apply(0, parent);
        Events(scene, "unregister:A:0", "unregister:A:2", "destroy:A:0", "destroy:A:1", "destroy:A:2", "destroy:A:3");
    }

    private static void UnavailablePrefabIsNotRetried()
    {
        var scene = new RecordingScene { CreateFailsAt = 0 };
        var rig = new ShipCameraRig(scene);
        var parent = new Parent("A");
        rig.Apply(1, parent);
        Events(scene, "create:A:0");
        scene.Events.Clear();
        scene.CreateFailsAt = -1;
        rig.Apply(1, parent);
        rig.Apply(0, parent);
        rig.Apply(1, new Parent("B"));
        Events(scene);

        // A later failed instance must not strand the earlier props or register a partial rig.
        var partialScene = new RecordingScene { CreateFailsAt = 2 };
        var partialRig = new ShipCameraRig(partialScene);
        partialRig.Apply(1, parent);
        Events(partialScene, "create:A:0", "create:A:1", "create:A:2", "destroy:A:0", "destroy:A:1");
        partialScene.Events.Clear();
        partialRig.Apply(1, parent);
        partialRig.Apply(0, parent);
        Events(partialScene);
    }

    private static void HostEnabledControlsEffectiveLevel()
    {
        Check(ShipCameraRig.EffectiveLevel(int.MinValue, true) == 0, "negative levels must clamp to zero");
        Check(ShipCameraRig.EffectiveLevel(int.MaxValue, true) == 1, "enabled levels must clamp to one");
        var scene = new RecordingScene();
        var rig = new ShipCameraRig(scene);
        var parent = new Parent("client");
        rig.Apply(ShipCameraRig.EffectiveLevel(1, false), parent);
        Events(scene);
        rig.Apply(ShipCameraRig.EffectiveLevel(1, true), parent);
        Events(scene, BuildEvents("client"));
        scene.Events.Clear();
        rig.Apply(ShipCameraRig.EffectiveLevel(1, false), parent);
        Events(scene, RemoveEvents("client"));
    }

    private static ShipUpgradeDefinition Cameras()
    {
        Check(ShipUpgradeCatalog.TryGet(ShipUpgradeId.ShipCameras, out ShipUpgradeDefinition definition), "shipped camera catalogue entry must exist");
        return definition;
    }

    private static IReadOnlyList<RefitOffer> Offers()
    {
        return RefitPurchaseRules.BuildOffers(
            id => ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition definition) && definition.DefaultEnabled,
            RefitModPresence.IsRequiredModPresent,
            id => ShipUpgradeCatalog.TryGet(id, out ShipUpgradeDefinition definition) ? definition.DefaultPrice : 0);
    }

    private static ShipUpgradePurchaseResult Purchase(ShipUpgradeDefinition definition, int currentLevel, int requestedLevel)
    {
        var context = new RefitPurchaseContext(definition.Id, definition.DefaultEnabled, true, true,
            RefitModPresence.IsRequiredModPresent(definition.Id), currentLevel, requestedLevel, true, definition.DefaultPrice, 300);
        return RefitPurchaseRules.Evaluate(in context);
    }

    private static string[] BuildEvents(string parent)
    {
        return new[]
        {
            $"create:{parent}:0", $"create:{parent}:1", $"create:{parent}:2", $"create:{parent}:3",
            $"register:{parent}:0:SHIP DOOR", $"register:{parent}:1:SHIP REAR",
            $"register:{parent}:2:SHIP LEFT", $"register:{parent}:3:SHIP RIGHT",
        };
    }

    private static string[] RemoveEvents(string parent)
    {
        return new[]
        {
            $"unregister:{parent}:0", $"unregister:{parent}:1", $"unregister:{parent}:2", $"unregister:{parent}:3",
            $"destroy:{parent}:0", $"destroy:{parent}:1", $"destroy:{parent}:2", $"destroy:{parent}:3",
        };
    }

    private static void Events(RecordingScene scene, params string[] expected)
    {
        Check(scene.Events.SequenceEqual(expected), "scene ordering: expected [" + string.Join(", ", expected)
            + "], actual [" + string.Join(", ", scene.Events) + "]");
    }

    private static void Check(bool condition, string message) => Checks.Check(condition, $"[{_row}] {message}");

    private sealed class Parent
    {
        internal readonly string Name;
        internal Parent(string name) { Name = name; }
    }

    private sealed class Prop
    {
        internal readonly Parent Parent;
        internal readonly int MountIndex;
        internal Prop(Parent parent, int mountIndex) { Parent = parent; MountIndex = mountIndex; }
        public override string ToString() { return Parent.Name + ":" + MountIndex; }
    }

    private sealed class RecordingScene : IShipCameraScene
    {
        internal readonly List<string> Events = new List<string>();
        internal int RegisteredMask = 15;
        internal int CreateFailsAt = -1;

        public object CreateProp(object parent, int mountIndex)
        {
            var root = (Parent)parent;
            Events.Add($"create:{root.Name}:{mountIndex}");
            return mountIndex == CreateFailsAt ? null : new Prop(root, mountIndex);
        }

        public bool Register(object prop, string label)
        {
            Events.Add("register:" + prop + ":" + label);
            return (RegisteredMask & (1 << ((Prop)prop).MountIndex)) != 0;
        }

        public void Unregister(object prop) { Events.Add("unregister:" + prop); }
        public void Destroy(object prop) { Events.Add("destroy:" + prop); }
    }
}
