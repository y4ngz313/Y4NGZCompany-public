using System.Text.RegularExpressions;

// #1219 A5: the source scan that keeps every hold in the per-tick owners registered. Rules, scope
// and predicate list are documented in README.md beside this file; keep the two in step.
//
// It is deliberately simple: comments and string literals are blanked (positions and newlines
// kept, interpolation holes kept as code), methods are found by a declaration regex and their
// bodies by brace matching, and guards by keyword plus balanced parentheses.
internal static class LivenessScan
{
    /// <summary>
    /// The hold predicates: a guard whose condition reads one of these (as a whole identifier) is a
    /// hold on something another party has to make true.
    /// </summary>
    internal static readonly string[] Predicates =
    {
        "IsGrounded", "CargoReadyForDeparture", "Occupied", "DoorwayOccupied", "LadderHold", "LiftOffVetoed",
        "CableClearFor", "RopeFootClear", "SquadOffShip",
        "MembersAboard", "PlayerAboardShip", "RappelUsedByPlayer", "HookBusy",
        "PassageProven", "HasBoardedShip", "NotifyMemberBoarded",
        "Admitted", "DepartureVerdict", "Hold", "Expired",
        // Holds written through members or locals the list above does not name.
        "OwesLowering", "ready", "_cargoMotion", "TryHoldCargoCableLane", "SoldierDeploymentPending",
        "TryBeginDepartureServer", "StationLeave",
    };

    private static readonly Regex PredicateRegex =
        new Regex(@"\b(" + string.Join("|", Predicates) + @")\b", RegexOptions.Compiled);
    private static readonly Regex GuardKeyword = new Regex(@"\b(if|while)\s*\(", RegexOptions.Compiled);
    private static readonly Regex WaitTag = new Regex(@"//\s*wait:\s*(?<token>[A-Za-z]*)", RegexOptions.Compiled);
    private static readonly Regex NotAWaitTag = new Regex(@"//\s*not-a-wait:\s*(?<reason>\S.*)", RegexOptions.Compiled);
    // A declaration needs at least one modifier, which keeps calls and local variables out.
    private static readonly Regex Declaration = new Regex(
        @"(?m)^[ \t]*(?:(?:public|private|protected|internal|static|override|virtual|sealed|async|unsafe|extern|new)\s+)+"
        + @"[\w<>\[\]\.,?]+(?:\s*<[^>(]*>)?\s+(?<name>[A-Za-z_]\w*)\s*\(",
        RegexOptions.Compiled);

    internal readonly struct Method
    {
        internal readonly string Name;
        internal readonly int Start, End; // body span in the source, inclusive of its braces
        internal Method(string name, int start, int end) { Name = name; Start = start; End = end; }
    }

    /// <summary>Every method declared in <paramref name="masked"/> whose name passes the filter.</summary>
    internal static List<Method> Methods(string masked, Func<string, bool> inScope)
    {
        var found = new List<Method>();
        foreach (Match m in Declaration.Matches(masked))
        {
            string name = m.Groups["name"].Value;
            if (!inScope(name)) continue;
            int paramsClose = Matching(masked, m.Index + m.Length - 1, '(', ')');
            if (paramsClose < 0) continue;
            int i = paramsClose + 1;
            while (i < masked.Length && masked[i] != '{' && masked[i] != ';' && masked[i] != '=') i++;
            if (i >= masked.Length) continue;
            if (masked[i] == '{')
            {
                int close = Matching(masked, i, '{', '}');
                if (close > 0) found.Add(new Method(name, i, close));
            }
            else if (masked[i] == '=' && i + 1 < masked.Length && masked[i + 1] == '>')
            {
                int end = masked.IndexOf(';', i);
                if (end > 0) found.Add(new Method(name, i, end));
            }
        }
        return found;
    }

