using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #874 S4.3: the crowd separation offset on the compiled squad director, the duty fixture's real
// baked floor and a real soldier transform. Only the claimant tokens are a fixture boundary:
// TryClaimDestination reads the calling member's transform and member index, so one actor moved and
// turned between calls models each claimant exactly as production calls it.
public static class BlacksiteClaimChecks
{
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static float Flat(Vector3 a, Vector3 b)
        => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
    private static Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);

    public static void Run(EnemyAI soldier, object director)
    {
        // #1293 R4: ClaimDestination is now the entrance queue's fixed-argument wrapper; the
        // navigator's own TryClaimDestination carries the exact flag and acceptance radius, so the
        // claim is read from its out point.
        var claim = AccessTools.Method(director.GetType(), "TryClaimDestination");
        float MaxClaimOffset = (float)AccessTools.Field(
            director.GetType().Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteArrivalPolicy", true),
            "MaxClaimOffset").GetValue(null);
        // #874 Q1: the fifth argument is the acceptance radius; the crowd geometry below runs under
        // the arrival table's widest ring, and the refusal check at the end under a tighter one.
        Vector3 Claim(ulong token, Vector3 destination, bool exact = false, float acceptance = -1f)
        {
            var args = new object[] { soldier, token, destination, exact,
                acceptance >= 0f ? acceptance : MaxClaimOffset, null };
            claim.Invoke(director, args);
            return (Vector3)args[5];
        }
        var claims = (IDictionary)Get(director, "_destinationClaims");
        Vector3 post = new Vector3(100f, 0f, 100f);
        Vector3 east = Vector3.right, west = -Vector3.right, north = Vector3.forward;
        Vector3 savedPosition = soldier.transform.position;
        Quaternion savedRotation = soldier.transform.rotation;
        const ulong peerToken = 9001, walkerToken = 9002, joinerToken = 9003, exactToken = 9004, onPointToken = 9005;
        try
        {
            claims.Clear();
            // The shared-destination window is the reservation contract and is unchanged by this unit;
            // the separation geometry inside it is what changed.
            Check((float)AccessTools.Field(director.GetType(), "SharedDestinationThreshold").GetValue(null) == 1.1f,
                "shared destination threshold stays 1.1 m");

            soldier.transform.position = post + east * 3f;
            soldier.transform.rotation = Quaternion.LookRotation(west);
            Vector3 peer = Claim(peerToken, post);
            Check(Flat(peer, post) < .05f, "the first claimant on a free rendezvous post keeps the requested point");

            // A guard leg re-issued ten times across a simulated three seconds while the member turns
            // 180 degrees between issues. The claimant set and the requested point never change, so
            // the adjusted point must not move at all.
            soldier.transform.position = post + west * 3f;
            soldier.transform.rotation = Quaternion.LookRotation(east);
            Vector3 first = Claim(walkerToken, post);
            float worst = 0f;
            for (int issue = 1; issue <= 10; issue++)
            {
                soldier.transform.rotation = Quaternion.LookRotation(issue % 2 == 0 ? east : west);
                worst = Mathf.Max(worst, Flat(Claim(walkerToken, post), first));
            }
            Check(worst < .05f,
                "a re-issued claim on an unchanged claimant set returns the same point while the member turns, moved "
                + worst.ToString("0.00") + " m");

            // Two agent radii (0.45 m each, BlacksiteNavigator.ConfigureAgent) is the centre spacing at
            // which two standing bodies just clear each other.
            Check(Mathf.Abs(Flat(first, post) - .90f) < .05f,
                "one overlapping claimant is displaced two agent radii, was " + Flat(first, post).ToString("0.00") + " m");
            Check(Vector3.Dot(Flat(first - post).normalized, west) > .95f,
                "the displacement runs along the claimant's own world approach bearing");

            soldier.transform.position = post + east * 3f;
            soldier.transform.rotation = Quaternion.LookRotation(north);
            Vector3 peerAdjusted = Claim(peerToken, post);
            Check(Vector3.Dot(peerAdjusted - post, east) > 0f && Vector3.Dot(first - post, east) < 0f
                && Flat(peerAdjusted, first) > 1.7f,
                "two members claiming one post from opposite sides take opposite, world-fixed sides");

            // Ten seconds of guard ticks at the 0.45 s decision cadence: the member walks toward its own
            // adjusted point and turns to face it, the peer re-claims its point, and the claimant set
            // never changes. Nothing may cross the navigator's one-metre re-issue hysteresis.
            Vector3 issued = first;
            Vector3 side = Flat(first - post).normalized;
            Vector3 walker = post + west * 3f;
            int reissues = 0, flips = 0;
            for (int tick = 0; tick < 22; tick++)
            {
                soldier.transform.position = post + east * 3f;
                Claim(peerToken, post);
                walker = Vector3.MoveTowards(walker, issued, 3.6f * .45f);
                soldier.transform.position = walker;
                Vector3 facing = Flat(issued - walker);
                soldier.transform.rotation = Quaternion.LookRotation(facing.sqrMagnitude > .0001f ? facing : east);
                Vector3 next = Claim(walkerToken, post);
                if (Flat(next, issued) >= 1f) reissues++;
                if (Vector3.Dot(Flat(next - post), side) < 0f) flips++;
                issued = next;
            }
            Check(reissues == 0 && flips == 0,
                "a ten-second guard leg on a shared post is issued once and never alternates sides, re-issues="
                + reissues + ", sideFlips=" + flips);

            // A third claimant joins: the point may move once, must then hold, and must not swap sides.
            soldier.transform.position = post + north * 3f;
            soldier.transform.rotation = Quaternion.LookRotation(-north);
            Claim(joinerToken, post);
            soldier.transform.position = walker;
            Vector3 afterJoin = Claim(walkerToken, post);
            Vector3 settled = Claim(walkerToken, post);
            Check(Flat(settled, afterJoin) < .05f, "a joined claimant is absorbed by exactly one recompute");
            Check(Vector3.Dot(Flat(afterJoin - post), side) > 0f, "a joining claimant cannot flip an existing claim's side");
            Check(Mathf.Abs(Flat(afterJoin, post) - 1.35f) < .05f,
                "a second overlapping claimant widens the ring by one agent radius, was "
                + Flat(afterJoin, post).ToString("0.00") + " m");

            // An exact claim is published so peers space away from the lane, and its owner keeps the
            // spot its action's reach contract was validated against.
            soldier.transform.position = post + east * 3f;
            Vector3 exactPoint = Claim(exactToken, post, true);
            Check(exactPoint == post, "an exact claim returns the requested point unchanged");
            Check(claims.Contains(exactToken), "an exact claim is still published");

            // A member standing on the contested point has no approach bearing; the fallback is its own
            // member index around the crew ring, which cannot follow facing either.
            soldier.transform.position = post;
            soldier.transform.rotation = Quaternion.LookRotation(east);
            Vector3 onPoint = Claim(onPointToken, post);
            claims.Remove(onPointToken);
            soldier.transform.rotation = Quaternion.LookRotation(west);
            Vector3 onPointAgain = Claim(onPointToken, post);
            Check(Flat(onPoint, post) > .5f, "a claimant standing on a contested point is still displaced");
            Check(Flat(onPoint, onPointAgain) < .05f, "the member-index fallback bearing does not follow facing");

            // #874 Q1: a displacement is never handed back outside the caller's acceptance radius.
            // The walker's claim is latched 1.35 m off the post; a goal that leaves only 0.5 m of
            // room gets the requested point back, latched or not, and the claim stays published.
            soldier.transform.position = walker;
            Vector3 tight = Claim(walkerToken, post, false, .5f);
            Check(Flat(tight, post) < .05f,
                "a latched 1.35 m claim is refused under a 0.50 m acceptance radius, handed back "
                + Flat(tight, post).ToString("0.00") + " m");
            Check(claims.Contains(walkerToken), "a refused displacement still publishes the claim");
            Vector3 roomy = Claim(walkerToken, post);
            Check(Flat(roomy, post) <= MaxClaimOffset + .05f,
                "under the table's widest ring the claim never exceeds MaxClaimOffset, was " + Flat(roomy, post).ToString("0.00") + " m");

            // #1293 R3: a claim has no lifetime; an event lets it go. The member's own claim is held
            // across the other claimants' calls, and ReleaseDestinationClaim (its goal dropped) removes
            // it without touching theirs.
            ulong ownToken = (ulong)AccessTools.Method(director.GetType(), "GetToken").Invoke(null, new object[] { soldier });
            soldier.transform.position = post + north * 6f;
            Claim(ownToken, post + north * 6f);
            soldier.transform.position = post + east * 3f;
            Claim(peerToken, post);
            Check(claims.Contains(ownToken), "a claim is held across another claimant's call with no refresh of its own");
            AccessTools.Method(director.GetType(), "ReleaseDestinationClaim").Invoke(director, new object[] { soldier });
            Check(!claims.Contains(ownToken) && claims.Contains(peerToken),
                "ReleaseDestinationClaim drops the member's own claim and no other");

            Debug.Log("PASS crowd claim offset (#874 S4.3, Q1 acceptance; #1293 R3 claims released by event)");
        }
        finally
        {
            claims.Clear();
            soldier.transform.position = savedPosition;
            soldier.transform.rotation = savedRotation;
        }
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    // #1293 R3: a claim is held until an event lets it go, so a member that claims its point once
    // and walks a long leg with no re-issue still holds that point when it arrives. Real frames on
    // a fixed 0.1 s capture step: the walker claims a free point through TryClaimDestination (the
    // navigator's own claim), walks to it for HeldSeconds with no further call, and a squadmate
    // claiming the same point is then displaced exactly as it is against the walker's fresh claim.
    // The director is the production type on no mission (a claim reads none of it); the soldier is
    // disabled, because only its transform is read. Runs in -Check Backup.
    private const float HeldSeconds = 6f;

    public static async Task RunHeldThroughWalk(Assembly assembly)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
        var tryClaim = AccessTools.Method(directorType, "TryClaimDestination");
        Check(tryClaim != null, "#1293 R3: the director's TryClaimDestination is reachable");
        float acceptance = (float)AccessTools.Field(assembly.GetType(ns + "BlacksiteArrivalPolicy", true),
            "MaxClaimOffset").GetValue(null);
        Vector3 post = new Vector3(200f, 0f, 200f);
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(post + Vector3.down * .1f, Quaternion.identity, Vector3.one),
            size = new Vector3(30f, .2f, 30f), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(post, new Vector3(40f, 10f, 40f)), Vector3.zero, Quaternion.identity);
        Check(data != null, "#1293 R3: the held-claim floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        var host = new GameObject("HeldClaimSoldier");
        float savedCapture = Time.captureDeltaTime;
        try
        {
            host.transform.position = post;
            var soldier = (Behaviour)host.AddComponent(assembly.GetType(ns + "BlacksiteSoldierAI", true));
            soldier.enabled = false;
            object director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { null }, null);
            var claims = (IDictionary)Get(director, "_destinationClaims");
            const ulong walkerToken = 9101, squadmateToken = 9102;
            Vector3 walkerFrom = post - Vector3.right * 12f, squadmateFrom = post + Vector3.right * 3f;
            bool Claim(ulong token, Vector3 from, out Vector3 claimed)
            {
                host.transform.position = from;
                host.transform.rotation = Quaternion.LookRotation(Flat(post - from).normalized);
                var args = new object[] { soldier, token, post, false, acceptance, null };
                bool accepted = (bool)tryClaim.Invoke(director, args);
                claimed = (Vector3)args[5];
                return accepted;
            }

            Check(Claim(walkerToken, walkerFrom, out Vector3 walker) && Flat(walker, post) < .05f,
                "#1293 R3: the walker's claim on a free point keeps the requested point");
            bool freshAccepted = Claim(squadmateToken, squadmateFrom, out Vector3 fresh);
            Check(freshAccepted && Flat(fresh, post) > .5f,
                "#1293 R3: against the walker's fresh claim the squadmate is displaced, accepted=" + freshAccepted
                + ", handed " + Flat(fresh, post).ToString("0.00") + " m off the point");
            claims.Remove(squadmateToken);

            // The walk: 12 m at the 3.6 m/s role speed, then standing on the point, with no call
            // from the walker for the whole wait.
            Time.captureDeltaTime = .1f;
            await NextFrame();
            float start = Time.time;
            host.transform.position = walkerFrom;
            for (int frame = 0; frame < 600 && Time.time - start < HeldSeconds; frame++)
            {
                host.transform.position = Vector3.MoveTowards(host.transform.position, post, 3.6f * Time.deltaTime);
                await NextFrame();
            }
            float elapsed = Time.time - start;
            Check(elapsed >= HeldSeconds, "#1293 R3: the held-claim wait must run " + HeldSeconds
                + " s of play-mode time, ran " + elapsed.ToString("0.00") + " s");

            Check(claims.Contains(walkerToken), "#1293 R3: " + elapsed.ToString("0.0")
                + " s after the walker's only claim, with no re-issue, the claim is still published");
            bool lateAccepted = Claim(squadmateToken, squadmateFrom, out Vector3 late);
            Check(lateAccepted && Flat(late, post) > .5f && Flat(late, fresh) < .05f,
                "#1293 R3: " + elapsed.ToString("0.0") + " s after the walker's only claim, with no re-issue, a squadmate "
                + "claiming its point must be displaced exactly as against the fresh claim; accepted=" + lateAccepted
                + ", handed " + Flat(late, post).ToString("0.00") + " m off the point and "
                + Flat(late, fresh).ToString("0.00") + " m from the fresh answer");
            Debug.Log("PASS held destination claim (#1293 R3): a claim made once is still held, and still displaces a "
                + "squadmate, " + elapsed.ToString("0.0") + " s later with no re-issue");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            UnityEngine.Object.DestroyImmediate(host);
            mesh.Remove();
            UnityEngine.Object.DestroyImmediate(data);
        }
    }
}
