using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using Y4NGZCompany.Core;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;

internal static class Program
{
    private static readonly BlacksiteLandingCacheHeader Header = new BlacksiteLandingCacheHeader("1.0.0", "abc123", 1);
    private static readonly Vector3 CrewShip = new Vector3(-3f, 1f, -15f);

    private static void Main()
    {
        Run("R1 round-trip", "persisted seals lose candidate, pose, access, route or float bits", RoundTrip);
        Run("R2 header-invalidation", "incompatible generations reuse old placements", HeaderInvalidation);
        Run("R3 key-isolation", "different moon/squad/crew-ship/datum inputs share a placement", KeyIsolation);
        Run("R4 ineligible-seals", "failure or bound-time seals reach disk", IneligibleSeals);
        Run("R5 corrupt-recovery", "bad files throw, warn repeatedly or leave partial entries", CorruptRecovery);
        Run("R6 disabled-no-io", "disabled or hash-pending caches touch disk", DisabledNoIo);
        Run("R7 atomic-preservation", "replacement loses sibling entries or leaves temporary files", AtomicPreservation);
    }

    private static void Run(string row, string bug, Action<string> action)
    {
        string directory = Path.Combine(Path.GetTempPath(), "BlacksiteLandingCacheChecks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            action(directory);
            Console.WriteLine("PASS " + row);
        }
        catch (Exception ex) { throw new InvalidOperationException(row + " catches " + bug + ": " + ex.Message, ex); }
        finally { Directory.Delete(directory, true); }
    }