    /// <summary>
    /// Every unregistered hold in one method body, as "label:line: message". A hold is a
    /// <c>while</c> loop, a one-line <c>if (...) return...;</c> or an <c>if</c> block whose last
    /// statement is a return, whose condition reads a predicate. Its tag - <c>// wait:&lt;token&gt;</c>
    /// with a registered token, or <c>// not-a-wait: &lt;reason&gt;</c> - may sit on any line from the
    /// keyword to the end of the guard's head (the return's semicolon, or the block's open brace),
    /// or, for a block, on the line of its closing return statement.
    /// Any <c>// wait:</c> tag in the body naming an unknown token is reported too, and so is any
    /// tag that is attached to no detected hold: a tagged hold that silently dropped out of
    /// detection (a predicate renamed, a guard reshaped) would otherwise still pass.
    /// </summary>
    internal static List<string> Holds(string label, string source, string masked, Method method, ISet<string> tokens)
    {
        var problems = new List<string>();
        var lineStarts = LineStarts(source);
        var attached = new HashSet<int>();
        foreach (Match k in GuardKeyword.Matches(masked.Substring(method.Start, method.End - method.Start + 1)))
        {
            int at = method.Start + k.Index;
            int open = method.Start + k.Index + k.Length - 1;
            int close = Matching(masked, open, '(', ')');
            if (close < 0) continue;
            string condition = masked.Substring(open + 1, close - open - 1);
            var predicate = PredicateRegex.Match(condition);
            if (!predicate.Success) continue;
            int headEnd, returnAt;
            if (k.Groups[1].Value == "while") { headEnd = close; returnAt = close; }
            else if (!EndsInReturn(masked, close + 1, out headEnd, out returnAt)) continue;
            int firstLine = LineOf(lineStarts, at), lastLine = LineOf(lineStarts, headEnd);
            int returnLine = LineOf(lineStarts, returnAt);
            string tag = null; bool known = false;
            for (int line = firstLine; line <= returnLine && tag == null; line++)
            {
                if (line > lastLine && line < returnLine) continue;
                string text = LineText(source, lineStarts, line);
                var wait = WaitTag.Match(text);
                if (wait.Success) { tag = "wait:" + wait.Groups["token"].Value; known = tokens.Contains(wait.Groups["token"].Value); attached.Add(line); }
                else if (NotAWaitTag.IsMatch(text)) { tag = "not-a-wait"; known = true; attached.Add(line); }
            }
            if (tag == null)
                problems.Add($"{label}:{firstLine}: untagged hold in {method.Name}: `{k.Groups[1].Value}` reads {predicate.Value}; tag it `// wait:<token>` or `// not-a-wait: <what bounds it>`");
            else if (!known)
                problems.Add($"{label}:{firstLine}: {method.Name} tags a hold `{tag}`, which is not a token in BlacksiteWaits.All");
        }
        int bodyFirst = LineOf(lineStarts, method.Start), bodyLast = LineOf(lineStarts, method.End);
        for (int line = bodyFirst; line <= bodyLast; line++)
        {
            string text = LineText(source, lineStarts, line);
            var wait = WaitTag.Match(text);
            if (wait.Success && !tokens.Contains(wait.Groups["token"].Value))
            {
                string entry = $"{label}:{line}: {method.Name} tags a hold `wait:{wait.Groups["token"].Value}`, which is not a token in BlacksiteWaits.All";
                if (!problems.Contains(entry)) problems.Add(entry);
            }
            if ((wait.Success || NotAWaitTag.IsMatch(text)) && !attached.Contains(line))
                problems.Add($"{label}:{line}: {method.Name} has a `{(wait.Success ? "wait:" + wait.Groups["token"].Value : "not-a-wait")}` tag attached to no detected hold; "
                    + "the hold it names is no longer detected (update the predicates) or the tag is stale");
        }
        return problems;
    }

    // After an if's condition: a single `return ...;` statement, or a block whose last statement
    // is a return. headEnd is the return's semicolon, or the block's open brace; returnAt is the
    // closing return statement's semicolon.
    private static bool EndsInReturn(string masked, int from, out int headEnd, out int returnAt)
    {
        headEnd = returnAt = -1;
        int i = SkipSpace(masked, from);
        if (i >= masked.Length) return false;
        if (masked[i] == '{')
        {
            int close = Matching(masked, i, '{', '}');
            if (close < 0) return false;
            string inner = masked.Substring(i + 1, close - i - 1).TrimEnd();
            if (!inner.EndsWith(";")) return false;
            int statement = inner.Length - 2;
            while (statement >= 0 && inner[statement] != ';' && inner[statement] != '{' && inner[statement] != '}') statement--;
            headEnd = i;
            returnAt = i + 1 + inner.Length - 1;
            return Regex.IsMatch(inner.Substring(statement + 1), @"^\s*return\b");
        }
        int end = StatementEnd(masked, i);
        if (end < 0) return false;
        headEnd = returnAt = end;
        return Regex.IsMatch(masked.Substring(i, end - i), @"^return\b");
    }

