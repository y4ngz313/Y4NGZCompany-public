#nullable disable
using System;
using System.IO;

public static class RepoRoot
{
    private const string Marker = "Y4NGZCompany.slnx";

    public static string Find()
    {
        string baseDirectory = AppContext.BaseDirectory;
        string currentDirectory = Directory.GetCurrentDirectory();
        return WalkUp(baseDirectory)
            ?? WalkUp(currentDirectory)
            ?? throw new DirectoryNotFoundException(
                "Could not find " + Marker + " above " + baseDirectory + " or " + currentDirectory + ".");
    }

    private static string WalkUp(string start)
    {
        for (DirectoryInfo directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, Marker)))
                return directory.FullName;
        }

        return null;
    }
}
