using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

// #1305 E6 (Lawson, host at ~77 fps): the pusher's body shivers while he pushes the Payload cart in
// third person. This group MEASURES it; it changes nothing in production.
//
// The cart is the SHIPPED PayloadCart prefab on a flat collider floor, driven by the fixture
// assembly's own PayloadCartController (the prefab's is a missing script here) with the coupling
// harness of ApproachChecks.WithCouplingHarness: unspawned server authority, direct NetworkVariable
// writes, a fresh payload balance config and a 0.02 s fixed step. The component stays disabled so
// the player loop never calls it; this row calls FixedUpdate and LateUpdate itself, in Unity's order.
// The pusher is the host's local player: a FixturePlayer on the vanilla Player.prefab rig rebuilt by
// BlacksitePushGripChecks.BuildRig, whose root carries the CharacterController (player.transform ==
// thisPlayerBody, as in vanilla). The push starts through the production attach handler
// (OnAttachedClientChanged -> BeginLocalPush) and the production view toggle (ToggleLocalView).
//
// Each rendered frame (Time.captureDeltaTime = 1/fps): await a real frame, run the fixed steps a
// 0.02 s accumulator says are due (cart FixedUpdate), put the body bones back to the standing pose
// (the write the live Animator makes every frame before LateUpdate; this body has no controller),
// run the cart's LateUpdate (the real ApplyLocalPushLate chain) and sample. The metric is the
// back-and-forth of three world positions: the pusher root, the gameplay camera and the body's
// spine.004 (the head/neck bone of the third-person body, not the first-person arms copy).
//
// Neutralised, because they cannot run headless (each a Harmony prefix returning false):
//  - PayloadCartController.UpdateLocalCartInput: reads player.playerActions (vanilla input asset, null
//    here) and sends SubmitCartDriveServerRpc. The row writes the server drive fields it would have
//    produced (_driveForward, _driveSteer, _driveReceivedAt) before every fixed step instead.
//  - PayloadCartController.WasInteractPressedThisFrame: polls the vanilla Interact action / keyboard;
//    forced false so no device state can detach the pusher mid-window.
//  - PayloadPushPatches.EnsureApplied: installs the plugin's global patches on PlayerControllerB input
//    methods, none of which run here (vanilla Update is skipped). Live, plugin init has already
//    applied them, so BeginLocalPush's call is a no-op there too.
// HUD tips need no patch: HUDManager.Instance is null, so every tip path returns before touching UI.
//
// The row FAILS when the pusher, camera or head series reverses by 1 cm or more between two
// consecutive frames in any scenario. On the base it is expected red; that is its purpose.
// The cart's _pushLeanImpulse and _lastPushInstantSpeed are read as diagnostics only, when present:
// the base DLL has them and the fix deletes them, so the row runs unchanged on both (absent: empty
// CSV columns and leanFlips/leanMaxSwingDeg printed as n/a).
public static class BlacksitePushJitterChecks
{
    private const string Row = "PushJitter";
    private const float FixedStep = .02f;
    private const float WarmUpSeconds = .5f, WindowSeconds = 2f, MaxWarmUpSeconds = 2.5f;
    private const float RedCm = 1f, StillCm = .1f, MinPreviousStep = 1e-5f;
    private const string HeadPath = BlacksitePushGripChecks.BodyChest + "/spine.004";
    private const string CameraContainerPath = "ScavengerModel/metarig/CameraContainer";
    private const string DefaultDirectory = @"C:\Lethal Company Modding\artifacts\Y4NGZCompany\blacksite-pass-5\pass8\E6";
    private static readonly Vector3 CartSpawn = new Vector3(0f, .3f, 8f);

    private struct Scenario
    {
        internal string Name;
        internal float Forward, Steer;
        internal int Fps;
    }

