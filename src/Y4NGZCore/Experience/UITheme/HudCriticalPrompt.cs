using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// #1631 (SB1): a prompt the player must see, such as an escape prompt. A producer calls <see cref="Begin"/> while
    /// its prompt is up and <see cref="End"/> when it comes down; while any owner is active Y4NGZUI keeps the control
    /// tips at full under every <c>[Elements] Control Tips</c> and <c>[Idle Fade] Control Tips</c> value: Never is lifted
    /// and no idle fade dims or hides them. Keyed by owner name (ordinal): each owner counts once, a repeated Begin is idempotent, an
    /// End for an owner that never began is a no-op, and a null or empty owner is ignored. Cleared when a new
    /// HUDManager starts. Client-local presentation state: no netcode, every client runs its own. Without Y4NGZUI
    /// nothing reads it, so a producer may call it unconditionally.
    /// </summary>
    public static class HudCriticalPrompt
    {
        private static readonly HashSet<string> Owners = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Raised when <see cref="Active"/> flips, so every Y4NGZUI reader (the Never hold, the idle fades) re-reads it in
        /// the same frame instead of polling. One throwing listener does not stop the others.
        /// </summary>
        internal static event Action Changed;

        /// <summary>True while at least one owner's prompt is up.</summary>
        public static bool Active => Owners.Count > 0;

        /// <summary>Marks <paramref name="owner"/>'s prompt as up.</summary>
        public static void Begin(string owner)
        {
            if (string.IsNullOrEmpty(owner) || !Owners.Add(owner))
                return;
            if (Owners.Count == 1)
                RaiseChanged();
        }

        /// <summary>Marks <paramref name="owner"/>'s prompt as down.</summary>
        public static void End(string owner)
        {
            if (string.IsNullOrEmpty(owner) || !Owners.Remove(owner))
                return;
            if (Owners.Count == 0)
                RaiseChanged();
        }

        /// <summary>A new HUDManager started: every owner's prompt belonged to the HUD that is gone.</summary>
        internal static void Clear()
        {
            if (Owners.Count == 0)
                return;
            Owners.Clear();
            RaiseChanged();
        }

        private static void RaiseChanged()
        {
            Action handlers = Changed;
            if (handlers == null)
                return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)callback)();
                }
                catch (Exception)
                {
                    // A broken listener cannot block another.
                }
            }
        }
    }
}
