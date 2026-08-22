using System;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Power;

namespace Y4NGZCompany.ShipSystems.Layout
{
    public static class ShipSystemsApi
    {
        public static bool HasUpgrade(string upgradeName)
        {
            if (!TryParseUpgrade(upgradeName, out ShipUpgradeId id)) return false;
            return ShipSystemsController.Instance != null && ShipSystemsController.Instance.HasUpgrade(id);
        }

        public static bool HasBodycamsUpgrade()
        {
            return HasUpgrade(nameof(ShipUpgradeId.Bodycams));
        }

        public static bool HasCctvTerminalUpgrade()
        {
            return HasUpgrade(nameof(ShipUpgradeId.CCTVTerminal));
        }

        public static bool HasTurretUpgrade()
        {
            return HasUpgrade(nameof(ShipUpgradeId.Turret));
        }

        public static bool IsShipPowerOnline()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller == null || (controller.ShipPowerOnline && !controller.BatteryBroken);
        }

        public static bool IsRestoreObjectiveActive()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null && controller.RestoreObjectiveActive;
        }

        public static bool IsBatteryBroken()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null && controller.BatteryBroken;
        }

        public static string GetRestoreItemDisplayName()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null ? controller.RestoreItemDisplayName : "apparatus";
        }

        public static string GetRestoreRecoveryObjectiveText()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null ? controller.RestoreRecoveryObjectiveText : "Recover the apparatus";
        }

        public static bool IsAnyPlayerHoldingRestoreItem()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null && controller.IsAnyPlayerHoldingRestoreItem();
        }

        public static float GetPowerFraction()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller == null || controller.PowerCapacity <= 0f) return 1f;
            return Math.Max(0f, Math.Min(1f, controller.Power / controller.PowerCapacity));
        }

        public static float GetPowerCapacity()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return controller != null ? Math.Max(1f, controller.PowerCapacity) : 100f;
        }

        public static string GetCurrentLayoutName()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            return (controller != null ? controller.GetComputedLayout() : ShipLayoutType.Vanilla).ToString();
        }

        public static bool TrySpendTurretShotPower()
        {
            return ShipSystemsController.Instance != null &&
                   ShipSystemsController.Instance.TrySpendTurretShotPower();
        }

        public static void NoteTurretShotAccepted()
        {
            ShipSystemsController.Instance?.PredictAcceptedTurretShotPowerSpend();
        }

        public static bool IsPowerMonitorDisplayEnabled()
        {
            return ShipSystemsBootstrap.EnablePowerMonitorDisplay == null || ShipSystemsBootstrap.EnablePowerMonitorDisplay.Value;
        }

        public static bool IsFuelSystemEnabled()
        {
            return ShipSystemsController.IsFuelSystemEnabled();
        }

        /// <summary>
        /// Whether the fuel monitor face draws its live readout. The face's
        /// overlay panel now exists regardless (issue #564: an unclaimed face
        /// was skipped by every wall-wide event) — false means the panel is the
        /// empty framed placeholder, not that the screen is absent. Delegates
        /// to the controller's content flag so this answer and the panel can
        /// never disagree; before the controller exists it falls back to the
        /// raw config with the historical null-means-enabled default.
        /// </summary>
        public static bool IsFuelMonitorDisplayEnabled()
        {
            ShipSystemsController controller = ShipSystemsController.Instance;
            if (controller != null)
                return controller.FuelMonitorDisplayContentEnabled;

            return IsFuelSystemEnabled() &&
                   (ShipSystemsBootstrap.EnableFuelMonitorDisplay == null || ShipSystemsBootstrap.EnableFuelMonitorDisplay.Value);
        }

        public static ShipFuelQuote GetFuelQuoteForRoute(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon)
        {
            ShipSystemsController controller = GetController();
            if (controller == null)
                return UnavailableFuelQuote();

            var request = new ShipFuelRouteRequest(routeIndex, levelId, moonName, riskTier, constellationKey, constellationName, isCompanyMoon);
            return controller.GetFuelQuote(request, FuelRouteConstellationIndexCache.GetRouteIndexes(request.ConstellationKey));
        }

        public static ShipFuelQuote GetRouteFuelQuote(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon)
        {
            return GetFuelQuoteForRoute(routeIndex, levelId, moonName, riskTier, constellationKey, constellationName, isCompanyMoon);
        }

        public static bool TryReserveFuelForRoute(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon,
            out ShipFuelQuote quote)
        {
            ShipSystemsController controller = GetController();
            if (controller == null)
            {
                quote = UnavailableFuelQuote();
                return true;
            }

            var request = new ShipFuelRouteRequest(routeIndex, levelId, moonName, riskTier, constellationKey, constellationName, isCompanyMoon);
            int[] constellationRouteIndexes = FuelRouteConstellationIndexCache.GetRouteIndexes(request.ConstellationKey);
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer)
            {
                quote = controller.GetFuelQuote(request, constellationRouteIndexes);
                return quote.IsAffordable;
            }

            return controller.TryReserveFuelForRoute(request, constellationRouteIndexes, out quote);
        }

        public static bool ReserveRouteFuel(
            int routeIndex,
            int levelId,
            string moonName,
            string riskTier,
            string constellationKey,
            string constellationName,
            bool isCompanyMoon,
            out ShipFuelQuote quote)
        {
            return TryReserveFuelForRoute(routeIndex, levelId, moonName, riskTier, constellationKey, constellationName, isCompanyMoon, out quote);
        }

        public static bool CommitReservedFuelRoute(int routeIndex)
        {
            ShipSystemsController controller = GetController();
            return controller != null && controller.CommitReservedFuelRouteIndex(routeIndex);
        }

        public static void CancelReservedFuelRoute()
        {
            GetController()?.CancelReservedFuelRoute();
        }

        public static float GetFuelFraction()
        {
            ShipSystemsController controller = GetController();
            if (controller == null || controller.FuelCapacity <= 0f)
                return 1f;
            return Math.Max(0f, Math.Min(1f, controller.Fuel / controller.FuelCapacity));
        }

        public static float GetFuelCapacity()
        {
            ShipSystemsController controller = GetController();
            return controller != null ? Math.Max(1f, controller.FuelCapacity) : ShipFuelConfig.TankSize;
        }

        public static float GetConstellationEntryFuelCost(string constellationName)
        {
            return ShipFuelConfig.GetConstellationEntryFuelCost(constellationName);
        }

        public static float GetMoonFuelCostForConstellation(string constellationName, bool isCompanyMoon)
        {
            return ShipFuelConfig.GetMoonFuelCostForConstellation(constellationName, isCompanyMoon);
        }

        public static int GetFuelSourceFillCount()
        {
            return ShipFuelConfig.SourceFillCount;
        }

        public static int GetFilledPumpFuelAmount()
        {
            return Mathf.RoundToInt(ShipFuelConfig.PumpFuelAmount);
        }

        public static void ForceRebindPowerDisplay()
        {
            GetController()?.ForceRebindPowerDisplay();
        }

        public static bool TryRollBatterySabotageTarget(EnemyAI enemy)
        {
            return BatterySabotageDirector.TryRollBatteryTarget(enemy);
        }

        public static bool TryForceBatterySabotageTarget(EnemyAI enemy)
        {
            return BatterySabotageDirector.TryForceBatteryTarget(enemy);
        }

        public static bool IsBatterySabotageTargetActive(EnemyAI enemy)
        {
            return BatterySabotageDirector.IsBatteryTargetActive(enemy);
        }

        public static bool TryGetBatterySabotageDestination(EnemyAI enemy, out Vector3 destination)
        {
            return BatterySabotageDirector.TryGetBatteryDestination(enemy, out destination);
        }

        public static bool TryGetBatterySabotageInterruptTarget(EnemyAI enemy, out PlayerControllerB player)
        {
            return BatterySabotageDirector.TryGetInterruptTarget(enemy, out player);
        }

        public static bool ShouldReleaseBatterySabotageInterrupt(EnemyAI enemy, PlayerControllerB player)
        {
            return BatterySabotageDirector.ShouldReleaseInterrupt(enemy, player);
        }

        public static void ClearBatterySabotageInterrupt(EnemyAI enemy)
        {
            BatterySabotageDirector.ClearInterrupt(enemy);
        }

        public static void BeginExternalMonitorTakeover()
        {
            BeginExternalMonitorTakeover(null);
        }

        public static void BeginExternalMonitorTakeover(Texture takeoverTexture)
        {
            ShipSystemsController.Instance?.SetExternalMonitorTakeoverActive(true, takeoverTexture);
        }

        public static void UpdateExternalMonitorTakeoverTexture(Texture takeoverTexture)
        {
            ShipSystemsController.Instance?.UpdateExternalMonitorTakeoverTexture(takeoverTexture);
        }

        public static void EndExternalMonitorTakeover()
        {
            ShipSystemsController.Instance?.SetExternalMonitorTakeoverActive(false, null);
        }

        public static string DumpMonitorWallFaceMap()
        {
            return ShipSystemsController.Instance?.MonitorFaceMap?.Describe() ??
                "monitor face map is unavailable";
        }

        public static bool SetMonitorWallFaceDebugPaint(bool enabled)
        {
            var map = ShipSystemsController.Instance?.MonitorFaceMap;
            if (map == null)
                return false;

            bool result = map.SetDebugPaint(enabled, out string detail);
            ShipSystemsBootstrap.Log?.LogInfo(
                $"[LGUShipSystems.MonitorRow.Debug] {detail} (enabled={enabled}, success={result}).");
            return result;
        }

        // Large-monitors-only (Cube.001) takeover used by CCTV. Unlike the
        // full-wall variant above, this leaves the fuel/quota/deadline
        // physical overlays on the small monitors running.
        public static void BeginPrimaryMonitorTakeover()
        {
            ShipSystemsController.Instance?.SetPrimaryMonitorTakeoverActive(true);
        }

        public static bool IsPrimaryMonitorTakeoverActive()
        {
            return ShipSystemsController.Instance?.IsPrimaryMonitorTakeoverActive == true;
        }

        /// <summary>
        /// Holds every claim-owned ship monitor in a coordinated Company
        /// broadcast for the length of a quota reward. Nothing resumes normal
        /// content until <see cref="EndQuotaPresentation"/> runs.
        /// </summary>
        public static void BeginQuotaPresentation(int quota)
        {
            ShipSystemsController.Instance?.SetQuotaPresentationActive(true, quota);
        }

        public static void EndQuotaPresentation()
        {
            ShipSystemsController.Instance?.SetQuotaPresentationActive(false);
        }

        public static bool IsQuotaPresentationActive()
        {
            return ShipSystemsController.Instance?.IsQuotaPresentationActive == true;
        }

        public static void EndPrimaryMonitorTakeover()
        {
            ShipSystemsController.Instance?.SetPrimaryMonitorTakeoverActive(false);
        }

        private static bool TryParseUpgrade(string upgradeName, out ShipUpgradeId id)
        {
            id = ShipUpgradeId.None;
            if (string.IsNullOrWhiteSpace(upgradeName)) return false;
            return Enum.TryParse(upgradeName, ignoreCase: true, out id);
        }

        private static ShipSystemsController GetController()
        {
            if (ShipSystemsBootstrap.Enabled != null && !ShipSystemsBootstrap.Enabled.Value)
                return null;

            ShipSystemsController.EnsureInstance();
            return ShipSystemsController.Instance;
        }

        private static ShipFuelQuote UnavailableFuelQuote()
        {
            return new ShipFuelQuote(
                fuelSystemAvailable: false,
                isAffordable: true,
                isCurrentConstellation: true,
                hasFuelSource: false,
                fuelAvailable: ShipFuelConfig.TankSize,
                fuelCapacity: ShipFuelConfig.TankSize,
                reservedFuel: 0f,
                entryFuelCost: 0f,
                moonFuelCost: 0f,
                routeKey: string.Empty,
                constellationKey: string.Empty,
                constellationName: string.Empty,
                denialText: string.Empty);
        }
    }
}
