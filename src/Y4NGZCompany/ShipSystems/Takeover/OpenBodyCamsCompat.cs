// OpenBodyCamsCompat.cs — LGUMonitorTakeover
//
// Soft-dependency suppression for OpenBodyCams. OBC attaches a
// BodyCamComponent to MonitorWall/Cube.001 and replaces material slot 2
// with its own HDRP/Unlit material via MonitorRenderer.SetMaterial in
// UpdateScreenMaterial. That call orphans our SetTexture("_BaseColorMap",
// _renderTexture) write, leaving the slot pointing at OBC's white-emissive
// "BodyCamMaterial". We disable the BodyCamComponent at takeover start so
// its LateUpdate stops running, then re-enable on restore.
//
// No hard reference to OpenBodyCams. Reflection only. No-op when OBC is
// not installed.

using System;
using BepInEx.Bootstrap;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Takeover
{
    internal static class OpenBodyCamsCompat
    {
        private const string PluginGuid = "Zaggy1024.OpenBodyCams";

        private static bool _resolved;
        private static bool _present;
        private static Behaviour _bodyCamBehaviour;
        private static bool _wasEnabled;

        // OBC also instantiates a BodyCamOverlayMesh(Clone) under MonitorWall
        // whose geometry is a copy of Cube.001's submesh 2 and whose material
        // (BodyCamOverlayMeshMaterial) renders its own BodyCamOverlayTexture
        // RT. When the BodyCamComponent is disabled the overlay's RT stops
        // being fed and the mesh renders solid white over Cube.001's frame —
        // the visible white border. Hide it during takeover.
        private static GameObject _overlayMeshGO;
        private static bool _overlayWasActive;

        // Announcement-scoped suspension holds its own saved state so the
        // rewards ceremony and the takeover never read each other's snapshot.
        private static bool _announcementSuspended;
        private static bool _announcementWasEnabled;
        private static bool _announcementOverlayWasActive;

        private static void Resolve()
        {
            _resolved = true;
            try
            {
                if (!Chainloader.PluginInfos.ContainsKey(PluginGuid)) return;

                var cube001 = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall/Cube.001");
                if (cube001 == null)
                {
                    TakeoverBootstrap.Log.LogInfo("[OBCCompat] OpenBodyCams loaded but Cube.001 not found at resolve time.");
                    return;
                }

                Type bcType = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetName().Name != "OpenBodyCams") continue;
                    bcType = asm.GetType("OpenBodyCams.Components.BodyCamComponent", false)
                          ?? asm.GetType("OpenBodyCams.BodyCamComponent", false);
                    if (bcType != null) break;
                }
                if (bcType == null)
                {
                    TakeoverBootstrap.Log.LogWarning("[OBCCompat] BodyCamComponent type not found in OpenBodyCams assembly.");
                    return;
                }

                if (!(cube001.GetComponent(bcType) is Behaviour bc))
                {
                    TakeoverBootstrap.Log.LogInfo("[OBCCompat] BodyCamComponent not attached to Cube.001 — nothing to suppress.");
                    return;
                }

                _bodyCamBehaviour = bc;
                _present = true;
                TakeoverBootstrap.Log.LogInfo("[OBCCompat] Detected OpenBodyCams BodyCamComponent on Cube.001.");

                // Find the overlay mesh — name pattern is "BodyCamOverlayMesh(Clone)".
                // Located at the MonitorWall root rather than searched globally so
                // we only catch the one OBC parents to MonitorWall.
                var monitorWall = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
                if (monitorWall != null)
                {
                    foreach (Transform child in monitorWall.transform)
                    {
                        if (child != null && child.name != null && child.name.StartsWith("BodyCamOverlayMesh"))
                        {
                            _overlayMeshGO = child.gameObject;
                            TakeoverBootstrap.Log.LogInfo($"[OBCCompat] Detected OBC overlay mesh: {child.name}");
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[OBCCompat] Resolve failed: {ex.Message}");
            }
        }

        internal static void Suppress()
        {
            if (!_resolved) Resolve();
            if (!_present || _bodyCamBehaviour == null) return;

            try
            {
                _wasEnabled = _bodyCamBehaviour.enabled;
                if (_wasEnabled)
                {
                    _bodyCamBehaviour.enabled = false;
                    TakeoverBootstrap.Log.LogInfo("[OBCCompat] Suppressed OpenBodyCams BodyCamComponent on Cube.001.");
                }

                if (_overlayMeshGO != null)
                {
                    _overlayWasActive = _overlayMeshGO.activeSelf;
                    if (_overlayWasActive)
                    {
                        _overlayMeshGO.SetActive(false);
                        TakeoverBootstrap.Log.LogInfo("[OBCCompat] Hid OBC overlay mesh under MonitorWall.");
                    }
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[OBCCompat] Suppress failed: {ex.Message}");
            }
        }

        internal static void Restore()
        {
            if (!_present || _bodyCamBehaviour == null) return;

            try
            {
                if (_overlayMeshGO != null && _overlayWasActive && !_overlayMeshGO.activeSelf)
                {
                    _overlayMeshGO.SetActive(true);
                    TakeoverBootstrap.Log.LogInfo("[OBCCompat] Restored OBC overlay mesh under MonitorWall.");
                }

                if (_wasEnabled && !_bodyCamBehaviour.enabled)
                {
                    _bodyCamBehaviour.enabled = true;
                    TakeoverBootstrap.Log.LogInfo("[OBCCompat] Restored OpenBodyCams BodyCamComponent on Cube.001.");
                }
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[OBCCompat] Restore failed: {ex.Message}");
            }
        }

        // ── Announcement scope ────────────────────────────────────────────────
        // The quota rewards ceremony borrows the wall after the takeover has
        // already restored, so this scope must not disturb the takeover's
        // Suppress/Restore snapshot above.

        internal static void SuspendForAnnouncement()
        {
            if (_announcementSuspended) return;
            if (!_resolved) Resolve();
            if (!_present || _bodyCamBehaviour == null) return;

            try
            {
                _announcementWasEnabled = _bodyCamBehaviour.enabled;
                if (_announcementWasEnabled)
                    _bodyCamBehaviour.enabled = false;

                _announcementOverlayWasActive = _overlayMeshGO != null && _overlayMeshGO.activeSelf;
                if (_announcementOverlayWasActive)
                    _overlayMeshGO.SetActive(false);

                _announcementSuspended = true;
                TakeoverBootstrap.Log.LogInfo("[OBCCompat] Suspended OpenBodyCams for the unlock announcement.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[OBCCompat] Announcement suspend failed: {ex.Message}");
            }
        }

        internal static void RestoreForAnnouncement()
        {
            if (!_announcementSuspended) return;
            _announcementSuspended = false;
            if (_bodyCamBehaviour == null) return;

            try
            {
                // A takeover that starts mid-announcement aborts it on the very
                // frame IsActive turns true, but the takeover's own Suppress()
                // only runs after its orbit delay and light dimming. Restoring
                // physically here means that later Suppress() captures the true
                // pre-announcement state itself; merely ORing our snapshot into
                // the takeover's fields would be overwritten by that capture and
                // leave OBC disabled forever.
                if (_announcementOverlayWasActive && _overlayMeshGO != null && !_overlayMeshGO.activeSelf)
                    _overlayMeshGO.SetActive(true);

                if (_announcementWasEnabled && !_bodyCamBehaviour.enabled)
                    _bodyCamBehaviour.enabled = true;

                TakeoverBootstrap.Log.LogInfo("[OBCCompat] Restored OpenBodyCams after the unlock announcement.");
            }
            catch (Exception ex)
            {
                TakeoverBootstrap.Log.LogWarning($"[OBCCompat] Announcement restore failed: {ex.Message}");
            }
        }
    }
}
