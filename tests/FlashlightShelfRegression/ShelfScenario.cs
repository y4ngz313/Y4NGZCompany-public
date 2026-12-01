using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Upgrades.FlashlightShelf;

internal sealed class ShelfScenario
{
    internal readonly StartOfRound Round;
    internal readonly FlashlightShelfEffect Effect;
    internal readonly RefitLedger Ledger;
    internal readonly RefitEffectLifecycle Lifecycle;
    internal readonly GameObject Ship;
    private readonly List<string> _warnings = new List<string>();
    internal bool Offered = true;
    internal bool Host = true;
    // #1904 S2: the applied layout the refit context carries; the built side is ShipLayoutManager.CurrentWiderSide.
    internal ShipLayoutType Layout = ShipLayoutType.Vanilla;
    internal static readonly Vector3 AwayInside = new Vector3(5, 0, 0);
    internal static readonly Vector3 Outside = new Vector3(100, 0, 0);

    internal ShelfScenario(bool refill = true, bool host = true)
    {
        Object.Scene.Clear();
        Time.frameCount = 0;
        RefitEffects.Clear();
        ShipLayoutBootstrap.Registrations.Clear();
        NetworkManager.Singleton = new NetworkManager { IsServer = host, IsListening = true };
        Host = host;
        FlashlightShelfConfig.Bind(new ConfigFile { Refill = refill });
        ShipLayoutManager.CurrentWiderSide = WiderShipSide.Both;
        Ship = new GameObject("ShipRoot");
        var bounds = new GameObject("ShipBounds").AddComponent<BoxCollider>();
        bounds.bounds = new Bounds(Vector3.zero, new Vector3(20, 20, 20));
        var item = new Item { itemName = "Flashlight" };
        item.spawnPrefab = new GameObject("VanillaFlashlightPrefab");
        item.spawnPrefab.AddComponent<FlashlightItem>().itemProperties = item;
        item.spawnPrefab.AddComponent<NetworkObject>();
        Round = new StartOfRound
        {
            elevatorTransform = Ship.transform,
            shipBounds = bounds,
            allItemsList = new ItemList()
        };
        Round.allItemsList.itemsList.Add(item);
        StartOfRound.Instance = Round;
        Effect = new FlashlightShelfEffect();
        if (!RefitEffects.Register(Effect)) throw new InvalidOperationException("Could not register real shelf effect");
        Ledger = new RefitLedger();
        Lifecycle = new RefitEffectLifecycle(Ledger,
            id => id == ShipUpgradeId.FlashlightShelf && Offered,
            () => new RefitEffectContext(Host, Ship.transform, Ship, Layout));
        RefitEffects.WarningSink = message => _warnings.Add(message);
    }

    internal void Grant()
    {
        if (!Ledger.SetLevel(ShipUpgradeId.FlashlightShelf, 1))
            throw new InvalidOperationException("Could not grant flashlight shelf");
        Apply();
    }
    internal void Apply()
    {
        Lifecycle.AfterLedgerChange(null);
        AssertNoWarnings();
    }
    internal void Load() => Effect.OnItemsLoaded(Round);
    internal void Ready() => Effect.OnShipReady(Round);
    internal bool Rebuild()
    {
        bool result = Lifecycle.RunLayoutOperation(() => true);
        AssertNoWarnings();
        return result;
    }
    private void AssertNoWarnings()
    {
        if (_warnings.Count > 0) throw new InvalidOperationException(_warnings[0]);
    }
    internal void RemoveOwnership()
    {
        if (!Ledger.SetLevel(ShipUpgradeId.FlashlightShelf, 0))
            throw new InvalidOperationException("Could not remove flashlight shelf");
        Apply();
    }
    internal Transform Socket(int slot) => Ship.transform.Find("FlashlightShelf")?.Find("Slot" + slot);
    internal bool Light(int slot) => Ship.transform.Find("FlashlightShelf")?.Find("Light" + slot)?.GetComponent<Renderer>()?.enabled ?? false;
    internal int SpawnCount => NetworkManager.Singleton.Spawns;
    internal int DespawnCount => NetworkManager.Singleton.Despawns;
    internal FlashlightItem[] LiveItems() => Object.FindObjectsOfType<FlashlightItem>().Where(f => f.NetworkObject?.IsSpawned == true).ToArray();
    internal FlashlightItem AtSlot(int slot)
    {
        Transform socket = Socket(slot);
        return socket == null ? null : LiveItems().FirstOrDefault(f => FlashlightShelfEffect.IsUnheld(f)
            && (f.transform.position - socket.position).sqrMagnitude <= FlashlightShelfRules.SocketRadius * FlashlightShelfRules.SocketRadius);
    }
    internal FlashlightItem CreateBasic(Vector3 position, bool root = false)
    {
        var item = Object.Instantiate(Round.allItemsList.itemsList[0].spawnPrefab, position,
            Quaternion.identity, root ? null : Ship.transform).GetComponent<FlashlightItem>();
        item.startFallingPosition = item.transform.localPosition;
        item.NetworkObject.Spawn();
        item.isInElevator = true;
        item.isInShipRoom = true;
        return item;
    }
    internal GrabbableObject CreateOther(Vector3 position)
    {
        var item = new Item { itemName = "Pro-flashlight" };
        var gameObject = new GameObject("ProFlashlight");
        gameObject.transform.position = position;
        gameObject.transform.SetParent(Ship.transform);
        var instance = gameObject.AddComponent<FlashlightItem>();
        instance.itemProperties = item;
        gameObject.AddComponent<NetworkObject>().Spawn();
        return instance;
    }
}