    // R1 catches serializers that omit a plan field, flatten hover kinds, sanitize NaN or round pose floats.
    private static void RoundTrip(string directory)
    {
        string path = Path.Combine(directory, "cache.json");
        var warnings = new List<string>();
        var cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        var ground = Entry(0, BlacksiteLandingSealMode.Ground);
        var hover = Entry(1, BlacksiteLandingSealMode.HoverObstructed);
        var clear = Entry(2, BlacksiteLandingSealMode.HoverClear);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Store(cache, ground);
            Store(cache, hover);
            Store(cache, clear);
            cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
            EqualEntry(ground, Candidate(cache, ground.Key));
            EqualEntry(hover, Candidate(cache, hover.Key));
            EqualEntry(clear, Candidate(cache, clear.Key));
        }
        finally { CultureInfo.CurrentCulture = previous; }
        Require(warnings.Count == 0, "valid round trip emitted a warning");
    }

    // R2 catches any omitted generation guard and a rewrite that carries incompatible entries forward.
    private static void HeaderInvalidation(string directory)
    {
        var headers = new[]
        {
            new BlacksiteLandingCacheHeader("1.0.1", Header.ShipBundleHash, Header.LandingPolicyVersion),
            new BlacksiteLandingCacheHeader(Header.PluginVersion, "changed-bundle", Header.LandingPolicyVersion),
            new BlacksiteLandingCacheHeader(Header.PluginVersion, Header.ShipBundleHash, Header.LandingPolicyVersion + 1),
            Header,
        };
        string[] reasons = { "header-plugin-version", "header-bundle-hash", "header-policy-version", "header-schema" };
        for (int i = 0; i < headers.Length; i++)
        {
            string path = Path.Combine(directory, i + ".json");
            var old = Entry(0, BlacksiteLandingSealMode.Ground);
            Store(new BlacksiteLandingPlacementCache(path, Header, _ => { }), old);
            if (i == 3)
            {
                // Simulate another schema on disk; the production schema remains a compile-time constant.
                var root = Y4NGZJson.Parse(File.ReadAllText(path));
                root.GetObject("header").SetInt("schema", BlacksiteLandingCacheHeader.SchemaVersion + 1);
                File.WriteAllText(path, Y4NGZJson.Write(root));
            }
            var warnings = new List<string>();
            var cache = new BlacksiteLandingPlacementCache(path, headers[i], warnings.Add);
            Miss(cache, old.Key, reasons[i]);
            var replacement = Entry(9, BlacksiteLandingSealMode.HoverClear);
            Store(cache, replacement);
            cache = new BlacksiteLandingPlacementCache(path, headers[i], warnings.Add);
            EqualEntry(replacement, Candidate(cache, replacement.Key));
            Miss(cache, old.Key, "no-entry");
            var written = Y4NGZJson.Parse(File.ReadAllText(path));
            var header = written.GetObject("header");
            Require(header.GetInt("schema") == BlacksiteLandingCacheHeader.SchemaVersion, "rewrite kept old schema");
            Require(header.GetString("pluginVersion") == headers[i].PluginVersion, "rewrite kept old plugin version");
            Require(header.GetString("shipBundleSha256") == headers[i].ShipBundleHash, "rewrite kept old bundle hash");
            Require(header.GetInt("landingPolicyVersion") == headers[i].LandingPolicyVersion, "rewrite kept old policy");
            Require(written.GetArray("entries").Count == 1, "rewrite retained incompatible entries");
            Require(warnings.Count == 0, "ordinary header mismatch was treated as corruption");
        }
    }

    // R3 catches omitted key components and an exact-float key that misses within one quarter-metre bucket.
    private static void KeyIsolation(string directory)
    {
        string path = Path.Combine(directory, "cache.json");
        var entry = Entry(0, BlacksiteLandingSealMode.Ground);
        var cache = new BlacksiteLandingPlacementCache(path, Header, _ => { });
        Store(cache, entry);
        cache = new BlacksiteLandingPlacementCache(path, Header, _ => { });
        var keys = new[]
        {
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 5, CrewShip, 3f),
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 1, 4, CrewShip, 3f),
            new BlacksiteLandingCacheKey("AnotherMoon", 0, 4, CrewShip, 3f),
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 4, CrewShip + new Vector3(.25f, 0f, 0f), 3f),
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 4, CrewShip + new Vector3(0f, .25f, 0f), 3f),
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 4, CrewShip + new Vector3(0f, 0f, .25f), 3f),
            new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 4, CrewShip, 3.25f),
        };
        foreach (var key in keys) Miss(cache, key, "no-entry");
        var nearby = new BlacksiteLandingCacheKey(entry.Key.SceneName, 0, 4,
            CrewShip + new Vector3(.05f, .05f, .05f), 3.05f);
        EqualEntry(entry, Candidate(cache, nearby));
        var unknownDatum = Entry(3, BlacksiteLandingSealMode.HoverClear);
        unknownDatum.Key = new BlacksiteLandingCacheKey("Level1Experimentation", 3, 4, CrewShip, float.NaN);
        Store(cache, unknownDatum);
        EqualEntry(unknownDatum, Candidate(new BlacksiteLandingPlacementCache(path, Header, _ => { }), unknownDatum.Key));
        Require(unknownDatum.Key.Text.EndsWith("|ftd=nan", StringComparison.Ordinal), "NaN datum bucket is unstable");
    }

    // R4 catches storing unsuccessful searches or best-so-far plans sealed at the work bound.
    private static void IneligibleSeals(string directory)
    {
        string path = Path.Combine(directory, "cache.json");
        var warnings = new List<string>();
        var entry = Entry(0, BlacksiteLandingSealMode.Ground);
        var cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        Require(!cache.TryStore(true, entry, false, false, out string reason) && reason == "not-found", "failure was stored");
        Require(!cache.TryStore(true, entry, true, true, out reason) && reason == "bound", "bound seal was stored");
        Require(!File.Exists(path), "ineligible seal created a file");
        Store(cache, entry);
        byte[] before = File.ReadAllBytes(path);
        entry = Entry(2, BlacksiteLandingSealMode.HoverObstructed);
        Require(!cache.TryStore(true, entry, false, false, out reason) && reason == "not-found", "failure replaced existing file");
        Require(!cache.TryStore(true, entry, true, true, out reason) && reason == "bound", "bound seal replaced existing file");
        EqualBytes(before, File.ReadAllBytes(path), "ineligible seal changed existing bytes");
        Require(warnings.Count == 0, "normal ineligibility emitted a warning");
    }

    // R5 catches partial loads, repeated warnings and an unrecoverable corrupt cache.
    private static void CorruptRecovery(string directory)
    {
        var good = Entry(0, BlacksiteLandingSealMode.Ground);
        string validPath = Path.Combine(directory, "valid.json");
        Store(new BlacksiteLandingPlacementCache(validPath, Header, _ => { }), good);
        var root = Y4NGZJson.Parse(File.ReadAllText(validPath));
        root.GetArray("entries").AddObject().SetString("key", "missing-required-fields");
        string valid = File.ReadAllText(validPath);
        byte[][] corrupt =
        {
            new byte[] { 0xff, 0xfe, 0x00, 0x7f },
            Encoding.UTF8.GetBytes(valid.Substring(0, valid.Length / 2)),
            Encoding.UTF8.GetBytes("{\"header\":false,\"entries\":{}}"),
            Encoding.UTF8.GetBytes(Y4NGZJson.Write(root)),
        };
        for (int i = 0; i < corrupt.Length; i++)
        {
            string path = Path.Combine(directory, "corrupt-" + i + ".json");
            File.WriteAllBytes(path, corrupt[i]);
            var warnings = new List<string>();
            var cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
            Miss(cache, good.Key, "unreadable");
            Miss(cache, good.Key, "unreadable");
            Require(warnings.Count == 1, "bad file did not warn exactly once per load");
            var replacement = Entry(1, BlacksiteLandingSealMode.HoverObstructed);
            Store(cache, replacement);
            cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
            EqualEntry(replacement, Candidate(cache, replacement.Key));
            Miss(cache, good.Key, "no-entry");
            Require(warnings.Count == 1, "rewritten valid file still warned");
        }
    }

    // R6 catches loading corrupt bytes or creating/replacing files while config/hash gates are closed.
    private static void DisabledNoIo(string directory)
    {
        string path = Path.Combine(directory, "corrupt.json");
        byte[] original = Encoding.UTF8.GetBytes("not a cache");
        File.WriteAllBytes(path, original);
        File.SetLastWriteTimeUtc(path, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
        DateTime timestamp = File.GetLastWriteTimeUtc(path);
        var warnings = new List<string>();
        var entry = Entry(0, BlacksiteLandingSealMode.Ground);
        var cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        Require(warnings.Count == 0, "constructor loaded the corrupt file");
        Require(cache.Lookup(false, entry.Key, out var found, out string reason) == BlacksiteLandingCacheLookup.Disabled
            && found == null && reason == "config-off", "config-off lookup did not short-circuit");
        Require(!cache.TryStore(false, entry, true, false, out reason) && reason == "config-off", "config-off write did not short-circuit");
        string absent = Path.Combine(directory, "absent.json");
        Require(!new BlacksiteLandingPlacementCache(absent, Header, warnings.Add)
            .TryStore(false, entry, true, false, out reason), "disabled write succeeded for absent file");
        foreach (string hash in new[] { (string)null, string.Empty })
        {
            var header = new BlacksiteLandingCacheHeader(Header.PluginVersion, hash, Header.LandingPolicyVersion);
            cache = new BlacksiteLandingPlacementCache(path, header, warnings.Add);
            Require(cache.Lookup(true, entry.Key, out found, out reason) == BlacksiteLandingCacheLookup.Disabled
                && found == null && reason == "bundle-hash-unavailable", "missing hash did not disable lookup");
            Require(!cache.TryStore(true, entry, true, false, out reason) && reason == "bundle-hash-unavailable", "missing hash did not disable write");
            Require(!new BlacksiteLandingPlacementCache(absent, header, warnings.Add)
                .TryStore(true, entry, true, false, out reason), "hash-pending write created a file");
        }
        Require(warnings.Count == 0, "disabled cache read and warned on corrupt data");
        EqualBytes(original, File.ReadAllBytes(path), "disabled cache changed bytes");
        Require(File.GetLastWriteTimeUtc(path) == timestamp, "disabled cache changed timestamp");
        Require(!File.Exists(absent), "disabled cache created absent file");
    }

    // R7 catches non-atomic leftovers and a replacement that accidentally writes only its newest key.
    private static void AtomicPreservation(string directory)
    {
        string path = Path.Combine(directory, "nested", "cache.json");
        var warnings = new List<string>();
        var cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        var first = Entry(0, BlacksiteLandingSealMode.Ground);
        var second = Entry(1, BlacksiteLandingSealMode.HoverObstructed);
        Store(cache, first);
        Require(Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories).Length == 0, "first write left a temporary file");
        cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        Store(cache, second);
        first.SearchSlices = 711;
        Store(cache, first);
        cache = new BlacksiteLandingPlacementCache(path, Header, warnings.Add);
        EqualEntry(first, Candidate(cache, first.Key));
        EqualEntry(second, Candidate(cache, second.Key));
        Require(Y4NGZJson.Parse(File.ReadAllText(path)).GetArray("entries").Count == 2, "same-key replacement appended a duplicate");
        Require(Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories).Length == 0, "replacement left a temporary file");
        Require(warnings.Count == 0, "atomic writes emitted a warning");
    }

    private static BlacksiteLandingCacheEntry Entry(int level, BlacksiteLandingSealMode mode)
    {
        bool hover = mode != BlacksiteLandingSealMode.Ground;
        var access = new BlacksiteLandingAccess
        {
            GroundRoute = hover ? (mode == BlacksiteLandingSealMode.HoverClear ? Array.Empty<Vector3>() : null)
                : new[] { new Vector3(1.2345679f, 2.0000002f, 3f), new Vector3(4f, 5f, 6.987654f), new Vector3(7f, 8.000001f, 9f) },
            Hover = hover,
            DropLandingLocal = new Vector3(-4.625001f, -1.625f, 2.375f),
            LadderMountLocal = new Vector3(-4.1875005f, 2.0625f, 3.0000002f),
            LadderTopLocal = new Vector3(-4.1875005f, 3.5625f, 3.0000002f),
            LadderIndex = hover ? -1 : 2,
            DropHeight = hover ? 13.123456f : 2.3750002f,
            FootToDeck = 3.1250002f,
            Altitude = hover ? 18.765432f : 0f,
        };
        return new BlacksiteLandingCacheEntry
        {
            Key = new BlacksiteLandingCacheKey("Level1Experimentation", level, 4, CrewShip, 3f),
            Candidate = new BlacksiteLandingCandidate
            {
                Mode = mode,
                Site = new Vector3(12.345678f, BitConverter.Int32BitsToSingle(int.MinValue), -71.23456f),
                Heading = hover ? 5 : 71,
                PoseHeight = hover ? 2 : -1,
                Entrance = new Vector3(-6.0000005f, 4.125f, 79.76543f),
                Proofs = hover ? new[] { "support", "egress", "flood-exhausted", "quoted \"proof\"" }
                    : new[] { "ground-route", "ladder", "hull" },
            },
            Plan = new BlacksiteLandingPlan(new Vector3(12.345678f, 17.000002f, -71.23456f),
                new Quaternion(.10259784f, .20519568f, .30779353f, .9233805f), access,
                new Vector3(15.234568f, 18.345678f, -62.76543f),
                new[] { new Vector3(1.0000001f, 2f, 3f), new Vector3(4f, 5.0000005f, 6f),
                    new Vector3(7f, 8f, 9.000001f), new Vector3(10f, 11.987654f, 12f) },
                mode != BlacksiteLandingSealMode.HoverObstructed),
            RouteMetres = 31.234568f,
            LipNavGap = hover ? BitConverter.Int32BitsToSingle(unchecked((int)0xffc00037)) : .9876543f,
            SearchSlices = 617 + level,
            SearchWorkSeconds = 5.987654f,
        };
    }

    private static void Store(BlacksiteLandingPlacementCache cache, BlacksiteLandingCacheEntry entry)
    {
        Require(cache.TryStore(true, entry, true, false, out string reason), "eligible entry was not written: " + reason);
        Require(reason == "written", "successful store returned " + reason);
    }

    private static BlacksiteLandingCacheEntry Candidate(BlacksiteLandingPlacementCache cache, BlacksiteLandingCacheKey key)
    {
        Require(cache.Lookup(true, key, out var entry, out string reason) == BlacksiteLandingCacheLookup.Candidate,
            "stored key missed: " + reason);
        Require(entry != null && reason == "entry", "candidate lookup omitted entry/reason");
        return entry;
    }

    private static void Miss(BlacksiteLandingPlacementCache cache, BlacksiteLandingCacheKey key, string expectedReason)
    {
        Require(cache.Lookup(true, key, out var entry, out string reason) == BlacksiteLandingCacheLookup.Miss,
            "ineligible key hit instead of " + expectedReason);
        Require(entry == null && reason == expectedReason, "miss expected " + expectedReason + " but got " + reason);
    }

    private static void EqualEntry(BlacksiteLandingCacheEntry expected, BlacksiteLandingCacheEntry actual)
    {
        Require(expected.Key.Text == actual.Key.Text && expected.Key.SceneName == actual.Key.SceneName
            && expected.Key.LevelId == actual.Key.LevelId && expected.Key.Members == actual.Key.Members, "key changed");
        Require(expected.Candidate.Mode == actual.Candidate.Mode, "seal mode changed");
        EqualVector(expected.Candidate.Site, actual.Candidate.Site, "candidate.site");
        Require(expected.Candidate.Heading == actual.Candidate.Heading, "candidate heading changed");
        Require(expected.Candidate.PoseHeight == actual.Candidate.PoseHeight, "candidate pose height changed");
        EqualVector(expected.Candidate.Entrance, actual.Candidate.Entrance, "candidate.entrance");
        var proofs = expected.Candidate.Proofs;
        Require((proofs == null) == (actual.Candidate.Proofs == null), "null proof list changed");
        if (proofs != null)
        {
            Require(proofs.Length == actual.Candidate.Proofs.Length, "proof count changed");
            for (int i = 0; i < proofs.Length; i++) Require(proofs[i] == actual.Candidate.Proofs[i], "proof changed at " + i);
        }
        EqualVector(expected.Plan.Origin, actual.Plan.Origin, "plan.origin");
        EqualFloat(expected.Plan.Rotation.x, actual.Plan.Rotation.x, "rotation.x");
        EqualFloat(expected.Plan.Rotation.y, actual.Plan.Rotation.y, "rotation.y");
        EqualFloat(expected.Plan.Rotation.z, actual.Plan.Rotation.z, "rotation.z");
        EqualFloat(expected.Plan.Rotation.w, actual.Plan.Rotation.w, "rotation.w");
        EqualVectors(expected.Plan.Access.GroundRoute, actual.Plan.Access.GroundRoute, "access.groundRoute");
        Require(expected.Plan.Access.Hover == actual.Plan.Access.Hover, "access hover changed");
        EqualVector(expected.Plan.Access.DropLandingLocal, actual.Plan.Access.DropLandingLocal, "access.dropLandingLocal");
        EqualVector(expected.Plan.Access.LadderMountLocal, actual.Plan.Access.LadderMountLocal, "access.ladderMountLocal");
        EqualVector(expected.Plan.Access.LadderTopLocal, actual.Plan.Access.LadderTopLocal, "access.ladderTopLocal");
        Require(expected.Plan.Access.LadderIndex == actual.Plan.Access.LadderIndex, "access ladder index changed");
        EqualFloat(expected.Plan.Access.DropHeight, actual.Plan.Access.DropHeight, "access.dropHeight");
        EqualFloat(expected.Plan.Access.FootToDeck, actual.Plan.Access.FootToDeck, "access.footToDeck");
        EqualFloat(expected.Plan.Access.Altitude, actual.Plan.Access.Altitude, "access.altitude");
        EqualVector(expected.Plan.Exit, actual.Plan.Exit, "plan.exit");
        EqualVectors(expected.Plan.Egress, actual.Plan.Egress, "plan.egress");
        Require(expected.Plan.CorridorClear == actual.Plan.CorridorClear, "corridor proof changed");
        EqualFloat(expected.RouteMetres, actual.RouteMetres, "routeMetres");
        EqualFloat(expected.LipNavGap, actual.LipNavGap, "lipNavGap");
        Require(expected.SearchSlices == actual.SearchSlices, "search slice count changed");
        EqualFloat(expected.SearchWorkSeconds, actual.SearchWorkSeconds, "searchWorkSeconds");
    }

    private static void EqualVectors(Vector3[] expected, Vector3[] actual, string field)
    {
        Require((expected == null) == (actual == null), field + " null array changed");
        if (expected == null) return;
        Require(expected.Length == actual.Length, field + " point count changed");
        for (int i = 0; i < expected.Length; i++) EqualVector(expected[i], actual[i], field + "[" + i + "]");
    }

    private static void EqualVector(Vector3 expected, Vector3 actual, string field)
    {
        EqualFloat(expected.x, actual.x, field + ".x");
        EqualFloat(expected.y, actual.y, field + ".y");
        EqualFloat(expected.z, actual.z, field + ".z");
    }

    private static void EqualFloat(float expected, float actual, string field) =>
        Require(BitConverter.SingleToInt32Bits(expected) == BitConverter.SingleToInt32Bits(actual), field + " float bits changed");

    private static void EqualBytes(byte[] expected, byte[] actual, string message)
    {
        Require(expected.Length == actual.Length, message);
        for (int i = 0; i < expected.Length; i++) Require(expected[i] == actual[i], message);
    }
}
