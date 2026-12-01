using Y4NGZCore.Interop;

namespace Y4NGZCompany.Core.Compat
{
    internal static partial class MobIgnoreBridge
    {
        // Y4NGZDebugTools is found by assembly-qualified type name; its BepInEx GUID is the one the
        // load receipts list for this bridge.
        internal const string DebugToolsGuid = "com.y4ngz.debugtools";

        static partial void ReportShape(string member, string effect) =>
            PluginPresence.WarnShapeChanged(
                Y4NGZCore.CorePlugin.Log,
                "Y4NGZCore.Compat",
                nameof(MobIgnoreBridge),
                DebugToolsGuid,
                member,
                effect,
                Y4NGZCore.CorePlugin.PluginName,
                Y4NGZCore.CorePlugin.PluginVersion);
    }
}
