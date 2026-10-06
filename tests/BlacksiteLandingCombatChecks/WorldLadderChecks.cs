using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Escalations._Shared;
using Object=UnityEngine.Object;
public static class BlacksiteWorldLadderChecks
{
    public static void Run()
    {
        try { Check(); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    // #874 S5.1 (#873): the vertical column of an authored world ladder. The geometry is built
    // here rather than read from a moon scene, because the extracted scenes are an optional
    // fixture input and the column rule has to be provable wherever the landing checks run.
    // BlacksitePhysicalStep works against StartOfRound.collidersAndRoomMaskAndDefault, which is
    // Default(0) + Room(8) + Colliders(11) = 2305, the mask the ladder checks below already use.
    const int PhysicalMask = 2305;
    // The 2026-09-09 Offense ladder: 8.51 m of rise (7.86 -> 16.37) with a short authored lateral
    // leg at each end, which is the shape BlacksiteWorldLadder.Validate hands the motor.
    static Vector3[] ColumnPoints()
        => new[]{new Vector3(0,0,0),new Vector3(0,0,1.2f),new Vector3(0,8.51f,1.2f),new Vector3(0,8.51f,2.4f)};
    // What BlacksiteNavigator.TickWorldLadder hands the motor: the column's own body test.
    static Func<Vector3,bool> ColumnSpace(int self,BlacksiteWorldLadderColumn column)
        => next=>column.SpaceFree((ulong)self,next.y);
    // Four members over one column at one frame rate. useColumn=false reproduces the 2026-09-09
    // admission (BlacksitePassageQueue.Request without Advance, Release on completion), which is
    // single occupancy; it is measured and logged for contrast, never asserted as correct.
    static float Squad(int fps,Vector3[] points,bool useColumn,string label)
    {
        bool up=points[3].y>points[0].y;
        var walkers=new GameObject[4];var motors=new BlacksiteWorldLadderMotor[4];
        var mounted=new bool[4];var done=new bool[4];var mountAt=new float[4];
        var queue=new BlacksitePassageQueue();
        var column=new BlacksiteWorldLadderColumn();
        column.SetSpan(Mathf.Min(points[0].y,points[3].y),Mathf.Max(points[0].y,points[3].y));
        float dt=1f/fps,firstMount=-1f,lastEnd=-1f;
        for(int i=0;i<4;i++){walkers[i]=new GameObject("ColumnWalker"+i);walkers[i].transform.position=points[0];}
        try
        {
            for(int frame=0;frame<fps*150;frame++)
            {
                float now=frame*dt;
                for(int i=0;i<4;i++)
                {
                    if(done[i]||mounted[i])continue;
                    if(!queue.Request((ulong)i,now))continue;
                    if(useColumn)
                    {
                        if(!column.TryAdmit((ulong)i,up,points[0].y,now,out string refusal))
                        { Require(!string.IsNullOrEmpty(refusal),"a refused climber must be told why ("+label+" "+fps+" fps)");continue; }
                        // Admission ends on mount; occupancy belongs to the column from here.
                        queue.Advance((ulong)i,now);
                    }
                    mounted[i]=true;mountAt[i]=now;motors[i]=new BlacksiteWorldLadderMotor(points);
                    if(firstMount<0f)firstMount=now;
                }
                for(int i=0;i<4;i++)
                {
                    if(!mounted[i]||done[i])continue;
                    int self=i;
                    queue.Request((ulong)i,now);
                    if(useColumn)column.Report((ulong)i,walkers[i].transform.position.y,now);
                    var result=motors[i].Tick(walkers[i].transform,dt,PhysicalMask,false,
                        useColumn?ColumnSpace(i,column):null,
                        useColumn?(Func<bool>)(()=>column.CanRetreat((ulong)self)):null);
                    Require(result!=BlacksitePassageResult.Blocked,"column climb blocked ("+label+" "+fps+" fps): "+motors[i].Reason);
                    if(result==BlacksitePassageResult.Complete)
                    { done[i]=true;queue.Release((ulong)i);if(useColumn)column.Release((ulong)i);lastEnd=now; }
                }
                if(useColumn)
                    Require(column.SpanOccupants<=column.MaxOccupants,
                        "the column never carries more bodies than clear spans ("+label+" "+fps+" fps): "+column.SpanOccupants+" of "+column.MaxOccupants);
                for(int i=0;i<4;i++)for(int j=i+1;j<4;j++)
                {
                    if(!mounted[i]||done[i]||!mounted[j]||done[j])continue;
                    float gap=Mathf.Abs(walkers[i].transform.position.y-walkers[j].transform.position.y);
                    Require(gap>=1.96f,"two column occupants closer than the 1.96m body column ("+label+" "+fps+" fps): members "+i+"/"+j+" gap="+gap.ToString("0.00"));
                }
                if(done[0]&&done[1]&&done[2]&&done[3])break;
            }
            Require(done[0]&&done[1]&&done[2]&&done[3],"four members must clear one 8.51m column ("+label+" "+fps+" fps)");
            float worst=0f;for(int i=1;i<4;i++)worst=Mathf.Max(worst,mountAt[i]-mountAt[i-1]);
            float total=lastEnd-firstMount;
            Debug.Log("world ladder column "+label+" at "+fps+" fps: mounts "+string.Join("/",mountAt.Select(t=>t.ToString("0.00")))
                +"s, worst interval "+worst.ToString("0.00")+"s, squad total "+total.ToString("0.00")+"s"+(useColumn?"":" (single-occupancy contrast)"));
            if(!useColumn)return worst;
            Require(worst<=3f,"successive mounts on one column must be at most 3.00s apart ("+label+" "+fps+" fps, worst="+worst.ToString("0.00")+"s)");
            Require(total<=18f,"four members must clear one 8.51m column within 18.00s ("+label+" "+fps+" fps, took "+total.ToString("0.00")+"s)");
            return worst;
        }
        finally{for(int i=0;i<4;i++)Object.DestroyImmediate(walkers[i]);}
    }
    // Two ascents and one descent share a column. Direction mixing is forbidden, so the descent
    // waits for the column to empty and the two never overlap.
    static void MixedDirection()
    {
        var ascent=ColumnPoints();var descent=(Vector3[])ascent.Clone();Array.Reverse(descent);
        var directions=new[]{true,true,false};
        var walkers=new GameObject[3];var motors=new BlacksiteWorldLadderMotor[3];
        var mounted=new bool[3];var done=new bool[3];
        var queue=new BlacksitePassageQueue();var column=new BlacksiteWorldLadderColumn();
        column.SetSpan(0f,8.51f);
        for(int i=0;i<3;i++){walkers[i]=new GameObject("MixedWalker"+i);walkers[i].transform.position=directions[i]?ascent[0]:descent[0];}
        try
        {
            bool descentMounted=false;
            for(int frame=0;frame<60*180;frame++)
            {
                float now=frame/60f;
                for(int i=0;i<3;i++)
                {
                    if(done[i]||mounted[i])continue;
                    var route=directions[i]?ascent:descent;
                    if(!queue.Request((ulong)i,now))continue;
                    if(!column.TryAdmit((ulong)i,directions[i],route[0].y,now,out _))continue;
                    queue.Advance((ulong)i,now);
                    mounted[i]=true;motors[i]=new BlacksiteWorldLadderMotor(route);
                    if(!directions[i])descentMounted=true;
                }
                for(int i=0;i<3;i++)
                {
                    if(!mounted[i]||done[i])continue;
                    int self=i;
                    if(!directions[i])
                        Require(!(mounted[0]&&!done[0])&&!(mounted[1]&&!done[1]),"a descent must never share the column with an ascent");
                    queue.Request((ulong)i,now);column.Report((ulong)i,walkers[i].transform.position.y,now);
                    var result=motors[i].Tick(walkers[i].transform,1f/60,PhysicalMask,false,ColumnSpace(i,column),()=>column.CanRetreat((ulong)self));
                    Require(result!=BlacksitePassageResult.Blocked,"mixed-direction climb blocked: "+motors[i].Reason);
                    if(result==BlacksitePassageResult.Complete){done[i]=true;queue.Release((ulong)i);column.Release((ulong)i);}
                }
                if(done[0]&&done[1]&&done[2])break;
            }
            Require(done[0]&&done[1]&&done[2]&&descentMounted,"the descent still gets its turn once the ascents clear the column");
        }
        finally{for(int i=0;i<3;i++)Object.DestroyImmediate(walkers[i]);}
    }
    static GameObject Obstruction(Vector3 centre)
    {
        var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.name="NewLadderObstruction";
        box.transform.position=centre;box.transform.localScale=new Vector3(2,.3f,2);Physics.SyncTransforms();return box;
    }
    // The pre-column assertion, unchanged in meaning: one blocked climber descends to its entry
    // without teleporting. It still holds with the retreat rule in force.
    static void SingleBlockedClimb()
    {
        var points=ColumnPoints();
        var walker=new GameObject("BlockedColumnWalker");walker.transform.position=points[0];
        var box=Obstruction(new Vector3(0,4f,1.2f));
        try
        {
            var motor=new BlacksiteWorldLadderMotor(points);bool blocked=false;
            for(int i=0;i<60*90;i++)
            {
                var before=walker.transform.position;
                var result=motor.Tick(walker.transform,1f/60,PhysicalMask,false,null);
                Require(Vector3.Distance(before,walker.transform.position)<=BlacksitePhysicalStep.WalkSpeed/60f+.001f,"blocked climb position jumped");
                if(result==BlacksitePassageResult.Blocked){blocked=true;break;}
            }
            Require(blocked&&Vector3.Distance(walker.transform.position,points[0])<.03f,"blocked climb must descend to its entry without teleporting");
        }
        finally{Object.DestroyImmediate(box);Object.DestroyImmediate(walker);Physics.SyncTransforms();}
    }
    // A blocked upper climber holds while a body is below it; the lower one is the first to move
    // down, and only once it is off the column may the upper follow. Bottom-first, always.
    static void BottomFirstRetreat()
    {
        var points=ColumnPoints();
        var walkers=new[]{new GameObject("StackUpper"),new GameObject("StackLower")};
        var mounted=new[]{true,false};var done=new[]{false,false};
        var motors=new BlacksiteWorldLadderMotor[2];
        var column=new BlacksiteWorldLadderColumn();column.SetSpan(0f,8.51f);
        GameObject box=null;
        try
        {
            for(int i=0;i<2;i++)walkers[i].transform.position=points[0];
            Require(column.TryAdmit(0UL,true,points[0].y,0f,out _),"the first climber mounts");
            motors[0]=new BlacksiteWorldLadderMotor(points);
            float now=0f;
            // Let the upper climber open a legal headway, then obstruct the column above it.
            while(walkers[0].transform.position.y<3f&&now<10f)
            {
                now+=1f/60;column.Report(0UL,walkers[0].transform.position.y,now);
                motors[0].Tick(walkers[0].transform,1f/60,PhysicalMask,false,ColumnSpace(0,column),()=>column.CanRetreat(0UL));
            }
            float mountedAt=walkers[0].transform.position.y;
            Require(mountedAt>=3f,"the upper climber reached its parking height: "+mountedAt.ToString("0.00"));
            // The slab sits just above the standing capsule, so the next step upward is refused and
            // the pose the climber already holds is not.
            box=Obstruction(new Vector3(0,mountedAt+2.01f,1.2f));
            Require(column.TryAdmit(1UL,true,points[0].y,now,out _),"the lower climber mounts at a legal headway");
            motors[1]=new BlacksiteWorldLadderMotor(points);mounted[1]=true;
            float parked=mountedAt,minGap=float.PositiveInfinity;int firstToDescend=-1;
            for(int frame=0;frame<60*120;frame++)
            {
                now+=1f/60;
                for(int i=0;i<2;i++)
                {
                    if(done[i])continue;
                    int self=i;
                    float before=walkers[i].transform.position.y;
                    column.Report((ulong)i,before,now);
                    var result=motors[i].Tick(walkers[i].transform,1f/60,PhysicalMask,false,ColumnSpace(i,column),()=>column.CanRetreat((ulong)self));
                    float after=walkers[i].transform.position.y;
                    if(after<before-.001f&&firstToDescend<0)firstToDescend=i;
                    if(i==0)
                    {
                        if(!done[1])Require(after>=parked-.001f,"a blocked upper climber holds while a body is below it: y="+after.ToString("0.00")+" from "+parked.ToString("0.00"));
                        parked=Mathf.Max(parked,after);
                    }
                    if(result==BlacksitePassageResult.Blocked){done[i]=true;column.Release((ulong)i);}
                }
                if(!done[0]&&!done[1])minGap=Mathf.Min(minGap,Mathf.Abs(walkers[0].transform.position.y-walkers[1].transform.position.y));
                if(done[0]&&done[1])break;
            }
            Require(firstToDescend==1,"the lowest occupant of an ascending stack is the first to back down");
            Require(done[1]&&Vector3.Distance(walkers[1].transform.position,points[0])<.03f,"the lower climber unwinds to its entry");
            Require(done[0]&&Vector3.Distance(walkers[0].transform.position,points[0])<.03f,"the upper climber follows it down once the column below is clear");
            Require(minGap>=1.96f,"a stalled pair never closes inside the 1.96m body column: closest was "+minGap.ToString("0.00")+"m");
        }
        finally{if(box!=null)Object.DestroyImmediate(box);foreach(var w in walkers)Object.DestroyImmediate(w);Physics.SyncTransforms();}
    }
    // A refused climber is refused for a bounded time and told why every time.
    static void BoundedWait()
    {
        var column=new BlacksiteWorldLadderColumn();column.SetSpan(0f,8.51f);
        Require(column.RequiredHeadway==2.4f,"the column headway is the 1.96m body column plus clearance");
        Require(column.MaxOccupants==3,"an 8.51m column carries floor(8.51/2.40)=3 bodies, was "+column.MaxOccupants);
        var shortColumn=new BlacksiteWorldLadderColumn();shortColumn.SetSpan(0f,2.5f);
        Require(shortColumn.MaxOccupants==1,"a 2.5m interior ladder stays single occupancy, was "+shortColumn.MaxOccupants);
        var unvalidated=new BlacksiteWorldLadderColumn();
        Require(unvalidated.MaxOccupants==1,"a column with no measured span is single occupancy");
        Require(column.TryAdmit(0UL,true,0f,0f,out _),"first body admitted");
        column.Report(0UL,2.4f,0f);
        Require(column.TryAdmit(1UL,true,0f,0f,out _),"second body admitted at one headway");
        Require(!column.TryAdmit(2UL,true,0f,0f,out string tooClose)&&tooClose.Contains("2.40m is required"),
            "a third body at the mount is refused by headway: "+tooClose);
        column.Report(0UL,4.8f,0f);column.Report(1UL,2.4f,0f);
        Require(column.TryAdmit(2UL,true,0f,0f,out _),"third body admitted at two headways");
        // #1293 R2: the foot has no bounded wait. A fourth body is refused, with a reason, for as
        // long as the column is full - however long that is - and the refusal ends when a span frees.
        for(float t=0f;t<=60f;t+=.5f)
        {
            column.Report(0UL,4.8f,t);column.Report(1UL,2.4f,t);column.Report(2UL,0f,t);
            Require(!column.TryAdmit(3UL,true,0f,t,out string refusal)&&!string.IsNullOrEmpty(refusal),
                "a fourth body is refused with a reason while the column is full, t="+t.ToString("0.0"));
        }
        column.Release(0UL);column.Report(1UL,4.8f,60f);column.Report(2UL,2.4f,60f);
        Require(column.TryAdmit(3UL,true,0f,60f,out _),"a freed span admits the waiting body");
        Require(!column.TryAdmit(4UL,false,8.51f,60f,out string opposed)&&opposed.Contains("up"),
            "an opposing direction is refused by name: "+opposed);
        // Only the body nearest the mount may back down, and a casualty does not reshuffle that.
        Require(column.CanRetreat(3UL)&&!column.CanRetreat(1UL)&&!column.CanRetreat(2UL),
            "only the lowest occupant of an ascending stack may retreat");
        column.Release(3UL);
        Require(column.CanRetreat(2UL)&&!column.CanRetreat(1UL),"the stack unwinds bottom-first as it empties");
    }
    // The peer question the multi-occupancy change turns on: does the motor's per-frame
    // ClearSegment sweep see the body of the climber above? It does not. The solid soldier capsule
    // is on EnemiesNotRendered, deliberately absent from collidersAndRoomMaskAndDefault
    // (BlacksiteBodyCollision), so no peer-ignore predicate is needed and none is added.
    static void PeerSweep()
    {
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="ColumnFloor";
        floor.transform.position=new Vector3(0,-.1f,0);floor.transform.localScale=new Vector3(20,.2f,20);
        var peer=new GameObject("PeerSoldier");var inside=new GameObject("InsideSoldier");
        var sweeper=new GameObject("SweepingClimber");
        try
        {
            peer.transform.position=new Vector3(0,2.4f,0);inside.transform.position=new Vector3(0,.5f,0);
            var peerCapsule=EnemyBodyCollision.Ensure(peer,BlacksiteBodyCollision.ObjectName,BlacksiteBodyCollision.Radius,BlacksiteBodyCollision.Height,BlacksiteBodyCollision.CenterY,false);
            var insideCapsule=EnemyBodyCollision.Ensure(inside,BlacksiteBodyCollision.ObjectName,BlacksiteBodyCollision.Radius,BlacksiteBodyCollision.Height,BlacksiteBodyCollision.CenterY,false);
            BlacksiteBodyCollision.AttachMarker(peerCapsule);BlacksiteBodyCollision.AttachMarker(insideCapsule);
            Require(peerCapsule!=null&&insideCapsule!=null&&!peerCapsule.isTrigger,"the fixture peers carry the real solid soldier capsule");
            int layer=peerCapsule.gameObject.layer;
            Require((PhysicalMask&(1<<layer))==0,"the soldier body layer "+layer+" is outside the physical mask the ladder sweeps");
            sweeper.transform.position=Vector3.zero;Physics.SyncTransforms();
            Require(BlacksitePhysicalStep.ClearSegment(sweeper.transform,Vector3.zero,new Vector3(0,.12f,0),PhysicalMask,null,out _),
                "a climber below a peer at a legal headway is never refused by the column sweep");
            Require(!BlacksitePhysicalStep.ClearSegment(sweeper.transform,Vector3.zero,new Vector3(0,.12f,0),~0,null,out var seen)&&seen!=null,
                "the peer capsule is a real collider that only the mask excludes");
        }
        finally{Object.DestroyImmediate(sweeper);Object.DestroyImmediate(peer);Object.DestroyImmediate(inside);Object.DestroyImmediate(floor);Physics.SyncTransforms();}
    }
    // #874 F07: the four phases a world ladder presents, in order.
    //
    // BlacksiteTraversalPresentation.LadderPoseForPhase names the authored mount state on
    // BlacksiteLadderPhase.Mounting, and BlacksiteWorldLadderMotor.PhaseAt could never return it:
    // it answered Climbing for any target more than a VerticalSegmentThreshold away in y and
    // Approaching or Dismounting otherwise, so every world ladder in the game went from a walk
    // straight into the rise clip and LadderMount/BatonLadderMount was dead code on this path.
    // Asserting the ORDER as well as the presence is what keeps a mount from being reported after
    // the rise has started or during the walk-off.
    static void PhaseSequence()
    {
        var actor=new GameObject("LadderPhaseWalker");
        try
        {
            foreach(bool ascent in new[]{true,false})
            {
                var points=ColumnPoints(); if(!ascent)Array.Reverse(points);
                actor.transform.position=points[0];
                var motor=new BlacksiteWorldLadderMotor(points,Vector3.right);
                var seen=new System.Collections.Generic.List<BlacksiteLadderPhase>();
                for(int frame=0;frame<60*120;frame++)
                {
                    var phase=motor.PhaseAt(actor.transform.position);
                    if(seen.Count==0||seen[seen.Count-1]!=phase)seen.Add(phase);
                    if(motor.Tick(actor.transform,1f/60,0,false,null)==BlacksitePassageResult.Complete)break;
                }
                string label=ascent?"ascent":"descent";
                string order=string.Join(">",seen.Select(p=>p.ToString()).ToArray());
                Require(seen.Count==4&&seen[0]==BlacksiteLadderPhase.Approaching&&seen[1]==BlacksiteLadderPhase.Mounting
                        &&seen[2]==BlacksiteLadderPhase.Climbing&&seen[3]==BlacksiteLadderPhase.Dismounting,
                    "a world ladder "+label+" presents approach, mount, climb and dismount once each and in that order, saw "+order);
            }
            Debug.Log("PASS world ladder phase order: the authored mount state is reachable in both directions.");
        }
        finally{Object.DestroyImmediate(actor);}
    }
    // #874 F07: a climber that may never unwind still ends.
    //
    // The 60 s budget retreated the body only when the column allowed it to back down, and simply
    // fell through otherwise - so a member held behind a lead that never moves was neither
    // retreated nor blocked, kept ticking, and held its column slot against the rest of the squad
    // for the remainder of the round. Blocked is the bounded outcome: the navigator releases the
    // queue and the column and re-plans.
    static void BlockedWithoutRetreat()
    {
        var actor=new GameObject("NoRetreatClimber");
        try
        {
            var points=ColumnPoints();
            actor.transform.position=points[0];
            var motor=new BlacksiteWorldLadderMotor(points);
            bool blocked=false; float seconds=0f;
            for(int frame=0;frame<60*200;frame++)
            {
                seconds+=1f/60;
                // Admitted and climbing for two seconds, then refused every step by a peer while
                // never being the lowest body on the column: the exact state of a follower stacked
                // behind a stalled lead.
                var result=motor.Tick(actor.transform,1f/60,PhysicalMask,false,
                    frame<120?null:(Func<Vector3,bool>)(_=>false),()=>false);
                if(result==BlacksitePassageResult.Blocked){blocked=true;break;}
            }
            Require(blocked,"a climber that may never unwind must still end its 60s budget in a bounded outcome");
            // The motor's own bound: the 60s climb budget, then the #874 P07 settle back down, which
            // ends at the column's descent at climb speed or at its own 6s blocked run.
            float descent=0f;for(int i=1;i<points.Length;i++)descent+=Vector3.Distance(points[i-1],points[i]);
            float motorBound=60f+descent/BlacksiteLandingGearPolicy.ClimbSpeed+6f+.1f;
            Require(seconds<=motorBound,
                "and end it on the motor's own budget rather than an outer one ("+motorBound.ToString("0.0")+"s), took "+seconds.ToString("0.0")+"s");
            Debug.Log("PASS world ladder spent budget: a body that may not retreat blocks after "+seconds.ToString("0.0")+"s.");
        }
        finally{Object.DestroyImmediate(actor);}
    }
    public static void Column()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);Physics.SyncTransforms();
        var ascent=ColumnPoints();var descent=(Vector3[])ascent.Clone();Array.Reverse(descent);
        foreach(int fps in new[]{30,60,120})
        {
            float serialised=Squad(fps,ascent,false,"ascent");
            float columned=Squad(fps,ascent,true,"ascent");
            Require(columned<serialised-2f,"the column, not the queue, is what delivers the concurrency: "+columned.ToString("0.00")+"s vs "+serialised.ToString("0.00")+"s");
            Squad(fps,descent,true,"descent");
        }
        MixedDirection();
        SingleBlockedClimb();
        BottomFirstRetreat();
        BoundedWait();
        PeerSweep();
        // #874 F07: the vertical repairs - the phase the presentation reads and the spent budget
        // of a body that may not unwind.
        PhaseSequence();
        BlockedWithoutRetreat();
        Debug.Log("PASS world-ladder column (#874 S5.1)");
    }
    static void FacingChecks()
    {
        var actor=new GameObject("LadderFacingWalker");
        try
        {
            foreach(bool ascent in new[]{true,false})
            {
                var points=ColumnPoints(); if(!ascent)Array.Reverse(points);
                actor.transform.position=points[0];
                var motor=new BlacksiteWorldLadderMotor(points,Vector3.right);
                Require(Vector3.Angle(motor.Facing,Vector3.right)<.01f,"mount faces authored rungs in either direction");
                bool vertical=false,exit=false;
                for(int frame=0;frame<1200;frame++)
                {
                    var result=motor.Tick(actor.transform,1f/60,0,false,null);
                    float y=actor.transform.position.y;
                    if(y>.2f&&y<8.3f)
                    { vertical=true;Require(Vector3.Angle(motor.Facing,Vector3.right)<.01f,"vertical climb faces rungs"); }
                    if(Vector3.Distance(actor.transform.position,points[3])<.2f)
                    { exit=true;Require(Vector3.Angle(motor.Facing,(points[3]-points[2]).normalized)<.01f,"walk-off faces its actual exit"); }
                    if(result==BlacksitePassageResult.Complete)break;
                }
                Require(vertical&&exit,"facing fixture traverses vertical and walk-off segments");
                actor.transform.position=points[0];motor=new BlacksiteWorldLadderMotor(points,Vector3.right);
                for(int frame=0;frame<200;frame++)motor.Tick(actor.transform,1f/60,0,false,null);
                for(int frame=0;frame<370;frame++)motor.Tick(actor.transform,1f/60,0,false,_=>false);
                Require(motor.Reason!=null&&Vector3.Angle(motor.Facing,Vector3.right)<.01f,"blocked retreat keeps facing the rungs");
                for(int frame=0;frame<500;frame++)
                {
                    Require(Vector3.Angle(motor.Facing,Vector3.right)<.01f,"returning climber keeps facing rungs");
                    if(motor.Tick(actor.transform,1f/60,0,false,null)==BlacksitePassageResult.Blocked)break;
                }
                Require(Vector3.Distance(actor.transform.position,points[0])<.03f,"retreat returns to entry");
            }
            Debug.Log("PASS world ladder rung facing: ascent, descent, walk-off and blocked retreat.");
        }
        finally { Object.DestroyImmediate(actor); }
    }
    public static void Check()
    {
        FacingChecks();
        Column();
        const string moon="Level2Assurance";
        if(!File.Exists("Assets/Moons/"+moon+".unity")) return;
        EditorSceneManager.OpenScene("Assets/Moons/"+moon+".unity"); Physics.SyncTransforms();
        var all=Object.FindObjectsOfType<Transform>();var surface=all.Single(t=>t.name=="FixtureNavSurface");
        var data=AssetDatabase.LoadAssetAtPath<NavMeshData>(AssetDatabase.GUIDToAssetPath(File.ReadAllText("Assets/Moons/"+moon+".navguid")));
        var nav=NavMesh.AddNavMeshData(data,surface.position,surface.rotation);
        foreach(var link in Object.FindObjectsOfType<OffMeshLink>())link.UpdatePositions();
        BlacksiteLandingSearchChecks.RegisterLadders(all);
        var actor=new GameObject("WorldLadderWalker");
        try
        {
            var ladder=BlacksiteWorldLadder.All.First(l=>l.TryPoints(2305,out _,out _));
            ladder.TryPoints(2305,out var up,out _);
            foreach(int fps in new[]{30,60,120}) foreach(bool ascent in new[]{true,false})
            {
                var points=(Vector3[])up.Clone();if(!ascent)Array.Reverse(points);
                var route=new BlacksiteLandingGeometry.RouteCheck(actor.transform,points[0],points[3],2305,groundNavTolerance:.6f,allowWorldLadders:true);
                while(!route.Complete)route.Advance();
                Require(route.Success,"authored ladder route rejected: "+route.Reason);
                var walk=new BlacksiteLandingGeometry.RouteCheck(actor.transform,points[0],points[3],2305,groundNavTolerance:.6f);
                while(!walk.Complete)walk.Advance();Require(!walk.Success,"ordinary walking must not bypass the platform wall");
                actor.transform.position=points[0];var motor=new BlacksiteWorldLadderMotor(points);bool complete=false;float dt=1f/fps;
                for(int i=0;i<fps*45;i++)
                {
                    var before=actor.transform.position;bool paused=i>=fps*2&&i<fps*4;
                    var result=motor.Tick(actor.transform,dt,2305,paused,null);
                    Require(Vector3.Distance(before,actor.transform.position)<=BlacksitePhysicalStep.WalkSpeed*dt+.001f,"ladder position jumped");
                    if(paused)Require(before==actor.transform.position,"stun must pause the climb");
                    Require(result!=BlacksitePassageResult.Blocked,"ladder failed: "+motor.Reason);
                    if(result==BlacksitePassageResult.Complete){complete=true;break;}
                }
                Require(complete&&Vector3.Distance(actor.transform.position,points[3])<.03f,"ladder did not reach supported endpoint");
            }
            actor.transform.position=up[0];var blockedMotor=new BlacksiteWorldLadderMotor(up);
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.name="NewLadderObstruction";box.transform.position=up[1]+Vector3.up*4;box.transform.localScale=new Vector3(2,.3f,2);Physics.SyncTransforms();
            bool blocked=false;
            for(int i=0;i<60*40;i++) if(blockedMotor.Tick(actor.transform,1f/60,2305,false,null)==BlacksitePassageResult.Blocked){blocked=true;break;}
            Object.DestroyImmediate(box);
            Require(blocked&&Vector3.Distance(actor.transform.position,up[0])<.03f,"blocked climb must descend to its entry without teleporting");
            // #874 S4.0b: the [UAT][WorldLadder] occupants/lead fields read the queue's real
            // admission state, and reading it must not change who is admitted.
            var queue=new BlacksitePassageQueue();
            Require(queue.OccupantCount==0&&queue.WaitingCount==0&&!queue.TryGetAdmittedHead(out _),"an idle ladder queue reports no occupant");
            Require(queue.Request(1,0f),"ladder head admitted");
            Require(queue.OccupantCount==1&&queue.WaitingCount==1,"an admitted head is one occupant");
            Require(queue.TryGetAdmittedHead(out ulong head)&&head==1UL,"the admitted head is named");
            Require(!queue.Request(2,.1f),"a second climber waits behind the head");
            Require(queue.OccupantCount==1&&queue.WaitingCount==2,"a waiting climber is not an occupant");
            Require(queue.OccupantCount==1&&queue.TryGetAdmittedHead(out _),"reading the queue must not change admission");
            queue.Release(1);
            Require(queue.OccupantCount==0&&!queue.TryGetAdmittedHead(out _),"a released head leaves no occupant");
            Debug.Log("PASS authored Assurance ladder: both directions at 30/60/120 FPS, physical sweeps, stun pause, ordinary-walk rejection, dynamic obstruction return, read-only ladder-queue occupancy reporting.");
        }
        finally {Object.DestroyImmediate(actor);nav.Remove();BlacksiteWorldLadder.All.Clear();}
    }
    static void Require(bool condition,string reason){if(!condition)throw new Exception(reason);}
}
