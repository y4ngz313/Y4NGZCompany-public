using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class ShipLayoutRefresh
    {
        internal static void RefreshAllLguReferences()
        {
            ShipSystemsBootstrap.Log?.LogInfo("[ShipLayout] Refreshing LGU references after layout change.");

            RefreshMonitorWall();
            RefreshMonitorTakeover();
            RefreshStartOfRoundBounds();
        }

        private static void RefreshMonitorWall()
        {
            // Every small-screen consumer shares one geometry extraction and
            // claim map; a refit invalidates the complete wall atomically.
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller == null) return;

            try
            {
                controller.ForceRebindMonitorWall();
            }
            catch (System.Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[ShipLayout] Monitor-wall refresh signal failed: {ex.Message}");
            }
        }

        private static void RefreshMonitorTakeover()
        {
            try
            {
                System.Type takeoverType = System.Type.GetType("Y4NGZCompany.ShipSystems.Takeover.TakeoverManager, Y4NGZCompany", false);
                if (takeoverType != null)
                {
                    // The takeover manager saves monitor renderer state. If the layout changed,
                    // its saved state may be stale. ForceRestore cleans it up safely.
                    System.Reflection.MethodInfo forceRestore = takeoverType.GetMethod("ForceRestore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    object instance = takeoverType.GetProperty("Instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.GetValue(null);
                    if (instance != null && forceRestore != null)
                        forceRestore.Invoke(instance, new object[] { "ship layout changed" });
                }
            }
            catch (System.Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[ShipLayout] MonitorTakeover refresh failed: {ex.Message}");
            }
        }

        private static void RefreshStartOfRoundBounds()
        {
            StartOfRound sor = StartOfRound.Instance;
            if (sor == null) return;

            try
            {
                // The layout applicators moved the BoxColliders directly,
                // but StartOfRound caches Collider references. Re-resolve them.
                BoxCollider bounds = null;
                BoxCollider inner = null;
                BoxCollider strict = null;

                Transform ship = sor.elevatorTransform;
                if (ship != null)
                {
                    bounds = ShipLayoutManager.FindCollider(ship, "ShipBoundsTrigger");
                    inner = ShipLayoutManager.FindCollider(ship, "ShipInnerRoomBoundsTrigger");
                    strict = ShipLayoutManager.FindCollider(ship, "ShipStrictInnerRoomBoundsTrigger");
                }

                if (bounds != null) sor.shipBounds = bounds;
                if (inner != null) sor.shipInnerRoomBounds = inner;
                if (strict != null) sor.shipStrictInnerRoomBounds = strict;

                ShipSystemsBootstrap.Log?.LogInfo("[ShipLayout] StartOfRound bounds refreshed.");
            }
            catch (System.Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[ShipLayout] StartOfRound bounds refresh failed: {ex.Message}");
            }
        }
    }
}
