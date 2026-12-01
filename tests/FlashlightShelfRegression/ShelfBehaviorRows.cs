using System;
using System.Linq;
using BepInEx.Configuration;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf;
using static Checks;

internal static class ShelfBehaviorRows
{
    private static void FourSockets(ShelfScenario scene, string row = "")
    {
        Check(scene.LiveItems().Count(FlashlightShelfEffect.IsBasicFlashlight) == 4,
            row + "shelf must contain four distinct live basics");
        for (int i = 0; i < FlashlightShelfRules.SlotCount; i++)
            Check(scene.AtSlot(i) != null, row + "all four sockets must be supplied");
        Check(Enumerable.Range(0, 4).Select(scene.AtSlot).Distinct().Count() == 4,
            row + "each socket must use a different item");
    }

    internal static void FreshPurchaseNoRefill()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        scene.Grant();
        FourSockets(scene);
        FlashlightItem[] original = scene.LiveItems();
        int spawned = scene.SpawnCount;
        scene.Apply();
        scene.Apply();
        scene.Ready();
        Check(scene.SpawnCount == spawned && scene.LiveItems().SequenceEqual(original),
            "repeated apply must not supply another set of items");
        scene.Effect.RefreshPresentation();
        for (int i = 0; i < 4; i++) Check(scene.Light(i), "occupied socket lens must glow");
    }

    internal static void SavedLoadNoRefill()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Grant(); // Awake applies saved ownership before vanilla LoadShipGrabbableItems.
        Check(scene.SpawnCount == 0, "saved level must not spawn before vanilla item loading");
        scene.Load();
        scene.Apply();
        scene.Ready();
        Check(scene.LiveItems().Length == 0 && scene.SpawnCount == 0,
            "saved owned shelf with refill disabled must leave missing slots empty");
    }

    internal static void LoadedCandidatesBeforeStart()
    {
        var scene = new ShelfScenario();
        scene.Grant(); // Saved level applies before vanilla saved-item instantiation.
        FlashlightItem[] saved = Enumerable.Range(0, 4)
            .Select(i => scene.CreateBasic(scene.Socket(i).position)).ToArray();
        int spawned = scene.SpawnCount;
        scene.Load(); // Unity Start/OnItemStarted has not run for these new objects yet.
        saved[0].playerHeldBy = new object();
        saved[0].transform.position = ShelfScenario.Outside; // Carried away between load and ship-ready.
        scene.Ready();
        Check(scene.SpawnCount == spawned && scene.LiveItems().Length == 4
            && saved[0].NetworkObject.IsSpawned,
            "post-load binding must preserve saved light carried outside before ship-ready callback");
        for (int i = 1; i < 4; i++)
            Check(ReferenceEquals(scene.AtSlot(i), saved[i]),
                "vanilla-loaded socket item must retain identity across post-load scan");
    }

    internal static void DelayedFallAndPickupEscape()
    {
        var scene = new ShelfScenario();
        scene.Grant();
        FlashlightItem[] saved = Enumerable.Range(0, 4)
            .Select(i => scene.CreateBasic(scene.Socket(i).position)).ToArray();
        scene.Load();
        foreach (FlashlightItem item in saved)
            scene.Effect.OnItemStarted(item); // Vanilla Start's postfix, before delayed FallToGround.

        saved[1].playerHeldBy = new object();
        saved[1].hasBeenHeld = true;
        saved[1].transform.position = ShelfScenario.Outside;
        saved[2].playerHeldBy = new object();
        saved[2].hasBeenHeld = true;
        saved[2].playerHeldBy = null; // Picked up, then dropped back at the socket before callback.
        saved[3].transform.position = ShelfScenario.AwayInside;

        Time.frameCount++;
        scene.Apply(); // Framework can synchronously reapply before vanilla's next-frame coroutine.
        foreach (FlashlightItem item in saved)
        {
            item.fallTime = 0f;
            item.targetFloorPosition = Vector3.zero; // Vanilla one-frame fall target overwrites Start-postfix fields.
            item.hasHitGround = false;
            item.reachedFloorTarget = false;
        }
        scene.Effect.RefreshPresentation();
        Check(ReferenceEquals(scene.AtSlot(0), saved[0])
            && saved[0].fallTime == 1f && saved[0].hasHitGround && saved[0].reachedFloorTarget
            && (saved[0].targetFloorPosition - saved[0].transform.localPosition).sqrMagnitude < 0.000001f,
            "one-frame vanilla fall overwrite must restore still-unheld never-held socket item");
        Check((saved[1].transform.position - ShelfScenario.Outside).sqrMagnitude == 0 && saved[1].fallTime == 0f,
            "picked-up flashlight must escape pending fall correction");
        Check(ReferenceEquals(scene.AtSlot(2), saved[2]) && saved[2].fallTime == 0f,
            "picked-then-dropped socket flashlight must not receive late correction");
        Check((saved[3].transform.position - ShelfScenario.AwayInside).sqrMagnitude == 0 && saved[3].fallTime == 0f,
            "moved-away flashlight must escape pending fall correction");

        saved[0].hasBeenHeld = true;
        saved[0].transform.position = ShelfScenario.AwayInside;
        saved[0].fallTime = 0f;
        Time.frameCount++;
        scene.Effect.RefreshPresentation();
        Check((saved[0].transform.position - ShelfScenario.AwayInside).sqrMagnitude == 0
            && saved[0].fallTime == 0f, "later ordinary drop must never be corrected or snapped to socket");
    }

    internal static void DeferredSavedNoRefill()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Effect.OnRoundStarting(scene.Round);
        scene.Load();
        scene.Grant(); // The controller Start pass comes after vanilla load but is still a saved level.
        scene.Effect.OnRoundStarted(scene.Round);
        scene.Apply();
        scene.Ready();
        Check(scene.SpawnCount == 0,
            "saved startup pass after loader must not masquerade as fresh purchase");
    }

    internal static void DeferredOffsetRefill() => VerifyDeferredOffset(refill: true);

    internal static void DeferredOffsetNoRefill() => VerifyDeferredOffset(refill: false);

    private static void VerifyDeferredOffset(bool refill)
    {
        var scene = new ShelfScenario(refill);
        scene.Round.allItemsList.itemsList[0].verticalOffset = 0.12f;
        scene.Effect.OnRoundStarting(scene.Round);
        // Use the authored fixture sockets under the real layout pose even before the shelf is granted.
        Check(Y4NGZCompany.ShipSystems.Assets.SidecarBundle.TryInstantiate(null, string.Empty,
            scene.Ship.transform, out GameObject poseProbe), "fixture rack must instantiate for saved-position setup");
        FlashlightShelfPose.Apply(poseProbe.transform, Y4NGZCompany.ShipSystems.Layout.ShipLayoutType.Vanilla);
        Vector3 originalSocket = poseProbe.transform.Find("Slot3").position;
        UnityEngine.Object.Destroy(poseProbe);
        Vector3 persistedPosition = originalSocket + Vector3.up * (0.02f - 0.12f);
        FlashlightItem saved = scene.CreateBasic(persistedPosition);
        saved.scrapPersistedThroughRounds = true;
        int loadedSpawns = scene.SpawnCount;
        scene.Load(); // Vanilla/Dawn load may complete before the controller applies saved ownership.
        Check(scene.SpawnCount == loadedSpawns, "deferred item load must not supply stock before shelf ownership");
        scene.Grant(); // Controller Start retry still runs within the OnRoundStarting bracket.
        scene.Effect.OnRoundStarted(scene.Round);
        Check(ReferenceEquals(scene.AtSlot(3), saved) && !ReferenceEquals(scene.AtSlot(0), saved)
            && (saved.transform.position - scene.Socket(3).position).sqrMagnitude < 0.0001f,
            "deferred saved Slot3 must bind to its original socket before item Start");
        scene.Ready();
        int expectedCount = refill ? 4 : 1;
        Check(scene.LiveItems().Length == expectedCount
            && scene.SpawnCount == loadedSpawns + expectedCount - 1
            && ReferenceEquals(scene.AtSlot(3), saved),
            "ship-ready refill must honor host config without duplicating the deferred saved Slot3");
        Vector3 start = saved.transform.localPosition;
        Vector3 floor = scene.Ship.transform.InverseTransformPoint(
            new Vector3(originalSocket.x, -0.45f, originalSocket.z));
        saved.startFallingPosition = start;
        saved.targetFloorPosition = floor;
        saved.fallTime = 0f;
        scene.Effect.OnItemStarted(saved); // Vanilla Start runs after the controller's saved-level pass.
        Time.frameCount++;
        if (saved.startFallingPosition == start)
        {
            saved.targetFloorPosition = floor;
            saved.fallTime = 0f; // Vanilla's yield-null fall may overwrite the Start postfix.
        }
        saved.transform.localPosition = saved.startFallingPosition;
        scene.Effect.RefreshPresentation();
        saved.transform.localPosition = saved.targetFloorPosition;
        scene.Effect.RefreshPresentation();
        Check((saved.transform.position - scene.Socket(3).position).sqrMagnitude < 0.0001f
            && scene.Light(3), "deferred saved Slot3 must remain mounted after vanilla fall");

        Vector3 movedNearSocket = scene.Socket(3).position + Vector3.up * (0.02f - 0.12f);
        saved.transform.position = movedNearSocket;
        saved.startFallingPosition = saved.transform.localPosition;
        saved.targetFloorPosition = saved.transform.localPosition;
        scene.Load(); // Repeated completion must not reinterpret an ordinary later move as a save.
        scene.Apply();
        scene.Effect.RefreshPresentation();
        Check((saved.transform.position - movedNearSocket).sqrMagnitude < 0.0001f
            && !scene.Light(3), "repeat load must not remount a never-held flashlight later moved away");
    }

    internal static void ReloadRebind()
    {
        var scene = new ShelfScenario();
        scene.Grant();
        FlashlightItem[] loaded = Enumerable.Range(0, 4)
            .Select(i => scene.CreateBasic(scene.Socket(i).position)).ToArray();
        int initialSpawns = scene.SpawnCount;
        scene.Load();
        scene.Ready();
        scene.Apply();
        Check(scene.SpawnCount == initialSpawns && scene.LiveItems().Length == 4,
            "reload must adopt vanilla-loaded objects without duplication");
        for (int i = 0; i < 4; i++)
            Check(ReferenceEquals(scene.AtSlot(i), loaded[i]), "each saved socket item must retain its identity");
        scene.Effect.RefreshPresentation();
        for (int i = 0; i < 4; i++) Check(scene.Light(i), "rebound socket must illuminate its local lens");
    }

    internal static void SavedOffsetRehost()
    {
        VerifySavedOffsetRehost(0.12f);
        VerifySavedOffsetRehost(0.21f);
    }

    private static void VerifySavedOffsetRehost(float verticalOffset)
    {
        var original = new ShelfScenario();
        original.Load();
        original.Grant();
        original.Ship.transform.position = new Vector3(0f, 1f, 0f);
        original.Ready();
        Vector3[] savedPositions = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            FlashlightItem item = original.AtSlot(i);
            if (i != 0)
            {
                item.hasBeenHeld = true;
                item.transform.position = new Vector3(1.5f + i * 0.5f, 0.45f, 0f);
            }
            savedPositions[i] = item.transform.position;
        }

        var restored = new ShelfScenario();
        restored.Round.allItemsList.itemsList[0].verticalOffset = verticalOffset;
        restored.Grant(); // Saved framework level applies before saved items load.
        restored.Ship.transform.position = new Vector3(0f, 1f, 0f);
        FlashlightItem[] loaded = new FlashlightItem[4];
        for (int i = 0; i < loaded.Length; i++)
        {
            Vector3 saved = savedPositions[i];
            float y = saved.y - restored.Round.allItemsList.itemsList[0].verticalOffset + 0.02f;
            loaded[i] = restored.CreateBasic(new Vector3(saved.x, y, saved.z));
            loaded[i].scrapPersistedThroughRounds = true;
        }
        int spawned = restored.SpawnCount;
        restored.Load(); // Dawn instantiates at its adjusted save position before Unity Start.
        restored.Ready(); // Ship readiness follows item loading, before the new items' Start.
        Vector3[] startPositions = new Vector3[4];
        Vector3[] floorTargets = new Vector3[4];
        for (int i = 0; i < loaded.Length; i++)
        {
            FlashlightItem item = loaded[i];
            startPositions[i] = item.transform.localPosition;
            Vector3 landing = i == 0 ? new Vector3(savedPositions[0].x, 0.45f, savedPositions[0].z)
                : savedPositions[i];
            floorTargets[i] = restored.Ship.transform.InverseTransformPoint(landing);
            item.startFallingPosition = startPositions[i];
            item.targetFloorPosition = floorTargets[i];
            item.fallTime = 0f;
            item.hasHitGround = false;
            item.reachedFloorTarget = false;
            restored.Effect.OnItemStarted(item); // Vanilla Start/postfix before its one-frame delayed fall.
        }
        for (int frame = 0; frame < 30; frame++)
        {
            Time.frameCount++;
            for (int i = 0; i < loaded.Length; i++)
            {
                FlashlightItem item = loaded[i];
                if (frame == 0 && item.startFallingPosition == startPositions[i])
                {
                    item.fallTime = 0f; // Vanilla delayed FallToGround can overwrite the Start postfix.
                    item.targetFloorPosition = floorTargets[i];
                }
                if (item.fallTime < 1f)
                {
                    item.transform.localPosition = item.startFallingPosition
                        + (item.targetFloorPosition - item.startFallingPosition) * item.fallTime;
                    item.fallTime += 0.05f;
                }
                else item.transform.localPosition = item.targetFloorPosition;
            }
            restored.Effect.RefreshPresentation(); // LateUpdate follows vanilla item Update.
        }
        restored.Apply();
        Check((loaded[0].transform.position - restored.Socket(0).position).sqrMagnitude < 0.0001f
            && restored.Light(0), "adjusted saved Slot0 flashlight must remain mounted after vanilla fall");
        Check(restored.SpawnCount == spawned && restored.LiveItems().Length == 4
            && ReferenceEquals(restored.AtSlot(0), loaded[0]),
            "save/rehost must retain the four original flashlights without a duplicate refill");
        for (int i = 1; i < loaded.Length; i++)
            Check((loaded[i].transform.position - savedPositions[i]).sqrMagnitude < 0.0001f
                && !restored.Light(i), "saved floor flashlights must stay on the floor, not snap to sockets");
        loaded[0].hasBeenHeld = true;
        Vector3 droppedNearSocket = restored.Socket(0).position + new Vector3(0f, -verticalOffset + 0.02f, 0f);
        loaded[0].transform.position = droppedNearSocket;
        loaded[0].startFallingPosition = loaded[0].transform.localPosition;
        loaded[0].targetFloorPosition = loaded[0].transform.localPosition;
        Check(restored.Rebuild(), "subsequent shelf layout rebuild must succeed");
        restored.Effect.RefreshPresentation();
        Check(loaded[0].NetworkObject.IsSpawned && restored.LiveItems().Length == 4
            && (loaded[0].transform.position - droppedNearSocket).sqrMagnitude < 0.0001f
            && !restored.Light(0), "later used flashlight dropped near the socket must not be re-mounted by a rebuild");
    }

    internal static void SocketFirst()
    {
        var scene = new ShelfScenario();
        FlashlightItem boughtAway = scene.CreateBasic(ShelfScenario.AwayInside);
        boughtAway.hasBeenHeld = true;
        GrabbableObject pro = scene.CreateOther(new Vector3(0, 0, 0));
        scene.Grant();
        FlashlightItem savedSocket3 = scene.CreateBasic(scene.Socket(3).position);
        scene.Load();
        Check(ReferenceEquals(scene.AtSlot(3), savedSocket3),
            "socket candidate must retain its own slot before shipwide adoption");
        Check((boughtAway.transform.position - ShelfScenario.AwayInside).sqrMagnitude == 0,
            "adopted shipwide item must not teleport to the rack");
        boughtAway.transform.position = ShelfScenario.Outside;
        scene.Ready();
        Check(!boughtAway.NetworkObject.IsSpawned && scene.AtSlot(0) != null,
            "shipwide candidate must own first empty slot, not steal a later saved socket");
        Check(savedSocket3.NetworkObject.IsSpawned && ReferenceEquals(scene.AtSlot(3), savedSocket3)
            && pro.NetworkObject.IsSpawned, "saved socket and non-basic flashlight must survive adoption");
        FourSockets(scene);
    }

    internal static void AdoptPurchased()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        FlashlightItem bought = scene.CreateBasic(ShelfScenario.AwayInside);
        bought.hasBeenHeld = true;
        scene.Grant();
        Check(scene.SpawnCount == 4 && scene.LiveItems().Length == 4,
            "fresh purchase must adopt existing player-bought basic and spawn only three");
        Check((bought.transform.position - ShelfScenario.AwayInside).sqrMagnitude == 0,
            "player-bought basic must remain where its player left it");
        FlashlightShelfConfig.Bind(new ConfigFile { Refill = true });
        bought.transform.position = ShelfScenario.Outside;
        scene.Ready();
        Check(!bought.NetworkObject.IsSpawned && scene.AtSlot(0) != null,
            "adopted player-bought basic must be tracked for later loss replacement");
    }

    internal static void RefillLostAndHeld()
    {
        var scene = new ShelfScenario();
        scene.Load();
        scene.Grant();
        FlashlightItem inventory = scene.AtSlot(0);
        FlashlightItem stray = scene.AtSlot(1);
        FlashlightItem inside = scene.AtSlot(2);
        inventory.playerHeldBy = new object(); // Inventory: not necessarily isHeld=true.
        inventory.transform.position = ShelfScenario.Outside;
        stray.transform.position = ShelfScenario.Outside;
        inside.transform.position = ShelfScenario.AwayInside;
        inside.hasBeenHeld = true;
        int priorSpawns = scene.SpawnCount;
        int priorDespawns = scene.DespawnCount;
        scene.Ready();
        Check(inventory.NetworkObject.IsSpawned && scene.SpawnCount == priorSpawns + 1,
            "inventory-held outside must not respawn while lost unheld item refills");
        Check(!stray.NetworkObject.IsSpawned && scene.DespawnCount == priorDespawns + 1
            && scene.AtSlot(1) != null, "lost outside unheld item must despawn before replacement");
        Check(inside.NetworkObject.IsSpawned && scene.LiveItems().Length == 4,
            "inside-away item must remain owned without another refill");
        scene.Effect.RefreshPresentation();
        Check(!scene.Light(0) && scene.Light(1) && !scene.Light(2) && scene.Light(3),
            "lights must reflect local socket occupancy, not tracked inventory ownership");
    }

    internal static void InsideAwayItem()
    {
        var scene = new ShelfScenario();
        scene.Load();
        scene.Grant();
        FlashlightItem away = scene.AtSlot(0);
        away.transform.position = ShelfScenario.AwayInside;
        away.hasBeenHeld = true;
        int before = scene.SpawnCount;
        scene.Ready();
        Check(scene.SpawnCount == before && away.NetworkObject.IsSpawned,
            "inside-away item must not refill even though its socket is empty");
        scene.RemoveOwnership();
        Check(away.NetworkObject.IsSpawned && scene.LiveItems().Length == 1 && scene.Socket(0) == null,
            "level zero must remove rack basics but leave inside-away basic untouched");
    }

    internal static void HostAndOfferGate()
    {
        var scene = new ShelfScenario();
        scene.Load();
        scene.Offered = false;
        scene.Grant();
        Check(scene.SpawnCount == 0 && scene.Socket(0) == null,
            "host-disabled upgrade must not present or spawn shelf");
        scene.Offered = true;
        scene.Apply();
        FourSockets(scene);
        scene.Offered = false;
        scene.Apply();
        Check(scene.LiveItems().Length == 0 && scene.Socket(0) == null,
            "disabling host offer must run zero and remove rack-held basics");
        var client = new ShelfScenario(host: false);
        client.Load();
        client.Grant();
        Check(client.SpawnCount == 0 && client.LiveItems().Length == 0,
            "non-host must never spawn shelf basics");
    }

    internal static void LayoutPreservesCarried()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        scene.Grant();
        FlashlightItem carried = scene.AtSlot(0);
        carried.playerHeldBy = new object();
        carried.transform.position = ShelfScenario.Outside;
        FlashlightItem away = scene.AtSlot(1);
        away.transform.position = ShelfScenario.AwayInside;
        away.hasBeenHeld = true;
        FlashlightItem rack = scene.AtSlot(2);
        rack.insertedBattery.charge = 0.42f;
        int initialSpawns = scene.SpawnCount;
        int initialDespawns = scene.DespawnCount;
        scene.Rebuild();
        Check(carried.NetworkObject.IsSpawned && away.NetworkObject.IsSpawned,
            "layout bracket must preserve exact carried and inside-away identities");
        Check(!rack.NetworkObject.IsSpawned && scene.AtSlot(2) != null
            && Math.Abs(scene.AtSlot(2).insertedBattery.charge - 0.42f) < 0.005f,
            "layout bracket must restore only rack-held slot and its battery charge");
        Check(scene.SpawnCount == initialSpawns + 2 && scene.DespawnCount == initialDespawns + 2
            && scene.LiveItems().Length == 4,
            "layout bracket must not supply extra refills with refill disabled");
        scene.Apply();
        Check(scene.SpawnCount == initialSpawns + 2,
            "repeated level apply after rebuild must not refill or replace carried slot");
    }

    internal static void ZeroCleansOnlyRack()
    {
        var scene = new ShelfScenario();
        scene.Load();
        scene.Grant();
        FlashlightItem held = scene.AtSlot(0);
        held.playerHeldBy = new object();
        held.transform.position = ShelfScenario.Outside;
        FlashlightItem away = scene.AtSlot(1);
        away.transform.position = ShelfScenario.AwayInside;
        away.hasBeenHeld = true;
        FlashlightItem rack2 = scene.AtSlot(2);
        FlashlightItem rack3 = scene.AtSlot(3);
        scene.RemoveOwnership();
        Check(held.NetworkObject.IsSpawned && away.NetworkObject.IsSpawned,
            "Apply zero must preserve carried and inside-away flashlights");
        Check(!rack2.NetworkObject.IsSpawned && !rack3.NetworkObject.IsSpawned
            && scene.LiveItems().Length == 2, "Apply zero must despawn only rack-held unheld basics");
        Check(scene.Socket(0) == null, "Apply zero must destroy shelf presentation");
    }

    internal static void UnboundExtrasSurviveZeroRebuild()
    {
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        scene.Grant();
        FlashlightItem carried = scene.AtSlot(0);
        carried.playerHeldBy = new object();
        carried.transform.position = ShelfScenario.Outside;

        FlashlightItem extraA = scene.CreateBasic(scene.Socket(0).position);
        FlashlightItem extraB = scene.CreateBasic(scene.Socket(0).position);
        extraA.hasBeenHeld = true;
        extraB.hasBeenHeld = true;
        extraA.insertedBattery.charge = 0.31f;
        extraB.insertedBattery.charge = 0.74f;
        scene.Effect.OnItemStarted(extraA);
        scene.Effect.OnItemStarted(extraB);
        int spawned = scene.SpawnCount;
        scene.Rebuild();
        Check(carried.NetworkObject.IsSpawned && scene.SpawnCount == spawned + 3,
            "rebuild must preserve held slot identity without refill-disabled bonus supply");
        Check(extraA.NetworkObject.IsSpawned && extraB.NetworkObject.IsSpawned
            && extraA.insertedBattery.charge == 0.31f && extraB.insertedBattery.charge == 0.74f,
            "rebuild must not consume either unbound purchased flashlight at held slot");
        scene.RemoveOwnership();
        Check(carried.NetworkObject.IsSpawned && extraA.NetworkObject.IsSpawned && extraB.NetworkObject.IsSpawned
            && scene.LiveItems().Length == 3,
            "level zero must remove tracked rack items but preserve duplicate unbound basics");
    }

    internal static void ClientRootSpawnElevatorParent()
    {
        var scene = new ShelfScenario(host: false);
        scene.Load();
        scene.Grant();
        Transform socket = scene.Socket(0);
        Vector3 initialSocket = socket.position;
        FlashlightItem remote = scene.CreateBasic(initialSocket, root: true);
        int incomingSpawns = scene.SpawnCount;
        scene.Effect.OnItemStarted(remote);
        scene.Effect.RefreshPresentation();
        Check(remote.transform.parent == scene.Ship.transform && scene.Light(0),
            "accepted client socket flashlight must gain local elevator parent and lens");
        Vector3 beforeShipMove = remote.transform.position;
        Vector3 shipMove = new Vector3(1f, 0f, 0f);
        scene.Ship.transform.position += shipMove;
        scene.Effect.RefreshPresentation();
        Check((remote.transform.position - beforeShipMove - shipMove).sqrMagnitude < 0.000001f
            && (remote.transform.position - socket.position).sqrMagnitude < 0.000001f && scene.Light(0),
            "client shelf flashlight must follow moving elevator without replicated parent");
        Check(scene.SpawnCount == incomingSpawns && scene.DespawnCount == 0
            && !NetworkManager.Singleton.IsServer,
            "client local shelf placement must not spawn or despawn an item");

        var early = new ShelfScenario(host: false);
        early.Ship.transform.position = shipMove; // Nonzero elevator offset exposes world/local fall-origin confusion.
        early.Load();
        Vector3 earlySocket = initialSocket + shipMove;
        FlashlightItem beforeSnapshot = early.CreateBasic(earlySocket, root: true);
        int earlySpawns = early.SpawnCount;
        early.Effect.OnItemStarted(beforeSnapshot); // Vanilla Start records the root-level world origin before snapshot.
        beforeSnapshot.transform.position = ShelfScenario.AwayInside; // Vanilla's delayed fall.
        beforeSnapshot.transform.SetParent(early.Ship.transform, true); // Vanilla SyncShipUnlockables.
        beforeSnapshot.targetFloorPosition = beforeSnapshot.transform.localPosition;
        early.Grant();
        Check(ReferenceEquals(early.AtSlot(0), beforeSnapshot)
            && beforeSnapshot.transform.parent == early.Ship.transform && early.Light(0),
            "early client Start must rebind world-origin socket after vanilla reparent and snapshot");
        Check(early.SpawnCount == earlySpawns && early.DespawnCount == 0,
            "late snapshot client recovery must not spawn or despawn an item");
    }

    internal static void ClientPresenceLights()
    {
        var scene = new ShelfScenario(host: false);
        scene.Load();
        scene.Grant();
        FlashlightItem remoteItem = scene.CreateBasic(scene.Socket(0).position);
        scene.Effect.OnItemStarted(remoteItem);
        scene.Effect.RefreshPresentation();
        Check(scene.Light(0) && !scene.Light(1),
            "client must light only locally observed occupied socket");
        remoteItem.transform.position = scene.Socket(1).position;
        remoteItem.hasBeenHeld = true;
        scene.Effect.RefreshPresentation();
        Check(!scene.Light(0) && scene.Light(1),
            "client lens must follow local pickup/drop without slot message");
        remoteItem.playerHeldBy = new object();
        scene.Effect.RefreshPresentation();
        Check(!scene.Light(1), "client-held item must not illuminate its former socket");
        remoteItem.playerHeldBy = null;
        scene.Offered = false;
        scene.Apply();
        Check(scene.Socket(0) == null && remoteItem.NetworkObject.IsSpawned
            && scene.DespawnCount == 0,
            "host-effective zero must hide client shelf without client item despawn");
    }

    // #1904 S1: the host's firing reset keeps a shelf the reset ledger still owns (a Starting
    // Upgrade) on its rack, drops everything else, and either way the next pass supplies afresh.
    internal static void FiredResetKeepsAGrantedShelf()
    {
        const string row = "[1904-S1-S1] ";
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        scene.Grant();
        FourSockets(scene, row);
        FlashlightItem[] stored = scene.LiveItems();
        scene.AtSlot(2).insertedBattery.charge = 0.31f;
        Transform rack = scene.Ship.transform.Find("FlashlightShelf");
        Check(rack != null, row + "granted shelf must have a rack before the firing");

        scene.Apply(); // the controller's reset pass: the ledger still owns level 1
        int spawned = scene.SpawnCount;
        int despawned = scene.DespawnCount;
        scene.Effect.OnCrewFired();

        Check(stored.All(item => !item.NetworkObject.IsSpawned) && scene.LiveItems().Length == 0
            && scene.DespawnCount == despawned + 4,
            row + "firing must despawn the four stored flashlights");
        Check(scene.SpawnCount == spawned, row + "firing itself must not supply flashlights");
        Transform keptRack = scene.Ship.transform.Find("FlashlightShelf");
        Check(keptRack != null && ReferenceEquals(keptRack, rack)
            && scene.Socket(0) != null && scene.Socket(3) != null,
            row + "a shelf the reset ledger still owns must keep its rack");

        scene.Apply(); // the next effect pass
        scene.Ready();
        FourSockets(scene, row);
        Check(scene.SpawnCount == spawned + 4 && stored.All(item => !item.NetworkObject.IsSpawned),
            row + "the next pass must supply four new flashlights, not the stored ones");
        Check(scene.LiveItems().All(item => Math.Abs(item.insertedBattery.charge - 0.31f) > 0.005f),
            row + "the afresh supply must carry no restore receipt charge");
        scene.Effect.RefreshPresentation();
        for (int i = 0; i < 4; i++) Check(scene.Light(i), row + "supplied socket lens must glow");
    }

    internal static void FiredResetDropsAnUngrantedShelf()
    {
        const string row = "[1904-S1-S2] ";
        var scene = new ShelfScenario(refill: false);
        scene.Load();
        scene.Grant();
        FourSockets(scene, row);
        FlashlightItem[] stored = scene.LiveItems();
        scene.AtSlot(2).insertedBattery.charge = 0.31f;

        scene.RemoveOwnership(); // the controller's reset pass: the ledger no longer owns the shelf
        scene.Effect.OnCrewFired();
        int spawned = scene.SpawnCount;

        Check(stored.All(item => !item.NetworkObject.IsSpawned) && scene.LiveItems().Length == 0,
            row + "firing must leave no stored flashlight aboard");
        Check(scene.Ship.transform.Find("FlashlightShelf") == null && scene.Socket(0) == null,
            row + "an unowned shelf must lose its rack");
        scene.Effect.RefreshPresentation();
        scene.Ready();
        Check(scene.SpawnCount == spawned && scene.LiveItems().Length == 0,
            row + "nothing may stay bound or be restored after an unowned firing reset");

        // An unowned shelf holds no ownership state: a presentation tick while the session is
        // not listening must leave the loaded-items gate alone, so a later purchase still supplies.
        NetworkManager.Singleton.IsListening = false;
        scene.Effect.RefreshPresentation();
        NetworkManager.Singleton.IsListening = true;

        scene.Grant(); // a later purchase
        scene.Ready();
        FourSockets(scene, row);
        Check(scene.SpawnCount == spawned + 4 && stored.All(item => !item.NetworkObject.IsSpawned),
            row + "a later purchase must supply four new flashlights");
        Check(scene.LiveItems().All(item => Math.Abs(item.insertedBattery.charge - 0.31f) > 0.005f),
            row + "a later purchase must not carry a restore receipt charge");
    }
}
