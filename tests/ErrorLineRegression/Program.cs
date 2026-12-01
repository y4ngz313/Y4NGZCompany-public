using static TestRun;

namespace ErrorLineRegression
{
    /// <summary>
    /// The error lines the log standard asks for, driven through the plain code that decides to
    /// log, gates and words each one, against the shared log recorder: the level, the guard and
    /// that the line names the object. Each row starts from a fresh session and recorder.
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            MissingAssetRows.Run();
            MessageDropRows.Run();
            ConfigEntryRows.Run();

            return Exit("ErrorLineRegression");
        }
    }
}
