using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// #987 / #1219 A1: the ship's occupancy probes, driven on a real BlacksiteShipController. Ported
// from the Probes section of RendezvousDepartureChecks.cs, which #1219 A1 deleted with the policy
// rows it also carried (they tested the deleted BlacksiteRendezvousPolicy). The probes themselves are
// live production code:
//   - DoorwayOccupied(), the door button's doorway box, which respects every body;
//   - LiftOffBodies(center, half, ref member), the lift-off veto's body fold over the same box, with
//     the shared growing buffer and its 256-slot cap against the ship's own colliders;
//   - LadderHold(ref member), the lift-off's bounded hover ladder column, read through its body terms;
//   - PlayerAboardShip, the hover station rule's PlayerAboard veto.
//
// The defect #987 reproduced (2026-09-12 Experimentation, Whistleblower, hover deployment): the
// ship hovered for the whole 424 s raid with the departure rule satisfied from t=111.4, and the
// two un-logged physics probes answered "occupied":
//   - Occupied() queried every layer into a 32-slot buffer and returned TRUE on saturation,
//     before filtering the ship's own child colliders. Both boxes sit ON the hull, so the
//     verdict was a function of the ship's own collider count.
//   - The hover ladder column was |top.y - mount.y| * .5 + 1 half-height, a formula written for a
//     six-metre ground ladder. On a fourteen-metre rappel that is a sixteen-metre shaft from a
//     metre over the moon floor up through the ship's bow and out of the top.
//
// #1293 R2 rows: the lift-off veto holds only on terms that end on their own event. An enemy in the
// doorway holds the door button but not the lift-off; a living, controlled player holds both, while a
// dead or uncontrolled one holds only the door; a Blacksite member holds only the door (the departure
// verdict is reached only once every unboarded member is stranded). The cart and rope terms are the
// headless fold's rows (BlacksiteLiftOffHolds.Of/Rope, BlacksiteLivenessChecks R2 A1d).
// The soldier is the production BlacksiteSoldierAI component, added disabled to a bare GameObject
// exactly as NativeChecks' Elevator and Transport groups add theirs: the probe reads only
// GetComponentInParent, so no Start, spawn or director is needed.
public static class BlacksiteDepartureProbeChecks
{
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }

    // Unspawned probe bodies have no session services or netcode registration to initialise/tear down.
    private static bool SkipSceneLifecycle() => false;

    public static void Run(Assembly assembly)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var columnType = assembly.GetType(ns + "BlacksiteWorldLadderColumn", true);
        var gearType = assembly.GetType(ns + "BlacksiteLandingGearPolicy", true);
        var boardingType = assembly.GetType(ns + "BlacksiteBoardingGeometry", true);
        var holdType = assembly.GetType(ns + "BlacksiteLiftOffHold", true);
        float body = (float)AccessTools.Field(columnType, "BodyColumnMetres").GetValue(null);
        float dropZ = (float)AccessTools.Field(gearType, "DropZ").GetValue(null);
        var lipStep = (Vector3)AccessTools.Field(boardingType, "LipStep").GetValue(null);
        // The body terms; the rope's other terms (the ship FIFO, RappelUsedByPlayer, the cable) are
        // not what these rows measure.
        int bodyHolds = Convert.ToInt32(Enum.Parse(holdType, "Player")) | Convert.ToInt32(Enum.Parse(holdType, "Cart"));
        var doorwayProbe = AccessTools.Method(shipType, "DoorwayOccupied");
        var ladderProbe = AccessTools.Method(shipType, "LadderHold", Type.EmptyTypes);
        var liftOffProbe = AccessTools.Method(shipType, "LiftOffBodies", new[] { typeof(Vector3), typeof(Vector3) });
        var doorwayCenter = AccessTools.PropertyGetter(shipType, "DoorwayProbeCenter");
        var doorwayHalfField = AccessTools.Field(shipType, "DoorwayProbeHalf");
        Check(doorwayProbe != null && ladderProbe != null && liftOffProbe != null && doorwayCenter != null && doorwayHalfField != null,
            "#987: the doorway, ladder and lift-off occupancy probes are reachable from the fixture");
        var doorwayHalf = (Vector3)doorwayHalfField.GetValue(null);

        var harmony = new Harmony("y4ngz.blacksite.departure.probes");
        var owned = new List<GameObject>();
        var savedRound = StartOfRound.Instance;
        void SetRound(StartOfRound value)
        {
            var setter = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
            if (setter != null) setter.Invoke(null, new object[] { value });
            else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, value);
        }
        GameObject Make(string name, Vector3 position, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(.3f, .3f, .3f);
            if (parent == null) owned.Add(go);
            return go;
        }
        try
        {
            harmony.Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteDepartureProbeChecks), nameof(SkipSceneLifecycle)));
            // Only scene/session startup is replaced. The shipped occupancy probes, physics
            // queries and player eligibility facts below remain the behaviour under test.
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetcodeStuff.PlayerControllerB) })
            foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
            {
                var method = AccessTools.Method(type, name);
                if (method != null) harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(BlacksiteDepartureProbeChecks), nameof(SkipSceneLifecycle)));
            }
            var root = new GameObject("BlacksiteDepartureProbeShip"); owned.Add(root);
            // Twenty metres up and two kilometres out, so the hover drop lands on empty space and
            // nothing else in the fixture scene can be inside any of the boxes.
            root.transform.SetPositionAndRotation(new Vector3(2000f, 20f, 2000f), Quaternion.identity);
            var ship = root.AddComponent(shipType);

            // The replicated landing gear, written straight into the NetworkVariable backing field:
            // the fixture ship is never spawned, so the ordinary setter has no serializer to run.
            void Replicate(string field, object value)
            {
                var variable = AccessTools.Field(shipType, field).GetValue(ship);
                var backing = variable.GetType()
                    .GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .Where(f => f.FieldType == value.GetType())
                    .OrderBy(f => f.Name.Contains("Internal") ? 0 : 1).FirstOrDefault();
                Check(backing != null, "#987: the fixture can write the ship's replicated " + field);
                backing.SetValue(variable, value);
            }
            float drop = 13.97f;   // the 2026-09-12 run's measured rappel height
            Replicate("_hoverDeployment", true);
            Replicate("_dropLandingLocal", new Vector3(0f, -drop, dropZ));
            Replicate("_ladderMountLocal", new Vector3(0f, -drop, dropZ));
            Replicate("_ladderTopLocal", lipStep);
            Check((bool)AccessTools.PropertyGetter(shipType, "IsHovering").Invoke(ship, null)
                    && (bool)AccessTools.PropertyGetter(shipType, "HasLadder").Invoke(ship, null),
                "#987: the fixture ship reads back as a hover deployment with a rappel column");
            var mount = (Vector3)AccessTools.PropertyGetter(shipType, "LadderMountPosition").Invoke(ship, null);
            var top = (Vector3)AccessTools.PropertyGetter(shipType, "LadderTopPosition").Invoke(ship, null);
            Check(Mathf.Abs((top.y - mount.y) - drop) < .01f,
                $"#987: the fixture column is the run's {drop:0.00} m rappel, measured {top.y - mount.y:0.00} m");

            bool Doorway() => (bool)doorwayProbe.Invoke(ship, null);
            // The lift-off's doorway veto: the same box, folded by BlacksiteLiftOffHolds.Of.
            bool LiftOffDoorway()
                => Convert.ToInt32(liftOffProbe.Invoke(ship, new object[] { (Vector3)doorwayCenter.Invoke(ship, null), doorwayHalf })) != 0;
            // The bounded column's body terms.
            bool Ladder() => (Convert.ToInt32(ladderProbe.Invoke(ship, null)) & bodyHolds) != 0;

            Physics.SyncTransforms();
            Check(!Doorway() && !LiftOffDoorway() && !Ladder(), "#987: an empty hull is not occupied by anything");

            // A: the ship's own colliders saturate the doorway box. Forty of them, all children of
            // the hull, inside the 4.0 x 3.2 x 1.3 m box at ship-local (0, 1.6, 8.5) - fewer than a
            // real bow carries there, and more than the 32-slot buffer can hold.
            for (int i = 0; i < 40; i++)
                Make("Hull" + i, root.transform.TransformPoint(new Vector3((i % 8 - 4) * .2f, 1.6f, 8.5f + (i / 8 - 2) * .1f)), root.transform);
            Physics.SyncTransforms();
            var saturating = Physics.OverlapBox(root.transform.TransformPoint(new Vector3(0f, 1.6f, 8.5f)),
                new Vector3(2f, 1.6f, .65f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            Check(saturating.Length > 32, $"#987: the doorway box really is saturated, {saturating.Length} colliders in it");
            Check(!Doorway() && !LiftOffDoorway(),
                $"a doorway box full of the ship's OWN colliders is not an occupied doorway: doorwayOccupied=True with {saturating.Length} hull colliders and nothing else in the box");
            Check(!Ladder(), "#987: and the ladder column is unaffected by the ship's own bow");

            // Loose cargo must not hold departure forever, but a player still does. An enemy holds
            // the door button and not the lift-off (#1293 R2): nothing of ours ends it.
            var occupant = Make("BlacksiteProbeOccupant", root.transform.TransformPoint(new Vector3(1f, 1.6f, 8.5f)));
            var looseCargo = occupant.AddComponent<FixtureCargo>();
            Physics.SyncTransforms();
            Check(!Doorway() && !LiftOffDoorway(), "loose cargo in the doorway does not veto crew departure");
            UnityEngine.Object.DestroyImmediate(looseCargo);
            var crawler = occupant.AddComponent<FixtureCrawler>();
            Physics.SyncTransforms();
            Check(Doorway(), "an enemy inside a saturated doorway box still holds the door button");
            Check(!LiftOffDoorway(), "the lift-off does not wait on an enemy in the doorway box: nothing of ours would ever end that hold");
            UnityEngine.Object.DestroyImmediate(crawler);
            var probePlayer = occupant.AddComponent<FixturePlayer>();
            probePlayer.isPlayerControlled = true; probePlayer.isPlayerDead = false;
            Physics.SyncTransforms();
            Check(Doorway() && LiftOffDoorway(), "a living, controlled player inside a saturated doorway box is still an occupant, for the door and the lift-off");
            probePlayer.isPlayerDead = true;
            Check(Doorway() && !LiftOffDoorway(), "#1293 R2: a dead player's body holds the door button, not the lift-off");
            probePlayer.isPlayerDead = false; probePlayer.isPlayerControlled = false;
            Check(Doorway() && !LiftOffDoorway(), "#1293 R2: nor does an uncontrolled player's");
            probePlayer.isPlayerControlled = true;
            occupant.transform.position = new Vector3(2100f, 0f, 2100f);
            Physics.SyncTransforms();
            Check(!Doorway() && !LiftOffDoorway(), "#987: and the doorway clears when it leaves");

            // #1293 R2: a Blacksite soldier in the doorway. The door button counts him; the lift-off
            // does not, even unboarded (by the departure verdict every unboarded member is stranded).
            var soldierBody = Make("BlacksiteProbeSoldier", root.transform.TransformPoint(new Vector3(-1f, 1.6f, 8.5f)));
            var soldier = (Behaviour)soldierBody.AddComponent(soldierType);
            soldier.enabled = false;
            Physics.SyncTransforms();
            Check(Doorway(), "#1219: the door button's DoorwayOccupied() still counts a Blacksite soldier in the doorway box");
            Check(!LiftOffDoorway(), "#1293 R2: a Blacksite member in the doorway box does not hold the lift-off");
            soldierBody.transform.position = mount + Vector3.up * (body * .5f);
            Physics.SyncTransforms();
            Check(!Ladder(), "#1293 R2: nor does one standing at the rope foot hold the lift-off's ladder column");
            soldierBody.transform.position = new Vector3(2100f, 0f, 2110f);
            Physics.SyncTransforms();
            Check(!Doorway(), "#1219: the doorway clears for the door button when the soldier leaves");

            // C: the hover ladder column is bounded to the rope foot and the deck lip. Mid-rope is
            // inside the old sixteen-metre shaft and outside both bounded boxes; the rope itself is
            // owned by the ship FIFO and RappelUsedByPlayer, which this box never replaced.
            float midY = (mount.y + top.y) * .5f;
            occupant.transform.position = new Vector3(2000f, midY, 2000f + (dropZ + lipStep.z) * .5f);
            Physics.SyncTransforms();
            Check(!Ladder(),
                $"the hover ladder column does not measure the whole {top.y - mount.y:0.00} m shaft through the ship's bow: "
                + $"ladderHold=body for a body at y={midY:0.00}, {midY - mount.y:0.00} m up a rope the queue already owns");
            occupant.transform.position = mount + Vector3.up * (body * .5f);
            Physics.SyncTransforms();
            Check(Ladder(), $"#987: a body standing at the rope foot occupies the column ({body:0.00} m of it)");
            occupant.transform.position = top + Vector3.up * (body * .5f);
            Physics.SyncTransforms();
            Check(Ladder(), "#987: so does a body standing on the deck lip");
            occupant.transform.position = top + Vector3.up * (body + 1.5f);
            Physics.SyncTransforms();
            Check(!Ladder(), "#987: a body more than one body column over the lip is on the deck, not on the rope");

            // D: the 256-collider cap. Three hundred of the ship's own colliders in the doorway box
            // saturate even the grown buffer; the filtered scan's verdict still stands, because an
            // occupant 256 hits did not contain is not what is holding the ship.
            for (int i = 40; i < 300; i++)
                Make("Hull" + i, root.transform.TransformPoint(new Vector3((i % 16 - 8) * .12f, 1.6f, 8.5f + (i / 16 % 8 - 4) * .08f)), root.transform);
            occupant.transform.position = new Vector3(2100f, 0f, 2100f);
            Physics.SyncTransforms();
            var capped = Physics.OverlapBox(root.transform.TransformPoint(new Vector3(0f, 1.6f, 8.5f)),
                new Vector3(2f, 1.6f, .65f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            Check(capped.Length > 256, $"#987: the doorway box saturates the 256-slot cap, {capped.Length} colliders in it");
            Check(!Doorway() && !LiftOffDoorway(), $"#987: {capped.Length} of the ship's own colliders past the probe cap are still not an occupied doorway");

            // E: a live player standing ON the hull, the hover station rule's PlayerAboard veto. The
            // cabin is only the volume LateUpdate carries a player with; the walkable deck strip
            // (BlacksiteBoardingGeometry.OnDeck) is the rest of it, and it is where a player who
            // climbed the rope and stepped off the lip stands.
            var round = StartOfRound.Instance;
            if (round == null)
            {
                var host = new GameObject("BlacksiteProbeRound"); owned.Add(host);
                var made = host.AddComponent<FixtureRound>();
                SetRound(made);
                round = StartOfRound.Instance;
            }
            Check(round != null, "#987: the probe fixture has a StartOfRound to hang a player off");
            var savedPlayers = round.allPlayerScripts;
            try
            {
                // The cabin trigger the shipped prefab carries, so the ContainsCargo half is real:
                // a 5.0 x 2.0 x 12.0 m box centred on ship-local (0, 0.5, 2).
                var cargoRoot = new GameObject("CargoBounds");
                cargoRoot.transform.SetParent(root.transform, false);
                cargoRoot.transform.localPosition = new Vector3(0f, .5f, 2f);
                var cargoBox = cargoRoot.AddComponent<BoxCollider>();
                cargoBox.isTrigger = true; cargoBox.size = new Vector3(5f, 2f, 12f);
                AccessTools.Field(shipType, "_cargoBounds").SetValue(ship, cargoBox);

                var playerRoot = new GameObject("BlacksiteProbePlayer"); owned.Add(playerRoot);
                var player = playerRoot.AddComponent<FixturePlayer>();
                player.isPlayerControlled = true; player.isPlayerDead = false; player.isInsideFactory = false;
                round.allPlayerScripts = new GameNetcodeStuff.PlayerControllerB[] { player };
                var aboard = AccessTools.PropertyGetter(shipType, "PlayerAboardShip");
                Check(aboard != null, "#987: the station rule can ask whether a player is aboard the ship");
                bool Aboard(Vector3 local)
                {
                    playerRoot.transform.position = root.transform.TransformPoint(local);
                    Physics.SyncTransforms();
                    return (bool)aboard.Invoke(ship, null);
                }
                Check(Aboard(new Vector3(-1.5f, 0f, 11.5f)),
                    "a player standing on the lip 1.5 m to port holds the ship: leaving station would leave them "
                    + $"{top.y - mount.y:0.00} m up on hull nothing carries");
                Check(Aboard(new Vector3(0f, 0f, 10f)),
                    "a player standing on the deck band between the doorway box and the lip column holds the ship");
                Check(Aboard(new Vector3(2.6f, 0f, 10f)), "#987: and so does one at the outboard edge of that band");
                Check(Aboard(new Vector3(0f, 1.2f, 2f)),
                    "#987: a player in the cabin, above the deck strip, holds it on the cargo-bounds half");
                Check(!Aboard(new Vector3(6.3f, 0f, 4f)),
                    "a player 3.5 m off the side of the hull does not hold the ship");
                Check(!Aboard(new Vector3(0f, -drop, dropZ)),
                    "#987: nor does one standing on the moon at the rope foot, which is why the passage zones are not the test");
                player.isPlayerDead = true;
                Check(!Aboard(new Vector3(0f, 0f, 10f)), "#987: a dead player on the deck is not a station veto");
                player.isPlayerDead = false; player.isInsideFactory = true;
                Check(!Aboard(new Vector3(0f, 0f, 10f)), "#987: nor is one the game says is inside the facility");
            }
            finally { round.allPlayerScripts = savedPlayers; }
        }
        finally
        {
            foreach (var go in owned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            SetRound(savedRound);
            harmony.UnpatchSelf();
        }
        Debug.Log("PASS departure occupancy probes (#987, #1219)");
    }
}
