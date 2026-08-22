using BepInEx.Bootstrap;

namespace Y4NGZCompany.Core.Compat
{
    public static class Y4NGZUpgradesCompat
    {
        public const string PLUGIN_GUID = "com.y4ngz.upgrades";

        // Assembly simple name, used to scope reflection lookups to the one assembly
        // that can own the type instead of scanning every loaded assembly.
        public const string ASSEMBLY_NAME = "Y4NGZUpgrades";

        private static readonly bool _isLoaded = Chainloader.PluginInfos.ContainsKey(PLUGIN_GUID);

        public static bool IsLoaded => _isLoaded;

        public static void Initialize()
        {
            if (!_isLoaded) return;
            InitializeImpl();
        }

        // Isolated soft-dep init (SKILL.md "Soft dependency pattern").
        // Presence only — the companion mod's members are reached by reflection at
        // their own call sites, so nothing is resolved here.
        private static void InitializeImpl()
        {
        }
    }
}
