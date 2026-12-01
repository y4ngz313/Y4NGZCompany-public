using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1702 S10b, focused -Check Glance: the congregant head/neck glance on the authored sidecar
// (-congregantsBundlePath: cultist<role>.prefab + cultist<role>.controller) and the host-only damage
// alarm. The production CongregantAI receives the Debug build's unweaved SyncPhaseClientRpc and
// SyncStateClientRpc bodies directly: receipt, not NGO serialization or delivery, and no connected peer.
// Every frame calls the real CongregantAI.Update, whose 0.04 s visual tick eases the animator GlanceYaw;
// the player loop and Animator.Update(0) evaluate the authored controller.
// Fixture boundaries: CongregantAI.IsServerAuthority answers a switchable flag (which peer this is);
// vanilla EnemyAI.Update is skipped (its non-owner smoothing would pull the unspawned body to
// serverPosition 0); EnemyAI.Awake/OnDestroy are the harness's skips; FixtureCollision, FixtureScanNode,
// FixturePlayer, FixtureRound and FixtureRoundManager bridge imported Assembly-CSharp components; a
// postfix only counts CongregationEscalationState.BeginDetectedStare calls. Pose samples pin the base
// layer with Animator.Play(state, 0, t) + Update(0); the Glance layer weight is set to 0 only for the
// additive-zero probe and put back to 1 at once.
public static class CongregantGlanceChecks
{
    private const string Namespace = "Y4NGZCompany.Escalations.Congregation.";
    // The S10b animator contract: revision, steps per side and the authored yaw at |GlanceYaw| = 1.
    private const int ContractRevision = 13;
    private const int ContractSteps = 3;
    private const float ContractYawDegrees = 66f;
    private const float YawLow = 55f;
    private const float YawHigh = 75f;
    // Float error allowed against step/3 (one third is not exact); far below one ease tick.
    private const float TargetTolerance = 1e-6f;
    // The intended ease, pinned here rather than read off the candidate: 0 to a full side in 0.5 s.
    // A tick that ends short of the target moves exactly this rate times its clamped delta.
    private const float ExpectedEasePerSecond = 2f;
    private const float RateTolerance = 1e-5f;
    private const float NeckTwistMinimumDegrees = 5f;
    private const string NeckTwist01 = "CC_Base_NeckTwist01";
    private const string NeckTwist02 = "CC_Base_NeckTwist02";
    private const string HeadBone = "CC_Base_Head";
    private static readonly float[] SamplePhases = { .25f, .7f };
    private static readonly string[] Roles = { "Red", "Black", "White" };

    private static bool _server;
    private static int _stares;
    private static bool Server(ref bool __result) { __result = _server; return false; }
    private static bool Skip() => false;
    private static void CountStare() => _stares++;

    private static FieldInfo _glanceStep, _glanceYaw, _lastVisual, _hasGlanceYaw;
    private static MethodInfo _syncPhase, _syncState;
    private static Type _phaseType;

    private sealed class Body
    {
        public string Name;
        public int Role;
        public int Index;
        public GameObject Root;
        public EnemyAI Ai;
        public Animator Animator;
        public Transform Head, Neck1, Neck2;
        // Every transform of the rig outside the neck chain, and the four the report names.
        public Transform[] Fixed;
        public Transform[] Reported;
    }

