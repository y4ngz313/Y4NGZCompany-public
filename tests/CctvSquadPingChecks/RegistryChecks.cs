using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Netcode;
using UnityEngine;

// Real registry behavior with local objects. This does not claim to verify a live NGO session.
public static class CctvTargetRegistryChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run(Assembly cctv, Action<bool, string> check)
    {
        Type registry = cctv.GetType("Y4NGZCompany.ShipSystems.Surveillance.CctvTargetRegistry", true);
        object items = registry.GetField("Items", All).GetValue(null);
        MethodInfo collect = items.GetType().GetMethod("CopyActiveTo", All);
        MethodInfo register = registry.GetMethod("RegisterNetworkObject", All);
        var visible = new List<GrabbableObject>();
        var seededObject = new GameObject("RegistryFixture_InactiveBeforeBootstrap");
        seededObject.SetActive(false);
        RegistryFixtureItem seeded = seededObject.AddComponent<RegistryFixtureItem>();
        GameObject spawnedObject = null;
        GameObject parentObject = null;
        try
        {
            registry.GetMethod("Initialize", All).Invoke(null, null);
            collect.Invoke(items, new object[] { visible });
            check(!visible.Contains(seeded), "registry excludes inactive seeded objects from target collection");
            seededObject.SetActive(true);
            collect.Invoke(items, new object[] { visible });
            check(visible.Contains(seeded), "registry discovers a pre-bootstrap inactive item on activation without another scene scan");

            // Build the scene hierarchy before adding the child's NGO component. This fixture
            // exercises registry ownership, not live NetworkObject reparenting on a listening peer.
            parentObject = new GameObject("RegistryFixture_IndependentNetworkParent");
            NetworkObject parentNetworkObject = parentObject.AddComponent<NetworkObject>();
            spawnedObject = new GameObject("RegistryFixture_ModItem");
            spawnedObject.transform.SetParent(parentObject.transform, false);
            NetworkObject networkObject = spawnedObject.AddComponent<NetworkObject>();
            RegistryFixtureItem spawned = spawnedObject.AddComponent<RegistryFixtureItem>();
            spawned.Start(); // Deliberately never calls the vanilla GrabbableObject.Start.
            register.Invoke(null, new object[] { networkObject, true });
            register.Invoke(null, new object[] { networkObject, true });
            collect.Invoke(items, new object[] { visible });
            check(visible.Contains(spawned) && visible.FindAll(item => item == spawned).Count == 1,
                "network spawn registry boundary includes a mod item that skips base.Start exactly once");

            register.Invoke(null, new object[] { networkObject, false });
            collect.Invoke(items, new object[] { visible });
            check(!visible.Contains(spawned) && visible.Contains(seeded),
                "despawn without destruction removes only the despawned target");
            register.Invoke(null, new object[] { networkObject, true });
            collect.Invoke(items, new object[] { visible });
            check(visible.Contains(spawned) && visible.Contains(seeded), "respawn restores the removed target without losing other entries");

            register.Invoke(null, new object[] { parentNetworkObject, false });
            collect.Invoke(items, new object[] { visible });
            check(visible.Contains(spawned), "despawning a parent does not remove a nested independently owned network target");
            register.Invoke(null, new object[] { networkObject, true });

            UnityEngine.Object.DestroyImmediate(spawnedObject);
            spawnedObject = null;
            registry.GetMethod("PruneAll", All).Invoke(null, null);
            collect.Invoke(items, new object[] { visible });
            check(!visible.Contains(spawned) && visible.Contains(seeded),
                "destroyed-object pruning preserves the remaining registry index");
        }
        finally
        {
            if (spawnedObject != null) UnityEngine.Object.DestroyImmediate(spawnedObject);
            if (parentObject != null) UnityEngine.Object.DestroyImmediate(parentObject);
            UnityEngine.Object.DestroyImmediate(seededObject);
            registry.GetMethod("PruneAll", All).Invoke(null, null);
        }
    }
}

