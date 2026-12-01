using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace Y4NGZCore.Moons
{
    /// <summary>
    /// LethalConstellations' cfg file, read for callers that keep their own parsed copy and the
    /// write time it was read at. A missing file has the write time <see cref="DateTime.MinValue"/>
    /// and no listings.
    /// </summary>
    internal static class ConstellationConfigFile
    {
        private static string _filePath;

        internal static string FilePath => _filePath ??= Path.Combine(Paths.ConfigPath, "com.github.darmuh.LethalConstellations.cfg");

        /// <summary>
        /// True when a caller must read the file again: it has no copy, or the file's write time
        /// differs from <paramref name="copyWriteTimeUtc"/>, the time its copy was read at.
        /// <paramref name="writeTimeUtc"/> is the time to keep beside the new copy.
        /// </summary>
        internal static bool NeedsRead(bool hasCopy, DateTime copyWriteTimeUtc, out DateTime writeTimeUtc, out bool fileExists)
        {
            string path = FilePath;
            fileExists = File.Exists(path);
            writeTimeUtc = fileExists ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            return !hasCopy || writeTimeUtc != copyWriteTimeUtc;
        }

        /// <summary>
        /// The file through <see cref="ConstellationListing.ParseManualSetupListing"/>: one listing
        /// per key. Throws when the file cannot be read.
        /// </summary>
        internal static List<ConstellationListing> ReadListings(Func<string, string> normalizeKey)
        {
            return ConstellationListing.ParseManualSetupListing(ReadLines(), normalizeKey);
        }

        /// <summary>
        /// The file through <see cref="ConstellationListing.ParseManualSetupSegments"/>: one listing
        /// per segment, a repeated name included. Throws when the file cannot be read.
        /// </summary>
        internal static List<ConstellationListing> ReadSegments(Func<string, string> normalizeKey)
        {
            return ConstellationListing.ParseManualSetupSegments(ReadLines(), normalizeKey);
        }

        private static string[] ReadLines()
        {
            string path = FilePath;
            return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
        }
    }
}
