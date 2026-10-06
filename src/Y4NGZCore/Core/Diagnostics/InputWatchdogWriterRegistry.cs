using System;
using System.Collections.Generic;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>
    /// One writer-attribution target the local input-state watchdog hooks: an owning type and a
    /// method name on it. The watchdog resolves and patches it; nothing here touches Harmony.
    /// </summary>
    public readonly struct InputWatchdogWriterTarget
    {
        /// <summary>The declaring type, named through <c>typeof</c> by the registering feature.</summary>
        public readonly Type Owner;

        /// <summary>The method name on <see cref="Owner"/> to postfix.</summary>
        public readonly string MethodName;

        /// <summary>
        /// Which feature registered this, for the "target not found" diagnostic line. Purely a
        /// label — the watchdog never branches on it.
        /// </summary>
        public readonly string FeatureLabel;

        public InputWatchdogWriterTarget(Type owner, string methodName, string featureLabel)
        {
            Owner = owner;
            MethodName = methodName;
            FeatureLabel = featureLabel;
        }
    }

    /// <summary>
    /// Where a feature declares the methods of its own that write the local player's
    /// interact-gating flags, so the watchdog can attribute a stuck flag to them.
    ///
    /// <para><b>Why this is a registry and not a table (#612 task 1.4).</b>
    /// <c>LocalInputStateWatchdog.WriterAttributionTargets</c> was one static array holding
    /// <c>typeof</c> references to <c>PestControlLeverPlayerAnimation</c> (Contracted),
    /// three <c>BundyVictim*</c> types (Contracted) and <c>ShipSystemsController</c>
    /// (Ship Systems) side by side. That single array is a compile-time edge from the
    /// watchdog to all three future DLLs at once, and the watchdog is scheduled to move to
    /// Core — where none of those types exist. Inverting it costs each feature one call at
    /// startup and removes the edge entirely: Core names nothing above it, and a feature
    /// that is disabled or absent simply never registers.</para>
    ///
    /// <para><b>The vanilla entries stay in the watchdog.</b> <c>PlayerControllerB</c>,
    /// <c>InteractTrigger</c> and <c>EnemyAI</c> come from Assembly-CSharp, which Core
    /// already references; there is no split reason to invert those, and keeping them inline
    /// keeps the "verified against v81 IL" note next to the thing it verifies.</para>
    ///
    /// <para><b>Registration order does not matter.</b> The watchdog initialises before any
    /// module (<c>Plugin.cs</c> patches it at Awake, deliberately ahead of every
    /// <c>InitializeModule</c> call so a module that strands a flag during its own init is
    /// already observed), so every feature registers <em>after</em> it. The watchdog drains
    /// this registry on each registration once it is live, and drains whatever accumulated
    /// when it initialises. Either order produces the same set of hooks.</para>
    ///
    /// <para>Registration is idempotent per (owner, method): a feature that re-registers after
    /// a soft reload does not double-patch.</para>
    /// </summary>
    public static class InputWatchdogWriterRegistry
    {
        private static readonly List<InputWatchdogWriterTarget> _targets =
            new List<InputWatchdogWriterTarget>();

        private static readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Raised once per newly accepted target. The watchdog subscribes so a registration
        /// arriving after it went live is hooked immediately rather than waiting for a restart.
        /// </summary>
        public static event Action<InputWatchdogWriterTarget> TargetRegistered;

        /// <summary>Every target accepted so far, in registration order.</summary>
        public static IReadOnlyList<InputWatchdogWriterTarget> Targets => _targets;

        /// <summary>
        /// Declare that <paramref name="owner"/>.<paramref name="methodName"/> is a known writer
        /// of the local player's interact-gating flags. Returns false when the target is
        /// malformed or already registered.
        ///
        /// <para><b>Private, and it must stay private.</b> This was public alongside
        /// <see cref="Register(Type, string, params string[])"/>, and the two three-argument
        /// forms — <c>(Type, methodName, featureLabel)</c> and
        /// <c>(Type, featureLabel, methodName)</c> — are indistinguishable at a call site.
        /// C# overload resolution prefers a method's normal form over another's expanded
        /// <c>params</c> form, so every three-argument call silently bound here with the
        /// arguments transposed: <c>Register(typeof(PestControlLeverPlayerAnimation),
        /// "Contracts", "Release")</c> registered a method named <c>"Contracts"</c> and labelled
        /// it <c>"Release"</c>. The target then failed to resolve, degraded to one Debug line,
        /// and #453's attribution quietly lost two of its six writers. Nothing warned: both
        /// parameters are <c>string</c>, both orders compile, and the failure surfaces only in a
        /// log nobody reads until an incident.</para>
        ///
        /// <para>With one public entry point the argument order is unambiguous — the label is
        /// always second, method names always follow — and a transposed call is a compile error
        /// rather than a silent no-op.</para>
        /// </summary>
        private static bool RegisterOne(Type owner, string methodName, string featureLabel)
        {
            if (owner == null || string.IsNullOrWhiteSpace(methodName))
                return false;

            string key = owner.FullName + "::" + methodName;
            if (!_seen.Add(key))
                return false;

            var target = new InputWatchdogWriterTarget(owner, methodName, featureLabel);
            _targets.Add(target);

            Action<InputWatchdogWriterTarget> handler = TargetRegistered;
            if (handler == null)
                return true;

            try
            {
                handler(target);
            }
            catch
            {
                // A diagnostic registration must never be able to fail a feature's startup.
            }

            return true;
        }

        /// <summary>
        /// Declare one or more methods on <paramref name="owner"/> as known writers of the local
        /// player's interact-gating flags. Returns how many were newly accepted.
        ///
        /// <para><b>The only public entry point</b>, deliberately — see
        /// <see cref="RegisterOne"/> for the overload-resolution trap that made a second one
        /// unsafe. Argument order is fixed: owning type, then the registering feature's label,
        /// then every method name.</para>
        /// </summary>
        public static int Register(Type owner, string featureLabel, params string[] methodNames)
        {
            if (owner == null || methodNames == null)
                return 0;

            int accepted = 0;
            for (int i = 0; i < methodNames.Length; i++)
            {
                if (RegisterOne(owner, methodNames[i], featureLabel))
                    accepted++;
            }

            return accepted;
        }

        /// <summary>Test hook: forget every registration and every subscriber.</summary>
        public static void ResetForTests()
        {
            _targets.Clear();
            _seen.Clear();
            TargetRegistered = null;
        }
    }
}
