using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace ModpackConfigStartupDriver;

/// <summary>One line of expect.tsv: a shipped value or key marker, or (empty section and key) a side-file marker.</summary>
internal sealed class ExpectRow
{
    internal string File { get; }
    internal string Section { get; }
    internal string Key { get; }
    internal string Value { get; }
    internal bool IsSideFile => Section.Length == 0 && Key.Length == 0;

    private ExpectRow(string file, string section, string key, string value)
    {
        File = file;
        Section = section;
        Key = key;
        Value = value;
    }

    internal static List<ExpectRow> Read(string path)
    {
        string[] lines = System.IO.File.ReadAllLines(path);
        if (lines.Length == 0 || lines[0] != "file\tsection\tkey\tvalue")
            throw new FormatException($"{path} line 1: the header must be file<TAB>section<TAB>key<TAB>value");
        var rows = new List<ExpectRow>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            string[] cols = lines[i].Split('\t');
            if (cols.Length < 4 || cols[0].Length == 0) throw new FormatException($"{path} line {i + 1}: expected file, section, key and value columns");
            rows.Add(new ExpectRow(cols[0], cols[1], cols[2], cols[3]));
        }
        return rows;
    }
}

/// <summary>
/// Compares every expected value with what the launch left: typed against the live ConfigFile when the launch bound the
/// entry, otherwise as BepInEx would read the file from disk.
/// </summary>
internal sealed class Judge
{
    private readonly string _configDir;
    private readonly List<ConfigFile> _live;
    private readonly Dictionary<string, Dictionary<ConfigDefinition, string>> _disk = new Dictionary<string, Dictionary<ConfigDefinition, string>>(StringComparer.OrdinalIgnoreCase);

    internal int Same { get; private set; }
    internal int Changed { get; private set; }
    internal int Bound { get; private set; }
    internal int FromFile { get; private set; }

    internal Judge(string configDir, IEnumerable<ConfigFile> liveFiles)
    {
        _configDir = configDir;
        _live = liveFiles.ToList();
    }

    internal void Row(ExpectRow row)
    {
        if (row.IsSideFile) { Side(row); return; }

        string now;
        bool same;
        string source;
        ConfigEntryBase entry = FindLive(row);
        if (entry != null)
        {
            source = "bound";
            now = TomlTypeConverter.ConvertToString(entry.BoxedValue, entry.SettingType);
            try { same = Equals(TomlTypeConverter.ConvertToValue(row.Value, entry.SettingType), entry.BoxedValue); }
            catch (Exception) { same = false; }
            Bound++;
        }
        else
        {
            source = "file";
            string raw = ReadDisk(row.File, row.Section, row.Key);
            now = raw;
            same = raw != null && Unescaped(raw) == Unescaped(row.Value);
            FromFile++;
        }
        Count(same);
        Console.WriteLine($"ROW {(same ? "SAME" : "CHANGED")} {row.File} [{row.Section}] {row.Key}: shipped={Show(row.Value)} now={(now == null ? "missing" : Show(now))} ({source})");
    }

    private void Side(ExpectRow row)
    {
        string path = Path.Combine(_configDir, row.File);
        string now = System.IO.File.Exists(path) ? (System.IO.File.ReadLines(path).FirstOrDefault() ?? string.Empty).Trim() : null;
        string word = now == null ? "MISSING" : now == row.Value ? "SAME" : "CHANGED";
        Count(word == "SAME");
        Console.WriteLine($"SIDE {word} {row.File}: shipped={Show(row.Value)} now={(now == null ? "missing" : Show(now))}");
    }

    private void Count(bool same)
    {
        if (same) Same++;
        else Changed++;
    }

    private ConfigEntryBase FindLive(ExpectRow row)
    {
        ConfigDefinition def;
        try { def = new ConfigDefinition(row.Section, row.Key); }
        catch (ArgumentException) { return null; }
        foreach (ConfigFile file in _live)
        {
            string rel = Path.GetRelativePath(_configDir, file.ConfigFilePath).Replace('\\', '/');
            if (!string.Equals(rel, row.File, StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Keys.Contains(def)) return file[def];
        }
        return null;
    }

    // BepInEx's own reader: a fresh ConfigFile on the path holds every line it parsed as an orphaned entry.
    private string ReadDisk(string file, string section, string key)
    {
        if (!_disk.TryGetValue(file, out Dictionary<ConfigDefinition, string> entries))
        {
            string path = Path.Combine(_configDir, file);
            entries = null;
            if (System.IO.File.Exists(path))
            {
                var parsed = new ConfigFile(path, false);
                entries = (Dictionary<ConfigDefinition, string>)typeof(ConfigFile)
                    .GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .GetValue(parsed);
            }
            _disk[file] = entries;
        }
        if (entries == null) return null;
        try { return entries.TryGetValue(new ConfigDefinition(section, key), out string raw) ? raw : null; }
        catch (ArgumentException) { return null; }
    }

    // BepInEx reads a string value through its TOML converter, so an escaped quote on disk equals the plain quote.
    private static string Unescaped(string value)
    {
        try { return TomlTypeConverter.ConvertToValue<string>(value); }
        catch (Exception) { return value; }
    }

    private static string Show(string value) => value.Length > 80 ? $"{value.Substring(0, 80)}... (len {value.Length})" : value;
}
