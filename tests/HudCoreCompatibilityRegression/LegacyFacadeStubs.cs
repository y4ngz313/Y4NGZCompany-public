using BepInEx.Logging;

// #1523 S1: the one Contracted symbol the linked legacy facade (LegacyUiThemeProbeSurface.cs) reads outside Core:
// its pause-menu signal warns through Plugin.Log. No logger is installed, as before Contracted's Awake.
namespace Y4NGZCompany
{
    internal static class Plugin
    {
        internal static ManualLogSource Log { get; private set; }
    }
}
