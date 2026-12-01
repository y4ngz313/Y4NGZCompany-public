using System;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// The drop-off rows' presenter: binds the <see cref="HudSurface.PickupRows"/> slot on the gameplay HUD host while
    /// Y4NGZUI owns the surface, posts the row the theme's scrap drop-off hands it (<see cref="Post"/>), and hides every
    /// row, waiting ones included, when the local player dies, the dead are revived or the ship leaves. Local only:
    /// nothing here is networked.
    /// </summary>
    internal static class PickupRowsHud
    {
        private static readonly HudSurfaceSlot Slot = new HudSurfaceSlot(HudSurface.PickupRows);
        private static readonly PickupRowsLane Lane = new PickupRowsLane();
        private static Harmony _patchedBy;
        private static bool _subscribed;
        private static bool _warned;
        // The host the slot is bound on, and the attachment on it that has the lane.
        private static GameplayHudHost _host;
        private static IHudPickupRowsView _view;

        internal static void Install(Harmony harmony)
        {
            if (harmony != null && !ReferenceEquals(harmony, _patchedBy))
            {
                _patchedBy = harmony;
                try { harmony.PatchAll(typeof(PickupRowsPatches)); }
                catch (Exception e) { Warn(e); }
            }
            if (_subscribed)
                return;
            _subscribed = true;
            HudSurfaceOwnership.OwnershipChanged += OnChanged;
            HudThemePackages.Changed += OnChanged;
        }

        internal static void Teardown()
        {
            if (_subscribed)
            {
                _subscribed = false;
                HudSurfaceOwnership.OwnershipChanged -= OnChanged;
                HudThemePackages.Changed -= OnChanged;
            }
            Unbind();
        }

        /// <summary>Leaving a lobby: every row goes and the slot lets go; the next HUD binds afresh.</summary>
        internal static void ResetForSession()
        {
            Clear();
            Unbind();
        }

        /// <summary>Hides every row at once, with no exit.</summary>
        internal static void Clear()
        {
            try { _view?.Clear(); }
            catch (Exception e) { Warn(e); }
        }

        /// <summary>
        /// A row for an item just dropped off at the ship; dropped while no view is bound. The lane is found again first:
        /// the prompt overlay builds the ControlTips prefab after the HUD binds, so a ceiling found at bind or on a theme
        /// change may not exist yet.
        /// </summary>
        internal static void Post(in HudPickupRowItem item)
        {
            if (_view == null)
                return;
            try
            {
                // A host destroyed with its canvas takes the attachment with it.
                if (Slot.SyncIfChanged())
                    AdoptView();
                IHudPickupRowsView view = _view;
                if (view == null)
                    return;
                Lane.Resolve();
                view.Post(item);
            }
            catch (Exception e) { Warn(e); }
        }

        private static void OnHudStart(HUDManager hud)
        {
            try
            {
                Sync(hud != null && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.PickupRows)
                    ? GameplayHudHost.Ensure(hud)
                    : null);
            }
            catch (Exception e) { Warn(e); }
        }

        private static void OnChanged()
        {
            try { Sync(GameplayHudHost.Instance); }
            catch (Exception e) { Warn(e); }
        }

        private static void OnLayoutChanged()
        {
            try { Lane.Resolve(); }
            catch (Exception e) { Warn(e); }
        }

        // Bound on the host only while Y4NGZUI owns the surface; a new host rebinds empty, a theme change re-resolves
        // the renderer (a different one disposes the attachment, its instance and its rows), and either finds the lane
        // again for the rows still shown. Each post finds it once more before its row goes in.
        private static void Sync(GameplayHudHost host)
        {
            if (host == null || !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.PickupRows))
            {
                Unbind();
                return;
            }
            if (!ReferenceEquals(host, _host))
            {
                Unbind();
                _host = host;
                // A destroyed host clears every LayoutChanged handler, so each bind subscribes again.
                GameplayHudHost.LayoutChanged += OnLayoutChanged;
                Slot.Bind(host.transform);
            }
            else
            {
                Slot.SyncIfChanged();
            }
            Lane.Resolve();
            AdoptView();
        }

        // A new attachment gets the lane.
        private static void AdoptView()
        {
            var view = Slot.Attachment as IHudPickupRowsView;
            if (ReferenceEquals(view, _view))
                return;
            _view = view;
            view?.SetLane(Lane);
        }

        private static void Unbind()
        {
            if ((object)_host != null)
                GameplayHudHost.LayoutChanged -= OnLayoutChanged;
            _host = null;
            _view = null;
            Slot.Unbind();
            Lane.Forget();
        }

        private static void Warn(Exception e)
        {
            if (_warned)
                return;
            _warned = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Drop-off rows failed (further failures are not logged): {e}");
        }

        /// <summary>
        /// The rows' lane on the Hairline HUD: the tip cards' lane (the Notifications prefab's <c>Tips</c>) is the floor
        /// and the prompt's lines (the ControlTips prefab's <c>Lines</c>, under the prompt overlay's prefab host) the
        /// ceiling. Found on bind, theme, ownership and layout changes (so a shown row follows a layout change) and
        /// before each post (the prompt's prefab may be built after the HUD binds); a lane destroyed since (its prefab
        /// rebuilt) is found once more, and a second loss leaves it missing until the next of those. The rows' attachment
        /// measures what it hands back. Allocation-free per read.
        /// </summary>
        private sealed class PickupRowsLane : IHudPickupLane
        {
            private RectTransform _floor;
            private RectTransform _ceiling;
            private bool _refound;

            internal void Resolve()
            {
                Find();
                _refound = false;
            }

            internal void Forget()
            {
                _floor = null;
                _ceiling = null;
            }

            public void Read(out RectTransform floor, out RectTransform ceiling)
            {
                Revalidate();
                floor = Shown(_floor) ? _floor : null;
                ceiling = Shown(_ceiling) ? _ceiling : null;
            }

            private void Revalidate()
            {
                if (!Lost(_floor) && !Lost(_ceiling))
                    return;
                if (!_refound)
                {
                    _refound = true;
                    Find();
                    return;
                }
                if (Lost(_floor))
                    _floor = null;
                if (Lost(_ceiling))
                    _ceiling = null;
            }

            private void Find()
            {
                Transform notifications = GameplayHudHost.PrefabInstance(HudSurface.Notifications);
                _floor = notifications != null
                    ? notifications.Find(HudPrefabContract.NotificationPath.Tips) as RectTransform
                    : null;

                // The ControlTips layer holds the prompt overlay's prefab host; its last child is the newest instance.
                Transform promptHost = GameplayHudHost.PrefabInstance(HudSurface.ControlTips);
                Transform controlTips = promptHost != null && promptHost.childCount > 0
                    ? promptHost.GetChild(promptHost.childCount - 1)
                    : null;
                _ceiling = controlTips != null
                    ? controlTips.Find(HudPrefabContract.ControlTipsPath.Lines) as RectTransform
                    : null;
            }

            // Found once, destroyed since.
            private static bool Lost(RectTransform lane) => (object)lane != null && lane == null;

            private static bool Shown(RectTransform lane) => lane != null && lane.gameObject.activeInHierarchy;
        }

        [HarmonyPatch]
        private static class PickupRowsPatches
        {
            // Last, so it sees the ownership NativePlayerHudStartPatch resolved.
            [HarmonyPatch(typeof(HUDManager), "Start")]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void StartPostfix(HUDManager __instance) => OnHudStart(__instance);

            // Vanilla kills only on the owner's live call, so a dead local player after it is a death that just happened.
            [HarmonyPatch(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer))]
            [HarmonyPostfix]
            private static void KillPlayerPostfix(PlayerControllerB __instance)
            {
                if (HotbarRenderer.IsLocalPlayer(__instance) && __instance.isPlayerDead)
                    Clear();
            }

            [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ReviveDeadPlayers))]
            [HarmonyPostfix]
            private static void ReviveDeadPlayersPostfix() => Clear();

            [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
            [HarmonyPostfix]
            private static void ShipLeavePostfix() => Clear();
        }
    }
}
