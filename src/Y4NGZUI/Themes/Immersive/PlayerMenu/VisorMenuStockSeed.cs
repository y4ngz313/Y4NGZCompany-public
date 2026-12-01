using System.Collections.Generic;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The rule for a clone of a styled template (engine-free: <c>GlobalUiToggleRegression</c> links this file, row IPM-R3). A clone
    /// starts with the template's themed value and a copy of the stock the template's ledger held; its own ledger would read the themed
    /// value as stock and hand it back at detach. The clone's first read therefore returns the template's stock while the live value is
    /// still the template's themed one; a live value that differs was written by the consumer after cloning and is the stock.
    /// </summary>
    internal static class VisorMenuStockSeed
    {
        /// <summary>The value a clone's first ledger read returns: <paramref name="stock"/> while <paramref name="live"/> is still the themed value.</summary>
        internal static T First<T>(T live, bool has, T stock, T themed) => Owed(live, has, themed) ? stock : live;

        /// <summary>True when a mark that has a value for the key still sees <paramref name="live"/> as the themed value, so the stock is owed back.</summary>
        internal static bool Owed<T>(T live, bool has, T themed) => has && EqualityComparer<T>.Default.Equals(live, themed);
    }
}
