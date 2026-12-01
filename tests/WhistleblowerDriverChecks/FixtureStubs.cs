// #1702 S14: the one plugin type the production Whistleblower loader and driver reach outside their own
// files. run.ps1 copies this into the fixture project's Assets/Production beside
// WhistleblowerAnimationDriver.cs, WhistleblowerVisualAssets.cs, WhistleblowerVanillaRigAssets.cs and
// WhistleblowerFugitivePolicy.cs. Nothing else from the plugin is compiled there, so a driver that still
// reads ContractAssetLoader's Mixamo clips does not compile and the run fails at FAIL COMPILE.
using System.Runtime.CompilerServices;
using UnityEngine;

// The production types are internal; the Editor fixture (Assembly-CSharp-Editor) reads them.
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace Y4NGZCompany.Bootstrap
{
    internal static class ContractsBootstrap
    {
        internal static FixtureLog Log = new FixtureLog();
    }

    // Stands in for the BepInEx ManualLogSource: writes to the Unity log and counts what the production
    // code reports, so a row can require a quiet load.
    internal sealed class FixtureLog
    {
        internal int Infos { get; private set; }
        internal int Warnings { get; private set; }
        internal int Errors { get; private set; }

        internal void LogInfo(object message)
        {
            Infos++;
            Debug.Log("[Contracts] " + message);
        }

        internal void LogDebug(object message)
        {
            Debug.Log("[Contracts] " + message);
        }

        internal void LogWarning(object message)
        {
            Warnings++;
            Debug.LogWarning("[Contracts] " + message);
        }

        internal void LogError(object message)
        {
            Errors++;
            Debug.LogError("[Contracts] " + message);
        }
    }
}
