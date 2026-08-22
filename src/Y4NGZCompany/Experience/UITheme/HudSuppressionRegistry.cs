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

using System;
using System.Collections.Generic;
using UnityEngine;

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
        private sealed class GroupEntry
        {
            internal CanvasGroup Group;
            internal float Alpha;
            internal bool Interactable;
            internal bool BlocksRaycasts;

            // HUDManager lerps canvasGroup.alpha toward HUDElement.targetAlpha
            // every frame, so an element-backed group only stays hidden if the
            // target is zeroed too. Captured lazily: the takeover suppresses
            // without an element, the report suppresses with one, and whoever
            // brings the element first owns its snapshot.
            internal HUDElement Element;
            internal float TargetAlpha;

            internal readonly HashSet<string> Holders =
                new HashSet<string>(StringComparer.Ordinal);
        }

        private sealed class ObjectEntry
        {
            internal GameObject Object;
            internal bool WasActive;

            internal readonly HashSet<string> Holders =
                new HashSet<string>(StringComparer.Ordinal);
        }

        private static readonly List<GroupEntry> Groups = new List<GroupEntry>();
        private static readonly List<ObjectEntry> Objects = new List<ObjectEntry>();

        internal static int SuppressedGroupCount => Groups.Count;
        internal static int SuppressedObjectCount => Objects.Count;

        // ── CanvasGroups ──────────────────────────────────────────────────────

        /// <summary>
        /// Hide <paramref name="group"/> on behalf of <paramref name="holder"/>.
        /// Idempotent — safe to call every frame as a re-assert.
        /// </summary>
        internal static void Suppress(CanvasGroup group, string holder, HUDElement element = null)
        {
            if (group == null || string.IsNullOrEmpty(holder))
                return;

            GroupEntry entry = FindGroup(group);
            if (entry == null)
            {
                entry = new GroupEntry
                {
                    Group = group,
                    Alpha = group.alpha,
                    Interactable = group.interactable,
                    BlocksRaycasts = group.blocksRaycasts,
                };
                Groups.Add(entry);
            }

            if (entry.Element == null && element != null)
            {
                entry.Element = element;
                entry.TargetAlpha = element.targetAlpha;
            }

            entry.Holders.Add(holder);
            ApplySuppressed(entry);
        }

        /// <summary>
        /// Drop one holder's claim. Returns true when this was the last holder
        /// and the first-observer snapshot was written back.
        /// </summary>
        internal static bool Release(CanvasGroup group, string holder)
        {
            if (group == null || string.IsNullOrEmpty(holder))
                return false;

            for (int i = Groups.Count - 1; i >= 0; i--)
            {
                GroupEntry entry = Groups[i];
                if (entry.Group != group)
                    continue;

                entry.Holders.Remove(holder);
                if (entry.Holders.Count > 0)
                    return false;

                RestoreGroup(entry);
                Groups.RemoveAt(i);
                return true;
            }

            return false;
        }

        /// <summary>Drop every CanvasGroup claim owned by one holder.</summary>
        internal static int ReleaseAll(string holder)
        {
            if (string.IsNullOrEmpty(holder))
                return 0;

            int restored = 0;
            for (int i = Groups.Count - 1; i >= 0; i--)
            {
                GroupEntry entry = Groups[i];
                if (!entry.Holders.Remove(holder))
                    continue;
                if (entry.Holders.Count > 0)
                    continue;

                RestoreGroup(entry);
                Groups.RemoveAt(i);
                restored++;
            }

            return restored;
        }

        internal static bool IsSuppressed(CanvasGroup group)
        {
            return group != null && FindGroup(group) != null;
        }

        /// <summary>
        /// The first observer's alpha for a suppressed group. Anything that wants
        /// to animate or hand back a group the registry is already hiding must ask
        /// for this rather than read the live (zeroed) value — reading live is
        /// exactly the dueling-snapshot bug this class exists to prevent.
        /// </summary>
        internal static bool TryGetSnapshotAlpha(CanvasGroup group, out float alpha)
        {
            GroupEntry entry = group != null ? FindGroup(group) : null;
            alpha = entry != null ? entry.Alpha : 0f;
            return entry != null;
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

            ObjectEntry entry = FindObject(obj);
            if (entry == null)
            {
                entry = new ObjectEntry
                {
                    Object = obj,
                    WasActive = obj.activeSelf,
                };
                Objects.Add(entry);
            }

            entry.Holders.Add(holder);
            obj.SetActive(false);
        }

        internal static bool ReleaseObject(GameObject obj, string holder)
        {
            if (obj == null || string.IsNullOrEmpty(holder))
                return false;

            for (int i = Objects.Count - 1; i >= 0; i--)
            {
                ObjectEntry entry = Objects[i];
                if (entry.Object != obj)
                    continue;

                entry.Holders.Remove(holder);
                if (entry.Holders.Count > 0)
                    return false;

                RestoreObject(entry);
                Objects.RemoveAt(i);
                return true;
            }

            return false;
        }

        /// <summary>Drop every GameObject claim owned by one holder.</summary>
        internal static int ReleaseAllObjects(string holder)
        {
            if (string.IsNullOrEmpty(holder))
                return 0;

            int restored = 0;
            for (int i = Objects.Count - 1; i >= 0; i--)
            {
                ObjectEntry entry = Objects[i];
                if (!entry.Holders.Remove(holder))
                    continue;
                if (entry.Holders.Count > 0)
                    continue;

                RestoreObject(entry);
                Objects.RemoveAt(i);
                restored++;
            }

            return restored;
        }

        // ── Failsafe ──────────────────────────────────────────────────────────

        /// <summary>
        /// Unwind every claim from every holder and hand the HUD back. Reserved
        /// for paths where a holder can no longer be trusted to release (a
        /// discarded round-end report, a scene change mid-sequence). Logs what
        /// it found so a stuck HUD is provable from a log alone.
        /// </summary>
        internal static void ForceRestoreAll(string reason)
        {
            int groups = Groups.Count;
            int objects = Objects.Count;
            if (groups == 0 && objects == 0)
                return;

            for (int i = Groups.Count - 1; i >= 0; i--)
                RestoreGroup(Groups[i]);
            Groups.Clear();

            for (int i = Objects.Count - 1; i >= 0; i--)
                RestoreObject(Objects[i]);
            Objects.Clear();

            Plugin.Log?.LogWarning(
                $"[HudSuppression] Force-restored every suppressed HUD element ({reason}): " +
                $"canvasGroups={groups}, gameObjects={objects}.");
        }

        // ── Internals ─────────────────────────────────────────────────────────

        private static GroupEntry FindGroup(CanvasGroup group)
        {
            for (int i = 0; i < Groups.Count; i++)
            {
                if (Groups[i].Group == group)
                    return Groups[i];
            }

            return null;
        }

        private static ObjectEntry FindObject(GameObject obj)
        {
            for (int i = 0; i < Objects.Count; i++)
            {
                if (Objects[i].Object == obj)
                    return Objects[i];
            }

            return null;
        }

        private static void ApplySuppressed(GroupEntry entry)
        {
            CanvasGroup group = entry.Group;
            if (group == null)
                return;

            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            if (entry.Element != null)
                entry.Element.targetAlpha = 0f;
        }

        private static void RestoreGroup(GroupEntry entry)
        {
            if (entry == null)
                return;

            if (entry.Element != null)
                entry.Element.targetAlpha = entry.TargetAlpha;

            CanvasGroup group = entry.Group;
            if (group == null)
                return;

            group.alpha = entry.Alpha;
            group.interactable = entry.Interactable;
            group.blocksRaycasts = entry.BlocksRaycasts;
        }

        private static void RestoreObject(ObjectEntry entry)
        {
            if (entry?.Object == null)
                return;

            entry.Object.SetActive(entry.WasActive);
        }
    }
}
