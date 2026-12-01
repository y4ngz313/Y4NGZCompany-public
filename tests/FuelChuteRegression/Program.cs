using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace Y4NGZCompany.Tests.FuelChuteRegression
{
    // #1904 S2: runs every row of the fuel chute regression project. A row source is any static class
    // with an `internal static readonly (string Id, string Name, Action Body)[] Rows` field, found by
    // reflection. Each row prints "PASS [id] name" or "FAIL [id] name: message"; the exit code is
    // nonzero when any row fails or two rows share an id.
    internal static class Program
    {
        private static int Main()
        {
            var rows = new List<(string Id, string Name, Action Body)>();
            foreach (Type type in typeof(Program).Assembly.GetTypes())
            {
                FieldInfo field = type.GetField("Rows", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null || field.FieldType != typeof((string Id, string Name, Action Body)[]))
                    continue;
                rows.AddRange(((string Id, string Name, Action Body)[])field.GetValue(null));
            }

            rows.Sort((a, b) => NumericPart(a.Id).CompareTo(NumericPart(b.Id)));

            int failed = 0;
            var seen = new HashSet<string>();
            foreach ((string id, string name, Action body) in rows)
            {
                if (!seen.Add(id))
                {
                    Console.WriteLine("FAIL [" + id + "] " + name + ": duplicate row id");
                    failed++;
                    continue;
                }

                try
                {
                    body();
                    Console.WriteLine("PASS [" + id + "] " + name);
                }
                catch (CheckFailedException ex)
                {
                    Console.WriteLine("FAIL [" + id + "] " + name + ": " + ex.Message);
                    failed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL [" + id + "] " + name + ": " + ex.GetType().Name + ": " + ex.Message);
                    failed++;
                }
            }

            if (failed > 0)
            {
                Console.WriteLine("Fuel chute regression checks failed (" + failed + " of " + rows.Count + " rows).");
                return 1;
            }

            Console.WriteLine("Fuel chute regression checks passed (" + rows.Count + " rows).");
            return 0;
        }

        // "1904-S2-R12" sorts by 12; ids without a trailing number sort last.
        private static int NumericPart(string id)
        {
            int r = id.LastIndexOf('R');
            if (r >= 0 && int.TryParse(id.Substring(r + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                return n;
            return int.MaxValue;
        }
    }
}
