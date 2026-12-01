using System;
using Y4NGZCompany.Escalations.Bundy;
using Y4NGZCompany.Escalations.Bundy.AI;
using static Checks;

static class Program
{
    private const string MainSha256 = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private const string EmployeeSha256 = "FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210";
    private const string SackSha256 = "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789";
    private const string StaleSha256 = "00112233445566778899AABBCCDDEEFF000112233445566778899AABBCCDDEEFF";

    private static int _rows;
    private static int _failures;

    private static int Main()
    {
        RunRuntimeReferenceGateRows();
        RunLoaderRows();

        Console.WriteLine($"{(_failures == 0 ? "PASS" : "FAIL")} {_rows - _failures}/{_rows} Bundy loader regression rows");
        return _failures == 0 ? 0 : 1;
    }

    private static void RunLoaderRows()
    {
        RunRow("R-loader-1 loader accepts a complete asset set whose hashes match", CompleteAssetSetAccepted);
        RunRow("R-loader-2 loader refuses a stale bundle at plugin start", StaleBundleRefused);
        RunRow("R-loader-3 loader refuses a missing file without cascading failures", MissingFileRefused);
        RunRow("R-loader-4 loader refuses a build carrying no expected SHA-256", MissingExpectedHashRefused);
        RunRow("R-loader-5 loader refuses and names each missing address or component", MissingAssetRefused);
        RunRow("R-loader-6 loader reports only the open failure when the main bundle did not open", UnopenedMainBundleRefused);
        RunRow("R-loader-7 loader aggregates simultaneous faults in order on one error line", SimultaneousFaultsReportedInOrder);
    }

    private static void CompleteAssetSetAccepted()
    {
        var facts = CompleteAssetFacts();
        var verdict = BundyAssetValidation.Evaluate(facts);
        Require(verdict.Accepted, "complete asset set was rejected: " + verdict.ErrorMessage);
        Require(verdict.ErrorMessage == string.Empty, "accepted asset set reported an error");

        facts.MainBundle.ActualSha256 = facts.MainBundle.ExpectedSha256.ToLowerInvariant();
        facts.EmployeeBundle.ActualSha256 = facts.EmployeeBundle.ExpectedSha256.ToLowerInvariant();
        facts.SackBundle.ActualSha256 = facts.SackBundle.ExpectedSha256.ToLowerInvariant();
        verdict = BundyAssetValidation.Evaluate(facts);
        Require(verdict.Accepted, "hash casing changed acceptance: " + verdict.ErrorMessage);
        Require(verdict.ErrorMessage == string.Empty, "case-insensitive hash match reported an error");
    }

    private static void StaleBundleRefused()
    {
        var facts = CompleteAssetFacts();
        foreach (var bundle in new[] { facts.MainBundle, facts.EmployeeBundle, facts.SackBundle })
        {
            bundle.ActualSha256 = StaleSha256;
            var verdict = BundyAssetValidation.Evaluate(facts);
            RequireSingleFailure(verdict, bundle.FileName, "SHA-256", StaleSha256, bundle.ExpectedSha256);
            bundle.ActualSha256 = bundle.ExpectedSha256;
        }
    }

    private static void MissingFileRefused()
    {
        var facts = CompleteAssetFacts();
        foreach (var bundle in new[] { facts.MainBundle, facts.EmployeeBundle, facts.SackBundle })
        {
            string expectedHash = bundle.ExpectedSha256;
            bundle.FilePresent = false;
            bundle.ExpectedSha256 = string.Empty;
            bundle.ActualSha256 = string.Empty;
            bundle.Opened = false;

            var verdict = BundyAssetValidation.Evaluate(facts);
            RequireSingleFailure(verdict, bundle.FileName, "missing");

            bundle.FilePresent = true;
            bundle.ExpectedSha256 = expectedHash;
            bundle.ActualSha256 = expectedHash;
            bundle.Opened = true;
        }
    }

    private static void MissingExpectedHashRefused()
    {
        var facts = CompleteAssetFacts();
        foreach (var bundle in new[] { facts.MainBundle, facts.EmployeeBundle, facts.SackBundle })
        {
            string expectedHash = bundle.ExpectedSha256;
            bundle.ExpectedSha256 = string.Empty;
            var verdict = BundyAssetValidation.Evaluate(facts);
            RequireSingleFailure(verdict, bundle.FileName, "expected SHA-256");
            bundle.ExpectedSha256 = expectedHash;
        }
    }

