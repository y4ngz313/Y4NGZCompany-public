using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Facility.Security.Drone;
using static Checks;

// #1741 B2 (B1-B3): the shipped lethalcctv-fixtures.bundle must load the Security Drone prefabs and clips by
// short name through the production address rule (CctvFixtureAddress, linked from src) and carry every node,
// Animator parameter and clip format the drone and bay code resolve. The bundle is captured offline into
// Fixtures/security-drone-shipped.txt by extract-security-drone-fixture.py; rerun it on every bundle promote.
internal static class SecurityDroneBundleChecks
{
    private const string BundleRelativePath = "runtime-assets/lethalcctv-fixtures.bundle";
    private const string FixtureFileName = "security-drone-shipped.txt";

    private static readonly string[] PrefabNames = { SecurityDroneNodes.DronePrefab, SecurityDroneNodes.BayPrefab };
    private static readonly string[] ClipNames =
    {
        SecurityDroneNodes.ClipHoverLoop, SecurityDroneNodes.ClipDeath, SecurityDroneNodes.ClipBayOpen, SecurityDroneNodes.ClipBayClose,
        SecurityDroneNodes.ClipCharge, SecurityDroneNodes.ClipLaser, SecurityDroneNodes.ClipChirpSpotted, SecurityDroneNodes.ClipChirpLost,
        SecurityDroneNodes.ClipChirpHit, SecurityDroneNodes.ClipPowerup, SecurityDroneNodes.ClipBayLaunch,
    };

