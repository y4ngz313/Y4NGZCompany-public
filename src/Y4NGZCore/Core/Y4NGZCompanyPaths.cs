using System.IO;
using BepInEx;

namespace Y4NGZCompany.Core
{
    /// <summary>
    /// The one home for Y4NGZCompany's local config/data directory under
    /// BepInEx/config. Every store that persists local authoring data
    /// (placements, reviews, reports) must build its path from here —
    /// the scattered per-store literals are why the old plugin-named
    /// directories (LethalCCTV/, LGUContractHUD/, LGUShipSystems/) drifted
    /// apart in the first place (#155).
    /// </summary>
    internal static class Y4NGZCompanyPaths
    {
        internal const string LocalDataDirName = "Y4NGZCompany";

        internal static string LocalDataDir => Path.Combine(Paths.ConfigPath, LocalDataDirName);

        internal static string LocalDataFile(string fileName) => Path.Combine(LocalDataDir, fileName);
    }
}
