#nullable disable
using System;

// Counting reporter for suites that keep running after a failed check: add `using static TestRun;`.
public static class TestRun
{
    public static int Passes;
    public static int Failures;

    public static void Assert(bool condition, string message)
    {
        if (condition)
            Passes++;
        else
            Fail(message);
    }

    public static void Pass(string message)
    {
        Passes++;
        Console.WriteLine("PASS: " + message);
    }

    public static void Fail(string message)
    {
        Failures++;
        Console.WriteLine("FAIL: " + message);
    }

    public static int Exit(string suite)
    {
        Console.WriteLine(suite + ": " + Passes + " passed, " + Failures + " failed");
        return Failures == 0 ? 0 : 1;
    }
}
