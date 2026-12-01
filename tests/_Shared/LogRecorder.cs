#nullable disable
using System.Collections.Generic;
using BepInEx.Logging;

// Every line a real BepInEx ManualLogSource writes, with its level, read through the source's LogEvent.
// Hand production code `recorder.Log` and read the lines back. Suites that link this reference BepInEx.Core.
public sealed class LogRecorder
{
    public readonly ManualLogSource Log;
    public readonly List<(LogLevel Level, string Text)> Lines = new List<(LogLevel Level, string Text)>();

    public LogRecorder(string sourceName = "LogRecorder")
    {
        Log = new ManualLogSource(sourceName);
        Log.LogEvent += (_, e) => Lines.Add((e.Level, e.Data?.ToString()));
    }

    /// <summary>The text of each line written at <paramref name="level"/>, in order.</summary>
    public List<string> At(LogLevel level)
    {
        var lines = new List<string>();
        foreach ((LogLevel Level, string Text) line in Lines)
        {
            if (line.Level == level)
                lines.Add(line.Text);
        }

        return lines;
    }

    /// <summary>How many lines were written at <paramref name="level"/>.</summary>
    public int Count(LogLevel level) => At(level).Count;

    public void Clear() => Lines.Clear();
}
