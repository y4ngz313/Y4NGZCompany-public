using System;
using System.Reflection;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Soft bridge to Y4NGZDebugTools' host-side mob-ignore switch: the debugging aid that
    /// marks one client id as "the AI does not react to this player".
    ///
    /// It lived in Contracted as <c>BlacksitePlayerIgnoreBridge</c> and had exactly one
    /// consumer, the Blacksite soldier, which is why the 2026-09-20 playtest still had the
    /// Whistleblower and the CCTV cameras tracking an ignored player (#1159). It is in Core
    /// now because the three consumers sit in two separately shipped plugins, and a second
    /// private copy is what produced the gap in the first place.
    ///
    /// This is not a substitute for <c>EnemyAI.PlayerIsTargetable</c>: vanilla also rejects
    /// players on another floor/world, in a grab, sinking or behind closed ship doors. The
    /// only question answered here is whether the host has switched this client off.
    ///
    /// Host-side read, no replication and no config key: Y4NGZDebugTools owns the state and
    /// every consumer already evaluates its perception on the server. The lookup is latched
    /// once — every plugin assembly is chainloaded long before the first round — and is
    /// deliberately never reset, so the switch survives a round reset like the DebugTools
    /// state it reads. Y4NGZDebugTools absent means nobody is ignored, which is the correct
    /// answer rather than a fallback.
    /// </summary>
    internal static class MobIgnoreBridge
    {
        private const string MobIgnoreStateTypeName =
            "Y4NGZDebugTools.MobIgnoreState, Y4NGZDebugTools";

        private static bool _resolved;
        private static Func<ulong, bool> _isIgnored;

        /// <summary>
        /// True while the host has this client on the debug ignore list. The quiet path -
        /// no Y4NGZDebugTools installed - is a latched bool and a null compare, which is
        /// what lets the per-player perception predicates call it unguarded.
        /// </summary>
        internal static bool IsIgnored(ulong clientId)
        {
            if (!_resolved)
            {
                _resolved = true;
                Bind(Type.GetType(MobIgnoreStateTypeName, throwOnError: false));
            }

            return _isIgnored != null && _isIgnored(clientId);
        }

        /// <summary>
        /// Shape check and delegate creation, kept separate from the type lookup above so
        /// the Core regression can present a stub type instead of installing the real
        /// plugin. A type without a <c>static bool IsIgnored(ulong)</c> leaves the delegate
        /// null, i.e. nobody is ignored.
        /// </summary>
        private static void Bind(Type stateType)
        {
            if (stateType == null)
                return;

            try
            {
                MethodInfo method = stateType.GetMethod(
                    "IsIgnored",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    binder: null,
                    types: new[] { typeof(ulong) },
                    modifiers: null);
                if (method != null && method.ReturnType == typeof(bool))
                {
                    _isIgnored = (Func<ulong, bool>)Delegate.CreateDelegate(
                        typeof(Func<ulong, bool>), method);
                }
            }
            catch
            {
                _isIgnored = null;
            }
        }
    }
}
