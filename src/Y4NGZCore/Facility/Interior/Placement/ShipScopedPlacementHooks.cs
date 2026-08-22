using System;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Resolves the current authored world pose for a ship-scoped placement kind,
    /// so an editor can start its ghost where the object actually spawns.
    /// </summary>
    public delegate bool ShipScopedSavedPoseResolver(
        string objectKind,
        string objectId,
        out Vector3 worldPosition,
        out Quaternion worldRotation);

    /// <summary>
    /// #582 — registration points for authored placements that live on the SHIP
    /// rather than in a dungeon tile (the CCTV sticky note anchor). The authored
    /// interior store is tile-local by schema — flowName / dungeonFingerprint /
    /// tileName keys — so ship poses cannot pass through it; they persist in the
    /// owning plugin's own ship-relative profile instead. Follows the same shape
    /// as <see cref="InteriorFixtureHooks"/>: LethalCCTV subscribes at bootstrap,
    /// Y4NGZCompany's debug API invokes, and with LethalCCTV absent every call is
    /// inert — correct, because then there is no station to author against.
    /// </summary>
    public static class ShipScopedPlacementHooks
    {
        /// <summary>
        /// Persists the pose of <c>sourceTransform</c> (an editor ghost, in world
        /// space) as the authored spawn pose for the kind. Returns a user-facing
        /// status message.
        /// </summary>
        public static Func<string, string, Transform, string, string> SaveHandler { get; set; }

        /// <summary>Current authored (saved-or-default) world pose for the kind.</summary>
        public static ShipScopedSavedPoseResolver SavedPoseResolver { get; set; }

        /// <summary>
        /// Removes the authored record so the kind falls back to its code default.
        /// Returns a user-facing status message.
        /// </summary>
        public static Func<string, string, string> DeleteHandler { get; set; }

        public static string Save(string objectKind, string objectId, Transform sourceTransform, string metadataJson)
        {
            Func<string, string, Transform, string, string> handler = SaveHandler;
            if (handler == null)
                return "save failed: no ship-scoped placement handler registered (is LethalCCTV loaded?)";

            try
            {
                return handler(objectKind, objectId, sourceTransform, metadataJson)
                       ?? "save failed: handler declined the kind";
            }
            catch (Exception ex)
            {
                Y4NGZCore.CoreDiagnostics.Log?.LogWarning(
                    $"[Placement] Ship-scoped save handler failed for kind '{objectKind}': {ex.GetType().Name}: {ex.Message}");
                return "save failed: " + ex.Message;
            }
        }

        public static bool TryGetSavedPose(string objectKind, string objectId, out Vector3 worldPosition, out Quaternion worldRotation)
        {
            worldPosition = Vector3.zero;
            worldRotation = Quaternion.identity;

            ShipScopedSavedPoseResolver resolver = SavedPoseResolver;
            if (resolver == null)
                return false;

            try
            {
                return resolver(objectKind, objectId, out worldPosition, out worldRotation);
            }
            catch (Exception ex)
            {
                Y4NGZCore.CoreDiagnostics.Log?.LogWarning(
                    $"[Placement] Ship-scoped pose resolver failed for kind '{objectKind}': {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        public static string Delete(string objectKind, string objectId)
        {
            Func<string, string, string> handler = DeleteHandler;
            if (handler == null)
                return "delete failed: no ship-scoped placement handler registered (is LethalCCTV loaded?)";

            try
            {
                return handler(objectKind, objectId) ?? "delete failed: handler declined the kind";
            }
            catch (Exception ex)
            {
                Y4NGZCore.CoreDiagnostics.Log?.LogWarning(
                    $"[Placement] Ship-scoped delete handler failed for kind '{objectKind}': {ex.GetType().Name}: {ex.Message}");
                return "delete failed: " + ex.Message;
            }
        }
    }
}
