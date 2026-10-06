using System;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

// #874 S10.2. Drives the built player sight test against real physics: a real soldier component,
// a real player capsule with a real gameplay camera, real occluders on the real query mask.
// #1293 R1: the sight SAMPLER is the member's own perception pass (PerceiveServer) over a
// fixture-owned squad table, and the consumer boolean is the member's sight bit on the contact's
// row. Fixture boundaries: the diagnostics gate and the server-authority gate are forced open so the
// [UAT][Sighting] line contract itself can be read, and the pass clock is the `now` the fixture
// hands the pass, because a headless editor frame cannot advance Time.time between two calls.
public static class BlacksiteSightChecks
{
    private static bool captured;
    private static bool captureVisible, captureGrace;
    private static float captureDistance, captureDot;
    private static string captureRays, captureTarget;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }

    // Prefix on the built diagnostic entry point: records the line the runtime would have printed
    // and prints nothing. `rays` and `grace` are the two Stage 10 appended keys.
    private static bool Sighting(string target, bool visible, float distance, float dot, string rays, bool? grace)
    {
        // The pass samples every enemy too; this fixture's contact is its one player.
        if (target == null || !target.StartsWith("player:", StringComparison.Ordinal)) return false;
        captured = true; captureTarget = target; captureVisible = visible;
        captureDistance = distance; captureDot = dot;
        captureRays = rays ?? "none"; captureGrace = grace ?? false;
        return false;
    }

    public static void Run(Assembly assembly, Harmony parent, EnemyAI template)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var harmony = new Harmony(parent.Id + ".sight");
        var owned = new List<GameObject>();
        var soldierType = template.GetType();
        var perception = assembly.GetType(ns + "BlacksitePerceptionDiagnostics", true);
        var diagnostics = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        var worldClass = assembly.GetType(ns + "BlacksiteWorldClass", true);
        var policy = assembly.GetType(ns + "BlacksiteSightPolicy", false);
        var oldRound = StartOfRound.Instance;
        GameObject Make(string name) { var go = new GameObject(name); owned.Add(go); return go; }
        try
        {
            foreach (var type in new[] { typeof(PlayerControllerB), typeof(StartOfRound) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                {
                    var method = AccessTools.Method(type, lifecycle);
                    if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteSightChecks), nameof(Skip)));
                }
            var round = Make("SightFixtureRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Layer 11 is the fixture's world geometry, layer 3 is Player. Both are in the query
            // mask so the "the first hit must be this player" rule is actually exercised.
            round.collidersAndRoomMaskAndDefault = (1 << 11) | (1 << 3);

            var actor = (EnemyAI)Make("SightActor").AddComponent(soldierType);
            actor.transform.SetPositionAndRotation(new Vector3(900, 0, 900), Quaternion.LookRotation(Vector3.forward));
            AccessTools.Field(soldierType, "_index").SetValue(actor, 2);
            // #1293 R1: a member set up to look (initialized, configured, combat-alive) whose eyes are
            // slot 0 of the fixture's table, standing outside with its contact.
            actor.isOutside = true;
            AccessTools.Property(soldierType, "PerceptionSlot").SetValue(actor, 0);
            AccessTools.Field(soldierType, "_initialized").SetValue(actor, true);
            var spawn = Get(actor, "_spawnState");
            var spawnValue = Prop(spawn, "Value");
            AccessTools.Field(spawnValue.GetType(), "IsConfigured").SetValue(spawnValue, true);
            AccessTools.Field(spawn.GetType(), "m_InternalValue").SetValue(spawn, spawnValue);

            var playerRoot = Make("SightContact");
            var contact = playerRoot.AddComponent<FixturePlayer>();
            contact.actualClientId = 40; contact.isPlayerControlled = true;
            var body = playerRoot.AddComponent<CapsuleCollider>();
            body.direction = 1; body.center = Vector3.up * 1.2f; body.height = 2.4f; body.radius = .4f;
            playerRoot.layer = 3;
            var head = Make("SightContactCamera");
            head.transform.SetParent(playerRoot.transform, false);
            head.transform.localPosition = Vector3.up * 2.3f;
            contact.gameplayCamera = head.AddComponent<Camera>();
            contact.gameplayCamera.enabled = false;
            void Place(float range) { playerRoot.transform.position = new Vector3(900, 0, 900 + range); Physics.SyncTransforms(); }
            Place(3.5f);

            float eye = ((Vector3)AccessTools.Method(soldierType, "GetEyePosition").Invoke(actor, null)).y
                - actor.transform.position.y;
            var lineOfSightRays = AccessTools.Method(soldierType, "HasLineOfSight",
                new[] { typeof(PlayerControllerB), typeof(string).MakeByRefType() });
            bool Clear(PlayerControllerB player, out string rays)
            {
                var args = new object[] { player, null };
                bool clear = (bool)lineOfSightRays.Invoke(actor, args);
                rays = clear ? (string)args[1] : "none";
                return clear;
            }
            string Rays(PlayerControllerB player) { Clear(player, out string rays); return rays; }

            // ---- S102_SIGHT_LINTEL -------------------------------------------------------
            // A 0.3 m slab at y 2.1 m, half way to a standing contact 3.5 m away. The 2.18 m eye
            // ran level with it for the whole span; a 1.75 m eye still loses the camera ray to it
            // and has to reach the body to see anything at all.
            var lintel = Make("SightLintel");
            lintel.layer = 11;
            lintel.transform.position = new Vector3(900, 2.1f, 901.85f);
            lintel.AddComponent<BoxCollider>().size = new Vector3(4, .3f, .4f);
            Physics.SyncTransforms();
            bool visible = Clear(contact, out _);
            Check(visible, "S102_SIGHT_LINTEL: a standing contact 3.5 m away behind a 0.3 m lintel at 2.1 m must be visible: "
                + $"visible={visible}, rays={Rays(contact)}, eye={eye:0.00}");
            Check(Rays(contact) == "chest", $"S102_SIGHT_LINTEL: the body sample that clears the lintel is the chest, not {Rays(contact)}");
            // The negative control: a full-height wall still blinds every sample.
            lintel.transform.position = new Vector3(900, 1.2f, 901.85f);
            lintel.GetComponent<BoxCollider>().size = new Vector3(4, 2.4f, .4f);
            Physics.SyncTransforms();
            Check(!Clear(contact, out _),
                "S102_SIGHT_LINTEL: three body samples must not see through a full-height wall");
            lintel.SetActive(false); Physics.SyncTransforms();

            // ---- the sight sampler ------------------------------------------------------
            // #1293 R1: one pass of the member's eyes per sample. The RAW sample is what the pass
            // records on [UAT][Sighting] (visible=, read off the built NoteSighting entry with
            // diagnostics and authority forced open); the answer is the member's sight bit on the
            // contact's row, which Unseen keeps only inside the sight grace.
            harmony.Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), prefix: new HarmonyMethod(typeof(BlacksiteSightChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteSightChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(perception, "NoteSighting"), prefix: new HarmonyMethod(typeof(BlacksiteSightChecks), nameof(Sighting)));
            round.allPlayerScripts = new PlayerControllerB[] { contact };
            object world = Activator.CreateInstance(worldType, true);
            var perceive = AccessTools.Method(soldierType, "PerceiveServer");
            var tryGet = AccessTools.Method(worldType, "TryGet");
            Check(perceive != null && tryGet != null, "#1293 R1: the member's perception pass and the table's TryGet are reachable");
            object RowOf(object table)
            {
                var args = new object[] { contact.NetworkObjectId, null };
                return (bool)tryGet.Invoke(table, args) ? args[1] : null;
            }
            float clock = Time.time;
            bool Sample(float now, out bool raw, out bool grace)
            {
                captured = false;
                perceive.Invoke(actor, new object[] { world, now });
                raw = captured && captureVisible;
                grace = captured && captureGrace;
                var row = RowOf(world);
                return row != null && (bool)Call(row, "SeenByMember", 0);
            }

            // ---- S102_SIGHT_HYSTERESIS ---------------------------------------------------
            // Once acquired, the member's own sight bit on the contact's row is what makes the
            // release range the keep range (#1293 R1; it was the member's exact anchor). `visible=`
            // on the line is the RAW sample, which is what the score script counts, so the
            // assertion is on the raw sample and not on the graced answer.
            const float low = 14.9f, high = 15.2f, walk = 4.6f, tick = .10f;
            float range2 = low; int direction = 1;
            Place(range2);
            Check(Sample(clock, out bool acquired, out _) && acquired, "S102_SIGHT_HYSTERESIS: the contact is acquired at 14.90 m");
            bool previous = acquired; int transitions = 0;
            for (int step = 0; step < 50; step++)
            {
                float remaining = walk * tick;
                while (remaining > 1e-5f)
                {
                    float room = direction > 0 ? high - range2 : range2 - low;
                    if (room <= 1e-5f) { direction = -direction; continue; }
                    float advance = Mathf.Min(remaining, room);
                    range2 += direction * advance; remaining -= advance;
                }
                Place(range2);
                clock += tick;
                Sample(clock, out bool rawSample, out _);
                if (rawSample != previous) transitions++;
                previous = rawSample;
            }
            Check(transitions == 0, "S102_SIGHT_HYSTERESIS: a contact oscillating across 14.90 to 15.20 m at 4.6 m/s produces zero "
                + $"visible transitions in 5 s once acquired: transitions={transitions}, keepRange="
                + (policy != null ? ((float)AccessTools.Field(policy, "VisionKeepRange").GetValue(null)).ToString("0.00") : "15.00"));

            // ---- S102_SIGHT_GRACE --------------------------------------------------------
            Place(5f);
            clock += 1f;
            captured = false;
            Check(Sample(clock, out bool clearRaw, out bool clearGrace) && clearRaw && !clearGrace,
                "S102_SIGHT_GRACE: a clear visual tick is a raw sighting and needs no grace");
            Check(captured && captureVisible && captureRays == "camera" && !captureGrace
                && Mathf.Abs(captureDistance - 5f) < .01f && captureDot > .9f && captureTarget == "player:40",
                $"S102_SIGHT_GRACE: the clear tick prints the raw sample: visible={captureVisible}, rays={captureRays}, grace={captureGrace}");
            lintel.transform.position = new Vector3(900, 1.2f, 902.5f);
            lintel.SetActive(true); Physics.SyncTransforms();
            captured = false;
            Check(Sample(clock + tick, out bool blockedRaw, out bool blockedGrace) && !blockedRaw && blockedGrace,
                "S102_SIGHT_GRACE: one blocked visual tick inside a run of clear ticks does not change the consumer boolean");
            Check(captured && !captureVisible && captureRays == "none" && captureGrace,
                $"S102_SIGHT_GRACE: the blocked tick still records visible=False: visible={captureVisible}, rays={captureRays}, grace={captureGrace}");
            // The grace is a fixed window, not a latch: past it a genuine loss is reported.
            float graceSeconds = (float)AccessTools.Field(policy, "VisualGraceSeconds").GetValue(null);
            Check(!Sample(clock + graceSeconds + .05f, out bool lostRaw, out bool lostGrace) && !lostRaw && !lostGrace,
                $"S102_SIGHT_GRACE: sight is genuinely lost {graceSeconds + .05f:0.00} s after the last raw sighting");
            lintel.SetActive(false); Physics.SyncTransforms();
            Check(Sample(clock + graceSeconds + .15f, out bool recovered, out _) && recovered,
                "S102_SIGHT_GRACE: an unblocked tick reacquires immediately");

            // ---- S102_PREDICTED_POSITION -------------------------------------------------
            // #1293 R1: the last-known point is the contact's row, and the prediction is the row's
            // own PredictedPosition over the velocity its consecutive sightings measured.
            object track = Activator.CreateInstance(worldType, true);
            var saw = AccessTools.Method(worldType, "Saw");
            object playerClass = Enum.Parse(worldClass, "Player");
            Vector3 origin = new Vector3(0, 0, 0);
            for (int sample = 0; sample <= 5; sample++)
                saw.Invoke(track, new object[] { contact.NetworkObjectId, contact, playerClass,
                    origin + Vector3.forward * (walk * sample * tick), true, 1UL, 0, sample * tick });
            object tracked = RowOf(track);
            Check(tracked != null, "S102_PREDICTED_POSITION: five consecutive sightings keep one row of the contact");
            Vector3 last = (Vector3)Get(tracked, "Position");
            Vector3 velocity = (Vector3)Get(tracked, "Velocity");
            Check(Mathf.Abs(velocity.magnitude - walk) < .05f,
                $"S102_PREDICTED_POSITION: five consecutive sightings at 4.6 m/s produce a 4.6 m/s last-known velocity: {velocity.magnitude:0.00}");
            Vector3 half = (Vector3)Call(tracked, "PredictedPosition", .5f + 5 * tick);
            Check(Mathf.Abs(Vector3.Distance(half, last) - 2.3f) < .05f,
                $"S102_PREDICTED_POSITION: 0.5 s unseen predicts 2.30 m ahead of the last known point: {Vector3.Distance(half, last):0.00}");
            Vector3 capped = (Vector3)Call(tracked, "PredictedPosition", 3f + 5 * tick);
            Check(Mathf.Abs(Vector3.Distance(capped, last) - walk) < .05f,
                $"S102_PREDICTED_POSITION: 3 s unseen is capped at one prediction horizon, 4.60 m: {Vector3.Distance(capped, last):0.00}");
            // A refresh no sighting stands behind - a hearing, once the eyes have lost it - carries
            // no motion forward: the point it heard is where the contact is predicted to be.
            Call(track, "Unseen", contact.NetworkObjectId, 0, 1.5f);
            Call(track, "Heard", contact.NetworkObjectId, contact, playerClass, last, true, 1UL, 1.5f);
            Check((Vector3)Get(tracked, "Velocity") == Vector3.zero
                  && (Vector3)Call(tracked, "PredictedPosition", 10f) == last,
                "S102_PREDICTED_POSITION: a heard refresh predicts nothing beyond the point it heard");

            Debug.Log($"PASS sight body sampling (#874 S10.2): three body samples clear a {0.3f:0.0} m lintel a single camera ray "
                + $"could not, from a {eye:0.00} m eye inside the soldier's own capsule; a contact straddling the 15 m boundary at "
                + "4.6 m/s holds its raw sighting for the whole 5 s under a 16 m keep range; one blocked visual tick is graced for "
                + $"{graceSeconds:0.00} s on the consumer boolean while the line still records visible=False, rays=none, grace=True, "
                + "and a genuine loss past the grace is reported; and a last-known point carries a smoothed velocity that predicts "
                + "2.30 m ahead after 0.5 s unseen and is capped at 4.60 m.");
        }
        finally
        {
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
        }
    }
}
