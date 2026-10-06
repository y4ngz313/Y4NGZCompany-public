// HudSuppressionRegistry.cs — one refcounted owner for every HUD element this
// plugin hides. Before #451 the monitor takeover (TakeoverManager.HideHUD) and
// the round-end performance report (ContractPerformanceReportUi) each kept a
// private "saved alpha" snapshot of the SAME CanvasGroups and the SAME hotbar
// GameObjects. Whichever suppressed second recorded the already-zeroed state as
// the value to restore, so the first one to release handed the HUD back
// invisible — permanently, for the rest of the session.
//
// The fix is a single registry: the FIRST observer's state is the snapshot, any
// number of holders may stack on top of it, and the snapshot is written back
// only when the last holder releases. Nothing outside this file may write
// CanvasGroup.alpha (or SetActive) on a shared HUD object.
//
// #610: the refcounting itself is no longer here. It is the neutral primitive
// Y4NGZCore.Modules.Hud.RefCountedSuppressionRegistry<T> — plain BCL, so the
// off-engine harnesses execute the real logic, and so the assemblies the DLL
// split produces share ONE registry rather than reintroducing the duelling
// snapshots at an assembly boundary. What is left here is the Unity half: what
// "suppressed" means for a CanvasGroup, what it means for a GameObject, and the
// HUDElement.targetAlpha wrinkle. The namespace and every member signature are
// unchanged, so no caller and no reflection string moves.
//
// #614 task 3.1: the file itself is now in Y4NGZCore, which is where the split plan's ownership
// table already put it (tests/ModuleLifecycleRegression's AssemblyOverrides has carried
// "Experience/UITheme/HudSuppressionRegistry.cs" = "Core" since #612 task 1.4) and where the
// paragraph above says it has to be. It stayed in Y4NGZCompany until now only because nothing had
// yet needed it across an assembly boundary. Monitor Takeover does: TakeoverManager.HideHUD is one
// of the two holders the whole registry exists to reconcile, and it ships in Y4NGZMonitorTakeover
// now. Leaving the registry in Contracted would have meant either a Takeover -> Contracted
// reference (forbidden by the split) or Monitor Takeover keeping its own private alpha snapshot —
// which is precisely the #451 defect this type was written to delete, reintroduced at the
// boundary the #610 note above predicted.
//
// Namespace and accessibility are unchanged: Y4NGZCompany.Experience.UITheme, internal. Contracted
// keeps compiling against it through Y4NGZCore's InternalsVisibleTo("Y4NGZCompany"), so
// ContractPerformanceReportUi and MoonContractPatches needed no edit at all.