    private static int StatementEnd(string masked, int from)
    {
        int depth = 0;
        for (int i = from; i < masked.Length; i++)
        {
            char c = masked[i];
            if (c == '(' || c == '[' || c == '{') depth++;
            else if (c == ')' || c == ']' || c == '}') depth--;
            else if (c == ';' && depth == 0) return i;
            if (depth < 0) return -1;
        }
        return -1;
    }

    private static int SkipSpace(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    private static int Matching(string masked, int open, char opener, char closer)
    {
        int depth = 0;
        for (int i = open; i < masked.Length; i++)
        {
            if (masked[i] == opener) depth++;
            else if (masked[i] == closer && --depth == 0) return i;
        }
        return -1;
    }

    private static List<int> LineStarts(string source)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < source.Length; i++) if (source[i] == '\n') starts.Add(i + 1);
        return starts;
    }

    // One-based.
    private static int LineOf(List<int> starts, int offset)
    {
        int index = starts.BinarySearch(offset);
        return (index >= 0 ? index : ~index - 1) + 1;
    }

    private static string LineText(string source, List<int> starts, int line)
    {
        int start = starts[line - 1];
        int end = line < starts.Count ? starts[line] : source.Length;
        return source.Substring(start, end - start);
    }

    /// <summary>
    /// The source with comments and string/char literal contents blanked to spaces (newlines
    /// kept, so offsets and line numbers are the source's). Interpolation holes stay code.
    /// </summary>
    internal static string Mask(string source)
    {
        var output = source.ToCharArray();
        int i = 0;
        Code(source, output, ref i, false);
        return new string(output);
    }

    private static void Blank(char[] output, int from, int to)
    {
        for (int i = from; i < to && i < output.Length; i++)
            if (output[i] != '\n' && output[i] != '\r') output[i] = ' ';
    }

    // Walks code; inside an interpolation hole it returns at the hole's closing brace.
    private static void Code(string s, char[] o, ref int i, bool hole)
    {
        int depth = 0;
        while (i < s.Length)
        {
            char c = s[i];
            char next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                int end = s.IndexOf('\n', i); if (end < 0) end = s.Length;
                Blank(o, i, end); i = end;
            }
            else if (c == '/' && next == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal); end = end < 0 ? s.Length : end + 2;
                Blank(o, i, end); i = end;
            }
            else if (c == '"' || ((c == '$' || c == '@') && (next == '"' || ((next == '$' || next == '@') && i + 2 < s.Length && s[i + 2] == '"'))))
            {
                String(s, o, ref i);
            }
            else if (c == '\'')
            {
                int start = i; i++;
                while (i < s.Length && s[i] != '\'' && s[i] != '\n') i += s[i] == '\\' ? 2 : 1;
                i++; Blank(o, start, i);
            }
            else if (hole && c == '{') { depth++; i++; }
            else if (hole && c == '}')
            {
                if (depth == 0) return;
                depth--; i++;
            }
            else i++;
        }
    }

    private static void String(string s, char[] o, ref int i)
    {
        bool interpolated = false, verbatim = false;
        while (s[i] != '"') { if (s[i] == '$') interpolated = true; if (s[i] == '@') verbatim = true; o[i] = ' '; i++; }
        o[i] = ' '; i++;
        while (i < s.Length)
        {
            char c = s[i];
            char next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (verbatim && c == '"' && next == '"') { Blank(o, i, i + 2); i += 2; }
            else if (!verbatim && c == '\\') { Blank(o, i, i + 2); i += 2; }
            else if (c == '"') { o[i] = ' '; i++; return; }
            else if (interpolated && c == '{' && next == '{') { Blank(o, i, i + 2); i += 2; }
            else if (interpolated && c == '}' && next == '}') { Blank(o, i, i + 2); i += 2; }
            else if (interpolated && c == '{')
            {
                o[i] = ' '; i++;
                Code(s, o, ref i, true);
                if (i < s.Length) { o[i] = ' '; i++; }
            }
            else { if (c != '\n' && c != '\r') o[i] = ' '; i++; }
        }
    }
}
