using System;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Registration points that let a plugin owning interior fixtures take part in flows
    /// driven by another plugin.
    ///
    /// Both hooks existed as direct calls into <c>InteriorSupportSpawner</c> before #393, when
    /// the spawner and its callers lived in one assembly. The spawner moved to LethalCCTV with
    /// the mainframe and Company Stash it spawns, while the two callers stayed in
    /// Y4NGZCompany, so the calls became registrations: LethalCCTV subscribes at bootstrap,
    /// Y4NGZCompany invokes, and with LethalCCTV absent both are inert - which is correct,
    /// because then there are no CCTV fixtures to reserve for or preview.
    /// </summary>
    public static class InteriorFixtureHooks
    {
        /// <summary>
        /// Raised immediately before a companion-mod placement request is built, so a plugin
        /// holding an already-spawned fixture can reserve its footprint first. Without this
        /// the request could be granted a pose that overlaps a fixture the placement service
        /// has never been told about.
        /// </summary>
        public static event Action BeforeExternalPlacementRequest;

        /// <summary>
        /// Builds an editor preview object for an authored placement kind this plugin does not
        /// own. Returns null for kinds it does not handle, which is also what an unregistered
        /// factory returns. Arguments are the normalized kind and the raw metadata JSON.
        /// </summary>
        public static Func<string, string, GameObject> FixturePreviewFactory { get; set; }

        /// <summary>
        /// Invokes <see cref="BeforeExternalPlacementRequest"/>. Each handler is isolated: a
        /// subscriber that throws must not fail the placement request that triggered it.
        /// </summary>
        public static void RaiseBeforeExternalPlacementRequest()
        {
            Action handlers = BeforeExternalPlacementRequest;
            if (handlers == null)
                return;

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception ex)
                {
                    Y4NGZCore.CoreDiagnostics.Log?.LogWarning(
                        $"[Placement] Pre-request fixture reservation hook failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Calls <see cref="FixturePreviewFactory"/> if one is registered, swallowing failures
        /// so a broken preview never takes down the debug command that asked for it.
        /// </summary>
        public static GameObject CreateFixturePreview(string kind, string metadataJson)
        {
            Func<string, string, GameObject> factory = FixturePreviewFactory;
            if (factory == null)
                return null;

            try
            {
                return factory(kind, metadataJson);
            }
            catch (Exception ex)
            {
                Y4NGZCore.CoreDiagnostics.Log?.LogWarning(
                    $"[Placement] Fixture preview factory failed for kind '{kind}': {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }
    }
}