using UnityEngine;
using Y4NGZCore.Modules.Hud;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Well-known holder names, so log lines name the culprit.</summary>
    internal static class HudSuppressionHolders
    {
        internal const string MonitorTakeover = "monitor-takeover";
        internal const string RoundEndReport = "round-end-report";
    }

    /// <summary>
    /// Refcounted suppression of HUD <see cref="CanvasGroup"/>s and HUD
    /// <see cref="GameObject"/>s. Purely local presentation state: no netcode,
    /// no host/client asymmetry, every client runs its own registry.
    /// </summary>
    internal static class HudSuppressionRegistry
    {
        /// <summary>
        /// What a CanvasGroup looked like before anything hid it.
        ///
        /// A class rather than a struct because the <see cref="Element"/> half is
        /// captured lazily: the takeover suppresses without an element, the report
        /// suppresses with one, and whoever brings the element first augments the
        /// snapshot already in the registry. A struct would be copied out and the
        /// augmentation lost.
        /// </summary>
        private sealed class GroupSnapshot
        {
            internal float Alpha;
            internal bool Interactable;
            internal bool BlocksRaycasts;

            // HUDManager lerps canvasGroup.alpha toward HUDElement.targetAlpha
            // every frame, so an element-backed group only stays hidden if the
            // target is zeroed too.
            internal HUDElement Element;
            internal float TargetAlpha;
        }

        private sealed class ObjectSnapshot
        {
            internal bool WasActive;
        }

        private static readonly RefCountedSuppressionRegistry<CanvasGroup> GroupRegistry =
            new RefCountedSuppressionRegistry<CanvasGroup>("canvasGroups");

        private static readonly RefCountedSuppressionRegistry<GameObject> ObjectRegistry =
            new RefCountedSuppressionRegistry<GameObject>("gameObjects");

        internal static int SuppressedGroupCount => GroupRegistry.SuppressedCount;
        internal static int SuppressedObjectCount => ObjectRegistry.SuppressedCount;

        /// <summary>
        /// Who is holding what, for an ownership dump. One line covering both
        /// registries.
        /// </summary>
        internal static string DescribeHolders() =>
            GroupRegistry.Describe() + "; " + ObjectRegistry.Describe();

        // ── CanvasGroups ──────────────────────────────────────────────────────

        /// <summary>
        /// Hide <paramref name="group"/> on behalf of <paramref name="holder"/>.
        /// Idempotent — safe to call every frame as a re-assert.
        /// </summary>
        internal static void Suppress(CanvasGroup group, string holder, HUDElement element = null)
        {
            // Unity's == reports a destroyed object as null; the registry compares
            // by reference on purpose, so the live-null check belongs here.
            if (group == null || string.IsNullOrEmpty(holder))
                return;

            GroupRegistry.Suppress(group, holder, CaptureGroup, ApplyGroupSuppressed);

            // The element half is whatever the first caller to bring one supplies,
            // which is not necessarily the first caller overall.
            if (element == null || !GroupRegistry.TryGetSnapshot(group, out object stored))
                return;

            if (stored is GroupSnapshot snapshot && snapshot.Element == null)
            {
                snapshot.Element = element;
                snapshot.TargetAlpha = element.targetAlpha;
                element.targetAlpha = 0f;
            }
        }

        /// <summary>
        /// Drop one holder's claim. Returns true when this was the last holder
        /// and the first-observer snapshot was written back.
        /// </summary>
        internal static bool Release(CanvasGroup group, string holder) =>
            group != null
            && !string.IsNullOrEmpty(holder)
            && GroupRegistry.Release(group, holder, RestoreGroup);

        /// <summary>Drop every CanvasGroup claim owned by one holder.</summary>
        internal static int ReleaseAll(string holder) =>
            GroupRegistry.ReleaseAll(holder, RestoreGroup);

        internal static bool IsSuppressed(CanvasGroup group) =>
            group != null && GroupRegistry.IsSuppressed(group);

        /// <summary>
        /// The first observer's alpha for a suppressed group. Anything that wants
        /// to animate or hand back a group the registry is already hiding must ask
        /// for this rather than read the live (zeroed) value — reading live is
        /// exactly the dueling-snapshot bug this class exists to prevent.
        /// </summary>
        internal static bool TryGetSnapshotAlpha(CanvasGroup group, out float alpha)
        {
            alpha = 0f;
            if (group == null || !GroupRegistry.TryGetSnapshot(group, out object stored))
                return false;

            if (stored is GroupSnapshot snapshot)
                alpha = snapshot.Alpha;
            return true;
        }

        // ── GameObjects (hotbar icons, control-tip lines) ─────────────────────

        /// <summary>
        /// Deactivate <paramref name="obj"/> on behalf of <paramref name="holder"/>.
        /// Idempotent — safe to call every frame as a re-assert.
        /// </summary>
        internal static void SuppressObject(GameObject obj, string holder)
        {
            if (obj == null || string.IsNullOrEmpty(holder))
                return;

            ObjectRegistry.Suppress(obj, holder, CaptureObject, ApplyObjectSuppressed);
        }

        internal static bool ReleaseObject(GameObject obj, string holder) =>
            obj != null
            && !string.IsNullOrEmpty(holder)
            && ObjectRegistry.Release(obj, holder, RestoreObject);

        /// <summary>Drop every GameObject claim owned by one holder.</summary>
        internal static int ReleaseAllObjects(string holder) =>
            ObjectRegistry.ReleaseAll(holder, RestoreObject);

        // ── Failsafe ──────────────────────────────────────────────────────────

        /// <summary>
        /// Unwind every claim from every holder and hand the HUD back. Reserved
        /// for paths where a holder can no longer be trusted to release (a
        /// discarded round-end report, a scene change mid-sequence). Logs what
        /// it found so a stuck HUD is provable from a log alone.
        /// </summary>
        internal static void ForceRestoreAll(string reason)
        {
            int groups = GroupRegistry.ForceRestoreAll(RestoreGroup);
            int objects = ObjectRegistry.ForceRestoreAll(RestoreObject);
            if (groups == 0 && objects == 0)
                return;

            // #612 task 1.4 (R3): this file moves to Y4NGZCore (plan, "Experience/ (18 files)"),
            // and Core cannot see Y4NGZCompany.Plugin at all — Y4NGZCore has no reference to
            // Y4NGZCompany, in either direction. CoreDiagnostics rather than a ModuleLog feature
            // channel, because after the move this is Core's own code and Core logs through
            // CoreDiagnostics.
            //
            // Caveat, since an earlier note here claimed byte-identical output and that is not
            // quite true: CoreDiagnostics.Log is bound at ContractsBootstrap.cs:138, later than
            // Plugin.Log's binding at Plugin.cs:101, so between those two points this would fall
            // back to Y4NGZCore's own ManualLogSource and carry a different prefix. The old
            // `Plugin.Log?.` also dropped the line entirely if it fired before binding, where
            // this one always emits. Both differences are unreachable in practice — reaching
            // here needs a live HUDManager with suppressed elements, which does not exist during
            // plugin Awake — and neither can NRE, because CoreDiagnostics.Log never returns null.
            Y4NGZCore.CoreDiagnostics.Log.LogWarning(
                $"[HudSuppression] Force-restored every suppressed HUD element ({reason}): " +
                $"canvasGroups={groups}, gameObjects={objects}.");
        }

        // ── Unity half ────────────────────────────────────────────────────────

        private static object CaptureGroup(CanvasGroup group) =>
            new GroupSnapshot
            {
                Alpha = group.alpha,
                Interactable = group.interactable,
                BlocksRaycasts = group.blocksRaycasts,
            };

        private static void ApplyGroupSuppressed(CanvasGroup group, object stored)
        {
            if (group == null)
                return;

            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            if (stored is GroupSnapshot snapshot && snapshot.Element != null)
                snapshot.Element.targetAlpha = 0f;
        }

        private static void RestoreGroup(CanvasGroup group, object stored)
        {
            if (!(stored is GroupSnapshot snapshot))
                return;

            if (snapshot.Element != null)
                snapshot.Element.targetAlpha = snapshot.TargetAlpha;

            if (group == null)
                return;

            group.alpha = snapshot.Alpha;
            group.interactable = snapshot.Interactable;
            group.blocksRaycasts = snapshot.BlocksRaycasts;
        }

        private static object CaptureObject(GameObject obj) =>
            new ObjectSnapshot { WasActive = obj.activeSelf };

        private static void ApplyObjectSuppressed(GameObject obj, object stored)
        {
            if (obj != null)
                obj.SetActive(false);
        }

        private static void RestoreObject(GameObject obj, object stored)
        {
            if (obj != null && stored is ObjectSnapshot snapshot)
                obj.SetActive(snapshot.WasActive);
        }
    }
}
