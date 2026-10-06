using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEditor.Animations;
using UnityEngine;

// #874 S5.2 (#873). What a traversing member actually presents, measured on the shipped controllers.
//
// The defect this fixture reproduces: BlacksiteSoldierAI.Equipment.cs selected the climb clip with
// `_climbingPose ? (_ropeDirection.Value == 1 ? <the frozen descent pose> : "BatonRope")`. _ropeDirection is 0
// whenever the member is not on the ship cable, so no rope and rope ascent shared one branch and
// every ladder in the game - the world ladder and the ship ladder - played the rope-ascend clip on
// a baton user. The rifle side probed HasParameter("Climbing"), a parameter the equipment build
// declares without authoring any state, so the probe was a false positive on exactly the loadout
// with no ladder clip.
//
// Everything below runs the compiled UpdateEquipmentPresentation and UpdateAnimation against the
// actual bundled BlacksiteBatonRuntime and BlacksiteInsurgentRuntime controllers bound to the
// actual contracts soldier prefab. The pinned hashes are Animator.StringToHash, i.e. CRC-32 of the
// state name, so a rename is caught here rather than in a log.
//
// Honest limits, all deliberate:
//  - An -executeMethod run is one synchronous frame, so the animator is stepped by hand.
//  - Host and client are the same actor with IsServerAuthority patched either way. Real replication
//    timing is a live acceptance check; what the fixture proves is that the writers read only
//    _poseFlags and the replicated traversal kind, never a server-only field.
//  - The shipped rifle controller must carry the ladder states both loadouts play (#1283 S3b: the baton sidecar
//    authors none); authored sidecar variants test the stale-sidecar fallback.
public static class BlacksiteLadderPresentationChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Dt = 1f / 60f;

    // Pinned so a state rename is a failed assertion rather than a silent miss.
    private const int BatonRopeHash = -37504892;
    private const int StandingPatrolHash = 1608566841;
    // #991: the two jump states, pinned the same way. CRC-32 of the state name.
    private const int BatonJumpHash = -345085531;
    private const int BatonJumpRunningHash = -41411139;
    // #1283 S3a: the rifle controller's own layer-0 jump, which a rifle member plays with no swap.
    private static readonly int RifleJumpHash = Animator.StringToHash("Jump");
    // #1283 S3a A7: the baton hit reaction state, pinned by name the same way.
    private static readonly int BatonHitHash = Animator.StringToHash("BatonHit");

    private const byte ClimbingPoseFlag = 1 << 6;
    private const byte JumpingPoseFlag = 1 << 7;

    private const byte KindNone = 0, KindRopeDescend = 1, KindRopeAscend = 2, KindLadderUp = 3, KindLadderDown = 4;
    // #991: the two off-mesh-link kinds, replicated in the same byte as every kind above them.
    private const byte KindJump = 6, KindJumpRunning = 7;

    private static readonly List<GameObject> Owned = new List<GameObject>();
    private static readonly List<string> Failures = new List<string>();
    private static readonly List<string> Findings = new List<string>();
    private static readonly List<string> Lines = new List<string>();
    private static readonly List<UnityEngine.Object> OwnedAssets = new List<UnityEngine.Object>();

    private static bool server = true;
    private static double clock = 9000d;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static void Check(bool ok, string why) { if (!ok) Failures.Add(why); }
    private static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private sealed class Actor
    {
        internal GameObject Root;
        internal EnemyAI Soldier;
        internal Animator Animator;
        internal string Label;
    }

    private static void VerifyAuthoredRate(Actor actor,string prefix)
    {
        var animator=actor.Animator;
        foreach(var spec in new[]{("LadderClimb",1f),("LadderDescend",-1f)})
        {
            animator.Rebind();animator.speed=1f;
            foreach(float rate in new[]{.5f,1f})
            {
                animator.SetFloat("ClimbRate",rate);
                animator.Play(prefix+spec.Item1,0,.5f);animator.Update(0);
                var state=animator.GetCurrentAnimatorStateInfo(0);
                Check(state.shortNameHash==Animator.StringToHash(prefix+spec.Item1)
                    &&Mathf.Abs(state.speed-spec.Item2)<.001f&&Mathf.Abs(state.speedMultiplier-rate)<.001f,
                    actor.Label+" "+spec.Item1+" keeps authored direction and responds to ClimbRate="+rate);
            }
        }
        animator.Rebind();animator.Update(0);
    }
    private static MethodInfo _equipment, _animation, _guardRope, _alignRope;
    private static FieldInfo _traversalKindField;

    // Degrading reflection: on an unchanged tree there is no traversal kind at all, so the fixture
    // writes what the unchanged tree does have (the climbing pose and the rope direction) and the
    // matrix assertion below reports the behaviour rather than a missing-member exception.
    private static void SetKind(Actor actor, byte kind)
    {
        if (_traversalKindField != null)
            AccessTools.Field(_traversalKindField.FieldType, "m_InternalValue")
                .SetValue(_traversalKindField.GetValue(actor.Soldier), kind);
        var rope = Get(actor.Soldier, "_ropeDirection");
        byte ropeDirection = kind == KindRopeDescend ? (byte)1 : kind == KindRopeAscend ? (byte)2 : (byte)0;
        AccessTools.Field(rope.GetType(), "m_InternalValue").SetValue(rope, ropeDirection);
        bool climbing = kind == KindRopeDescend || kind == KindRopeAscend || kind == KindLadderUp || kind == KindLadderDown;
        SetLadderPhase(actor, kind == KindLadderUp || kind == KindLadderDown ? "Approaching" : "None");
        Set(actor.Soldier, "_climbingPose", climbing);
        // #991: a jump is not a climb. Its own replicated bit and its own field, written here the
        // way the host's UpdatePoseFlagsServer and UpdateAnimation write them.
        bool jumping = kind == KindJump || kind == KindJumpRunning;
        var jumpField = AccessTools.Field(actor.Soldier.GetType(), "_jumpingPose");
        jumpField?.SetValue(actor.Soldier, jumping);
        var flags = Get(actor.Soldier, "_poseFlags");
        byte held = (byte)Prop(flags, "Value");
        held = (byte)(climbing ? held | ClimbingPoseFlag : held & ~ClimbingPoseFlag);
        held = (byte)(jumping ? held | JumpingPoseFlag : held & ~JumpingPoseFlag);
        AccessTools.Field(flags.GetType(), "m_InternalValue").SetValue(flags, held);
    }

    private static void SetLadderPhase(Actor actor, string phase)
    {
        var field = AccessTools.Field(actor.Soldier.GetType(), "_ladderPhase");
        if (field == null) return; // The baseline then fails on its observed clock-driven pose.
        var phaseType = actor.Soldier.GetType().Assembly.GetType(Ns + "BlacksiteLadderPhase", true);
        Set(field.GetValue(actor.Soldier), "m_InternalValue", Convert.ToByte(Enum.Parse(phaseType, phase)));
    }

    private static int StepBaton(Actor actor, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _equipment.Invoke(actor.Soldier, null);
            actor.Animator.Update(Dt);
        }
        return actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
    }

    private static int StepRifle(Actor actor, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _animation.Invoke(actor.Soldier, null);
            actor.Animator.Update(Dt);
        }
        return actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
    }

    // Production order (UpdateAnimation, then UpdateEquipmentPresentation). #1283 S3b: a baton member on a ladder wears
    // the rifle pair, whose Climbing bool UpdateAnimation writes; without it LadderClimb leaves by its `IfNot Climbing` exit.
    private static int StepPresent(Actor actor, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _animation.Invoke(actor.Soldier, null);
            _equipment.Invoke(actor.Soldier, null);
            actor.Animator.Update(Dt);
        }
        return actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
    }

    // #1283 S4: the step over the top (Dismounting) stays on the ladder - LadderTopOut where the controller
    // authors it, else the rise state frozen at ClimbRate 0 - and never snaps to StandingPatrol mid-step.
    // A descent's step-off at the foot never tops out: it holds the descend state even beside a LadderTopOut.
    private static void CheckDismountHold(Actor actor, byte kind, int state, int rise, bool ladderStatePresent, string what)
    {
        if (!ladderStatePresent)
        {
            Check(state == StandingPatrolHash, what + ": with no ladder state the dismount keeps the StandingPatrol substitute, saw " + state);
            return;
        }
        int topOut = Animator.StringToHash("LadderTopOut");
        if (kind != KindLadderDown && actor.Animator.HasState(0, topOut))
        {
            Check(state == topOut, what + ": dismounting plays the authored LadderTopOut (" + topOut + "), saw " + state);
            return;
        }
        Check(state == rise, what + ": dismounting holds the rise state " + rise + " instead of snapping to StandingPatrol, saw " + state);
        if (actor.Animator.parameters.Any(p => p.name == "ClimbRate"))
            Check(actor.Animator.GetFloat("ClimbRate") == 0f,
                what + ": the held rise state is frozen while dismounting (ClimbRate 0), saw " + F(actor.Animator.GetFloat("ClimbRate")));
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var args = Environment.GetCommandLineArgs();
        int c = Array.IndexOf(args, "-contractsBundlePath"), e = Array.IndexOf(args, "-equipmentBundlePath");
        if (c < 0 || e < 0) { Debug.LogWarning("UNRESOLVED ladder presentation: pass contracts and equipment bundles"); return; }

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        _equipment = AccessTools.Method(soldierType, "UpdateEquipmentPresentation");
        _animation = AccessTools.Method(soldierType, "UpdateAnimation");
        _guardRope = AccessTools.Method(soldierType, "ApplyGuardTraversalAnimation");
        _alignRope = AccessTools.Method(soldierType, "AlignRopeHands");
        _traversalKindField = AccessTools.Field(soldierType, "_traversalKind");

        var harmony = new Harmony(parent.Id + ".ladderpresentation");
        AssetBundle contracts = null, equipment = null;
        bool ownsContracts = false, ownsEquipment = false;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        Failures.Clear(); Findings.Clear(); Lines.Clear(); Owned.Clear(); OwnedAssets.Clear();
        server = true;
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var m = AccessTools.Method(typeof(GameNetcodeStuff.PlayerControllerB), lifecycle); if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Server)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            harmony.Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(diagnosticsType, "Log"), prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(CaptureLog)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteLadderPresentationChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("LadderRoundManager"); Owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("LadderStartOfRound"); Owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }

            const string prefabPath = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var openContracts = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(prefabPath));
            var openEquipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime") != null);
            contracts = openContracts ?? AssetBundle.LoadFromFile(args[c + 1]);
            equipment = openEquipment ?? AssetBundle.LoadFromFile(args[e + 1]);
            ownsContracts = openContracts == null; ownsEquipment = openEquipment == null;
            Check(contracts != null && equipment != null, "the ladder presentation fixture loads the actual contracts and equipment bundles");
            if (contracts == null || equipment == null) throw new Exception(string.Join(" | ", Failures));
            var prefab = contracts.LoadAsset<GameObject>(prefabPath);
            Check(prefab != null, "the ladder presentation fixture loads the actual soldier visual prefab");
            if (prefab == null) throw new Exception(string.Join(" | ", Failures));

            var batonController = equipment.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime");
            var batonAvatar = equipment.LoadAsset<Avatar>("BlacksiteBatonAvatar");
            Check(batonController != null && batonAvatar != null, "the actual baton controller and avatar are in the equipment bundle");


            // ---- 1: what the two shipped controllers can actually play. --------------------------
            var probeRoot = new GameObject("LadderStateProbe"); Owned.Add(probeRoot);
            var probe = probeRoot.AddComponent<Animator>();
            bool BundleHasState(RuntimeAnimatorController controller, string state)
            {
                probe.runtimeAnimatorController = controller;
                probe.Rebind();
                return probe.HasState(0, Animator.StringToHash(state));
            }
            var riflePrefab = UnityEngine.Object.Instantiate(prefab); Owned.Add(riflePrefab);
            foreach (var behaviour in riflePrefab.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
            var rifleAnimator = riflePrefab.GetComponentInChildren<Animator>(true);
            var rifleController = rifleAnimator.runtimeAnimatorController;
            var rifleAvatar = rifleAnimator.avatar;
            Check(rifleController != null && rifleAvatar != null && rifleAvatar.isHuman,
                "the actual rifle controller and humanoid avatar come off the shipped soldier prefab");

            bool batonJump = batonController != null && BundleHasState(batonController, "BatonJump");
            bool batonJumpRunning = batonController != null && BundleHasState(batonController, "BatonJumpRunning");
            bool rifleLadder = rifleController != null && BundleHasState(rifleController, "LadderClimb");
            Debug.Log("S52_CAPABILITY baton=" + (batonController != null ? batonController.name : "null")
                + " BatonRope=" + (batonController != null && BundleHasState(batonController, "BatonRope"))
                + " | rifle=" + (rifleController != null ? rifleController.name : "null")
                + " LadderClimb=" + rifleLadder + " LadderMount=" + (rifleController != null && BundleHasState(rifleController, "LadderMount"))
                + " LadderDescend=" + (rifleController != null && BundleHasState(rifleController, "LadderDescend"))
                + " LadderTopOut=" + (rifleController != null && BundleHasState(rifleController, "LadderTopOut"))
                + " | BatonJump=" + batonJump + " BatonJumpRunning=" + batonJumpRunning);
            // #991: the two jump states ship in the same sidecar. A bundle without them is stale,
            // and the runtime then slides the member across the arc in its locomotion clip, which
            // is what the matrix below proves on the "no jump" authored variant.
            Check(batonJump && batonJumpRunning,
                "the shipped equipment sidecar carries BatonJump and BatonJumpRunning (#991); a bundle without them is stale"
                + " (standing=" + batonJump + ", running=" + batonJumpRunning + ")");
            Check(rifleLadder && BundleHasState(rifleController,"LadderMount") && BundleHasState(rifleController,"LadderDescend"),
                "shipped rifle controller must carry all three ladder states (#1055)");
            Findings.Add("rifle jumps play the rifle controller's own Jump with no controller/avatar swap (#1283 S3a); ropes use the maintained equipment pair and return to the rifle pair");

            // ---- 2: the baton matrix on the shipped controller. ----------------------------------
            AccessTools.Field(assetsType, "_attempted").SetValue(null, true);
            AccessTools.Field(assetsType, "_bundle").SetValue(null, equipment);
            var cache = (System.Collections.IDictionary)AccessTools.Field(assetsType, "Assets").GetValue(null);
            cache.Clear();

            var shippedBaton = Build(soldierType, rigType, prefab, 1, "baton shipped");
            RunBatonMatrix(shippedBaton, batonJump, batonJumpRunning);
            RunBatonHitOnLadder(shippedBaton);
            RunBatonHitOnShortHop(shippedBaton);
            // ---- 2b: #1283 S3b D1. A baton member climbs the ship and a world ladder on the rifle pair. ----
            RunBatonRifleLadder(assembly, soldierType, rigType, prefab, rifleController, rifleAvatar, world: false);
            RunBatonRifleLadder(assembly, soldierType, rigType, prefab, rifleController, rifleAvatar, world: true);

            // ---- 3: the same matrix on authored sidecars. ------------------------------------------
            // Fixture variants built from a shipped clip exercise the sidecar's jump capability fallbacks; no
            // sidecar carries a ladder state (#1283 S3b), so each variant still climbs on the rifle pair.
            var bundledClips = batonController != null ? batonController.animationClips : new AnimationClip[0];
            Debug.Log("S52_CLIPS " + string.Join(",", bundledClips.Select(x => x.name + "=" + F(x.length)).ToArray()));
            var plainClip = bundledClips.FirstOrDefault(x => x.name == "BS_RopeClimb");
            Check(plainClip != null, "the fixture finds a real clip (BS_RopeClimb) in the equipment bundle to author a sidecar controller with, saw "
                + string.Join(",", bundledClips.Select(x => x.name).ToArray()));
            if (plainClip != null)
            {
                var visual = equipment.LoadAsset<GameObject>("BlacksiteBaton_Visual");
                var holster = equipment.LoadAsset<GameObject>("BlacksiteBaton_Holster");
                string[] plain = { "StandingPatrol", "BatonReady", "BatonDraw", "BatonStow", "BatonAttack0", "BatonAttack1",
                                   "BatonAttack2", "BatonRope", "BatonDead", "BatonHit" };
                // #991: one variant carrying both jump states, one carrying the standing jump only, so the documented
                // "play the standing clip rather than nothing" path is measured, and a stale sidecar with neither.
                foreach (string variant in new[] { "stale", "jump both", "jump standing only" })
                {
                    var jump = variant == "jump both" ? new[] { "BatonJump", "BatonJumpRunning" }
                        : variant == "jump standing only" ? new[] { "BatonJump" }
                        : new string[0];
                    var authored = Authored("FixtureBaton" + variant.Replace(" ", string.Empty) + "Runtime", plain, plainClip, jump);
                    cache.Clear();
                    cache["BlacksiteBatonRuntime"] = authored;
                    cache["BlacksiteBatonAvatar"] = batonAvatar;
                    cache["BlacksiteBaton_Visual"] = visual;
                    cache["BlacksiteBaton_Holster"] = holster;
                    var authoredBaton = Build(soldierType, rigType, prefab, 1, "baton authored " + variant);
                    RunBatonMatrix(authoredBaton, jump.Length > 0, jump.Length > 1);
                }
                cache.Clear();
            }

            // ---- 4: the rifle path on the shipped contracts controller. --------------------------
            var shippedRifle = Build(soldierType, rigType, prefab, 0, "rifle shipped");
            VerifyAuthoredRate(shippedRifle,"");
            RunRifleMatrix(shippedRifle, rifleLadder);
            RunSharedJumpPlayback(shippedBaton, shippedRifle, batonController);
            RunJumpTiming(assembly, prefab, shippedBaton, shippedRifle, batonController, batonAvatar);
            RunRifleJumpTiming(assembly, prefab, shippedRifle);
            RunRopeRate(assembly, shippedBaton, shippedRifle, batonController);
            RunNoFallPresentation(soldierType, shippedRifle, rifleController);

            // ---- 5: the rope writers never engage for a ladder kind. -----------------------------
            foreach (byte kind in new byte[] { KindLadderUp, KindLadderDown })
            {
                SetKind(shippedRifle, kind);
                _equipment.Invoke(shippedRifle.Soldier, null);
                _guardRope.Invoke(shippedRifle.Soldier, null);
                _alignRope.Invoke(shippedRifle.Soldier, null);
                Check(!(bool)Get(shippedRifle.Soldier, "_guardTraversalActive"),
                    "ApplyGuardTraversalAnimation must not bind the shared controller for a ladder kind " + kind);
                Check(((Vector3)Get(shippedRifle.Soldier, "_ropeVisualOffset")) == Vector3.zero,
                    "AlignRopeHands must not offset the visual for traversal kind " + kind);
            }
            // And still does engage on the cable, unchanged.
            SetKind(shippedRifle, KindRopeAscend);
            _equipment.Invoke(shippedRifle.Soldier, null);
            _guardRope.Invoke(shippedRifle.Soldier, null);
            Check((bool)Get(shippedRifle.Soldier, "_guardTraversalActive"),
                "the cable presentation is unchanged: a rope direction still binds the rope controller");
            SetKind(shippedRifle, KindNone);
            _equipment.Invoke(shippedRifle.Soldier, null);
            _guardRope.Invoke(shippedRifle.Soldier, null);

            // ---- 5b: #874 F07. The rope swap is a CAPABILITY decision, and it never was one. ----
            //
            // The old rope-only writer threw away the member's own controller and avatar for the
            // baton sidecar's on the strength of a state NAME, and Animator.Play on a state a
            // controller does not carry is a no-op - so a sidecar without the rope states left the
            // member bound to the baton controller holding whatever pose the rebind landed in, for
            // the whole 6-to-18 m column, with nothing said anywhere. And the revert lived in one
            // arm of that one writer, so any ending that stops calling it - a death, a round
            // teardown - kept the swap.
            var ropeRestore = AccessTools.Method(soldierType, "RestoreGuardTraversalController");
            Check(ropeRestore != null,
                "#874 F07: one owner reverts the rope controller swap (RestoreGuardTraversalController)");
            var ownedController = shippedRifle.Animator.runtimeAnimatorController;
            var ownedAvatar = shippedRifle.Animator.avatar;
            SetKind(shippedRifle, KindRopeAscend);
            _equipment.Invoke(shippedRifle.Soldier, null);
            _guardRope.Invoke(shippedRifle.Soldier, null);
            Check((bool)Get(shippedRifle.Soldier, "_guardTraversalActive"),
                "the shipped sidecar carries the rope states, so the swap is still made");
            ropeRestore?.Invoke(shippedRifle.Soldier, null);
            Check(ropeRestore == null || (!(bool)Get(shippedRifle.Soldier, "_guardTraversalActive")
                    && shippedRifle.Animator.runtimeAnimatorController == ownedController
                    && shippedRifle.Animator.avatar == ownedAvatar),
                "#874 F07: the single owner puts the member's own controller AND avatar back, with no tick of the writer");
            SetKind(shippedRifle, KindNone);
            _equipment.Invoke(shippedRifle.Soldier, null);
            _guardRope.Invoke(shippedRifle.Soldier, null);

            if (plainClip != null)
            {
                string[] noRope = { "StandingPatrol", "BatonReady", "BatonDraw", "BatonStow", "BatonAttack0",
                                    "BatonAttack1", "BatonAttack2", "BatonDead", "BatonHit" };
                var ropeless = Authored("FixtureNoRopeRuntime", noRope, plainClip);
                cache.Clear();
                cache["BlacksiteBatonRuntime"] = ropeless;
                cache["BlacksiteBatonAvatar"] = batonAvatar;
                var starved = Build(soldierType, rigType, prefab, 0, "rifle no rope state");
                var keptController = starved.Animator.runtimeAnimatorController;
                var keptAvatar = starved.Animator.avatar;
                SetKind(starved, KindRopeDescend);
                _equipment.Invoke(starved.Soldier, null);
                _guardRope.Invoke(starved.Soldier, null);
                _equipment.Invoke(starved.Soldier, null);
                Check(!(bool)Get(starved.Soldier, "_guardTraversalActive")
                        && starved.Animator.runtimeAnimatorController == keptController
                        && starved.Animator.avatar == keptAvatar,
                    "#874 F07: a sidecar with no rope state must not take the member's controller away for a clip it cannot play");
                SetKind(starved, KindNone);
                _equipment.Invoke(starved.Soldier, null);
                cache.Clear();
            }
            // ---- 6: #1271 S6. The ship ladder climb stands on the rung column and publishes its legs. --
            RunShipLadderAlignment(assembly, shippedRifle, rifleLadder);

            if (Failures.Count > 0) throw new Exception("S5.2 ladder presentation: " + string.Join(" | ", Failures));
            Debug.Log("PASS ladder and jump presentation: bundled and fallback controllers follow motor phases on host and simulated client; rope and jump selection remain distinct.");
        }
        finally
        {
            server = true;
            for (int i = Owned.Count - 1; i >= 0; i--) if (Owned[i] != null) UnityEngine.Object.DestroyImmediate(Owned[i]);
            for (int i = OwnedAssets.Count - 1; i >= 0; i--) if (OwnedAssets[i] != null) UnityEngine.Object.DestroyImmediate(OwnedAssets[i]);
            Owned.Clear(); OwnedAssets.Clear();
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            var assets = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
            ((System.Collections.IDictionary)AccessTools.Field(assets, "Assets").GetValue(null)).Clear();
            AccessTools.Field(assets, "_bundle").SetValue(null, null);
            AccessTools.Field(assets, "_attempted").SetValue(null, false);
            harmony.UnpatchSelf();
            if (contracts != null && ownsContracts) contracts.Unload(false);
            if (equipment != null && ownsEquipment) equipment.Unload(false);
        }
    }

    private static int MemberOf(string line)
    {
        int at = line.IndexOf("member=", StringComparison.Ordinal);
        if (at < 0) return -1;
        int end = line.IndexOf(',', at);
        return int.TryParse(line.Substring(at + 7, (end < 0 ? line.Length : end) - at - 7), out int value) ? value : -1;
    }


    // The matrix, on host and on a client peer. The client run writes nothing server-only, so an
    // identical hash is evidence the writer reads only replicated state.
    private static void RunBatonMatrix(Actor actor, bool jumpStatePresent, bool runningJumpStatePresent)
    {
        // #1283 S3b D1: the ladder states a baton member plays are the rifle controller's, whatever the sidecar carries.
        int mount = Animator.StringToHash("LadderMount"), climb = Animator.StringToHash("LadderClimb");
        int descend = Animator.StringToHash("LadderDescend");
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");

            SetKind(actor, KindNone);
            int idle = StepBaton(actor, 30);
            Check(idle == StandingPatrolHash, peer + ": with no traversal kind the baton member is in locomotion, saw " + idle);

            SetKind(actor, KindRopeDescend);
            int descent = StepBaton(actor, 30);
            Check(descent == BatonRopeHash, peer + ": rope-descend plays BatonRope (" + BatonRopeHash + "), saw " + descent);

            SetKind(actor, KindRopeAscend);
            int rope = StepBaton(actor, 30);
            Check(rope == BatonRopeHash, peer + ": rope-ascend must still be BatonRope (" + BatonRopeHash + "), saw " + rope);

            // On the ladder itself the member wears the rifle pair, stepped in production order because
            // UpdateAnimation owns that controller's Climbing bool.
            foreach (byte kind in new byte[] { KindLadderUp, KindLadderDown })
            {
                SetKind(actor, KindNone);
                StepPresent(actor, 10);
                SetKind(actor, kind);
                Check(StepPresent(actor, 12) == StandingPatrolHash,
                    peer + ": approaching the ladder stays in walking locomotion, not a mount or rise clip");
                SetLadderPhase(actor, "Mounting");
                int entry = StepPresent(actor, 12);
                SetLadderPhase(actor, "Climbing");
                int settled = StepPresent(actor, 160);
                string direction = kind == KindLadderUp ? "ladder-up" : "ladder-down";
                var bound = actor.Animator.runtimeAnimatorController;
                // Read here, not before the first frame: EnsureBatonEquipment saves the rifle pair on the member's first bind.
                var saved = (RuntimeAnimatorController)Get(actor.Soldier, "_rifleAnimator");
                Check(saved != null && bound == saved,
                    peer + ": " + direction + " climbs on the member's saved rifle controller (#1283 S3b), bound "
                    + (bound != null ? bound.name + "#" + bound.GetInstanceID() : "null") + ", saved _rifleAnimator "
                    + (saved != null ? saved.name + "#" + saved.GetInstanceID() : "null"));
                int rise = kind == KindLadderDown && actor.Animator.HasState(0, descend) ? descend : climb;
                Check(entry == mount, peer + ": " + direction + " enters on LadderMount, saw " + entry);
                Check(settled == rise, peer + ": " + direction + " settles on the rise state " + rise + ", saw " + settled);
                // Animator.speed clamps at zero, so the direction lives on the state, never here.
                Check(actor.Animator.speed >= 0f && Mathf.Abs(actor.Animator.speed - 1f) < 1e-3f,
                    peer + ": " + direction + " leaves the authored ladder clip rate alone, saw " + F(actor.Animator.speed));
                SetLadderPhase(actor, "Dismounting");
                CheckDismountHold(actor, kind, StepPresent(actor, 12), rise, true, peer + ": " + direction);
            }
            // #991: the two jump kinds. A jumping member is not climbing, so nothing here may
            // reach a rope or a ladder state; with the clip present it plays its own state, and
            // without it the member slides across the arc in locomotion rather than crashing.
            foreach (byte kind in new byte[] { KindJump, KindJumpRunning })
            {
                SetKind(actor, KindNone);
                StepBaton(actor, 10);
                SetKind(actor, kind);
                int settled = StepBaton(actor, 40);
                string direction = kind == KindJump ? "standing jump" : "running jump";
                Check(settled != BatonRopeHash,
                    peer + ": " + direction + " must never reach a rope state, saw " + settled);
                Check(settled != mount && settled != climb && settled != descend,
                    peer + ": " + direction + " must never reach a ladder state, saw " + settled);
                if (jumpStatePresent)
                {
                    int wanted = kind == KindJumpRunning && runningJumpStatePresent ? BatonJumpRunningHash : BatonJumpHash;
                    Check(settled == wanted,
                        peer + ": " + direction + " plays " + wanted + ", saw " + settled);
                    // #991 round 2 (should-fix 6): this fixture has no live BlacksiteLinkCrossing, so the
                    // host-side rate resolves to the clip's own. What it therefore asserts - and the
                    // only thing it can - is that entering a jump state hands the animator back its
                    // authored rate rather than leaving a traversal stand-in's 0.333 behind. The
                    // rate itself (#1271: airtime over crossing, unclamped, no clip under the minimum
                    // crossing) is exercised by BlacksiteNavigatorChecks.RunJumpChecks.
                    Check(Mathf.Abs(actor.Animator.speed - 1f) < 1e-3f,
                        peer + ": " + direction + " plays the clip at its authored rate with no leg live, saw " + F(actor.Animator.speed));
                }
                else
                {
                    Check(settled == StandingPatrolHash,
                        peer + ": with no jump state " + direction + " substitutes StandingPatrol (" + StandingPatrolHash + "), saw " + settled);
                }
            }

            SetKind(actor, KindNone);
            StepBaton(actor, 10);
        }
        server = true;
    }

    // #1283 S3a A7: log R3 member 0 t=1241.27 - a baton member hit mid-ladder played BatonHit while its
    // body kept rising. The hit window is armed exactly as BlacksiteSoldierAI's reaction does it
    // (_batonHitUntil = now + window, _batonHitSequence++), with the member settled on the ladder climb.
    // #1283 S3b: that climb is the rifle pair's LadderClimb, and the baton selector - BatonHit with it -
    // waits for the baton pair to come back. Mutation: running the selector on the ladder (no early return in the
    // rifle-pair arm) writes _presentedBatonHitSequence and _batonAnimation for a BatonHit the rifle controller cannot play.
    private static void RunBatonHitOnLadder(Actor actor)
    {
        int climb = Animator.StringToHash("LadderClimb");
        string Name(int hash) => hash == climb ? "LadderClimb" : hash == BatonHitHash ? "BatonHit"
            : hash == StandingPatrolHash ? "StandingPatrol" : hash.ToString(CultureInfo.InvariantCulture);
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");
            SetKind(actor, KindNone);
            StepPresent(actor, 10);
            SetKind(actor, KindLadderUp);
            StepPresent(actor, 12);
            SetLadderPhase(actor, "Mounting");
            StepPresent(actor, 12);
            SetLadderPhase(actor, "Climbing");
            int before = StepPresent(actor, 160);
            // Read after the climb, when the member has bound and saved its baton pair.
            var batonController = (RuntimeAnimatorController)Get(actor.Soldier, "_batonAnimator");
            bool batonHasHit = batonController != null && ControllerHasState(batonController, "BatonHit");
            bool climbingPose = (bool)Get(actor.Soldier, "_climbingPose"), committed = (bool)Prop(actor.Soldier, "BatonCommitted");
            Check(batonHasHit && climbingPose && !committed && before == climb,
                peer + ": #1283 S3a A7 precondition: the baton controller carries BatonHit and the member is climbing uncommitted on "
                + "LadderClimb, saw BatonHit in " + (batonController != null ? batonController.name : "null _batonAnimator") + "=" + batonHasHit
                + ", _climbingPose=" + climbingPose + ", BatonCommitted=" + committed + ", state " + Name(before));

            float savedUntil = (float)Get(actor.Soldier, "_batonHitUntil");
            uint savedSequence = (uint)Get(actor.Soldier, "_batonHitSequence");
            uint savedPresented = (uint)Get(actor.Soldier, "_presentedBatonHitSequence");
            string issuedBefore = (string)Get(actor.Soldier, "_batonAnimation");
            Set(actor.Soldier, "_batonHitUntil", Time.time + 5f);
            Set(actor.Soldier, "_batonHitSequence", savedSequence + 1u);
            int during = before;
            for (int frame = 0; frame < 12; frame++) during = StepPresent(actor, 1);
            // The rifle controller has no BatonHit to play, so the proof is the selector itself: only it writes the presented
            // hit sequence and the issued baton state, and the rifle-pair arm returns before it.
            uint presentedAfter = (uint)Get(actor.Soldier, "_presentedBatonHitSequence");
            string issuedAfter = (string)Get(actor.Soldier, "_batonAnimation");
            Check(during == climb && presentedAfter == savedPresented && issuedAfter == issuedBefore,
                peer + ": #1283 S3a A7 a baton member hit during LadderClimb keeps the ladder state and the baton selector never runs on the"
                + " ladder: state " + Name(during) + ", _presentedBatonHitSequence " + savedPresented + " -> " + presentedAfter
                + " (hit sequence " + (savedSequence + 1u) + "), _batonAnimation " + (issuedBefore ?? "null") + " -> " + (issuedAfter ?? "null"));
            Set(actor.Soldier, "_batonHitUntil", savedUntil);
            Set(actor.Soldier, "_batonHitSequence", savedSequence);
            Set(actor.Soldier, "_presentedBatonHitSequence", savedPresented);

            SetLadderPhase(actor, "Dismounting");
            StepPresent(actor, 12);
            SetKind(actor, KindNone);
            StepPresent(actor, 10);
        }
        server = true;
    }

    // #1283 S3a SF3: a baton member on a hop too short to show resolves the jump to Fallback (StandingPatrol),
    // which is no traversal clip, so a hit still plays BatonHit. The hop is RunJumpTiming's 0.3 s crossing at
    // JumpAnimatorSpeed(0.3), whose rate fails ShowsJumpClip; the hit window is armed as RunBatonHitOnLadder arms it.
    // Mutation: any resolved traversal state (Fallback included) ahead of the BatonHit clause keeps StandingPatrol.
    private static void RunBatonHitOnShortHop(Actor actor)
    {
        var presentation = actor.Soldier.GetType().Assembly.GetType(Ns + "BlacksiteTraversalPresentation", true);
        float shortRate = (float)AccessTools.Method(presentation, "JumpAnimatorSpeed").Invoke(null, new object[] { .3f });
        bool shows = (bool)AccessTools.Method(presentation, "ShowsJumpClip").Invoke(null, new object[] { shortRate });
        string Name(int hash) => hash == BatonHitHash ? "BatonHit" : hash == StandingPatrolHash ? "StandingPatrol"
            : hash == BatonJumpHash ? "BatonJump" : hash.ToString(CultureInfo.InvariantCulture);
        var rate = Get(actor.Soldier, "_crossingPlaybackSpeed");
        float savedRate = (float)Get(rate, "m_InternalValue");
        const int frames = 12;
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");
            SetKind(actor, KindNone);
            StepBaton(actor, 10);
            SetKind(actor, KindJump);
            Set(rate, "m_InternalValue", shortRate);
            int before = StepBaton(actor, 12);
            Check(!shows && actor.Animator.HasState(0, BatonHitHash) && (bool)Get(actor.Soldier, "_jumpingPose")
                && !(bool)Prop(actor.Soldier, "BatonCommitted") && before == StandingPatrolHash,
                peer + ": #1283 S3a SF3 precondition: the 0.3 s hop rate " + F(shortRate) + " shows no clip (ShowsJumpClip=" + shows
                + "), the controller carries BatonHit and the uncommitted member holds StandingPatrol, saw " + Name(before));

            float savedUntil = (float)Get(actor.Soldier, "_batonHitUntil");
            uint savedSequence = (uint)Get(actor.Soldier, "_batonHitSequence");
            uint savedPresented = (uint)Get(actor.Soldier, "_presentedBatonHitSequence");
            Set(actor.Soldier, "_batonHitUntil", Time.time + 5f);
            Set(actor.Soldier, "_batonHitSequence", savedSequence + 1u);
            bool sawHit = false;
            int committed = -1, during = before;
            for (int frame = 1; frame <= frames; frame++)
            {
                during = StepBaton(actor, 1);
                sawHit |= during == BatonHitHash || actor.Animator.GetNextAnimatorStateInfo(0).shortNameHash == BatonHitHash;
                if (committed < 0 && during == BatonHitHash && !actor.Animator.IsInTransition(0)) committed = frame;
            }
            Check(sawHit && committed > 0,
                peer + ": #1283 S3a SF3 a baton member hit during a hop too short to show plays BatonHit (saw " + Name(during)
                + " at the end, BatonHit on some frame=" + sawHit + ", committed at frame " + committed + "/" + frames + ")");
            Set(actor.Soldier, "_batonHitUntil", savedUntil);
            Set(actor.Soldier, "_batonHitSequence", savedSequence);
            Set(actor.Soldier, "_presentedBatonHitSequence", savedPresented);
            Set(rate, "m_InternalValue", savedRate);

            SetKind(actor, KindNone);
            StepBaton(actor, 10);
        }
        server = true;
    }

    // #1283 S3b D1: the baton sidecar authors no ladder, so a baton member on a ladder wears the rifle pair - the shipped
    // rifle controller and its humanoid avatar - and plays the rifle's own ladder states. The host drives the production
    // motor (the ship ladder's BlacksiteLinkCrossing, or a world ladder's BlacksiteWorldLadderMotor up and then down),
    // publishes it through UpdatePoseFlagsServer and presents in production order; a client then replays only what was
    // published (the pose flags, the traversal kind and the ladder phase) frame for frame, so a matching result is
    // evidence the swap reads replicated state alone. A stand-in rifle is seated under the prefab's BlacksiteWeaponRoot,
    // bound as the rig binding resolves it, before the first bind, so the bind's own hiding is what is watched.
    // Mutation: the BatonLadder* path kept the baton pair on the rungs and breaks on the first Mounting frame.
    private static void RunBatonRifleLadder(Assembly assembly, Type soldierType, Type rigType, GameObject prefab,
        RuntimeAnimatorController rifleController, Avatar rifleAvatar, bool world)
    {
        int before = Failures.Count;
        string ladder = world ? "world ladder" : "ship ladder";
        var actor = Build(soldierType, rigType, prefab, 1, "baton " + ladder);
        var weaponRoot = actor.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "BlacksiteWeaponRoot");
        Check(weaponRoot != null, "#1283 S3b D1: the soldier prefab carries a BlacksiteWeaponRoot to seat the stand-in rifle under");
        if (weaponRoot == null) return;
        AccessTools.Property(rigType, "WeaponRoot").SetValue(Get(actor.Soldier, "_rigBinding"), weaponRoot, null);
        var standIn = GameObject.CreatePrimitive(PrimitiveType.Cube); Owned.Add(standIn);
        standIn.name = "S3bStandInRifle";
        UnityEngine.Object.DestroyImmediate(standIn.GetComponent<Collider>());
        standIn.transform.SetParent(weaponRoot, false);
        standIn.transform.localScale = Vector3.one * .15f;
        var rifleRenderers = weaponRoot.GetComponentsInChildren<Renderer>(true);
        bool RifleShown() => rifleRenderers.Any(r => r != null && r.enabled);
        server = true;
        SetKind(actor, KindNone);
        StepPresent(actor, 10);
        var batonController = (RuntimeAnimatorController)Get(actor.Soldier, "_batonAnimator");
        var batonAvatar = (Avatar)Get(actor.Soldier, "_equipmentAvatar");
        var batonModel = (GameObject)Get(actor.Soldier, "_batonModel");
        var batonHip = (Transform)Get(actor.Soldier, "_batonHip");
        Check(batonController != null && batonModel != null && actor.Animator.runtimeAnimatorController == batonController
                && actor.Animator.avatar == batonAvatar && !RifleShown(),
            "#1283 S3b D1 " + ladder + " precondition: before the ladder the baton member wears the baton pair with the stand-in rifle hidden");
        if (batonController == null || batonModel == null) return;

        var aimPolicy = assembly.GetType(Ns + "BlacksiteAimPosePolicy", true);
        string aimName = (string)AccessTools.Field(aimPolicy, "AimLayerName").GetValue(null);
        string carryName = (string)AccessTools.Field(aimPolicy, "CarryLayerName").GetValue(null);
        int mountHash = Animator.StringToHash("LadderMount"), climbHash = Animator.StringToHash("LadderClimb");
        int descendHash = Animator.StringToHash("LadderDescend");
        var stateNames = new Dictionary<int, string>();
        foreach (string known in new[] { "StandingPatrol", "LadderMount", "LadderClimb", "LadderDescend", "LadderTopOut",
                                         "BatonLadderMount", "BatonLadderClimb", "BatonLadderDescend", "BatonHit" })
            stateNames[Animator.StringToHash(known)] = known;
        string StateName(int hash) => stateNames.TryGetValue(hash, out string name) ? name : hash.ToString(CultureInfo.InvariantCulture);
        var flags = Get(actor.Soldier, "_poseFlags");
        var kindVar = Get(actor.Soldier, "_traversalKind");
        var phaseVar = Get(actor.Soldier, "_ladderPhase");

        // One pass's evidence: rung frames (the climbing bit, a ladder kind, Mounting/Climbing/Dismounting) and walked frames.
        int rungFrames = 0, rungBreaks = 0, walkFrames = 0, walkBreaks = 0, mountFrames = 0, climbFrames = 0, dismountFrames = 0, stateBreaks = 0;
        string firstBreak = null, firstStateBreak = null, lastPhase = null;
        var kindsClimbed = new HashSet<byte>();
        void Reset()
        {
            rungFrames = rungBreaks = walkFrames = walkBreaks = mountFrames = climbFrames = dismountFrames = stateBreaks = 0;
            firstBreak = firstStateBreak = lastPhase = null;
            kindsClimbed.Clear();
        }
        void Present(string peer, int frame)
        {
            _animation.Invoke(actor.Soldier, null);
            _equipment.Invoke(actor.Soldier, null);
            actor.Animator.Update(Dt);
            var animator = actor.Animator;
            byte kind = (byte)Prop(kindVar, "Value");
            string phase = Prop(actor.Soldier, "LadderPhase").ToString();
            bool onLadder = ((byte)Prop(flags, "Value") & ClimbingPoseFlag) != 0 && (kind == KindLadderUp || kind == KindLadderDown)
                && (phase == "Mounting" || phase == "Climbing" || phase == "Dismounting");
            var bound = animator.runtimeAnimatorController;
            string pair = (bound != null ? bound.name : "null") + "/" + (animator.avatar != null ? animator.avatar.name : "null");
            if (!onLadder)
            {
                walkFrames++;
                if (bound != batonController || animator.avatar != batonAvatar)
                { walkBreaks++; firstBreak = firstBreak ?? peer + " frame " + frame + " phase=" + phase + " walked on " + pair; }
                lastPhase = phase;
                return;
            }
            rungFrames++;
            kindsClimbed.Add(kind);
            int aim = animator.GetLayerIndex(aimName), carry = animator.GetLayerIndex(carryName);
            float aimWeight = aim >= 0 ? animator.GetLayerWeight(aim) : 0f, carryWeight = carry >= 0 ? animator.GetLayerWeight(carry) : 0f;
            bool riflePair = bound == rifleController && animator.avatar == rifleAvatar;
            bool batonOnHip = batonModel.activeSelf && batonModel.transform.parent == batonHip;
            if (!riflePair || aimWeight > 1e-4f || carryWeight > 1e-4f || RifleShown() || !batonOnHip)
            {
                rungBreaks++;
                firstBreak = firstBreak ?? peer + " frame " + frame + " phase=" + phase + " pair=" + pair + " Aim=" + F(aimWeight)
                    + " Carry=" + F(carryWeight) + " rifleShown=" + RifleShown() + " batonOnHip=" + batonOnHip;
            }
            int committed = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).shortNameHash
                : animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            int rise = kind == KindLadderDown && animator.HasState(0, descendHash) ? descendHash : climbHash;
            if (phase == "Dismounting")
            {
                dismountFrames++;
                // Once per crossing, on its first dismount frame; the rule and its ClimbRate are CheckDismountHold's.
                if (lastPhase != "Dismounting")
                    CheckDismountHold(actor, kind, committed, rise, true,
                        "#1283 S3b D1 " + actor.Label + " " + peer + ": " + (kind == KindLadderUp ? "ladder-up" : "ladder-down"));
            }
            else
            {
                int wanted = phase == "Mounting" ? mountHash : rise;
                if (phase == "Mounting") mountFrames++; else climbFrames++;
                if (committed != wanted)
                {
                    stateBreaks++;
                    firstStateBreak = firstStateBreak ?? peer + " frame " + frame + " " + phase + " wanted " + StateName(wanted) + " saw " + StateName(committed);
                }
            }
            lastPhase = phase;
        }
        void Report(string peer)
        {
            string who = "#1283 S3b D1 " + actor.Label + " " + peer;
            Check(rungFrames > 0 && rungBreaks == 0 && walkBreaks == 0,
                who + ": a baton member on the " + ladder + " plays the rifle ladder states on the rifle pair (" + rifleController.name + " + "
                + rifleAvatar.name + ", Aim and Carry 0, rifle hidden, baton on its hip socket) on every Mounting/Climbing/Dismounting frame"
                + " and wears the baton pair on every other frame; rung frames/broken " + rungFrames + "/" + rungBreaks
                + ", other frames/broken " + walkFrames + "/" + walkBreaks + "; first broken " + (firstBreak ?? "none"));
            Check(mountFrames > 0 && climbFrames > 0 && dismountFrames > 0 && stateBreaks == 0 && kindsClimbed.Count == (world ? 2 : 1),
                who + ": on the " + ladder + " the baton member plays LadderMount on every Mounting frame and the rise state on every Climbing"
                + " frame; frames mount/climb/dismount " + mountFrames + "/" + climbFrames + "/" + dismountFrames + ", ladder kinds climbed "
                + kindsClimbed.Count + ", broken " + stateBreaks + "; first broken " + (firstStateBreak ?? "none"));
            var bound = actor.Animator.runtimeAnimatorController;
            string issued = (string)Get(actor.Soldier, "_batonAnimation");
            Check(bound == batonController && actor.Animator.avatar == batonAvatar && issued != null,
                who + ": after the " + ladder + " the baton pair is bound again and the baton writer re-issues its own state, saw "
                + (bound != null ? bound.name : "null") + " issuing " + (issued ?? "nothing"));
        }

        object navigator = Prop(actor.Soldier, "Navigator");
        var publish = AccessTools.Method(soldierType, "UpdatePoseFlagsServer");
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        float climbSpeed = (float)AccessTools.Field(gear, "ClimbSpeed").GetValue(null);
        var recorded = new List<byte[]>();
        void HostFrame()
        {
            publish.Invoke(actor.Soldier, new object[] { true });
            recorded.Add(new[] { (byte)Prop(flags, "Value"), (byte)Prop(kindVar, "Value"), (byte)Prop(phaseVar, "Value") });
            Present("host", recorded.Count - 1);
        }
        Vector3 savedPosition = actor.Root.transform.position;
        Reset();
        if (!world)
        {
            // RunShipLadderAlignment's crossing: the starboard ladder of a tilted hull, a 1 m walked lead and a deck leg.
            var legType = assembly.GetType(Ns + "BlacksiteLinkCrossing", true);
            var accessType = assembly.GetType(Ns + "BlacksiteLandingAccess", true);
            var tick = AccessTools.Method(legType, "Tick");
            var jumpField = AccessTools.Field(navigator.GetType(), "_jump");
            object starboard = ((Array)AccessTools.Field(gear, "Ladders").GetValue(null)).GetValue(0);
            float rungX = (float)AccessTools.Field(starboard.GetType(), "Item2").GetValue(starboard);
            float rungZ = (float)AccessTools.Field(starboard.GetType(), "Item3").GetValue(starboard);
            float outward = (float)AccessTools.Field(starboard.GetType(), "Item4").GetValue(starboard);
            float footToDeck = (float)AccessTools.Field(gear, "DefaultFootToDeck").GetValue(null);
            var hull = new GameObject("S3bLadderHull"); Owned.Add(hull);
            hull.transform.SetPositionAndRotation(savedPosition + new Vector3(0f, 0f, 40f), Quaternion.Euler(6f, 37f, 3f));
            Transform ship = hull.transform;
            Vector3 start = ship.TransformPoint(new Vector3(rungX + outward * 1.2f, -footToDeck, rungZ + .3f));
            Vector3 end = ship.TransformPoint(new Vector3(rungX - outward * .55f, 0f, rungZ));
            Vector3 body = start - Vector3.ProjectOnPlane(ship.forward, Vector3.up).normalized;
            Vector3[] deck = { ship.TransformPoint(new Vector3(rungX - outward * 1.35f, 0f, rungZ)),
                               ship.TransformPoint(new Vector3(rungX - outward * 1.35f, 0f, rungZ + 1.2f)) };
            object access = Activator.CreateInstance(accessType);
            AccessTools.Field(accessType, "LadderIndex").SetValue(access, 0);
            object leg = Activator.CreateInstance(legType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { ship, access, start, end, body, Vector3.zero, Vector3.Distance(start, end) / climbSpeed, deck }, null);
            actor.Root.transform.position = body;
            jumpField.SetValue(navigator, leg);
            try
            {
                bool landed = false;
                for (int frame = 0; frame < 2000 && !landed; frame++)
                {
                    landed = (bool)tick.Invoke(leg, new object[] { actor.Root.transform, Dt });
                    HostFrame();
                }
            }
            finally { jumpField.SetValue(navigator, null); }
            for (int i = 0; i < 10; i++) HostFrame();
        }
        else
        {
            // WorldLadderChecks' column: an 8.51 m rise with a 1.2 m walked leg at each end, climbed up and then back down.
            var motorType = assembly.GetType(Ns + "BlacksiteWorldLadderMotor", true);
            var motorTick = AccessTools.Method(motorType, "Tick");
            var climbField = AccessTools.Field(navigator.GetType(), "_worldClimb");
            var upField = AccessTools.Field(navigator.GetType(), "_worldLadderUp");
            Vector3[] column = { savedPosition, savedPosition + new Vector3(0f, 0f, 1.2f),
                                 savedPosition + new Vector3(0f, 8.51f, 1.2f), savedPosition + new Vector3(0f, 8.51f, 2.4f) };
            try
            {
                foreach (bool up in new[] { true, false })
                {
                    var route = (Vector3[])column.Clone();
                    if (!up) Array.Reverse(route);
                    actor.Root.transform.position = route[0];
                    object motor = Activator.CreateInstance(motorType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                        new object[] { route, Vector3.forward, climbSpeed }, null);
                    climbField.SetValue(navigator, motor);
                    upField.SetValue(navigator, up);
                    bool complete = false;
                    for (int frame = 0; frame < 60 * 60 && !complete; frame++)
                    {
                        complete = motorTick.Invoke(motor, new object[] { actor.Root.transform, Dt, 0, false, null, null }).ToString() == "Complete";
                        HostFrame();
                    }
                    climbField.SetValue(navigator, null);
                    for (int i = 0; i < 10; i++) HostFrame();
                }
            }
            finally { climbField.SetValue(navigator, null); }
        }
        Report("host");

        // The client: nothing but the published bytes, frame for frame.
        server = false;
        Reset();
        for (int frame = 0; frame < recorded.Count; frame++)
        {
            AccessTools.Field(flags.GetType(), "m_InternalValue").SetValue(flags, recorded[frame][0]);
            AccessTools.Field(kindVar.GetType(), "m_InternalValue").SetValue(kindVar, recorded[frame][1]);
            AccessTools.Field(phaseVar.GetType(), "m_InternalValue").SetValue(phaseVar, recorded[frame][2]);
            Present("client", frame);
        }
        Report("client");
        server = true;
        SetKind(actor, KindNone);
        actor.Root.transform.position = savedPosition;
        if (Failures.Count == before)
            Debug.Log("PASS baton rifle ladder (#1283 S3b D1, " + ladder + "): host and replayed client climb on " + rifleController.name
                + " and its humanoid avatar - LadderMount, the rise state, then the dismount - with Aim and Carry at 0, the rifle hidden"
                + " and the baton on its hip socket, and wear the baton pair again after the crossing (" + recorded.Count + " frames).");
    }

    private static void RunRifleMatrix(Actor actor, bool ladderStatePresent)
    {
        int climbHash = Animator.StringToHash("LadderClimb");
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");
            SetKind(actor, KindNone);
            actor.Animator.Play("StandingPatrol", 0, 0);
            StepRifle(actor, 20);
            SetKind(actor, KindLadderUp);
            Check(StepRifle(actor, 12) == StandingPatrolHash,
                peer + ": approaching a ladder does not start the climbing pose");
            SetLadderPhase(actor, "Mounting");
            int mount = StepRifle(actor, 12);
            if (ladderStatePresent)
                Check(mount == Animator.StringToHash("LadderMount"), peer + ": mounting follows the motor's mount phase");
            SetLadderPhase(actor, "Climbing");
            int settled = StepRifle(actor, 120);
            Check(settled != BatonRopeHash,
                peer + ": a rifle member on a ladder never reaches a rope state, saw " + settled);
            // #1283 S3b: a controller without LadderClimb shows plain StandingPatrol on its own clock (no slow-walk substitute).
            int expected = ladderStatePresent ? climbHash : StandingPatrolHash;
            Check(settled == expected,
                peer + ": the rifle member on the rungs plays " + (ladderStatePresent ? "LadderClimb" : "plain StandingPatrol (no LadderClimb state)")
                + " (" + expected + "), saw " + settled);
            SetLadderPhase(actor, "Dismounting");
            CheckDismountHold(actor, KindLadderUp, StepRifle(actor, 12), climbHash, ladderStatePresent, peer + ": rifle ladder-up");
            SetKind(actor, KindNone);
            StepRifle(actor, 60);
            Check(Mathf.Abs(actor.Animator.speed - 1f) < 1e-3f,
                peer + ": leaving the ladder hands the animator speed back, saw " + F(actor.Animator.speed));
        }
        server = true;
    }

    private static void RunSharedJumpPlayback(Actor baton, Actor rifle, RuntimeAnimatorController traversalController)
    {
        var rifleController = rifle.Animator.runtimeAnimatorController;
        var rifleAvatar = rifle.Animator.avatar;
        foreach (bool authority in new[] { true, false })
        foreach (byte kind in new[] { KindJump, KindJumpRunning })
        foreach (var actor in new[] { baton, rifle })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");
            SetKind(actor, kind);
            // #1271: both rates are crossings long enough to show airtime (0.74 s, 0.84 s); shorter ones play no clip.
            float rate = kind == KindJump ? .9f : .8f;
            // Replication boundary only: both production writers must preserve this state-clock rate.
            Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", rate);
            void Step(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    _animation.Invoke(actor.Soldier, null);
                    _equipment.Invoke(actor.Soldier, null);
                    actor.Animator.Update(Dt);
                }
            }
            Step(1);
            // #1283 S3a: the rifle plays its own Jump for both kinds; the baton its BatonJump[Running].
            int expected = actor == rifle ? RifleJumpHash : kind == KindJump ? BatonJumpHash : BatonJumpRunningHash;
            // Both writers enter the jump directly at its takeoff (#1271). Measure the committed
            // state only once no transition is running, not an outgoing blend tree.
            for (int frame = 0; frame < 30
                && (actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash != expected
                    || actor.Animator.IsInTransition(0)); frame++)
                Step(1);
            var start = actor.Animator.GetCurrentAnimatorStateInfo(0);
            Check(start.shortNameHash == expected,
                peer + ": a committed jump plays its real authored jump, not locomotion");
            Check(Prop(actor.Soldier, "CurrentHandOwner").ToString() == "Traversal",
                peer + ": replicated jumping owns the hands even without a local jump motor");
            if (actor == rifle)
                Check(actor.Animator.runtimeAnimatorController == rifleController && actor.Animator.avatar == rifleAvatar,
                    peer + ": #1283 S3a the rifle jump plays on the rifle's own controller/avatar pair, no swap");
            // This synchronous headless probe can read the Animator's state clock, but its
            // evaluated-clip cache is empty. Use the maintained clip's unscaled duration:
            // AnimatorStateInfo.length includes playback-speed scaling and would cancel the
            // rate this check is meant to measure. Graphics-enabled captures prove the pose.
            string clipName = actor == rifle ? "BlacksiteRifleJump"
                : kind == KindJump ? "BS_Melee_Unarmed_Jump" : "BS_Melee_Unarmed_Jump_Running";
            var clip = (actor == rifle ? rifleController : traversalController).animationClips
                .FirstOrDefault(c => c != null && c.name == clipName);
            float length = clip != null ? clip.length : 0f;
            Check(length > 0f, peer + ": the playing controller supplies the authored jump clip " + clipName);
            Step(18);
            var end = actor.Animator.GetCurrentAnimatorStateInfo(0);
            float playedSeconds = (end.normalizedTime - start.normalizedTime) * length;
            Check(end.shortNameHash == expected && Mathf.Abs(playedSeconds - 18 * Dt * rate) < .015f,
                peer + ": the jump state clock follows the host-published rate, elapsed=" + playedSeconds
                + " length=" + length
                + " time=" + start.normalizedTime + "->" + end.normalizedTime
                + " speed=" + actor.Animator.speed + " stateSpeed=" + end.speed + " multiplier=" + end.speedMultiplier
                + " transition=" + actor.Animator.IsInTransition(0)
                + " controller=" + actor.Animator.runtimeAnimatorController.name);
            SetKind(actor, KindNone);
            Step(2);
            if (actor == rifle)
                Check(actor.Animator.runtimeAnimatorController == rifleController && actor.Animator.avatar == rifleAvatar,
                    peer + ": jump completion restores the original rifle controller and avatar");
        }
        SetKind(rifle, KindJump);
        _animation.Invoke(rifle.Soldier, null);
        _equipment.Invoke(rifle.Soldier, null);
        rifle.Soldier.isEnemyDead = true;
        _equipment.Invoke(rifle.Soldier, null);
        Check(rifle.Animator.runtimeAnimatorController == rifleController && rifle.Animator.avatar == rifleAvatar,
            "death during a rifle jump restores the controller pair without waiting for normal navigation");
        rifle.Soldier.isEnemyDead = false;
        SetKind(rifle, KindNone);
        Set(Get(rifle.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", 1f);
        Set(Get(baton.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", 1f);
        server = true;
    }

    // #1271 (c): a jump starts at its takeoff frame and plays its airtime window over exactly the
    // crossing; a crossing too short to show airtime plays no jump clip and makes no swap.
    //  (i)   JUMP_TIMING: BS_Melee_Unarmed_Jump sampled on the real skeleton with the equipment pair.
    //        Its vertical root is flattened at bake (BlacksiteEquipmentBuild.AssertNoVerticalRoot), so
    //        while a foot is planted the lowest foot sits at minus the body's height change: the body
    //        rising through its standing height (takeoff) is the lowest foot dropping back through its
    //        standing level after the wind-up crouch, and the landing is it rising back through that
    //        level into the landing crouch. JumpTakeoffNormalizedTime must sit within 0.03.
    //  (ii)  a 0.3 s crossing: no jump state, no controller/avatar swap, the member's own locomotion (both loadouts).
    //  (iii) a 0.8 s crossing on the baton: the jump state enters at the takeoff and is at the landing when
    //        the crossing ends (within 0.03). #1283 S3a: the rifle's is A2 in RunRifleJumpTiming, on its own clip.
    // Mutations: ShowsJumpClip always true fails (ii); Play(state, 0, 0f) in the baton writer fails (iii).
    private static void RunJumpTiming(Assembly assembly, GameObject prefab, Actor baton, Actor rifle,
        RuntimeAnimatorController traversalController, Avatar traversalAvatar)
    {
        int before = Failures.Count;
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var presentation = assembly.GetType(Ns + "BlacksiteTraversalPresentation", true);
        float takeoff = (float)AccessTools.Field(gear, "JumpTakeoffNormalizedTime").GetValue(null);
        float airtime = (float)AccessTools.Field(gear, "JumpStandingAirtime").GetValue(null);
        var jumpSpeed = AccessTools.Method(presentation, "JumpAnimatorSpeed");
        float Rate(float crossing) => (float)jumpSpeed.Invoke(null, new object[] { crossing });
        var clip = traversalController != null
            ? traversalController.animationClips.FirstOrDefault(c => c != null && c.name == "BS_Melee_Unarmed_Jump") : null;
        float length = clip != null ? clip.length : 0f;
        Check(length > 0f, "#1271: the equipment controller supplies BS_Melee_Unarmed_Jump");
        if (length <= 0f || traversalAvatar == null) return;

        // ---- (i) the clip's own takeoff and landing. --------------------------------------------
        var probeRoot = UnityEngine.Object.Instantiate(prefab); Owned.Add(probeRoot);
        probeRoot.transform.position = new Vector3(0f, 0f, 700f);
        foreach (var behaviour in probeRoot.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
        var probe = probeRoot.GetComponentInChildren<Animator>(true);
        probe.enabled = true; probe.cullingMode = AnimatorCullingMode.AlwaysAnimate; probe.applyRootMotion = false;
        probe.avatar = traversalAvatar; probe.runtimeAnimatorController = traversalController; probe.Rebind();
        var feet = probe.GetComponentsInChildren<Transform>(true)
            .Where(t => t.name == "foot_L" || t.name == "foot_R" || t.name == "toe_L" || t.name == "toe_R").ToArray();
        Check(feet.Length >= 2, "#1271: the soldier skeleton carries foot_L/foot_R/toe_L/toe_R, saw "
            + string.Join(",", feet.Select(t => t.name).ToArray()));
        const int samples = 280;
        const float dip = .03f;
        var rise = new float[samples + 1];
        for (int i = 0; i <= samples && feet.Length > 0; i++)
        {
            probe.Play(BatonJumpHash, 0, i / (float)samples);
            probe.Update(0f);
            float low = float.PositiveInfinity;
            foreach (var foot in feet) low = Mathf.Min(low, probe.transform.InverseTransformPoint(foot.position).y);
            rise[i] = low; // raw; made relative to the standing frame below
        }
        float standing = rise[0];
        for (int i = 0; i <= samples; i++) rise[i] = standing - rise[i]; // > 0: body above standing height
        // Interpolated normalized time where rise crosses zero between samples a-1 and a.
        float Cross(int a) => (a - 1 + rise[a - 1] / (rise[a - 1] - rise[a])) / samples;
        float measuredTakeoff = float.NaN, measuredLanding = float.NaN;
        int crouch = Array.FindIndex(rise, r => r < -dip);
        int up = -1;
        if (crouch > 0)
            for (int i = crouch + 1; i <= samples; i++) if (rise[i - 1] < 0f && rise[i] >= 0f) { up = i; break; }
        if (up > 0) measuredTakeoff = Cross(up);
        int landingCrouch = Array.FindLastIndex(rise, r => r < -dip);
        if (up > 0 && landingCrouch > up)
            for (int i = landingCrouch; i > up; i--) if (rise[i - 1] >= 0f && rise[i] < 0f) { measuredLanding = Cross(i); break; }
        var curve = new System.Text.StringBuilder();
        for (int i = 0; i <= samples; i += 10) curve.Append(F(i / (float)samples)).Append(':').Append(F(rise[i])).Append(' ');
        Debug.Log("JUMP_TIMING clip=" + clip.name + " length=" + F(length) + " measuredTakeoff=" + F(measuredTakeoff)
            + " measuredLanding=" + F(measuredLanding) + " JumpTakeoffNormalizedTime=" + F(takeoff)
            + " measuredAirtime=" + F((measuredLanding - measuredTakeoff) * length) + " JumpStandingAirtime=" + F(airtime)
            + " rise(normalized:metres)=" + curve);
        _batonLanding = measuredLanding; _batonAirtime = (measuredLanding - measuredTakeoff) * length;
        Check(!float.IsNaN(measuredTakeoff) && Mathf.Abs(measuredTakeoff - takeoff) <= .03f,
            "#1271 (i): JumpTakeoffNormalizedTime " + F(takeoff) + " is within 0.03 of the clip's measured takeoff " + F(measuredTakeoff));
        float landing = float.IsNaN(measuredLanding) ? takeoff + airtime / length : measuredLanding;
        Check(!float.IsNaN(measuredLanding), "#1271 (i): the clip's landing is measurable (rise back through standing into the landing crouch)");

        float shortRate = Rate(.3f), longRate = Rate(.8f);
        foreach (bool authority in new[] { true, false })
        foreach (var actor in new[] { baton, rifle })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client");
            void Step(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    _animation.Invoke(actor.Soldier, null);
                    _equipment.Invoke(actor.Soldier, null);
                    actor.Animator.Update(Dt);
                }
            }
            void Settle()
            {
                SetKind(actor, KindNone);
                Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", 1f);
                Step(30);
            }

            // ---- (ii) 0.3 s: the flag, the kind and the rate arrive together, as the host publishes them.
            Settle();
            var ownController = actor.Animator.runtimeAnimatorController;
            var ownAvatar = actor.Animator.avatar;
            int locomotion = actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            SetKind(actor, KindJump);
            Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", shortRate);
            int shortFrames = Mathf.RoundToInt(.3f / Dt);
            bool jumped = false, swapped = false;
            for (int f = 0; f < shortFrames; f++)
            {
                Step(1);
                int now = actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                int next = actor.Animator.IsInTransition(0) ? actor.Animator.GetNextAnimatorStateInfo(0).shortNameHash : now;
                jumped |= now == BatonJumpHash || next == BatonJumpHash || now == RifleJumpHash || next == RifleJumpHash;
                swapped |= (bool)Get(actor.Soldier, "_guardTraversalActive")
                    || actor.Animator.runtimeAnimatorController != ownController || actor.Animator.avatar != ownAvatar;
                if (authority && actor == rifle && f == shortFrames / 2)
                    BlacksitePresentationCapture.ShotAround("jump-0.3s-mid", actor.Animator.transform, 3f, 1.0f);
            }
            int kept = actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            Check(!jumped && !swapped,
                peer + ": #1271 (ii) a 0.3 s crossing (rate " + F(shortRate) + ") plays no jump clip and swaps nothing, jumped=" + jumped + " swapped=" + swapped);
            Check(kept == locomotion || kept == StandingPatrolHash,
                peer + ": #1271 (ii) a 0.3 s crossing keeps the member's own locomotion, before=" + locomotion + " after=" + kept);

            // #1283 S3a: the rifle's 0.8 s crossing plays its own Jump; A2 in RunRifleJumpTiming measures it.
            if (actor == rifle) { Settle(); continue; }

            // ---- (iii) 0.8 s: the airtime window covers the crossing.
            Settle();
            SetKind(actor, KindJump);
            Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", longRate);
            int longFrames = Mathf.RoundToInt(.8f / Dt);
            float begin = float.NaN;
            int entered = -1;
            for (int f = 1; f <= longFrames; f++)
            {
                Step(1);
                var info = actor.Animator.GetCurrentAnimatorStateInfo(0);
                // One Update(Dt) has run since the writer entered the state: back it out.
                if (entered < 0 && info.shortNameHash == BatonJumpHash && !actor.Animator.IsInTransition(0))
                { entered = f; begin = info.normalizedTime - Dt * longRate / length; }
            }
            var end = actor.Animator.GetCurrentAnimatorStateInfo(0);
            Debug.Log("JUMP_TIMING " + peer + " crossing=0.800 rate=" + F(longRate) + " enteredFrame=" + entered
                + " begin=" + F(begin) + " end=" + F(end.normalizedTime) + " takeoff=" + F(takeoff) + " landing=" + F(landing)
                + " speed=" + F(actor.Animator.speed) + " controller=" + actor.Animator.runtimeAnimatorController.name);
            Check(entered == 1 && Mathf.Abs(begin - takeoff) < .01f, // .01: one frame's advance, if Play's first Update does not advance
                peer + ": #1271 (iii) the jump enters on the crossing's first frame at the takeoff " + F(takeoff)
                + ", saw frame " + entered + " at " + F(begin));
            Check(end.shortNameHash == BatonJumpHash && Mathf.Abs(end.normalizedTime - landing) <= .03f,
                peer + ": #1271 (iii) when the 0.8 s crossing ends the jump is at the landing " + F(landing)
                + ", saw " + F(end.normalizedTime));
            Settle();
        }
        server = true;
        if (Failures.Count == before)
            Debug.Log("PASS jump timing (#1271): the clip's takeoff " + F(measuredTakeoff) + " matches JumpTakeoffNormalizedTime "
                + F(takeoff) + "; a 0.3 s crossing keeps locomotion with no swap on the baton and rifle loadouts; a 0.8 s crossing"
                + " plays the baton jump from takeoff " + F(takeoff) + " to landing " + F(landing) + ", host and client.");
    }

    // The baton clip's measured landing and airtime from RunJumpTiming, printed beside the rifle's.
    private static float _batonLanding = float.NaN, _batonAirtime = float.NaN;

    // #1271 S7, #1283 S3a A2: the rifle controller's own Jump, which a rifle member plays for every crossing
    // that shows a clip, with no controller/avatar swap. Measured first on the rifle avatar by
    // JUMP_TIMING's foot rule (JUMP_TIMING_RIFLE, printed beside the baton constants); then a 0.8 s
    // crossing on the rifle actor, host and client: Jump enters on the first frame at
    // JumpTakeoffNormalizedTime, the controller/avatar pair never changes, the traversal latch holds,
    // the weapon renderers stay enabled, and the crossing ends at the rifle clip's measured landing
    // (within 0.03). A contracts bundle without Jump fails. Renders jump-0.8s-mid and
    // jump-rifle-mid-front/-side/-q34 of the rifle actor.
    // Mutations: the pre-S3a swap to the baton pair fails A2 (pair changes, BatonJump committed);
    // Play(state, 0, 0f) in ApplyGuardTraversalAnimation fails its entry.
    private static void RunRifleJumpTiming(Assembly assembly, GameObject prefab, Actor rifle)
    {
        int before = Failures.Count;
        int jumpHash = RifleJumpHash;
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var presentation = assembly.GetType(Ns + "BlacksiteTraversalPresentation", true);
        float takeoff = (float)AccessTools.Field(gear, "JumpTakeoffNormalizedTime").GetValue(null);
        float airtime = (float)AccessTools.Field(gear, "JumpStandingAirtime").GetValue(null);
        float longRate = (float)AccessTools.Method(presentation, "JumpAnimatorSpeed").Invoke(null, new object[] { .8f });
        var probeRoot = UnityEngine.Object.Instantiate(prefab); Owned.Add(probeRoot);
        probeRoot.transform.position = new Vector3(0f, 0f, 720f);
        foreach (var behaviour in probeRoot.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
        var probe = probeRoot.GetComponentInChildren<Animator>(true);
        probe.enabled = true; probe.cullingMode = AnimatorCullingMode.AlwaysAnimate; probe.applyRootMotion = false; probe.Rebind();
        bool hasJump = probe.runtimeAnimatorController != null && probe.HasState(0, jumpHash);
        var clip = hasJump ? probe.runtimeAnimatorController.animationClips.FirstOrDefault(c => c != null && c.name == "BlacksiteRifleJump") : null;
        float length = clip != null ? clip.length : 0f;
        Check(hasJump && length > 0f,
            "#1283 S3a A2: the shipped rifle controller carries its own Jump state on BlacksiteRifleJump (contracts bundle 625ca139);"
            + " a bundle without it is stale, saw state=" + hasJump + " length=" + F(length));
        if (!hasJump || length <= 0f) return;
        var feet = probe.GetComponentsInChildren<Transform>(true)
            .Where(t => t.name == "foot_L" || t.name == "foot_R" || t.name == "toe_L" || t.name == "toe_R").ToArray();
        const int samples = 280;
        const float dip = .03f;
        var rise = new float[samples + 1];
        for (int i = 0; i <= samples && feet.Length > 0; i++)
        {
            probe.Play(jumpHash, 0, i / (float)samples);
            probe.Update(0f);
            float low = float.PositiveInfinity;
            foreach (var foot in feet) low = Mathf.Min(low, probe.transform.InverseTransformPoint(foot.position).y);
            rise[i] = low;
        }
        float standing = rise[0];
        for (int i = 0; i <= samples; i++) rise[i] = standing - rise[i];
        float Cross(int a) => (a - 1 + rise[a - 1] / (rise[a - 1] - rise[a])) / samples;
        float measuredTakeoff = float.NaN, measuredLanding = float.NaN;
        int crouch = Array.FindIndex(rise, r => r < -dip);
        int up = -1;
        if (crouch > 0)
            for (int i = crouch + 1; i <= samples; i++) if (rise[i - 1] < 0f && rise[i] >= 0f) { up = i; break; }
        if (up > 0) measuredTakeoff = Cross(up);
        int landingCrouch = Array.FindLastIndex(rise, r => r < -dip);
        if (up > 0 && landingCrouch > up)
            for (int i = landingCrouch; i > up; i--) if (rise[i - 1] >= 0f && rise[i] < 0f) { measuredLanding = Cross(i); break; }
        var curve = new System.Text.StringBuilder();
        for (int i = 0; i <= samples; i += 10) curve.Append(F(i / (float)samples)).Append(':').Append(F(rise[i])).Append(' ');
        Debug.Log("JUMP_TIMING_RIFLE clip=" + (clip != null ? clip.name : "none") + " length=" + F(length)
            + " measuredTakeoff=" + F(measuredTakeoff) + " measuredLanding=" + F(measuredLanding)
            + " measuredAirtime=" + F((measuredLanding - measuredTakeoff) * length) + "s (baton constants JumpTakeoffNormalizedTime=" + F(takeoff)
            + " landing=" + F(_batonLanding) + " airtime=" + F(_batonAirtime) + ") feet=" + feet.Length + " rise(normalized:local)=" + curve);
        float landing = float.IsNaN(measuredLanding) ? takeoff + airtime / length : measuredLanding;
        Check(!float.IsNaN(measuredLanding), "#1283 S3a A2: the rifle clip's landing is measurable (rise back through standing into the landing crouch)");

        // ---- A2: a 0.8 s crossing on the rifle actor. The ladder harness never resolves the rig binding
        // (and loads no hosted MX16A4), so the authored BlacksiteWeaponRoot is bound for this row only,
        // with a mesh-less probe renderer under it; both are handed back afterwards.
        var rig = Get(rifle.Soldier, "_rigBinding");
        var weaponRootProperty = AccessTools.Property(rig.GetType(), "WeaponRoot");
        var weaponRoot = rifle.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "BlacksiteWeaponRoot");
        Check(weaponRoot != null, "#1283 S3a A2: the rifle actor's soldier visual carries BlacksiteWeaponRoot");
        if (weaponRoot == null) return;
        var authoredRenderers = weaponRoot.GetComponentsInChildren<Renderer>(true).ToDictionary(r => r, r => r.enabled);
        var weaponProbe = new GameObject("FixtureWeaponRendererProbe");
        weaponProbe.transform.SetParent(weaponRoot, false);
        var weaponRenderer = weaponProbe.AddComponent<MeshRenderer>();
        weaponRootProperty.SetValue(rig, weaponRoot);
        try
        {
            foreach (bool authority in new[] { true, false })
            {
                server = authority;
                string peer = rifle.Label + (authority ? " host" : " client");
                void Step(int frames)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        _animation.Invoke(rifle.Soldier, null);
                        _equipment.Invoke(rifle.Soldier, null);
                        rifle.Animator.Update(Dt);
                    }
                }
                void Settle()
                {
                    SetKind(rifle, KindNone);
                    Set(Get(rifle.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", 1f);
                    Step(30);
                }
                Settle();
                var ownController = rifle.Animator.runtimeAnimatorController;
                var ownAvatar = rifle.Animator.avatar;
                SetKind(rifle, KindJump);
                Set(Get(rifle.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", longRate);
                int longFrames = Mathf.RoundToInt(.8f / Dt);
                float begin = float.NaN;
                int entered = -1;
                bool swapped = false, batonJump = false, latched = true, weaponHidden = false;
                for (int f = 1; f <= longFrames; f++)
                {
                    Step(1);
                    var info = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                    // One Update(Dt) has run since the writer entered the state: back it out.
                    if (entered < 0 && info.shortNameHash == jumpHash && !rifle.Animator.IsInTransition(0))
                    { entered = f; begin = info.normalizedTime - Dt * longRate / length; }
                    batonJump |= info.shortNameHash == BatonJumpHash || info.shortNameHash == BatonJumpRunningHash;
                    swapped |= rifle.Animator.runtimeAnimatorController != ownController || rifle.Animator.avatar != ownAvatar;
                    latched &= (bool)Get(rifle.Soldier, "_guardTraversalActive");
                    weaponHidden |= !weaponRenderer.enabled;
                    if (authority && f == longFrames / 2)
                        BlacksitePresentationCapture.ShotAround("jump-0.8s-mid", rifle.Animator.transform, 3f, 1.0f);
                }
                var end = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                Debug.Log("JUMP_TIMING_RIFLE " + peer + " crossing=0.800 rate=" + F(longRate) + " enteredFrame=" + entered
                    + " begin=" + F(begin) + " end=" + F(end.normalizedTime) + " takeoff=" + F(takeoff) + " landing=" + F(landing)
                    + " speed=" + F(rifle.Animator.speed) + " controller=" + rifle.Animator.runtimeAnimatorController.name);
                Check(entered == 1 && Mathf.Abs(begin - takeoff) < .01f && !swapped && !batonJump && latched && !weaponHidden
                        && end.shortNameHash == jumpHash && Mathf.Abs(end.normalizedTime - landing) <= .03f,
                    peer + ": #1283 S3a A2 a rifle member on a 0.8 s hop plays the rifle Jump state with no controller/avatar swap:"
                    + " Jump enters on the first frame at the takeoff " + F(takeoff) + " (within 0.01) and is at the rifle clip's landing "
                    + F(landing) + " (within 0.03) when the crossing ends, with the traversal latch held and the weapon renderers enabled;"
                    + " saw frame " + entered + " at " + F(begin) + ", end state " + end.shortNameHash + " at " + F(end.normalizedTime)
                    + ", swapped=" + swapped + " batonJump=" + batonJump + " latched=" + latched + " weaponHidden=" + weaponHidden);

                // #1283 S3a SF1: a second 0.8 s crossing, so A2's landing measurement is untouched, hit at its
                // midpoint through the production PresentRifleHit (hardStun bypasses the cooldown). The rifle
                // controller stays bound through the jump, so an ungated Hit trigger either cuts Jump (AnyState)
                // or stays pending and flinches at landing. Mutation: removing PresentRifleHit's traversal gate.
                Settle();
                SetKind(rifle, KindJump);
                Set(Get(rifle.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", longRate);
                int hitHash = Animator.StringToHash("Hit");
                bool hasHitTrigger = rifle.Animator.parameters.Any(p => p.nameHash == hitHash && p.type == AnimatorControllerParameterType.Trigger);
                Check(hasHitTrigger, peer + ": #1283 S3a SF1 precondition: the rifle controller carries the Hit trigger, so the hit rows below are not vacuous");
                string StateName(int hash) => hash == jumpHash ? "Jump" : hash == hitHash ? "Hit" : hash == StandingPatrolHash ? "StandingPatrol"
                    : hash.ToString(CultureInfo.InvariantCulture);
                int hitFrame = longFrames / 2, leftJump = -1;
                bool hitLatched = false, sawHit = false;
                string leftTo = "none";
                for (int f = 1; f <= longFrames; f++)
                {
                    if (f == hitFrame)
                    {
                        hitLatched = (bool)Get(rifle.Soldier, "_guardTraversalActive");
                        AccessTools.Method(rifle.Soldier.GetType(), "PresentRifleHit").Invoke(rifle.Soldier, new object[] { true, Time.time });
                    }
                    Step(1);
                    if (f < hitFrame) continue;
                    var info = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                    int next = rifle.Animator.IsInTransition(0) ? rifle.Animator.GetNextAnimatorStateInfo(0).shortNameHash : jumpHash;
                    sawHit |= info.shortNameHash == hitHash || next == hitHash;
                    if (leftJump < 0 && (info.shortNameHash != jumpHash || next != jumpHash))
                    { leftJump = f; leftTo = StateName(info.shortNameHash != jumpHash ? info.shortNameHash : next); }
                }
                var hitEnd = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                bool hitPending = hasHitTrigger && rifle.Animator.GetBool(hitHash);
                if (hasHitTrigger) rifle.Animator.ResetTrigger(hitHash);
                Check(hitLatched && leftJump < 0 && !sawHit && hitEnd.shortNameHash == jumpHash && !hitPending,
                    peer + ": #1283 S3a SF1 a rifle member hit mid-jump keeps the Jump state and no Hit is pending at landing"
                    + " (saw latched=" + hitLatched + " at frame " + hitFrame + "/" + longFrames + ", left Jump at frame " + leftJump
                    + " to " + leftTo + ", Hit entered=" + sawHit + ", end state " + StateName(hitEnd.shortNameHash)
                    + ", Hit trigger present=" + hasHitTrigger + " pending=" + hitPending + ")");
                Settle();

                // #1283 S3a SF1: the takeoff frame. The hit lands after the kind and rate but before the first
                // stepped frame, so the latch is still closed and PresentRifleHit's gate lets the trigger through;
                // opening the jump latch must drop it. Mutation: removing ApplyGuardTraversalAnimation's Hit reset.
                SetKind(rifle, KindJump);
                Set(Get(rifle.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", longRate);
                bool takeoffLatched = (bool)Get(rifle.Soldier, "_guardTraversalActive");
                AccessTools.Method(rifle.Soldier.GetType(), "PresentRifleHit").Invoke(rifle.Soldier, new object[] { true, Time.time });
                bool takeoffArmed = hasHitTrigger && rifle.Animator.GetBool(hitHash);
                int takeoffLeft = -1;
                bool takeoffHit = false;
                string takeoffLeftTo = "none";
                for (int f = 1; f <= longFrames; f++)
                {
                    Step(1);
                    var info = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                    int next = rifle.Animator.IsInTransition(0) ? rifle.Animator.GetNextAnimatorStateInfo(0).shortNameHash : jumpHash;
                    takeoffHit |= info.shortNameHash == hitHash || next == hitHash;
                    if (takeoffLeft < 0 && (info.shortNameHash != jumpHash || next != jumpHash))
                    { takeoffLeft = f; takeoffLeftTo = StateName(info.shortNameHash != jumpHash ? info.shortNameHash : next); }
                }
                var takeoffEnd = rifle.Animator.GetCurrentAnimatorStateInfo(0);
                if (hasHitTrigger) rifle.Animator.ResetTrigger(hitHash);
                Check(!takeoffLatched && takeoffArmed && takeoffLeft < 0 && !takeoffHit && takeoffEnd.shortNameHash == jumpHash,
                    peer + ": #1283 S3a SF1 a hit on the takeoff frame, before the latch, does not cut the Jump (saw latched=" + takeoffLatched
                    + " armed=" + takeoffArmed + " before the first frame, left Jump at frame " + takeoffLeft + "/" + longFrames + " to "
                    + takeoffLeftTo + ", Hit entered=" + takeoffHit + ", end state " + StateName(takeoffEnd.shortNameHash) + ")");
                Settle();
            }
        }
        finally
        {
            weaponRootProperty.SetValue(rig, null);
            UnityEngine.Object.DestroyImmediate(weaponProbe);
            foreach (var pair in authoredRenderers) if (pair.Key != null) pair.Key.enabled = pair.Value;
            server = true;
        }
        if (Failures.Count == before)
            Debug.Log("PASS rifle jump (#1283 S3a A2): a 0.8 s crossing plays the rifle's own Jump from takeoff " + F(takeoff)
                + " to landing " + F(landing) + " on the rifle controller/avatar pair with the weapon shown, host and client.");

        float mid = !float.IsNaN(measuredTakeoff) && !float.IsNaN(measuredLanding) ? (measuredTakeoff + measuredLanding) * .5f : .486f;
        rifle.Animator.Play(jumpHash, 0, mid);
        rifle.Animator.Update(0f);
        BlacksitePresentationCapture.ShotAround("jump-rifle-mid", rifle.Animator.transform, 3f, 1.0f);
        rifle.Animator.Play(StandingPatrolHash, 0, 0f);
        rifle.Animator.Update(0f);
    }

    // #874 S5: both rope directions play BatonRope at the host-published crossing rate, on both
    // loadouts and both peers. 1.43 is 2.600 s of BS_RopeClimb over the 1.82 s 14 m hover rope.
    private static void RunRopeRate(Assembly assembly, Actor baton, Actor rifle, RuntimeAnimatorController traversalController)
    {
        int before = Failures.Count;
        var presentation = assembly.GetType(Ns + "BlacksiteTraversalPresentation", true);
        var speed = AccessTools.Method(presentation, "CrossingAnimatorSpeed");
        float min = (float)AccessTools.Field(presentation, "CrossingSpeedMin").GetValue(null);
        float max = (float)AccessTools.Field(presentation, "CrossingSpeedMax").GetValue(null);
        float Rate(float clip, float crossing) => (float)speed.Invoke(null, new object[] { clip, crossing });
        Check(Mathf.Abs(Rate(2.6f, 1.82f) - 1.4286f) < 1e-3f,
            "#874 S5: the 14 m hover rope plays BS_RopeClimb at 2.600 / 1.82 = 1.4286, saw " + F(Rate(2.6f, 1.82f)));
        Check(Mathf.Abs(Rate(2.6f, 30f) - min) < 1e-4f && Mathf.Abs(Rate(2.6f, .5f) - max) < 1e-4f,
            "#874 S5: a very long rope clamps to " + F(min) + " and a very short one to " + F(max)
            + ", saw " + F(Rate(2.6f, 30f)) + "/" + F(Rate(2.6f, .5f)));

        var clip = traversalController != null
            ? traversalController.animationClips.FirstOrDefault(c => c != null && c.name == "BS_RopeClimb") : null;
        float length = clip != null ? clip.length : 0f;
        Check(length > 0f, "#874 S5: the shipped equipment controller supplies BS_RopeClimb");
        const float rate = 1.43f;
        // Off the rope the clock is the loadout's own: 1 on an uncalibrated controller, role / ReferenceSpeed
        // on a StrideCalibrated one (the shipped rifle controller); the baton's ordinary role clock is 1.
        float reference = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteLocomotionSpeedTable", true), "ReferenceSpeed").GetValue(null);
        foreach (bool authority in new[] { true, false })
        foreach (var actor in new[] { baton, rifle })
        foreach (byte kind in new[] { KindRopeDescend, KindRopeAscend })
        {
            server = authority;
            string peer = actor.Label + (authority ? " host" : " client") + (kind == KindRopeDescend ? " rope-descend" : " rope-ascend");
            void Step(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    _animation.Invoke(actor.Soldier, null);
                    _equipment.Invoke(actor.Soldier, null);
                    actor.Animator.Update(Dt);
                }
            }
            SetKind(actor, KindNone);
            Step(2);
            SetKind(actor, kind);
            // Replication boundary only: the host publishes this rate; both writers must play it.
            Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", rate);
            Step(1);
            for (int frame = 0; frame < 30
                && (actor.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash != BatonRopeHash
                    || actor.Animator.IsInTransition(0)); frame++)
                Step(1);
            var start = actor.Animator.GetCurrentAnimatorStateInfo(0);
            Check(start.shortNameHash == BatonRopeHash, peer + ": the committed state is BatonRope, saw " + start.shortNameHash);
            Check(Mathf.Abs(actor.Animator.speed - rate) < 1e-3f,
                peer + ": Animator.speed is the published crossing rate " + F(rate) + ", saw " + F(actor.Animator.speed));
            Step(18);
            var end = actor.Animator.GetCurrentAnimatorStateInfo(0);
            float playedSeconds = (end.normalizedTime - start.normalizedTime) * length;
            Check(end.shortNameHash == BatonRopeHash && Mathf.Abs(playedSeconds - 18 * Dt * rate) < .015f,
                peer + ": the rope clip advances at the crossing rate, elapsed=" + F(playedSeconds)
                + " expected=" + F(18 * Dt * rate) + " length=" + F(length)
                + " speed=" + F(actor.Animator.speed) + " controller=" + actor.Animator.runtimeAnimatorController.name);
            SetKind(actor, KindNone);
            Set(Get(actor.Soldier, "_crossingPlaybackSpeed"), "m_InternalValue", 1f);
            Step(2);
            float role = (float)AccessTools.Method(actor.Soldier.GetType(), "GetRoleMoveSpeed").Invoke(actor.Soldier, null);
            float handedBack = actor.Animator.speed;
            Check(Mathf.Abs(handedBack - 1f) < 1e-3f || Mathf.Abs(handedBack - role / reference) < 1e-3f,
                peer + ": leaving the rope hands the clock back to the loadout's own (1 or " + F(role / reference) + "), saw " + F(handedBack));
        }
        server = true;
        if (Failures.Count == before)
            Debug.Log("PASS rope clip at the crossing rate (#874 S5): both rope directions play BatonRope at "
                + F(rate) + " on the baton and rifle loadouts, host and client; CrossingAnimatorSpeed(2.6, 1.82)="
                + F(Rate(2.6f, 1.82f)) + ", clamp [" + F(min) + ", " + F(max) + "].");
    }

    // #874 S5 (D3): no falling animation. A lip crossing publishes no pose bit and no traversal
    // kind, so the legs keep playing what they were playing.
    private static void RunNoFallPresentation(Type soldierType, Actor rifle, RuntimeAnimatorController rifleController)
    {
        int before = Failures.Count;
        var crossingType = soldierType.Assembly.GetType(Ns + "BlacksiteShipCrossingKind", true);
        var resolve = AccessTools.Method(soldierType, "ResolveServerTraversalKind");
        object lipKind = resolve?.Invoke(rifle.Soldier, new[] { Enum.Parse(crossingType, "LipDrop"), (object)false });
        Check(lipKind != null && lipKind.ToString() == "None",
            "#874 S5: a lip crossing resolves to BlacksiteTraversalKind.None, saw " + (lipKind ?? "null"));

        // What the host now publishes for a lip crossing: no traversal kind, pose flags clear.
        int lipDrop = Animator.StringToHash("LipDrop"), lipLand = Animator.StringToHash("LipLand");
        bool hasDropping = rifle.Animator.parameters.Any(p => p.name == "Dropping" && p.type == AnimatorControllerParameterType.Bool);
        foreach (bool authority in new[] { true, false })
        {
            server = authority;
            string peer = rifle.Label + (authority ? " host" : " client");
            SetKind(rifle, KindNone);
            var flags = Get(rifle.Soldier, "_poseFlags");
            AccessTools.Field(flags.GetType(), "m_InternalValue").SetValue(flags, (byte)0);
            rifle.Animator.Play("StandingPatrol", 0, 0);
            bool fell = false;
            for (int i = 0; i < 30; i++)
            {
                int state = StepRifle(rifle, 1);
                fell |= state == lipDrop || state == lipLand;
                if (hasDropping) fell |= rifle.Animator.GetBool("Dropping");
            }
            int settled = rifle.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            Check(!fell, peer + ": a lip crossing never reaches LipDrop/LipLand and never raises Dropping");
            Check(settled == StandingPatrolHash, peer + ": a lip crossing leaves the base layer in StandingPatrol, saw " + settled);
        }
        server = true;
        Debug.Log("S5_FINDING shipped rifle controller " + (rifleController != null ? rifleController.name : "null")
            + " carries LipDrop=" + (rifleController != null && ControllerHasState(rifleController, "LipDrop"))
            + " LipLand=" + (rifleController != null && ControllerHasState(rifleController, "LipLand"))
            + " Dropping=" + hasDropping + " (expected False on the promoted bundle since #1271 S7 removed them; this row only reports)");
        if (Failures.Count == before)
            Debug.Log("PASS no fall presentation (#874 S5): a lip crossing is traversal kind None, and 30 rifle frames "
                + "with nothing published stay in StandingPatrol with no LipDrop/LipLand/Dropping on host and client.");
    }

    // #1271 S6 (A3): the ship ladder climb on the shipped rifle soldier. The crossing is the production
    // ship-crossing constructor's, on a hull pitched 6, yawed 37 and rolled 3 degrees so no world axis is
    // the ladder's; it is ticked at 60 Hz, faced by the navigator's own writer (FaceCombatPointAtStep at
    // the stance turn rate, as TickJump does) and its phase published by the host's UpdatePoseFlagsServer.
    // The rung plane is the starboard ladder's (BlacksiteLandingGearPolicy.Ladders[0]: rungs at ship-local
    // x, outward +x) and the expected standoff is the players' LadderNode, 0.55 m out
    // (asset-pipeline/BlacksiteShipBuild.cs). The mount sits 0.3 m along the link's width and the body
    // 1 m off it, so every leg exists. #1283 S4: a synthetic deck leg (0.8 m inboard, then 1.2 m toward the
    // bow) follows the top, the way the board crossing walks to its seat. Mutations it fails on: the
    // two-point chord ({start, end}) leaves the column at 25 % and 75 % of the climb height; a per-segment
    // planar facing follows the tilted column's lean off the rungs; a _ladderPhase pinned to Climbing never
    // publishes Mounting or Dismounting; a crossing that stops at the top never reaches the deck end.
    private static void RunShipLadderAlignment(Assembly assembly, Actor rifle, bool rifleLadder)
    {
        int before = Failures.Count;
        var soldierType = rifle.Soldier.GetType();
        var legType = assembly.GetType(Ns + "BlacksiteLinkCrossing", true);
        var accessType = assembly.GetType(Ns + "BlacksiteLandingAccess", true);
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var tick = AccessTools.Method(legType, "Tick");
        var elapsedOf = AccessTools.Property(legType, "Elapsed");
        var hintOf = AccessTools.Property(legType, "FacingHint");
        var publish = AccessTools.Method(soldierType, "UpdatePoseFlagsServer");
        object navigator = Prop(rifle.Soldier, "Navigator");
        var face = AccessTools.Method(navigator.GetType(), "FaceCombatPointAtStep");
        var jumpField = AccessTools.Field(navigator.GetType(), "_jump");
        float turnRate = (float)AccessTools.Field(assembly.GetType(Ns + "BlacksiteStancePolicy", true), "FacingTurnDegreesPerSecond").GetValue(null);
        object starboard = ((Array)AccessTools.Field(gear, "Ladders").GetValue(null)).GetValue(0);
        float rungX = (float)AccessTools.Field(starboard.GetType(), "Item2").GetValue(starboard);
        float rungZ = (float)AccessTools.Field(starboard.GetType(), "Item3").GetValue(starboard);
        float outward = (float)AccessTools.Field(starboard.GetType(), "Item4").GetValue(starboard);
        float footToDeck = (float)AccessTools.Field(gear, "DefaultFootToDeck").GetValue(null);
        float climbSpeed = (float)AccessTools.Field(gear, "ClimbSpeed").GetValue(null);
        const float nodeOut = .55f, standoffTolerance = .15f, facingTolerance = 10f;

        var hull = new GameObject("S6LadderHull"); Owned.Add(hull);
        hull.transform.SetPositionAndRotation(new Vector3(60f, 0f, 760f), Quaternion.Euler(6f, 37f, 3f));
        Transform ship = hull.transform;
        Vector3 rung = ship.TransformPoint(new Vector3(rungX, 0f, rungZ)), normal = ship.right * outward;
        Vector3 start = ship.TransformPoint(new Vector3(rungX + outward * 1.2f, -footToDeck, rungZ + .3f));
        Vector3 end = ship.TransformPoint(new Vector3(rungX - outward * .55f, 0f, rungZ));
        Vector3 side = Vector3.ProjectOnPlane(ship.forward, Vector3.up).normalized;
        // A4 (#1283 S4): 1 m of walked approach, facing the way it walks, so the mount begins mid-stride.
        Vector3 body = start - side;
        Vector3[] deck = { ship.TransformPoint(new Vector3(rungX - outward * 1.35f, 0f, rungZ)),
                           ship.TransformPoint(new Vector3(rungX - outward * 1.35f, 0f, rungZ + 1.2f)) };
        Vector3 deckEnd = deck[deck.Length - 1], deckWalk = Vector3.ProjectOnPlane(deck[1] - deck[0], Vector3.up).normalized;
        // Render-only (no colliders): the ladder on the hull's rung plane - two rails and a rung every
        // rung pitch from the mount's height to the deck - so the review frames can judge rung contact.
        if (BlacksitePresentationCapture.Enabled)
        {
            void Bar(Vector3 local, Vector3 size)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.transform.SetParent(ship, false);
                bar.transform.localPosition = local;
                bar.transform.localScale = size;
            }
            for (int rail = -1; rail <= 1; rail += 2)
                Bar(new Vector3(rungX, -footToDeck * .5f + .5f, rungZ + rail * .22f), new Vector3(.05f, footToDeck + 1f, .05f));
            // #1271 S7: 0.485 m is the ship LadderShort mesh's rung pitch (Cylinder.001 rungs 0.836 units apart x 0.5805 scale).
            for (float y = -footToDeck + .485f; y <= .01f; y += .485f)
                Bar(new Vector3(rungX, y, rungZ), new Vector3(.035f, .035f, .44f));
        }
        object access = Activator.CreateInstance(accessType);
        AccessTools.Field(accessType, "LadderIndex").SetValue(access, 0);
        float duration = Vector3.Distance(start, end) / climbSpeed;
        object Crossing() => Activator.CreateInstance(legType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { ship, access, start, end, body, Vector3.zero, duration, deck }, null);
        object leg = Crossing();
        Check(Prop(leg, "Kind")?.ToString() == "LadderUp", "#1271 S6: a board crossing on a grounded hull is a LadderUp crossing, saw " + Prop(leg, "Kind"));
        float planned = (float)Prop(leg, "PlannedAirtime"), deckTime = planned - duration;
        // A4: when the Mounting leg begins, found by ticking a twin of the crossing on a scratch transform.
        var scratch = new GameObject("S4MountProbe"); Owned.Add(scratch);
        object twin = Crossing();
        float mountAt = -1f;
        for (int i = 0; i < 2000 && mountAt < 0f; i++)
        {
            bool done = (bool)tick.Invoke(twin, new object[] { scratch.transform, Dt });
            if (Prop(twin, "LadderPhase").ToString() == "Mounting") mountAt = (float)elapsedOf.GetValue(twin);
            else if (done) break;
        }
        Check(mountAt > .1f, "#1283 S4: the crossing walks its 1 m lead leg before the Mounting leg begins, mount at " + F(mountAt) + " s");
        var stateNames = new Dictionary<int, string>();
        foreach (string known in new[] { "StandingPatrol", "LadderMount", "LadderClimb", "LadderTopOut" }) stateNames[Animator.StringToHash(known)] = known;
        if (rifle.Animator.runtimeAnimatorController is AnimatorController editorController)
            foreach (var layer in editorController.layers)
                foreach (var child in layer.stateMachine.states) stateNames[child.state.nameHash] = child.state.name;
        string StateName(int hash) => stateNames.TryGetValue(hash, out string name) ? name : hash.ToString(CultureInfo.InvariantCulture);
        var bothHandsOf = AccessTools.Property(navigator.GetType(), "RequiresBothHands");
        var handOwnerOf = AccessTools.Property(soldierType, "CurrentHandOwner");
        bool hasHandsParameter = rifle.Animator.parameters.Any(p => p.name == "HandsUnavailable");
        // The rifle the hands row watches: a stand-in model (the MX16A4 bridge cannot load headless) installed as the production
        // weapon visual under the prefab's BlacksiteWeaponRoot, so UpdateEquipmentPresentation's own SetActive is the writer.
        var visualType = assembly.GetType(Ns + "BlacksiteSoldierWeaponVisual", true);
        var weaponRoot = rifle.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "BlacksiteWeaponRoot");
        Check(weaponRoot != null, "#1283 S4: the rifle soldier prefab carries a BlacksiteWeaponRoot to seat the stand-in rifle under");
        var rifleModel = GameObject.CreatePrimitive(PrimitiveType.Cube); Owned.Add(rifleModel);
        rifleModel.name = "S4StandInRifle";
        UnityEngine.Object.DestroyImmediate(rifleModel.GetComponent<Collider>());
        rifleModel.transform.SetParent(weaponRoot != null ? weaponRoot : rifle.Root.transform, false);
        rifleModel.transform.localScale = Vector3.one * .15f;
        object savedVisual = Get(rifle.Soldier, "_weaponVisual");
        object standInVisual = Activator.CreateInstance(visualType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rifle.Soldier }, null);
        AccessTools.Field(visualType, "_model").SetValue(standInVisual, rifleModel);
        AccessTools.Field(visualType, "_attachAttempted").SetValue(standInVisual, true);
        // One production presentation frame, in production order (UpdateAnimation, then UpdateEquipmentPresentation).
        // It records what the fixture moved the body since the last frame (planar m over Dt) and the delta UpdateAnimation
        // divides that same displacement by: max(Time.time - _lastAnimationSampleTime, 0.001). Time.time is frozen in this
        // synchronous run, so that delta is 0.001 s, not Dt.
        Vector3 presentedAt = rifle.Root.transform.position;
        float fixtureSpeed = 0f, animationDelta = 0f;
        void Present()
        {
            Vector3 now = rifle.Root.transform.position;
            fixtureSpeed = Vector3.ProjectOnPlane(now - presentedAt, Vector3.up).magnitude / Dt;
            presentedAt = now;
            animationDelta = Mathf.Max(Time.time - (float)Get(rifle.Soldier, "_lastAnimationSampleTime"), .001f);
            _animation.Invoke(rifle.Soldier, null);
            _equipment.Invoke(rifle.Soldier, null);
            rifle.Animator.Update(Dt);
        }
        string FloatParameter(string name)
            => rifle.Animator.parameters.Any(p => p.name == name && p.type == AnimatorControllerParameterType.Float) ? F(rifle.Animator.GetFloat(name)) : "absent";
        // One frame of the A4 evidence: the base-layer state and its blend, every layer's weight, and the hands owners.
        string FrameFields()
        {
            var animator = rifle.Animator;
            var info = animator.GetCurrentAnimatorStateInfo(0);
            bool blending = animator.IsInTransition(0);
            var text = new System.Text.StringBuilder(" state=").Append(StateName(info.shortNameHash)).Append(" nt=").Append(F(info.normalizedTime))
                .Append(" inTransition=").Append(blending)
                .Append(" next=").Append(blending ? StateName(animator.GetNextAnimatorStateInfo(0).shortNameHash) : "-")
                .Append(" transitionNt=").Append(blending ? F(animator.GetAnimatorTransitionInfo(0).normalizedTime) : "-")
                .Append(" layers=");
            for (int layer = 0; layer < animator.layerCount; layer++)
                text.Append(layer == 0 ? "" : ",").Append(animator.GetLayerName(layer)).Append(':').Append(F(animator.GetLayerWeight(layer)));
            return text.Append(" HandsUnavailable=").Append(hasHandsParameter ? animator.GetBool("HandsUnavailable").ToString() : "absent")
                .Append(" RequiresBothHands=").Append(bothHandsOf != null ? bothHandsOf.GetValue(navigator).ToString() : "absent")
                .Append(" CurrentHandOwner=").Append(handOwnerOf != null ? handOwnerOf.GetValue(rifle.Soldier).ToString() : "absent")
                .Append(" rifleModel=").Append(rifleModel.activeInHierarchy)
                .Append(" MoveX=").Append(FloatParameter("MoveX")).Append(" MoveZ=").Append(FloatParameter("MoveZ"))
                .Append(" Speed=").Append(FloatParameter("Speed")).Append(" MoveSpeed=").Append(FloatParameter("MoveSpeed"))
                .Append(" PlanarVelocityX=").Append(FloatParameter("PlanarVelocityX")).Append(" PlanarVelocityY=").Append(FloatParameter("PlanarVelocityY"))
                .Append(" animatorSpeed=").Append(F(animator.speed))
                .Append(" clips=").Append(string.Join(",", animator.GetCurrentAnimatorClipInfo(0)
                    .Select(c => (c.clip != null ? c.clip.name : "null") + ":" + F(c.weight)).ToArray()))
                .Append(" fixtureSpeed=").Append(F(fixtureSpeed)).Append(" Dt=").Append(F(Dt))
                .Append(" animationDelta=").Append(animationDelta.ToString("0.0000", CultureInfo.InvariantCulture))
                .Append(" animationSpeed=").Append(F((float)Get(rifle.Soldier, "_currentMoveSpeed"))).ToString();
        }

        var flags = Get(rifle.Soldier, "_poseFlags");
        byte heldFlags = (byte)Prop(flags, "Value");
        Vector3 savedPosition = rifle.Root.transform.position;
        Quaternion savedRotation = rifle.Root.transform.rotation;
        int mountHash = Animator.StringToHash("LadderMount"), climbHash = Animator.StringToHash("LadderClimb");
        var aimPolicy = assembly.GetType(Ns + "BlacksiteAimPosePolicy", true);
        int carryLayer = rifle.Animator.GetLayerIndex((string)AccessTools.Field(aimPolicy, "CarryLayerName").GetValue(null));
        int aimLayer = rifle.Animator.GetLayerIndex((string)AccessTools.Field(aimPolicy, "AimLayerName").GetValue(null));
        float LayerWeight(int layer) => layer >= 0 ? rifle.Animator.GetLayerWeight(layer) : 0f;
        // #1283 S4 hands row: per published phase, frames seen and frames that break the rule, and the first break.
        var handFrames = new Dictionary<string, int>(); var handBreaks = new Dictionary<string, int>();
        string firstHandBreak = null;
        var phases = new List<string>();
        var line = new System.Text.StringBuilder("S1271_LADDER duration=" + F(duration) + " planned=" + F(planned) + " mountAt=" + F(mountAt));
        float[] marks = { .25f, .5f, .75f };
        string[] topOutNames = { "90", "95", "100", "deck50", "deck100" };
        float[] topOutAt = { .9f * duration, .95f * duration, duration, duration + .5f * deckTime, planned };
        int sampled = 0, climbAt50 = 0, topOut = 0, mountFrame = 0;
        float deckHint = 180f, deckFacing = 180f;
        bool landed = false, mountPlayed = false;
        server = true;
        try
        {
            SetKind(rifle, KindNone);
            rifle.Root.transform.SetPositionAndRotation(body, Quaternion.LookRotation(Vector3.ProjectOnPlane(ship.forward, Vector3.up), Vector3.up));
            Set(rifle.Soldier, "_weaponVisual", standInVisual);
            rifle.Animator.Play("StandingPatrol", 0, 0);
            // A rifleman with no cargo and no target stands at Carry 0 and Aim 0; the fixture's animator starts from the authored
            // Carry 1, so the production writers (DriveAimPose's carry and aim steps) are run until they reach that steady state.
            // The earlier rows leave this soldier's rope/jump controller swap restored, and RestoreGuardTraversalController opens
            // the 0.16 s traversal handback (_carryReleaseUntil = Time.time + TraversalHandbackSeconds). Time.time cannot advance
            // inside one headless call, so that window never closes and the owner reads Releasing forever. It is aged past now,
            // the way 0.16 s of play leaves it; CurrentHandOwner then resolves Weapon through its own production rule.
            Set(rifle.Soldier, "_carryHoldUntil", Time.time - 1f);
            Set(rifle.Soldier, "_carryReleaseUntil", Time.time - 1f);
            int settle = 0;
            for (; settle < 600 && (settle < 5 || LayerWeight(carryLayer) > .001f || LayerWeight(aimLayer) > .001f); settle++) Present();
            Debug.Log("#1283 S4 settle frames=" + settle + FrameFields());
            Check(LayerWeight(carryLayer) <= .001f && LayerWeight(aimLayer) <= .001f,
                "#1283 S4: before the crossing the production writers settle the rifleman to Carry 0 and Aim 0 within 600 frames, saw Carry "
                + F(LayerWeight(carryLayer)) + " Aim " + F(LayerWeight(aimLayer)));
            Check(handOwnerOf.GetValue(rifle.Soldier).ToString() == "Weapon" && rifleModel.activeInHierarchy,
                "#1283 S4: before the crossing the settled rifleman owns his rifle and shows it, saw owner "
                + handOwnerOf.GetValue(rifle.Soldier) + " rifleModel=" + rifleModel.activeInHierarchy);
            jumpField.SetValue(navigator, leg);
            for (int frame = 0; frame < 2000 && !landed; frame++)
            {
                landed = (bool)tick.Invoke(leg, new object[] { rifle.Root.transform, Dt });
                var hint = (Vector3?)hintOf.GetValue(leg);
                if (hint.HasValue)
                    face.Invoke(navigator, new object[] { rifle.Root.transform.position + hint.Value, turnRate, Dt });
                publish.Invoke(rifle.Soldier, new object[] { true });
                Present();
                string phase = Prop(rifle.Soldier, "LadderPhase").ToString();
                if (phases.Count == 0 || phases[phases.Count - 1] != phase) phases.Add(phase);
                int state = rifle.Animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                mountPlayed |= phase == "Mounting" && state == mountHash;
                string owner = handOwnerOf.GetValue(rifle.Soldier).ToString();
                bool walked = phase == "Approaching" || phase == "None";
                bool handsRight = walked ? owner == "Weapon" && rifleModel.activeInHierarchy : owner == "Traversal";
                handFrames[phase] = (handFrames.TryGetValue(phase, out int seen) ? seen : 0) + 1;
                if (!handsRight)
                {
                    handBreaks[phase] = (handBreaks.TryGetValue(phase, out int broke) ? broke : 0) + 1;
                    firstHandBreak = firstHandBreak ?? "frame " + frame + " phase=" + phase + " owner=" + owner + " rifleModel=" + rifleModel.activeInHierarchy;
                }
                float elapsed = (float)elapsedOf.GetValue(leg);
                Vector3 root = rifle.Root.transform.position;
                // Side eye: 4 m out along the hull's length, perpendicular to the rung normal, at the chest
                // (#1271 S7: 2.0 m, the 1.64x-scaled soldier's chest, so hands on the rungs stay in frame).
                Vector3 chest = root + Vector3.up * 2.0f;
                if (mountAt > 0f && elapsed >= mountAt - .1f && elapsed <= mountAt + .3f)
                {
                    Debug.Log("#1283 S4 mount-frame f" + mountFrame.ToString("00") + " frame=" + frame + " t=" + F(elapsed) + " phase=" + phase + FrameFields());
                    BlacksitePresentationCapture.Shot("s4-mount-f" + mountFrame.ToString("00"), chest, chest + side * 4f);
                    // A second angle from outboard along the rung normal: the soldier in profile, so the rifle at the hands shows.
                    if (mountFrame == 0 || mountFrame == 3)
                        BlacksitePresentationCapture.Shot("s4-hands-mount-f" + mountFrame.ToString("00"), chest, chest + normal * 4f);
                    mountFrame++;
                }
                for (; topOut < topOutAt.Length && (landed || elapsed >= topOutAt[topOut]); topOut++)
                {
                    BlacksitePresentationCapture.Shot("s4-topout-" + topOutNames[topOut], chest, chest + side * 4f);
                    if (topOut == 3) BlacksitePresentationCapture.Shot("s4-hands-deck50", chest, chest + normal * 4f);
                    Debug.Log("#1283 S4 topout-frame " + topOutNames[topOut] + " frame=" + frame + " t=" + F(elapsed) + " phase=" + phase + FrameFields());
                    if (topOut == 3) deckHint = hint.HasValue ? Vector3.Angle(hint.Value, deckWalk) : 180f;
                    if (topOut == 4) deckFacing = Vector3.Angle(Vector3.ProjectOnPlane(rifle.Root.transform.forward, Vector3.up), deckWalk);
                }
                // The climb is sampled by height: the approach and mount legs stand at the mount's height.
                if (landed || sampled >= marks.Length || (root.y - start.y) / (end.y - start.y) < marks[sampled]) continue;
                float standoff = Vector3.Dot(root - rung, normal);
                float angle = Vector3.Angle(rifle.Root.transform.forward, -normal);
                float hintAngle = hint.HasValue ? Vector3.Angle(hint.Value, -normal) : 180f;
                string at = Mathf.RoundToInt(marks[sampled] * 100f) + " %";
                line.Append(" | ").Append(at).Append(" standoff=").Append(F(standoff)).Append(" facing=").Append(F(angle))
                    .Append(" hint=").Append(F(hintAngle)).Append(" phase=").Append(phase);
                Check(Mathf.Abs(standoff - nodeOut) <= standoffTolerance,
                    "#1271 S6: at " + at + " of the LadderUp crossing the root stands " + F(standoff) + " m off the rung plane; the players' LadderNode column is "
                    + F(nodeOut) + " m (tolerance " + F(standoffTolerance) + ")");
                Check(angle <= facingTolerance,
                    "#1271 S6: at " + at + " of the LadderUp crossing the body faces the rungs within " + F(facingTolerance) + " degrees, saw "
                    + F(angle) + " (facing hint " + F(hintAngle) + ")");
                BlacksitePresentationCapture.Shot("ladder-climb-" + Mathf.RoundToInt(marks[sampled] * 100f), chest, chest + side * 4f);
                if (sampled == 1) climbAt50 = state;
                sampled++;
            }
            Debug.Log(line.Append(" | phases=").Append(string.Join(">", phases.ToArray())).ToString());
            Check(landed && Vector3.Distance(rifle.Root.transform.position, deckEnd) < 1e-3f,
                "#1283 S4: the LadderUp crossing walks its deck leg and lands on the deck end, " + F(Vector3.Distance(rifle.Root.transform.position, deckEnd)) + " m off");
            Check(sampled == marks.Length, "#1271 S6: the climb is sampled at 25, 50 and 75 % of its height, sampled " + sampled);
            Check(topOut == topOutAt.Length, "#1283 S4: the top-out is sampled at 90/95/100 % of the ladder part and 50/100 % of the deck leg, sampled " + topOut);
            Check(deckHint <= 1f, "#1283 S4: halfway along the deck leg the FacingHint is the leg's own planar travel direction, off by " + F(deckHint) + " degrees");
            Check(deckFacing <= facingTolerance, "#1283 S4: the body ends the deck leg facing its travel direction within " + F(facingTolerance)
                + " degrees, saw " + F(deckFacing));
            int mounting = phases.IndexOf("Mounting"), climbing = phases.IndexOf("Climbing"), dismounting = phases.IndexOf("Dismounting");
            int onDeck = dismounting >= 0 ? phases.IndexOf("None", dismounting) : -1;
            Check(mounting >= 0 && climbing > mounting && dismounting > climbing && onDeck > dismounting,
                "#1283 S4: the host publishes Mounting, Climbing, Dismounting and then None (the deck leg) in that order over the crossing, saw " + string.Join(">", phases.ToArray()));
            Check(firstHandBreak == null && handFrames.ContainsKey("Approaching") && handFrames.ContainsKey("None"),
                "#1283 S4 the rifle is carried on the walked legs and released on the rungs: Weapon owner and the rifle model shown on every Approaching and"
                + " deck-leg (None) frame, Traversal on every Mounting/Climbing/Dismounting frame; frames/broken "
                + string.Join(", ", handFrames.Select(p => p.Key + " " + p.Value + "/" + (handBreaks.TryGetValue(p.Key, out int b) ? b : 0)).ToArray())
                + "; first broken " + (firstHandBreak ?? "none"));
            if (rifleLadder)
            {
                Check(mountPlayed, "#1271 S6: the rifle plays LadderMount while Mounting is published");
                Check(climbAt50 == climbHash, "#1271 S6: the rifle plays LadderClimb at 50 % of the climb height, saw " + climbAt50);
            }
            jumpField.SetValue(navigator, null);
            publish.Invoke(rifle.Soldier, new object[] { true });
            Check(Prop(rifle.Soldier, "LadderPhase").ToString() == "None",
                "#1271 S6: the ladder phase clears once the crossing is gone, saw " + Prop(rifle.Soldier, "LadderPhase"));
        }
        finally
        {
            jumpField.SetValue(navigator, null);
            SetKind(rifle, KindNone);
            Set(rifle.Soldier, "_weaponVisual", savedVisual);
            AccessTools.Field(flags.GetType(), "m_InternalValue").SetValue(flags, heldFlags);
            rifle.Root.transform.SetPositionAndRotation(savedPosition, savedRotation);
        }
        if (Failures.Count == before)
            Debug.Log("PASS ship ladder alignment (#1271 S6, #1283 S4): the LadderUp crossing climbs the players' LadderNode column " + F(nodeOut)
                + " m off the rungs of a tilted hull, faces the rungs within " + F(facingTolerance) + " degrees at 25/50/75 % of the climb, walks the deck leg"
                + " facing its travel direction onto the deck end, and the host publishes " + string.Join(">", phases.ToArray()) + ".");
    }

    private static bool ControllerHasState(RuntimeAnimatorController controller, string state)
    {
        var probeRoot = new GameObject("NoFallStateProbe"); Owned.Add(probeRoot);
        var probe = probeRoot.AddComponent<Animator>();
        probe.runtimeAnimatorController = controller;
        probe.Rebind();
        return probe.HasState(0, Animator.StringToHash(state));
    }

    private static Actor Build(Type soldierType, Type rigType, GameObject prefab, byte loadout, string label)
    {
        var actor = new Actor { Label = label };
        actor.Root = new GameObject("LadderPresentation_" + label.Replace(' ', '_'));
        Owned.Add(actor.Root);
        actor.Root.transform.position = new Vector3(0f, 0f, 900f + Owned.Count * 6f);
        actor.Soldier = (EnemyAI)actor.Root.AddComponent(soldierType);
        var net = actor.Root.AddComponent<NetworkObject>();
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 9100UL + (ulong)Owned.Count);
        AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(actor.Soldier, 9100UL + (ulong)Owned.Count);
        Set(actor.Soldier, "_index", Owned.Count);
        foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (field.FieldType == typeof(UnityEngine.AI.NavMeshPath) && field.GetValue(actor.Soldier) == null)
                field.SetValue(actor.Soldier, new UnityEngine.AI.NavMeshPath());
        var spawn = Get(actor.Soldier, "_spawnState"); var spawnState = Prop(spawn, "Value");
        Set(spawnState, "IsConfigured", true); Set(spawnState, "Equipment", loadout);
        Set(spawnState, "MemberIndex", Owned.Count);
        AccessTools.Field(spawn.GetType(), "m_InternalValue").SetValue(spawn, spawnState);

        var visual = UnityEngine.Object.Instantiate(prefab);
        visual.transform.SetParent(actor.Root.transform, false);
        foreach (var behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
        actor.Animator = visual.GetComponentInChildren<Animator>(true);
        actor.Animator.enabled = true;
        actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        actor.Animator.applyRootMotion = false;
        Set(actor.Soldier, "_rigBinding", actor.Root.AddComponent(rigType));
        Set(actor.Soldier, "_animator", actor.Animator);
        Set(actor.Soldier, "_initialized", true);
        actor.Soldier.isOutside = true; actor.Soldier.isEnemyDead = false;
        return actor;
    }

    // A controller carrying the named states, built from a real clip so normalized time is real.
    private static RuntimeAnimatorController Authored(string name, string[] plain, AnimationClip clip, string[] jump = null)
    {
        var controller = new AnimatorController { name = name };
        OwnedAssets.Add(controller);
        controller.AddLayer("Base Layer");
        foreach (string parameter in new[] { "Speed", "MoveX", "MoveZ" }) controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
        foreach (string parameter in new[] { "Carrying", "CarryTwoHanded", "Dead", "Climbing" }) controller.AddParameter(parameter, AnimatorControllerParameterType.Bool);
        foreach (string parameter in new[] { "Signal", "Radio" }) controller.AddParameter(parameter, AnimatorControllerParameterType.Trigger);
        var machine = controller.layers[0].stateMachine;
        // #991: plain layer-0 states, no transitions and no parameters, exactly as
        // asset-pipeline/BlacksiteEquipmentBuild.cs authors them; the jump states likewise.
        foreach (string state in jump == null ? plain : plain.Concat(jump))
        { var added = machine.AddState(state); added.motion = clip; added.writeDefaultValues = true; OwnedAssets.Add(added); }
        return controller;
    }
}