    // The Animator type each SecurityDroneNodes parameter constant must have in the shipped controller (B4).
    private static readonly Dictionary<string, string> ExpectedParamTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { nameof(SecurityDroneNodes.DroneParamChasing), "Bool" },
        { nameof(SecurityDroneNodes.DroneParamShock), "Trigger" },
        { nameof(SecurityDroneNodes.DroneParamDead), "Bool" },
        { nameof(SecurityDroneNodes.BayParamOpen), "Bool" },
    };

    private sealed class Prefab
    {
        internal readonly Dictionary<string, string[]> Nodes = new Dictionary<string, string[]>(StringComparer.Ordinal);
        internal readonly Dictionary<string, string[]> AnimatorParams = new Dictionary<string, string[]>(StringComparer.Ordinal);
        internal readonly Dictionary<string, string[]> AnimatorStates = new Dictionary<string, string[]>(StringComparer.Ordinal);
        internal readonly Dictionary<string, bool> Lights = new Dictionary<string, bool>(StringComparer.Ordinal);
    }

    private sealed class Capture
    {
        internal readonly Dictionary<string, string> Header = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly List<KeyValuePair<string, string>> Containers = new List<KeyValuePair<string, string>>();
        internal readonly Dictionary<string, Prefab> Prefabs = new Dictionary<string, Prefab>(StringComparer.Ordinal);
        internal readonly Dictionary<string, KeyValuePair<int, int>> Clips = new Dictionary<string, KeyValuePair<int, int>>(StringComparer.Ordinal);
    }

    internal static void Run()
    {
        string fixturePath = Locate(Path.Combine("Fixtures", FixtureFileName), Path.Combine("tests", "CctvGameplayRegression", "Fixtures", FixtureFileName));
        Capture capture = Parse(File.ReadAllText(fixturePath, Encoding.UTF8));

        RunFreshnessRow(capture);
        RunResolveRows(capture);
        RunNodeRows(capture);
        RunClipRows(capture);
        RunConstantRows(capture);
        Console.WriteLine("CCTV security drone bundle checks passed.");
    }

    private static void RunFreshnessRow(Capture capture)
    {
        // B0: the header format. No bundle hash is pinned (as in UiThemeBundleRegression): slice J rebuilds the bundle, and the
        // extractor rewrites the fixture and its recorded sha256 on promote.
        Check(capture.Header.TryGetValue("unitypy", out string unityPy) && unityPy == "1.25.0",
            "B0: the fixture header must name UnityPy 1.25.0, got " + (unityPy ?? "(none)"));
        Check(capture.Header.TryGetValue("source", out string source) && source == BundleRelativePath,
            "B0: the fixture must be a capture of " + BundleRelativePath);
    }

    private static void RunResolveRows(Capture capture)
    {
        // B1: each short name the code loads resolves to exactly one container address by the production rule.
        foreach (string name in PrefabNames.Concat(ClipNames))
        {
            List<KeyValuePair<string, string>> hits = capture.Containers.Where(c => CctvFixtureAddress.Matches(c.Key, name)).ToList();
            Check(hits.Count == 1, $"B1: '{name}' must resolve to exactly one bundle address, found {hits.Count}: "
                + string.Join(", ", hits.Select(h => h.Key)));
            Check(hits[0].Key.Contains("/securitydrone/", StringComparison.Ordinal),
                $"B1: '{name}' must resolve inside the securitydrone folder, got {hits[0].Key}");
            string expectedType = Array.IndexOf(PrefabNames, name) >= 0 ? "GameObject" : "AudioClip";
            Check(hits[0].Value == expectedType, $"B1: '{name}' must be a {expectedType}, got {hits[0].Value}");
        }

        // The rule compares the file name only, ignoring the extension and the case.
        Check(CctvFixtureAddress.Matches("assets/x/securitydrone/prefabs/securitydrone.prefab", "SecurityDrone"), "B1: the match must ignore case and extension");
        Check(!CctvFixtureAddress.Matches("assets/x/securitydrone/prefabs/securitydronebay.prefab", "SecurityDrone"),
            "B1: a longer file name must not match a shorter short name");
        Check(!CctvFixtureAddress.Matches("assets/securitydrone/prefabs/other.prefab", "SecurityDrone"), "B1: a folder name must not match");
    }

    private static void RunNodeRows(Capture capture)
    {
        // B2: the drone prefab.
        Prefab drone = RequirePrefab(capture, SecurityDroneNodes.DronePrefab);
        CheckComponent(drone, "", "UnityEngine.Animator");
        CheckParams(drone, "", SecurityDroneNodes.DroneParamChasing + ":Bool", SecurityDroneNodes.DroneParamShock + ":Trigger",
            SecurityDroneNodes.DroneParamDead + ":Bool");
        CheckComponent(drone, SecurityDroneNodes.DroneBody);
        CheckComponent(drone, SecurityDroneNodes.DroneLensGimbal);
        CheckComponent(drone, SecurityDroneNodes.DroneSpotlight, "UnityEngine.Light");
        Check(drone.Lights.ContainsKey(SecurityDroneNodes.DroneSpotlight), "B2: the drone's Spotlight must record its Light enabled flag");
        CheckComponent(drone, SecurityDroneNodes.DroneLensFlash);
        CheckComponent(drone, SecurityDroneNodes.DroneCameraAnchor);
        CheckComponent(drone, SecurityDroneNodes.DroneBeepAnchor);
        CheckComponent(drone, SecurityDroneNodes.DroneCollider, "UnityEngine.BoxCollider");

        // B2: the bay prefab.
        Prefab bay = RequirePrefab(capture, SecurityDroneNodes.BayPrefab);
        CheckComponent(bay, "", "UnityEngine.Animator");
        CheckParams(bay, "", SecurityDroneNodes.BayParamOpen + ":Bool");
        CheckComponent(bay, SecurityDroneNodes.BayLaunchAnchor);
        CheckComponent(bay, SecurityDroneNodes.BayRadarAnchor);
        CheckComponent(bay, SecurityDroneNodes.BayPlate);
        CheckComponent(bay, SecurityDroneNodes.BayRecess);
        CheckComponent(bay, SecurityDroneNodes.BayCollider, "UnityEngine.BoxCollider");
    }

    private static void RunClipRows(Capture capture)
    {
        // B3: every clip the drone and bay play is mono 48 kHz (3D spatialised, one sample rate).
        foreach (string name in ClipNames)
        {
            Check(capture.Clips.TryGetValue(name, out KeyValuePair<int, int> format), "B3: the fixture must capture clip " + name);
            Check(format.Key == 1, $"B3: clip {name} must be mono, got {format.Key} channels");
            Check(format.Value == 48000, $"B3: clip {name} must be 48 kHz, got {format.Value} Hz");
        }
    }

    private static void RunConstantRows(Capture capture)
    {
        // B4: every const string in SecurityDroneNodes is judged against the fixture by its NAME, so a name added to the
        // class cannot ship unchecked. The naming convention (checked in this order; the first match wins):
        //   *Prefab       a prefab short name       -> resolves to exactly one GameObject container and has a prefab section
        //   DroneParam*   a drone Animator parameter -> on the drone root controller, with the type ExpectedParamTypes names
        //   BayParam*     a bay Animator parameter    -> on the bay root controller, with the type ExpectedParamTypes names
        //   BayState*     a bay Animator state name   -> a state of the bay root controller
        //   Clip*         an audio clip short name    -> resolves to exactly one AudioClip container and has a clip record
        //   Drone*        a drone node path           -> a node of the drone prefab
        //   Bay*          a bay node name             -> a node of the bay prefab
        // A constant that fits none of these, a parameter missing from ExpectedParamTypes, or a field that is not a
        // const string fails the row: extend the convention (and this row) together with the class.
        const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo[] fields = typeof(SecurityDroneNodes).GetFields(all);
        Check(fields.Length > 0, "B4: SecurityDroneNodes must declare constants");
        Prefab drone = RequirePrefab(capture, SecurityDroneNodes.DronePrefab);
        Prefab bay = RequirePrefab(capture, SecurityDroneNodes.BayPrefab);

        foreach (FieldInfo field in fields)
        {
            string constant = field.Name;
            Check(field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string),
                $"B4: SecurityDroneNodes.{constant} must be a const string so the bundle rows can judge it");
            string value = (string)field.GetRawConstantValue();
            Check(!string.IsNullOrEmpty(value), $"B4: SecurityDroneNodes.{constant} must not be empty");

            if (constant.EndsWith("Prefab", StringComparison.Ordinal))
            {
                RequireContainer(capture, constant, value, "GameObject");
                Check(capture.Prefabs.ContainsKey(value), $"B4: SecurityDroneNodes.{constant} ('{value}') has no prefab section in the fixture");
            }
            else if (constant.StartsWith("DroneParam", StringComparison.Ordinal))
                RequireParam(drone, constant, value);
            else if (constant.StartsWith("BayParam", StringComparison.Ordinal))
                RequireParam(bay, constant, value);
            else if (constant.StartsWith("BayState", StringComparison.Ordinal))
                Check(bay.AnimatorStates.TryGetValue("", out string[] states) && Array.IndexOf(states, value) >= 0,
                    $"B4: SecurityDroneNodes.{constant} ('{value}') is not a state of the {SecurityDroneNodes.BayPrefab} root controller");
            else if (constant.StartsWith("Clip", StringComparison.Ordinal))
            {
                RequireContainer(capture, constant, value, "AudioClip");
                Check(capture.Clips.ContainsKey(value), $"B4: SecurityDroneNodes.{constant} ('{value}') has no clip record in the fixture");
            }
            else if (constant.StartsWith("Drone", StringComparison.Ordinal))
                Check(drone.Nodes.ContainsKey(value), $"B4: SecurityDroneNodes.{constant} ('{value}') is not a node of the {SecurityDroneNodes.DronePrefab} prefab");
            else if (constant.StartsWith("Bay", StringComparison.Ordinal))
                Check(bay.Nodes.ContainsKey(value), $"B4: SecurityDroneNodes.{constant} ('{value}') is not a node of the {SecurityDroneNodes.BayPrefab} prefab");
            else
                throw new InvalidOperationException($"B4: SecurityDroneNodes.{constant} fits no naming category (Prefab, DroneParam, BayParam, BayState, Clip, Drone, Bay); the bundle rows cannot judge it");
        }
    }

    private static void RequireContainer(Capture capture, string constant, string name, string expectedType)
    {
        List<KeyValuePair<string, string>> hits = capture.Containers.Where(c => CctvFixtureAddress.Matches(c.Key, name)).ToList();
        Check(hits.Count == 1 && hits[0].Value == expectedType,
            $"B4: SecurityDroneNodes.{constant} ('{name}') must resolve to exactly one {expectedType} container, found {hits.Count}");
    }

    private static void RequireParam(Prefab prefab, string constant, string name)
    {
        Check(ExpectedParamTypes.TryGetValue(constant, out string type),
            $"B4: SecurityDroneNodes.{constant} is an Animator parameter with no expected type in ExpectedParamTypes");
        Check(prefab.AnimatorParams.TryGetValue("", out string[] actual) && Array.IndexOf(actual, name + ":" + type) >= 0,
            $"B4: SecurityDroneNodes.{constant} must be Animator parameter {name}:{type} on the prefab's root controller");
    }

    private static Prefab RequirePrefab(Capture capture, string name)
    {
        Check(capture.Prefabs.TryGetValue(name, out Prefab prefab), "B2: the fixture must capture prefab " + name);
        return prefab;
    }

    private static void CheckComponent(Prefab prefab, string path, params string[] components)
    {
        string label = path.Length == 0 ? "(root)" : path;
        Check(prefab.Nodes.TryGetValue(path, out string[] actual), "B2: missing node " + label);
        foreach (string component in components)
            Check(Array.IndexOf(actual, component) >= 0, $"B2: node {label} must carry {component}, has {string.Join(",", actual)}");
    }

    private static void CheckParams(Prefab prefab, string path, params string[] expected)
    {
        Check(prefab.AnimatorParams.TryGetValue(path, out string[] actual), "B2: the root Animator must have a controller");
        foreach (string parameter in expected)
            Check(Array.IndexOf(actual, parameter) >= 0, $"B2: Animator parameter {parameter} missing, controller has {string.Join(",", actual)}");
    }

    private static Capture Parse(string text)
    {
        var capture = new Capture();
        Prefab prefab = null;
        string section = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length > 0 && line[0] == '\uFEFF')
                line = line.Substring(1);
            if (line.Trim().Length == 0)
                continue;
            if (line[0] == '#')
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 2)
                {
                    string key = line.Substring(2, colon - 2);
                    if (key == "source" || key == "sha256" || key == "unitypy")
                        capture.Header[key] = line.Substring(colon + 2).Trim();
                }
                continue;
            }

            if (line[0] == '[')
            {
                section = line.Trim('[', ']');
                prefab = null;
                if (section.StartsWith("prefab ", StringComparison.Ordinal))
                {
                    prefab = new Prefab();
                    capture.Prefabs[section.Substring("prefab ".Length)] = prefab;
                    section = "prefab";
                }
                continue;
            }

            string[] fields = line.Split('\t');
            switch (fields[0])
            {
                case "container":
                    Check(section == "containers" && fields.Length == 3, "Fixture: malformed container line: " + line);
                    capture.Containers.Add(new KeyValuePair<string, string>(fields[1], fields[2]));
                    break;
                case "node":
                    Check(prefab != null && fields.Length == 4, "Fixture: malformed node line: " + line);
                    prefab.Nodes[fields[1]] = fields[2].Split(',');
                    break;
                case "animator":
                    Check(prefab != null && fields.Length == 4, "Fixture: malformed animator line: " + line);
                    prefab.AnimatorParams[fields[1]] = fields[2] == "true" && fields[3] != "()" ? fields[3].Split(',') : new string[0];
                    break;
                case "light":
                    Check(prefab != null && fields.Length == 3, "Fixture: malformed light line: " + line);
                    prefab.Lights[fields[1]] = fields[2] == "true";
                    break;
                case "clip":
                    Check(section == "clips" && fields.Length == 4, "Fixture: malformed clip line: " + line);
                    capture.Clips[fields[1]] = new KeyValuePair<int, int>(int.Parse(fields[2]), int.Parse(fields[3]));
                    break;
                case "states":
                    Check(prefab != null && fields.Length == 3, "Fixture: malformed states line: " + line);
                    prefab.AnimatorStates[fields[1]] = fields[2].Split(',');
                    break;
                default:
                    throw new InvalidOperationException("Fixture: unknown record: " + line);
            }
        }

        Check(capture.Containers.Count > 0 && capture.Prefabs.Count > 0 && capture.Clips.Count > 0, "Fixture: a section is missing or empty");
        return capture;
    }

    // Finds a file next to the executable or in the checkout by walking up from it.
    private static string Locate(params string[] relativeCandidates)
    {
        var tried = new List<string>();
        for (string directory = AppContext.BaseDirectory; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
        {
            foreach (string relative in relativeCandidates)
            {
                string candidate = Path.Combine(directory, relative);
                if (File.Exists(candidate))
                    return candidate;
                tried.Add(candidate);
            }
        }

        throw new FileNotFoundException("Not found; tried " + string.Join("; ", tried), relativeCandidates[0]);
    }
}
