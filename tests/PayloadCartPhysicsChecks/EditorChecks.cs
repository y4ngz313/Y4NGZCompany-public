using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Y4NGZCompany.Contracts.Payload;

public static class PayloadCartPhysicsChecks
{
    private static readonly List<GameObject> Objects = new List<GameObject>();
    private static readonly List<string> Results = new List<string>();
    private static int Failed;
    public static void Run()
    {
        Check("fresh contacts disappear within the same render frame", FreshContacts);
        Check("held cart locks at a cliff and a released one still falls recoverably", Cliff);
        Check("held cart locks at a ledge and resumes away from it", LedgeResume);
        Check("NPC held cart stops at a ledge through the motor", NpcLedge);
        Check("the cart motor stops at a jamb and resumes when it clears", NpcCartBlockAndResume);
        Check("three-wheel cart can reverse away from the lip while held", ThreeWheelLedge);
        Check("released cart keeps falling beyond old eight second timeout", LongFall);
        Check("full volume stops at a thin wall", Wall);
        Check("cart slides along an oblique wall", Slide);
        Check("held cart accelerates, then coasts at rolling drag when the input is released", Drive);
        Check("rotation cannot sweep the cage through a doorway jamb", Turn);
        Check("small stairs climb with grounded wheel support", Stairs);
        Check("grounded slope rolls continuously", Slope);
        Check("single axle support releases the pusher", PartialSupport);
        Check("airborne cart cannot be reattached", AirborneGrab);
        Check("remote input rejects other senders and non-finite commands", InputAuthority);
        Check("stale remote input stops requesting drive", StaleInput);
        Check("NPC loses support through the same motor", NpcFall);
        Check("runaway-disabled carts still fall", DisabledRunawayFall);
        Check("reverse brakes through zero before accelerating backward", Reverse);
        Check("high speed falling cannot tunnel through a thin floor", ThinLanding);
        Check("handle height difference on slopes does not block driving", HandleHeight);
        Check("spawn gate rejects a pose touching a pillar and accepts open floor", SpawnGate);
        Check("a held cart caught on a door jamb shifts clear under drive input without its box entering the wall", UnstickDoorJamb);
        Check("a held cart overlapping a wall is pushed back out under drive input and never goes deeper", UnstickOverlap);
        Check("the unstick nudge refuses a shift that would hang a wheel over a ledge", UnstickLedge);
        Check("a held cart straddling a stair landing .03 m inside its rail moves .3 m under reverse input without entering the landing post", StairRailOverlap);
        Check("a held cart wedged .02 m under a slab at a stair landing backs out under reverse input, never deeper and never into the rail", () => StairWedge(.02f));
        Check("a held cart wedged .05 m under a slab at a stair landing backs out under reverse input, never deeper and never into the rail", () => StairWedge(.05f));
        Check("a held cart yawed 50 deg with its front corner 1 cm off a long wall slides .3 m along it from rest under drive input, never stalling .1 s and never entering it", GlancingWallSlide);
        Check("a held cart wedged diagonally 1 cm between a wall and a rail slides .3 m along each from rest under drive and reverse input, never stalling .1 s and never entering either", GlancingWallRailWedge);
        Check("a held cart pushed square into a wall stalls, backs away steering at the normal ramp, and gains no more than .15 m/s plus that ramp when the wall goes", SquarePushNoLurch);
        Check("V2 bounds stop at a low lintel and clear the narrower padded side", V2Bounds);
        Check("magnet pull eases a cart from rest to the pull speed and onto the dock radius with no slope gravity", MagnetPullSlope);
        Check("magnet-pulled cart stops at a ledge instead of rolling off", MagnetPullLedge);
        Check("magnet dock lifts and turns the cart onto the magnet, plate on the dock, without touching it", MagnetDockClear);
        Check("magnet dock stalls under a slab across its path and the box never passes it", MagnetDockBlocked);
        Check("held cart drives along a walkway floored only by the Railing layer", RailingWalkway);
        Check("a Railing-layer panel stops the cart's sweep", RailingPanel);
        Check("hop follows the pusher's height at two different apexes and lands grounded and held", HopFollowsPusherHeight);
        Check("hop never takes the cart below its wheels' support when the pusher drops below takeoff", HopSupportClamp);
        Check("hop requests from another client, an un-attached cart, or during a hop are refused", HopRefusals);
        Check("hop under a low ceiling stops at the ceiling and comes down grounded and held", HopOverheadObstruction);
        Check("hop with the pusher held up releases him after the 1.5 s grace and the cart falls", HopGraceTimeout);
        Check("armed hop request whose pusher never rises expires and a later rise does not lift the cart", HopArmedTimeout);
        Check("pusher more than 3 m above the handle is released while 2.9 m keeps the cart", HopVerticalSeparation);
        Check("owner lift follows the pusher's rise less the replicated root, stops at a ceiling and ends on landing", OwnerLift);
        Check("a second jump after an elevated landing lifts the visual from its own takeoff, not the first jump's", OwnerLiftRestartsOnElevatedLanding);
        Check("wheel probes read the same floor whether or not the visual child is lifted", WheelProbesIgnoreVisualLift);
        string report = string.Join("\n", Results) + $"\nFailures: {Failed}\n";
        File.WriteAllText(Path.Combine(Application.dataPath, "../results.txt"), report);
        Debug.Log(report);
        EditorApplication.Exit(Failed == 0 ? 0 : 1);
    }
    private static void Check(string name, Action test)
    {
        foreach (var obj in Objects) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
        Objects.Clear(); PayloadCartGroundSampler.ResetSessionCaches();
        Y4NGZCompany.Bootstrap.ContractsBootstrap.PayloadBalance.RunawayEnabled.Value = true;
        try { test(); Results.Add("PASS " + name); }
        catch (Exception e) { Failed++; Results.Add("FAIL " + name + ": " + e.Message); }
    }
    private static void Assert(bool value, string why) { if (!value) throw new Exception(why); }
    private static GameObject Box(Vector3 position, Vector3 size, float pitch = 0f, int layer = 0)
    {
        var obj = new GameObject("test geometry"); Objects.Add(obj); obj.layer = layer;
        obj.transform.position = position; obj.transform.rotation = Quaternion.Euler(pitch, 0, 0);
        obj.AddComponent<BoxCollider>().size = size; Physics.SyncTransforms(); return obj;
    }
    private static PayloadCartController Cart(Vector3 position)
    {
        var obj = new GameObject("test cart"); Objects.Add(obj); obj.transform.position = position;
        foreach (float x in new[] { -.299f, .299f }) foreach (float z in new[] { -.5635f, .5635f })
        { var wheel = new GameObject("wheel"); wheel.transform.SetParent(obj.transform); wheel.transform.localPosition = new Vector3(x, 0, z); }
        var cart = obj.AddComponent<PayloadCartController>(); cart.enabled = false;
        Physics.SyncTransforms(); return cart;
    }
    private static void Tick(PayloadCartController c, int n, float input = 0f, float steer = 0f)
    { for (int i = 0; i < n; i++) c.TestTick(input, steer); }
    private static void Floor(float y = 0f) => Box(new Vector3(0, y - .5f, 0), new Vector3(100, 1, 100));
    private static void SpawnGate()
    {
        Floor();
        // A thin post whose face sits 2 cm outside the motion box but inside the 5 cm padding: touching, not overlapping.
        Box(new Vector3(PayloadCartController.MotionHalfExtents.x + .02f + .05f, 1f, 0f), new Vector3(.1f, 2f, .1f));
        Assert(!PayloadCartController.IsSpawnPoseClear(new Vector3(0, .05f, 0), Quaternion.identity, out string blocker),
            "a pose touching a pillar was accepted");
        Assert(blocker == "test geometry", "blocker name not reported: " + blocker);
        Assert(PayloadCartController.IsSpawnPoseClear(new Vector3(3f, .05f, 0), Quaternion.identity, out _),
            "an open-floor pose was rejected");
        // The floor itself never counts: the padded box bottom sits above it.
        Assert(PayloadCartController.IsSpawnPoseClear(new Vector3(-3f, .05f, 0), Quaternion.Euler(0, 90, 0), out _),
            "a rotated open-floor pose was rejected");
        // A cart already standing at the pose is ignored when it is the caller's own transform.
        var c = Cart(new Vector3(6f, .05f, 0)); c.gameObject.AddComponent<BoxCollider>().size = new Vector3(.8f, 1f, 1.3f);
        Physics.SyncTransforms();
        Assert(!PayloadCartController.IsSpawnPoseClear(c.transform.position, c.transform.rotation, out _), "own collider not detected without ignore");
        Assert(PayloadCartController.IsSpawnPoseClear(c.transform.position, c.transform.rotation, out _, c.transform), "own collider not ignored");
    }
    private static void V2Bounds()
    {
        Floor();
        // #1718/#1702: independent V2 measurements, not dimensions derived from the motor.
        // A lintel underside 1.36 m above the root clears the old 1.32 m top but not V2's 1.37 m.
        // Reverting either the centre or half-extents alone lowers that top to 1.345 m.
        var lintel = Box(new Vector3(0, .1f + 1.36f + .5f, -2f), new Vector3(4f, 1f, .2f));
        var c = Cart(new Vector3(0, .1f, 0)); Tick(c, 2); c.IsAttached = true; Tick(c, 180, 2f);
        Assert(c.transform.position.z > -1.3f && c.transform.position.z < -.9f,
            "the cart did not reach and stop at the V2-height lintel: " + c.transform.position);
        UnityEngine.Object.DestroyImmediate(lintel); Physics.SyncTransforms();
        // The face at x = .47 lies outside V2's padded .46 edge, inside the retired .48 edge.
        Box(new Vector3(.47f + .05f, 1f, 0), new Vector3(.1f, 2f, .1f));
        Assert(PayloadCartController.IsSpawnPoseClear(new Vector3(0, .1f, 0), Quaternion.identity, out string blocker),
            "the V2 spawn box rejected a post beyond its padded side: " + blocker);
        var bounds = new Bounds(PayloadCartController.MotionCenter, PayloadCartController.MotionHalfExtents * 2f);
        Assert(Vector3.Distance(bounds.min, new Vector3(-.41f, .12f, -.69f)) < .001f
            && Vector3.Distance(bounds.max, new Vector3(.41f, 1.37f, .69f)) < .001f,
            "the sweep bounds no longer cover the V2 cabinet and magnet plate within 1 mm: " + bounds);
    }
    private static void FreshContacts()
    {
        var floor = Box(new Vector3(0, -.5f, 0), new Vector3(10, 1, 10)); var c = Cart(new Vector3(0,.1f,0));
        var state = new PayloadCartGroundSampler.SampleState();
        Assert(PayloadCartGroundSampler.TrySampleCartGround(c.transform,state,out var first) && first.FreshHitCount == 4,"initial contact missing");
        UnityEngine.Object.DestroyImmediate(floor); Physics.SyncTransforms();
        Assert(!PayloadCartGroundSampler.TrySampleCartGround(c.transform,state,out _),"stale contacts survived");
    }
    // #1003: the wheel plane, 0.5635 m ahead of the root, is what has to stay on the platform, so a
    // held cart driven at a drop comes to rest with its root on the lip and not past it.
    private const float LipZ = .5635f;
    // A platform spanning z 0..6 with its top at y=0 and a distant floor 8 m below: past z=0 the
    // wheel probes find nothing inside their 2.5 m reach, which is the definition of a ledge.
    private static PayloadCartController LedgePlatform()
    {
        Floor(-8); Box(new Vector3(0,-.5f,3),new Vector3(10,1,6)); var c=Cart(new Vector3(0,.1f,1.5f));
        Tick(c,2); return c;
    }
    private static void Cliff()
    {
        var c=LedgePlatform(); c.IsAttached=true; Tick(c,180,2f);
        // Held: the motor refuses the step that would hang a wheel over the pit, so the cart keeps
        // its floor, its handle and its driver instead of being released in mid-air (#1003).
        Assert(c.IsAttached,"held cart was released at the ledge instead of locking");
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"held cart left the platform surface: "+c.transform.position);
        Assert(c.transform.position.z > LipZ-.001f && c.transform.position.z < LipZ+.05f,
            "held cart did not stop at the lip: "+c.transform.position);
        // Released: a loose cart is unchanged. It still rolls off, keeps its travel and lands recoverably.
        c.IsAttached=false; c.TestVelocity(new Vector3(0,0,-2f)); Tick(c,180);
        Assert(c.transform.position.y < -7.5f,"cart suspended: " + c.transform.position);
        Assert(c.transform.position.z < -.5f,"momentum was lost at edge: " + c.transform.position);
        Tick(c,250); Assert(c.TestGrounded() && c.TestCanGrab(),"landing is not recoverable: "+c.transform.position);
    }
    private static void LedgeResume()
    {
        // The lock is a refusal of one step, not a handbrake: reversing away from the drop must move.
        var c=LedgePlatform(); c.IsAttached=true; Tick(c,180,2f);
        float lip=c.transform.position.z;
        Assert(lip > LipZ-.001f && lip < LipZ+.05f,"held cart did not stop at the lip: "+c.transform.position);
        Tick(c,120,-1f);
        Assert(c.IsAttached,"reversing away from the ledge released the cart");
        Assert(c.transform.position.z > lip+.3f,"the ledge lock froze the cart in place: "+c.transform.position);
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"cart left the platform surface reversing: "+c.transform.position);
    }
    private static void ThreeWheelLedge()
    {
        // An L-shaped platform with the quadrant x>0, z<2 missing. A cart at (-0.2, 1.5) rests on
        // three wheels with the fourth hanging over the notch, which is a legal resting state
        // because a diagonal is inside the support polygon. A rule phrased as "all four wheels at
        // the next pose" would pin the cart there in every direction, the step back to safety
        // included, so the rule is the LOSS of a wheel that has floor now (#1003).
        Floor(-8);
        Box(new Vector3(-2.5f,-.5f,3f),new Vector3(5,1,6)); // x -5..0, z 0..6
        Box(new Vector3(2.5f,-.5f,4f),new Vector3(5,1,4));  // x  0..5, z 2..6
        var c=Cart(new Vector3(-.2f,.1f,1.5f)); Tick(c,2);
        var state=new PayloadCartGroundSampler.SampleState();
        Assert(PayloadCartGroundSampler.TrySampleCartGround(c.transform,state,out var rest),"the rest pose has no ground at all");
        Assert(rest.FreshHitCount==3,"expected exactly one wheel over the notch, got "+rest.FreshHitCount+" on floor");
        Assert(rest.HasStableSupport,"the three-wheel rest pose is not a legal resting state");
        c.IsAttached=true;
        // Toward the notch (forward is -Z): the step costs the far wheel still on the second slab.
        Tick(c,120,2f);
        Assert(c.IsAttached,"three-wheel cart was released driving at the notch");
        Assert(c.transform.position.z > 1.4f && Mathf.Abs(c.transform.position.y-.1f)<.05f,
            "three-wheel cart was pushed into the notch: "+c.transform.position);
        // Away from the notch: the hanging wheel comes back, so no step is refused.
        float before=c.transform.position.z;
        Tick(c,120,-1f);
        Assert(c.IsAttached,"reversing away from the notch released the cart");
        Assert(c.transform.position.z > before+.3f,"a three-wheel cart could not reverse out: "+c.transform.position);
    }
    private static void NpcLedge()
    {
        // The motor path is shared, so a soldier pushing at a drop is held by the same rule. The
        // pose gate that stops him walking the cart at one in the first place is CartPoseClear in
        // the un-copied .Blacksite.cs partial and is not exercised here.
        var c=LedgePlatform(); c.IsNpcAttached=true; Tick(c,180,2f);
        Assert(c.IsNpcAttached,"NPC held cart was released at the ledge instead of locking");
        Assert(c.transform.position.z > LipZ-.001f && c.transform.position.z < LipZ+.05f,
            "NPC held cart did not stop at the lip: "+c.transform.position);
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"NPC held cart left the platform surface: "+c.transform.position);
    }
    // Real cart motor and jamb colliders. Operator coupling is exercised in the native fixture.
    private static void NpcCartBlockAndResume()
    {
        Floor();
        // A wall across the corridor with a 1.8 m door on its centre line. The cart is 0.82 m
        // across, so it clears the jamb only inside 0.49 m of that line; starting 0.8 m off it
        // overlaps the left jamb by 0.31 m - a collision, not a squeeze.
        var left = Box(new Vector3(-3.4f, 1.5f, -3f), new Vector3(5f, 3f, .2f));
        var right = Box(new Vector3(3.4f, 1.5f, -3f), new Vector3(5f, 3f, .2f));
        // routeYaw 180 puts the square pose on yaw 0, whose travel axis is -Z: down the corridor.
        const float routeYaw = 180f;
        var c = Cart(new Vector3(-.8f, .1f, 1.5f)); Tick(c, 2); c.IsNpcAttached = true;
        float hauled = 0f, blockedFor = 0f;
        for (int step = 0; step < 300; step++)
        {
            float handleStep = c.TestCoupledHaulTick(routeYaw);
            hauled += handleStep;
            blockedFor = handleStep < .0001f ? blockedFor + .02f : 0f;
        }
        Assert(c.IsNpcAttached, "the coupled haul let the cart go on flat supported floor");
        Assert(hauled > 3f, "the pair never hauled to the wall at all: " + hauled);
        Assert(c.transform.position.z > -2.4f, "the fixture must reproduce the block: z=" + c.transform.position.z);
        Assert(blockedFor > 1f, "the jamb must actually hold the cart still: blockedFor=" + blockedFor);
        // And the block is a refusal, not a latch: clear the jamb and the same pair resumes.
        UnityEngine.Object.DestroyImmediate(left); UnityEngine.Object.DestroyImmediate(right);
        Physics.SyncTransforms();
        float from = c.transform.position.z;
        for (int step = 0; step < 300; step++)
        {
            c.TestCoupledHaulTick(routeYaw);
        }
        Assert(c.transform.position.z < from - 2f,
            "the pair did not resume once the block cleared: from " + from + " to " + c.transform.position.z);
    }
    private static void LongFall()
    {
        var c=Cart(new Vector3(0,0,0)); c.TestVelocity(new Vector3(2,0,0)); Tick(c,500);
        Assert(c.transform.position.y < -200f,"fall stopped: "+c.transform.position);
        Assert(c.transform.position.x > 19f,"air momentum lost");
    }
    private static void Wall()
    {
        Floor(); Box(new Vector3(0,2,-3), new Vector3(10,4,.05f)); var c=Cart(new Vector3(0,.1f,0));
        Tick(c,2); c.IsAttached=true; Tick(c,250,3f);
        Assert(c.transform.position.z > -2.3f && c.transform.position.z < -1.5f,"wall collision wrong: "+c.transform.position);
    }
    private static void Slide()
    {
        Floor(); Box(new Vector3(0,2,-3),new Vector3(20,4,.05f)); var c=Cart(new Vector3(0,.1f,0));
        Tick(c,2); c.TestVelocity(new Vector3(4,0,-4)); Tick(c,100);
        Assert(c.transform.position.z > -2.3f && c.transform.position.x > 2f,"slide failed: "+c.transform.position);
    }
    private static void Drive()
    {
        Floor(); var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true; c.TestTick(2f);
        Assert(c.transform.position.z > -.01f,"instant acceleration"); Tick(c,50,2f); float before=c.transform.position.z;
        float speed=c.TestGetVelocity().magnitude;
        Assert(Mathf.Abs(speed-2f)<.05f,"the held cart did not reach its 2 m/s target: "+speed);
        // Released input coasts down at rolling drag: v^2 / 2a is 1.67 m from 2 m/s, where the 6 m/s^2 brake stopped in 0.33 m.
        Tick(c,100,0f); float coasted=before-c.transform.position.z;
        float expected=speed*speed/(2f*PayloadCartMotionMath.RollingDrag);
        Assert(Mathf.Abs(coasted-expected)<.1f,"the released cart did not coast at rolling drag: "+coasted+" m, expected "+expected+" m");
        Assert(c.TestGetVelocity().magnitude < .01f,"did not stop");
    }
    // The cart's motion box overlaps one of these colliders.
    private static bool BoxTouches(PayloadCartController c, params GameObject[] solids)
    {
        foreach (var hit in Physics.OverlapBox(c.transform.position+c.transform.rotation*PayloadCartController.MotionCenter,
            PayloadCartController.MotionHalfExtents,c.transform.rotation))
            foreach (var solid in solids) if (hit.gameObject==solid) return true;
        return false;
    }
    // A wall across z -3 (z -3.1..-2.9) with a 1 m door on x -.5...5. The cart is .82 m wide, so .15 m off the
    // door's centre line its left front corner meets the left jamb's face 6 cm in: the sweep stops it dead,
    // and only a sideways shift of the nudge's .12 m lines it up with the opening.
    private static void UnstickDoorJamb()
    {
        Floor();
        var left=Box(new Vector3(-3f,1.5f,-3f),new Vector3(5f,3f,.2f));
        var right=Box(new Vector3(3f,1.5f,-3f),new Vector3(5f,3f,.2f));
        var c=Cart(new Vector3(-.15f,.1f,0)); Tick(c,2); c.IsAttached=true;
        float stalledFor=0f, longestStall=0f;
        for (int step=0;step<300;step++)
        {
            float z=c.transform.position.z;
            c.TestTick(2f);
            Assert(!BoxTouches(c,left,right),"the cart's box entered the wall at step "+step+": "+c.transform.position);
            stalledFor=Mathf.Abs(c.transform.position.z-z)<.0005f ? stalledFor+.02f : 0f;
            longestStall=Mathf.Max(longestStall,stalledFor);
        }
        Assert(longestStall>.2f,"the fixture must reproduce the jamb stop: longest stall "+longestStall+" s");
        Assert(c.IsAttached,"the nudge released the pusher");
        Assert(c.transform.position.x>-.1f && c.transform.position.x<.1f,"the cart was not shifted onto the opening: "+c.transform.position);
        Assert(c.transform.position.z < -4f,"the cart never drove through the door: "+c.transform.position);
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"the cart left the floor: "+c.transform.position);
    }
    // A .1 m wall (z -.74..-.64) the cart's front sinks 5 cm into, as a door leaf closing on it would leave
    // it. Every sweep from inside starts blocked; the nudge pushes it back out the way it came, never through.
    private static void UnstickOverlap()
    {
        Floor(); var wall=Box(new Vector3(0,1.5f,-.69f),new Vector3(10f,3f,.1f));
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true;
        Assert(BoxTouches(c,wall),"the fixture must start the cart inside the wall");
        float startZ=c.transform.position.z;
        for (int step=0;step<100;step++)
        {
            c.TestTick(2f);
            Assert(c.transform.position.z>=startZ-.001f,"the cart went deeper into the wall at step "+step+": "+c.transform.position);
        }
        Assert(!BoxTouches(c,wall),"the cart is still inside the wall: "+c.transform.position);
        Assert(c.transform.position.z<startZ+.13f,"the nudge moved the cart further than its bound: "+c.transform.position);
        Assert(c.IsAttached && Mathf.Abs(c.transform.position.y-.1f)<.05f,"the cart lost its pusher or its floor: "+c.transform.position);
    }
    // A platform whose right edge is x .40, 8 m above the floor, and a wall across z -3 whose end at x -.36 catches
    // the cart's left front corner. The shift that clears the wall puts the right wheels (x .299) at .419, off
    // the platform, so it is refused; the same shift with floor under it is taken.
    private static void UnstickLedge()
    {
        Floor(-8); Box(new Vector3(-2.3f,-.5f,-2.5f),new Vector3(5.4f,1,11));
        var wall=Box(new Vector3(-2.68f,1.5f,-3f),new Vector3(4.64f,3f,.2f));
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true;
        for (int step=0;step<150;step++)
        {
            c.TestTick(2f);
            Assert(Mathf.Abs(c.transform.position.x)<.001f,"the nudge shifted the cart toward the ledge at step "+step+": "+c.transform.position);
        }
        Assert(c.IsAttached && Mathf.Abs(c.transform.position.y-.1f)<.05f,"the cart left the platform: "+c.transform.position);
        Assert(c.transform.position.z > -2.3f,"the fixture must hold the cart at the wall: "+c.transform.position);
        Box(new Vector3(2.7f,-.5f,-2.5f),new Vector3(4.6f,1,11));
        for (int step=0;step<200;step++)
        {
            c.TestTick(2f);
            Assert(!BoxTouches(c,wall),"the cart's box entered the wall at step "+step+": "+c.transform.position);
        }
        Assert(c.transform.position.x>.1f && c.transform.position.z < -3.9f,"with floor under the shift the nudge did not free the cart: "+c.transform.position);
    }
    // A 38.7-degree flight rising toward -z onto a level landing (the ridge runs along x at y 0, z 0), a rail
    // along the cart's left side 5 mm off its box and a post on the landing at the rail. The held cart
    // straddles the ridge nose-up, front wheels on the landing and rear wheels on the flight.
    private static PayloadCartController StairLanding(out GameObject rail, out GameObject post)
    {
        Floor(-4.66f);
        Box(new Vector3(0,-.5f,-2f),new Vector3(3,1,4));
        Box(new Vector3(0,-2.403f,2.848f),new Vector3(3,.19f,7.45f),38.7f);
        rail=Box(new Vector3(-.465f,-1f,1f),new Vector3(.1f,5f,10f));
        post=Box(new Vector3(-.4f,.6f,-.75f),new Vector3(.1f,1.2f,.1f));
        var c=Cart(new Vector3(0,-.09f,.03f)); c.transform.rotation=Quaternion.Euler(23.8f,0,0);
        Physics.SyncTransforms(); c.IsAttached=true; Tick(c,5);
        Assert(!BoxTouches(c,rail,post),"the fixture must seat the cart clear of the rail and the post: "+c.transform.position);
        return c;
    }
    // How deep the cart's motion box sits in a solid, 0 when apart.
    private static float Depth(PayloadCartController c, GameObject solid)
    {
        var probe=new GameObject("depth probe").AddComponent<BoxCollider>();
        probe.transform.position=new Vector3(0,-100000f,0); probe.isTrigger=true;
        probe.center=PayloadCartController.MotionCenter; probe.size=PayloadCartController.MotionHalfExtents*2f;
        bool inside=Physics.ComputePenetration(probe,c.transform.position,c.transform.rotation,
            solid.GetComponent<Collider>(),solid.transform.position,solid.transform.rotation,out _,out float depth);
        UnityEngine.Object.DestroyImmediate(probe.gameObject);
        return inside ? depth : 0f;
    }
    // Reverse input on the stair landing with a solid the box starts inside: every step the box stays out of the
    // post and the rail (outside the solid under test) and goes no deeper into that solid; it ends out of it,
    // at least .3 m from where it started.
    private static void DriveOutOfStairSolid(PayloadCartController c, GameObject solid, GameObject rail, GameObject post)
    {
        Assert(BoxTouches(c,solid),"the fixture must start the cart inside "+solid.name);
        Vector3 start=c.transform.position; float depth=Depth(c,solid);
        for (int step=0;step<75;step++)
        {
            c.TestTick(-1.5f);
            Assert(!BoxTouches(c,post) && (solid==rail || !BoxTouches(c,rail)),"the cart's box entered the post or the rail at step "+step+": "+c.transform.position);
            float now=Depth(c,solid);
            Assert(now<=depth+.001f,"the cart went deeper into "+solid.name+" at step "+step+": "+now+" m after "+depth+" m");
            depth=now;
        }
        Assert(!BoxTouches(c,solid),"the cart is still inside "+solid.name+": "+c.transform.position);
        Assert(Vector3.Distance(c.transform.position,start)>=.3f,"the cart moved "+Vector3.Distance(c.transform.position,start)+" m from "+start+" to "+c.transform.position);
    }
    private static void StairRailOverlap()
    {
        var c=StairLanding(out var rail,out var post);
        rail.name="rail"; rail.transform.position+=new Vector3(.035f,0,0);
        Physics.SyncTransforms();
        DriveOutOfStairSolid(c,rail,rail,post);
    }
    // A level slab over the landing whose underside sits `sink` below the box's highest point, its front top
    // edge, as a flight overhead would wedge the cart. Its push out is straight down, which the nudge never takes.
    private static void StairWedge(float sink)
    {
        var c=StairLanding(out var rail,out var post);
        Vector3 edge=c.transform.position+c.transform.rotation*(PayloadCartController.MotionCenter
            +new Vector3(0,PayloadCartController.MotionHalfExtents.y,-PayloadCartController.MotionHalfExtents.z));
        var slab=Box(new Vector3(0,edge.y-sink+.05f,edge.z-1f),new Vector3(3,.1f,2.6f)); slab.name="slab";
        DriveOutOfStairSolid(c,slab,rail,post);
    }
    // A long wall across z (face normal +z) and a held cart yawed `yaw` from square to it, its nearest front corner
    // 1 cm off the wall's face: its drive meets the wall `yaw` off square and slides along it toward -x.
    private static PayloadCartController GlancingWall(float yaw, out GameObject wall)
    {
        Floor();
        float rad=yaw*Mathf.Deg2Rad;
        float reach=PayloadCartController.MotionHalfExtents.x*Mathf.Abs(Mathf.Sin(rad))+PayloadCartController.MotionHalfExtents.z*Mathf.Abs(Mathf.Cos(rad));
        wall=Box(new Vector3(0,1.5f,-reach-.01f-.1f),new Vector3(20,3,.2f)); wall.name="wall";
        var c=Cart(new Vector3(0,.1f,0)); c.transform.rotation=Quaternion.Euler(0,yaw,0); Physics.SyncTransforms();
        Tick(c,2); c.IsAttached=true;
        return c;
    }
    // Holds `input` on a cart from rest for `steps`, asserting its box never enters the solids, and returns the
    // longest run of steps it stood still, in seconds.
    private static float LongestStall(PayloadCartController c, float input, int steps, params GameObject[] solids)
    {
        float stalled=0f, longest=0f;
        for (int step=0; step<steps; step++)
        {
            Vector3 before=c.transform.position;
            c.TestTick(input);
            Assert(!BoxTouches(c,solids),"the cart's box entered a solid at step "+step+": "+c.transform.position.ToString("F3"));
            stalled=(c.transform.position-before).magnitude<.0005f?stalled+.02f:0f;
            longest=Mathf.Max(longest,stalled);
        }
        return longest;
    }
    // 50 deg off square, a step from rest (3 m/s^2 for .02 s: 1.2 mm) slides .92 mm along the wall, under the sweep's
    // 1 mm floor, so the drive carries its speed into the next step instead of starting from rest again.
    private static void GlancingWallSlide()
    {
        var c=GlancingWall(50f,out var wall);
        float startX=c.transform.position.x;
        float stall=LongestStall(c,2f,100,wall);
        Assert(startX-c.transform.position.x>=.3f,"slid only "+(startX-c.transform.position.x).ToString("F3")+" m along the wall");
        Assert(stall<.1f,"stalled "+stall.ToString("F2")+" s against the glancing wall");
    }
    // The same with a rail 1 cm off the far rear corner: forward glances off the wall, reverse off the rail.
    private static void GlancingWallRailWedge()
    {
        var c=GlancingWall(50f,out var wall);
        float face=c.transform.position.z-(wall.transform.position.z+.1f);
        var rail=Box(new Vector3(0,.5f,c.transform.position.z+face+.1f),new Vector3(20,1,.2f)); rail.name="rail";
        float startX=c.transform.position.x;
        float stall=LongestStall(c,2f,100,wall,rail);
        Assert(startX-c.transform.position.x>=.3f,"slid only "+(startX-c.transform.position.x).ToString("F3")+" m along the wall");
        Assert(stall<.1f,"stalled "+stall.ToString("F2")+" s against the wall");
        Tick(c,25);
        startX=c.transform.position.x;
        stall=LongestStall(c,-2f,100,wall,rail);
        Assert(c.transform.position.x-startX>=.3f,"slid only "+(c.transform.position.x-startX).ToString("F3")+" m along the rail");
        Assert(stall<.1f,"stalled "+stall.ToString("F2")+" s against the rail");
    }
    // A square push carries at most .15 m/s through the steps the wall refuses: backing away ramps from rest, and a
    // wall that goes (a door opening) lets the cart start at no more than that carry plus the normal ramp.
    private static void SquarePushNoLurch()
    {
        Floor();
        float ramp=PayloadCartMotionMath.Acceleration*.02f;
        var wall=Box(new Vector3(0,1.5f,-PayloadCartController.MotionHalfExtents.z-.01f-.1f),new Vector3(20,3,.2f));
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true;
        Vector3 start=c.transform.position;
        Tick(c,50,2f);
        Assert((c.transform.position-start).magnitude<.002f,"the square push moved the cart "+(c.transform.position-start).magnitude.ToString("F4")+" m");
        Assert(!BoxTouches(c,wall),"the square push entered the wall");
        for (int step=0; step<25; step++)
        {
            c.TestTick(-2f,-1f);
            Vector3 v=c.TestGetVelocity(); float speed=new Vector2(v.x,v.z).magnitude;
            Assert(speed<=ramp*(step+1)+.005f,"backing away jumped to "+speed.ToString("F3")+" m/s at step "+step);
        }
        var door=Box(new Vector3(0,1.5f,20-PayloadCartController.MotionHalfExtents.z-.01f-.1f),new Vector3(20,3,.2f));
        c=Cart(new Vector3(0,.1f,20)); Tick(c,2); c.IsAttached=true;
        Tick(c,50,2f);
        door.transform.position+=new Vector3(0,0,-5f); Physics.SyncTransforms();
        for (int step=0; step<10; step++)
        {
            c.TestTick(2f);
            Vector3 v=c.TestGetVelocity(); float speed=new Vector2(v.x,v.z).magnitude;
            Assert(speed<=.15f+ramp*(step+1)+.005f,"the cart lurched to "+speed.ToString("F3")+" m/s at step "+step+" after the wall went");
        }
    }
    private static void Turn()
    {
        Floor(); Box(new Vector3(.8f,1,0),new Vector3(.1f,2,3)); var c=Cart(new Vector3(0,.1f,0));
        Tick(c,2); c.IsAttached=true; Tick(c,120,0,1);
        var overlaps=Physics.OverlapBox(c.transform.position+c.transform.rotation*PayloadCartController.MotionCenter,PayloadCartController.MotionHalfExtents,c.transform.rotation);
        Assert(overlaps.Length==0,"turn intersects jamb");
    }
    private static void Stairs()
    {
        Floor(); for(int i=0;i<4;i++) Box(new Vector3(0,.10f*(i+1)-.5f,-1.5f-i*.7f),new Vector3(5,1,.7f));
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true; Tick(c,180,1.5f);
        Assert(c.transform.position.z < -2.5f,"stairs snagged: "+c.transform.position);
    }
    private static void Slope()
    {
        Box(new Vector3(0,-.5f,0),new Vector3(10,1,15),15); var c=Cart(new Vector3(0,.12f,0));
        Tick(c,160); Assert(Mathf.Abs(c.transform.position.z)>1f,"did not roll: "+c.transform.position);
    }
    // #1305 H1: the pull is the cart's whole flat velocity, so across a 15 degree slope it never drifts
    // downhill. From rest it eases in at the pull's acceleration, cruises at the pull speed and eases out
    // onto the dock radius 8 m away: 2 s up to speed, 0.67 s cruising and 1.9 s easing out.
    private static void MagnetPullSlope()
    {
        Box(new Vector3(0,-.5f,0),new Vector3(30,1,15),15); var c=Cart(new Vector3(-6f,.12f,0)); Tick(c,2);
        Vector3 start=c.transform.position;
        const float distance=8f, dt=.02f;
        float travelled=0f, peak=0f, last=0f; int steps=0;
        while (travelled<distance && steps<400)
        {
            float x=c.transform.position.x;
            c.TestPull(Vector3.right,distance-travelled);
            float speed=(c.transform.position.x-x)/dt; travelled+=speed*dt; steps++;
            // From rest the speed never passes a * t. The sweep drops a move under a millimetre, so the
            // first step can measure still and the next catch up with the command.
            Assert(speed<=PayloadCartMotionMath.MagnetPullAcceleration*steps*dt+.01f,"the pull outran its ease-in: "+speed+" m/s after "+steps*dt+" s");
            Assert(speed<=last+2f*PayloadCartMotionMath.MagnetPullAcceleration*dt+.01f,"the pull jumped from "+last+" to "+speed+" m/s at step "+steps);
            peak=Mathf.Max(peak,speed); last=speed;
        }
        Assert(travelled>=distance,"the pull never reached the dock radius: "+travelled+" m in "+steps+" steps");
        Assert(steps*dt>4.2f && steps*dt<5f,"the eased pull took "+steps*dt+" s over 8 m, expected about 4.6 s");
        Assert(Mathf.Abs(peak-PayloadCartMotionMath.MagnetPullSpeed)<.05f,"the pull did not cruise at the pull speed: peak "+peak+" m/s");
        Assert(last>=PayloadCartMotionMath.MagnetPullArrivalSpeed-.01f && last<.8f,"the pull did not ease out onto the dock radius: arrived at "+last+" m/s");
        Vector3 moved=c.transform.position-start;
        Assert(Mathf.Abs(moved.z)<.05f,"pulled cart drifted downhill: "+moved);
        Assert(c.TestGrounded(),"pulled cart left the slope: "+c.transform.position);
    }
    // #1305 H1: a magnet pulling a cart toward a drop stops it at the lip, like a held cart.
    private static void MagnetPullLedge()
    {
        var c=LedgePlatform();
        for (int i=0;i<120;i++) c.TestPull(new Vector3(0,0,-1f),10f);
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"pulled cart left the platform surface: "+c.transform.position);
        Assert(c.transform.position.z > LipZ-.001f && c.transform.position.z < LipZ+.07f,
            "pulled cart did not stop at the lip: "+c.transform.position);
    }
    // #1305 H1: the vanilla ship magnet as read offline from its scene: its collider's face (UMagnet,
    // 0.4 x 1.63 m) stands 0.038 m behind the MagnetPoint, which is 2.46 m over the ground. Here the
    // magnet faces +x and its face is widened to 4 m, so the whole docked box faces it.
    private static readonly Vector3 DockMagnet = new Vector3(0f,2.46f,0f);
    private static readonly Pose MagnetDock = new Pose(DockMagnet+Vector3.right*.04f,Quaternion.LookRotation(Vector3.left));
    private static GameObject DockFixture()
    {
        Floor(); return Box(new Vector3(-.538f,2.47f,0f),new Vector3(1f,1.63f,4f));
    }
    // The prefab's MagnetPoint: 1.369 m over the root on the plate, its forward up (the visual's -90 degree X).
    private static PayloadCartController PlateCart(Vector3 position, float yaw)
    {
        var c=Cart(position); c.transform.rotation=Quaternion.Euler(0,yaw,0);
        var plate=new GameObject("MagnetPoint").transform; plate.SetParent(c.transform,false);
        plate.localPosition=new Vector3(0,1.369f,0); plate.localRotation=Quaternion.Euler(-90,0,0);
        c.MagnetPoint=plate; Physics.SyncTransforms(); Tick(c,2); return c;
    }
    // The highest point of the cart's motion box.
    private static float BoxTop(PayloadCartController c)
    {
        float top=float.NegativeInfinity; Vector3 half=PayloadCartController.MotionHalfExtents;
        for (int corner=0;corner<8;corner++)
            top=Mathf.Max(top,c.transform.TransformPoint(PayloadCartController.MotionCenter+Vector3.Scale(half,
                new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1))).y);
        return top;
    }
    // An upright cart at a skewed yaw with its plate 0.79 m from the dock, inside the dock radius: the magnet
    // lifts it by the plate, which never leaves the dock radius, turns it about the plate and seats the plate
    // on the dock pose.
    private static void MagnetDockClear()
    {
        var magnet=DockFixture(); var c=PlateCart(new Vector3(.75f,.1f,.35f),37f);
        c.TestDock(MagnetDock);
        string step="Moving"; int steps=0;
        while (step=="Moving" && steps<300)
        {
            step=c.TestDockStep(); steps++;
            Assert(!BoxTouches(c,magnet),"the docking box entered the magnet at step "+steps+": "+c.transform.position);
            Vector3 fromDock=c.MagnetPoint.position-MagnetDock.position; fromDock.y=0f;
            Assert(fromDock.magnitude<=1f,"the plate left the dock radius at step "+steps+": "+c.MagnetPoint.position);
        }
        Assert(step=="Docked","the dock did not complete: "+step+" after "+steps+" steps at "+c.transform.position);
        Assert(steps*.02f<=2f,"the dock took "+steps*.02f+" s, over the 2 s its eased profile needs");
        Physics.SyncTransforms();
        Assert(Vector3.Distance(c.MagnetPoint.position,MagnetDock.position)<.005f,"the plate missed the dock: "+c.MagnetPoint.position);
        Assert(Quaternion.Angle(c.MagnetPoint.rotation,MagnetDock.rotation)<.1f,
            "the plate is not square to the magnet: "+Quaternion.Angle(c.MagnetPoint.rotation,MagnetDock.rotation)+" degrees");
        Assert(!BoxTouches(c,magnet),"the docked box touches the magnet");
    }
    // The same dock under a slab whose underside is 1.6 m up, across everything between the cart and the
    // dock pose: the plate rises against it, the box cannot tip over beneath it, and the dock stalls, never
    // above its underside.
    private static void MagnetDockBlocked()
    {
        var magnet=DockFixture(); var slab=Box(new Vector3(3f,1.7f,0f),new Vector3(6f,.2f,8f));
        var c=PlateCart(new Vector3(.75f,.1f,.35f),37f);
        c.TestDock(MagnetDock);
        string step="Moving"; int steps=0;
        while (step=="Moving" && steps<300)
        {
            step=c.TestDockStep(); steps++;
            Assert(!BoxTouches(c,magnet,slab),"the docking box entered the slab or the magnet at step "+steps+": "+c.transform.position);
            Assert(BoxTop(c)<1.6f,"the docking box passed the slab at step "+steps+": top "+BoxTop(c));
        }
        Assert(step=="Stalled","the blocked dock did not stall: "+step+" after "+steps+" steps at "+c.transform.position);
        Assert(steps*.02f>=1.5f,"the dock stalled after "+steps*.02f+" s, sooner than its 1.5 s without progress");
    }
    private static void PartialSupport()
    {
        Box(new Vector3(0,-.5f,1.5f),new Vector3(5,1,3)); var c=Cart(new Vector3(0,.1f,0));
        c.IsAttached=true; Tick(c,1,2f); Assert(!c.IsAttached,"one axle was treated as stable");
        Tick(c,200); Assert(c.transform.position.y < -2f,"unstable cart remains supported by chassis: "+c.transform.position);
    }
    private static void AirborneGrab()
    {
        Floor(-10); var c=Cart(new Vector3(0,5,0)); Tick(c,1);
        Assert(!c.TestCanGrab(),"airborne grab permitted");
    }
    private static void InputAuthority()
    {
        var c=Cart(new Vector3(0,.1f,0)); c.IsAttached=true; c.AttachedClientId=7;
        c.TestSubmit(1,1,8); Assert(c.TestInput()==Vector2.zero,"other sender drove cart");
        c.TestSubmit(float.NaN,1,7); Assert(c.TestInput()==Vector2.zero,"NaN accepted");
        c.TestSubmit(1,float.PositiveInfinity,7); Assert(c.TestInput()==Vector2.zero,"infinity accepted");
        c.TestSubmit(50,-50,7); Assert(c.TestInput()==new Vector2(1,-1),"valid owner's input not clamped");
    }
    private static void StaleInput()
    {
        Floor(); var c=Cart(new Vector3(0,.1f,0)); c.IsAttached=true;
        var obj=new GameObject("player"); Objects.Add(obj); var player=obj.AddComponent<GameNetcodeStuff.PlayerControllerB>();
        obj.transform.position=c.DriverHandlePosition; c.TestStaleDriver(player);
        Assert(!c.TestDriveRequested(),"stale command still drives");
    }
    private static void NpcFall()
    {
        Floor(-6); var c=Cart(new Vector3(0,3,0)); c.IsNpcAttached=true; c.TestVelocity(new Vector3(1,0,0)); Tick(c,200,2);
        Assert(!c.IsNpcAttached && c.transform.position.y < -5.5f && c.TestGrounded(),"NPC support path failed");
    }
    private static void DisabledRunawayFall()
    {
        Y4NGZCompany.Bootstrap.ContractsBootstrap.PayloadBalance.RunawayEnabled.Value=false;
        var c=Cart(new Vector3(0,0,0)); Tick(c,100); Assert(c.transform.position.y < -20f,"config disabled gravity");
    }
    private static void Reverse()
    {
        Floor(); var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true; Tick(c,80,2);
        float before=c.transform.position.z; c.TestTick(-1);
        Assert(c.transform.position.z < before,"reverse changed direction instantly");
        Tick(c,130,-1); Assert(c.transform.position.z > before + .5f,"reverse never accelerates backward");
    }
    private static void ThinLanding()
    {
        Box(new Vector3(0,-.025f,0),new Vector3(10,.05f,10)); var c=Cart(new Vector3(0,2,0));
        c.TestVelocity(new Vector3(0,-25,0)); Tick(c,100);
        Assert(c.TestGrounded() && c.transform.position.y > 0f,"fell through thin floor: "+c.transform.position);
    }

    private static GameNetcodeStuff.PlayerControllerB Driver(PayloadCartController c)
    {
        var obj=new GameObject("player"); Objects.Add(obj);
        var player=obj.AddComponent<GameNetcodeStuff.PlayerControllerB>(); obj.transform.position=c.DriverHandlePosition;
        return player;
    }
    private static void HandleHeight()
    {
        Floor(); var c=Cart(new Vector3(0,.1f,0)); c.IsAttached=true; c.AttachedClientId=1;
        var player=Driver(c); player.transform.position+=Vector3.up*.8f;
        c.TestSubmit(1,0,1); c.TestDriver(player);
        Assert(c.IsAttached && c.TestDriveRequested(),"slope handle height stopped drive");
    }
    // #1422: the Facility catwalk (CatwalkTile2x1) floors its walkway with collision-only boxes on
    // layer 28 "Railing" and builds its rail panels on the same layer; vanilla's
    // collidersAndRoomMaskAndDefault (layers 0, 8, 11, 25, 30) leaves it out. The rows run under
    // that vanilla mask, because the harness's default (no StartOfRound) falls back to every layer.
    private const int RailingLayer = 28;
    private const int VanillaCollidersAndRoomMaskAndDefault = 1107298561;
    private static void UnderVanillaMask(Action rows)
    {
        StartOfRound.Instance = new StartOfRound { collidersAndRoomMaskAndDefault = VanillaCollidersAndRoomMaskAndDefault };
        try { rows(); }
        finally { StartOfRound.Instance = null; }
    }
    private static void RailingWalkway() => UnderVanillaMask(() =>
    {
        // The walkway's StairCollider: 1.99 m wide, 0.159 m thick, its top at y 0; nothing below.
        Box(new Vector3(0, -.0795f, 0), new Vector3(1.99f, .159f, 18.44f), layer: RailingLayer);
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true; Tick(c,60,2f);
        Assert(c.IsAttached,"the pusher was released on a Railing-layer walkway: "+c.transform.position);
        Assert(c.TestGrounded() && Mathf.Abs(c.transform.position.y-.1f)<.05f,"the cart did not stand on the walkway: "+c.transform.position);
        Assert(c.transform.position.z < -.5f,"the cart did not drive along the walkway: "+c.transform.position);
    });
    private static void RailingPanel() => UnderVanillaMask(() =>
    {
        Floor(); Box(new Vector3(0,.6f,-3), new Vector3(10,1.2f,.05f), layer: RailingLayer);
        var c=Cart(new Vector3(0,.1f,0)); Tick(c,2); c.IsAttached=true; Tick(c,250,3f);
        Assert(c.transform.position.z > -2.3f && c.transform.position.z < -1.5f,"the cart passed through a Railing-layer panel: "+c.transform.position);
    });
    // #1702: the hop follows the pusher's replicated height. Every row drives the real server path
    // (TestPushTick: the pusher's drive sample, then StepCartMotion) with a pusher whose Y is scripted
    // tick by tick at 0.02 s, on the handle's XZ. Level floor at y 0: the cart rests at root y 0.1
    // (GroundedRootHeight) and the pusher stands at y 0.
    private const float HopStep = .02f;
    private const float RestRoot = .1f;
    // Below this rise the follow may be seated by the motor's ordinary support branch (the lift-off
    // band plus the wheel snap band), so the root is only held to the pusher above it.
    private const float HopTrackedRise = PayloadCartMotionMath.HopLiftOffHeight + PayloadCartMotionMath.GroundSnap + .05f;
    private static float Parabola(int tick, int ticks, float apex)
    {
        float u = (float)tick / ticks;
        return u <= 0f || u >= 1f ? 0f : 4f * apex * u * (1f - u);
    }
    private static PayloadCartController HopCart(out GameNetcodeStuff.PlayerControllerB pusher)
    {
        Floor(); var c=Cart(new Vector3(0,RestRoot,0)); Tick(c,2); c.IsAttached=true; c.AttachedClientId=3;
        pusher=Driver(c);
        for (int i=0;i<5;i++) c.TestPushTick(pusher,0f);
        Assert(c.IsAttached && c.TestGrounded() && c.TestHopPhase()=="Idle","the hop fixture did not start attached, grounded and idle: "+c.transform.position);
        return c;
    }
    // Request the hop as the attached pusher and hold him at takeoff height until the motor has
    // captured the takeoff (the first armed step).
    private static void ArmHop(PayloadCartController c, GameNetcodeStuff.PlayerControllerB pusher, float pusherY = 0f)
    {
        c.TestHop(c.AttachedClientId);
        Assert(c.TestHopPhase()=="Armed","the attached pusher's request was not accepted: phase="+c.TestHopPhase());
        for (int i=0;i<3;i++) c.TestPushTick(pusher,pusherY);
        Assert(c.TestHopPhase()=="Armed" && Mathf.Abs(c.transform.position.y-RestRoot)<.01f,
            "an armed hop moved the cart before the pusher rose: phase="+c.TestHopPhase()+" "+c.transform.position);
    }
    private static void HopFollowsPusherHeight()
    {
        var c=HopCart(out var pusher);
        float firstPeak=0f;
        foreach (float apex in new[]{1.2f,.5f})
        {
            ArmHop(c,pusher);
            float rootTakeoff=c.transform.position.y, peak=0f, worstTrack=0f; bool followed=false;
            for (int tick=1; tick<=95; tick++)
            {
                float pusherY=Parabola(tick,35,apex);
                bool following=c.TestHopPhase()=="Following";
                c.TestPushTick(pusher,pusherY);
                Assert(c.IsAttached,"the hop released the pusher at tick "+tick+" (apex "+apex+"): "+c.transform.position);
                peak=Mathf.Max(peak,c.transform.position.y-rootTakeoff);
                if (following && pusherY>HopTrackedRise)
                {
                    followed=true;
                    worstTrack=Mathf.Max(worstTrack,Mathf.Abs(c.transform.position.y-(rootTakeoff+pusherY)));
                }
            }
            Assert(followed,"the cart never entered the following phase with its pusher (apex "+apex+")");
            // The motor asks for exactly takeoff root + pusher rise each step it follows; 3 cm allows the sweep's skin.
            Assert(worstTrack<.03f,"the cart root left takeoff root + pusher rise by "+worstTrack+" m (apex "+apex+")");
            Assert(Mathf.Abs(peak-apex)<.05f,"the cart's peak rise "+peak+" m does not match the pusher's apex "+apex+" m");
            Assert(c.TestGrounded() && Mathf.Abs(c.transform.position.y-rootTakeoff)<.02f && c.TestHopPhase()=="Idle",
                "the cart did not land grounded at floor height after the "+apex+" m hop: "+c.transform.position+" phase="+c.TestHopPhase());
            if (apex>1f) firstPeak=peak; else Assert(peak<firstPeak-.5f,"the low hop rose as high as the tall one: "+peak+" vs "+firstPeak);
        }
    }
    private static void HopSupportClamp()
    {
        var c=HopCart(out var pusher);
        ArmHop(c,pusher);
        float lowest=float.MaxValue, peak=0f;
        for (int tick=1; tick<=100; tick++)
        {
            // Up .6 m in ten ticks, hold, then down to .5 m BELOW takeoff in eight and hold there.
            float pusherY = tick<=10 ? .06f*tick : tick<=13 ? .6f : tick<=21 ? .6f-(1.1f/8f)*(tick-13) : -.5f;
            c.TestPushTick(pusher,pusherY);
            lowest=Mathf.Min(lowest,c.transform.position.y); peak=Mathf.Max(peak,c.transform.position.y);
            Assert(c.IsAttached,"the hop released the pusher at tick "+tick+": "+c.transform.position);
        }
        Assert(peak>RestRoot+.5f,"the cart did not follow the pusher up: peak="+peak);
        Assert(lowest>=RestRoot-.02f,"the cart went below its wheels' seated height (0.1 m): lowest="+lowest);
        Assert(c.TestGrounded() && Mathf.Abs(c.transform.position.y-RestRoot)<.02f && c.TestHopPhase()=="Idle",
            "the cart did not land grounded after the pusher dropped below takeoff: "+c.transform.position+" phase="+c.TestHopPhase());
    }
    private static void HopRefusals()
    {
        var c=HopCart(out var pusher);
        // Another client's request.
        c.TestHop(4);
        Assert(c.TestHopPhase()=="Idle","another client's request was accepted: phase="+c.TestHopPhase());
        for (int tick=1; tick<=30; tick++) c.TestPushTick(pusher,.04f*tick);
        Assert(Mathf.Abs(c.transform.position.y-RestRoot)<.01f && c.TestHopPhase()=="Idle",
            "another client's request lifted the cart: "+c.transform.position+" phase="+c.TestHopPhase());
        for (int i=0;i<5;i++) c.TestPushTick(pusher,0f);
        // No pusher attached: the request has nobody to carry.
        c.IsAttached=false; c.TestHop(3);
        Assert(c.TestHopPhase()=="Idle","a request with no attached pusher was accepted: phase="+c.TestHopPhase());
        for (int tick=1; tick<=30; tick++) c.TestPushTick(pusher,.04f*tick);
        Assert(Mathf.Abs(c.transform.position.y-RestRoot)<.01f && c.TestHopPhase()=="Idle",
            "an un-attached cart hopped on a request: "+c.transform.position+" phase="+c.TestHopPhase());
        // The attached pusher is accepted; once the hop is in the air a second request is refused (it would reopen the armed phase).
        c.IsAttached=true; c.AttachedClientId=3;
        for (int i=0;i<5;i++) c.TestPushTick(pusher,0f);
        ArmHop(c,pusher);
        for (int tick=1; tick<=15 && c.TestHopPhase()!="Following"; tick++) c.TestPushTick(pusher,.05f*tick);
        Assert(c.TestHopPhase()=="Following","the accepted hop never left the floor with its pusher");
        c.TestHop(3);
        Assert(c.TestHopPhase()=="Following","a second request during a hop restarted it: phase="+c.TestHopPhase());
        for (int i=0;i<80;i++) c.TestPushTick(pusher,0f);
        Assert(c.IsAttached && c.TestGrounded() && c.TestHopPhase()=="Idle" && Mathf.Abs(c.transform.position.y-RestRoot)<.02f,
            "the cart did not land after the refused second request: "+c.transform.position+" phase="+c.TestHopPhase());
    }
    private static void HopOverheadObstruction()
    {
        var c=HopCart(out var pusher);
        // Cart top at rest = root + MotionCenter.y + MotionHalfExtents.y = root + 1.37 m; the ceiling
        // bottom sits .3 m above it. The ceiling is clear of the pusher's own height (players are
        // ignored by the sweep in any case).
        float ceilingBottom=RestRoot+PayloadCartController.MotionCenter.y+PayloadCartController.MotionHalfExtents.y+.3f;
        Box(new Vector3(0,ceilingBottom+.5f,0),new Vector3(4,1,4));
        ArmHop(c,pusher);
        float peak=0f;
        for (int tick=1; tick<=95; tick++)
        {
            c.TestPushTick(pusher,Parabola(tick,35,1.2f));
            float top=c.transform.position.y+PayloadCartController.MotionCenter.y+PayloadCartController.MotionHalfExtents.y;
            Assert(top<=ceilingBottom+.005f,"the cart top passed the ceiling at tick "+tick+": top="+top+" ceiling="+ceilingBottom);
            peak=Mathf.Max(peak,c.transform.position.y);
        }
        Assert(peak>RestRoot+.1f,"the cart never rose under the ceiling, so the obstruction was not exercised: peak="+peak);
        Assert(c.IsAttached && c.TestGrounded() && Mathf.Abs(c.transform.position.y-RestRoot)<.02f && c.TestHopPhase()=="Idle",
            "the cart did not come down grounded and attached after the pusher landed: "+c.transform.position+" phase="+c.TestHopPhase());
    }
    private static void HopGraceTimeout()
    {
        var c=HopCart(out var pusher);
        ArmHop(c,pusher);
        int airborne=0, releasedAfter=-1;
        for (int tick=1; tick<=150; tick++)
        {
            c.TestPushTick(pusher,Mathf.Min(.8f,.08f*tick));
            if (!c.IsAttached) { releasedAfter=airborne; break; }
            if (c.transform.position.y>RestRoot+.1f) airborne++;
        }
        Assert(releasedAfter>=0,"the pusher was never released while the cart hung in the air");
        float seconds=releasedAfter*HopStep;
        // The grace is 1.5 s of hop time; the count starts a step or two after the clock does.
        Assert(seconds>=1.4f && seconds<=1.6f,"the pusher was released after "+seconds+" s of airborne time, not at the 1.5 s grace");
        Assert(c.TestHopPhase()=="Idle","the hop is still running after the grace expired: phase="+c.TestHopPhase());
        float previous=c.transform.position.y; Assert(previous>RestRoot+.5f,"the cart was not held up when the grace expired: "+previous);
        for (int i=0;i<100 && !(c.TestGrounded() && c.transform.position.y<RestRoot+.02f);i++)
        {
            c.TestTick();
            Assert(c.transform.position.y<=previous+.001f,"the released cart hovered or rose: "+previous+" -> "+c.transform.position.y);
            previous=c.transform.position.y;
        }
        Assert(c.TestGrounded() && Mathf.Abs(c.transform.position.y-RestRoot)<.02f,"the released cart did not fall to the floor: "+c.transform.position);
        Assert(!c.IsAttached,"the released cart took its pusher back");
    }
    private static void HopArmedTimeout()
    {
        var c=HopCart(out var pusher);
        c.TestHop(3);
        for (int i=0;i<50;i++) c.TestPushTick(pusher,0f);
        Assert(c.TestHopPhase()=="Armed","the request expired before its 1.5 s: phase="+c.TestHopPhase());
        for (int i=0;i<35;i++) c.TestPushTick(pusher,0f);
        Assert(c.TestHopPhase()=="Idle","an armed request whose pusher never rose did not expire: phase="+c.TestHopPhase());
        Assert(c.IsAttached && c.TestGrounded() && Mathf.Abs(c.transform.position.y-RestRoot)<.01f,
            "the expired request disturbed the cart: "+c.transform.position);
        for (int tick=1; tick<=30; tick++)
        {
            c.TestPushTick(pusher,.04f*tick);
            Assert(Mathf.Abs(c.transform.position.y-RestRoot)<.01f,"a late rise lifted the cart after the request expired at tick "+tick+": "+c.transform.position);
        }
        Assert(c.IsAttached && c.TestHopPhase()=="Idle","a late rise disturbed the attached cart: phase="+c.TestHopPhase());
    }
    private static void HopVerticalSeparation()
    {
        var c=HopCart(out var pusher);
        for (int i=0;i<5;i++) c.TestPushTick(pusher,2.9f);
        Assert(c.IsAttached && c.TestHopPhase()=="Idle" && Mathf.Abs(c.transform.position.y-RestRoot)<.01f,
            "a pusher 2.9 m above the handle was released or lifted the cart: "+c.transform.position);
        c.TestPushTick(pusher,3.1f);
        Assert(!c.IsAttached,"a pusher 3.1 m above the handle was not released");
        Assert(Mathf.Abs(c.transform.position.y-RestRoot)<.01f,"the release moved the grounded cart: "+c.transform.position);
    }
    // The owner client's cosmetic lift (IsServer = false). Time.unscaledTime does not advance inside
    // one batchmode call, so the owner prediction's time-based grace is not exercised here.
    private static void OwnerLift()
    {
        Floor(); var c=Cart(new Vector3(0,RestRoot,0)); c.IsServer=false; c.IsAttached=true; c.AttachedClientId=3;
        var player=Driver(c);
        Assert(!c.TestOwnerLift(out _),"an idle cart reported an owner lift");
        player.isJumping=true; c.TestLocalHop(player);
        Vector3 handle=player.transform.position;
        player.transform.position=handle+Vector3.up*.6f; Physics.SyncTransforms(); c.TestLocalHop(player);
        Assert(c.TestOwnerLift(out float lift) && Mathf.Abs(lift-.6f)<.01f,"a .6 m pusher rise did not lift the visual by .6 m: "+lift);
        // The replicated root catches up .4 m: the visual only has the remainder to add.
        c.transform.position=new Vector3(0,RestRoot+.4f,0); Physics.SyncTransforms(); c.TestLocalHop(player);
        Assert(c.TestOwnerLift(out lift) && Mathf.Abs(lift-.2f)<.01f,"the lift did not shrink to the .2 m the root had not covered: "+lift);
        // A ceiling .3 m above the (unmoved) cart top stops the cosmetic lift too; the sweep keeps its 2.5 cm skin.
        c.transform.position=new Vector3(0,RestRoot,0);
        float ceilingBottom=RestRoot+PayloadCartController.MotionCenter.y+PayloadCartController.MotionHalfExtents.y+.3f;
        Box(new Vector3(0,ceilingBottom+.5f,0),new Vector3(4,1,4));
        c.TestLocalHop(player);
        Assert(c.TestOwnerLift(out lift) && lift<=.3f+.001f && Mathf.Abs(lift-.3f)<.05f,"the owner lift passed the ceiling .3 m above the cart: "+lift);
        // The pusher is back on the floor and no longer jumping: the prediction ends.
        player.transform.position=handle; player.isJumping=false; Physics.SyncTransforms();
        c.TestLocalHop(player);
        Assert(!c.TestOwnerLift(out lift) && lift==0f,"the owner lift survived the pusher's landing: "+lift);
    }
    // A second jump after landing on a higher surface restarts the owner prediction from its own takeoff.
    // The harness player's thisController is null, so the controller-grounded end is not exercised here:
    // the prediction from the first jump is still set when the second edge arrives, which is exactly what
    // the restart rule has to handle. Time.unscaledTime does not advance in batchmode, so no grace either.
    private static void OwnerLiftRestartsOnElevatedLanding()
    {
        Floor(); var c=Cart(new Vector3(0,RestRoot,0)); c.IsServer=false; c.IsAttached=true; c.AttachedClientId=3;
        var player=Driver(c);
        Vector3 handle=player.transform.position;
        player.isJumping=true; c.TestLocalHop(player);
        player.transform.position=handle+Vector3.up*.6f; Physics.SyncTransforms(); c.TestLocalHop(player);
        Assert(c.TestOwnerLift(out float lift) && Mathf.Abs(lift-.6f)<.01f,"the first jump's .6 m rise did not lift the visual by .6 m: "+lift);
        // Land .3 m above the first takeoff: no longer jumping, root unmoved.
        player.transform.position=handle+Vector3.up*.3f; player.isJumping=false; Physics.SyncTransforms();
        c.TestLocalHop(player);
        // Second jump from there: a new edge, then a .5 m rise.
        player.isJumping=true; c.TestLocalHop(player);
        player.transform.position=handle+Vector3.up*(.3f+.5f); Physics.SyncTransforms(); c.TestLocalHop(player);
        Assert(c.TestOwnerLift(out lift) && Mathf.Abs(lift-.5f)<.01f,"the second jump's lift was not measured from its own takeoff (.5 m expected, .8 m means the first takeoff was kept): "+lift);
    }
    // The visual child (PayloadCart_Visual) is what the owner lift moves. The wheel probes read wheel
    // children's local XZ only, so lifting that child must never change what the motor reads as floor.
    private static void WheelProbesIgnoreVisualLift()
    {
        Floor();
        PayloadCartController Build(float visualLift, out Transform visual)
        {
            var c=Cart(new Vector3(0,RestRoot,0));
            foreach (Transform wheel in new List<Transform>(c.transform.GetComponentsInChildren<Transform>()))
                if (wheel!=c.transform) UnityEngine.Object.DestroyImmediate(wheel.gameObject);
            visual=new GameObject("PayloadCart_Visual").transform; visual.SetParent(c.transform,false);
            visual.localPosition=new Vector3(0,visualLift,0);
            foreach (float x in new[]{-.299f,.299f}) foreach (float z in new[]{-.5635f,.5635f})
            { var wheel=new GameObject("wheel"); wheel.transform.SetParent(visual,false); wheel.transform.localPosition=new Vector3(x,0,z); }
            Physics.SyncTransforms(); return c;
        }
        var cart=Build(0f,out var visualRoot);
        var state=new PayloadCartGroundSampler.SampleState();
        Assert(PayloadCartGroundSampler.TrySampleCartGround(cart.transform,state,out var rest),"the cart with wheels under its visual child found no floor");
        Assert(rest.FreshMask==15 && Mathf.Abs(rest.SupportY)<.001f,"the resting sample is not four wheels on the floor: mask="+rest.FreshMask+" support="+rest.SupportY);
        visualRoot.localPosition=new Vector3(0,.8f,0); Physics.SyncTransforms();
        PayloadCartGroundSampler.InvalidateFootprintCache();
        Assert(PayloadCartGroundSampler.TrySampleCartGround(cart.transform,state,out var lifted),"lifting the visual child lost the floor");
        Assert(lifted.FreshMask==rest.FreshMask && Mathf.Abs(lifted.SupportY-rest.SupportY)<.001f,
            "an .8 m visual lift changed the wheel probes: mask "+rest.FreshMask+"->"+lifted.FreshMask+" support "+rest.SupportY+"->"+lifted.SupportY);
        // A cart first sampled while its visual is already lifted reads the same floor.
        UnityEngine.Object.DestroyImmediate(cart.gameObject); PayloadCartGroundSampler.ResetSessionCaches();
        var raised=Build(.8f,out _);
        Assert(PayloadCartGroundSampler.TrySampleCartGround(raised.transform,new PayloadCartGroundSampler.SampleState(),out var first),"a cart first sampled with a lifted visual found no floor");
        Assert(first.FreshMask==rest.FreshMask && Mathf.Abs(first.SupportY-rest.SupportY)<.001f,
            "a cart first sampled while lifted reads different floor: mask "+first.FreshMask+" support "+first.SupportY);
    }

}