    private static void MissingAssetRefused()
    {
        var cases = new (string Name, Action<BundyAssetFacts> Remove)[]
        {
            (BundyAssetValidation.ChainsawPrefabName, facts =>
            {
                facts.ChainsawPrefabFound = false;
                facts.ChainsawHasNetworkObject = false;
                facts.ChainsawHasAI = false;
            }),
            ("NetworkObject", facts => facts.ChainsawHasNetworkObject = false),
            ("BundyAIChainsaw", facts => facts.ChainsawHasAI = false),
            (BundyAssetValidation.AltBloodMaterialName, facts => facts.AltBloodMaterialFound = false),
            (BundyAssetValidation.EmployeePrefabName, facts => facts.EmployeePrefabFound = false),
            (BundyAssetValidation.SackPrefabName, facts => facts.SackPrefabFound = false)
        };

        foreach (var missing in cases)
        {
            var facts = CompleteAssetFacts();
            missing.Remove(facts);
            var verdict = BundyAssetValidation.Evaluate(facts);
            RequireSingleFailure(verdict, missing.Name);
        }
    }

    private static void UnopenedMainBundleRefused()
    {
        var facts = CompleteAssetFacts();
        facts.MainBundle.Opened = false;
        facts.ChainsawPrefabFound = false;
        facts.ChainsawHasNetworkObject = false;
        facts.ChainsawHasAI = false;
        facts.AltBloodMaterialFound = false;

        var verdict = BundyAssetValidation.Evaluate(facts);
        RequireSingleFailure(verdict, BundyAssetValidation.MainBundleFileName, "opened", "AssetBundle");
    }

    private static void SimultaneousFaultsReportedInOrder()
    {
        var facts = CompleteAssetFacts();
        facts.MainBundle.ActualSha256 = StaleSha256;
        facts.EmployeeBundle.FilePresent = false;
        facts.EmployeeBundle.ExpectedSha256 = string.Empty;
        facts.EmployeeBundle.ActualSha256 = string.Empty;
        facts.EmployeeBundle.Opened = false;
        facts.EmployeePrefabFound = false;
        facts.SackBundle.Opened = false;
        facts.SackPrefabFound = false;
        facts.ChainsawHasNetworkObject = false;
        facts.ChainsawHasAI = false;
        facts.AltBloodMaterialFound = false;

        var verdict = BundyAssetValidation.Evaluate(facts);
        string[] expectedFailures =
        {
            BundyAssetValidation.MainBundleFileName,
            BundyAssetValidation.EmployeeBundleFileName,
            BundyAssetValidation.SackBundleFileName,
            "NetworkObject",
            "BundyAIChainsaw",
            BundyAssetValidation.AltBloodMaterialName
        };
        Require(!verdict.Accepted, "asset set with simultaneous faults was accepted");
        Require(verdict.Failures.Count == expectedFailures.Length,
            $"expected {expectedFailures.Length} root causes, got {verdict.Failures.Count}: {verdict.ErrorMessage}");
        Require(verdict.ErrorMessage.IndexOf('\r') < 0 && verdict.ErrorMessage.IndexOf('\n') < 0,
            "combined error spans more than one line");

        int previousIndex = -1;
        for (int i = 0; i < expectedFailures.Length; i++)
        {
            string expected = expectedFailures[i];
            RequireContains(verdict.Failures[i], expected);
            int index = verdict.ErrorMessage.IndexOf(expected, previousIndex + 1, StringComparison.Ordinal);
            Require(index > previousIndex, $"combined error omitted or reordered '{expected}'");
            previousIndex = index;
        }
        RequireContains(verdict.Failures[0], StaleSha256, MainSha256);
        RequireContains(verdict.ErrorMessage, StaleSha256, MainSha256);
    }

    private static BundyAssetFacts CompleteAssetFacts()
    {
        return new BundyAssetFacts
        {
            MainBundle = CompleteBundleFacts(BundyAssetValidation.MainBundleFileName, MainSha256),
            EmployeeBundle = CompleteBundleFacts(BundyAssetValidation.EmployeeBundleFileName, EmployeeSha256),
            SackBundle = CompleteBundleFacts(BundyAssetValidation.SackBundleFileName, SackSha256),
            ChainsawPrefabFound = true,
            ChainsawHasNetworkObject = true,
            ChainsawHasAI = true,
            AltBloodMaterialFound = true,
            EmployeePrefabFound = true,
            SackPrefabFound = true
        };
    }

    private static BundyBundleFacts CompleteBundleFacts(string fileName, string sha256)
    {
        return new BundyBundleFacts
        {
            FileName = fileName,
            FilePresent = true,
            ExpectedSha256 = sha256,
            ActualSha256 = sha256,
            Opened = true
        };
    }

