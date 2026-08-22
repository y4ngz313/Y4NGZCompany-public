using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal sealed class MenuRow
    {
        internal string Text;
        internal bool Enabled = true;
        internal Action Action;
        internal bool Accent;
        internal bool Greyed;
        internal bool WhiteSelectable;
        internal object Payload;

        internal MenuRow(string text, Action action = null, bool enabled = true, bool accent = false, bool greyed = false, bool whiteSelectable = false, object payload = null)
        {
            Text = text ?? string.Empty;
            Action = action;
            Enabled = enabled;
            Accent = accent;
            Greyed = greyed;
            WhiteSelectable = whiteSelectable;
            Payload = payload;
        }
    }

    internal sealed class MoonRouteInfo
    {
        internal SelectableLevel Level;
        internal TerminalNode Node;
        internal TerminalKeyword NounKeyword;
        internal int RouteIndex;
        internal int Price;
        internal int SortIndex;

        internal string DisplayName => CleanPlanetName(Level?.PlanetName ?? NounKeyword?.word);

        private static string CleanPlanetName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Unknown";

            string trimmed = value.Trim();
            int firstSpace = trimmed.IndexOf(' ');
            if (firstSpace > 0 && trimmed.Substring(0, firstSpace).All(char.IsDigit))
                trimmed = trimmed.Substring(firstSpace + 1).Trim();

            return string.IsNullOrWhiteSpace(trimmed) ? "Unknown" : trimmed;
        }
    }

    internal sealed class ConstellationInfo
    {
        internal string Name;
        internal List<string> MoonNames = new List<string>();
        internal List<MoonRouteInfo> Routes = new List<MoonRouteInfo>();
        internal bool Unlocked;
        // Synthetic catch-all built when no constellation config is installed. The
        // moons view drops the constellation rail entirely in that case.
        internal bool IsFallback;

        internal string Key => TerminalText.NormalizeKey(Name);
    }

    internal sealed class TerminalFuelQuote
    {
        internal bool FuelSystemAvailable;
        internal bool IsAffordable = true;
        internal bool IsCurrentConstellation;
        internal bool HasFuelSource;
        internal float FuelAvailable = 100f;
        internal float FuelCapacity = 100f;
        internal float ReservedFuel;
        internal float EntryFuelCost;
        internal float MoonFuelCost;
        internal float TotalFuelCost;
        internal float FuelAfterRoute = 100f;
        internal string ConstellationName = string.Empty;
        internal string DenialText = string.Empty;
    }

    internal sealed class ShopItem
    {
        internal string Name;
        internal int Price;
        internal bool IsFurniture;
        internal int ShipUnlockableId = -1;
        internal TerminalKeyword BuyKeyword;
        internal TerminalKeyword NounKeyword;
        internal TerminalNode TriggerNode;
        internal Item ItemAsset;

        internal string Category => IsFurniture ? "Furniture" : "Equipment";
    }

    internal sealed class ShipUpgradeRow
    {
        internal object Id;
        internal string Title;
        internal string ShortDescription;
        internal string Flavor;
        internal string IconCode;
        internal ShipUpgradeCategory Category = ShipUpgradeCategory.Systems;
        internal int Level;
        internal int MaxLevel = 1;
        internal bool Available;
        internal int Cost;
        internal int ShipUnlockableId = -1;
        internal int VehicleId = -1;
        internal TerminalNode TriggerNode;
        internal UnlockableItem Unlockable;
        internal bool IsTerminalUnlockable;
        internal bool IsVehicle;
    }

    internal enum ShipUpgradeCategory
    {
        Power,
        Systems,
        Refits,
        Vehicles,
    }

    internal enum RouteResult
    {
        Success,
        AlreadyOrbiting,
        ShipBusy,
        CreditsBusy,
        ChallengeFile,
        RouteLocked,
        NoTerminal,
        NoRoute,
        NotEnoughFuel,
        NotEnoughCredits,
        RequestSent,
    }

    internal enum PurchaseResult
    {
        Success,
        // Client only: the order is with the host and the verdict arrives asynchronously.
        Pending,
        NotEnoughCredits,
        DropshipFull,
        NoTerminal,
        Locked,
        UnknownError,
    }
}
