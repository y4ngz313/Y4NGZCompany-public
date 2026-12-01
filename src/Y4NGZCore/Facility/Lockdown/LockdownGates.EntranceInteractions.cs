using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using Y4NGZCore.Diagnostics;
namespace Y4NGZCompany.Facility.Lockdown
{
    internal sealed partial class LockdownGates
    {
        private const double EntranceInteractionMillisecondsPerSlice = 2d;

        private readonly HashSet<InteractTrigger> _hiddenEntranceTriggerSet = new HashSet<InteractTrigger>();
        private readonly List<EntranceInteractionState> _hiddenEntranceInteractions = new List<EntranceInteractionState>();
        private Coroutine _entranceHideCoroutine;
        /// <summary>True only once the sliced sweep has actually hidden every endpoint.</summary>
        private bool _entranceInteractionsHidden;

        /// <summary>True from the moment a sweep starts until the lockdown clears or it is cancelled.</summary>
        private bool _entranceHideRequested;

        private void DisableInteriorEntranceInteractions()
        {
            // Two callers reach this per lockdown - SetLockdown on the transition, and Update
            // again on the frame the gates finish preparing. Restarting the sweep there would stop
            // an in-flight coroutine and re-run the whole scene census for no gain, so the first
            // sweep owns the job for the lifetime of this lockdown. Only clearing the lockdown
            // (RestoreInteriorEntranceInteractions) releases the latch, which is also what lets a
            // cancelled sweep be started again by the next one.
            if (_entranceHideRequested)
                return;

            _entranceHideRequested = true;
            _entranceHideCoroutine = StartCoroutine(DisableInteriorEntranceInteractionsOverFrames());
        }

        /// <summary>
        /// Hides the entrance interactions on the same sliced stage machine the gate preparation
        /// uses: the scene lookups get their own stage, then endpoints are hidden a
        /// slice at a time under <see cref="EntranceInteractionMillisecondsPerSlice"/>. The hide
        /// completes a couple of frames after the lockdown transition.
        /// </summary>
        private IEnumerator DisableInteriorEntranceInteractionsOverFrames()
        {
            // StartCoroutine runs synchronously up to the first yield, so defer every scene lookup
            // and leave the lockdown transition frame itself paying nothing.
            yield return null;

            long censusStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            // One trigger census for every endpoint in this sweep instead of one per endpoint.
            InteractTrigger[] census = FindObjectsOfType<InteractTrigger>();
            List<EntranceTeleport> entrances = FindAllEntrances();
            LogSlowGatePreparationStep("entrance-census", -1, ElapsedGatePreparationMilliseconds(censusStarted));
            yield return null;

            int entranceIndex = 0;
            while (entranceIndex < entrances.Count)
            {
                long sliceStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                while (entranceIndex < entrances.Count)
                {
                    HideEntranceInteractions(entrances[entranceIndex], census);
                    entranceIndex++;
                    if (ElapsedGatePreparationMilliseconds(sliceStarted) >= EntranceInteractionMillisecondsPerSlice)
                        break;
                }

                LogSlowGatePreparationStep("entrance-hide", -1, ElapsedGatePreparationMilliseconds(sliceStarted));
                if (entranceIndex < entrances.Count)
                    yield return null;
            }

            _entranceHideCoroutine = null;
            // Only now are the endpoints actually blocked. Callers that read
            // _entranceInteractionsHidden must not believe that during the sliced window above.
            _entranceInteractionsHidden = true;
            if (_hiddenEntranceInteractions.Count > 0)
                Log?.LogInfo($"[{Tag}] Containment lockdown hid {_hiddenEntranceInteractions.Count} entrance interaction(s) across both endpoint sides.");
            else if (entrances.Count > 0 && LogGate.Once("Y4NGZCore.Lockdown.entrancePromptsNotFound"))
            {
                Log?.LogWarning(
                    $"[{Tag}] Containment lockdown found no entrance interaction to hide; players can still see the enter prompt at the entrances; " +
                    "check the entrance triggers near each EntranceTeleport.");
            }
        }

        private void HideEntranceInteractions(EntranceTeleport entrance, InteractTrigger[] census)
        {
            foreach (InteractTrigger trigger in FindEntranceInteractionTriggers(entrance, census))
            {
                // The census spans several frames, so a trigger can have been destroyed since
                // it was collected; the null test below is what keeps that safe.
                if (trigger == null || !_hiddenEntranceTriggerSet.Add(trigger))
                    continue;

                _hiddenEntranceInteractions.Add(new EntranceInteractionState(trigger));
                trigger.interactable = false;
                trigger.hoverTip = string.Empty;
                trigger.disabledHoverTip = string.Empty;
                trigger.enabled = false;
            }
        }

