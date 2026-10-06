using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// #1336 S6, focused -Check SeraphimEye: the beam leaves the central eye and the eye looks where the
// Seraphim moves. Runs on the authored sidecar (-seraphimBundlePath: seraphim.prefab, whose one
// Animator already carries seraphim.controller, so ContractAssetLoader needs no injection) and the
// candidate's SeraphimEnemyAI by reflection. The harness is in play mode; every row is synchronous
// inside one frame and the AI component stays disabled, so none of its Unity messages run (EnemyAI.Awake
// is the harness's skip). The animator is stepped by hand: Play + Update(0) for a sampled frame, and
// Update(1/60) for N4 and N4b; Time.deltaTime is never read. No NetworkManager, players or cultists exist:
// the beam target is a cultist id 0 that resolves to nothing, so the beam ends at its own start.
public static class SeraphimEyeBeamChecks
{
    private const string Namespace = "Y4NGZCompany.Escalations.Congregation.";
    private const string EyePath = "Ophanim/Root/Ophaim_main_eye/Main_eye";
    private const string RigRootPath = "Ophanim/Root";
    private const string AwakeningState = "Ophanim|awakening_2";
    private const string IdleState = "Ophanim|idle_rotation_2";
    private const string N1Message = "SeraphimEye N1: beam start is not the Main_eye bone world position";
    private const string N3Message = "SeraphimEye N3: eye rest gaze is not within 5 deg of the assumed sidecar facing";
    private const float Scale = 12f;
    private const float Step = 1f / 60f;
    private const int TravelFrames = 90;
    private const int RestFrames = 120;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    // Logs the measurement that failed, then throws the row's own message.
    private static void Row(bool condition, string message, string evidence)
    {
        if (condition) return;
        Debug.LogError(message + " | " + evidence);
        throw new Exception(message);
    }

    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        Check(field != null, "SeraphimEye: " + type.Name + "." + name + " is missing from the candidate assembly");
        return field;
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        MethodInfo method = AccessTools.Method(type, name, parameters);
        Check(method != null, "SeraphimEye: " + type.Name + "." + name + " is missing from the candidate assembly");
        return method;
    }

    private static string F(Vector3 v) => v.ToString("F4");

    // An inactive, unparented copy of the prefab: nothing on it has woken.
    private static GameObject Spawn(GameObject prefab, List<GameObject> owned, string name)
    {
        var holder = new GameObject("SeraphimEyeHolder");
        holder.SetActive(false);
        GameObject instance = Object.Instantiate(prefab, holder.transform, false);
        instance.SetActive(false);
        instance.transform.SetParent(null, false);
        Object.DestroyImmediate(holder);
        instance.name = name;
        owned.Add(instance);
        instance.transform.SetPositionAndRotation(new Vector3(0f, 40f, 0f), Quaternion.identity);
        return instance;
    }

    // The AI is added while the body is inactive (no Awake) and stays disabled (no OnEnable/Start/Update/LateUpdate).
    private static EnemyAI AddAi(GameObject body, Type aiType, FieldInfo scale)
    {
        body.transform.localScale = Vector3.one * Scale;
        var ai = (EnemyAI)body.AddComponent(aiType);
        ai.enabled = false;
        scale.SetValue(ai, Scale);
        return ai;
    }

    private static Transform Find(Animator animator, string path)
    {
        Transform found = animator.transform.Find(path);
        Check(found != null, "SeraphimEye: the sidecar has no " + path + " under its Animator");
        return found;
    }

    private static void Sample(Animator animator, string state, float normalizedTime)
    {
        animator.Play(Animator.StringToHash(state), 0, normalizedTime);
        animator.Update(0f);
    }

    // N4/N4b: an active sidecar body whose eye aim runs at weight 1 - initialized, its rise long over
    // (no NetworkManager: GetNetworkTime is the local clock) - on the idle loop's first frame.
    private static EnemyAI SpawnAimedBody(GameObject prefab, List<GameObject> owned, string name, Type aiType, FieldInfo scale,
        MethodInfo ensureComposite, out Animator animator)
    {
        GameObject body = Spawn(prefab, owned, name);
        EnemyAI ai = AddAi(body, aiType, scale);
        ensureComposite.Invoke(ai, null);
        body.SetActive(true);
        ensureComposite.Invoke(ai, null);
        Field(aiType, "_initialized").SetValue(ai, true);
        Field(aiType, "_rising").SetValue(ai, false);
        Field(aiType, "_riseStartNetworkTime").SetValue(ai, -1000000d);
        Field(aiType, "_riseDuration").SetValue(ai, 1f);
        animator = body.GetComponentInChildren<Animator>(true);
        Sample(animator, IdleState, 0f);
        return ai;
    }

    public static void Run(Assembly assembly)
    {
        Type aiType = assembly.GetType(Namespace + "SeraphimEnemyAI", true);
        string[] arguments = Environment.GetCommandLineArgs();
        int input = Array.IndexOf(arguments, "-seraphimBundlePath");
        Check(input >= 0 && input + 1 < arguments.Length, "SeraphimEye: pass -seraphimBundlePath with the authored Seraphim sidecar");
        var owned = new List<GameObject>();
        AssetBundle bundle = null;
        try
        {
            bundle = AssetBundle.LoadFromFile(arguments[input + 1]);
            Check(bundle != null, "SeraphimEye: the Seraphim sidecar must load from " + arguments[input + 1]);
            var prefab = bundle.LoadAsset<GameObject>("seraphim.prefab");
            var controller = bundle.LoadAsset<RuntimeAnimatorController>("seraphim.controller");
            Check(prefab != null && controller != null, "SeraphimEye: the sidecar must carry seraphim.prefab and seraphim.controller");
            Animator prefabAnimator = prefab.GetComponentInChildren<Animator>(true);
            Check(prefabAnimator != null && prefabAnimator.runtimeAnimatorController == controller,
                "SeraphimEye: the sidecar prefab's Animator must carry seraphim.controller, as ContractAssetLoader validates");
            Quaternion restRigRotation = Find(prefabAnimator, RigRootPath).localRotation;
            Vector3 restRigPosition = Find(prefabAnimator, RigRootPath).localPosition;

            FieldInfo scale = Field(aiType, "_scale");
            MethodInfo ensureComposite = Method(aiType, "EnsureCompositeVisual");

            // N1 (base and head): the beam starts at the eye bone, on the pre-warmed body, at an
            // animated awakening frame (Root moves and turns there) and on the idle loop.
            {
                FieldInfo beamActive = Field(aiType, "_beamActive");
                FieldInfo beamTargetKind = Field(aiType, "_beamTargetKind");
                FieldInfo beamTargetId = Field(aiType, "_beamTargetId");
                FieldInfo beamLine = Field(aiType, "_beamLine");
                MethodInfo updateBeam = Method(aiType, "UpdateBeamVisual");
                GameObject body = Spawn(prefab, owned, "SeraphimEyeN1");
                EnemyAI ai = AddAi(body, aiType, scale);
                // The host pre-warm path: the composite visual is built while the body is inactive.
                ensureComposite.Invoke(ai, null);
                body.SetActive(true);
                // The activation rebind production runs on the first EnsureCompositeVisual of an active body.
                ensureComposite.Invoke(ai, null);
                Animator animator = body.GetComponentInChildren<Animator>(true);
                Transform eye = Find(animator, EyePath);
                Transform rig = Find(animator, RigRootPath);
                float legacyHeight = Mathf.Clamp((float)scale.GetValue(ai) * 0.28f, 2f, 6f);
                var samples = new[] { (AwakeningState, 0.3f), (AwakeningState, 0.5f), (AwakeningState, 0.7f), (IdleState, 0f), (IdleState, 0.5f) };
                float worstStart = 0f, nearestLegacy = float.MaxValue, rigSwing = 0f, rigLift = 0f;
                foreach (var (state, time) in samples)
                {
                    Sample(animator, state, time);
                    if (state == AwakeningState)
                    {
                        rigSwing = Mathf.Max(rigSwing, Quaternion.Angle(restRigRotation, rig.localRotation));
                        rigLift = Mathf.Max(rigLift, (rig.localPosition - restRigPosition).magnitude);
                    }
                    beamActive.SetValue(ai, true);
                    beamTargetKind.SetValue(ai, 1);
                    beamTargetId.SetValue(ai, 0UL);
                    updateBeam.Invoke(ai, null);
                    var line = (LineRenderer)beamLine.GetValue(ai);
                    Vector3 eyePosition = eye.position;
                    Vector3 legacy = body.transform.position + body.transform.up * legacyHeight;
                    string evidence = $"{state}@{time:F2}: eye={F(eyePosition)} legacy={F(legacy)} line={(line == null ? "null" : F(line.GetPosition(0)))}";
                    Debug.Log("SeraphimEye N1 sample " + evidence + $" rigSwing={Quaternion.Angle(restRigRotation, rig.localRotation):F2}deg rigLift={(rig.localPosition - restRigPosition).magnitude:F3}");
                    float fromLegacy = (eyePosition - legacy).magnitude;
                    Check(fromLegacy > 0.1f, "SeraphimEye N1 guard: the eye bone is within 0.1 m of the legacy beam origin, so the row cannot tell them apart (" + evidence + ")");
                    nearestLegacy = Mathf.Min(nearestLegacy, fromLegacy);
                    Row(line != null, N1Message, evidence + " (UpdateBeamVisual left _beamLine null)");
                    float offset = (line.GetPosition(0) - eyePosition).magnitude;
                    Row(offset <= 1e-3f, N1Message, evidence + $" |start-eye|={offset:F4} m");
                    worstStart = Mathf.Max(worstStart, offset);
                }
                Check(rigSwing > 1f || rigLift > 0.01f,
                    $"SeraphimEye N1 guard: the sampled awakening frames do not animate {RigRootPath} (swing {rigSwing:F2} deg, lift {rigLift:F3})");
                Debug.Log($"PASS SeraphimEye N1 beam origin is the Main_eye bone world position ({samples.Length} frames, max |start-eye| {worstStart:E2} m, min |eye-legacy| {nearestLegacy:F3} m, awakening Root swing {rigSwing:F2} deg, lift {rigLift:F3})");
            }

            FieldInfo eyeBone = Field(aiType, "_eyeBone");

            // N2: the eye bone is cached on the inactive pre-warmed body.
            {
                GameObject body = Spawn(prefab, owned, "SeraphimEyeN2");
                EnemyAI ai = AddAi(body, aiType, scale);
                ensureComposite.Invoke(ai, null);
                Check(!body.activeInHierarchy, "SeraphimEye N2 fixture: the body must still be inactive");
                Transform expected = Find(body.GetComponentInChildren<Animator>(true), EyePath);
                var cached = (Transform)eyeBone.GetValue(ai);
                Check(cached != null && cached == expected,
                    "SeraphimEye N2: _eyeBone is not the Main_eye bone after EnsureCompositeVisual on the inactive body (" + (cached == null ? "null" : cached.name) + ")");
                Debug.Log("PASS SeraphimEye N2 _eyeBone caches " + EyePath + " on the inactive pre-warmed body");
            }

            Type eyeAimType = assembly.GetType(Namespace + "SeraphimEyeAim", false);
            Check(eyeAimType != null, "SeraphimEye: SeraphimEyeAim is missing from the candidate assembly");
            object axisValue = Field(eyeAimType, "MainEyeLocalGazeAxis").GetValue(null);
            Type axisType = axisValue.GetType();
            var gazeAxis = new Vector3((float)Field(axisType, "X").GetValue(axisValue),
                (float)Field(axisType, "Y").GetValue(axisValue), (float)Field(axisType, "Z").GetValue(axisValue));
            float facingYaw = Convert.ToSingle(Field(eyeAimType, "SidecarFacingYawDegrees").GetValue(null));
            float maxTurn = Convert.ToSingle(Field(eyeAimType, "MaxTurnDegreesPerSecond").GetValue(null));
            Quaternion facingOffset = Quaternion.Euler(0f, facingYaw, 0f);

            // N3: a future bundle whose eye rest gaze is not the assumed facing fails here.
            {
                GameObject body = Spawn(prefab, owned, "SeraphimEyeN3");
                Transform root = body.transform;
                Transform eye = Find(body.GetComponentInChildren<Animator>(true), EyePath);
                Vector3 restGaze = Quaternion.Inverse(root.rotation) * (eye.rotation * gazeAxis);
                Vector3 facing = facingOffset * Vector3.forward;
                float angle = Vector3.Angle(restGaze, facing);
                Debug.Log($"SeraphimEye N3 measured: rest gaze (root space) {F(restGaze.normalized)}, assumed facing {F(facing)} (yaw {facingYaw:F1}), angle {angle:F2} deg");
                Row(angle <= 5f, N3Message, $"angle {angle:F2} deg");
                Debug.Log($"PASS SeraphimEye N3 eye rest gaze is {angle:F2} deg from the assumed sidecar facing (limit 5)");
            }

            // N4: the additive eye aim on the real rig while travelling inside the cone (40 deg of yaw
            // off the facing, climbing), then at rest.
            MethodInfo updateEyeAim = Method(aiType, "UpdateEyeAim", typeof(float));
            {
                EnemyAI ai = SpawnAimedBody(prefab, owned, "SeraphimEyeN4", aiType, scale, ensureComposite, out Animator animator);
                var eye = (Transform)eyeBone.GetValue(ai);
                Check(eye != null, "SeraphimEye N4 fixture: _eyeBone is null on the active body");
                Transform root = ai.transform;
                Vector3 travelFacing = Flat(root.rotation * facingOffset * Vector3.forward);
                Vector3 velocity = Quaternion.Euler(0f, 40f, 0f) * travelFacing * 6f + Vector3.up * 2f;
                float turnLimit = maxTurn * Step + 0.05f;
                var arguments1 = new object[] { Step };
                Vector3 previous = Vector3.zero;
                float worstTurn = 0f, worstShift = 0f, travelError = 0f;
                for (int frame = 0; frame < TravelFrames + RestFrames; frame++)
                {
                    bool moving = frame < TravelFrames;
                    // Production order: the root moves in Update, the animator evaluates, then LateUpdate aims the eye.
                    if (moving) root.position += velocity * Step;
                    animator.Update(Step);
                    Vector3 before = eye.position;
                    updateEyeAim.Invoke(ai, arguments1);
                    float shift = (eye.position - before).magnitude;
                    Vector3 gaze = (eye.rotation * gazeAxis).normalized;
                    Row(shift <= 1e-4f, "SeraphimEye N4: UpdateEyeAim moved the eye bone's world position", $"frame {frame}: shift {shift:E2} m");
                    worstShift = Mathf.Max(worstShift, shift);
                    if (frame > 0)
                    {
                        float turn = Vector3.Angle(previous, gaze);
                        Row(turn <= turnLimit, "SeraphimEye N4: the gaze turned faster than MaxTurnDegreesPerSecond", $"frame {frame}: turn {turn:F3} deg, limit {turnLimit:F3}");
                        worstTurn = Mathf.Max(worstTurn, turn);
                    }
                    previous = gaze;
                    if (frame % 15 == 14)
                        Debug.Log($"SeraphimEye N4 frame {frame + 1} ({(moving ? "travel" : "rest")}): gaze {F(gaze)} to velocity {Vector3.Angle(gaze, velocity):F2} deg, to facing {Vector3.Angle(gaze, Flat(root.rotation * facingOffset * Vector3.forward)):F2} deg");
                    if (frame == TravelFrames - 1)
                    {
                        travelError = Vector3.Angle(gaze, velocity.normalized);
                        Row(travelError <= 2f, "SeraphimEye N4: after 1.5 s of travel the gaze is not within 2 deg of the velocity", $"gaze {F(gaze)}, velocity {F(velocity.normalized)}, angle {travelError:F2} deg");
                    }
                }
                Vector3 facingForward = Flat(root.rotation * facingOffset * Vector3.forward);
                float restError = Vector3.Angle(previous, facingForward);
                Row(restError <= 2f, "SeraphimEye N4: after 2 s at rest the gaze is not within 2 deg of the flattened facing", $"gaze {F(previous)}, facing {F(facingForward)}, angle {restError:F2} deg");
                Debug.Log($"PASS SeraphimEye N4 eye aim: travel {Vector3.Angle(velocity, travelFacing):F2} deg off the facing, gaze {travelError:F2} deg from the velocity after 1.5 s, rest gaze {restError:F2} deg from the facing after 2 s, max turn {worstTurn:F3} deg/frame (limit {turnLimit:F3}), max eye shift {worstShift:E2} m");
            }

            // N4b: backing straight away from the facing keeps the gaze inside the cone every step and
            // ends looking straight ahead: the eye never looks through the body.
            {
                float maxDeflection = Convert.ToSingle(Field(eyeAimType, "MaxEyeDeflectionDegrees").GetValue(null));
                EnemyAI ai = SpawnAimedBody(prefab, owned, "SeraphimEyeN4b", aiType, scale, ensureComposite, out Animator animator);
                var eye = (Transform)eyeBone.GetValue(ai);
                Check(eye != null, "SeraphimEye N4b fixture: _eyeBone is null on the active body");
                Transform root = ai.transform;
                Vector3 facing = Flat(root.rotation * facingOffset * Vector3.forward);
                Vector3 velocity = -facing * 6f;
                float coneLimit = maxDeflection + 0.05f;
                var arguments1 = new object[] { Step };
                Vector3 gaze = Vector3.zero;
                float worstDeflection = 0f;
                for (int frame = 0; frame < TravelFrames; frame++)
                {
                    root.position += velocity * Step;
                    animator.Update(Step);
                    updateEyeAim.Invoke(ai, arguments1);
                    gaze = (eye.rotation * gazeAxis).normalized;
                    float deflection = Vector3.Angle(gaze, facing);
                    Row(deflection <= coneLimit, "SeraphimEye N4b: backing away turned the gaze out of the MaxEyeDeflectionDegrees cone about the facing",
                        $"frame {frame}: gaze {F(gaze)}, facing {F(facing)}, angle {deflection:F3} deg, limit {coneLimit:F3}");
                    worstDeflection = Mathf.Max(worstDeflection, deflection);
                    if (frame % 15 == 14)
                        Debug.Log($"SeraphimEye N4b frame {frame + 1} (backing away): gaze {F(gaze)} to facing {deflection:F2} deg");
                }
                float endError = Vector3.Angle(gaze, facing);
                Row(endError <= 2f, "SeraphimEye N4b: after 1.5 s backing away the gaze is not within 2 deg of the facing", $"gaze {F(gaze)}, facing {F(facing)}, angle {endError:F2} deg");
                Debug.Log($"PASS SeraphimEye N4b backing away at 6 m/s for 1.5 s: max gaze {worstDeflection:F3} deg off the facing (limit {coneLimit:F3}), end {endError:F2} deg");
            }

            // N5 (informational): how far each authored clip's eye gaze strays from the facing.
            {
                GameObject body = Spawn(prefab, owned, "SeraphimEyeN5");
                body.SetActive(true);
                Animator animator = body.GetComponentInChildren<Animator>(true);
                animator.Rebind();
                Transform eye = Find(animator, EyePath);
                Transform root = body.transform;
                var seen = new HashSet<string>();
                foreach (AnimationClip clip in controller.animationClips)
                {
                    if (clip == null || !seen.Add(clip.name)) continue;
                    float max = 0f;
                    for (int i = 0; i < 10; i++)
                    {
                        Sample(animator, clip.name, i / 10f);
                        max = Mathf.Max(max, Vector3.Angle(eye.rotation * gazeAxis, root.rotation * facingOffset * Vector3.forward));
                    }
                    Debug.Log($"SeraphimEye N5 {clip.name}: max authored gaze to facing {max:F2} deg over 10 samples");
                }
            }
        }
        finally
        {
            foreach (GameObject obj in owned)
                if (obj != null) Object.DestroyImmediate(obj);
            if (bundle != null) bundle.Unload(true);
        }
    }

    private static Vector3 Flat(Vector3 direction)
    {
        direction.y = 0f;
        return direction.normalized;
    }
}
