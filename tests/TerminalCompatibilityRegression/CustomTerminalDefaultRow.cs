using System;
using System.Diagnostics;
using System.IO;

internal static class CustomTerminalDefaultRow
{
    internal static void Run()
    {
        const string row = "[S1-R1 CustomTerminalBoundDefaultAndPersistedOff]";
        string fixture = Path.Combine(AppContext.BaseDirectory, "ShipSystemsConfigRegression", "ShipSystemsConfigRegression.dll");
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        start.ArgumentList.Add(fixture);
        start.ArgumentList.Add("--terminal-default-contract");
        using Process child = Process.Start(start);
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(30000))
        {
            child.Kill(entireProcessTree: true);
            throw new Exception(row + " config-binding fixture timed out.");
        }

        string standardOutput = output.GetAwaiter().GetResult();
        string standardError = error.GetAwaiter().GetResult();
        if (child.ExitCode != 0)
            throw new Exception($"{row} config-binding fixture failed (exit {child.ExitCode}):\n{standardError}{standardOutput}");
        Console.WriteLine(row + " " + standardOutput.TrimEnd());
    }
}
