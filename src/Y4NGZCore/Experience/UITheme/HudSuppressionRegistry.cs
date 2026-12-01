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
//
// #1631: Suppress, Release and ReleaseAll gained overloads ending in a required fadeSeconds. The
// originals keep their exact signatures, because Contracted and Monitor Takeover ship compiled
// against them and may meet a newer Core, and they are the fadeSeconds 0 case: with no fade in
// flight they make the same registry calls with the same effects as before. HudSuppressionFader
// only supplies the clock; every alpha a fade moves is still written in this file.
//
// #1560 (U2): Suppress gained a last overload ending in floorAlpha, so a holder can dim a group (the turret
// focus holds the HUD at 0.18) instead of hiding it. The other overloads are its floor-0 case and do what
// they did; a floor belongs to one holder, lives on the group's snapshot and only ever lowers what a hold shows.

using System.Collections.Generic;
using UnityEngine;
using Y4NGZCore.Modules.Hud;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Well-known holder names, so log lines name the culprit.</summary>
    internal static class HudSuppressionHolders
    {
        internal const string MonitorTakeover = "monitor-takeover";
        internal const string RoundEndReport = "round-end-report";

        /// <summary>A prefab theme hiding the stock view it replaces (#1523).</summary>
        internal const string PrefabTheme = "prefab-theme";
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
            // target is zeroed too. TargetAlpha is vanilla's latest intent: read
            // when the element joins, then kept current by UpdateHeldTarget.
            internal HUDElement Element;
            internal float TargetAlpha;

            // #1560 (U2): the holders that asked to hold this group at a floor rather than 0. Null until the
            // first floor call, so a hold without one allocates nothing and behaves as before. Cleared by the
            // last release; HeldTarget drops a record whose holder released while others hold.
            internal List<HeldFloor> Floors;
        }

        /// <summary>#1560 (U2): one holder's floor on a held group (the floorAlpha overload of Suppress).</summary>
        private struct HeldFloor
        {
            internal string Holder;
            internal float Floor;
        }

        private sealed class ObjectSnapshot
        {
            internal bool WasActive;
        }

        /// <summary>
        /// #1631: one group's timed fade, stepped on unscaled time by <see cref="HudSuppressionFader"/>.
        /// A fade-out runs under a hold toward <see cref="HeldTarget"/> (0 unless every holder asked for a
        /// floor); a fade-in runs after the last release toward
        /// <see cref="RestoreAlpha"/>, with no holder. Each step moves the live alpha toward the target by
        /// its share of the time left, so a reversal, a retarget or another writer's nudge turns the fade
        /// from wherever the alpha is instead of jumping.
        /// </summary>
        private sealed class GroupFade
        {
            internal CanvasGroup Group;
            internal GroupSnapshot Snapshot;
            internal bool Restoring;
            internal float Remaining;
        }

        private static readonly RefCountedSuppressionRegistry<CanvasGroup> GroupRegistry =
            new RefCountedSuppressionRegistry<CanvasGroup>("canvasGroups");

        private static readonly RefCountedSuppressionRegistry<GameObject> ObjectRegistry =
            new RefCountedSuppressionRegistry<GameObject>("gameObjects");

        // #1631: with this little time left a step lands the fade, so float drift never leaves a sliver running.
        private const float SettleSeconds = 1e-4f;

        private static readonly List<GroupFade> Fades = new List<GroupFade>();

        // RestoreGroupFading's duration: the registry calls a restore back without room for one.
        private static float _releaseFadeSeconds;

        // A fade-in's snapshot, adopted by the hold that interrupts it (CaptureHandoff). Capturing there
        // would read the mid-fade alpha: the #451 duelling snapshot again.
        private static GroupSnapshot _handoff;

        // #1560 (U2): the calling holder and its floor, for the apply callbacks to record (RecordPendingFloor):
        // a first hold's snapshot exists only once the registry has captured it.
        private static string _floorHolder;
        private static float _floorAlpha;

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
        internal static void Suppress(CanvasGroup group, string holder, HUDElement element = null) =>
            Suppress(group, holder, element, 0f);

        /// <summary>
        /// #1631: <see cref="Suppress(CanvasGroup, string, HUDElement)"/> with a fade. Input stops at once
        /// and the first hold fades the alpha from its live value to 0 over <paramref name="fadeSeconds"/>
        /// (unscaled); a timed re-assert while that runs joins it without restarting it. 0, a negative,
        /// NaN or infinite value is the instant suppression, which also snaps a running fade-out to 0.
        /// A hold that arrives during a fade-in adopts that fade's snapshot, never the mid-fade alpha.
        /// </summary>
        internal static void Suppress(CanvasGroup group, string holder, HUDElement element, float fadeSeconds) =>
            Suppress(group, holder, element, fadeSeconds, 0f);

        /// <summary>
        /// #1560 (U2): <see cref="Suppress(CanvasGroup, string, HUDElement, float)"/> holding the group at
        /// <paramref name="floorAlpha"/> rather than 0, to dim it rather than hide it. Input stops as for any
        /// hold and <see cref="IsSuppressed"/> is true. The group's held target is 0 while any holder holds
        /// it without a floor (an overload without one, or a floor of 0, a negative or NaN), otherwise the
        /// lowest floor among its holders (1 or more counts as 1), and never above what the last release
        /// would hand back, so a hold never brightens a group that was already dimmer. Fades run toward the
        /// held target instead of 0; the last release restores as ever. A holder's latest call wins: a call
        /// through an overload without a floor drops the floor that holder asked for before.
        ///
        /// <para>A floor holder must re-assert every frame, as Y4NGZUI's HudElementHold does. A settled
        /// re-assert writes the current held target at once (so does a holder joining a settled hold, timed
        /// or not), and that is the only reconcile: the registry runs nothing when a holder other than the
        /// last releases, so after a 0-holder lets go of a group a floor holder still holds, the group stays
        /// at 0 until the floor holder's next re-assert returns it to the floor.</para>
        /// </summary>
        internal static void Suppress(CanvasGroup group, string holder, HUDElement element, float fadeSeconds, float floorAlpha)
        {
            // Unity's == reports a destroyed object as null; the registry compares
            // by reference on purpose, so the live-null check belongs here.
            if (group == null || string.IsNullOrEmpty(holder))
                return;

            bool timed = IsTimed(fadeSeconds);
            GroupFade fade = FindFade(group);
            _floorHolder = holder;
            _floorAlpha = floorAlpha;
            if (fade != null && fade.Restoring)
            {
                // Released, so the registry captures: it is handed the fade-in's snapshot to capture.
                _handoff = fade.Snapshot;
                GroupRegistry.Suppress(group, holder, CaptureHandoff, timed ? ApplyGroupFading : ApplyGroupSuppressed);
                _handoff = null;
                if (timed)
                    BeginFade(fade, false, fadeSeconds);
                else
                    Fades.Remove(fade);
            }
            else if (fade != null)
            {
                // Fading out under a hold: a timed re-assert joins without touching the fade (which steers
                // toward the held target), an instant one snaps to the held target as it always has, which
                // ends the fade.
                if (timed)
                {
                    GroupRegistry.Suppress(group, holder, CaptureGroup, ApplyGroupJoining);
                }
                else
                {
                    Fades.Remove(fade);
                    GroupRegistry.Suppress(group, holder, CaptureGroup, ApplyGroupSuppressed);
                }
            }
            else if (timed && group.alpha > FirstHoldTarget(group, element, floorAlpha) && !GroupRegistry.IsSuppressed(group))
            {
                GroupRegistry.Suppress(group, holder, CaptureGroup, ApplyGroupFading);
                GroupRegistry.TryGetSnapshot(group, out object captured);
                BeginFade(new GroupFade { Group = group, Snapshot = captured as GroupSnapshot }, false, fadeSeconds);
            }
            else
            {
                // Instant, or a timed call with nothing to fade (a settled hold re-asserts as ever).
                GroupRegistry.Suppress(group, holder, CaptureGroup, ApplyGroupSuppressed);
            }
            _floorHolder = null;

            // The element half is whatever the first caller to bring one supplies,
            // which is not necessarily the first caller overall.
            if (element == null || !GroupRegistry.TryGetSnapshot(group, out object stored))
                return;

            if (stored is GroupSnapshot snapshot && snapshot.Element == null)
            {
                snapshot.Element = element;
                snapshot.TargetAlpha = element.targetAlpha;
                // A fade-out keeps the target on the live alpha (ApplyGroupFading says why).
                if (FindFade(group) != null)
                {
                    element.targetAlpha = group.alpha;
                    return;
                }

                // #1560 (U2): from here a floor never goes above vanilla's target, which can sit under the
                // alpha the apply wrote before the element joined. Without a floor both are already 0.
                float held = HeldTarget(group, snapshot);
                element.targetAlpha = held;
                if (group.alpha > held)
                    group.alpha = held;
            }
        }

        /// <summary>
        /// Drop one holder's claim. Returns true when this was the last holder
        /// and the first-observer snapshot was written back.
        /// </summary>
        internal static bool Release(CanvasGroup group, string holder) =>
            Release(group, holder, 0f);

        /// <summary>
        /// #1631: <see cref="Release(CanvasGroup, string)"/> with a fade. The last release hands input
        /// back at once and fades the alpha from its live value to <see cref="RestoreAlpha"/> over
        /// <paramref name="fadeSeconds"/> (unscaled), turning a running fade-out around. 0, a negative,
        /// NaN or infinite value is the instant release.
        /// </summary>
        internal static bool Release(CanvasGroup group, string holder, float fadeSeconds)
        {
            if (group == null || string.IsNullOrEmpty(holder))
                return false;

            if (!IsTimed(fadeSeconds))
                return GroupRegistry.Release(group, holder, RestoreGroup);

            _releaseFadeSeconds = fadeSeconds;
            return GroupRegistry.Release(group, holder, RestoreGroupFading);
        }

        /// <summary>Drop every CanvasGroup claim owned by one holder.</summary>
        internal static int ReleaseAll(string holder) =>
            ReleaseAll(holder, 0f);

        /// <summary>#1631: <see cref="ReleaseAll(string)"/> with the fade <see cref="Release(CanvasGroup, string, float)"/> describes.</summary>
        internal static int ReleaseAll(string holder, float fadeSeconds)
        {
            if (!IsTimed(fadeSeconds))
                return GroupRegistry.ReleaseAll(holder, RestoreGroup);

            _releaseFadeSeconds = fadeSeconds;
            return GroupRegistry.ReleaseAll(holder, RestoreGroupFading);
        }

        internal static bool IsSuppressed(CanvasGroup group) =>
            group != null && GroupRegistry.IsSuppressed(group);

        /// <summary>
        /// #1631: how many holders hold <paramref name="group"/>; 0 while nothing does. Read-only and
        /// allocation-free.
        /// </summary>
        internal static int HolderCount(CanvasGroup group) =>
            group != null ? GroupRegistry.HolderCount(group) : 0;

        /// <summary>
        /// #1631: whether <paramref name="holder"/> is one of the holders on <paramref name="group"/>.
        /// Read-only and allocation-free.
        /// </summary>
        internal static bool IsHeldBy(CanvasGroup group, string holder) =>
            group != null && GroupRegistry.IsHeldBy(group, holder);

        /// <summary>
        /// #1631: whether a timed release's fade-in is still moving <paramref name="group"/>'s alpha to
        /// the hand-back, with or without an element. Read-only and allocation-free.
        /// </summary>
        internal static bool IsFadingIn(CanvasGroup group)
        {
            GroupFade fade = group != null ? FindFade(group) : null;
            return fade != null && fade.Restoring;
        }

        /// <summary>
        /// #1631: whether a timed release's fade-in is still moving <paramref name="group"/> and, through
        /// the snapshot it carries, <paramref name="element"/>'s target to the hand-back. A group-only
        /// fade-in never writes an element's target, so it is false there. Read-only and allocation-free.
        /// </summary>
        internal static bool IsFadingIn(CanvasGroup group, HUDElement element)
        {
            GroupFade fade = group != null && element != null ? FindFade(group) : null;
            return fade != null && fade.Restoring && fade.Snapshot != null
                && ReferenceEquals(fade.Snapshot.Element, element);
        }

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

        /// <summary>
        /// #1560 (U2): the alpha the last release of <paramref name="group"/> hands back (<see cref="RestoreAlpha"/>:
        /// vanilla's latest target for an element-backed group, kept current by <see cref="UpdateHeldTarget"/>, else the
        /// first observer's alpha), while a holder holds the group or its release's fade-in still carries it there, which
        /// answers from that fade's snapshot. A surface that mirrors a held group reads this rather than the live alpha the
        /// hold moves. False, with 0, for a group neither held nor fading in. Read-only and allocation-free.
        /// </summary>
        internal static bool TryGetHandBackAlpha(CanvasGroup group, out float alpha)
        {
            alpha = 0f;
            if (group == null)
                return false;

            GroupSnapshot snapshot = GroupRegistry.TryGetSnapshot(group, out object stored) ? stored as GroupSnapshot : null;
            if (snapshot == null)
            {
                GroupFade fade = FindFade(group);
                snapshot = fade != null && fade.Restoring ? fade.Snapshot : null;
            }

            if (snapshot == null)
                return false;

            alpha = RestoreAlpha(snapshot);
            return true;
        }

        /// <summary>
        /// #1523 (S3): vanilla wrote <paramref name="target"/> to an element whose group a holder
        /// is hiding. The next re-assert puts the live field back on the held target (0, or a #1560 floor
        /// never above this value), so the held snapshot takes the
        /// value instead: the last release then hands back vanilla's latest target (a fade to 0.13,
        /// a ping back to 1) rather than the one it had when the hold began. Holders keep their hold.
        /// No-op returning false when no held snapshot carries the element. Allocation-free.
        /// </summary>
        internal static bool UpdateHeldTarget(HUDElement element, float target)
        {
            if (element == null)
                return false;

            bool held = false;
            for (int i = 0; i < GroupRegistry.SuppressedCount; i++)
            {
                if (GroupRegistry.SnapshotAt(i) is GroupSnapshot snapshot && ReferenceEquals(snapshot.Element, element))
                {
                    snapshot.TargetAlpha = target;
                    held = true;
                }
            }

            // #1631: a fade-in carries a released snapshot, which now heads for vanilla's latest target.
            // It is not a hold, so it does not change the answer.
            for (int i = 0; i < Fades.Count; i++)
            {
                GroupFade fade = Fades[i];
                if (fade.Restoring && ReferenceEquals(fade.Snapshot.Element, element))
                    fade.Snapshot.TargetAlpha = target;
            }
            return held;
        }

        /// <summary>
        /// #1882 (R2b): what a hold saved for <paramref name="group"/>, times <paramref name="factor"/> and clamped to 0..1,
        /// for Y4NGZUI's HUD opacity when the strength the group's stored values carry changes while it is held. Scales
        /// the held snapshot's alpha and, when it carries an element, its saved target, whichever holder took it; after
        /// the last release, the snapshot a running fade-in heads for. A fade-out under the hold carries the held snapshot
        /// itself, which is scaled once, and keeps steering toward the held target. Holders keep their hold, and no live
        /// alpha or target is written. False when the group is neither held nor fading in. Allocation-free.
        /// </summary>
        internal static bool ScaleHeld(CanvasGroup group, float factor)
        {
            if (group == null)
                return false;

            GroupSnapshot held = GroupRegistry.TryGetSnapshot(group, out object stored) ? stored as GroupSnapshot : null;
            if (held != null)
                Scale(held, factor);

            GroupFade fade = FindFade(group);
            bool fadingIn = fade != null && fade.Restoring && fade.Snapshot != null;
            if (fadingIn && !ReferenceEquals(fade.Snapshot, held))
                Scale(fade.Snapshot, factor);
            return held != null || fadingIn;
        }

        private static void Scale(GroupSnapshot snapshot, float factor)
        {
            snapshot.Alpha = Scaled(snapshot.Alpha, factor);
            if (snapshot.Element != null)
                snapshot.TargetAlpha = Scaled(snapshot.TargetAlpha, factor);
        }

        // value x factor inside 0..1, as Mathf.Clamp01 (engine-free for the test projects that link this file).
        private static float Scaled(float value, float factor)
        {
            float scaled = value * factor;
            return scaled < 0f ? 0f : scaled > 1f ? 1f : scaled;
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
        ///
        /// <para>#1789: except a <see cref="HudSuppressionHolders.PrefabTheme"/> claim. This is the
        /// landing failsafe for leaked holds, and a prefab theme's claim is owned by a live attachment
        /// that releases it on Dispose (a destroyed group's claim is dropped by its purge), so it is
        /// never a leak. Its entry loses every other holder but keeps the prefab theme and the first
        /// observer's snapshot, so the registry still writes that snapshot back exactly once, at the
        /// last holder's release. A call that restored nothing stays silent, however many it kept.</para>
        /// </summary>
        internal static void ForceRestoreAll(string reason)
        {
            // #1631: every fade ends here. A fade-in has no holder, so it lands where it was going,
            // alpha and element target; a fade-out is a hold, which the registry restores as before.
            for (int i = 0; i < Fades.Count; i++)
            {
                GroupFade fade = Fades[i];
                if (!fade.Restoring)
                    continue;

                float alpha = RestoreAlpha(fade.Snapshot);
                if (fade.Snapshot.Element != null)
                    fade.Snapshot.Element.targetAlpha = alpha;
                if (fade.Group != null)
                    fade.Group.alpha = alpha;
            }
            Fades.Clear();

            int groups = GroupRegistry.ForceRestoreAllExcept(HudSuppressionHolders.PrefabTheme, RestoreGroup, out int keptGroups);
            int objects = ObjectRegistry.ForceRestoreAllExcept(HudSuppressionHolders.PrefabTheme, RestoreObject, out int keptObjects);
            // #1789: kept prefab-theme claims are not leaks, so they alone never log.
            if (groups == 0 && objects == 0)
                return;
            int kept = keptGroups + keptObjects;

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
                $"canvasGroups={groups}, gameObjects={objects}; kept {kept} prefab-theme claim(s).");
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
            GroupSnapshot snapshot = stored as GroupSnapshot;
            RecordPendingFloor(snapshot);
            if (group == null)
                return;

            // #1560 (U2): 0 unless every holder asked for a floor.
            float held = HeldTarget(group, snapshot);
            group.alpha = held;
            group.interactable = false;
            group.blocksRaycasts = false;
            if (snapshot != null && snapshot.Element != null)
                snapshot.Element.targetAlpha = held;
        }

        private static void RestoreGroup(CanvasGroup group, object stored)
        {
            if (!(stored is GroupSnapshot snapshot))
                return;

            // #1560 (U2): the hold is over and its floors with it.
            snapshot.Floors = null;

            // #1631: an instant restore ends a fade-out running under the hold it releases.
            GroupFade fade = FindFade(group);
            if (fade != null)
                Fades.Remove(fade);

            if (snapshot.Element != null)
                snapshot.Element.targetAlpha = snapshot.TargetAlpha;

            if (group == null)
                return;

            group.alpha = snapshot.Alpha;
            group.interactable = snapshot.Interactable;
            group.blocksRaycasts = snapshot.BlocksRaycasts;
        }

        // #1631: the start of a fade-out. Input stops now and the alpha is the fade's to move. An
        // element's target follows the live alpha instead of dropping to the held target, or HUDManager's
        // own lerp toward it (10 per second, every frame) would end the fade long before fadeSeconds; the
        // fade lands both on the held target. The snapshot is the one instant suppression records.
        private static void ApplyGroupFading(CanvasGroup group, object stored)
        {
            GroupSnapshot snapshot = stored as GroupSnapshot;
            RecordPendingFloor(snapshot);
            if (group == null)
                return;

            group.interactable = false;
            group.blocksRaycasts = false;
            if (snapshot != null && snapshot.Element != null)
                snapshot.Element.targetAlpha = group.alpha;
        }

        // #1560 (U2): a timed re-assert joining a running fade-out writes nothing; the fade steers toward
        // the held target, for which this records the caller's floor.
        private static void ApplyGroupJoining(CanvasGroup group, object stored) =>
            RecordPendingFloor(stored as GroupSnapshot);

        private static object CaptureHandoff(CanvasGroup group) => _handoff;

        // #1631: the last release of a timed Release or ReleaseAll. Input comes back now and the alpha
        // fades from where it is to RestoreAlpha, an element's target following it as on the way out.
        // A destroyed group has nothing to fade and restores as the instant path does, element included.
        private static void RestoreGroupFading(CanvasGroup group, object stored)
        {
            if (!(stored is GroupSnapshot snapshot))
                return;

            // #1560 (U2): the hold is over and its floors with it, so a hold adopting this fade-in starts clean.
            snapshot.Floors = null;

            if (group == null)
            {
                RestoreGroup(group, stored);
                return;
            }

            group.interactable = snapshot.Interactable;
            group.blocksRaycasts = snapshot.BlocksRaycasts;
            if (snapshot.Element != null)
                snapshot.Element.targetAlpha = group.alpha;

            BeginFade(FindFade(group) ?? new GroupFade { Group = group, Snapshot = snapshot }, true, _releaseFadeSeconds);
        }

        // ── Timed fades (#1631) ───────────────────────────────────────────────

        /// <summary>
        /// Steps every timed fade by <paramref name="deltaSeconds"/> and drops those that landed; true
        /// while any still runs. <see cref="HudSuppressionFader"/> is the only caller. Allocation-free.
        /// </summary>
        internal static bool AdvanceFades(float deltaSeconds)
        {
            float delta = deltaSeconds > 0f ? deltaSeconds : 0f;
            for (int i = Fades.Count - 1; i >= 0; i--)
            {
                GroupFade fade = Fades[i];
                GroupSnapshot snapshot = fade.Snapshot;
                CanvasGroup group = fade.Group;
                float alpha = fade.Restoring ? RestoreAlpha(snapshot) : HeldTarget(group, snapshot);

                // A destroyed group is dropped; its element still gets where the fade was going.
                bool landed = group == null || delta >= fade.Remaining - SettleSeconds;
                if (!landed)
                {
                    alpha = group.alpha + (alpha - group.alpha) * (delta / fade.Remaining);
                    fade.Remaining -= delta;
                }

                if (group != null)
                    group.alpha = alpha;
                if (snapshot.Element != null)
                    snapshot.Element.targetAlpha = alpha;
                if (landed)
                    Fades.RemoveAt(i);
            }

            return Fades.Count > 0;
        }

        private static bool IsTimed(float fadeSeconds) => fadeSeconds > 0f && !float.IsInfinity(fadeSeconds);

        private static void BeginFade(GroupFade fade, bool restoring, float seconds)
        {
            fade.Restoring = restoring;
            fade.Remaining = seconds;
            if (!Fades.Contains(fade))
                Fades.Add(fade);
            HudSuppressionFader.Wake();
        }

        private static GroupFade FindFade(CanvasGroup group)
        {
            for (int i = 0; i < Fades.Count; i++)
            {
                if (ReferenceEquals(Fades[i].Group, group))
                    return Fades[i];
            }

            return null;
        }

        /// <summary>
        /// What a last release hands back: vanilla's latest target for an element-backed group, the
        /// first observer's alpha otherwise.
        /// </summary>
        private static float RestoreAlpha(GroupSnapshot snapshot) =>
            snapshot.Element != null ? snapshot.TargetAlpha : snapshot.Alpha;

        // ── Floors (#1560 U2) ─────────────────────────────────────────────────

        // A floor as a held target uses it: 0 for none (0, a negative or NaN), 1 at most.
        private static float FloorOf(float floorAlpha) =>
            floorAlpha > 0f ? (floorAlpha < 1f ? floorAlpha : 1f) : 0f;

        // The held target a first hold takes, its caller being the only holder: the floor, never above what
        // its release would hand back (the element's target, which joins the snapshot, else the live alpha).
        private static float FirstHoldTarget(CanvasGroup group, HUDElement element, float floorAlpha)
        {
            float floor = FloorOf(floorAlpha);
            if (floor <= 0f)
                return 0f;

            float restore = element != null ? element.targetAlpha : group.alpha;
            return restore < floor ? restore : floor;
        }

        /// <summary>
        /// Where the hold keeps <paramref name="group"/>: 0 while any holder has no floor, otherwise the
        /// lowest floor, never above <see cref="RestoreAlpha"/>. First drops the record of a floor holder
        /// that has released while others hold, since the registry runs nothing on that release. Reads the
        /// registry by reference, so a destroyed group mid-fade still answers. Allocation-free.
        /// </summary>
        private static float HeldTarget(CanvasGroup group, GroupSnapshot snapshot)
        {
            List<HeldFloor> floors = snapshot != null ? snapshot.Floors : null;
            if (floors == null || floors.Count == 0)
                return 0f;

            float floor = 1f;
            for (int i = floors.Count - 1; i >= 0; i--)
            {
                if (!GroupRegistry.IsHeldBy(group, floors[i].Holder))
                    floors.RemoveAt(i);
                else if (floors[i].Floor < floor)
                    floor = floors[i].Floor;
            }

            if (floors.Count == 0 || GroupRegistry.HolderCount(group) > floors.Count)
                return 0f;

            float restore = RestoreAlpha(snapshot);
            return restore < floor ? restore : floor;
        }

        // A holder's latest call wins: a floor replaces or adds its record, no floor drops the one it left
        // before. Allocation-free once the hold has its list.
        private static void RecordFloor(GroupSnapshot snapshot, string holder, float floorAlpha)
        {
            float floor = FloorOf(floorAlpha);
            List<HeldFloor> floors = snapshot.Floors;
            if (floors == null)
            {
                if (floor > 0f)
                    snapshot.Floors = new List<HeldFloor> { new HeldFloor { Holder = holder, Floor = floor } };
                return;
            }

            for (int i = 0; i < floors.Count; i++)
            {
                if (floors[i].Holder != holder)
                    continue;

                if (floor > 0f)
                    floors[i] = new HeldFloor { Holder = holder, Floor = floor };
                else
                    floors.RemoveAt(i);
                return;
            }

            if (floor > 0f)
                floors.Add(new HeldFloor { Holder = holder, Floor = floor });
        }

        // The apply callbacks' half of Suppress: the caller's floor goes on the snapshot before anything
        // reads the held target.
        private static void RecordPendingFloor(GroupSnapshot snapshot)
        {
            if (snapshot != null && _floorHolder != null)
                RecordFloor(snapshot, _floorHolder, _floorAlpha);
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