    private sealed class Pose
    {
        public Quaternion Head, HeadInRoot, Neck1, Neck2, HeadLocal;
        public Vector3[] Positions;
        public Quaternion[] Rotations;
        public float Glance;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Congregant glance: " + message);
    }

    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        Check(field != null, type.Name + "." + name + " is missing from the candidate assembly");
        return field;
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        MethodInfo method = AccessTools.Method(type, name, parameters.Length == 0 ? null : parameters);
        Check(method != null, type.Name + "." + name + "(" + string.Join(", ", parameters.Select(p => p.Name)) + ") is missing from the candidate assembly");
        return method;
    }

    private static void Set(object target, string name, object value) => Field(target.GetType(), name).SetValue(target, value);
    private static object Get(object target, string name) => Field(target.GetType(), name).GetValue(target);
    private static void Call(object target, string name) => Method(target.GetType(), name).Invoke(target, null);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static int PhaseOf(string name) => Convert.ToInt32(Enum.Parse(_phaseType, name));
    private static int Step(Body b) => (int)_glanceStep.GetValue(b.Ai);
    private static float Yaw(Body b) => b.Animator.GetFloat("GlanceYaw");

    // An inactive copy of the sidecar prefab with the components ContractAssetLoader.PrepareCultistPrefab
    // gives it in production, then activated so the Animator binds, then the real EnsureRuntimeComponents.
    private static Body Spawn(GameObject prefab, RuntimeAnimatorController controller, Type actorType, Type roleType,
        string role, int index, Vector3 position, float yaw, List<Object> owned, string name)
    {
        var holder = new GameObject("CongregantGlanceHolder");
        holder.SetActive(false);
        GameObject root = Object.Instantiate(prefab, holder.transform, false);
        root.SetActive(false);
        root.transform.SetParent(null, false);
        Object.DestroyImmediate(holder);
        root.name = name;
        owned.Add(root);
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        root.layer = 19;
        if (root.GetComponent<NetworkObject>() == null) root.AddComponent<NetworkObject>();
        NavMeshAgent agent = root.GetComponent<NavMeshAgent>();
        if (agent == null) agent = root.AddComponent<NavMeshAgent>();
        agent.enabled = false;
        if (root.transform.Find("CultistCollision") == null)
        {
            var hit = new GameObject("CultistCollision");
            hit.transform.SetParent(root.transform, false);
            hit.AddComponent<FixtureCollision>();
        }
        if (root.transform.Find("ScanNode") == null)
        {
            var scan = new GameObject("ScanNode");
            scan.transform.SetParent(root.transform, false);
            scan.AddComponent<FixtureScanNode>();
        }
        Animator animator = root.GetComponentInChildren<Animator>(true);
        Check(animator != null, name + ": the sidecar prefab has no Animator");
        if (animator.runtimeAnimatorController == null) animator.runtimeAnimatorController = controller;
        Check(animator.runtimeAnimatorController == controller,
            name + ": the prefab Animator must carry cultist" + role.ToLowerInvariant() + ".controller, as ContractAssetLoader assigns it");
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var ai = root.GetComponent(actorType) as EnemyAI;
        if (ai == null) ai = (EnemyAI)root.AddComponent(actorType);
        ai.enabled = false;
        // The fixture's EnemyType warns "couldn't be created" but yields a usable managed stand-in,
        // as in HitContractChecks and the Witness rows.
        var enemyType = ScriptableObject.CreateInstance<EnemyType>();
        enemyType.enemyName = role + " Cultist";
        owned.Add(enemyType);
        ai.enemyType = enemyType;
        ai.agent = agent;
        ai.creatureAnimator = animator;
        ai.isOutside = true;
        ai.enemyHP = 5;
        Set(ai, "_role", Enum.Parse(roleType, role));
        Set(ai, "_index", index);
        Call(ai, "EnsureBehaviourStates");
        root.SetActive(true);
        if (!animator.isInitialized) animator.Update(0f);
        Check(animator.isInitialized, name + ": the sidecar Animator did not initialize on an active body");
        Call(ai, "EnsureRuntimeComponents");

        Transform[] rig = animator.GetComponentsInChildren<Transform>(true);
        Transform Bone(string bone)
        {
            Transform[] found = rig.Where(t => t.name == bone).ToArray();
            Check(found.Length == 1, name + ": the sidecar rig has " + found.Length + " " + bone + " transforms (expected 1)");
            return found[0];
        }
        var body = new Body
        {
            Name = name,
            Role = Convert.ToInt32(Enum.Parse(roleType, role)),
            Index = index,
            Root = root,
            Ai = ai,
            Animator = animator,
            Neck1 = Bone(NeckTwist01),
            Neck2 = Bone(NeckTwist02),
            Head = Bone(HeadBone),
        };
        body.Fixed = new[] { root.transform }.Concat(rig.Where(t => !t.IsChildOf(body.Neck1))).ToArray();
        body.Reported = new[] { root.transform, Bone("CC_Base_Hip"), Bone("CC_Base_L_Hand"), Bone("CC_Base_R_Hand") };
        return body;
    }

    // The runtime-observable half of the controller contract; the additive blend is proven by
    // AdditiveZero (an override layer would replace a bowed prayer head with the neutral pose).
    private static List<string> ContractProblems(Body b)
    {
        var problems = new List<string>();
        AnimatorControllerParameter[] parameters = b.Animator.parameters;
        AnimatorControllerParameter revision = parameters.FirstOrDefault(p => p.name == "VisualRevision");
        AnimatorControllerParameter glance = parameters.FirstOrDefault(p => p.name == "GlanceYaw");
        if (revision == null || revision.type != AnimatorControllerParameterType.Int)
            problems.Add("no Int VisualRevision parameter");
        else if (revision.defaultInt != ContractRevision)
            problems.Add("VisualRevision=" + revision.defaultInt + " (expected " + ContractRevision + ")");
        if (glance == null)
            problems.Add("no GlanceYaw parameter");
        else if (glance.type != AnimatorControllerParameterType.Float || glance.defaultFloat != 0f)
            problems.Add("GlanceYaw is " + glance.type + " default " + glance.defaultFloat + " (expected Float 0)");
        int count = b.Animator.layerCount;
        string names = string.Join(", ", Enumerable.Range(0, count).Select(b.Animator.GetLayerName));
        if (count < 3)
            problems.Add(count + " layers [" + names + "]: no Glance layer at index 2");
        else
        {
            if (b.Animator.GetLayerName(1) != "Attack" || b.Animator.GetLayerName(2) != "Glance")
                problems.Add("layers [" + names + "] (expected Attack at 1, Glance at 2)");
            if (Mathf.Abs(b.Animator.GetLayerWeight(2) - 1f) > 1e-4f)
                problems.Add("Glance layer weight " + b.Animator.GetLayerWeight(2) + " (expected 1)");
        }
        if (!(bool)_hasGlanceYaw.GetValue(b.Ai))
            problems.Add("CongregantAI did not resolve GlanceYaw (presence gate closed)");
        return problems;
    }

    private static Pose Sample(Body b, string state, float phase, string row)
    {
        b.Animator.Play(state, 0, phase);
        b.Animator.Update(0f);
        Check(b.Animator.GetCurrentAnimatorStateInfo(0).IsName(state) && !b.Animator.IsInTransition(0),
            row + ": the base layer did not hold " + state + " at normalized time " + phase);
        var pose = new Pose
        {
            Head = b.Head.rotation,
            HeadInRoot = Quaternion.Inverse(b.Root.transform.rotation) * b.Head.rotation,
            Neck1 = b.Neck1.localRotation,
            Neck2 = b.Neck2.localRotation,
            HeadLocal = b.Head.localRotation,
            Glance = Yaw(b),
            Positions = new Vector3[b.Fixed.Length],
            Rotations = new Quaternion[b.Fixed.Length],
        };
        for (int i = 0; i < b.Fixed.Length; i++)
        {
            pose.Positions[i] = b.Fixed[i].position;
            pose.Rotations[i] = b.Fixed[i].rotation;
        }
        return pose;
    }

    private static Pose[] SampleAll(Body b, string state, string row)
        => SamplePhases.Select(phase => Sample(b, state, phase, row)).ToArray();

    // GlanceYaw 0 adds nothing: the same base sample with the Glance layer at weight 0 and at 1.
    private static float AdditiveZero(Body b, string state, Pose[] weighted, string row)
    {
        Check(Yaw(b) == 0f, row + ": the additive-zero probe needs GlanceYaw 0, has " + Yaw(b));
        float worst = 0f;
        b.Animator.SetLayerWeight(2, 0f);
        try
        {
            for (int i = 0; i < SamplePhases.Length; i++)
            {
                Pose bare = Sample(b, state, SamplePhases[i], row);
                worst = Mathf.Max(worst, Quaternion.Angle(bare.Head, weighted[i].Head));
                worst = Mathf.Max(worst, Quaternion.Angle(bare.Neck1, weighted[i].Neck1));
                worst = Mathf.Max(worst, Quaternion.Angle(bare.Neck2, weighted[i].Neck2));
            }
        }
        finally { b.Animator.SetLayerWeight(2, 1f); }
        Check(worst <= .5f, row + ": at GlanceYaw 0 the Glance layer moves the " + state + " head/neck by "
            + worst.ToString("F3") + " deg; it must be an additive zero delta over the base pose");
        return worst;
    }

    // World yaw of the head's face direction (derived once per role from the neutral Idle sample) from
    // the neutral sample to this one, on the horizontal plane; positive turns to the character's right.
    private static float FaceYaw(Quaternion neutralHead, Quaternion head, Vector3 localFace, string row)
    {
        Vector3 from = Vector3.ProjectOnPlane(neutralHead * localFace, Vector3.up);
        Vector3 to = Vector3.ProjectOnPlane(head * localFace, Vector3.up);
        Check(from.magnitude > .3f && to.magnitude > .3f, row + ": the face direction is too close to vertical to measure a yaw");
        return Vector3.SignedAngle(from, to, Vector3.up);
    }

    private static string Expect(Body b, string row, int step, Pose[] neutral, Pose[] poses, Vector3 localFace)
    {
        float minYaw = float.MaxValue, maxYaw = float.MinValue, neck1 = float.MaxValue, neck2 = float.MaxValue;
        float worstMm = 0f, worstDeg = 0f, recover = 0f;
        string worstBone = "none";
        var reportedMm = new float[b.Reported.Length];
        var reportedDeg = new float[b.Reported.Length];
        for (int i = 0; i < poses.Length; i++)
        {
            // Mono may hold step/3 at double precision in a compare, so 1/3 matches only within float error.
            Check(Mathf.Abs(poses[i].Glance - step / (float)ContractSteps) <= TargetTolerance,
                row + ": sampled GlanceYaw " + poses[i].Glance.ToString("R") + " is not step/3 = " + (step / (float)ContractSteps).ToString("R"));
            float yaw = FaceYaw(neutral[i].Head, poses[i].Head, localFace, row);
            minYaw = Mathf.Min(minYaw, yaw);
            maxYaw = Mathf.Max(maxYaw, yaw);
            neck1 = Mathf.Min(neck1, Quaternion.Angle(neutral[i].Neck1, poses[i].Neck1));
            neck2 = Mathf.Min(neck2, Quaternion.Angle(neutral[i].Neck2, poses[i].Neck2));
            recover = Mathf.Max(recover, Quaternion.Angle(neutral[i].Head, poses[i].Head));
            recover = Mathf.Max(recover, Quaternion.Angle(neutral[i].Neck1, poses[i].Neck1));
            recover = Mathf.Max(recover, Quaternion.Angle(neutral[i].Neck2, poses[i].Neck2));
            for (int f = 0; f < b.Fixed.Length; f++)
            {
                float mm = Vector3.Distance(neutral[i].Positions[f], poses[i].Positions[f]) * 1000f;
                float deg = Quaternion.Angle(neutral[i].Rotations[f], poses[i].Rotations[f]);
                if (mm > worstMm || deg > worstDeg) worstBone = b.Fixed[f].name;
                worstMm = Mathf.Max(worstMm, mm);
                worstDeg = Mathf.Max(worstDeg, deg);
                int reported = Array.IndexOf(b.Reported, b.Fixed[f]);
                if (reported >= 0)
                {
                    reportedMm[reported] = Mathf.Max(reportedMm[reported], mm);
                    reportedDeg[reported] = Mathf.Max(reportedDeg[reported], deg);
                }
            }
        }
        string evidence = "yaw=" + minYaw.ToString("F2") + ".." + maxYaw.ToString("F2") + " deg"
            + " neck01>=" + neck1.ToString("F2") + " neck02>=" + neck2.ToString("F2")
            + " fixed<=" + worstMm.ToString("F4") + "mm/" + worstDeg.ToString("F3") + "deg ("
            + string.Join(" ", b.Reported.Select((t, i) => t.name + "=" + reportedMm[i].ToString("F4") + "mm/" + reportedDeg[i].ToString("F3") + "deg")) + ")";
        if (step == 0)
            Check(recover <= .5f, row + ": GlanceYaw 0 did not recover the neutral head/neck (" + recover.ToString("F3") + " deg)");
        else
        {
            float low = YawLow * Mathf.Abs(step) / ContractSteps, high = YawHigh * Mathf.Abs(step) / ContractSteps;
            bool right = step > 0;
            bool inBand = right ? minYaw >= low && maxYaw <= high : -maxYaw >= low && -minYaw <= high;
            Check(inBand, row + ": step " + step + " turned the head " + minYaw.ToString("F2") + ".." + maxYaw.ToString("F2")
                + " deg of world yaw; expected " + (right ? "" : "-") + low.ToString("F1") + ".." + (right ? "" : "-") + high.ToString("F1")
                + " (" + (right ? "right" : "left") + ", " + ContractYawDegrees + " deg at |GlanceYaw| 1)");
            if (Mathf.Abs(step) == ContractSteps)
                Check(neck1 >= NeckTwistMinimumDegrees && neck2 >= NeckTwistMinimumDegrees,
                    row + ": both neck twist bones must turn (" + NeckTwist01 + " " + neck1.ToString("F2") + " deg, "
                    + NeckTwist02 + " " + neck2.ToString("F2") + " deg)");
        }
        Check(worstMm <= 1f && worstDeg <= .5f, row + ": the glance moved " + worstBone + " by " + worstMm.ToString("F4") + " mm / "
            + worstDeg.ToString("F3") + " deg; root, hips, legs, spine, arms and hands must not move");
        return evidence;
    }

    // Real frames through the real CongregantAI.Update until its visual tick has eased the animator
    // GlanceYaw to step/3 and held it for two more ticks. A tick that ends short of the target moves
    // it by ExpectedEasePerSecond times the tick's own clamped delta; the tick that reaches the target
    // moves at most that; no tick moves it away from or past the target.
    private static async Task<string> Ease(Body b, int step, string row)
    {
        float target = step / (float)ContractSteps;
        float last = (float)_lastVisual.GetValue(b.Ai);
        float previous = Yaw(b), start = previous, maxChange = 0f, reachSeconds = 0f;
        int ticks = 0, reachTicks = -1, settled = 0, fullRate = 0;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (settled < 3)
        {
            Check(Time.realtimeSinceStartup < deadline, row + ": GlanceYaw " + previous.ToString("F4") + " did not reach "
                + target.ToString("F4") + " within 5 s of real frames (" + ticks + " visual ticks)");
            await NextFrame();
            b.Ai.Update();
            float now = (float)_lastVisual.GetValue(b.Ai);
            float value = Yaw(b);
            if (now == last)
            {
                Check(value == previous, row + ": the animator GlanceYaw changed outside a visual tick");
                continue;
            }
            float delta = Mathf.Clamp(now - last, .001f, .2f);
            last = now;
            ticks++;
            float field = (float)_glanceYaw.GetValue(b.Ai);
            Check(value == field, row + ": the animator GlanceYaw " + value + " is not CongregantAI._glanceYaw " + field);
            float change = Mathf.Abs(value - previous);
            float rate = ExpectedEasePerSecond * delta;
            bool reached = Mathf.Abs(value - target) <= TargetTolerance;
            if (reached)
                Check(change <= rate + RateTolerance, row + ": the visual tick that reached " + target.ToString("F4") + " moved GlanceYaw by "
                    + change.ToString("F6") + " in " + delta.ToString("F4") + " s (bound " + rate.ToString("F6") + " at " + ExpectedEasePerSecond + "/s)");
            else
            {
                Check(Mathf.Abs(change - rate) <= RateTolerance, row + ": an unsaturated visual tick moved GlanceYaw by " + change.ToString("F6")
                    + " in " + delta.ToString("F4") + " s; the intended " + ExpectedEasePerSecond + "/s moves " + rate.ToString("F6"));
                fullRate++;
            }
            Check(Mathf.Abs(target - value) <= Mathf.Abs(target - previous) + 1e-6f && (target - value) * (target - previous) >= 0f,
                row + ": GlanceYaw moved away from or past " + target.ToString("F4") + " (" + previous.ToString("F4") + " -> " + value.ToString("F4") + ")");
            maxChange = Mathf.Max(maxChange, change);
            previous = value;
            if (reachTicks < 0) reachSeconds += delta;
            if (reached)
            {
                if (reachTicks < 0) reachTicks = ticks;
                settled++;
            }
        }
        // A body's first visual tick may span the 0.2 s clamp (0.4 at 2/s), so only a change of two steps
        // or more must take more than one tick.
        if (Mathf.Abs(target - start) >= 2f / ContractSteps - 1e-4f)
            Check(reachTicks >= 2, row + ": GlanceYaw jumped " + start.ToString("F3") + " -> " + target.ToString("F3") + " in " + reachTicks + " tick; it must ease");
        return start.ToString("F3") + "->" + target.ToString("F3") + " in " + reachTicks + " ticks/" + reachSeconds.ToString("F3")
            + " s (" + fullRate + " full-rate, max tick " + maxChange.ToString("F3") + ")";
    }

    private static void SendPhase(Body b, string phase, int step, string row)
    {
        float before = Yaw(b);
        _syncPhase.Invoke(b.Ai, new object[] { PhaseOf(phase), false, 0UL, step });
        Check(Step(b) == step, row + ": SyncPhaseClientRpc(" + phase + ", step " + step + ") left _glanceStep " + Step(b));
        Check(Yaw(b) == before, row + ": the phase payload snapped GlanceYaw " + before + " -> " + Yaw(b) + "; it must ease in the visual tick");
    }

    private static void SendState(Body b, string phase, bool dead, bool drumming, int step)
        => _syncState.Invoke(b.Ai, new object[] { b.Role, PhaseOf(phase), b.Root.transform.position, b.Root.transform.position,
            b.Index, false, 0UL, dead, drumming, step });

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".congregant-glance");
        Type actorType = assembly.GetType(Namespace + "CongregantAI", true);
        Type roleType = assembly.GetType(Namespace + "CultistRole", true);
        Type stateType = assembly.GetType(Namespace + "CongregationEscalationState", true);
        Type perceptionType = assembly.GetType(Namespace + "CongregantPerception", true);
        _phaseType = assembly.GetType(Namespace + "CultistRitualPhase", true);
        string[] arguments = Environment.GetCommandLineArgs();
        int input = Array.IndexOf(arguments, "-congregantsBundlePath");
        Check(input >= 0 && input + 1 < arguments.Length, "pass -congregantsBundlePath with the authored congregant sidecar");
        var owned = new List<Object>();
        AssetBundle bundle = null;
        StartOfRound savedRound = StartOfRound.Instance;
        RoundManager savedManager = RoundManager.Instance;
        _server = false;
        _stares = 0;
        object StaticGet(string name) => Field(stateType, name).GetValue(null);
        void StaticSet(string name, object value) => Field(stateType, name).SetValue(null, value);
        try
        {
            _glanceStep = Field(actorType, "_glanceStep");
            _glanceYaw = Field(actorType, "_glanceYaw");
            _lastVisual = Field(actorType, "_lastVisualUpdateTime");
            _hasGlanceYaw = Field(actorType, "_hasGlanceYaw");
            _syncPhase = Method(actorType, "SyncPhaseClientRpc", typeof(int), typeof(bool), typeof(ulong), typeof(int));
            _syncState = Method(actorType, "SyncStateClientRpc", typeof(int), typeof(int), typeof(Vector3), typeof(Vector3), typeof(int),
                typeof(bool), typeof(ulong), typeof(bool), typeof(bool), typeof(int));
            MethodInfo setGlanceServer = Method(actorType, "SetGlanceServer", typeof(PlayerControllerB), typeof(int));
            float runtimeEase = (float)Field(perceptionType, "GlanceEasePerSecond").GetRawConstantValue();
            int steps = (int)Field(perceptionType, "GlanceSteps").GetRawConstantValue();
            float authored = (float)Field(perceptionType, "GlanceAuthoredYawDegrees").GetRawConstantValue();
            Check(steps == ContractSteps && authored == ContractYawDegrees && runtimeEase == ExpectedEasePerSecond,
                "CongregantPerception GlanceSteps=" + steps + " GlanceAuthoredYawDegrees=" + authored + " GlanceEasePerSecond=" + runtimeEase
                + " (contract: " + ContractSteps + " steps, " + ContractYawDegrees + " deg, " + ExpectedEasePerSecond + "/s)");

            harmony.Patch(Method(actorType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(CongregantGlanceChecks), nameof(Server)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "Update"), prefix: new HarmonyMethod(typeof(CongregantGlanceChecks), nameof(Skip)));
            harmony.Patch(Method(stateType, "BeginDetectedStare", typeof(PlayerControllerB)),
                postfix: new HarmonyMethod(typeof(CongregantGlanceChecks), nameof(CountStare)));
            foreach (string tag in new[] { "Enemy", "DoNotSet" })
                if (!UnityEditorInternal.InternalEditorUtility.tags.Contains(tag)) UnityEditorInternal.InternalEditorUtility.AddTag(tag);

            string path = arguments[input + 1];
            bundle = AssetBundle.LoadFromFile(path);
            Check(bundle != null, "the congregant sidecar must load from " + path);
            var prefabs = new Dictionary<string, GameObject>();
            var controllers = new Dictionary<string, RuntimeAnimatorController>();
            foreach (string role in Roles)
            {
                string lower = role.ToLowerInvariant();
                prefabs[role] = bundle.LoadAsset<GameObject>("cultist" + lower + ".prefab");
                controllers[role] = bundle.LoadAsset<RuntimeAnimatorController>("cultist" + lower + ".controller");
                Check(prefabs[role] != null && controllers[role] != null, "the sidecar must carry cultist" + lower + ".prefab and cultist" + lower + ".controller");
            }

            // 1. Host alarm gate through the real HitEnemy. It needs no glance asset, so it runs before
            // the contract: the client copy of a hit raises nothing; the server's raises the one stare at
            // the hitter and clears the server's glance step; a second hit raises nothing more.
            PlayerControllerB hitter;
            {
                string row = "#1702 S10b host alarm";
                var roundHost = new GameObject("GlanceStartOfRound");
                roundHost.SetActive(false);
                owned.Add(roundHost);
                var round = roundHost.AddComponent<FixtureRound>();
                var managerHost = new GameObject("GlanceRoundManager");
                managerHost.SetActive(false);
                owned.Add(managerHost);
                var manager = managerHost.AddComponent<FixtureRoundManager>();
                Singleton(typeof(StartOfRound), round);
                Singleton(typeof(RoundManager), manager);
                PropertyInfo isServer = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
                Check(isServer != null && isServer.CanWrite, row + ": NetworkBehaviour.IsServer has no setter, so RoundManager.IsServer (CES.IsServer) cannot be seeded; the host assertion is unproven");
                void Authority(bool value)
                {
                    _server = value;
                    isServer.SetValue(manager, value);
                    Check(manager.IsServer == value, row + ": the fixture RoundManager.IsServer did not take " + value);
                }
                PlayerControllerB Player(string name, ulong id, Vector3 at)
                {
                    var go = new GameObject(name);
                    go.SetActive(false);
                    owned.Add(go);
                    go.transform.position = at;
                    var player = go.AddComponent<FixturePlayer>();
                    player.isPlayerControlled = true;
                    player.isPlayerDead = false;
                    player.isInsideFactory = false;
                    player.isInHangarShipRoom = false;
                    player.inAnimationWithEnemy = null;
                    player.playerClientId = id;
                    player.actualClientId = id;
                    player.playerUsername = name;
                    return player;
                }

                Body host = Spawn(prefabs["Red"], controllers["Red"], actorType, roleType, "Red", 0, new Vector3(0f, 0f, 730f), 40f, owned, "GlanceHostRed");
                Vector3 origin = host.Root.transform.position;
                hitter = Player("GlanceHitter", 1UL, origin + host.Root.transform.forward * 3f);
                PlayerControllerB second = Player("GlanceSecondHitter", 2UL, origin + host.Root.transform.right * 4f);
                round.allPlayerScripts = new[] { hitter, second };

                Method(stateType, "ResetRunState", typeof(bool)).Invoke(null, new object[] { false });
                object idle = Enum.Parse(_phaseType, "Phase1Idle");
                StaticSet("_active", true);
                StaticSet("_complete", false);
                StaticSet("_ruined", false);
                StaticSet("_ceremonyStarted", true);
                StaticSet("_detectionTriggered", false);
                StaticSet("_phase", idle);
                StaticSet("_pausedRitualPhase", idle);
                StaticSet("_ritualPoint", origin);
                ((IList)StaticGet("Cultists")).Add(host.Ai);
                Set(host.Ai, "_initialized", true);
                Set(host.Ai, "_phase", idle);
                Set(host.Ai, "_ritualPoint", origin);
                Set(host.Ai, "_ritualSpot", origin);
                host.Ai.enemyHP = 5;
                _stares = 0;

                Authority(true);
                setGlanceServer.Invoke(host.Ai, new object[] { hitter, 2 });
                Check(Step(host) == 2, row + ": SetGlanceServer(hitter, 2) on a Phase1Idle body left step " + Step(host));

                Authority(false);
                host.Ai.HitEnemy(1, hitter, false, -1);
                Check(_stares == 0 && !(bool)StaticGet("_detectionTriggered") && StaticGet("_phase").Equals(idle)
                    && Get(host.Ai, "_phase").Equals(idle) && Get(host.Ai, "_lastHitterServer") == null && host.Ai.enemyHP == 4,
                    row + ": a hit on a non-authority peer must not alarm (stares " + _stares + ", latched " + StaticGet("_detectionTriggered")
                    + ", CES " + StaticGet("_phase") + ", actor " + Get(host.Ai, "_phase") + ", hp " + host.Ai.enemyHP + ")");

                Authority(true);
                host.Ai.HitEnemy(1, hitter, false, -1);
                object stare = Enum.Parse(_phaseType, "Stare");
                Check(_stares == 1 && (bool)StaticGet("_detectionTriggered"), row + ": a non-lethal server hit must raise exactly one alarm (stares "
                    + _stares + ", latched " + StaticGet("_detectionTriggered") + ")");
                Check(StaticGet("_phase").Equals(stare) && StaticGet("_pausedRitualPhase").Equals(idle),
                    row + ": the alarm must stare from Phase1Idle (CES " + StaticGet("_phase") + ", paused " + StaticGet("_pausedRitualPhase") + ")");
                Check(ReferenceEquals(StaticGet("_detectedPlayer"), hitter) && (ulong)StaticGet("_detectedClientId") == 1UL,
                    row + ": the stare must target the hitter (detected " + (StaticGet("_detectedPlayer") as PlayerControllerB)?.playerUsername + ")");
                Check(Get(host.Ai, "_phase").Equals(stare) && ReferenceEquals(Get(host.Ai, "_targetPlayer"), hitter),
                    row + ": the congregant must stare at the hitter (actor " + Get(host.Ai, "_phase") + ")");
                Check(ReferenceEquals(Get(host.Ai, "_lastHitterServer"), hitter) && host.Ai.enemyHP == 3 && !host.Ai.isEnemyDead,
                    row + ": the server must record the hitter on a non-lethal hit (hp " + host.Ai.enemyHP + ")");
                Check(Step(host) == 0, row + ": the stare must clear the server's glance step (" + Step(host) + ")");
                float stareEnd = (float)StaticGet("_stareEndTime");

                host.Ai.HitEnemy(1, second, false, -1);
                Check(_stares == 1 && ReferenceEquals(StaticGet("_detectedPlayer"), hitter) && (float)StaticGet("_stareEndTime") == stareEnd
                    && StaticGet("_phase").Equals(stare), row + ": a second hit must not alarm again (stares " + _stares + ", detected "
                    + (StaticGet("_detectedPlayer") as PlayerControllerB)?.playerUsername + ")");
                Check(ReferenceEquals(Get(host.Ai, "_lastHitterServer"), second) && host.Ai.enemyHP == 2 && !host.Ai.isEnemyDead,
                    row + ": the second hit is still recorded and non-lethal (hp " + host.Ai.enemyHP + ")");
                Debug.Log("PASS Glance host alarm: client-copy HitEnemy raised nothing (hp 5->4, no latch, Phase1Idle); server HitEnemy by GlanceHitter "
                    + "raised one stare at GlanceHitter from Phase1Idle (CES and actor Stare, server glance step 2->0, hp 3); a second server hit by "
                    + "GlanceSecondHitter raised nothing (stares 1, target and stare end unchanged, hp 2)");
                Authority(false);
                Method(stateType, "ResetRunState", typeof(bool)).Invoke(null, new object[] { false });
            }

            // 2. The controller contract on every role, all failures in one message.
            var peers = new Dictionary<string, Body>();
            var problems = new List<string>();
            for (int r = 0; r < Roles.Length; r++)
            {
                string role = Roles[r];
                Body body = Spawn(prefabs[role], controllers[role], actorType, roleType, role, r, new Vector3(r * 6f, 0f, 700f), 40f, owned, "GlancePeer" + role);
                peers[role] = body;
                List<string> found = ContractProblems(body);
                if (found.Count > 0) problems.Add("cultist" + role.ToLowerInvariant() + ": " + string.Join("; ", found));
            }
            if (problems.Count > 0)
            {
                string failure = "the sidecar " + path + " does not carry the S10b glance contract (VisualRevision " + ContractRevision
                    + ", Float GlanceYaw, additive Glance layer at index 2, weight 1): " + string.Join(" | ", problems);
                Debug.LogError("FAIL Glance contract: " + failure);
                Check(false, failure);
            }
            Debug.Log("PASS Glance contract: three roles carry VisualRevision " + ContractRevision + ", Float GlanceYaw 0, layers [Base Layer, Attack, Glance] with Glance weight 1; "
                + "CongregantAI resolved GlanceYaw; ease " + ExpectedEasePerSecond + "/s, " + ContractSteps + " steps, " + ContractYawDegrees + " deg");

            // 3. Peer receipt (not the server): the phase payload eases the glance and the authored
            // layer turns only the neck and head, in Idle and in the prayer or drum pose.
            _server = false;
            var idlePoses = new Dictionary<string, Dictionary<int, Pose[]>>();
            var faces = new Dictionary<string, Vector3>();
            foreach (string role in Roles)
            {
                Body a = peers[role];
                string row = "#1702 S10b peer " + role + "/Idle";
                SendState(a, "Phase1Idle", false, false, 0);
                Check(!a.Animator.GetBool("Praying") && !a.Animator.GetBool("Drumming"), row + ": a Phase1Idle body neither prays nor drums");
                await Ease(a, 0, row + " join");
                Pose[] neutral = SampleAll(a, "Idle", row);
                float additive = AdditiveZero(a, "Idle", neutral, row);
                Vector3 forward = Vector3.ProjectOnPlane(a.Root.transform.forward, Vector3.up).normalized;
                Vector3 face = Quaternion.Inverse(neutral[0].Head) * forward;
                faces[role] = face;
                var poses = new Dictionary<int, Pose[]>();
                var evidence = new List<string>();
                foreach (int step in new[] { 3, -3, 1, 0 })
                {
                    string stepRow = row + " step " + step;
                    SendPhase(a, "Phase1Idle", step, stepRow);
                    string ease = await Ease(a, step, stepRow);
                    Pose[] sampled = SampleAll(a, "Idle", stepRow);
                    evidence.Add("step " + step + ": " + ease + ", " + Expect(a, stepRow, step, neutral, sampled, face));
                    poses[step] = sampled;
                }
                idlePoses[role] = poses;
                Debug.Log("PASS Glance peer " + role + "/Idle (SyncPhaseClientRpc +3/-3/+1/0, additive zero " + additive.ToString("F3") + " deg): "
                    + string.Join("; ", evidence));

                bool drum = role == "Black";
                string phase = role == "Red" ? "Phase2RedPray" : "Phase3AllPray";
                string state = drum ? "Drumming" : "PrayLoop";
                string poseRow = "#1702 S10b peer " + role + "/" + state;
                if (drum) SendState(a, phase, false, true, 0);
                else SendPhase(a, phase, 0, poseRow);
                Check(a.Animator.GetBool("Praying") == !drum && a.Animator.GetBool("Drumming") == drum,
                    poseRow + ": " + phase + (drum ? " with the drum" : "") + " must select " + state + " (Praying="
                    + a.Animator.GetBool("Praying") + ", Drumming=" + a.Animator.GetBool("Drumming") + ")");
                await Ease(a, 0, poseRow + " enter");
                Pose[] held = SampleAll(a, state, poseRow);
                float heldAdditive = AdditiveZero(a, state, held, poseRow);
                var heldEvidence = new List<string>();
                foreach (int step in new[] { 3, -3, 0 })
                {
                    string stepRow = poseRow + " step " + step;
                    SendPhase(a, phase, step, stepRow);
                    Check(a.Animator.GetBool("Praying") == !drum && a.Animator.GetBool("Drumming") == drum, stepRow + ": the glance changed the prayer/drum selection");
                    string ease = await Ease(a, step, stepRow);
                    heldEvidence.Add("step " + step + ": " + ease + ", " + Expect(a, stepRow, step, held, SampleAll(a, state, stepRow), face));
                }
                Debug.Log("PASS Glance peer " + role + "/" + state + " (" + phase + (drum ? ", drumming" : "") + ", additive zero "
                    + heldAdditive.ToString("F3") + " deg; hands held): " + string.Join("; ", heldEvidence));
            }

            // 4. Late join: a fresh body's first full-state payload carries the step; it eases to the
            // same pose the phase payload gave. Then the replicated death snaps the glance to 0.
            for (int r = 0; r < Roles.Length; r++)
            {
                string role = Roles[r];
                int step = role == "Red" ? 3 : role == "Black" ? -3 : 1;
                string row = "#1702 S10b late-join " + role;
                Body late = Spawn(prefabs[role], controllers[role], actorType, roleType, role, r, new Vector3(r * 6f, 0f, 712f), 40f, owned, "GlanceLate" + role);
                SendState(late, "Phase1Idle", false, false, step);
                Check(Step(late) == step && Yaw(late) == 0f, row + ": SyncStateClientRpc(step " + step + ") must set the step and leave GlanceYaw to ease (step "
                    + Step(late) + ", GlanceYaw " + Yaw(late) + ")");
                string ease = await Ease(late, step, row);
                Pose[] joined = SampleAll(late, "Idle", row);
                Pose[] phased = idlePoses[role][step];
                float worst = 0f;
                for (int i = 0; i < joined.Length; i++)
                {
                    worst = Mathf.Max(worst, Quaternion.Angle(joined[i].HeadInRoot, phased[i].HeadInRoot));
                    worst = Mathf.Max(worst, Quaternion.Angle(joined[i].Neck1, phased[i].Neck1));
                    worst = Mathf.Max(worst, Quaternion.Angle(joined[i].Neck2, phased[i].Neck2));
                    Check(joined[i].Glance == phased[i].Glance, row + ": late-join GlanceYaw " + joined[i].Glance + " differs from the phase payload's " + phased[i].Glance);
                }
                Check(worst <= .5f, row + ": the full-state step " + step + " pose differs from the phase payload's by " + worst.ToString("F3") + " deg");

                SendState(late, "Phase1Idle", true, false, step);
                Check(late.Ai.isEnemyDead, row + ": the dead=true full state must kill the late joiner's body");
                Check(Yaw(late) == 0f && (float)_glanceYaw.GetValue(late.Ai) == 0f && Step(late) == 0,
                    row + ": a replicated death must snap GlanceYaw to 0 at once (animator " + Yaw(late) + ", eased "
                    + _glanceYaw.GetValue(late.Ai) + ", step " + Step(late) + ")");
                _syncPhase.Invoke(late.Ai, new object[] { PhaseOf("Phase1Idle"), false, 0UL, step });
                Check(Step(late) == 0, row + ": a phase payload after death must not restore a glance step (" + Step(late) + ")");
                string dead = await Ease(late, 0, row + " dead");
                Debug.Log("PASS Glance late-join " + role + ": full state step " + step + " " + ease + ", pose = phase payload within "
                    + worst.ToString("F3") + " deg; replicated death snapped GlanceYaw to 0 and held (" + dead + ")");
            }

            // 5. The host eases its own animator from the step it chose (SetGlanceServer): a changed
            // non-zero step waits out the resend interval, a clear to 0 is taken at once, and the host's
            // +3 pose is the peers' +3 pose.
            {
                string row = "#1702 S10b host ease";
                Body host = Spawn(prefabs["White"], controllers["White"], actorType, roleType, "White", 2, new Vector3(0f, 0f, 740f), 40f, owned, "GlanceHostWhite");
                Set(host.Ai, "_initialized", true);
                Set(host.Ai, "_phase", Enum.Parse(_phaseType, "Phase1Idle"));
                _server = true;
                setGlanceServer.Invoke(host.Ai, new object[] { hitter, 3 });
                setGlanceServer.Invoke(host.Ai, new object[] { hitter, -3 });
                Check(Step(host) == 3, row + ": a second non-zero step inside the resend interval must wait (step " + Step(host) + ")");
                string up = await Ease(host, 3, row + " step 3");
                Pose[] turned = SampleAll(host, "Idle", row);
                Pose[] peer = idlePoses["White"][3];
                float worst = 0f;
                for (int i = 0; i < turned.Length; i++)
                    worst = Mathf.Max(worst, Quaternion.Angle(turned[i].HeadInRoot, peer[i].HeadInRoot));
                Check(worst <= .5f, row + ": the host's step 3 head differs from the peer's by " + worst.ToString("F3") + " deg");
                setGlanceServer.Invoke(host.Ai, new object[] { hitter, 0 });
                Check(Step(host) == 0, row + ": a clear to 0 must be taken at once (step " + Step(host) + ")");
                string down = await Ease(host, 0, row + " clear");
                _server = false;
                Debug.Log("PASS Glance host ease: SetGlanceServer 3 then -3 inside 0.6 s kept 3; host GlanceYaw " + up + ", head = peer step 3 pose within "
                    + worst.ToString("F3") + " deg; clear to 0 at once, " + down);
            }

            Debug.Log("PASS Congregant glance (#1702 S10b): host-only damage alarm latches once; contract on three roles; peer phase payload eases GlanceYaw "
                + "to step/3 at " + ExpectedEasePerSecond + "/s (every unsaturated tick at the full rate) and turns only neck/head in Idle, PrayLoop and Drumming; late-join full state matches; "
                + "replicated death snaps to 0; the host eases the same pose. Debug RPC bodies invoked directly: no NGO serialization/delivery, no connected peer.");
        }
        finally
        {
            _server = false;
            try { Method(stateType, "ResetRunState", typeof(bool)).Invoke(null, new object[] { false }); }
            catch (Exception e) { Debug.LogWarning("Congregant glance cleanup: ResetRunState failed: " + e); }
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
            if (bundle != null) bundle.Unload(true);
            harmony.UnpatchSelf();
        }
    }
}
