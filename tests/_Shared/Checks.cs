#nullable disable
using System;

// Throwing assertions for suites that stop at the first failed check: add `using static Checks;`.
public static class Checks
{
    public static int Passed;

    public static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        Passed++;
    }

    public static void Check(string message, bool condition) => Check(condition, message);

    public static void Assert(bool condition, string message) => Check(condition, message);

    public static void Require(bool condition, string message) => Check(condition, message);
}
