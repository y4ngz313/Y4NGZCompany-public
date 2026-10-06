using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// #1219 B: a C# port of blacksite-churn.py's default tally and its --monitor summary. The regex
// literals are not copied: ChurnScript reads them out of the script at run time, so a regex edit
// there changes what this port matches and the pinned numbers in Program.cs catch it. Everything
// else (the loop, the `continue` order, the printed text) follows the script line for line, so the
// rendered output can be compared with what `python blacksite-churn.py <fixture>` printed.

/// <summary>The regex literals and the monitor event rule, read from blacksite-churn.py.</summary>
internal sealed class ChurnScript
{
    internal const string RelativePath = ".claude/skills/blacksite-log-forensics/blacksite-churn.py";

    internal Regex Ts = null!, Job = null!, Planner = null!, Entrance = null!, Smart = null!,
        Squad = null!, Capture = null!;
    internal string MonitorPrefix = "";
    internal string[] MonitorEvents = Array.Empty<string>();
    /// <summary>monitor_sample's `re.match` head, anchored at the start like Python's re.match.</summary>
    internal Regex MonitorHead = null!;

    internal static ChurnScript Load(string path)
    {
        if (!File.Exists(path)) throw new Exception("churn script not found: " + path);
        string source = File.ReadAllText(path);
        return new ChurnScript
        {
            Ts = Compiled(source, "TS"),
            Job = Compiled(source, "JOB"),
            Planner = Compiled(source, "PLANNER"),
            Entrance = Compiled(source, "ENTRANCE"),
            Smart = Compiled(source, "SMART"),
            Squad = Compiled(source, "SQUAD"),
            Capture = Compiled(source, "CAPTURE"),
            MonitorPrefix = Single(source, @"^MONITOR_PREFIX = ""([^""]*)""\s*$", "MONITOR_PREFIX"),
            MonitorEvents = Regex.Matches(Single(source, @"^MONITOR_EVENTS = \(([^)]*)\)\s*$", "MONITOR_EVENTS"), @"""([^""]*)""")
                .Select(m => m.Groups[1].Value).ToArray(),
            MonitorHead = new Regex(@"\G(?:" + Single(Function(source, "monitor_sample"), @"^\s+head = re\.match\(r""((?:[^""\\]|\\.)*)"", body\)\s*$", "monitor_sample head") + ")"),
        };
    }

    private static Regex Compiled(string source, string name) =>
        new Regex(Single(source, "^" + name + @" = re\.compile\(r""((?:[^""\\]|\\.)*)""\)\s*$", name));

    /// <summary>The text of one top-level `def name(...)`, up to the next top-level def.</summary>
    private static string Function(string source, string name)
    {
        var m = Regex.Match(source, @"^def " + name + @"\(.*?(?=^def |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        if (!m.Success) throw new Exception($"blacksite-churn.py: def {name}( not found");
        return m.Value;
    }

    private static string Single(string source, string pattern, string name)
    {
        var matches = Regex.Matches(source, pattern, RegexOptions.Multiline);
        if (matches.Count != 1)
            throw new Exception($"blacksite-churn.py: expected exactly one {name} literal, found {matches.Count} (pattern {pattern})");
        return matches[0].Groups[1].Value;
    }
}

internal static class ChurnPort
{
    /// <summary>`f.read().splitlines()`: Python's line boundaries, not only \r and \n.</summary>
    internal static List<string> Load(string path)
    {
        string text = File.ReadAllText(path, new UTF8Encoding(false, false));
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '\n' or '\r' or '\v' or '\f' or '\x1c' or '\x1d' or '\x1e' or '\x85' or '\u2028' or '\u2029')
            {
                lines.Add(text.Substring(start, i - start));
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                start = i + 1;
            }
        }
        if (start < text.Length) lines.Add(text.Substring(start));
        return lines;
    }

    /// <summary>The counts tally() gathers, kept so Program.cs can assert them by name.</summary>
    internal sealed class Tally
    {
        internal readonly SortedDictionary<int, List<(string Kind, string Reason)>> Jobs = new();
        internal readonly Dictionary<int, List<(double T, int Seq)>> Planner = new();
        internal readonly Counter<int> Crossings = new();
        internal readonly Counter<(int Member, string Step, string Verdict)> Smart = new();
        internal readonly Counter<int> Refused = new();
        internal readonly List<string> Output = new();
    }

