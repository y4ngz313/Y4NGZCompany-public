using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Client-local receipt observation. Vanilla alone sells, pays, animates and despawns.</summary>
    internal static class DeskSaleHud
    {
        internal const string SuppressionHolder = "y4ngzui-desk-sale";
        internal static readonly DeskSaleReceiptModel Model = new DeskSaleReceiptModel();
        private static ConditionalWeakTable<GrabbableObject[], DeskSalePending> _pending =
            new ConditionalWeakTable<GrabbableObject[], DeskSalePending>();
        private static DeskSaleRenderer _renderer;
        private static Harmony _patchedBy;
        private static bool _installed;
        private static bool _patchesReady;
        private static bool _faultLogged;

        internal static void Install(Harmony harmony)
        {
            if (harmony != null && !ReferenceEquals(_patchedBy, harmony))
            {
                _patchedBy = harmony;
                bool capture = TryPatch(harmony, typeof(CaptureSalePatch));
                bool display = TryPatch(harmony, typeof(DisplaySalePatch));
                TryPatch(harmony, typeof(HudStartPatch));
                _patchesReady = capture && display;
            }
            if (_installed)
                return;
            _installed = true;
            HudSurfaceOwnership.OwnershipChanged += Refresh;
            HudThemePackages.Changed += ThemePackagesChanged;
        }

        internal static void Teardown()
        {
            if (_installed)
            {
                HudSurfaceOwnership.OwnershipChanged -= Refresh;
                HudThemePackages.Changed -= ThemePackagesChanged;
                _installed = false;
            }
            ResetRound();
            DeskSaleRenderer previous = _renderer;
            _renderer = null;
            if (previous != null)
                previous.StandDown();
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        internal static void ResetRound()
        {
            Model.Reset();
            _pending = new ConditionalWeakTable<GrabbableObject[], DeskSalePending>();
            Refresh();
        }

        private static void Refresh()
        {
            if (_renderer != null)
                _renderer.Refresh();
        }

        // #1523 (H2): the active theme or its renderers changed; a bound receipt slot re-resolves.
        private static void ThemePackagesChanged()
        {
            if (_renderer != null)
                _renderer.OnThemePackagesChanged();
        }

        /// <summary>True while a theme draws the receipt and <paramref name="target"/> is under it (the preset walks skip it).</summary>
        internal static bool ThemeOwnsTransform(Transform target) =>
            _renderer != null && target != null && _renderer.ThemeOwns(target);

        private static void Ensure(HUDManager hud)
        {
            if (!_installed || !_patchesReady || hud == null)
                return;
            try
            {
                if (_renderer != null && _renderer.Hud == hud)
                    return;
                DeskSaleRenderer previous = _renderer;
                _renderer = null;
                if (previous != null)
                {
                    previous.StandDown();
                    Model.Reset();
                    _pending = new ConditionalWeakTable<GrabbableObject[], DeskSalePending>();
                }
                GameplayHudHost host = GameplayHudHost.Ensure(hud);
                if (host == null || host.CenterAlertLayer == null)
                    return;
                var root = new GameObject("Y4NGZ_DeskSale", typeof(RectTransform), typeof(CanvasGroup));
                root.transform.SetParent(host.CenterAlertLayer, false);
                _renderer = root.AddComponent<DeskSaleRenderer>();
                _renderer.Initialize(hud, host);
            }
            catch (Exception e)
            {
                if (_renderer != null)
                    _renderer.StandDown();
                _renderer = null;
                LogFault(e);
            }
        }

        internal static void Detached(DeskSaleRenderer renderer)
        {
            // A deferred OnDestroy from a replaced renderer must not clear its successor's receipt.
            if (!ReferenceEquals(_renderer, renderer))
                return;
            _renderer = null;
            Model.Reset();
            _pending = new ConditionalWeakTable<GrabbableObject[], DeskSalePending>();
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        private static void Capture(DepositItemsDesk desk, GrabbableObject[] objectsOnDesk)
        {
            if (!_installed || !_patchesReady || desk == null || objectsOnDesk == null)
                return;
            try
            {
                // The server's list is authoritative but is empty on remote clients. Their array
                // is the exact one vanilla captured before CheckAllPlayersSoldItemsServerRpc.
                IReadOnlyList<GrabbableObject> source = desk.IsServer
                    ? (IReadOnlyList<GrabbableObject>)desk.itemsOnCounter : objectsOnDesk;
                StartOfRound round = StartOfRound.Instance;
                if (source == null || round == null)
                    return;
                var items = new DeskSaleItem[source.Count];
                for (int i = 0; i < items.Length; i++)
                {
                    GrabbableObject item = source[i];
                    if (item == null || item.itemProperties == null)
                        return; // An incomplete snapshot cannot replace the stock receipt.
                    Item type = item.itemProperties;
                    items[i] = new DeskSaleItem(type.GetInstanceID(), type.itemId,
                        type.itemName, type.isScrap, item.scrapValue);
                }
                var snapshot = new DeskSaleSnapshot(items, round.companyBuyingRate);
                DeskSalePending pending = Model.Begin(desk.GetInstanceID(), snapshot);
                // Weak keys correlate the *exact* coroutine argument without retaining sold Unity
                // objects. Snapshot/pending contain only strings, numbers and immutable lines.
                _pending.Remove(objectsOnDesk);
                _pending.Add(objectsOnDesk, pending);
            }
            catch (Exception e)
            {
                LogFault(e);
            }
        }

        private static void Display(HUDManager hud, int creditsEarned, GrabbableObject[] objectsSold)
        {
            if (!_installed || !_patchesReady)
                return;
            try
            {
                Ensure(hud);
                DeskSalePending pending = null;
                if (objectsSold != null)
                {
                    _pending.TryGetValue(objectsSold, out pending);
                    _pending.Remove(objectsSold);
                }
                Model.Present(pending, creditsEarned, Time.time);
                Refresh();
            }
            catch (Exception e)
            {
                Model.Reset();
                Refresh();
                LogFault(e);
            }
        }

        private static bool TryPatch(Harmony harmony, Type patch)
        {
            try
            {
                harmony.CreateClassProcessor(patch).Patch();
                return true;
            }
            catch (Exception e)
            {
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] Desk sale patch {patch.Name} unavailable: {e.Message}");
                return false;
            }
        }

        internal static void LogFault(Exception error)
        {
            if (_faultLogged)
                return;
            _faultLogged = true;
            UiPlugin.Log?.LogWarning($"[Y4NGZUI] Desk receipt stood down: {error.Message}");
        }

        [HarmonyPatch(typeof(HUDManager), "Start")]
        private static class HudStartPatch
        {
            private static void Postfix(HUDManager __instance) => Ensure(__instance);
        }

        [HarmonyPatch(typeof(DepositItemsDesk), "delayedAcceptanceOfItems")]
        private static class CaptureSalePatch
        {
            // Prefix the IEnumerator factory, not MoveNext: the first resume is already too late.
            private static void Prefix(DepositItemsDesk __instance, GrabbableObject[] objectsOnDesk) =>
                Capture(__instance, objectsOnDesk);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.DisplayCreditsEarning))]
        private static class DisplaySalePatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(HUDManager __instance, int creditsEarned, GrabbableObject[] objectsSold) =>
                Display(__instance, creditsEarned, objectsSold);
        }
    }
}
