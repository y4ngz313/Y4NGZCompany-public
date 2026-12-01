using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using Y4NGZCompany.Core;

// The one plugin type YoutubeVideoResolver logs through; Run points it at a capturing source.
namespace Y4NGZCompany.Bootstrap
{
    internal static class TakeoverBootstrap
    {
        internal const string PLUGIN_VERSION = "test";
        internal static ManualLogSource Log;
    }
}

namespace ModuleDecouplingRegression
{
    /// <summary>
    /// The shipped YoutubeVideoResolver's Allow YouTube takeover videos switch. BepInEx.Paths is
    /// pointed at a throwaway folder by reflection, a cached video is seeded where the resolver
    /// looks, and fake yt-dlp and FFmpeg files stand in for the tools, so a broken gate returns a
    /// fake instead of downloading one. The one process a row starts is the shell writing a proof
    /// file, with the switch on, to show the switched-off call would have run. The one resolution
    /// started with the switch on waits on the resolver's tool gate until the switch is off.
    /// </summary>
    internal static class YoutubeSwitchChecks
    {
        private const string SeededLink = "https://www.youtube.com/watch?v=abcdefghijk";
        private const string UnseededLink = "https://www.youtube.com/watch?v=zzzzzzzzzzz";
        private const string QueuedLink = "https://www.youtube.com/watch?v=qqqqqqqqqqq";
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        private static readonly TimeSpan TaskWait = TimeSpan.FromSeconds(30d);

