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
        Check("held cart accelerates then brakes without teleporting", Drive);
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
        Check("magnet pull rolls an unheld cart at the pull speed with no slope gravity", MagnetPullSlope);
        Check("magnet-pulled cart stops at a ledge instead of rolling off", MagnetPullLedge);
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
    private static GameObject Box(Vector3 position, Vector3 size, float pitch = 0f)
    {
        var obj = new GameObject("test geometry"); Objects.Add(obj);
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
        Box(new Vector3(.43f + .02f + .05f, 1f, 0f), new Vector3(.1f, 2f, .1f));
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
        // A wall across the corridor with a 1.8 m door on its centre line. The cart is 0.86 m
        // across, so it clears the jamb only inside 0.47 m of that line; starting 0.8 m off it
        // overlaps the left jamb by a third of a metre - a collision, not a squeeze.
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
        Tick(c,80,0f); Assert(c.transform.position.z < before && c.transform.position.z > before-.6f,"braking distance wrong");
        Assert(c.TestGetVelocity().magnitude < .01f,"did not stop");
    }
    private static void Turn()
    {
        Floor(); Box(new Vector3(.8f,1,0),new Vector3(.1f,2,3)); var c=Cart(new Vector3(0,.1f,0));
        Tick(c,2); c.IsAttached=true; Tick(c,120,0,1);
        var overlaps=Physics.OverlapBox(c.transform.position+c.transform.rotation*new Vector3(0,.72f,0),new Vector3(.43f,.6f,.7f),c.transform.rotation);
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
    // #1305 H1: the pull is the cart's whole flat velocity, so across a 15 degree slope it neither
    // drifts downhill nor falls short of the pull speed.
    private static void MagnetPullSlope()
    {
        Box(new Vector3(0,-.5f,0),new Vector3(15,1,15),15); var c=Cart(new Vector3(0,.12f,0)); Tick(c,2);
        Vector3 start=c.transform.position;
        for (int i=0;i<50;i++) c.TestPull(new Vector3(3f,0,0));
        Vector3 moved=c.transform.position-start;
        Assert(Mathf.Abs(moved.x-3f)<.15f,"pulled cart did not travel at the pull speed: "+moved);
        Assert(Mathf.Abs(moved.z)<.05f,"pulled cart drifted downhill: "+moved);
        Assert(c.TestGrounded(),"pulled cart left the slope: "+c.transform.position);
    }
    // #1305 H1: a magnet pulling a cart toward a drop stops it at the lip, like a held cart.
    private static void MagnetPullLedge()
    {
        var c=LedgePlatform();
        for (int i=0;i<120;i++) c.TestPull(new Vector3(0,0,-3f));
        Assert(Mathf.Abs(c.transform.position.y-.1f)<.05f,"pulled cart left the platform surface: "+c.transform.position);
        Assert(c.transform.position.z > LipZ-.001f && c.transform.position.z < LipZ+.07f,
            "pulled cart did not stop at the lip: "+c.transform.position);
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

}
