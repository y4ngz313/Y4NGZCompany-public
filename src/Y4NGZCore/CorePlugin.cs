using BepInEx;
using BepInEx.Logging;

namespace Y4NGZCore
{
    /// <summary>
    /// Shared runtime services for the Y4NGZ plugin family. Loads before every
    /// plugin that declares a hard dependency on <see cref="PluginGuid"/>.
    ///
    /// #393: Awake-only by design — no Update/LateUpdate, no OnDestroy, so nothing here depends
    /// on BepInEx's shared manager object surviving. If per-frame work or teardown is ever added,
    /// add a self-owned HideAndDontSave + DontDestroyOnLoad host object first (see
    /// <c>LethalCCTV_Host</c> / <c>Y4NGZCompany_Host</c>).
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class CorePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.y4ngz.core";
        public const string PluginName = "Y4NGZCore";
        public const string PluginVersion = "1.0.0";

        public static CorePlugin Instance { get; private set; }

        public static ManualLogSource Log { get; private set; }

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }
    }
}
