using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace Y4NGZCore.Assets
{
    /// <summary>
    /// Finds a package's shipped files on disk and in the asset bundles already loaded. Each caller
    /// names its own plugin folders in its own probe order. Null-safe; never throws.
    /// </summary>
    internal static class PluginAssets
    {
        /// <summary>
        /// The directories to probe, in order, without case-insensitive duplicates: the directory of
        /// each assembly in <paramref name="owners"/>, then <c>BepInEx\plugins\&lt;name&gt;</c> for
        /// each name in <paramref name="folderNames"/> that exists, then the plugins root itself when
        /// <paramref name="probePluginRoot"/> is set. A path that cannot be read is left out and,
        /// when <paramref name="log"/> is given, reported as a warning under <paramref name="logTag"/>.
        /// </summary>
        internal static List<string> Roots(Assembly[] owners, string[] folderNames, bool probePluginRoot,
            ManualLogSource log = null, string logTag = null)
        {
            var roots = new List<string>();
            if (owners != null)
            {
                for (int i = 0; i < owners.Length; i++)
                    AddUnique(roots, DirectoryOf(owners[i], log, logTag));
            }

            string pluginRoot = null;
            try { pluginRoot = Paths.PluginPath; }
            catch (Exception ex)
            {
                log?.LogWarning($"{logTag} Plugin root resolve failed: {ex.Message}");
            }

            if (string.IsNullOrEmpty(pluginRoot))
                return roots;

            if (folderNames != null)
            {
                for (int i = 0; i < folderNames.Length; i++)
                {
                    if (string.IsNullOrEmpty(folderNames[i]))
                        continue;

                    string folder = Path.Combine(pluginRoot, folderNames[i]);
                    if (Directory.Exists(folder))
                        AddUnique(roots, folder);
                }
            }

            if (probePluginRoot)
                AddUnique(roots, pluginRoot);
            return roots;
        }

        /// <summary>
        /// The first <paramref name="fileName"/> that exists directly under one of the
        /// <see cref="Roots"/> of <paramref name="owner"/>, or null.
        /// </summary>
        internal static string FindFile(Assembly owner, string fileName, string[] folderNames, bool probePluginRoot)
        {
            if (string.IsNullOrEmpty(fileName))
                return null;

            List<string> roots = Roots(new[] { owner }, folderNames, probePluginRoot);
            for (int i = 0; i < roots.Count; i++)
            {
                string candidate = Path.Combine(roots[i], fileName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        /// <summary>
        /// The first loaded asset bundle <paramref name="match"/> accepts, or null. A bundle the
        /// predicate throws on is skipped.
        /// </summary>
        internal static AssetBundle FindLoadedBundle(Func<AssetBundle, bool> match)
        {
            if (match == null)
                return null;

            foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle == null)
                    continue;

                try
                {
                    if (match(bundle))
                        return bundle;
                }
                catch
                {
                    // A bundle that cannot be read is not the one asked for; keep scanning.
                }
            }

            return null;
        }

        private static string DirectoryOf(Assembly assembly, ManualLogSource log, string logTag)
        {
            if (assembly == null)
                return null;

            try
            {
                string location = assembly.Location;
                return string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
            }
            catch (Exception ex)
            {
                log?.LogWarning($"{logTag} Assembly directory resolve failed: {ex.Message}");
                return null;
            }
        }

        private static void AddUnique(List<string> roots, string root)
        {
            if (string.IsNullOrEmpty(root))
                return;

            for (int i = 0; i < roots.Count; i++)
            {
                if (string.Equals(roots[i], root, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            roots.Add(root);
        }
    }
}
