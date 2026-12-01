using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using Y4NGZCore.Interop;
using static TestRun;

namespace Y4NGZCompany.Tests.CoreInteropRegression
{
    // This suite has no Y4NGZInteractions reference, so the bridge rows run with the mod absent.
    internal static class Program
    {
        private static int Main()
        {
            TestFindReturnsTheSameTypeOnEveryHit();
            TestFindMissReturnsNull();
            TestFindPicksUpTypeFromAssemblyLoadedLater();
            TestInteractionsNotLoadedReportsAbsentAndLogsInfoOnce();
            TestPackageFileComesFromTheFirstFolderThatHoldsIt();
            TestPackageFileFallsBackToTheFirstFolder();
            TestPackageFileSkipsMissingAndBlankFolders();
            TestManifestReadWithoutInteractionsReportsParserMissing();
            TestManifestReadReportsParserExceptionAsFailedRead();
            return Exit("CoreInteropRegression");
        }

        private static void TestFindReturnsTheSameTypeOnEveryHit()
        {
            Assert(
                ReferenceEquals(TypeLookup.Find("System.String"), typeof(string)),
                "Find did not resolve System.String through Type.GetType.");

            // Type.GetType does not search BepInEx.dll for a bare full name, so this hit comes from
            // the loaded-assembly walk; naming the type here loads the assembly.
            Type expected = typeof(ManualLogSource);
            Type first = TypeLookup.Find("BepInEx.Logging.ManualLogSource");
            Type second = TypeLookup.Find("BepInEx.Logging.ManualLogSource");
            Assert(ReferenceEquals(first, expected), "Find did not resolve BepInEx.Logging.ManualLogSource from the loaded assemblies.");
            Assert(ReferenceEquals(second, first), "A second Find for the same name returned a different Type.");
            Pass("TypeLookup.Find resolves a loaded type and returns the same Type on the next call.");
        }

        private static void TestFindMissReturnsNull()
        {
            Assert(TypeLookup.Find("Y4NGZCore.Tests.NoSuchType") == null, "Find returned a type for a name no assembly defines.");
            Assert(TypeLookup.Find(null) == null, "Find(null) returned a type.");
            Assert(TypeLookup.Find("   ") == null, "Find of a blank name returned a type.");
            Pass("TypeLookup.Find returns null for an unknown, null or blank name.");
        }

        private static void TestFindPicksUpTypeFromAssemblyLoadedLater()
        {
            const string probeName = "CoreInteropProbe.LateType";
            Assert(TypeLookup.Find(probeName) == null, "The probe type was found before its assembly existed.");

            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("CoreInteropProbe"),
                AssemblyBuilderAccess.Run);
            assembly.DefineDynamicModule("CoreInteropProbe")
                .DefineType(probeName, TypeAttributes.Public | TypeAttributes.Class)
                .CreateType();

            Type found = TypeLookup.Find(probeName);
            Assert(
                found != null && found.FullName == probeName,
                "Find still returned null after the probe type's assembly loaded; the first miss was cached.");
            Assert(ReferenceEquals(TypeLookup.Find(probeName), found), "The hit after the late load was not cached.");
            Pass("TypeLookup.Find does not cache a miss: a type from an assembly loaded later is found next call.");
        }

        private static void TestInteractionsNotLoadedReportsAbsentAndLogsInfoOnce()
        {
            const string logKey = "CoreInteropRegression.interactionsNotLoaded";
            const string line = "[CoreInteropRegression] Interactions mod not loaded; probe stays off; install Y4NGZInteractions.";
            var log = new ManualLogSource("CoreInteropRegression");
            var events = new List<LogEventArgs>();
            log.LogEvent += (sender, args) => events.Add(args);

            var resolved = new bool[2];
            var types = new InteractionsBridge.ApiTypes[2];
            var reasons = new string[2];
            try
            {
                for (int i = 0; i < 2; i++)
                    resolved[i] = InteractionsBridge.TryResolveApiTypes(log, logKey, line, out types[i], out reasons[i]);
            }
            catch (Exception e)
            {
                Fail("TryResolveApiTypes threw with Interactions absent: " + e);
                return;
            }

            for (int i = 0; i < 2; i++)
            {
                Assert(!resolved[i], $"Call {i + 1} resolved the Interactions API with the mod absent.");
                Assert(types[i] == null, $"Call {i + 1} returned API types with the mod absent.");
                Assert(
                    reasons[i] == InteractionsBridge.NotLoadedReason,
                    $"Call {i + 1} reason was '{reasons[i]}', expected '{InteractionsBridge.NotLoadedReason}'.");
            }

            Assert(events.Count == 1, $"Two calls with Interactions absent wrote {events.Count} log lines, expected 1.");
            Assert(
                events.Count == 1 && events[0].Level == LogLevel.Info && events[0].Data as string == line,
                "The absent line was not the caller's text at Info.");
            Pass("InteractionsBridge reports Interactions absent without throwing and logs one Info line per session.");
        }

        private const string PackFile = "probe.animationbundle";

        private static void TestPackageFileComesFromTheFirstFolderThatHoldsIt()
        {
            WithTempRoot("Package file order row", root =>
            {
                string empty = Folder(root, "empty", withFile: false);
                string second = Folder(root, "second", withFile: true);
                string third = Folder(root, "third", withFile: true);

                string resolved = InteractionsBridge.ResolvePackageFile(new[] { empty, second, third }, PackFile);
                Assert(resolved == Path.Combine(second, PackFile), $"Resolved '{resolved}', expected the file in the first folder that holds it.");
                resolved = InteractionsBridge.ResolvePackageFile(new[] { third, second }, PackFile);
                Assert(resolved == Path.Combine(third, PackFile), $"Resolved '{resolved}', expected the caller's first folder to win.");
                resolved = InteractionsBridge.ResolvePackageFile(FoldersEndingInAThrow(second), PackFile);
                Assert(resolved == Path.Combine(second, PackFile), $"Resolved '{resolved}' after reading past the folder that holds the file.");
                Pass("InteractionsBridge.ResolvePackageFile returns the file in the first folder, in the caller's order, and reads no further.");
            });
        }