    internal static Tally RunTally(ChurnScript s, IReadOnlyList<string> lines, int a, int b)
    {
        var t = new Tally();
        for (int i = a; i < b; i++)
        {
            string l = lines[i];
            var m = s.Job.Match(l);
            if (m.Success)
            {
                ListFor(t.Jobs, Int(m, 2)).Add((m.Groups[3].Value, m.Groups[6].Value));
                continue;
            }
            m = s.Planner.Match(l);
            if (m.Success)
            {
                int member = Int(m, 2);
                if (!t.Planner.TryGetValue(member, out var seqs)) t.Planner[member] = seqs = new();
                seqs.Add((Double(m, 1), Int(m, 4)));
                continue;
            }
            m = s.Entrance.Match(l);
            if (m.Success && m.Groups[2].Value == "cleared")
            {
                t.Crossings.Add(Int(m, 3));
                continue;
            }
            if (m.Success && m.Groups[2].Value == "refused")
            {
                t.Refused.Add(Int(m, 3));
                continue;
            }
            m = s.Smart.Match(l);
            if (m.Success)
                t.Smart.Add((Int(m, 2), m.Groups[3].Value, m.Groups[4].Value));
        }

        var o = new StringBuilder();
        o.Append($"lines {a + 1}-{b} ({b - a} lines)\n");
        o.Append("\nJob issues per member (kind / reason):\n");
        foreach (int mem in t.Jobs.Keys.Union(t.Planner.Keys).OrderBy(k => k))
        {
            var jobs = t.Jobs.TryGetValue(mem, out var j) ? j : new();
            var kinds = new Counter<string>();
            var reasons = new Counter<string>();
            foreach (var (kind, reason) in jobs) { kinds.Add(kind); reasons.Add(reason); }
            string rate = "";
            if (t.Planner.TryGetValue(mem, out var seqs) && seqs.Count > 1)
            {
                double span = seqs[^1].T - seqs[0].T;
                int bumps = seqs[^1].Seq - seqs[0].Seq;
                rate = span > 0 ? $"; planner seq {seqs[0].Seq}->{seqs[^1].Seq} ({F(bumps / span, 2)}/s over {F(span, 0)}s)" : "";
            }
            o.Append($"  member {mem}: {jobs.Count} issues {kinds.Repr()} reasons={reasons.Repr()}{rate}\n");
        }
        o.Append($"\nEntrance crossings (event=cleared): {t.Crossings.Repr()} total {t.Crossings.Total}\n");
        if (t.Refused.Count > 0)
            o.Append($"\nEntrance refusals (event=refused): {t.Refused.Repr()} total {t.Refused.Total}\n");
        if (t.Smart.Count > 0)
        {
            o.Append("\n[SmartPath] verdicts:\n");
            foreach (var (key, n) in t.Smart.Items
                .OrderBy(e => e.Key.Member)
                .ThenBy(e => e.Key.Step, StringComparer.Ordinal)
                .ThenBy(e => e.Key.Verdict, StringComparer.Ordinal))
                o.Append($"  member {key.Member} step={key.Step} verdict={key.Verdict}: {n}\n");
        }
        t.Output.AddRange(SplitOutput(o));
        return t;
    }

    /// <summary>One [UAT][Monitor] verdict line: monitor_sample's (line, t, event, member, fields).</summary>
    internal sealed record MonitorRow(int Line, double T, string Event, int? Member, List<KeyValuePair<string, string>> Fields);

