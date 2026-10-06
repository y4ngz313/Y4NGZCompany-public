namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// The named-message registration rule, as pure arithmetic on two references.
    ///
    /// <para>Split out of <see cref="NamedMessageRegistration"/> so it can be executed by the
    /// off-engine regression harness. The rest of that class needs NGO types and cannot be
    /// linked into a plain .NET test project; this decision needs nothing from NGO, and it is
    /// the one line that #435 turned on — so it is worth being able to test directly rather
    /// than inferring it from a grep of the call site.</para>
    /// </summary>
    public static class NamedMessageLatch
    {
        /// <summary>
        /// True when the handlers must be registered now: there is a live messaging manager and
        /// it is not the one they are already attached to.
        ///
        /// <para>False means either there is nothing to register against yet, or the handlers
        /// are already on the right manager — the every-tick case.</para>
        ///
        /// <para><b>Why the live manager and not the NetworkManager (#435).</b> NGO builds a
        /// fresh <c>CustomMessagingManager</c> on every <c>StartHost</c>/<c>StartClient</c>,
        /// while <c>NetworkManager.Singleton</c> lives for the whole process. Comparing the
        /// NetworkManager therefore answers "already registered" in the <em>second</em> lobby of
        /// a session, and every handler it guards silently stops receiving: the session works,
        /// then a rehost breaks it, with no error anywhere.</para>
        ///
        /// <para>Reference identity, not equality: two distinct managers must never compare
        /// equal, whatever a future NGO version does to <c>Equals</c>.</para>
        /// </summary>
        public static bool ShouldRelatch(object liveMessagingManager, object latchedMessagingManager)
        {
            return liveMessagingManager != null
                && !ReferenceEquals(liveMessagingManager, latchedMessagingManager);
        }
    }
}