        private static void TestPackageFileFallsBackToTheFirstFolder()
        {
            WithTempRoot("Package file fall-back row", root =>
            {
                string missing = Path.Combine(root, "missing");
                string empty = Folder(root, "empty", withFile: false);

                string resolved = InteractionsBridge.ResolvePackageFile(new[] { missing, empty }, PackFile);
                Assert(resolved == Path.Combine(missing, PackFile), $"With no folder holding the file the path was '{resolved}', expected the first folder's.");
                resolved = InteractionsBridge.ResolvePackageFile(new[] { null, "  ", empty }, PackFile);
                Assert(resolved == Path.Combine(empty, PackFile), $"With blank folders first the fall-back was '{resolved}', expected the first non-blank folder's.");
                resolved = InteractionsBridge.ResolvePackageFile(new[] { null, "" }, PackFile);
                Assert(resolved == null, $"With every folder blank the path was '{resolved}', expected null.");
                Pass("InteractionsBridge.ResolvePackageFile falls back to the path in the first non-blank folder when no folder holds the file.");
            });
        }

        private static void TestPackageFileSkipsMissingAndBlankFolders()
        {
            WithTempRoot("Package file skip row", root =>
            {
                string missing = Path.Combine(root, "missing");
                string holder = Folder(root, "holder", withFile: true);

                string resolved = InteractionsBridge.ResolvePackageFile(new[] { missing, null, " ", holder }, PackFile);
                Assert(resolved == Path.Combine(holder, PackFile), $"Resolved '{resolved}', expected a missing and a blank folder to be skipped.");
                Pass("InteractionsBridge.ResolvePackageFile skips a folder that does not exist and a blank one.");
            });
        }

        private static string Folder(string root, string name, bool withFile)
        {
            string folder = Path.Combine(root, name);
            Directory.CreateDirectory(folder);
            if (withFile)
                File.WriteAllText(Path.Combine(folder, PackFile), "probe");
            return folder;
        }

        private static IEnumerable<string> FoldersEndingInAThrow(string first)
        {
            yield return first;
            throw new InvalidOperationException("The probe read past the folder that holds the file.");
        }

        private static void WithTempRoot(string row, Action<string> body)
        {
            string root = Path.Combine(Path.GetTempPath(), "CoreInteropRegression-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                body(root);
            }
            catch (Exception e)
            {
                Fail(row + " threw: " + e);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        private static void TestManifestReadWithoutInteractionsReportsParserMissing()
        {
            bool read;
            InteractionsBridge.ManifestFields manifest;
            string reason;
            try
            {
                read = InteractionsBridge.TryReadManifest("{\"schemaVersion\":2}", out manifest, out reason);
            }
            catch (Exception e)
            {
                Fail("TryReadManifest threw with Interactions absent: " + e);
                return;
            }

            Assert(!read && manifest == null, "TryReadManifest returned a manifest with Interactions absent.");
            Assert(reason == "manifest_parser_missing", $"TryReadManifest reason was '{reason}', expected 'manifest_parser_missing'.");
            Pass("InteractionsBridge.TryReadManifest reports manifest_parser_missing without Interactions.");
        }

        // Runs last: TypeLookup keeps a hit, so once the stand-in manifest type exists the rows that
        // need it missing could no longer see it missing.
        private static void TestManifestReadReportsParserExceptionAsFailedRead()
        {
            // The assembly name stays free of "Y4NGZInteractions" so no other row sees Interactions as loaded.
            const string typeName = "Y4NGZInteractions.InteractionAnimationApi.Authoring.InteractionAnimationManifest";
            TypeBuilder type = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CoreInteropThrowingParser"), AssemblyBuilderAccess.Run)
                .DefineDynamicModule("CoreInteropThrowingParser")
                .DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
            MethodBuilder tryParse = type.DefineMethod(
                "TryParse",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(bool),
                new[] { typeof(string), type.MakeByRefType(), typeof(string).MakeByRefType() });
            tryParse.DefineParameter(2, ParameterAttributes.Out, "manifest");
            tryParse.DefineParameter(3, ParameterAttributes.Out, "error");
            ILGenerator il = tryParse.GetILGenerator();
            il.Emit(OpCodes.Ldstr, "boom");
            il.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor(new[] { typeof(string) }));
            il.Emit(OpCodes.Throw);
            type.CreateType();

            bool read;
            InteractionsBridge.ManifestFields manifest;
            string reason;
            try
            {
                read = InteractionsBridge.TryReadManifest("{}", out manifest, out reason);
            }
            catch (Exception e)
            {
                Fail("TryReadManifest let a parser exception through: " + e);
                return;
            }

            Assert(!read && manifest == null, "TryReadManifest returned a manifest after the parser threw.");
            Assert(
                reason != null
                    && reason.StartsWith("manifest_read_exception:", StringComparison.Ordinal)
                    && reason.Contains("InvalidOperationException")
                    && reason.Contains("boom"),
                $"TryReadManifest reason was '{reason}', expected manifest_read_exception naming InvalidOperationException and boom.");
            Pass("InteractionsBridge.TryReadManifest reports a parser exception as a failed read with the inner exception in the reason.");
        }
    }
}