    internal static MonitorRow? MonitorSample(ChurnScript s, string line, int lineNumber)
    {
        int i = line.IndexOf(s.MonitorPrefix + " t=", StringComparison.Ordinal);
        if (i < 0) return null;
        string body = line.Substring(i + s.MonitorPrefix.Length + 1);
        var head = s.MonitorHead.Match(body);
        if (!head.Success || !s.MonitorEvents.Contains(head.Groups[2].Value)) return null;
        var f = ParseFields(body.Substring(head.Index + head.Length));
        int? member = null;
        var memberField = f.FirstOrDefault(kv => kv.Key == "member");
        if (memberField.Key != null)
        {
            if (!int.TryParse(memberField.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return null;
            member = parsed;
        }
        return new MonitorRow(lineNumber, Double(head, 1), head.Groups[2].Value, member, f);
    }

    internal static (List<MonitorRow> Rows, List<string> Output) MonitorSummary(ChurnScript s, IReadOnlyList<string> lines, int a, int b)
    {
        var rows = new List<MonitorRow>();
        for (int i = a; i < b; i++)
            if (MonitorSample(s, lines[i], i + 1) is { } row) rows.Add(row);
        var byEvent = new Counter<string>();
        var byMember = new Counter<string>();
        foreach (var r in rows)
        {
            byEvent.Add(r.Event);
            byMember.Add(r.Member is { } m ? m.ToString(CultureInfo.InvariantCulture) : "'squad'");
        }
        var o = new StringBuilder();
        o.Append($"{rows.Count} monitor lines; by event {byEvent.MostCommonRepr()}; by member {byMember.MostCommonRepr(quoteKeys: false)}\n");
        foreach (int? who in rows.Select(r => r.Member).Distinct().OrderBy(m => m is null).ThenBy(m => m ?? 0))
        {
            o.Append($"member={(who is null ? "squad" : who.Value.ToString(CultureInfo.InvariantCulture))}:\n");
            foreach (var r in rows.Where(r => r.Member == who))
            {
                string detail = string.Join(", ", r.Fields.Where(kv => kv.Key != "member").Select(kv => $"{kv.Key}={kv.Value}"));
                o.Append($"  line={r.Line} t={F(r.T, 2)} {r.Event} {detail}\n");
            }
        }
        return (rows, SplitOutput(o));
    }

    /// <summary>split_fields: commas outside parentheses.</summary>
    internal static List<string> SplitFields(string body)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char ch = body[i];
            if (ch == '(') depth++;
            else if (ch == ')') { if (depth > 0) depth--; }
            else if (ch == ',' && depth == 0) { parts.Add(body.Substring(start, i - start)); start = i + 1; }
        }
        parts.Add(body.Substring(start));
        return parts;
    }

    /// <summary>parse_fields: an insertion-ordered key=value map; a repeated key keeps its first slot and its last value, like a dict.</summary>
    internal static List<KeyValuePair<string, string>> ParseFields(string body)
    {
        var fields = new List<KeyValuePair<string, string>>();
        foreach (string raw in SplitFields(body))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            int eq = part.IndexOf('=');
            if (eq < 0) continue;
            string key = part.Substring(0, eq).Trim();
            string value = part.Substring(eq + 1).Trim().TrimEnd('.');
            int at = fields.FindIndex(kv => kv.Key == key);
            if (at >= 0) fields[at] = new(key, value);
            else fields.Add(new(key, value));
        }
        return fields;
    }

    private static List<string> SplitOutput(StringBuilder o) =>
        o.ToString().TrimEnd('\n').Split('\n').ToList();

    private static List<T> ListFor<T>(SortedDictionary<int, List<T>> map, int key)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = new();
        return list;
    }

    private static int Int(Match m, int group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
    private static double Double(Match m, int group) => double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
    private static string F(double value, int places) => value.ToString("F" + places, CultureInfo.InvariantCulture);
}

/// <summary>An insertion-ordered Counter with Python's dict repr.</summary>
internal sealed class Counter<TKey> where TKey : notnull
{
    private readonly List<TKey> _order = new();
    private readonly Dictionary<TKey, int> _counts = new();

    internal int Count => _order.Count;
    internal int Total => _counts.Values.Sum();
    internal int this[TKey key] => _counts.TryGetValue(key, out int n) ? n : 0;
    internal IEnumerable<KeyValuePair<TKey, int>> Items => _order.Select(k => new KeyValuePair<TKey, int>(k, _counts[k]));

    internal void Add(TKey key)
    {
        if (_counts.TryGetValue(key, out int n)) _counts[key] = n + 1;
        else { _order.Add(key); _counts[key] = 1; }
    }

    internal string Repr() => Repr(Items, quoteKeys: typeof(TKey) == typeof(string));

    /// <summary>`dict(Counter.most_common())`: count descending, ties in first-seen order.</summary>
    internal string MostCommonRepr(bool quoteKeys = true) => Repr(Items.OrderByDescending(kv => kv.Value), quoteKeys);

    private static string Repr(IEnumerable<KeyValuePair<TKey, int>> items, bool quoteKeys) =>
        "{" + string.Join(", ", items.Select(kv => $"{(quoteKeys ? "'" + kv.Key + "'" : Convert.ToString(kv.Key, CultureInfo.InvariantCulture))}: {kv.Value}")) + "}";
}
