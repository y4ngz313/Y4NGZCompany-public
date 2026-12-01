using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): a local claim on the whole HUD that is never networked, one instance per holder: the Hide HUD key's
    /// (<see cref="Holder"/>) and the insanity HUD dropout's (<see cref="DropoutHolder"/>). While on it holds,
    /// under its own holder, every stock element group with no exception (<see cref="HudElementHold"/>,
    /// following each element's current group), the theme's quota banner group (which ignores the gameplay HUD host's
    /// root and mirrors stock ancestors, so the gate alone never hides it) and the stock HUD's non-element roots the
    /// caller names. A root without a <see cref="CanvasGroup"/> gets one this holder owns, removed once nothing holds
    /// it and its fade back has landed (<see cref="Pump"/>). A root that is, or holds, the game view or the stock HUD
    /// container is never claimed: a hold there blacks out the game or fights the container's animator. The roots are
    /// collected only when the hold turns on: one the HUD recreates while it is on is claimed by the next turn-on. A HUD
    /// or its container destroyed or replaced under the hold (<see cref="Replaced"/>) is the caller's to release at
    /// once, and the next turn-on takes the new groups and roots. Every release is holder-wide and never force-restores
    /// another holder's claim, and none lands a fade: a death, reset or uninstall during a fade back lets it finish on
    /// its own, and an uninstall leaves the component on a group it added that another holder holds or a fade runs on
    /// (the group ends at its prior alpha). Engine-light (<see cref="CanvasGroup"/>, <see cref="Transform"/>,
    /// AddComponent and Destroy); allocation-free per frame.
    /// </summary>
    internal sealed class HudManualHideHold
    {
        internal const string Holder = "Y4NGZUI.ManualHide";

        /// <summary>The insanity HUD dropout's holder (<c>HudDropout</c>).</summary>
        internal const string DropoutHolder = "Y4NGZUI.InsanityDropout";

        /// <summary>The most non-element roots one hold claims.</summary>
        internal const int MaxRoots = 4;

        private readonly string _holder;
        private readonly HudElementHold _hold;
        // The roots' groups: every one held while on; once off, only the ones this holder added, until Pump removes them.
        private readonly CanvasGroup[] _rootGroups = new CanvasGroup[MaxRoots];
        private readonly bool[] _added = new bool[MaxRoots];
        private int _rootCount;
        private CanvasGroup _quota;
        // The HUD the hold was turned on for and that HUD's stock container (HUDManager.HUDContainer) then, a destroyed
        // container stored as none; both null while off.
        private HUDManager _hud;
        private GameObject _container;

        internal HudManualHideHold(string holder = Holder)
        {
            _holder = holder;
            _hold = new HudElementHold(holder);
        }

        /// <summary>True from <see cref="TurnOn"/> until a release.</summary>
        internal bool On => _hold.Held;

        /// <summary>True while off and a group this holder added still waits for <see cref="Pump"/> to remove it.</summary>
        internal bool Pending => !On && _rootCount > 0;

        /// <summary>
        /// True while on and the HUD it was turned on for is destroyed or is not <paramref name="current"/>
        /// (<c>HUDManager.Instance</c>), or that HUD's stock container (<c>HUDManager.HUDContainer</c>,
        /// <c>IngamePlayerHUD</c>) is destroyed or is no longer the one it had at turn-on. A new HUD's Awake takes the
        /// instance at once and destroys the old HUD only at the end of the frame (HUDManager.cs:583-593), so a tick can
        /// meet a different, live HUD with no tick between that found none, while every claim and root is still the old
        /// HUD's. The container is the manager's serialized field (HUDManager.cs:39), which vanilla only toggles
        /// (ToggleHUD, :2439), so a canvas rebuilt under the same manager shows as that field destroyed or rewired.
        /// Reference comparisons and Unity's null checks.
        /// </summary>
        internal bool Replaced(HUDManager current)
        {
            if (!On)
                return false;
            if (!ReferenceEquals(_hud, current) || _hud == null)
                return true;
            return !ReferenceEquals(_container, Live(current.HUDContainer));
        }

        /// <summary>
        /// Turns the hold on: every stock element group of <paramref name="hud"/>, <paramref name="quota"/> (null without
        /// one) and a group on each of <paramref name="roots"/> (null entries skipped, at most <see cref="MaxRoots"/>)
        /// fade out over <paramref name="fadeSeconds"/>. A root that is, or is an ancestor of,
        /// <paramref name="gameView"/> or <paramref name="hudRoot"/> is left alone, and so is every root while the game
        /// view is unknown.
        /// </summary>
        internal void TurnOn(HUDManager hud, CanvasGroup quota, Transform[] roots, Transform gameView, Transform hudRoot,
            float fadeSeconds)
        {
            _hold.Take(hud, null, null, fadeSeconds);
            _hud = hud;
            _container = hud != null ? Live(hud.HUDContainer) : null;
            DropDestroyed();
            if (roots != null)
            {
                for (int i = 0; i < roots.Length && _rootCount < MaxRoots; i++)
                    ClaimRoot(roots[i], gameView, hudRoot);
            }

            _quota = null;
            Reassert(quota, fadeSeconds);
        }

        /// <summary>
        /// While on, re-asserts every claim, as vanilla's own targetAlpha lerp needs each frame, and keeps the element
        /// hold on each element's current group. <paramref name="quota"/> is the theme's quota banner group now: a
        /// rebuilt host's group is taken and the destroyed one's claim dropped. Nothing while off.
        /// </summary>
        internal void Reassert(CanvasGroup quota, float fadeSeconds)
        {
            if (!On)
                return;

            _hold.Follow(null);
            _hold.Reassert(fadeSeconds);
            if (!ReferenceEquals(quota, _quota))
            {
                HudSuppressionRegistry.Release(_quota, _holder, fadeSeconds);
                _quota = quota;
            }

            HudSuppressionRegistry.Suppress(_quota, _holder, null, fadeSeconds);
            for (int i = 0; i < _rootCount; i++)
                HudSuppressionRegistry.Suppress(_rootGroups[i], _holder, null, fadeSeconds);
        }

        /// <summary>
        /// Lets go of every claim of this holder, fading back over <paramref name="fadeSeconds"/> (0: at once). The groups
        /// this holder added stay tracked for <see cref="Pump"/>. True when the hold was on.
        /// </summary>
        internal bool Release(float fadeSeconds)
        {
            bool wasOn = On;
            _hold.Release(fadeSeconds);
            _quota = null;
            _hud = null;
            _container = null;
            for (int i = _rootCount - 1; i >= 0; i--)
            {
                if (!_added[i] || _rootGroups[i] == null)
                    RemoveAt(i);
            }

            return wasOn;
        }

        /// <summary>
        /// While off, removes each group this holder added once no holder holds it and its fade back has landed; one
        /// another holder still holds waits for that holder. Nothing while on.
        /// </summary>
        internal void Pump()
        {
            if (On)
                return;

            for (int i = _rootCount - 1; i >= 0; i--)
            {
                CanvasGroup group = _rootGroups[i];
                if (group != null && (HudSuppressionRegistry.IsSuppressed(group) || HudSuppressionRegistry.IsFadingIn(group)))
                    continue;

                if (group != null && _added[i])
                    Object.Destroy(group);
                RemoveAt(i);
            }
        }

        /// <summary>
        /// The plugin's teardown: lets go at once and removes each group this holder added that nobody holds and no fade
        /// runs on. One another holder holds, or one still fading back (this holder's fade or another's), keeps its
        /// component and its fade, which ends at the group's prior alpha; it stays tracked, so a <see cref="Pump"/> that
        /// still runs removes it once nothing holds it and the fade has landed.
        /// </summary>
        internal void Teardown()
        {
            Release(0f);
            Pump();
        }

        // A root already tracked (an added group still fading back) keeps its entry; a root without a group gets one.
        private void ClaimRoot(Transform root, Transform gameView, Transform hudRoot)
        {
            if (!Claimable(root, gameView, hudRoot))
                return;

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group != null && IndexOf(group) >= 0)
                return;

            bool added = false;
            if (group == null)
            {
                group = root.gameObject.AddComponent<CanvasGroup>();
                if (group == null)
                    return;
                added = true;
            }

            _rootGroups[_rootCount] = group;
            _added[_rootCount] = added;
            _rootCount++;
        }

        // Unity's IsChildOf is true for the node itself, so this also refuses the game view's and the container's own nodes.
        private static bool Claimable(Transform root, Transform gameView, Transform hudRoot) =>
            root != null
            && gameView != null
            && !gameView.IsChildOf(root)
            && (hudRoot == null || !hudRoot.IsChildOf(root));

        // Unity's fake null (a destroyed object) as a real one: a container already gone at turn-on reads as none, not as
        // replaced, and one destroyed since reads as a change.
        private static GameObject Live(GameObject node) => node != null ? node : null;

        private void DropDestroyed()
        {
            for (int i = _rootCount - 1; i >= 0; i--)
            {
                if (_rootGroups[i] == null)
                    RemoveAt(i);
            }
        }

        private int IndexOf(CanvasGroup group)
        {
            for (int i = 0; i < _rootCount; i++)
            {
                if (ReferenceEquals(_rootGroups[i], group))
                    return i;
            }

            return -1;
        }

        private void RemoveAt(int index)
        {
            _rootCount--;
            for (int i = index; i < _rootCount; i++)
            {
                _rootGroups[i] = _rootGroups[i + 1];
                _added[i] = _added[i + 1];
            }

            _rootGroups[_rootCount] = null;
            _added[_rootCount] = false;
        }
    }
}
