using System;
using UnityEngine;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// The gameplay camera's local rotation at the CCTV station handback. Vanilla look
/// writes the local pitch from cameraUp every frame, so the handback frame must render
/// cameraUp too, whatever stale pitch, yaw and roll the Interactions teardown left on the
/// camera. MonitorFocus reads the Unity state; the pose is CctvExitCameraPose, compiled
/// directly into this suite.
/// </summary>
internal static class ExitCameraPoseChecks
{
    private const float Tolerance = 0.0001f;

    internal static void Run()
    {
        float[] staleLocalPitches = { 0f, 27.08f, 38.96f };
        float[] cameraUps = { 69.92f, -20f };
        foreach (float stalePitch in staleLocalPitches)
        {
            foreach (float cameraUp in cameraUps)
            {
                Vector3 stale = new Vector3(stalePitch, 359.5f, 359.5f);
                Vector3 exit = CctvExitCameraPose.HandbackLocalEuler(stale, cameraUp, out float residualYaw);
                string label = $"stale {stale} with cameraUp {cameraUp}";
                Check(exit.x == cameraUp,
                    $"The handback camera pitch must be cameraUp, not the stale local pitch ({label} wrote x={exit.x})");
                Check(exit.y == 0f && exit.z == 0f,
                    $"The handback camera local yaw and roll must be zero ({label} wrote {exit})");
                Check(Math.Abs(residualYaw - -0.5f) < Tolerance,
                    $"A 359.5 degree local yaw must fold into the root as -0.5 degrees ({label} folded {residualYaw})");
            }
        }

        Console.WriteLine("CCTV exit camera pose checks passed.");
    }
}