        private void RestoreInteriorEntranceInteractions()
        {
            if (_entranceHideCoroutine != null)
            {
                StopCoroutine(_entranceHideCoroutine);
                _entranceHideCoroutine = null;
            }

            // Released before the early return below: a sweep cancelled with nothing hidden yet
            // still has to be restartable by the next lockdown.
            _entranceHideRequested = false;

            if (!_entranceInteractionsHidden && _hiddenEntranceInteractions.Count == 0)
                return;

            int restored = 0;
            for (int i = 0; i < _hiddenEntranceInteractions.Count; i++)
            {
                if (_hiddenEntranceInteractions[i].Restore())
                    restored++;
            }

            _hiddenEntranceInteractions.Clear();
            _hiddenEntranceTriggerSet.Clear();
            _entranceInteractionsHidden = false;
            if (restored > 0)
                Log?.LogInfo($"[{Tag}] Containment lockdown restored {restored} entrance interaction(s) across both endpoint sides.");
        }

        /// <summary>The census is taken once per DisableInteriorEntranceInteractions
        /// sweep and passed down explicitly. The sweep is sliced across frames, so every consumer
        /// null-tests each entry before touching it.</summary>
        private static IEnumerable<InteractTrigger> FindEntranceInteractionTriggers(
            EntranceTeleport entrance,
            InteractTrigger[] census)
        {
            if (entrance == null)
                yield break;

            var seen = new HashSet<InteractTrigger>();
            foreach (Transform root in GetEntranceTriggerRoots(entrance))
            {
                if (root == null)
                    continue;

                InteractTrigger[] triggers = root.GetComponentsInChildren<InteractTrigger>(true);
                for (int i = 0; i < triggers.Length; i++)
                {
                    InteractTrigger trigger = triggers[i];
                    if (trigger != null && seen.Add(trigger))
                        yield return trigger;
                }
            }

            Vector3 entrancePosition = GetEntrancePosition(entrance);
            // Without a caller-supplied census the scan runs here once per endpoint; the sweep
            // passes one census for every endpoint so a moon with several fire exits pays it once.
            InteractTrigger[] nearbyTriggers = census ?? FindObjectsOfType<InteractTrigger>();
            for (int i = 0; i < nearbyTriggers.Length; i++)
            {
                InteractTrigger trigger = nearbyTriggers[i];
                if (trigger == null || !seen.Add(trigger))
                    continue;

                if (LooksLikeEntranceInteraction(trigger, entrancePosition))
                    yield return trigger;
            }
        }

        private static List<Transform> GetEntranceTriggerRoots(EntranceTeleport entrance)
        {
            var roots = new List<Transform>();
            if (entrance == null)
                return roots;

            AddUniqueRoot(roots, entrance.transform);
            AddUniqueRoot(roots, entrance.entrancePoint);
            return roots;
        }

        private static void AddUniqueRoot(List<Transform> roots, Transform root)
        {
            if (root == null)
                return;

            for (int i = 0; i < roots.Count; i++)
            {
                if (roots[i] == root)
                    return;
            }

            roots.Add(root);
        }

        private static bool LooksLikeEntranceInteraction(InteractTrigger trigger, Vector3 entrancePosition)
        {
            if (trigger == null || trigger.transform == null)
                return false;

            if (HorizontalDistance(trigger.transform.position, entrancePosition) > 4.25f)
                return false;

            string descriptor = GetInteractionDescriptor(trigger);
            return descriptor.Contains("door") ||
                descriptor.Contains("entrance") ||
                descriptor.Contains("exit") ||
                descriptor.Contains("enter") ||
                descriptor.Contains("leave");
        }

        private static string GetInteractionDescriptor(InteractTrigger trigger)
        {
            if (trigger == null)
                return string.Empty;

            return (
                trigger.name + " " +
                (trigger.gameObject != null ? trigger.gameObject.name : string.Empty) + " " +
                (trigger.hoverTip ?? string.Empty) + " " +
                (trigger.disabledHoverTip ?? string.Empty) + " " +
                GetHierarchyNames(trigger.transform, 3)).ToLowerInvariant();
        }
    }
}
