using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>Path-free evidence about one assembly already loaded by BepInEx.</summary>
    internal sealed class SplitAssemblyRecord
    {
        internal SplitAssemblyRecord(
            string simpleName,
            bool containsMovedShipSystemsType = false,
            bool containsMovedMonitorTakeoverType = false)
        {
            SimpleName = simpleName ?? string.Empty;
            ContainsMovedShipSystemsType = containsMovedShipSystemsType;
            ContainsMovedMonitorTakeoverType = containsMovedMonitorTakeoverType;
        }

        internal string SimpleName { get; }
        internal bool ContainsMovedShipSystemsType { get; }
        internal bool ContainsMovedMonitorTakeoverType { get; }
    }

    /// <summary>The pure result used by startup logging and regression fixtures.</summary>
    internal sealed class SplitAssemblyInspection
    {
        internal SplitAssemblyInspection(
            string[] legacyAssemblyNames,
            bool preSplitMonolithLoaded,
            string[] duplicateCanonicalDlls,
            string[] duplicateLoadedAssemblies)
        {
            LegacyAssemblyNames = legacyAssemblyNames;
            PreSplitMonolithLoaded = preSplitMonolithLoaded;
            DuplicateCanonicalDlls = duplicateCanonicalDlls;
            DuplicateLoadedAssemblies = duplicateLoadedAssemblies;
        }

        internal string[] LegacyAssemblyNames { get; }
        internal bool PreSplitMonolithLoaded { get; }
        internal string[] DuplicateCanonicalDlls { get; }
        internal string[] DuplicateLoadedAssemblies { get; }
    }

    /// <summary>
    /// Reports stale pre-split assemblies and duplicate canonical DLLs once per process.
    /// </summary>
    internal static class SplitAssemblyDiagnostics
    {
        private static readonly object Gate = new object();

        private static readonly string[] LegacyAssemblyNames =
        {
            "LGUContractHUD",
            "LGUShipSystems",
            "LGUTerminal",
            "LGUShop",
            "LGUMonitorTakeover",
            "Bundy"
        };

        private static readonly string[] CanonicalDllNames =
        {
            "Y4NGZCore.dll",
            "Y4NGZCompany.dll",
            "Y4NGZShipSystems.dll",
            "Y4NGZMonitorTakeover.dll"
        };

        private static readonly string[] MovedShipSystemsTypeNames =
        {
            "Y4NGZCompany.ShipSystems.Layout.ShipSystemsController",
            "Y4NGZCompany.Bootstrap.ShipSystemsBootstrap"
        };

        private static readonly string[] MovedMonitorTakeoverTypeNames =
        {
            "Y4NGZCompany.ShipSystems.Takeover.TakeoverManager",
            "Y4NGZCompany.Bootstrap.TakeoverBootstrap"
        };

        private static bool _reported;

        internal static void Report(ManualLogSource log)
        {
            lock (Gate)
            {
                if (_reported)
                    return;
                _reported = true;
            }

            var records = new List<SplitAssemblyRecord>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string simpleName;
                try
                {
                    simpleName = assembly.GetName().Name ?? string.Empty;
                }
                catch
                {
                    continue;
                }

                bool movedShip = false;
                bool movedTakeover = false;
                if (string.Equals(simpleName, "Y4NGZCompany", StringComparison.OrdinalIgnoreCase))
                {
                    movedShip = ContainsAnyType(assembly, MovedShipSystemsTypeNames);
                    movedTakeover = ContainsAnyType(assembly, MovedMonitorTakeoverTypeNames);
                }

                records.Add(new SplitAssemblyRecord(simpleName, movedShip, movedTakeover));
            }

            string[] pluginDllNames = Array.Empty<string>();
            try
            {
                if (!string.IsNullOrWhiteSpace(Paths.PluginPath) && Directory.Exists(Paths.PluginPath))
                {
                    pluginDllNames = Directory
                        .GetFiles(Paths.PluginPath, "*.dll", SearchOption.AllDirectories)
                        .Select(Path.GetFileName)
                        .ToArray();
                }
            }
            catch (Exception ex)
            {
                // Do not print the exception message: access errors usually include an absolute
                // machine-local path.
                log?.LogWarning(
                    "Could not inspect the BepInEx plugin scan tree for duplicate Y4NGZ DLLs "
                    + $"({ex.GetType().Name}).");
            }

            SplitAssemblyInspection inspection = Inspect(records, pluginDllNames);
            if (inspection.LegacyAssemblyNames.Length > 0)
            {
                log?.LogWarning(
                    "Legacy folded Y4NGZ module assembly DLL(s) are loaded: "
                    + string.Join(", ", inspection.LegacyAssemblyNames)
                    + ". Remove those old DLLs from the BepInEx plugin scan tree.");
            }

            if (inspection.PreSplitMonolithLoaded)
            {
                log?.LogWarning(
                    "A pre-split Y4NGZCompany.dll is loaded: it still contains Ship Systems "
                    + "or Monitor Takeover implementation types. Remove the stale monolith "
                    + "before using the standalone split plugins.");
            }

            if (inspection.DuplicateCanonicalDlls.Length > 0)
            {
                log?.LogWarning(
                    "Duplicate canonical Y4NGZ DLL files are present in the BepInEx plugin "
                    + "scan tree: "
                    + string.Join(", ", inspection.DuplicateCanonicalDlls)
                    + ". Keep exactly one copy of each package DLL.");
            }

            if (inspection.DuplicateLoadedAssemblies.Length > 0)
            {
                log?.LogWarning(
                    "Duplicate canonical Y4NGZ assembly identities are loaded: "
                    + string.Join(", ", inspection.DuplicateLoadedAssemblies)
                    + ". Restart after removing duplicate package DLLs.");
            }
        }

        internal static SplitAssemblyInspection Inspect(
            IEnumerable<SplitAssemblyRecord> loadedAssemblies,
            IEnumerable<string> pluginDllFiles)
        {
            SplitAssemblyRecord[] loaded = (loadedAssemblies ?? Array.Empty<SplitAssemblyRecord>())
                .Where(record => record != null)
                .ToArray();

            string[] legacy = loaded
                .Select(record => record.SimpleName)
                .Where(name => LegacyAssemblyNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            bool preSplitMonolith = loaded.Any(record =>
                string.Equals(record.SimpleName, "Y4NGZCompany", StringComparison.OrdinalIgnoreCase)
                && (record.ContainsMovedShipSystemsType || record.ContainsMovedMonitorTakeoverType));

            string[] duplicateFiles = (pluginDllFiles ?? Array.Empty<string>())
                .Select(Path.GetFileName)
                .Where(name => CanonicalDllNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.Key + " x" + group.Count())
                .ToArray();

            string[] duplicateLoaded = loaded
                .Select(record => record.SimpleName)
                .Where(name => CanonicalDllNames.Any(dll =>
                    string.Equals(Path.GetFileNameWithoutExtension(dll), name, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.Key + " x" + group.Count())
                .ToArray();

            return new SplitAssemblyInspection(
                legacy,
                preSplitMonolith,
                duplicateFiles,
                duplicateLoaded);
        }

        private static bool ContainsAnyType(Assembly assembly, IEnumerable<string> typeNames)
        {
            foreach (string typeName in typeNames)
            {
                try
                {
                    if (assembly.GetType(typeName, throwOnError: false, ignoreCase: false) != null)
                        return true;
                }
                catch
                {
                    // A partial type-load failure should not suppress the rest of startup.
                }
            }
            return false;
        }
    }
}