    private struct Sample
    {
        internal int Frame, Steps;
        internal double Time;
        internal bool InWindow;
        internal Vector3 Cart, Pusher, Camera, Head, Travel;
        internal float CartYaw, Speed;
        internal float? Lean, ProductionSpeed;
    }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;
    private static bool TrueResult(ref bool __result) { __result = true; return false; }
    private static bool FalseResult(ref bool __result) { __result = false; return false; }
    private static bool NoIdentity(ref Unity.Netcode.NetworkObject __result) { __result = null; return false; }
    private static bool WriteVariable<T>(Unity.Netcode.NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static string F(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);
    private static string F5(double value) => value.ToString("0.00000", CultureInfo.InvariantCulture);

    private static FieldInfo Field(Type type, string name)
    {
        var info = AccessTools.Field(type, name);
        Check(info != null, Row + ": " + type.Name + "." + name + " is gone");
        return info;
    }
    private static string OptionalF(float? value) => value.HasValue ? F(value.Value) : "n/a";
    private static string OptionalF5(float? value) => value.HasValue ? F5(value.Value) : "";
    private static object Call(object target, string name, params object[] args)
    {
        var method = AccessTools.Method(target.GetType(), name);
        Check(method != null, Row + ": " + target.GetType().Name + "." + name + " is gone");
        return method.Invoke(target, args);
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        const string payload = "Y4NGZCompany.Contracts.Payload.";
        var cartType = assembly.GetType(payload + "PayloadCartController", true);
        var arguments = Environment.GetCommandLineArgs();
        int bundleIndex = Array.IndexOf(arguments, "-contractsBundlePath");
        Check(bundleIndex >= 0 && bundleIndex + 1 < arguments.Length,
            Row + ": pass -contractsBundlePath; the row is built on the shipped PayloadCart prefab");
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("PayloadCart"))
            ?? AssetBundle.LoadFromFile(arguments[bundleIndex + 1]);
        var prefab = bundle != null ? bundle.LoadAsset<GameObject>("PayloadCart") : null;
        Check(prefab != null, Row + ": the contracts bundle holds no PayloadCart prefab: " + arguments[bundleIndex + 1]);
        int directoryIndex = Array.IndexOf(arguments, "-pushJitterDirectory");
        string directory = directoryIndex >= 0 && directoryIndex + 1 < arguments.Length ? arguments[directoryIndex + 1] : DefaultDirectory;
        Directory.CreateDirectory(directory);

        var harmony = new Harmony(parent.Id + ".pushJitter");
        var balanceField = Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "PayloadBalance");
        object savedBalance = balanceField.GetValue(null);
        float savedFixed = Time.fixedDeltaTime, savedCapture = Time.captureDeltaTime;
        var savedRound = StartOfRound.Instance;
        var savedNetwork = GameNetworkManager.Instance;
        try
        {
            void Patch(MethodBase method, string prefix, string what)
            {
                Check(method != null, Row + ": a fixture boundary this row needs is gone: " + what);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksitePushJitterChecks), prefix));
            }
            // The coupling harness (ApproachChecks.WithCouplingHarness): unspawned server authority.
            Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsServer"), nameof(TrueResult), "NetworkBehaviour.IsServer");
            Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsSpawned"), nameof(TrueResult), "NetworkBehaviour.IsSpawned");
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(Skip), "NetworkBehaviour.OnDestroy");
            Patch(AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteObjectiveManifestController", true), "Resolve"),
                nameof(NoIdentity), "BlacksiteObjectiveManifestController.Resolve");
            foreach (var valueType in new[] { typeof(ulong), typeof(bool) })
                harmony.Patch(AccessTools.PropertySetter(typeof(Unity.Netcode.NetworkVariable<>).MakeGenericType(valueType), "Value"),
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksitePushJitterChecks), nameof(WriteVariable)).MakeGenericMethod(valueType)));
            // Nothing here is spawned: the vanilla singletons' and the player's own Unity entry points never run.
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB) })
                foreach (string name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate", "FixedUpdate" })
                {
                    var method = AccessTools.DeclaredMethod(type, name);
                    if (method != null) Patch(method, nameof(Skip), type.Name + "." + name);
                }
            // The three headless neutralisations named in the header.
            Patch(AccessTools.Method(cartType, "UpdateLocalCartInput"), nameof(Skip), "PayloadCartController.UpdateLocalCartInput");
            Patch(AccessTools.Method(cartType, "WasInteractPressedThisFrame"), nameof(FalseResult), "PayloadCartController.WasInteractPressedThisFrame");
            Patch(AccessTools.Method(assembly.GetType(payload + "PayloadPushPatches", true), "EnsureApplied"), nameof(Skip), "PayloadPushPatches.EnsureApplied");

            var configType = Type.GetType("BepInEx.Configuration.ConfigFile, BepInEx", true);
            var configConstructor = configType.GetConstructors().First(c => c.GetParameters().Length >= 2
                && c.GetParameters()[0].ParameterType == typeof(string));
            object[] configArguments = configConstructor.GetParameters().Select(p => p.DefaultValue).ToArray();
            configArguments[0] = Path.Combine(Application.dataPath, "../push-jitter-fixture.cfg");
            configArguments[1] = false;
            var config = configConstructor.Invoke(configArguments);
            configType.GetProperty("SaveOnConfigSet").SetValue(config, false);
            balanceField.SetValue(null, Activator.CreateInstance(balanceField.FieldType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { config }, null));
            Time.fixedDeltaTime = FixedStep;
            // By name: the fixture's editor assembly does not reference the Input System package.
            object mouse = Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem")?.GetProperty("current")?.GetValue(null);
            Debug.Log($"[PushJitter] input devices: Mouse.current={(mouse != null ? "present" : "absent")} "
                + "(PayloadThirdPersonView.UpdateOrbitOffsets reads its delta; absent means the orbit stays at 0,0)");

            var scenarios = new[]
            {
                new Scenario { Name = "A", Forward = 1f, Steer = 0f, Fps = 77 },
                new Scenario { Name = "A", Forward = 1f, Steer = 0f, Fps = 144 },
                new Scenario { Name = "B", Forward = 1f, Steer = 1f, Fps = 77 },
                new Scenario { Name = "B", Forward = 1f, Steer = 1f, Fps = 144 },
            };
            var summaries = new List<string>();
            var verdicts = new List<string>();
            foreach (var scenario in scenarios)
                summaries.Add(await RunScenario(assembly, cartType, prefab, scenario, directory, verdicts));
            File.WriteAllLines(Path.Combine(directory, "PushJitter-summary.txt"), summaries);
            Check(verdicts.Count == 0, Row + " (#1305 E6) failed: " + string.Join("  ||  ", verdicts));
            Debug.Log("PASS push jitter (#1305 E6): no series reversed by " + F(RedCm) + " cm or more. " + string.Join(" ", summaries));
        }
        finally
        {
            balanceField.SetValue(null, savedBalance);
            Time.fixedDeltaTime = savedFixed; Time.captureDeltaTime = savedCapture;
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, savedRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, savedNetwork);
            harmony.UnpatchSelf();
        }
    }

    private static async Task<string> RunScenario(Assembly assembly, Type cartType, GameObject prefab, Scenario scenario,
        string directory, List<string> verdicts)
    {
        string label = $"scenario={scenario.Name} fps={scenario.Fps}";
        var owned = new List<GameObject>();
        object cart = null;
        try
        {
            AccessTools.Method(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartGroundSampler", true), "ResetSessionCaches")?.Invoke(null, null);
            // ---- The world: a flat collider floor and the shipped cart, seated by its own motor. ----
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "PushJitterFloor"; floor.transform.position = new Vector3(0f, -.1f, 0f); floor.transform.localScale = new Vector3(60f, .2f, 60f);
            owned.Add(floor);
            var cartRoot = UnityEngine.Object.Instantiate(prefab);
            owned.Add(cartRoot);
            // The prefab's NetworkTransform is live (Unity.Netcode is the same assembly on both sides)
            // and would fight the motor; on the host the cart's own transform is authoritative anyway.
            foreach (var replicated in cartRoot.GetComponentsInChildren<Unity.Netcode.Components.NetworkTransform>(true))
                if (replicated != null) UnityEngine.Object.DestroyImmediate(replicated);
            cartRoot.name = "PushJitterCart";
            cartRoot.transform.SetPositionAndRotation(CartSpawn, Quaternion.identity);
            if (!cartRoot.activeSelf) cartRoot.SetActive(true);
            if (cartRoot.GetComponent<Unity.Netcode.NetworkObject>() == null) cartRoot.AddComponent<Unity.Netcode.NetworkObject>();
            cart = cartRoot.AddComponent(cartType);
            ((Behaviour)cart).enabled = false;
            foreach (string step in new[] { "ApplyVisualScale", "ResolveMarkers", "EnsureGripAnchors" })
                Call(cart, step);
            Physics.SyncTransforms();
            for (int frame = 0; frame < 60; frame++) { Call(cart, "FixedUpdate"); await Task.Yield(); }
            bool grounded = (bool)Field(cartType, "_motionGrounded").GetValue(cart);
            Check(grounded && Mathf.Abs(cartRoot.transform.position.y - .1f) < .02f,
                $"{Row} {label}: the cart must seat on the floor; grounded={grounded} at {cartRoot.transform.position}");

            // ---- The host's local player on the vanilla rig, on the production stand point. --------
            var holder = new GameObject("PushJitterPlayerHolder");
            owned.Add(holder);
            Transform[] nodes = BlacksitePushGripChecks.BuildRig(holder.transform);
            Transform root = nodes[0];
            root.gameObject.layer = 3;
            root.gameObject.AddComponent<Unity.Netcode.NetworkObject>();
            var body = root.gameObject.AddComponent<CharacterController>();
            body.center = Vector3.up; body.height = 2f; body.radius = .4f;
            var player = root.gameObject.AddComponent<FixturePlayer>();
            Transform Find(string path)
            {
                Transform found = root.Find(path);
                Check(found != null, Row + ": the rebuilt rig has no " + path);
                return found;
            }
            void Set(string field, object value) => Field(typeof(PlayerControllerB), field).SetValue(player, value);
            Transform[] Bones(string rows) => rows.Split(',').Select(i => nodes[int.Parse(i, CultureInfo.InvariantCulture)]).ToArray();
            var bodyAnimator = Find("ScavengerModel/metarig").gameObject.AddComponent<Animator>();
            var bodyModel = Find("ScavengerModel/LOD1").gameObject.AddComponent<SkinnedMeshRenderer>();
            bodyModel.bones = Bones(BlacksitePushGripChecks.PushGripBodyBones);
            bodyModel.rootBone = Find(BlacksitePushGripChecks.BodyPelvis);
            var armsModel = Find("ScavengerModel/metarig/ScavengerModelArmsOnly/Circle").gameObject.AddComponent<SkinnedMeshRenderer>();
            armsModel.bones = Bones(BlacksitePushGripChecks.PushGripArmsBones);
            armsModel.rootBone = Find(BlacksitePushGripChecks.ArmsRoot);
            var camera = Find(BlacksitePushGripChecks.CameraPath).gameObject.AddComponent<Camera>();
            Set("thisPlayerBody", root);
            Set("thisController", body);
            Set("playerBodyAnimator", bodyAnimator);
            Set("thisPlayerModel", bodyModel);
            Set("thisPlayerModelArms", armsModel);
            Set("localArmsTransform", Find(BlacksitePushGripChecks.ArmsRoot));
            Set("playerModelArmsMetarig", Find(BlacksitePushGripChecks.ArmsMetarig));
            Set("localArmsRotationTarget", Find(BlacksitePushGripChecks.CameraPath + "/ArmsRotationTarget"));
            Set("cameraContainerTransform", Find(CameraContainerPath));
            Set("gameplayCamera", camera);
            Set("localArmsMatchCamera", false);
            Set("lowerSpine", Find(BlacksitePushGripChecks.BodyPelvis + "/spine.001"));
            Set("upperSpine", Find(BlacksitePushGripChecks.BodyChest));
            player.actualClientId = 0UL; player.playerClientId = 0UL;
            player.isPlayerControlled = true; player.isPlayerDead = false;
            Set("isHostPlayerObject", true);
            // Stands in for IsOwner on the unspawned NetworkObject in ShouldLetVanillaHandleLook, and
            // makes SyncPayloadLook skip its UpdatePlayerRotationServerRpc; nothing else reads it here.
            Set("isTestingPlayer", true);
            Set("movementSpeed", 4.6f);
            player.ItemSlots = new GrabbableObject[4];

            Vector3 stand = (Vector3)AccessTools.Property(cartType, "DriverHandlePosition").GetValue(cart);
            root.SetPositionAndRotation(stand, Quaternion.LookRotation(
                Vector3.ProjectOnPlane(cartRoot.transform.position - stand, Vector3.up).normalized, Vector3.up));
            foreach (string side in new[] { "L", "R" })
            {
                Transform thigh = Find(BlacksitePushGripChecks.BodyPelvis + "/thigh." + side), foot = thigh.Find("shin." + side + "/foot." + side);
                thigh.rotation = Quaternion.FromToRotation(foot.position - thigh.position, Vector3.down) * thigh.rotation;
            }
            // The standing pose the live Animator would write every frame; the camera chain is not
            // part of it (PayloadThirdPersonView places the camera in world space each LateUpdate).
            Transform cameraContainer = Find(CameraContainerPath);
            var pose = nodes.Skip(1).Where(t => t != cameraContainer && !t.IsChildOf(cameraContainer))
                .Select(t => (bone: t, position: t.localPosition, rotation: t.localRotation)).ToArray();
            void WriteAnimatorPose()
            {
                foreach (var (bone, position, rotation) in pose) { bone.localPosition = position; bone.localRotation = rotation; }
            }
            Transform head = Find(HeadPath);
            Physics.SyncTransforms();

            var roundHost = new GameObject("PushJitterRound"); owned.Add(roundHost);
            var round = roundHost.AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = Physics.DefaultRaycastLayers;
            round.collidersRoomDefaultAndFoliage = Physics.DefaultRaycastLayers;
            round.allPlayerScripts = new PlayerControllerB[] { player };
            round.localPlayerController = player;
            var networkHost = new GameObject("PushJitterNetwork"); owned.Add(networkHost);
            var network = networkHost.AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            network.localPlayerController = player;

            // ---- The push, through the production attach handler and view toggle. -----------------
            float dtExpected = 1f / scenario.Fps;
            Time.captureDeltaTime = dtExpected;
            await NextFrame();
            var attached = Field(cartType, "_attachedClientId").GetValue(cart);
            AccessTools.Property(attached.GetType(), "Value").SetValue(attached, 0UL);
            ulong noPlayer = (ulong)Field(cartType, "NoPlayer").GetValue(null);
            Call(cart, "OnAttachedClientChanged", noPlayer, 0UL);
            var localActive = Field(cartType, "_localPushActive");
            Check((bool)localActive.GetValue(cart), $"{Row} {label}: OnAttachedClientChanged did not start the local push");
            Call(cart, "ToggleLocalView");
            bool thirdPerson = (bool)AccessTools.Property(cartType, "IsThirdPersonView").GetValue(cart);
            Check(thirdPerson, $"{Row} {label}: ToggleLocalView did not apply the third-person view (IsThirdPersonView=false)");

            var driveForward = Field(cartType, "_driveForward");
            var driveSteer = Field(cartType, "_driveSteer");
            var driveReceivedAt = Field(cartType, "_driveReceivedAt");
            var driveTarget = Field(cartType, "_driveTargetSpeed");
            var motionVelocity = Field(cartType, "_motionVelocity");
            // Diagnostics only, optional (see the header): AccessTools.Field returns null when absent.
            var leanField = AccessTools.Field(cartType, "_pushLeanImpulse");
            var instantField = AccessTools.Field(cartType, "_lastPushInstantSpeed");
            var samples = new List<Sample>();
            double accumulator = 0d, elapsed = 0d, windowStart = -1d;
            Vector3 previousPusher = root.position;
            for (int frame = 0; ; frame++)
            {
                await NextFrame();
                float dt = Time.deltaTime;
                Check(Mathf.Abs(dt - dtExpected) < 1e-5f, $"{Row} {label}: captureDeltaTime did not take: deltaTime={dt}, wanted {dtExpected}");
                elapsed += dt;
                accumulator += dt;
                int steps = 0;
                while (accumulator >= FixedStep - 1e-7)
                {
                    driveForward.SetValue(cart, scenario.Forward);
                    driveSteer.SetValue(cart, scenario.Steer);
                    driveReceivedAt.SetValue(cart, Time.unscaledTime);
                    Call(cart, "FixedUpdate");
                    accumulator -= FixedStep;
                    steps++;
                }
                WriteAnimatorPose();
                Call(cart, "LateUpdate");
                Check((bool)localActive.GetValue(cart) && (bool)AccessTools.Property(cartType, "IsAttached").GetValue(cart),
                    $"{Row} {label}: the push ended at frame {frame} (t={F(elapsed)} s); pusher={root.position}, handle={AccessTools.Property(cartType, "DriverHandlePosition").GetValue(cart)}");
                Vector3 velocity = (Vector3)motionVelocity.GetValue(cart);
                float target = Mathf.Abs((float)driveTarget.GetValue(cart));
                if (windowStart < 0d && elapsed >= WarmUpSeconds && target > 0f
                    && new Vector2(velocity.x, velocity.z).magnitude >= target - 1e-3f)
                    windowStart = elapsed;
                Check(windowStart >= 0d || elapsed < MaxWarmUpSeconds,
                    $"{Row} {label}: the cart never reached its drive speed {F(target)} m/s within {F(MaxWarmUpSeconds)} s (at {F(new Vector2(velocity.x, velocity.z).magnitude)})");
                float yaw = cartRoot.transform.eulerAngles.y;
                Vector3 pusher = root.position;
                Vector3 flat = pusher - previousPusher; flat.y = 0f;
                previousPusher = pusher;
                samples.Add(new Sample
                {
                    Frame = frame, Steps = steps, Time = elapsed,
                    InWindow = windowStart >= 0d && elapsed - windowStart <= WindowSeconds + 1e-6,
                    Cart = cartRoot.transform.position, CartYaw = yaw,
                    Travel = -(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward),
                    Pusher = pusher, Camera = camera.transform.position, Head = head.position,
                    Lean = leanField != null ? (float?)leanField.GetValue(cart) : null, Speed = flat.magnitude / dt,
                    ProductionSpeed = instantField != null ? (float?)instantField.GetValue(cart) : null
                });
                if (windowStart >= 0d && elapsed - windowStart > WindowSeconds + 1e-6) break;
            }
            return Report(scenario, label, samples, windowStart, directory, verdicts);
        }
        finally
        {
            if (cart != null && (bool)Field(cartType, "_localPushActive").GetValue(cart)) Call(cart, "EndLocalPush");
            Time.captureDeltaTime = 0f;
            foreach (var go in owned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            Physics.SyncTransforms();
        }
    }

    /// <summary>reversal_i = max(0, -dot(d_i, normalize(d_(i-1)))) where |d_(i-1)| > 1e-5 m, in cm, per frame.</summary>
    private static float[] Reversals(List<Sample> samples, Func<Sample, Vector3> series)
    {
        var result = new float[samples.Count];
        for (int i = 2; i < samples.Count; i++)
        {
            Vector3 d = series(samples[i]) - series(samples[i - 1]), previous = series(samples[i - 1]) - series(samples[i - 2]);
            if (previous.magnitude > MinPreviousStep)
                result[i] = Mathf.Max(0f, -Vector3.Dot(d, previous.normalized)) * 100f;
        }
        return result;
    }

    private static string Report(Scenario scenario, string label, List<Sample> samples, double windowStart, string directory, List<string> verdicts)
    {
        var series = new (string name, Func<Sample, Vector3> read)[]
        {
            ("pusher", s => s.Pusher), ("camera", s => s.Camera), ("head", s => s.Head)
        };
        var reversals = series.Select(s => Reversals(samples, s.read)).ToArray();
        var window = Enumerable.Range(2, Math.Max(0, samples.Count - 2)).Where(i => samples[i].InWindow && samples[i - 1].InWindow).ToList();
        Check(window.Count > 0, $"{Row} {label}: no measured frames");
        float[] forward = window.Select(i => Vector3.Dot(samples[i].Pusher - samples[i - 1].Pusher, samples[i].Travel) * 100f).ToArray();
        bool hasLean = window.All(i => samples[i].Lean.HasValue && samples[i - 1].Lean.HasValue);
        int leanFlips = 0;
        float leanMaxSwing = 0f, lastLeanDelta = 0f;
        if (hasLean)
            foreach (int i in window)
            {
                float delta = samples[i].Lean.Value - samples[i - 1].Lean.Value;
                leanMaxSwing = Mathf.Max(leanMaxSwing, Mathf.Abs(delta));
                if (delta == 0f) continue;
                if (lastLeanDelta != 0f && Mathf.Sign(delta) != Mathf.Sign(lastLeanDelta)) leanFlips++;
                lastLeanDelta = delta;
            }
        var maxima = reversals.Select(r => window.OrderByDescending(i => r[i]).First()).ToArray();
        string summary = $"[PushJitter] scenario={scenario.Name} fps={scenario.Fps} "
            + $"pusherReversalCm={F(reversals[0][maxima[0]])} cameraReversalCm={F(reversals[1][maxima[1]])} headReversalCm={F(reversals[2][maxima[2]])} "
            + $"forwardStepMinCm={F(forward.Min())} forwardStepMaxCm={F(forward.Max())} stillFrames={forward.Count(f => Mathf.Abs(f) < StillCm)} "
            + $"leanFlips={(hasLean ? leanFlips.ToString(CultureInfo.InvariantCulture) : "n/a")} leanMaxSwingDeg={(hasLean ? F(leanMaxSwing) : "n/a")}";
        Debug.Log(summary);
        Debug.Log($"[PushJitter] detail {label}: warm-up {F(windowStart)} s (>= {F(WarmUpSeconds)} s and the cart at its drive speed), "
            + $"{window.Count} measured frames, forwardStepMeanCm={F(forward.Average())}, "
            + $"frames with 0/1/2 fixed steps = {window.Count(i => samples[i].Steps == 0)}/{window.Count(i => samples[i].Steps == 1)}/{window.Count(i => samples[i].Steps == 2)}");

        string csv = Path.Combine(directory, $"PushJitter-{scenario.Name}-{scenario.Fps}fps.csv");
        var text = new StringBuilder("frame,t,inWindow,fixedSteps,cartX,cartY,cartZ,cartYaw,pusherX,pusherY,pusherZ,cameraX,cameraY,cameraZ,headX,headY,headZ,"
            + "leanImpulseDeg,instantSpeed,productionInstantSpeed,pusherForwardStepCm,pusherReversalCm,cameraReversalCm,headReversalCm\n");
        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            float step = i > 0 ? Vector3.Dot(s.Pusher - samples[i - 1].Pusher, s.Travel) * 100f : 0f;
            text.Append(string.Join(",", new[]
            {
                s.Frame.ToString(CultureInfo.InvariantCulture), F5(s.Time), s.InWindow ? "1" : "0", s.Steps.ToString(CultureInfo.InvariantCulture),
                F5(s.Cart.x), F5(s.Cart.y), F5(s.Cart.z), F5(s.CartYaw),
                F5(s.Pusher.x), F5(s.Pusher.y), F5(s.Pusher.z), F5(s.Camera.x), F5(s.Camera.y), F5(s.Camera.z),
                F5(s.Head.x), F5(s.Head.y), F5(s.Head.z), OptionalF5(s.Lean), F5(s.Speed), OptionalF5(s.ProductionSpeed),
                F5(step), F5(reversals[0][i]), F5(reversals[1][i]), F5(reversals[2][i])
            })).Append('\n');
        }
        File.WriteAllText(csv, text.ToString());
        Debug.Log($"[PushJitter] csv {label}: {csv}");

        for (int k = 0; k < series.Length; k++)
        {
            float value = reversals[k][maxima[k]];
            if (value < RedCm) continue;
            verdicts.Add($"{label} series={series[k].name} reversal {F(value)} cm >= {F(RedCm)} cm at frame {samples[maxima[k]].Frame}");
            int from = Math.Max(1, maxima[k] - 4), to = Math.Min(samples.Count - 1, maxima[k] + 5);
            for (int i = from; i <= to; i++)
            {
                var s = samples[i];
                Debug.Log($"[PushJitter] around {label} {series[k].name} max: frame={s.Frame} t={F(s.Time)} fixedSteps={s.Steps} "
                    + $"cartStepCm={F((s.Cart - samples[i - 1].Cart).magnitude * 100f)} pusherStepCm={F((s.Pusher - samples[i - 1].Pusher).magnitude * 100f)} "
                    + $"cameraStepCm={F((s.Camera - samples[i - 1].Camera).magnitude * 100f)} headStepCm={F((s.Head - samples[i - 1].Head).magnitude * 100f)} "
                    + $"reversalCm(p/c/h)={F(reversals[0][i])}/{F(reversals[1][i])}/{F(reversals[2][i])} lean={OptionalF(s.Lean)} instantSpeed={F(s.Speed)}");
            }
        }
        return summary;
    }
}
