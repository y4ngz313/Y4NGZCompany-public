using System;
using System.Reflection;

namespace Y4NGZCompany.Core.Compat
{
    /// <summary>
    /// Soft bridge to Y4NGZDebugTools' host-side mob-ignore switch: the debugging aid that
    /// marks one player as "the AI does not react to this player".
    ///
    /// It lived in Contracted as <c>BlacksitePlayerIgnoreBridge</c> and had exactly one
    /// consumer, the Blacksite soldier, which is why the 2026-09-20 playtest still had the
    /// Whistleblower and the CCTV cameras tracking an ignored player (#1159). It is in Core
    /// now because the three consumers sit in two separately shipped plugins, and a second
    /// private copy is what produced the gap in the first place.
    ///
    /// Identity contract (y4ngz313/Y4NGZPerformance#48): consumers pass the player object,
    /// not its client id. Y4NGZDebugTools' host dummies are extra player slots that borrow
    /// the host's actualClientId, so an id answers for the host and every dummy at once,
    /// and a dummy spawned to be attacked vanished from every AI while the host was
    /// ignored. DebugTools' <c>IsIgnoredPlayer(object)</c>, which matches exactly the
    /// ignored player object, is bound first; <c>IsIgnored(ulong)</c> is the fallback for
    /// DebugTools builds without it and the only answer for callers with no player object.
    ///
    /// This is not a substitute for <c>EnemyAI.PlayerIsTargetable</c>: vanilla also rejects
    /// players on another floor/world, in a grab, sinking or behind closed ship doors. The
    /// only question answered here is whether the host has switched this player off.
    ///
    /// Host-side read, no replication and no config key: Y4NGZDebugTools owns the state and
    /// every consumer already evaluates its perception on the server. The lookup is latched
    /// once — every plugin assembly is chainloaded long before the first round — and is
    /// deliberately never reset, so the switch survives a round reset like the DebugTools
    /// state it reads. Y4NGZDebugTools absent means nobody is ignored, which is the correct
    /// answer rather than a fallback.
    /// </summary>
    internal static partial class MobIgnoreBridge
    {
        private const string MobIgnoreStateTypeName =
            "Y4NGZDebugTools.MobIgnoreState, Y4NGZDebugTools";

        private const string ShapeEffect =
            "the debug mob-ignore switch is read by player id only (host dummies are ignored with the host) or not at all for the session";

        private static bool _resolved;
        private static Func<ulong, bool> _isIgnored;
        private static Func<object, bool> _isIgnoredPlayer;

        /// <summary>
        /// True while the host has this client id on the debug ignore list. Host debug
        /// dummies share the host's actualClientId, so while the host is ignored this is
        /// also true for every dummy: use it only where no player object exists, and ask
        /// <see cref="IsIgnoredPlayer"/> (or the PlayerControllerB overload) everywhere
        /// else. The quiet path - no Y4NGZDebugTools installed - is a latched bool and a
        /// null compare, which is what lets per-player perception predicates call it
        /// unguarded.
        /// </summary>
        internal static bool IsIgnored(ulong clientId)
        {
            EnsureResolved();
            return _isIgnored != null && _isIgnored(clientId);
        }

        /// <summary>
        /// True only for the player object the host has switched off. BCL-typed so the
        /// engine-free regressions execute it; product code calls the PlayerControllerB
        /// overload in MobIgnoreBridge.Players.cs. A Y4NGZDebugTools build without
        /// <c>IsIgnoredPlayer(object)</c> leaves only the id lookup, so there
        /// <paramref name="actualClientId"/> decides and the host's dummies are still
        /// ignored along with the host: that build cannot tell them apart, and neither can
        /// this bridge.
        /// </summary>
        internal static bool IsIgnoredPlayer(object player, ulong actualClientId)
        {
            if (player == null)
                return false;

            EnsureResolved();
            if (_isIgnoredPlayer != null)
                return _isIgnoredPlayer(player);

            return _isIgnored != null && _isIgnored(actualClientId);
        }

        // One latch for every entry point, so the two lookups are always bound together.
        private static void EnsureResolved()
        {
            if (_resolved)
                return;

            _resolved = true;
            Type stateType = Type.GetType(MobIgnoreStateTypeName, throwOnError: false);
            if (stateType == null)
                ReportShape("the type " + MobIgnoreStateTypeName, ShapeEffect);
            Bind(stateType);
        }

        // Writes the changed-shape Warning when Y4NGZDebugTools is loaded; the implementation reaches
        // Core's log, which the off-engine rows that compile this file do not have.
        static partial void ReportShape(string member, string effect);

        /// <summary>
        /// Shape check and delegate creation, kept separate from the type lookup above so
        /// the Core regression can present a stub type instead of installing the real
        /// plugin. Each member is bound on its own: a type without a
        /// <c>static bool IsIgnored(ulong)</c> or <c>static bool IsIgnoredPlayer(object)</c>
        /// leaves only that delegate null, and a failure binding one never drops the other.
        /// </summary>
        private static void Bind(Type stateType)
        {
            if (stateType == null)
                return;

            _isIgnored = BindPredicate<ulong>(stateType, "IsIgnored");
            _isIgnoredPlayer = BindPredicate<object>(stateType, "IsIgnoredPlayer");
            if (_isIgnored == null || _isIgnoredPlayer == null)
            {
                ReportShape(
                    (_isIgnored == null ? "MobIgnoreState.IsIgnored(ulong) returning bool" : "")
                    + (_isIgnored == null && _isIgnoredPlayer == null ? " and " : "")
                    + (_isIgnoredPlayer == null ? "MobIgnoreState.IsIgnoredPlayer(object) returning bool" : ""),
                    ShapeEffect);
            }
        }

        private static Func<T, bool> BindPredicate<T>(Type stateType, string name)
        {
            try
            {
                MethodInfo method = stateType.GetMethod(
                    name,
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    binder: null,
                    types: new[] { typeof(T) },
                    modifiers: null);
                if (method == null || method.ReturnType != typeof(bool))
                    return null;

                return (Func<T, bool>)Delegate.CreateDelegate(typeof(Func<T, bool>), method);
            }
            catch
            {
                return null;
            }
        }
    }
}
