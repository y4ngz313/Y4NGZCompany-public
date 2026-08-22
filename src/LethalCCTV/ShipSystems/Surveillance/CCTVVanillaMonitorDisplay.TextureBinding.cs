using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;
using Y4NGZCompany.Facility.Cameras;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    internal static partial class CCTVVanillaMonitorDisplay
    {
        private static void PinLowerLeftVideoTexture()
        {
            VideoPlayer reel = StartOfRound.Instance != null ? StartOfRound.Instance.screenLevelVideoReel : null;
            RenderTexture target = reel != null ? reel.targetTexture : null;
            if (target == null || _leftRenderTexture == null)
                return;

            try
            {
                Graphics.Blit(_leftRenderTexture, target);
                if (!_loggedPinningMapVideo)
                {
                    _loggedPinningMapVideo = true;
                    SurveillanceBootstrap.Log?.LogInfo($"[LethalCCTV] Pinning vanilla lower-left MapScreenVideo texture to CCTV feed ({target.width}x{target.height}).");
                }
            }
            catch (Exception ex)
            {
                SurveillanceBootstrap.Log?.LogWarning($"[LethalCCTV] Lower-left MapScreenVideo pin failed: {ex.Message}");
            }
        }

        private static bool BindLeftMonitorTexture()
        {
            if (_leftRenderTexture == null)
                return false;

            if (_lowerLeftBinding.IsBound)
            {
                return _lowerLeftBinding.Reassert();
            }

            MeshRenderer renderer = FindMonitorWallRenderer();
            if (renderer == null)
            {
                if (!_loggedLeftMissing)
                {
                    _loggedLeftMissing = true;
                    SurveillanceBootstrap.Log?.LogWarning("[LethalCCTV] Lower-left CCTV monitor renderer Cube.001 not found; using UI overlay fallback only.");
                }
                return false;
            }

            int materialIndex = ResolveLowerLeftMonitorMaterialIndex(renderer);
            if (materialIndex < 0)
                return false;

            _loggedLeftMissing = false;
            return _lowerLeftBinding.Bind(renderer, materialIndex, _leftRenderTexture);
        }

        private static bool BindRightMonitorTexture()
        {
            if (_rightRenderTexture == null)
                return false;

            if (_lowerRightBinding.IsBound)
            {
                bool changed = _lowerRightBinding.Reassert();
                if (_lowerRightAuxBinding.IsBound)
                    changed |= _lowerRightAuxBinding.Restore();
                return changed;
            }

            MeshRenderer cube = FindMonitorWallRenderer();
            int screenIndex = ResolveCubeSecondaryScreenIndex(cube);
            if (cube != null && screenIndex >= 0)
            {
                _loggedRightMissing = false;
                bool changed = _lowerRightBinding.Bind(cube, screenIndex, _rightRenderTexture);
                if (_lowerRightAuxBinding.IsBound)
                    changed |= _lowerRightAuxBinding.Restore();
                return changed;
            }

            if (!_loggedRightMissing)
            {
                _loggedRightMissing = true;
                SurveillanceBootstrap.Log?.LogWarning("[LethalCCTV] Lower-right CCTV monitor Cube.001 secondary screen slot not found; radar monitor will stay vanilla.");
            }
            return false;
        }

        // Confident secondary screen slot on Cube.001: the non-map Unlit screen
        // material. A high score floor keeps this away from the HDRP/Lit bezel slot.
        private static int ResolveCubeSecondaryScreenIndex(MeshRenderer renderer)
        {
            if (renderer == null)
                return -1;

            Material[] materials;
            try { materials = renderer.sharedMaterials; }
            catch { return -1; }

            if (materials.Length < 3)
                return -1;

            int mapIndex = StartOfRound.Instance?.mapScreen != null && StartOfRound.Instance.mapScreen.mesh == renderer
                ? StartOfRound.Instance.mapScreen.materialIndex
                : -1;
            int leftIndex = _lowerLeftBinding.Renderer == renderer ? _lowerLeftBinding.MaterialIndex : -1;

            int bestIndex = -1;
            int bestScore = 199;
            for (int i = 0; i < materials.Length; i++)
            {
                if (i == mapIndex || i == leftIndex)
                    continue;

                Material material = materials[i];
                if (material == null)
                    continue;
                if (material.name != null && material.name.IndexOf("_LethalCCTV_", StringComparison.Ordinal) >= 0)
                    continue;

                int score = 0;
                string shaderName = material.shader != null ? material.shader.name : string.Empty;
                string name = material.name ?? string.Empty;
                if (shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) score += 250;
                if (name.IndexOf("ShipScreen", StringComparison.OrdinalIgnoreCase) >= 0) score += 180;
                if (name.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0) score -= 120;
                if (material.HasProperty("_UnlitColorMap")) score += 120;
                if (material.mainTexture is RenderTexture) score += 70;
                if (shaderName.IndexOf("HDRP/Lit", StringComparison.OrdinalIgnoreCase) >= 0) score -= 180;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static void DumpMonitorDiagnosticsOnce()
        {
            if (_diagnosticsDumped)
                return;
            _diagnosticsDumped = true;

            try
            {
                GameObject wall = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV] --- monitor diagnostics (one-shot) ---");
                if (wall != null)
                {
                    MeshRenderer[] renderers = wall.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        MeshRenderer r = renderers[i];
                        if (r == null) continue;
                        Material[] mats = r.sharedMaterials;
                        string summary = string.Join(", ", Array.ConvertAll(mats, m =>
                            m != null ? m.name + "(" + (m.shader != null ? m.shader.name : "?") + ")" : "null"));
                        SurveillanceBootstrap.Log?.LogInfo($"[LethalCCTV]   {GetPath(r.transform)} slots={mats.Length} [{summary}]");
                    }
                }
                else
                {
                    SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV]   MonitorWall not found.");
                }

                ManualCameraRenderer[] mcrs = UnityEngine.Object.FindObjectsOfType<ManualCameraRenderer>();
                for (int i = 0; i < mcrs.Length; i++)
                {
                    ManualCameraRenderer mcr = mcrs[i];
                    if (mcr == null) continue;
                    SurveillanceBootstrap.Log?.LogInfo(
                        $"[LethalCCTV]   MCR {GetPath(mcr.transform)} mesh={(mcr.mesh != null ? mcr.mesh.name : "null")} " +
                        $"mesh2={(mcr.mesh2 != null ? mcr.mesh2.name : "null")} materialIndex={mcr.materialIndex} enabled={mcr.enabled}");
                }
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV] --- end monitor diagnostics ---");
            }
            catch (Exception ex)
            {
                SurveillanceBootstrap.Log?.LogDebug($"[LethalCCTV] Monitor diagnostics dump failed: {ex.Message}");
            }
        }

        private static MeshRenderer FindLegacyRightMonitorRenderer()
        {
            GameObject exact = GameObject.Find(LowerLeftMonitorPath);
            MeshRenderer exactRenderer = exact != null ? exact.GetComponent<MeshRenderer>() : null;
            if (exactRenderer != null)
                return exactRenderer;

            Transform monitor = StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.Find("ShipModels2b/MonitorWall/Cube.001")
                : null;
            if (monitor != null)
            {
                MeshRenderer renderer = monitor.GetComponent<MeshRenderer>();
                if (renderer != null)
                    return renderer;
            }

            // Last resort: the MCR that paints the lower-right feed knows its own mesh.
            // Only accept it when the mesh actually lives under MonitorWall — the
            // hydraulic door monitor is driven by an MCR too and must stay vanilla.
            StartOfRound sor = StartOfRound.Instance;
            MeshRenderer fromInside = MonitorWallScreenOrNull(sor != null ? sor.insideCameraScreen : null);
            if (fromInside != null)
                return fromInside;
            return MonitorWallScreenOrNull(sor != null ? sor.securityCameraScreen : null);
        }

        private static MeshRenderer MonitorWallScreenOrNull(ManualCameraRenderer driver)
        {
            MeshRenderer renderer = driver != null ? driver.mesh : null;
            if (renderer == null)
                return null;

            MeshRenderer left = FindMonitorWallRenderer();
            if (renderer == left)
                return null;

            string name = renderer.gameObject.name ?? string.Empty;
            if (name.IndexOf("Button", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return null;
            }

            Transform parent = renderer.transform.parent;
            return parent != null && parent.name == "MonitorWall" ? renderer : null;
        }

        private static MeshRenderer FindMonitorWallRenderer()
        {
            GameObject exact = GameObject.Find(LowerLeftMonitorPath);
            MeshRenderer exactRenderer = exact != null ? exact.GetComponent<MeshRenderer>() : null;
            if (exactRenderer != null)
                return exactRenderer;

            Transform monitor = StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null
                ? StartOfRound.Instance.elevatorTransform.Find("ShipModels2b/MonitorWall/Cube.001")
                : null;
            return monitor != null ? monitor.GetComponent<MeshRenderer>() : null;
        }

        private static int ResolveLowerLeftMonitorMaterialIndex(MeshRenderer renderer)
        {
            if (renderer == null)
                return -1;

            Material[] materials;
            try { materials = renderer.sharedMaterials; }
            catch { return -1; }

            int mapIndex = StartOfRound.Instance?.mapScreen != null
                ? StartOfRound.Instance.mapScreen.materialIndex
                : -1;

            if (mapIndex >= 0 && mapIndex < materials.Length)
                return mapIndex;

            return FallbackLowerLeftMaterialIndex >= 0 && FallbackLowerLeftMaterialIndex < materials.Length
                ? FallbackLowerLeftMaterialIndex
                : -1;
        }

        private static int ResolveRightMonitorMaterialIndex(MeshRenderer renderer)
        {
            if (renderer == null)
                return -1;

            Material[] materials;
            try { materials = renderer.sharedMaterials; }
            catch { return -1; }

            if (materials.Length == 0)
                return -1;
            if (materials.Length == 1)
                return 0;

            // The MCR painting this mesh knows the screen's material slot exactly
            // only when this renderer is the primary mesh; mesh2 still uses the
            // primary mesh materialIndex.
            ManualCameraRenderer driver = FindDriverForRenderer(renderer);
            if (driver != null && driver.mesh == renderer && driver.materialIndex >= 0 && driver.materialIndex < materials.Length)
                return driver.materialIndex;

            int mapIndex = StartOfRound.Instance?.mapScreen != null && StartOfRound.Instance.mapScreen.mesh == renderer
                ? StartOfRound.Instance.mapScreen.materialIndex
                : -1;

            int bestIndex = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < materials.Length; i++)
            {
                if (i == mapIndex)
                    continue;

                Material material = materials[i];
                if (material == null)
                    continue;

                int score = 0;
                string shaderName = material.shader != null ? material.shader.name : string.Empty;
                string name = material.name ?? string.Empty;
                if (shaderName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) score += 250;
                if (name.IndexOf("ShipScreen", StringComparison.OrdinalIgnoreCase) >= 0) score += 180;
                if (name.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0) score -= 120;
                if (material.HasProperty("_UnlitColorMap")) score += 120;
                if (material.HasProperty("_BaseColorMap")) score += 60;
                if (material.mainTexture is RenderTexture) score += 70;
                if (shaderName.IndexOf("HDRP/Lit", StringComparison.OrdinalIgnoreCase) >= 0) score -= 180;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static ManualCameraRenderer FindDriverForRenderer(MeshRenderer renderer)
        {
            if (renderer == null)
                return null;

            ManualCameraRenderer[] cameras;
            try { cameras = UnityEngine.Object.FindObjectsOfType<ManualCameraRenderer>(); }
            catch { return null; }

            // Prefer a primary-mesh match: materialIndex always refers to the
            // primary mesh's slots, so a mesh2-only match may carry a wrong index.
            for (int i = 0; i < cameras.Length; i++)
            {
                ManualCameraRenderer camera = cameras[i];
                if (camera != null && camera.mesh == renderer)
                    return camera;
            }

            for (int i = 0; i < cameras.Length; i++)
            {
                ManualCameraRenderer camera = cameras[i];
                if (camera != null && camera.mesh2 == renderer)
                    return camera;
            }

            return null;
        }

    }
}
