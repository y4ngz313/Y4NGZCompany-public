using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

namespace UiThemeBundleRegression
{
    /// <summary>
    /// #1523 (S8): reads a fixture extracted offline from the shipped theme bundle (format documented in the
    /// fixture's header) into the manifest text and one <see cref="HudPrefabSnapshot"/> per prefab address.
    /// Depends only on the shared prefab contract types, so another regression project can link this file
    /// and read the same fixture; <see cref="Locate"/> finds it beside the executable or in any parent
    /// directory's <c>tests/UiThemeBundleRegression/Fixtures</c>.
    /// </summary>
    internal sealed class ShippedBundleFixture
    {
        /// <summary>The capture of the shipped bundle, regenerated on every promote by extract-shipped-fixture.py.</summary>
        internal const string FileName = "ui-themes-shipped.txt";

        private ShippedBundleFixture(string manifest, Dictionary<string, HudPrefabSnapshot> prefabs)
        {
            Manifest = manifest;
            Prefabs = prefabs;
        }

        /// <summary>The bundle's manifest asset, one entry per line, each line ended by LF.</summary>
        internal string Manifest { get; }

        /// <summary>Prefab address, as listed in the manifest, to the snapshot the capture would produce.</summary>
        internal Dictionary<string, HudPrefabSnapshot> Prefabs { get; }

        internal static ShippedBundleFixture Shipped() => Load(Locate(FileName));

        internal static ShippedBundleFixture Load(string path) => Parse(File.ReadAllText(path, Encoding.UTF8), path);

        /// <summary>Finds a fixture file under <c>Fixtures/</c> next to the executable, else in the checkout by walking up from it.</summary>
        internal static string Locate(string fileName)
        {
            var tried = new List<string>();
            for (string directory = AppContext.BaseDirectory; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
            {
                foreach (string candidate in new[]
                {
                    Path.Combine(directory, "Fixtures", fileName),
                    Path.Combine(directory, "tests", "UiThemeBundleRegression", "Fixtures", fileName),
                })
                {
                    if (File.Exists(candidate))
                        return candidate;
                    tried.Add(candidate);
                }
            }

            throw new FileNotFoundException("Fixture " + fileName + " not found; tried " + string.Join("; ", tried), fileName);
        }

        internal static ShippedBundleFixture Parse(string text, string source)
        {
            var manifest = new StringBuilder();
            var prefabs = new Dictionary<string, HudPrefabSnapshot>(StringComparer.Ordinal);
            bool inManifest = false;
            HudPrefabSnapshot current = null;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (i == 0 && line.Length > 0 && line[0] == '\uFEFF')
                    line = line.Substring(1);
                if (line.EndsWith("\r", StringComparison.Ordinal))
                    line = line.Substring(0, line.Length - 1);
                if (line.Trim().Length == 0 || line[0] == '#')
                    continue;

                string where = source + ":" + (i + 1) + ": ";
                if (line[0] == '[')
                {
                    if (line[line.Length - 1] != ']')
                        throw new FormatException(where + "unterminated section header '" + line + "'.");
                    string header = line.Substring(1, line.Length - 2);
                    inManifest = header == "manifest";
                    current = null;
                    if (inManifest)
                        continue;
                    if (!header.StartsWith("prefab ", StringComparison.Ordinal))
                        throw new FormatException(where + "unknown section '" + header + "'.");
                    string address = header.Substring("prefab ".Length).Trim();
                    if (address.Length == 0 || prefabs.ContainsKey(address))
                        throw new FormatException(where + "empty or duplicate prefab address '" + address + "'.");
                    current = new HudPrefabSnapshot();
                    prefabs.Add(address, current);
                    continue;
                }

                if (inManifest)
                {
                    manifest.Append(line).Append('\n');
                    continue;
                }

                if (current == null)
                    throw new FormatException(where + "record outside any section.");
                string[] fields = line.Split('\t');
                if (fields[0] == "node")
                    current.Nodes.Add(ParseNode(fields, where));
                else if (fields[0] == "animator")
                    ApplyAnimator(current, fields, where);
                else
                    throw new FormatException(where + "unknown record '" + fields[0] + "'.");
            }

            return new ShippedBundleFixture(manifest.ToString(), prefabs);
        }

        // node <path> <components> <font> <fillMethod> <fillOrigin> <ignoreLayout> <ignoreParentGroups> <active>
        private static HudPrefabNode ParseNode(string[] fields, string where)
        {
            if (fields.Length != 9)
                throw new FormatException(where + "a node line has 9 tab-separated fields, found " + fields.Length + ".");

            var node = new HudPrefabNode(fields[1]);
            if (fields[2] != "-")
            {
                foreach (string component in fields[2].Split(','))
                    node.Components.Add(component == "<null>" ? null : component);
            }

            node.FontName = Text(fields[3]);
            node.FillMethod = Text(fields[4]);
            node.FillOrigin = fields[5] == "-" ? (int?)null : ParseInt(fields[5], where);
            node.IgnoreLayout = Flag(fields[6], where);
            node.IgnoreParentGroups = Flag(fields[7], where);
            return node;
        }

        // animator <path> <hasController> <params>: the root's data lands on the snapshot, any other node's on that node.
        private static void ApplyAnimator(HudPrefabSnapshot snapshot, string[] fields, string where)
        {
            if (fields.Length != 4)
                throw new FormatException(where + "an animator line has 4 tab-separated fields, found " + fields.Length + ".");

            bool hasController = Flag(fields[2], where) ?? throw new FormatException(where + "hasController must be true or false.");
            List<HudPrefabParameter> parameters = ParseParameters(fields[3], where);
            if (fields[1].Length == 0)
            {
                snapshot.HasAnimator = true;
                snapshot.HasController = hasController;
                snapshot.Parameters = parameters;
                return;
            }

            HudPrefabNode node = snapshot.Find(fields[1])
                                 ?? throw new FormatException(where + "animator line for '" + fields[1] + "', which is no node of this prefab.");
            node.HasController = hasController;
            node.Parameters = parameters;
        }

        // '-' (no controller): null; '()': a controller with no parameters; else name:type pairs, type as Unity's int.
        private static List<HudPrefabParameter> ParseParameters(string field, string where)
        {
            if (field == "-")
                return null;

            var parameters = new List<HudPrefabParameter>();
            if (field == "()")
                return parameters;
            foreach (string pair in field.Split(','))
            {
                int colon = pair.LastIndexOf(':');
                if (colon <= 0)
                    throw new FormatException(where + "parameter '" + pair + "' is not name:type.");
                int type = ParseInt(pair.Substring(colon + 1), where);
                if (!Enum.IsDefined(typeof(HudPrefabParameterType), type))
                    throw new FormatException(where + "parameter type " + type + " is not an Animator parameter type.");
                parameters.Add(new HudPrefabParameter(pair.Substring(0, colon), (HudPrefabParameterType)type));
            }

            return parameters;
        }

        private static string Text(string field) => field == "-" ? null : field;

        private static bool? Flag(string field, string where)
        {
            switch (field)
            {
                case "-": return null;
                case "true": return true;
                case "false": return false;
                default: throw new FormatException(where + "'" + field + "' is not true, false or '-'.");
            }
        }

        private static int ParseInt(string field, string where)
        {
            if (!int.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                throw new FormatException(where + "'" + field + "' is not an integer.");
            return value;
        }
    }
}
