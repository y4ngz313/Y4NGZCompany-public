#nullable disable
using System;
using System.Collections.Generic;

public sealed class CheckFailedException : Exception
{
    public CheckFailedException(string message) : base(message)
    {
    }
}

public static class Check
{
    public static void That(bool condition, string message)
    {
        if (!condition)
            throw new CheckFailedException(message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailedException(message + " (expected " + expected + ", got " + actual + ")");
    }

    public static void Near(float expected, float actual, float tolerance, string message)
    {
        if (Math.Abs(expected - actual) > tolerance)
            throw new CheckFailedException(message + " (expected " + expected + ", got " + actual + ")");
    }
}