    private static void RequireSingleFailure(BundyAssetVerdict verdict, params string[] fragments)
    {
        Require(!verdict.Accepted, "invalid asset set was accepted");
        Require(verdict.Failures.Count == 1,
            $"expected one root cause, got {verdict.Failures.Count}: {verdict.ErrorMessage}");
        RequireContains(verdict.Failures[0], fragments);
        RequireContains(verdict.ErrorMessage, fragments);
    }

    private static void RequireContains(string text, params string[] fragments)
    {
        foreach (string fragment in fragments)
            Require(text.Contains(fragment, StringComparison.Ordinal), $"failure omitted '{fragment}': {text}");
    }

    private static void RunRuntimeReferenceGateRows()
    {
        RunRow("R-gate-1 stable frames: ResolveRuntimeReferences is not called per Update", StableFramesDoNotResolve);
        RunRow("R-gate-2 invalidate resolves once", InvalidateResolvesOnce);
        RunRow("R-gate-3 persistent miss is throttled", PersistentMissIsThrottled);
        RunRow("R-gate-4 miss after recovery resolves immediately", MissAfterRecoveryResolvesImmediately);
    }

    private static void StableFramesDoNotResolve()
    {
        var gate = new BundyRuntimeReferenceGate();
        Require(ResolveFrame(gate, true, 0f), "the initial frame must resolve");
        for (int frame = 1; frame <= 600; frame++)
            ResolveFrame(gate, true, frame / 60f);

        Require(gate.ResolveCount == 1, $"stable frames resolved {gate.ResolveCount} times instead of once");
        Require(!gate.ShouldResolve(true, 1000000f), "stable references must not expire with time");
    }

    private static void InvalidateResolvesOnce()
    {
        foreach (bool allPresent in new[] { true, false })
        {
            var gate = new BundyRuntimeReferenceGate();
            Require(ResolveFrame(gate, false, 0f), "the initial missing frame must resolve");
            gate.Invalidate();
            Require(ResolveFrame(gate, allPresent, 0.25f), "invalidation must bypass completeness and the miss cooldown");
            Require(gate.ResolveCount == 2, "invalidation must trigger exactly one additional resolve");

            for (int frame = 1; frame <= 600; frame++)
                ResolveFrame(gate, true, 0.25f + frame / 60f);
            Require(gate.ResolveCount == 2, "invalidation must be consumed by MarkResolved");
        }
    }

    private static void PersistentMissIsThrottled()
    {
        var gate = new BundyRuntimeReferenceGate();
        Require(ResolveFrame(gate, true, 0f), "the initial frame must resolve");
        float lastMissResolveAt = float.NegativeInfinity;
        for (int frame = 1; frame <= 600; frame++)
        {
            float now = frame / 60f;
            bool resolved = ResolveFrame(gate, false, now);
            if (frame == 1)
                Require(resolved, "the first miss must resolve without waiting for the initial resolve cooldown");
            if (!resolved)
                continue;

            Require(now >= lastMissResolveAt + BundyRuntimeReferenceGate.MissRetryIntervalSeconds,
                "persistent misses must not resolve more than once per retry interval");
            lastMissResolveAt = now;
        }

        Require(gate.ResolveCount > 2, "persistent misses must retry beyond the first missing frame");
        Require(gate.ResolveCount <= 10f / BundyRuntimeReferenceGate.MissRetryIntervalSeconds + 2f,
            $"persistent misses resolved {gate.ResolveCount} times in ten seconds");
    }

    private static void MissAfterRecoveryResolvesImmediately()
    {
        var gate = new BundyRuntimeReferenceGate();
        Require(ResolveFrame(gate, true, 0f), "the initial frame must resolve");
        Require(ResolveFrame(gate, false, 0.1f), "the first miss must resolve immediately");
        Require(!ResolveFrame(gate, false, 0.2f), "a continuing miss must wait for its retry interval");
        Require(!ResolveFrame(gate, true, 0.3f), "recovered references must not resolve");
        Require(ResolveFrame(gate, false, 0.4f), "a new miss after recovery must bypass the previous miss cooldown");
        Require(!ResolveFrame(gate, false, 0.5f), "the new miss must start its own retry interval");
        Require(gate.ResolveCount == 3, "only the initial resolve and two distinct misses must resolve");
    }

    private static bool ResolveFrame(BundyRuntimeReferenceGate gate, bool allPresent, float now)
    {
        if (!gate.ShouldResolve(allPresent, now))
            return false;

        gate.MarkResolved(now);
        return true;
    }

    private static void RunRow(string name, Action row)
    {
        _rows++;
        try
        {
            row();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception error)
        {
            _failures++;
            Console.Error.WriteLine($"FAIL {name}: {error.Message}");
        }
    }
}
