using System;

namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// "Is the local player piloting the ship turret from its console right now?" — one bit,
    /// published by whoever owns the console focus, read by whoever hides the HUD over it.
    ///
    /// <para><b>Why this exists (#1560 U2).</b> Ship Systems owns the turret console's local
    /// focus (its focus machine: Claiming, Operating, every way out). The HUD hide while the
    /// player looks through the console belongs to Y4NGZUI, which is optional, or to a Ship
    /// Systems stock-HUD fallback when Y4NGZUI is absent. Ship Systems never references
    /// Y4NGZUI.</para>
    ///
    /// <para><b>Why a signal and not a capability provider.</b> The same reasoning as
    /// <see cref="TerminalUseSignal"/>: a fact that changes twice per console visit and that
    /// consumers must be told about, from a publisher that does not know or care whether anyone
    /// is listening. A provider interface would make the HUD the thing being resolved, and a
    /// missing HUD would then have to be handled at the focus site.</para>
    ///
    /// <para><b>No publisher:</b> <see cref="IsFocused"/> is false and nothing is raised — no
    /// turret console means nobody is piloting it. <b>No subscriber:</b> publishing is a cheap
    /// no-op.</para>
    ///
    /// <para>Client-local. Nothing here replicates: whether <em>this</em> player is at the
    /// console is a local fact, and other peers' HUDs are theirs.</para>
    /// </summary>
    public static class TurretFocusSignal
    {
        /// <summary>
        /// The turret-focus HUD hide's fade time, both ways, for Y4NGZUI's turret hold and its own
        /// layers. #1523 (S2): the hide is a full one (alpha 0) and only while the shared Hide HUD at
        /// stations setting is on; the Ship Systems stock fallback fades over the same 0.18 s through
        /// Core's station HUD hold.
        /// </summary>
        public const float HudFadeSeconds = 0.18f;

        private static bool _focused;

        /// <summary>
        /// Raised when <see cref="IsFocused"/> changes, with the new value. Not raised for a
        /// repeated set of the same value.
        /// </summary>
        public static event Action<bool> Changed;

        /// <summary>True while the local player is focused on the turret console.</summary>
        public static bool IsFocused => _focused;

        /// <summary>
        /// Publishes the console's focused/unfocused state. Idempotent for an unchanged value.
        /// A throwing subscriber is contained so one listener cannot strand the flag for another.
        /// </summary>
        public static void Set(bool focused)
        {
            if (_focused == focused)
                return;

            _focused = focused;

            Action<bool> handlers = Changed;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)callback)(focused);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "hud.turretFocusSignal",
                        $"[TurretFocusSignal] A subscriber threw: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Session teardown. The console publishes <c>true</c> when the focus begins and
        /// <c>false</c> on every way out; a console destroyed without its exit running would leave
        /// the flag latched <c>true</c>: the HUD would stay dimmed into the next lobby, and because
        /// <see cref="Set"/> returns early on an unchanged value the next focus would publish
        /// nothing, so only that focus's exit would bring the HUD back.
        ///
        /// <para>Subscribers are kept, unlike <see cref="ResetForTests"/>: they belong to the
        /// plugins, not to the session. Nothing is raised when the flag was already false.</para>
        /// </summary>
        public static void Reset()
        {
            if (!_focused)
                return;

            Set(false);
        }

        /// <summary>
        /// Forgets the flag and every subscriber. For off-engine regression harnesses; the
        /// shipped runtime never calls it.
        /// </summary>
        public static void ResetForTests()
        {
            _focused = false;
            Changed = null;
        }
    }
}