        internal static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(Path.GetTempPath(), "YoutubeSwitchChecks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            PropertyInfo cachePath = typeof(Paths).GetProperty("CachePath", BindingFlags.Public | BindingFlags.Static);
            string originalCachePath = Paths.CachePath;
            var log = new ManualLogSource("YoutubeSwitchChecks");
            var lines = new List<(LogLevel Level, string Text)>();
            log.LogEvent += (sender, args) => { lock (lines) lines.Add((args.Level, args.Data?.ToString() ?? string.Empty)); };
            Y4NGZCompany.Bootstrap.TakeoverBootstrap.Log = log;
            try
            {
                cachePath.GetSetMethod(true).Invoke(null, new object[] { root });
                string seeded = SeedCachedVideo(assert, SeededLink);
                if (seeded == null)
                    return;
                SetAllowedTogglesTheCache(assert, seeded);
                SwitchOffNeverTouchesTheNetworkOrTheCache(assert, seeded);
                SwitchOffStopsEveryToolStage(assert, root);
                QueuedResolutionStopsWhenSwitchedOff(assert, lines);
            }
            finally
            {
                YoutubeVideoResolver.SetAllowed(false);
                SetField("_validatedFfmpegPath", null);
                Y4NGZCompany.Bootstrap.TakeoverBootstrap.Log = null;
                cachePath.GetSetMethod(true).Invoke(null, new object[] { originalCachePath });
                try { Directory.Delete(root, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static T Call<T>(string method, params object[] args) =>
            (T)typeof(YoutubeVideoResolver).GetMethod(method, Private).Invoke(null, args);

        private static object GetField(string name) => typeof(YoutubeVideoResolver).GetField(name, Private).GetValue(null);

        private static void SetField(string name, object value) => typeof(YoutubeVideoResolver).GetField(name, Private).SetValue(null, value);

        // The video file the resolver's own key and folder helpers name for a link: a valid MP4
        // header ("ftyp" at byte 4) and more than the resolver's minimum length. Null when the
        // link is not one the resolver recognises.
        private static string SeedCachedVideo(Action<bool, string> assert, string link)
        {
            bool recognised = YoutubeVideoResolver.TryNormalizeYoutubeUrl(link, out string normalized);
            assert(recognised, "YouTube switch: " + link + " is not a recognised link, so nothing was seeded.");
            if (!recognised)
                return null;
            string version = (string)typeof(YoutubeVideoResolver).GetField("CacheFormatVersion", Private).GetRawConstantValue();
            string key = Call<string>("ComputeTextSha256", version + "\n" + normalized);
            string videos = Path.Combine(Call<string>("GetToolCacheRoot"), "videos");
            Directory.CreateDirectory(videos);

            var bytes = new byte[128 * 1024];
            bytes[4] = (byte)'f';
            bytes[5] = (byte)'t';
            bytes[6] = (byte)'y';
            bytes[7] = (byte)'p';
            string path = Path.Combine(videos, key + ".mp4");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        // A fresh yt-dlp of the minimum length and a validated FFmpeg path, both fakes: with them
        // a resolver whose gate is broken returns a fake tool instead of downloading a real one.
        private static void SeedFakeTools()
        {
            string toolRoot = Call<string>("GetToolCacheRoot");
            int minimum = (int)typeof(YoutubeVideoResolver).GetField("MinimumBinaryLength", Private).GetRawConstantValue();
            File.WriteAllBytes(Path.Combine(toolRoot, Call<string>("GetYtDlpBinaryName")), new byte[minimum]);
            string ffmpeg = Path.Combine(toolRoot, "fake-ffmpeg.bin");
            File.WriteAllBytes(ffmpeg, new byte[16]);
            SetField("_validatedFfmpegPath", ffmpeg);
        }

        private static void SetAllowedTogglesTheCache(Action<bool, string> assert, string seeded)
        {
            YoutubeVideoResolver.SetAllowed(true);
            bool foundOn = YoutubeVideoResolver.TryGetCachedVideo(SeededLink, out string pathOn);
            YoutubeVideoResolver.SetAllowed(false);
            bool foundOff = YoutubeVideoResolver.TryGetCachedVideo(SeededLink, out string pathOff);
            bool allowedOff = YoutubeVideoResolver.IsAllowed;
            YoutubeVideoResolver.SetAllowed(true);
            bool foundAgain = YoutubeVideoResolver.TryGetCachedVideo(SeededLink, out string pathAgain);
            bool allowedAgain = YoutubeVideoResolver.IsAllowed;
            YoutubeVideoResolver.SetAllowed(false);

            assert(foundOn && string.Equals(pathOn, seeded, StringComparison.OrdinalIgnoreCase),
                "YouTube switch on: the seeded cache file was not found by TryGetCachedVideo (found=" + foundOn + ", path=" + pathOn + ").");
            assert(!foundOff && pathOff == null && !allowedOff,
                "YouTube switch off: the seeded cache file was still found or IsAllowed stayed true.");
            assert(foundAgain && allowedAgain && string.Equals(pathAgain, seeded, StringComparison.OrdinalIgnoreCase),
                "YouTube switch on again: the seeded cache file was not found again or IsAllowed stayed false.");
        }

        private static void SwitchOffNeverTouchesTheNetworkOrTheCache(Action<bool, string> assert, string seeded)
        {
            string toolRoot = Call<string>("GetToolCacheRoot");
            var inFlight = (IDictionary)GetField("InFlightResolutions");
            assert(inFlight.Count == 0, "YouTube switch off: the in-flight map was not empty before the rows ran.");
            string[] before = Files(toolRoot);

            YoutubeVideoResolver.SetAllowed(false);
            YoutubeVideoResolver.Prefetch(UnseededLink);
            YoutubeVideoResolver.Prefetch(SeededLink);
            assert(inFlight.Count == 0, "YouTube switch off: Prefetch started a resolution (in flight: " + inFlight.Count + ").");

            Task<YoutubeVideoStreams> resolve = YoutubeVideoResolver.ResolveAsync(UnseededLink);
            assert(resolve.IsCompleted && resolve.Status == TaskStatus.RanToCompletion && resolve.Result == null,
                "YouTube switch off: ResolveAsync did not return an already-completed null result (status " + resolve.Status + ").");
            Task<YoutubeVideoStreams> resolveSeeded = YoutubeVideoResolver.ResolveAsync(SeededLink);
            assert(resolveSeeded.IsCompleted && resolveSeeded.Result == null,
                "YouTube switch off: ResolveAsync for a cached link did not return an already-completed null result.");
            assert(inFlight.Count == 0, "YouTube switch off: ResolveAsync left a resolution in flight (" + inFlight.Count + ").");

            bool cached = YoutubeVideoResolver.TryGetCachedVideo(SeededLink, out string path);
            assert(!cached && path == null && File.Exists(seeded),
                "YouTube switch off: TryGetCachedVideo returned the seeded file (cached=" + cached + ", path=" + path + ").");

            string[] after = Files(toolRoot);
            assert(before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase),
                "YouTube switch off: the tool cache changed: " + string.Join(", ", after.Except(before, StringComparer.OrdinalIgnoreCase)));
            assert(!after.Any(file => Path.GetFileName(file).StartsWith("yt-dlp", StringComparison.OrdinalIgnoreCase)
                                      || Path.GetFileName(file).StartsWith("ffmpeg", StringComparison.OrdinalIgnoreCase)),
                "YouTube switch off: a yt-dlp or ffmpeg file appeared in the tool cache.");
        }

        // Each helper ResolveCoreAsync runs a stage through (the yt-dlp and FFmpeg downloads, the
        // yt-dlp run, the border scan and fill) refuses once the switch is off.
        private static void SwitchOffStopsEveryToolStage(Action<bool, string> assert, string root)
        {
            bool windows = Path.DirectorySeparatorChar == '\\';
            string shell = windows ? (Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe") : "/bin/sh";
            Func<string, string> writeProof = proof => windows
                ? "/c echo x> \"" + proof + "\""
                : "-c \"echo x > '" + proof + "'\"";

            string proofOn = Path.Combine(root, "proof-on.txt");
            YoutubeVideoResolver.SetAllowed(true);
            Task control = Call<Task>("RunProcessAsync", shell, writeProof(proofOn));
            YoutubeVideoResolver.SetAllowed(false);
            assert(control.Wait(TaskWait) && File.Exists(proofOn),
                "YouTube switch on: the shell did not write its proof file, so the switched-off row below proves nothing.");

            string proofOff = Path.Combine(root, "proof-off.txt");
            ExpectSwitchedOff(assert, "RunProcessAsync", Call<Task>("RunProcessAsync", shell, writeProof(proofOff)));
            assert(!File.Exists(proofOff), "YouTube switch off: RunProcessAsync started the shell, which wrote its proof file.");

            string download = Path.Combine(root, "download.bin");
            ExpectSwitchedOff(assert, "DownloadFileAsync", Call<Task>("DownloadFileAsync", "http://127.0.0.1:9/never", download));
            assert(!File.Exists(download), "YouTube switch off: DownloadFileAsync created its destination file.");

            SeedFakeTools();
            string toolRoot = Call<string>("GetToolCacheRoot");
            string[] before = Files(toolRoot);
            ExpectSwitchedOff(assert, "EnsureYtDlpAsync", Call<Task>("EnsureYtDlpAsync"));
            ExpectSwitchedOff(assert, "EnsureFfmpegAsync", Call<Task>("EnsureFfmpegAsync"));
            string[] after = Files(toolRoot);
            assert(before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase),
                "YouTube switch off: a tool helper changed the tool cache: " + string.Join(", ", after.Except(before, StringComparer.OrdinalIgnoreCase)));
        }

        // A resolution started with the switch on and queued behind the tool gate, which the
        // switch then turns off, completes empty with one Info line and no Warning, and leaves
        // nothing in flight and nothing new in the tool cache.
        private static void QueuedResolutionStopsWhenSwitchedOff(Action<bool, string> assert, List<(LogLevel Level, string Text)> lines)
        {
            var inFlight = (IDictionary)GetField("InFlightResolutions");
            var gate = (SemaphoreSlim)GetField("BinaryGate");
            string toolRoot = Call<string>("GetToolCacheRoot");
            string[] before = Files(toolRoot);
            lock (lines) lines.Clear();

            assert(gate.Wait(TaskWait), "YouTube switch: the resolver's tool gate could not be taken.");
            Task<YoutubeVideoStreams> queued;
            try
            {
                YoutubeVideoResolver.SetAllowed(true);
                queued = YoutubeVideoResolver.ResolveAsync(QueuedLink);
                assert(!queued.IsCompleted && inFlight.Count == 1,
                    "YouTube switch on: the resolution did not queue behind the tool gate (completed=" + queued.IsCompleted + ").");
                YoutubeVideoResolver.SetAllowed(false);
            }
            finally
            {
                gate.Release();
            }

            assert(queued.Wait(TaskWait) && queued.Result == null,
                "YouTube switch off: the queued resolution did not complete empty (status " + queued.Status + ").");
            assert(inFlight.Count == 0, "YouTube switch off: the queued resolution stayed in flight (" + inFlight.Count + ").");
            string[] after = Files(toolRoot);
            assert(before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase),
                "YouTube switch off: the queued resolution changed the tool cache: " + string.Join(", ", after.Except(before, StringComparer.OrdinalIgnoreCase)));

            List<(LogLevel Level, string Text)> logged;
            lock (lines) logged = lines.ToList();
            assert(!logged.Any(line => line.Level == LogLevel.Warning || line.Level == LogLevel.Error),
                "YouTube switch off: the stopped resolution logged a warning: "
                + string.Join(" | ", logged.Where(line => line.Level <= LogLevel.Warning).Select(line => line.Text)));
            assert(logged.Count(line => line.Level == LogLevel.Info && line.Text.Contains("was switched off")) == 1,
                "YouTube switch off: the stopped resolution did not log its one Info line: "
                + string.Join(" | ", logged.Select(line => line.Text)));
        }

        private static void ExpectSwitchedOff(Action<bool, string> assert, string helper, Task task)
        {
            try { task.Wait(TaskWait); }
            catch (AggregateException) { }
            Exception error = task.Exception?.GetBaseException();
            assert(task.IsFaulted && error != null && error.GetType().Name == "SwitchedOffException",
                "YouTube switch off: " + helper + " did not refuse (status " + task.Status + ", "
                + (error?.GetType().Name ?? "no exception") + ").");
        }

        private static string[] Files(string folder) =>
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
