using UnityEngine;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Upgrades.BatteryShield;
using static Checks;
var battery=new ExternalBatteryStation();
Check(!battery.ApplyDamage(0,"bump"),"Zero damage cannot break a battery");
ShipSystemsController.Server=false;Check(!battery.ApplyDamage(100,"client"),"Clients cannot apply authoritative damage");ShipSystemsController.Server=true;
for(int i=0;i<2;i++)Check(battery.ApplyDamage(1,"player"),"Player melee contributes durability");
battery.ApplyDamage(1,"masked",true);Check(battery._controller.Warnings==1,"Mixed damage reaches critical once");
battery.ApplyDamage(2,"gun");Check(battery._controller.Breaks==0,"Five damage preserves final hit");
battery.ApplyDamage(1,"player");Check(battery._controller.Breaks==1 && !battery.DamageAvailable,"Six damage breaks and disables target");
Check(!battery.ApplyDamage(100,"duplicate") && battery._controller.Breaks==1,"Already-broken target cannot break twice");
Check(battery._controller.SabotageFeedback==1 && battery._controller.DamageFeedback==4,"Player hits do not invoke enemy feedback");
battery=new ExternalBatteryStation{Required=9};battery.ApplyDamage(6,"blast");Check(!battery._controller.BatteryBroken,"Reinforcement survives six damage");battery.ApplyDamage(3,"gun");Check(battery._controller.BatteryBroken,"Reinforcement breaks at nine");
battery=new ExternalBatteryStation();battery.ApplyDamage(5,"gun");Time.unscaledTime+=26;battery.ApplyDamage(1,"player");Check(!battery._controller.BatteryBroken,"Existing quiet-period recovery is preserved");
Check(battery.CanHitFrom(new Vector3(1,0,0),3.5f),"Nearby unobstructed hit accepted");Check(!battery.CanHitFrom(new Vector3(4,0,0),3.5f),"Out-of-range hit rejected");
Physics.Blocked=true;Check(!battery.CanHitFrom(new Vector3(1,0,0),3.5f),"Wall prevents damage");Physics.Blocked=false;
Check(!battery.CanHitFrom(new Vector3(float.NaN,0,0),3.5f),"Invalid coordinates rejected");Check(!battery.CanHitFrom(new Vector3(float.PositiveInfinity,0,0),3.5f),"Infinite coordinates rejected");
var emergency=new ShipSystemsController();ShipSystemsController.Landed=false;StartOfRound.Instance.inShipPhase=true;
// An outage that begins in orbit lasts until it is repaired or the ship next leaves a moon (#1760).
emergency.TestFailureComplete();Check(emergency.BatteryBroken && emergency.Lever.triggerScript.interactable,"An outage that begins in orbit keeps the emergency landing lever");
emergency.TestPhaseTick();Check(emergency.BatteryBroken,"The orbit tick does not repair an outage that began in orbit");
StartOfRound.Instance.inShipPhase=false;ShipSystemsController.Landed=true;emergency.TestPhaseTick();Check(!emergency.Lever.triggerScript.interactable && emergency.BatteryBroken,"Landing with an outage that began in orbit reapplies the lockout without clearing the outage");
emergency.TestRestore();Check(emergency.Lever.triggerScript.interactable && !emergency.BatteryBroken,"Real repair releases landed lockout");
// #1433: the enemy walk runs on a 0.25 s cadence, the swing pulse must not; one saboteur held at the socket among a dead entry and a soldier.
var siege=new ExternalBatteryStation();siege.Required=1000;float t0=Time.unscaledTime+100;
RoundManager.Instance.SpawnedEnemies.AddRange(new EnemyAI[]{new MaskedPlayerEnemy{isEnemyDead=true,AtSocket=true},new(){AtSocket=true},new MaskedPlayerEnemy{AtSocket=true}});
var pulses=new List<float>();for(int f=0,seen=0;f<60*20;f++){Time.unscaledTime=t0+f/60f;siege.TestTickSabotage();if(siege._controller.SabotageFeedback>seen){seen=siege._controller.SabotageFeedback;pulses.Add(f/60f);}}
Check(pulses.Count>0 && pulses[0]>=ExternalBatteryStation.HitInterval-1e-3f && pulses[0]<=ExternalBatteryStation.HitInterval+2/60f,"First monster hit lands one BatteryHitIntervalSeconds after contact begins");
bool evenPulses=pulses.Count>=11;for(int i=1;i<pulses.Count;i++){float gap=pulses[i]-pulses[i-1];evenPulses&=gap>=ExternalBatteryStation.HitInterval-1e-3f && gap<=ExternalBatteryStation.HitInterval+2/60f;}
Check(evenPulses,"Monster damage pulses every BatteryHitIntervalSeconds while a saboteur stays in contact");
// #1498: a hard-invalidated stand holds contact until a replacement is published.
int siegeFeedbackBeforeHold=siege._controller.SabotageFeedback;siege.IsSabotageSearchPending=true;
for(int f=0;f<3;f++){Time.unscaledTime+=ExternalBatteryStation.HitInterval+.01f;siege.TestTickSabotage();}
Check(siege._controller.SabotageFeedback==siegeFeedbackBeforeHold,"#1498 hard-invalidated stand cannot keep dealing contact damage while its replacement search is pending");
siege.IsSabotageSearchPending=false;siege.TestTickSabotage();
Check(siege._controller.SabotageFeedback==siegeFeedbackBeforeHold,"#1498 resumed contact waits a full swing interval rather than hitting immediately after a pending search");
Time.unscaledTime+=ExternalBatteryStation.HitInterval+.01f;siege.TestTickSabotage();
Check(siege._controller.SabotageFeedback==siegeFeedbackBeforeHold+1,"#1498 contact damage resumes after the replacement stand is published");
// #1433: a plain soldier is never a candidate, so only the full SpawnedEnemies walk reads it; bound the shipped walk to the cadence.
var cadence=new ExternalBatteryStation();cadence.Required=1000;float c0=Time.unscaledTime+100;var probe=new EnemyAI{enemyName="Blacksite Soldier"};
RoundManager.Instance.SpawnedEnemies.Clear();RoundManager.Instance.SpawnedEnemies.AddRange(new EnemyAI[]{new MaskedPlayerEnemy{AtSocket=true},probe});
int readsPerWalk=0;for(int f=0;f<60*20;f++){Time.unscaledTime=c0+f/60f;cadence.TestTickSabotage();if(f==0)readsPerWalk=probe.DeadReads;}
int allowedWalks=(int)MathF.Floor(20/BatteryAttackerScan<EnemyAI>.IntervalSeconds)+1;RoundManager.Instance.SpawnedEnemies.Clear();
Check(readsPerWalk>=1 && probe.DeadReads<=readsPerWalk*allowedWalks,"Shipped FindSaboteurs walks the spawned list at most once per 0.25 s cadence");
// #1525 S7c: run host protection through the real damage receiver and monster swing scheduler.
ExternalBatteryStation ResetShieldStation()
{
    ExternalBatteryStation.DamageModifier=null;BatteryShieldSettings.Reset();ShipSystemsController.Server=true;
    ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=ExternalBatteryStation.HitInterval;
    RoundManager.Instance.SpawnedEnemies.Clear();Time.unscaledTime=0f;
    return new ExternalBatteryStation{Required=1000};
}
List<float> ShieldPulses(ExternalBatteryStation station,int duration)
{
    RoundManager.Instance.SpawnedEnemies.Clear();
    RoundManager.Instance.SpawnedEnemies.AddRange(new EnemyAI[]{new MaskedPlayerEnemy{isEnemyDead=true,AtSocket=true},new(){AtSocket=true},new MaskedPlayerEnemy{AtSocket=true}});
    float contact=Time.unscaledTime+100f;var hits=new List<float>();
    for(int frame=0,seen=station._controller.SabotageFeedback;frame<=duration*60;frame++)
    {
        Time.unscaledTime=contact+frame/60f;station.TestTickSabotage();
        if(station._controller.SabotageFeedback>seen){seen=station._controller.SabotageFeedback;hits.Add(frame/60f);}
    }
    return hits;
}
bool ShieldCadenceIs(List<float> hits,float interval)=>hits.Count>=2&&MathF.Abs(hits[0]-interval)<=2/60f&&MathF.Abs(hits[1]-hits[0]-interval)<=2/60f;
var shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);
Check(shield.ApplyDamage(10,"gun")&&shield.TestAccumulatedHits==5,"[S7c-R1] Host shield halves a ten-damage hit");
shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);
Check(shield.ApplyDamage(1,"melee")&&shield.TestAccumulatedHits==1,"[S7c-R2] Host shield preserves one damage from a one-damage hit");
shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);
Check(shield.ApplyDamage(3,"gun")&&shield.TestAccumulatedHits==2,"[S7c-R3] Host shield rounds three damage up to two");
shield=ResetShieldStation();ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=4f;BatteryShieldHost.Apply(1,true);
bool shieldSixSecondCadence=ShieldCadenceIs(ShieldPulses(shield,14),6f);
shield=ResetShieldStation();ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=4f;
Check(shieldSixSecondCadence&&ShieldCadenceIs(ShieldPulses(shield,10),4f),"[S7c-R4] Shield delays first and subsequent monster hits to six seconds versus four unshielded");
shield=ResetShieldStation();ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=4f;BatteryShieldHost.Apply(0,true);
bool unownedDamage=shield.ApplyDamage(10,"gun")&&shield.TestAccumulatedHits==10;
Check(unownedDamage&&ShieldCadenceIs(ShieldPulses(shield,10),4f),"[S7c-R5] Level zero preserves ten damage and four-second swings");
shield=ResetShieldStation();ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=4f;BatteryShieldHost.Apply(1,true);BatteryShieldSettings.Enabled=()=>false;
bool disabledDamage=shield.ApplyDamage(10,"gun")&&shield.TestAccumulatedHits==10;
Check(BatteryShieldHost.Installed&&disabledDamage&&ShieldCadenceIs(ShieldPulses(shield,10),4f),"[S7c-R6] Disabled installed shield preserves ten damage and four-second swings");
shield=ResetShieldStation();ShipSystemsController.Server=false;BatteryShieldHost.Apply(1,false);
Check(ExternalBatteryStation.DamageModifier==null&&!shield.ApplyDamage(10,"client")&&shield.TestAccumulatedHits==0,"[S7c-R7] Client installs no modifier and cannot apply battery damage");
shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);var ownedModifier=ExternalBatteryStation.DamageModifier;
bool hostInstalled=BatteryShieldHost.Installed;BatteryShieldHost.Apply(1,true);
bool sameModifier=ReferenceEquals(ownedModifier,ExternalBatteryStation.DamageModifier);
BatteryShieldHost.Apply(0,true);bool uninstalled=!BatteryShieldHost.Installed&&ExternalBatteryStation.DamageModifier==null;
BatteryShieldHost.Apply(1,true);BatteryShieldHost.Apply(1,false);
bool clientRemoved=!BatteryShieldHost.Installed&&ExternalBatteryStation.DamageModifier==null;
var foreignModifier=new ForeignBatteryDamageModifier();ExternalBatteryStation.DamageModifier=foreignModifier;BatteryShieldHost.Apply(0,true);
Check(hostInstalled&&sameModifier&&uninstalled&&clientRemoved&&!BatteryShieldHost.Installed&&ReferenceEquals(foreignModifier,ExternalBatteryStation.DamageModifier),"[S7c-R8] Install is idempotent and removal preserves a foreign modifier across ownership and role changes");
shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);BatteryShieldSettings.DamageFactor=()=>.1f;
bool minimumHit=shield.ApplyDamage(1,"melee")&&shield.TestAccumulatedHits==1;
shield.Repair();BatteryShieldSettings.DamageFactor=()=>0f;
bool clampedDamage=shield.ApplyDamage(100,"blast")&&shield.TestAccumulatedHits==10;
ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=4f;BatteryShieldSettings.AttackIntervalFactor=()=>9f;
Check(minimumHit&&clampedDamage&&ShieldCadenceIs(ShieldPulses(shield,42),20f),"[S7c-R9] Minimum factor preserves one damage and out-of-range factors clamp to 0.1 damage and fivefold intervals");
shield=ResetShieldStation();BatteryShieldHost.Apply(1,true);BatteryShieldSettings.DamageFactor=()=>.3f;
bool pointThreeHit=shield.ApplyDamage(10,"gun")&&shield.TestAccumulatedHits==3;
shield.Repair();BatteryShieldSettings.DamageFactor=()=>.50001f;
Check(pointThreeHit&&shield.ApplyDamage(2,"melee")&&shield.TestAccumulatedHits==2,"[S7c-R10] Rounding uses the configured factor exactly: 10 x 0.3 adds 3 and 2 x 0.50001 adds 2");
ExternalBatteryStation.DamageModifier=null;BatteryShieldSettings.Reset();
ShipSystemsBootstrap.BatteryHitIntervalSeconds.Value=ExternalBatteryStation.HitInterval;RoundManager.Instance.SpawnedEnemies.Clear();
// #1560 S11: StormyWeather.LightningStrike calls Landmine.SpawnExplosion(
// strikePosition + Vector3.up * 0.25f, spawnExplosionEffect: false, 2.4f, 5f), default nonLethalDamage 50.
// RadMechAI.SetExplosion calls Landmine.SpawnExplosion(explosionPosition - forwardRotation * 0.1f,
// true, 1f, 7f, 30, 65f|35f, explosionPrefab). Both use the existing host explosion adapter.
{
    var blast = new ExternalBatteryStation();
    bool blockedBefore = Physics.Blocked;
    var hitsBefore = Physics.Hits;
    var roomBefore = StartOfRound.Instance.shipInnerRoomBounds;
    var modifierBefore = ExternalBatteryStation.DamageModifier;
    float timeBefore = Time.unscaledTime;
    try
    {
        Physics.Blocked = false;
        Physics.Hits = Array.Empty<RaycastHit>();
        ExternalBatteryStation.DamageModifier = null;
        Check(blast.HitFromExplosion(new Vector3(0, 0, -2.4f), 2.4f, 5f, 50) &&
            blast._controller.Breaks == 1 && !blast.DamageAvailable,
            "[S11-L1] Lightning at its 2.4 m kill range breaks the battery");

        blast._controller.TestResetRunState();
        blast.Repair();
        int breaksBefore = blast._controller.Breaks;
        bool lightningFirst = blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50);
        bool lightningSurvived = blast._controller.Breaks == breaksBefore && blast.TestAccumulatedHits == 3;
        Check(ExternalBatteryStation.ExplosionDamage(2.5f, 2.4f, 50) == 3 && lightningFirst && lightningSurvived &&
            blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) && blast._controller.Breaks == breaksBefore + 1,
            "[S11-L2] Lightning beyond kill range deals derived 3");

        blast._controller.TestResetRunState();
        blast.Repair();
        breaksBefore = blast._controller.Breaks;
        Check(!blast.HitFromExplosion(new Vector3(0, 0, -5.1f), 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 0 && blast._controller.Breaks == breaksBefore,
            "[S11-L3] Lightning beyond its 5 m damage range does nothing");

        blast._controller.TestResetRunState();
        blast.Repair();
        Check(blast.HitFromExplosion(new Vector3(0, 0, -1f), 1f, 7f, 30) &&
            blast._controller.Breaks == breaksBefore + 1 && !blast.DamageAvailable,
            "[S11-M1] Old Bird missile at its 1 m kill range breaks the battery");

        blast._controller.TestResetRunState();
        blast.Repair();
        breaksBefore = blast._controller.Breaks;
        bool missileFirstTwo = blast.HitFromExplosion(new Vector3(0, 0, -3f), 1f, 7f, 30) &&
            blast.TestAccumulatedHits == 2 &&
            blast.HitFromExplosion(new Vector3(0, 0, -3f), 1f, 7f, 30);
        bool missileSurvived = blast._controller.Breaks == breaksBefore && blast.TestAccumulatedHits == 4;
        Check(ExternalBatteryStation.ExplosionDamage(3f, 1f, 30) == 2 && missileFirstTwo && missileSurvived &&
            blast.HitFromExplosion(new Vector3(0, 0, -3f), 1f, 7f, 30) && blast._controller.Breaks == breaksBefore + 1,
            "[S11-M2] Old Bird missile between 1 and 7 m deals derived 2");

        blast._controller.TestResetRunState();
        blast.Repair();
        breaksBefore = blast._controller.Breaks;
        Check(!blast.HitFromExplosion(new Vector3(0, 0, -7.1f), 1f, 7f, 30) &&
            blast.TestAccumulatedHits == 0 && blast._controller.Breaks == breaksBefore,
            "[S11-M3] Old Bird missile beyond 7 m does nothing");

        var shipRoot = new Transform();
        blast.TestMount(shipRoot, Quaternion.LookRotation(Vector3.up, Vector3.right)); // Hull outward is -Z.
        var shipHull = new Collider();
        var hullParent = new Transform();
        hullParent.SetParent(shipRoot, false);
        shipHull.transform.SetParent(hullParent, false);
        var shipHits = new[] { new RaycastHit { collider = shipHull } };
        Physics.Blocked = true;
        Physics.Hits = shipHits;
        Vector3 overhead = new(0, 2f, 1f); // Behind the mount plane, outside the room, within lightning kill range.
        Check(blast.CanHitFrom(overhead, 5f, blast: true) && blast.HitFromExplosion(overhead, 2.4f, 5f, 50) &&
            blast._controller.Breaks == breaksBefore + 1,
            "[S11-O1] Overhead strike on the hull above the battery is not cover");

        blast._controller.TestResetRunState();
        blast.Repair();
        breaksBefore = blast._controller.Breaks;
        Vector3 ownFace = new(0, 0, -0.8f);
        Check(blast.CanHitFrom(ownFace, 7f, blast: true) && blast.HitFromExplosion(ownFace, 1f, 7f, 30) &&
            blast._controller.Breaks == breaksBefore + 1,
            "[S11-O2] Missile bursting on the battery's own hull face is not cover");

        blast._controller.TestResetRunState();
        blast.Repair();
        StartOfRound.Instance.shipInnerRoomBounds = new BoxCollider { center = overhead, size = Vector3.one };
        Check(!blast.CanHitFrom(overhead, 5f, blast: true) && !blast.HitFromExplosion(overhead, 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 0 && !blast._controller.BatteryBroken,
            "[S11-O3] Interior blast stays covered by the hull");
        StartOfRound.Instance.shipInnerRoomBounds = roomBefore;

        Vector3 farSide = new(0, 0, 3f);
        Check(!blast.CanHitFrom(farSide, 5f, blast: true) && !blast.HitFromExplosion(farSide, 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 0 && !blast._controller.BatteryBroken,
            "[S11-O4] Far-side blast behind the hull stays covered");

        Physics.Hits = new[] { new RaycastHit { collider = shipHull }, new RaycastHit { collider = new Collider() } };
        Check(!blast.CanHitFrom(overhead, 5f, blast: true) && !blast.HitFromExplosion(overhead, 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 0 && !blast._controller.BatteryBroken,
            "[S11-O5] Non-ship cover above still blocks an overhead strike");
        Physics.Hits = shipHits;

        StartOfRound.Instance.shipInnerRoomBounds = null;
        Check(!blast.CanHitFrom(overhead, 5f, blast: true) && !blast.HitFromExplosion(overhead, 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 0 && !blast._controller.BatteryBroken,
            "[S11-O6] Unknown room bounds keep the hull as cover");
        StartOfRound.Instance.shipInnerRoomBounds = roomBefore;
        Check(!blast.CanHitFrom(overhead, 5f) && !blast.CanHitFrom(ownFace, 7f),
            "[S11-O7] Player melee and shotgun keep the ship hull as cover overhead and on the mount face");
        Physics.Blocked = false;
        Physics.Hits = hitsBefore;

        blast._controller.TestResetRunState();
        blast.Repair();
        BatteryShieldHost.Apply(1, true); // Same real host modifier and default settings as the S7c fixture.
        Check(blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 2 && !blast._controller.BatteryBroken,
            "[S11-S1] Battery Shield scales lightning blast damage");
        BatteryShieldHost.Apply(0, true);

        blast._controller.TestResetRunState();
        blast.Repair();
        breaksBefore = blast._controller.Breaks;
        bool beforeQuiet = blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 3;
        Time.unscaledTime += 26f;
        bool afterQuiet = blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) &&
            blast.TestAccumulatedHits == 3 && blast._controller.Breaks == breaksBefore;
        blast._controller.TestResetRunState();
        blast.Repair();
        bool withoutQuiet = blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) &&
            blast.HitFromExplosion(new Vector3(0, 0, -2.5f), 2.4f, 5f, 50) &&
            blast._controller.Breaks == breaksBefore + 1;
        Check(beforeQuiet && afterQuiet && withoutQuiet,
            "[S11-D1] Lightning blast damage decays after the 25 s quiet period");
    }
    finally
    {
        Physics.Blocked = blockedBefore;
        Physics.Hits = hitsBefore;
        StartOfRound.Instance.shipInnerRoomBounds = roomBefore;
        ExternalBatteryStation.DamageModifier = modifierBefore;
        Time.unscaledTime = timeBefore;
        blast.Repair();
    }
}
// #1433 S14 A1: the exterior battery's staged first-time build. The recorders stand in for the station's real step actions.
var buildOnePass=new List<BatteryStationBuildPlan.Step>();var buildOnePassPlan=new BatteryStationBuildPlan(buildOnePass.Add);buildOnePassPlan.RunToCompletion();
var buildStaged=new List<BatteryStationBuildPlan.Step>();var buildStagedPlan=new BatteryStationBuildPlan(buildStaged.Add);
bool buildGatesClosed=!buildStagedPlan.RootActive && !buildStagedPlan.InteractionReachable;int buildFrames=0;
while(!buildStagedPlan.IsComplete && buildFrames<100){buildStagedPlan.Advance();buildFrames++;if(!buildStagedPlan.IsComplete)buildGatesClosed&=!buildStagedPlan.RootActive && !buildStagedPlan.InteractionReachable && !buildStaged.Contains(BatteryStationBuildPlan.Step.ActivateRoot);}
Check(buildStagedPlan.IsComplete && buildFrames==BatteryStationBuildPlan.FrameCount && buildFrames>1,"#1433 S14 A1: the staged battery build completes after its frame count, over more than one frame");
Check(buildStaged.SequenceEqual(buildOnePass) && buildStaged.Count==BatteryStationBuildPlan.StepCount && buildStaged.Distinct().Count()==BatteryStationBuildPlan.StepCount,"#1433 S14 A1: the staged battery build runs every one-pass step once, in the one-pass order");
Check(buildGatesClosed,"#1433 S14 A1: the battery root stays inactive and no interaction is reachable on every frame before completion");
Check(buildStagedPlan.RootActive && buildStagedPlan.InteractionReachable && buildOnePassPlan.RootActive && buildOnePassPlan.InteractionReachable,"#1433 S14 A1: once the battery build completes its root is active and interaction is reachable");
BatteryStationBuildPlan buildBoundsPlan=null;var buildActiveAtStep=new Dictionary<BatteryStationBuildPlan.Step,bool>();
buildBoundsPlan=new BatteryStationBuildPlan(s=>buildActiveAtStep[s]=buildBoundsPlan.RootActive);while(buildBoundsPlan.Advance()){}
Check(buildActiveAtStep[BatteryStationBuildPlan.Step.BuildDamageReceiver] && buildActiveAtStep[BatteryStationBuildPlan.Step.AttachWorkingSpark] && buildActiveAtStep[BatteryStationBuildPlan.Step.RefreshVisuals],"#1433 S14 A1: the steps that read renderer bounds (damage collider, spark anchor, broken drop) run only on an active root");
Check(buildOnePass.IndexOf(BatteryStationBuildPlan.Step.BuildDamageReceiver)<buildOnePass.IndexOf(BatteryStationBuildPlan.Step.PlaceRoot),"#1433 S14 A1: the damage collider is sized before the root takes its layout pose, as the one-pass build sized it");
// Destroy() during a build resets the plan with the partial tree; the next probe builds again from the first step.
int buildRoots=0;var buildRebuilt=new List<BatteryStationBuildPlan.Step>();
var buildRebuildPlan=new BatteryStationBuildPlan(s=>{buildRebuilt.Add(s);if(s==BatteryStationBuildPlan.Step.CreateRoot)buildRoots++;});
buildRebuildPlan.Advance();buildRebuildPlan.Advance();buildRebuildPlan.Reset();buildRoots=0;buildRebuilt.Clear();
bool buildClosedAfterReset=!buildRebuildPlan.Started && !buildRebuildPlan.RootActive && !buildRebuildPlan.InteractionReachable;
for(int f=0;f<100 && !buildRebuildPlan.IsComplete;f++)buildRebuildPlan.Advance();
for(int f=0;f<3;f++)buildRebuildPlan.Advance();buildRebuildPlan.RunToCompletion();
Check(buildClosedAfterReset && buildRoots==1 && buildRebuilt.SequenceEqual(buildOnePass) && buildRebuildPlan.InteractionReachable,"#1433 S14 A1: Reset() mid-build then a new build completes from the first step with exactly one root");
buildRebuildPlan.Reset();
Check(!buildRebuildPlan.RootActive && !buildRebuildPlan.InteractionReachable && !buildRebuildPlan.IsComplete,"#1433 S14 A1: Reset() after completion closes the root and interaction gates again");
// #1460 S1 ExteriorPlacement
Bounds exteriorRoom=new(new Vector3(0,0,0),new Vector3(4,4,4));
Vector3 exteriorSocket=new(2.2f,1,0);
Vector3 exteriorOutward=BatteryExteriorPlacement.OutwardDirection(exteriorRoom,exteriorSocket,new Vector3(-1,0,0));
Check(exteriorOutward==new Vector3(1,0,0),"#1460 S1 outward direction follows the hull instead of an inward model forward");
Check(BatteryExteriorPlacement.OutwardDirection(exteriorRoom,Vector3.zero,new Vector3(0,2,-3))==new Vector3(0,0,-1),"#1460 S1 interior socket uses the horizontal fallback forward");
Check(BatteryExteriorPlacement.OutwardDirection(exteriorRoom,Vector3.zero,new Vector3(0,1,0))==Vector3.forward,"#1460 S1 vertical fallback still produces an outward horizontal direction");
Vector3 exteriorFront=new(2.7f,1,0);
Vector3[] exteriorStands={new(1,0,0),new(-3,0,0),new(2.7f,0,0),new(3.6f,0,0)};
Check(BatteryExteriorPlacement.TryChooseStand(exteriorStands,exteriorStands.Length,exteriorRoom,exteriorFront,out Vector3 exteriorStand,out int rejectedStands)&&exteriorStand==exteriorStands[2]&&rejectedStands==1,"#1480 S9 stand chooses the admissible candidate nearest the front target");
Check(exteriorStand!=exteriorStands[3]&&Vector3.Dot(exteriorStands[3]-exteriorSocket,exteriorOutward)>Vector3.Dot(exteriorStand-exteriorSocket,exteriorOutward),"#1480 S9 max-outward negative control is farther out but loses to the front stand");
Vector3[] marginStands={new(2.2f,0,0),new(2.3f,0,0)};
Check(BatteryExteriorPlacement.TryChooseStand(marginStands,2,exteriorRoom,marginStands[0],out exteriorStand,out rejectedStands)&&exteriorStand==marginStands[1]&&rejectedStands==1,"#1480 S9 arrival clearance rejects and counts a stand 0.20 m outside the room, accepting one 0.30 m outside");
Vector3[] tiedStands={new(2.7f,0,-.5f),new(2.7f,0,.5f)};
Check(BatteryExteriorPlacement.TryChooseStand(tiedStands,2,exteriorRoom,exteriorFront,out exteriorStand,out _)&&exteriorStand==tiedStands[0],"#1480 S9 exact front-distance ties retain the earliest candidate");
Vector3[] differentHeightStands={new(2.8f,0,0),new(2.7f,50,0)};
Check(BatteryExteriorPlacement.TryChooseStand(differentHeightStands,2,exteriorRoom,exteriorFront,out exteriorStand,out _)&&exteriorStand==differentHeightStands[1],"#1480 S9 front-distance ranking ignores candidate height");
Vector3[] interiorStands={new(1,0,0),new(2.1f,0,0),new(4,0,0)};
Check(!BatteryExteriorPlacement.TryChooseStand(interiorStands,2,exteriorRoom,exteriorFront,out _,out rejectedStands)&&rejectedStands==2,"#1460 S1 all interior or margin stands fail closed without reading stale buffer entries");
Check(MathF.Abs(BatteryExteriorPlacement.FootprintExitDistance(exteriorRoom,new Vector3(1,10,0),Vector3.right,.25f)-1.25f)<1e-4f,"#1480 S9 an inside socket exits the expanded footprint along outward, independent of height");
Check(BatteryExteriorPlacement.FootprintExitDistance(exteriorRoom,new Vector3(2.3f,0,0),Vector3.right,.25f)==0f,"#1480 S9 a socket already outside the expanded footprint needs no exit distance");
Check(MathF.Abs(BatteryExteriorPlacement.FootprintExitDistance(exteriorRoom,new Vector3(1,0,0),new Vector3(1,0,1),.25f)-1.25f*MathF.Sqrt(2f))<1e-4f,"#1480 S9 a diagonal outward exits through the nearer expanded face");
Vector3[] dropGrounds={new(1,0,0),new(2.4f,0,0),new(3,0,1),new(4,0,0)};
Vector3 exteriorDrop=BatteryExteriorPlacement.ChooseDropPoint(dropGrounds,dropGrounds.Length,exteriorRoom,Vector3.zero,exteriorOutward);
Check(exteriorDrop==dropGrounds[2]&&!BatteryExteriorPlacement.IsInsideShipRoom(exteriorRoom,exteriorDrop,BatteryExteriorPlacement.DropRoomMargin),"#1460 S1 drop uses the first ground hit beyond the expanded hull");
Vector3[] belowHullGrounds={new(0,-10,0),new(3,-10,0)};
Check(BatteryExteriorPlacement.ChooseDropPoint(belowHullGrounds,2,exteriorRoom,new Vector3(0,-10,0),exteriorOutward)==belowHullGrounds[1],"#1460 S1 drop rejects ground below the hull footprint before lifting the model");
Vector3[] trappedGrounds={new(0,-1,0),new(1,-1,0)};
Vector3 pushedDrop=BatteryExteriorPlacement.ChooseDropPoint(trappedGrounds,2,exteriorRoom,new Vector3(0,-1,0),new Vector3(-1,0,-1));
Check(pushedDrop.y==-1&&!BatteryExteriorPlacement.IsInsideShipRoom(exteriorRoom,pushedDrop,BatteryExteriorPlacement.DropRoomMargin)&&(pushedDrop.x< -2.5f||pushedDrop.z< -2.5f),"#1460 S1 trapped drop pushes beyond the expanded hull along the outward direction at ground height");
Vector3 emptyDrop=BatteryExteriorPlacement.ChooseDropPoint(trappedGrounds,0,exteriorRoom,new Vector3(0,-1,0),exteriorOutward);
Check(emptyDrop.x>2.5f&&emptyDrop.y==-1,"#1460 S1 missing ground hits still push the drop outside");
Vector3[] handBackNodes={new(29,0,0),new(30,20,0),new(31,0,0),new(40,0,0)};
Check(BatteryExteriorPlacement.ChooseHandBackNode(handBackNodes,handBackNodes.Length,Vector3.zero,new Vector3(29.2f,0,0))==2,"#1460 S1 hand-back prefers the nearest node at least 30 horizontal metres from the ship");
handBackNodes[1]=new(30,0,0);
Check(BatteryExteriorPlacement.ChooseHandBackNode(handBackNodes,handBackNodes.Length,Vector3.zero,new Vector3(29.2f,0,0))==1,"#1460 S1 a node exactly 30 horizontal metres away qualifies for hand-back");
Vector3[] nearShipNodes={new(28,100,0),new(-29,0,0),new(10,0,0)};
Check(BatteryExteriorPlacement.ChooseHandBackNode(nearShipNodes,nearShipNodes.Length,Vector3.zero,new Vector3(28,0,0))==1,"#1460 S1 hand-back without distant nodes chooses the farthest from the ship");
Check(BatteryExteriorPlacement.ChooseHandBackNode(handBackNodes,0,Vector3.zero,Vector3.zero)==-1,"#1460 S1 hand-back with no nodes leaves vanilla local search available");
var exteriorBoundsFixture=StartOfRound.Instance.shipInnerRoomBounds;
StartOfRound.Instance.shipInnerRoomBounds=new(){center=exteriorRoom.center,size=exteriorRoom.size};
var doorwayBattery=new ExternalBatteryStation();doorwayBattery.Required=1000;
var doorwayMasked=new MaskedPlayerEnemy{AtSocket=true};
RoundManager.Instance.SpawnedEnemies.Clear();RoundManager.Instance.SpawnedEnemies.Add(doorwayMasked);
Time.unscaledTime+=100;doorwayBattery.TestTickSabotage();
Time.unscaledTime+=ExternalBatteryStation.HitInterval+.01f;doorwayBattery.TestTickSabotage();
Check(doorwayBattery._controller.SabotageFeedback==0,"#1460 S1 live contact inside the ship room cannot damage the battery");
doorwayMasked.transform.position=new(3,0,0);doorwayBattery.TestTickSabotage();
Time.unscaledTime+=ExternalBatteryStation.HitInterval+.01f;doorwayBattery.TestTickSabotage();
Check(doorwayBattery._controller.SabotageFeedback==1,"#1460 S1 the same saboteur can swing after clearing the ship room");
doorwayMasked.transform.position=Vector3.zero;
Time.unscaledTime+=ExternalBatteryStation.HitInterval+.01f;doorwayBattery.TestTickSabotage();
Check(doorwayBattery._controller.SabotageFeedback==1,"#1460 S1 re-entering the ship room revokes contact damage");
StartOfRound.Instance.shipInnerRoomBounds.size=Vector3.zero;
Check(!ExternalBatteryStation.TryGetShipInnerRoomBounds(out _),"#1460 S1 zero-sized ship room bounds are unavailable");
StartOfRound.Instance.shipInnerRoomBounds=exteriorBoundsFixture;
RoundManager.Instance.SpawnedEnemies.Clear();
// #1461: an authored socket inside the room uses the hull normal, not the model's vertical forward.
BatteryHullMount.ComputePose(Vector3.zero,new Vector3(0,0,-1),Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out _,out Quaternion hullFallbackRotation);
Vector3 hullFallbackOutward=BatteryHullMount.OutwardFromRootRotation(hullFallbackRotation);
Check(MountNear(hullFallbackOutward,new Vector3(0,0,-1))&&MathF.Abs((hullFallbackRotation*Vector3.forward).y)>.99f,"#1461 ComputePose root -X recovers hull outward while root forward is vertical");
Bounds hullFallbackRoom=new(new Vector3(0,0,0),new Vector3(4,4,4));
Vector3 hullFallbackSocket=new(0,1,-1.535f);
Vector3 hullOutward=BatteryExteriorPlacement.OutwardDirection(hullFallbackRoom,hullFallbackSocket,hullFallbackOutward);
Check(MountNear(hullOutward,new Vector3(0,0,-1)),"#1461 socket 0.465 m inside the room keeps the authored hull outward fallback");
Vector3[] hullStands=new Vector3[16];
for(int ring=0;ring<2;ring++)for(int direction=0;direction<8;direction++){float halfYaw=direction*MathF.PI/8f;Quaternion yaw=new(0,MathF.Sin(halfYaw),0,MathF.Cos(halfYaw));Vector3 candidate=hullFallbackSocket+yaw*hullOutward*(.8f+ring*.6f);candidate.y=0;hullStands[ring*8+direction]=candidate;}
Vector3 hullFrontTarget=hullFallbackSocket+hullOutward*BatteryExteriorPlacement.FrontStandDistance(hullFallbackRoom,hullFallbackSocket,hullOutward,BatteryHullMount.SocketToBayFront);hullFrontTarget.y=0;
Vector3[] hullFrontStands=new Vector3[17];hullFrontStands[0]=hullFrontTarget;Array.Copy(hullStands,0,hullFrontStands,1,hullStands.Length);
Check(BatteryExteriorPlacement.TryChooseStand(hullFrontStands,hullFrontStands.Length,hullFallbackRoom,hullFrontTarget,out Vector3 hullStand,out _)&&MountNear(hullStand,hullFrontTarget)&&!BatteryExteriorPlacement.IsInsideShipRoom(hullFallbackRoom,hullStand),"#1480 S9 authored hull fallback selects the front probe ahead of either ring");
Check(BatteryExteriorPlacement.TryChooseStand(hullStands,hullStands.Length,hullFallbackRoom,hullFrontTarget,out hullStand,out _)&&MountNear(hullStand,hullStands[0])&&!BatteryExteriorPlacement.IsInsideShipRoom(hullFallbackRoom,hullStand),"#1480 S9 without a front probe the straight-out 0.8 m ring stand wins over the 1.4 m ring");
Vector3 hullSocketGround=new(hullFallbackSocket.x,0,hullFallbackSocket.z);
Vector3 hullLateral=new(-hullOutward.z,0,hullOutward.x);
Vector3[] hullDrops=new Vector3[9];
for(int ring=0;ring<3;ring++)for(int side=0;side<3;side++){float distance=ring==0?1.1f:ring==1?1.6f:2.2f;float offset=side==0?0f:side==1?-.45f:.45f;hullDrops[ring*3+side]=hullSocketGround+hullOutward*distance+hullLateral*offset;}
Vector3 hullDrop=BatteryExteriorPlacement.ChooseDropPoint(hullDrops,hullDrops.Length,hullFallbackRoom,hullSocketGround,hullOutward);
Check(hullDrop.z<hullFallbackRoom.min.z&&!BatteryExteriorPlacement.IsInsideShipRoom(hullFallbackRoom,hullDrop,BatteryExteriorPlacement.DropRoomMargin),"#1461 authored hull fallback chooses a ground drop outside the near hull and drop margin");
Vector3 hullEmptyDrop=BatteryExteriorPlacement.ChooseDropPoint(hullDrops,0,hullFallbackRoom,hullSocketGround,hullOutward);
Check(hullEmptyDrop.z<hullFallbackRoom.min.z-BatteryExteriorPlacement.DropRoomMargin,"#1461 authored hull fallback pushes a zero-candidate drop beyond the near hull margin");
Vector3 oldHullOutward=BatteryExteriorPlacement.OutwardDirection(hullFallbackRoom,hullFallbackSocket,hullFallbackRotation*Vector3.forward);
Vector3 oldHullEmptyDrop=BatteryExteriorPlacement.ChooseDropPoint(hullDrops,0,hullFallbackRoom,hullSocketGround,oldHullOutward);
Check(MountNear(oldHullOutward,Vector3.forward)&&oldHullEmptyDrop.z>hullFallbackRoom.max.z,"#1461 old vertical root-forward fallback points into the ship and drops on the far side");
// Outward comes from the live pose alone, so any pose resolves the same on a cold start as after an authored pose.
Check(MountNear(BatteryHullMount.MountOutward(hullFallbackRotation),new Vector3(0,0,-1)),"#1461 authored hull pose resolves outward from its own rotation, with no cached state");
BatteryHullMount.ComputePose(Vector3.zero,new Vector3(0,0,-1),new Vector3(MathF.Sin(20f*MathF.PI/180f),MathF.Cos(20f*MathF.PI/180f),0),BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out _,out Quaternion devRolledRotation);
Check(MountNear(BatteryHullMount.MountOutward(devRolledRotation),new Vector3(0,0,-1),1e-3f),"#1461 hull pose rolled off the authored rotation still faces out along the hull normal, warm or cold");
Vector3 devYawNormal=new(MathF.Sin(10f*MathF.PI/180f),0,-MathF.Cos(10f*MathF.PI/180f));
BatteryHullMount.ComputePose(Vector3.zero,devYawNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out _,out Quaternion devYawRotation);
Check(MountNear(BatteryHullMount.MountOutward(devYawRotation),devYawNormal,1e-3f),"#1461 hull pose yawed off the authored mount resolves its own hull outward, not the vertical root forward");
Quaternion devUprightRotation=Quaternion.LookRotation(new Vector3(0,0,-1),Vector3.up);
Check(MountNear(BatteryHullMount.MountOutward(devUprightRotation),new Vector3(0,0,-1),1e-3f),"#1461 upright pose faces out along its root forward");
// #1460 S1 RecoveryAuthority: item-required second-break mode re-evaluation and server validation of restores and technician repairs (#1760).
var recSor=StartOfRound.Instance;bool recPhase=recSor.inShipPhase,recLanded=ShipSystemsController.Landed;var recRoom=recSor.shipInnerRoomBounds;
recSor.shipInnerRoomBounds=new(){center=new(0,0,0),size=new(4,4,4)};
var recLog=Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Log.Lines;
int RecLogs(string text)=>recLog.Count(line=>line.Contains(text));
void RecOnMoon(){recSor.inShipPhase=false;recSor.shipHasLanded=true;recSor.shipIsLeaving=false;ShipSystemsController.Landed=true;}
void RecLeaving(){recSor.inShipPhase=false;recSor.shipHasLanded=false;recSor.shipIsLeaving=true;ShipSystemsController.Landed=false;}
void RecOrbit(){recSor.inShipPhase=true;recSor.shipHasLanded=false;recSor.shipIsLeaving=false;ShipSystemsController.Landed=false;}
GameNetcodeStuff.PlayerControllerB RecCrew(GrabbableObject inHand=null){var crew=new GameNetcodeStuff.PlayerControllerB{currentlyHeldObjectServer=inHand};crew.ItemSlots[0]=inHand;return crew;}
ShipSystemsController RecOutage(params GrabbableObject[] world){ShipSystemsController.WorldItems=world;var outage=new ShipSystemsController();outage.TestBeginItemRequiredOutage();return outage;}
LungProp RecOffShipLung()=>new LungProp{transform=new(){position=new(30,0,0)}};
GrabbableObject RecSpare()=>new GrabbableObject{name="LGUShipSystems_SpareBatteryItem"};
RecOnMoon();var recLung=new LungProp();var recLost=RecOutage(recLung);
Check(!recLost.RestoreUsesSpareBattery&&recLost.SpareSpawns==0&&recLost.RestoreRecoveryObjectiveText=="Recover the apparatus","#1460 S1 the second break with a usable apparatus on the moon asks for the apparatus");
Time.realtimeSinceStartup+=3;recLost.TestTickRestoreItem();
Check(!recLost.RestoreUsesSpareBattery&&recLost.SpareSpawns==0&&recLost.Broadcasts==0,"#1460 S1 the second-break apparatus-mode tick keeps apparatus mode while the apparatus stays usable");
recLung.Destroyed=true;Time.realtimeSinceStartup+=3;recLost.TestTickRestoreItem();
Check(recLost.RestoreUsesSpareBattery&&recLost.ForcedSpareSpawns==1&&recLost.Broadcasts==1&&recLost.RestoreRecoveryObjectiveText=="Find spare battery"&&recLost.RestoreItemDisplayName=="spare battery","#1460 S1 a destroyed apparatus switches the second-break outage to a spare battery, spawns one on a fresh scan and broadcasts");
Check(RecLogs("[LGUShipSystems] Restore item switched to spare battery: no apparatus is left.")==1,"#1460 S1 the switch to a spare battery is logged once with its reason");
(string Reason,Action<LungProp> Lose)[] recLosses={("the apparatus's level is no longer loaded",lost=>lost.SceneLoaded=false),("the apparatus is deactivated",lost=>lost.deactivated=true),("the apparatus can no longer be picked up",lost=>lost.grabbable=false)};
foreach(var recLoss in recLosses){RecOnMoon();var recLossLung=new LungProp();var recLossOutage=RecOutage(recLossLung);recLoss.Lose(recLossLung);Time.realtimeSinceStartup+=3;recLossOutage.TestTickRestoreItem();
 Check(recLossOutage.RestoreUsesSpareBattery&&recLossOutage.ForcedSpareSpawns==1&&recLossOutage.Broadcasts==1&&recLossOutage.RestoreRecoveryObjectiveText=="Find spare battery"&&RecLogs($"Restore item switched to spare battery: {recLoss.Reason}.")==1,$"#1460 S1 apparatus lost after second-break selection ({recLoss.Reason}) switches to a spare battery");}
RecOnMoon();var recCarried=new LungProp{grabbable=false,isHeld=true,playerHeldBy=new()};var recCarriedOutage=RecOutage(recCarried);Time.realtimeSinceStartup+=3;recCarriedOutage.TestTickRestoreItem();
Check(!recCarriedOutage.RestoreUsesSpareBattery&&recCarriedOutage.SpareSpawns==0,"#1460 S1 an apparatus a living crewmate holds counts even while not grabbable");
recCarried.playerHeldBy.isPlayerDead=true;Time.realtimeSinceStartup+=3;recCarriedOutage.TestTickRestoreItem();
Check(recCarriedOutage.RestoreUsesSpareBattery,"#1460 S1 an ungrabbable apparatus held by a dead player no longer counts");
RecOnMoon();var recDeparted=RecOutage(RecOffShipLung());
Check(!recDeparted.RestoreUsesSpareBattery,"#1460 S1 on the moon an apparatus outside the ship counts");
RecLeaving();Time.realtimeSinceStartup+=3;recDeparted.TestTickRestoreItem();
Check(!recDeparted.RestoreUsesSpareBattery&&recDeparted.SpareSpawns==0&&recDeparted.Broadcasts==0,"[1760-W16A-R6] while the ship leaves, before ShipHasLeft, the fallback tick neither switches an apparatus-mode outage to a spare battery nor spawns one");
RecOnMoon();var recLeavingSpare=RecOutage();recLeavingSpare.SpawnedSpare.IsSpawned=false;int recLeavingSpawns=recLeavingSpare.SpareSpawns;
RecLeaving();Time.realtimeSinceStartup+=3;recLeavingSpare.TestTickRestoreItem();
Check(recLeavingSpare.RestoreUsesSpareBattery&&recLeavingSpare.SpareSpawns==recLeavingSpawns,"[1760-W16A-R6] while the ship leaves, before ShipHasLeft, a spare-mode outage whose spare was lost spawns no new one");
foreach(var (recAboardName,recAboard) in new (string,GrabbableObject)[]{("flagged in the ship room",new LungProp{isInShipRoom=true,transform=new(){position=new(30,0,0)}}),("flagged in the elevator",new LungProp{isInElevator=true,transform=new(){position=new(30,0,0)}}),("inside the ship room bounds",new LungProp{transform=new(){position=new(1,0,1)}}),("held by a crewmate in the ship room",new LungProp{grabbable=false,isHeld=true,playerHeldBy=new(){isInHangarShipRoom=true},transform=new(){position=new(30,0,0)}})}){
 RecOrbit();var recAboardOutage=RecOutage(recAboard);Time.realtimeSinceStartup+=3;recAboardOutage.TestTickRestoreItem();
 Check(!recAboardOutage.RestoreUsesSpareBattery&&recAboardOutage.SpareSpawns==0&&recAboardOutage.RestoreRecoveryObjectiveText=="Recover the apparatus",$"#1460 S1 an outage that begins in orbit with an apparatus {recAboardName} asks for the apparatus and spawns no spare");
 recAboardOutage.TestRefreshRecoveryActionability();
 Check(recAboardOutage.IsRestoreRecoveryActionableInOrbit,$"#1464 an apparatus {recAboardName} keeps an orbit-begun outage's recovery row actionable");
 recAboard.Destroyed=true;recAboardOutage.TestRefreshRecoveryActionability();
 Check(!recAboardOutage.IsRestoreRecoveryActionableInOrbit,$"#1464 losing the apparatus {recAboardName} clears an orbit-begun outage's orbit actionability");}
RecOrbit();var recBoundsOnly=RecOutage(new LungProp{transform=new(){position=new(1,0,1)}});
recBoundsOnly.TestRefreshRecoveryActionability();
int recPollScans=ShipSystemsController.Scans;
Check(recBoundsOnly.IsRestoreRecoveryActionableInOrbit&&recBoundsOnly.IsRestoreRecoveryActionableInOrbit&&ShipSystemsController.Scans==recPollScans,"#1464 polling second-break orbit recovery actionability uses the cache without scanning items");
recBoundsOnly.TestRestoreRequest(99,RecCrew(ShipSystemsController.WorldItems[0]));recBoundsOnly.TestRefreshRecoveryActionability();
Check(recBoundsOnly.Restores==1&&!recBoundsOnly.IsRestoreRecoveryActionableInOrbit,"#1464 restoring the second-break battery clears orbit actionability");
// An outage that begins in orbit with the apparatus left on the last moon; landing unloads that moon's scene.
RecOrbit();var recOrbitLung=RecOffShipLung();var recOrbitBreak=RecOutage(recOrbitLung);recOrbitBreak.TestRefreshRecoveryActionability();Time.realtimeSinceStartup+=3;recOrbitBreak.TestTickRestoreItem();
Check(!recOrbitBreak.RestoreUsesSpareBattery&&recOrbitBreak.SpareSpawns==0&&recOrbitBreak.Broadcasts==0&&recOrbitBreak.RestoreRecoveryObjectiveText=="Recover the apparatus"&&!recOrbitBreak.IsRestoreRecoveryActionableInOrbit,"[1760-W16A-R7] an outage that begins in orbit with no apparatus aboard spawns no spare, stays out of spare mode and is not actionable in orbit");
recOrbitLung.SceneLoaded=false;RecOnMoon();Time.realtimeSinceStartup+=3;recOrbitBreak.TestTickRestoreItem();
Check(recOrbitBreak.RestoreUsesSpareBattery&&recOrbitBreak.ForcedSpareSpawns==1&&recOrbitBreak.Broadcasts==1&&recOrbitBreak.RestoreRecoveryObjectiveText=="Find spare battery","[1760-W16A-R7] after landing with no usable apparatus, an outage that began in orbit switches to spare mode and spawns a spare");
RecOnMoon();var recSpareMode=RecOutage();ShipSystemsController.WorldItems=new GrabbableObject[]{new LungProp()};int recSpawns=recSpareMode.SpareSpawns;Time.realtimeSinceStartup+=3;recSpareMode.TestTickRestoreItem();
Check(recSpareMode.RestoreUsesSpareBattery&&recSpareMode.SpareSpawns==recSpawns,"#1460 S1 spare mode with a live spare spawns nothing and never flips back to the apparatus");
recSpareMode.SpawnedSpare.IsSpawned=false;Time.realtimeSinceStartup+=3;recSpareMode.TestTickRestoreItem();
Check(recSpareMode.RestoreUsesSpareBattery&&recSpareMode.SpareSpawns==recSpawns+1&&recSpareMode.RestoreRecoveryObjectiveText=="Find spare battery","#1460 S1 second-break spare mode respawns a lost spare and still never flips back");
RecOnMoon();var recCadence=RecOutage(RecOffShipLung());Time.realtimeSinceStartup+=3;recCadence.TestTickRestoreItem();
int recScans=ShipSystemsController.Scans;recCadence.TestTickRestoreItem();
Check(!recCadence.RestoreUsesSpareBattery&&ShipSystemsController.Scans==recScans,"#1460 S1 the restore-item check waits out its 2 s cadence");
void RecRestoreRejected(ShipSystemsController target,ulong sender,GameNetcodeStuff.PlayerControllerB crew,string reason,string name){string line=$"[LGUShipSystems] Rejected battery restore from client {sender}: {reason}.";int logged=RecLogs(line);target.TestRestoreRequest(sender,crew);target.TestRestoreRequest(sender,crew);Check(target.Restores==0&&(crew is null||crew.Calls.Count==0)&&RecLogs(line)==logged+1,name);}
RecRestoreRejected(new ShipSystemsController(),11,RecCrew(RecSpare()),"no power outage is active","#1460 S1 a restore request with no outage restores and consumes nothing and logs once");
RecOnMoon();var recSpareOutage=RecOutage();
RecRestoreRejected(recSpareOutage,12,null,"no player matches the sender","#1460 S1 a restore request from an unknown sender is refused and logged once");
var recDead=RecCrew(RecSpare());recDead.isPlayerDead=true;
RecRestoreRejected(recSpareOutage,13,recDead,"the sender is dead or not controlling a player","#1460 S1 a restore request from a dead sender is refused and logged once");
var recPocketed=RecCrew();recPocketed.ItemSlots[2]=RecSpare();
Check(!recSpareOutage.TryGetHeldRestoreItem(recPocketed,out _)&&recSpareOutage.TestCarrying(recPocketed),"#1460 S1 a pocketed spare is carried but not in hand for the socket gate");
RecRestoreRejected(recSpareOutage,14,recPocketed,"no restore item in the held slot","#1460 S1 a restore request with the spare only in a non-held slot is refused and logged once");
// #1560 D44: on the second break the socket takes the apparatus or a spare battery in either mode; the mode only picks the objective.
// Each row starts its own second outage: a restore ends one, and recSpareOutage carries on below.
var d44Spare=RecOutage();var d44Lung=new LungProp();var d44Crew=RecCrew(d44Lung);
Check(d44Spare.RestoreUsesSpareBattery&&d44Spare.RestoreRecoveryObjectiveText=="Find spare battery"&&d44Spare.TryGetHeldRestoreItem(d44Crew,out GrabbableObject d44Held)&&d44Held==d44Lung,"#1560 D44 a second-break spare-mode outage still asks for a spare battery, yet an apparatus in hand passes the in-hand gate the hover and the request share");
d44Spare.TestRestoreRequest(61,d44Crew);
Check(d44Spare.Restores==1&&d44Crew.ItemSlots[0] is null&&d44Spare.RestoredWithApparatus&&RecLogs("[LGUShipSystems] Rejected battery restore from client 61:")==0,"#1560 D44 the host docks an apparatus offered to a second-break spare-mode outage: power restores as the apparatus, the apparatus is consumed and nothing is refused");
d44Spare.TestRestoreRequest(61,d44Crew);
Check(d44Spare.Restores==1&&RecLogs("[LGUShipSystems] Rejected battery restore from client 61: no power outage is active.")==1,"#1560 D44 a second request after the apparatus dock restores nothing more: the outage is over");
var d44PocketOutage=RecOutage();var d44PocketedLung=RecCrew();d44PocketedLung.ItemSlots[2]=new LungProp();
Check(d44PocketOutage.RestoreUsesSpareBattery&&d44PocketOutage.TestCarrying(d44PocketedLung)&&!d44PocketOutage.TryGetHeldRestoreItem(d44PocketedLung,out _),"#1560 D44 an apparatus pocketed during a spare-mode outage is carried but not in hand for the socket gate");
var d44PromptOutage=RecOutage();var d44Prompt=BatterySocketPrompt.Decide(true,true,d44PromptOutage.BatteryFreeRepairAvailable,true,d44PromptOutage.GetHeldSocketItem(RecCrew(new LungProp())),false);
Check(d44PromptOutage.RestoreUsesSpareBattery&&d44Prompt.Action==BatterySocketAction.Dock&&d44Prompt.Interactable&&d44Prompt.HoverTip=="Dock apparatus : Hold "&&d44Prompt.HoldTip=="Docking apparatus","#1560 D44 during a second-break spare-mode outage an apparatus in hand offers Dock apparatus at the socket");
var d44PocketedSpare=RecCrew();d44PocketedSpare.ItemSlots[2]=RecSpare();
foreach(var (d44ModeName,d44ModeOutage,d44SpareMode) in new (string,ShipSystemsController,bool)[]{("a spare-mode",RecOutage(),true),("an apparatus-mode",RecOutage(new LungProp()),false)})
 foreach(var (d44HandsName,d44Hands) in new (string,GameNetcodeStuff.PlayerControllerB)[]{("empty hands",RecCrew()),("a pocketed spare",d44PocketedSpare)}){
  var d44Nothing=d44ModeOutage.GetHeldSocketItem(d44Hands);var d44Refusal=BatterySocketPrompt.Decide(true,true,d44ModeOutage.BatteryFreeRepairAvailable,true,d44Nothing,false);
  Check(d44ModeOutage.RestoreUsesSpareBattery==d44SpareMode&&d44Nothing==BatterySocketHeldItem.None&&!d44Refusal.Interactable&&d44Refusal.DisabledHoverTip=="[ Requires apparatus or spare battery in hand ]",$"#1560 D44 {d44ModeName} second-break outage refuses {d44HandsName} with the apparatus-or-spare requirement");}
var d44ApparatusOutage=RecOutage(new LungProp());var d44SpareHeld=d44ApparatusOutage.GetHeldSocketItem(RecCrew(RecSpare()));var d44SparePrompt=BatterySocketPrompt.Decide(true,true,d44ApparatusOutage.BatteryFreeRepairAvailable,true,d44SpareHeld,false);
Check(!d44ApparatusOutage.RestoreUsesSpareBattery&&d44SpareHeld==BatterySocketHeldItem.Spare&&d44SparePrompt.Action==BatterySocketAction.Dock&&d44SparePrompt.HoverTip=="Dock spare battery : Hold "&&d44SparePrompt.HoldTip=="Docking spare battery","#1560 D44 during a second-break apparatus-mode outage a spare in hand offers Dock spare battery at the socket");
// The apparatus-mode outages above leave an apparatus in the scan; recSpareOutage's next outage must find none.
ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();
var recFar=RecCrew(RecSpare());recFar.transform.position=new(ShipSystemsController.BatteryRecoveryReachMeters+.5f,0,0);
RecRestoreRejected(recSpareOutage,16,recFar,"the sender is out of reach of the battery","#1460 S1 a restore request from beyond reach of the socket is refused and logged once");
recSpareOutage.TestBeginOutage();recSpareOutage.TestRestoreRequest(16,recFar);
Check(recSpareOutage.Restores==0&&RecLogs("[LGUShipSystems] Rejected battery restore from client 16: the sender is out of reach of the battery.")==2,"#1460 S1 the same rejection logs again in a new outage");
var recSelected=RecCrew();recSelected.ItemSlots[1]=RecSpare();recSelected.currentItemSlot=1;recSelected.transform.position=new(ShipSystemsController.BatteryRecoveryReachMeters-.1f,0,0);
ShipSystemsController.Server=false;recSpareOutage.TestRestoreRequest(17,recSelected);ShipSystemsController.Server=true;
Check(recSpareOutage.Restores==0&&recSelected.Calls.Count==0,"#1460 S1 a client cannot grant a restore");
recSpareOutage.SystemsEnabled=false;recSpareOutage.TestRestoreRequest(17,recSelected);
Check(recSpareOutage.Restores==0&&recSelected.Calls.Count==0&&recSpareOutage.BatteryBroken,"#1525 disabled master refuses battery recovery without consuming the held item");
recSpareOutage.SystemsEnabled=true;
recSpareOutage.TestRestoreRequest(17,recSelected);
Check(recSpareOutage.Restores==1&&recSelected.ItemSlots[1] is null&&!recSpareOutage.RestoredWithApparatus&&!recSpareOutage.BatteryBroken,"#1460 S1 a spare in the selected slot within reach restores power and is consumed");
RecOnMoon();var recApparatusOutage=RecOutage(new LungProp());var recApparatusCrew=RecCrew(new LungProp());recApparatusOutage.TestRestoreRequest(18,recApparatusCrew);
Check(recApparatusOutage.Restores==1&&recApparatusCrew.ItemSlots[0] is null&&recApparatusOutage.RestoredWithApparatus,"#1460 S1 the server reads an apparatus restore from the held item");
var recSpareForApparatus=RecOutage(new LungProp());recSpareForApparatus.TestRestoreRequest(19,RecCrew(RecSpare()));
Check(recSpareForApparatus.Restores==1&&!recSpareForApparatus.RestoredWithApparatus,"#1460 S1 an apparatus outage also accepts a spare battery");
// #1560 B1: on the second break entitlement is the sender's own Field Mechanic III rank; the rows below run with a rank-III sender.
TechnicianUpgradeBridge.BindAccessorForTests(typeof(FieldMechanicRanks));
GameNetcodeStuff.PlayerControllerB RecMechanic(){var crew=RecCrew();FieldMechanicRanks.Rank2.Add(crew);return crew;}
void RecRepairRejected(ShipSystemsController target,ulong sender,GameNetcodeStuff.PlayerControllerB crew,string reason,string name){string line=$"[LGUShipSystems] Rejected technician repair from client {sender}: {reason}.";int restores=target.Restores,logged=RecLogs(line);target.TestTechnicianRequest(sender,crew);target.TestTechnicianRequest(sender,crew);Check(target.Restores==restores&&RecLogs(line)==logged+1,name);}
RecRepairRejected(new ShipSystemsController(),21,RecMechanic(),"the battery is not broken","#1460 S1 a technician repair with an intact battery is refused and logged once");
RecOrbit();var recRepair=RecOutage();
var recDeadTech=RecMechanic();recDeadTech.isPlayerDead=true;
RecRepairRejected(recRepair,23,recDeadTech,"the sender is dead or not controlling a player","#1460 S1 a technician repair from a dead sender is refused and logged once");
ShipSystemsController.Server=false;recRepair.TestTechnicianRequest(25,RecMechanic());ShipSystemsController.Server=true;
Check(recRepair.Restores==0,"#1460 S1 a client cannot grant a technician repair");
recRepair.SystemsEnabled=false;recRepair.TestTechnicianRequest(25,RecMechanic());
Check(recRepair.Restores==0,"#1525 disabled master refuses technician repairs");
recRepair.SystemsEnabled=true;
TechnicianUpgradeBridge.BindAccessorForTests(null);FieldMechanicRanks.Rank2.Clear();ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();
recSor.inShipPhase=recPhase;recSor.shipHasLanded=false;recSor.shipIsLeaving=false;recSor.shipInnerRoomBounds=recRoom;ShipSystemsController.Landed=recLanded;
RepairPathRows.Run(Check);
FirstBreakRepairRows.Run(Check);
SurgeGuardRows.Run(Check);
SpareBatteryItemRows.Run(Check);
// #1560 F10 (D32): every player dead or the crew fired returns the ship to healthy on the host and every client;
// #1760: so does the ship leaving a moon (ShipHasLeft). Rows drive the production entry points, run reset and snapshot apply.
var f10Sor=StartOfRound.Instance;bool f10Phase=f10Sor.inShipPhase,f10Landed=ShipSystemsController.Landed;
int F10Logs(string text)=>ShipSystemsBootstrap.Log.Lines.Count(line=>line.Contains(text));
const string f10Lost="[LGUShipSystems.Battery] Crew lost: outage cleared (broken=True online=False objective=True spare=True) -> healthy";
const string f10Fired="[LGUShipSystems.Battery] Crew fired: outage cleared (broken=True online=False objective=True spare=True) -> healthy";
// EndOfGameClientRpc runs after ShipHasLeft: shipHasLanded is false and the ship has not reached orbit yet.
void F10EndOfRound(){ShipSystemsController.Landed=false;f10Sor.shipHasLanded=false;f10Sor.inShipPhase=false;}
// A host outage as a lost round leaves it: a landed break with no apparatus (spare mode with a tracked spare), then broken,
// offline, emergency protocol on and station durability spent; vanilla disabled the lever at departure and the door buttons
// at ShipHasLeft (StartOfRound.cs:2721,3028).
ShipSystemsController F10HostOutage(out ExternalBatteryStation station){
 ShipSystemsController.Server=true;ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();
 ShipSystemsController.Landed=true;f10Sor.shipHasLanded=true;f10Sor.inShipPhase=false;
 var ship=new ShipSystemsController();ship.TestBeginOutage();F10EndOfRound();ship.TestFailureComplete();
 station=new ExternalBatteryStation{Required=1000};station.ApplyDamage(3,"gun");ship.Station=station;
 ship.Lever.triggerScript.interactable=false;ship.Door.ButtonsEnabled=false;return ship;}
var f10A=F10HostOutage(out var f10AStation);var f10ASpare=f10A.SpawnedSpare;int f10ABroadcasts=f10A.Broadcasts;
Check(f10ASpare!=null&&f10ASpare.IsSpawned&&f10A.BatteryBroken&&!f10A.ShipPowerOnline&&f10A.RestoreObjectiveActive&&f10A.RestoreUsesSpareBattery&&f10A.Power==0f&&f10AStation.TestAccumulatedHits==3&&f10A.AppliedEmergency==true,"[F10-a] fixture: the host outage is broken, offline, in spare mode with a tracked spare, at zero power with a damaged station");
f10A.OnEndOfGame(true);var f10ASnapshot=f10A.LastBroadcast;
Check(f10A.Power==100f&&!f10A.BatteryBroken&&f10A.ShipPowerOnline&&!f10A.RestoreObjectiveActive&&!f10A.RestoreUsesSpareBattery,"[F10-a] all players dead returns the host to a repaired battery at full power with no restore objective or spare mode");
Check(f10AStation.TestAccumulatedHits==0&&f10AStation.Resets==1,"[F10-a] all players dead resets the station's durability");
Check(f10A.AppliedEmergency==false&&f10A.VisualOnline==true,"[F10-a] all players dead turns emergency protocol off and the lights and screens back on");
Check(f10A.Broadcasts==f10ABroadcasts+1&&f10ASnapshot.Power==f10ASnapshot.Capacity&&f10ASnapshot.Online&&!f10ASnapshot.Broken&&!f10ASnapshot.RestoreObjective&&!f10ASnapshot.UsesSpareBattery,"[F10-a] the host broadcasts exactly one power snapshot, and it is healthy");
Check(f10A.Despawns==1&&!f10ASpare.IsSpawned&&f10A.SpawnedSpare==null,"[F10-a] the host despawns the tracked spare battery once");
Check(F10Logs(f10Lost)==1,"[F10-a] the host logs the cleared outage once");
var f10B=F10HostOutage(out var f10BStation);var f10BSpare=f10B.SpawnedSpare;int f10BBroadcasts=f10B.Broadcasts,f10BRelights=F10Logs("[LGUShipSystems.Battery] Ship left the moon: outage cleared");
// The tracked spare is in the world the departure scans.
ShipSystemsController.WorldItems=new[]{f10BSpare.Item};f10B.OnShipHasLeft();var f10BSnapshot=f10B.LastBroadcast;
Check(!f10B.BatteryBroken&&f10B.ShipPowerOnline&&f10B.Power==100f&&!f10B.RestoreObjectiveActive&&!f10B.RestoreUsesSpareBattery&&f10B.AppliedEmergency==false&&f10B.VisualOnline==true&&f10BStation.TestAccumulatedHits==0&&f10BStation.Resets==1&&!f10BSpare.IsSpawned&&f10BSpare.DespawnCalls==1&&f10B.SpawnedSpare==null&&f10B.Despawns==0&&f10B.Broadcasts==f10BBroadcasts+1&&f10BSnapshot.Online&&!f10BSnapshot.Broken&&!f10BSnapshot.RestoreObjective&&!f10BSnapshot.UsesSpareBattery&&F10Logs("[LGUShipSystems.Battery] Ship left the moon: outage cleared")==f10BRelights+1,"[F10-b] the ship leaving the moon (ShipHasLeft) relights a survivor's outage: battery repaired at full power, restore objective and spare mode cleared, the spare despawned, exactly one power broadcast and one log line");
int f10BLines=ShipSystemsBootstrap.Log.Lines.Count;f10BBroadcasts=f10B.Broadcasts;f10B.OnShipHasLeft();
Check(!f10B.BatteryBroken&&f10B.Broadcasts==f10BBroadcasts&&f10BStation.Resets==1&&f10BSpare.DespawnCalls==1&&ShipSystemsBootstrap.Log.Lines.Count==f10BLines,"[1760-W16A-R3] a second ShipHasLeft after the relight is a no-op: no broadcast, station reset, despawn or log");
var f10BLateJoin=f10B.TestCapturePowerSnapshot();
Check(!f10BLateJoin.Broken&&f10BLateJoin.Online&&f10BLateJoin.Power==f10BLateJoin.Capacity&&!f10BLateJoin.RestoreObjective&&!f10BLateJoin.UsesSpareBattery,"[1760-W16A-R5] the late-join snapshot the host captures after the relight is healthy: not broken, online, full power, no restore objective or spare mode");
ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();
int f10CBroadcasts=f10A.Broadcasts,f10CDespawns=f10A.Despawns,f10CResets=f10AStation.Resets,f10CLogs=F10Logs("outage cleared");
f10A.OnEndOfGame(true);f10A.OnCrewFired();
Check(f10A.Broadcasts==f10CBroadcasts&&f10A.Despawns==f10CDespawns&&f10AStation.Resets==f10CResets&&F10Logs("outage cleared")==f10CLogs,"[F10-c] the repeated end-of-game postfix and a following firing are no-ops after the reset");
// Firing ends in orbit: EndPlayersFiredSequenceClientRpc follows FirePlayersAfterDeadlineClientRpc (StartOfRound.cs:3415,3535).
var f10E=F10HostOutage(out var f10EStation);var f10ESpare=f10E.SpawnedSpare;int f10EBroadcasts=f10E.Broadcasts;f10Sor.inShipPhase=true;
f10E.OnCrewFired();var f10ESnapshot=f10E.LastBroadcast;
Check(f10E.Power==100f&&!f10E.BatteryBroken&&f10E.ShipPowerOnline&&!f10E.RestoreObjectiveActive&&!f10E.RestoreUsesSpareBattery&&f10EStation.TestAccumulatedHits==0&&f10E.AppliedEmergency==false&&f10E.VisualOnline==true,"[F10-e] a fired crew returns the host to a healthy ship");
Check(f10E.Broadcasts==f10EBroadcasts+1&&f10ESnapshot.Online&&!f10ESnapshot.Broken&&!f10ESnapshot.RestoreObjective&&!f10ESnapshot.UsesSpareBattery&&f10E.Despawns==1&&!f10ESpare.IsSpawned&&F10Logs(f10Fired)==1,"[F10-e] a fired crew broadcasts one healthy snapshot, despawns the tracked spare and logs once");
// A client holds the outage the host's snapshot gave it and a station the drop left broken.
ShipSystemsController.Server=true;var f10F=new ShipSystemsController();var f10FStation=new ExternalBatteryStation{Required=1000};f10FStation.ApplyDamage(3,"gun");f10F.Station=f10FStation;
ShipSystemsController.Server=false;F10EndOfRound();f10F.TestReceivePowerState(0f,100f,false,true,true,true,true);int f10FLogs=F10Logs("outage cleared");
f10F.OnEndOfGame(true);ShipSystemsController.Server=true;
Check(f10F.Power==100f&&!f10F.BatteryBroken&&f10F.ShipPowerOnline&&!f10F.RestoreObjectiveActive&&!f10F.RestoreUsesSpareBattery&&f10F.AppliedEmergency==false&&f10F.VisualOnline==true,"[F10-f] a client clears its own outage state when all players die");
Check(f10FStation.TestAccumulatedHits==0&&f10FStation.Resets==1,"[F10-f] a client resets its station residue when all players die");
Check(f10F.Broadcasts==0&&f10F.Despawns==0&&F10Logs("outage cleared")==f10FLogs,"[F10-f] a client neither broadcasts, despawns nor logs the crew-loss reset");
// Landed: vanilla enabled the lever (StartOfRound.cs:2923) and the door buttons (:2883) and left its landing tip (:2788).
ShipSystemsController.Landed=true;f10Sor.shipHasLanded=true;f10Sor.inShipPhase=false;
var f10G=new ShipSystemsController();var f10GLever=f10G.Lever.triggerScript;f10GLever.disabledHoverTip="[Wait for ship to land]";
f10G.TestFailureComplete();
Check(!f10GLever.interactable&&f10GLever.disabledHoverTip=="No ship power"&&!f10G.Door.ButtonsEnabled,"[F10-g] a landed outage locks the lever and the door buttons");
f10G.TestRestore();
Check(f10GLever.interactable&&f10GLever.disabledHoverTip=="[Wait for ship to land]"&&f10G.Door.ButtonsEnabled,"[F10-g] a repair on the moon releases the lever and the door buttons and puts vanilla's lever tip back");
// The ship leaving with the battery still broken, before ShipHasLeft ends the outage: vanilla disables the lever and clears
// shipHasLanded (StartOfRound.cs:2721,2986,3017).
f10G.TestFailureComplete();f10GLever.interactable=false;F10EndOfRound();f10G.TestPhaseTick();
Check(!f10GLever.interactable&&f10G.BatteryBroken&&f10GLever.disabledHoverTip=="[Wait for ship to land]","[F10-g] the phase tick while the ship leaves with a broken battery, before ShipHasLeft, leaves vanilla's disabled lever and puts its tip back");
f10G.TestRestore();
Check(!f10GLever.interactable&&!f10G.Door.ButtonsEnabled&&!f10G.BatteryBroken,"[F10-g] a release off the moon leaves the lever and the door buttons as vanilla set them");
ShipSystemsController.Landed=true;var f10GHeld=new ShipSystemsController();f10GHeld.TestFailureComplete();f10GHeld.Lever.triggerScript.interactable=false;F10EndOfRound();f10GHeld.TestRestore();
Check(!f10GHeld.Lever.triggerScript.interactable&&!f10GHeld.Door.ButtonsEnabled,"[F10-g] a landed lockout released after departure leaves the lever and the door buttons disabled");
// A client receives the host's broken then healthy snapshot with no repair event between them.
ShipSystemsController.Server=false;F10EndOfRound();
var f10D=new ShipSystemsController();f10D.Lever.triggerScript.interactable=false;f10D.Door.ButtonsEnabled=false;
f10D.TestReceivePowerState(0f,100f,false,true,true,true,true);bool f10DOutage=f10D.AppliedEmergency==true&&f10D.VisualOnline==false;
f10D.TestReceivePowerState(100f,100f,true,false,false,false,false);
Check(f10DOutage&&f10D.AppliedEmergency==false&&f10D.VisualOnline==true&&f10D.ShipPowerOnline&&!f10D.BatteryBroken&&f10D.Power==100f,"[F10-d] a client's healthy snapshot after an outage turns emergency protocol off and the lights and screens back on");
Check(!f10D.Lever.triggerScript.interactable&&!f10D.Door.ButtonsEnabled,"[F10-d] off the moon a client's healthy snapshot leaves vanilla's disabled lever and door buttons");
ShipSystemsController.Landed=true;f10Sor.shipHasLanded=true;var f10DLanded=new ShipSystemsController();
f10DLanded.TestReceivePowerState(0f,100f,false,true,true,true,true);bool f10DLocked=!f10DLanded.Lever.triggerScript.interactable&&!f10DLanded.Door.ButtonsEnabled;
f10DLanded.TestReceivePowerState(100f,100f,true,false,false,false,false);
Check(f10DLocked&&f10DLanded.Lever.triggerScript.interactable&&f10DLanded.Door.ButtonsEnabled&&f10DLanded.AppliedEmergency==false,"[F10-d] on the moon a client's healthy snapshot releases the lockout");
// #1760 W16-A: ShipHasLeft removes every spare on the host, whatever the battery's state, and a client clears its own outage effects.
ShipSystemsController.Server=true;F10EndOfRound();ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();var w16SpareItem=SpareBatteryItemRegistry.ItemProperties;
var w16Healthy=new ShipSystemsController();var w16HealthyStation=new ExternalBatteryStation();w16Healthy.Station=w16HealthyStation;int w16Lines=ShipSystemsBootstrap.Log.Lines.Count,w16Sends=HostWire.Sends.Count;
w16Healthy.OnShipHasLeft();
Check(w16Healthy.Broadcasts==0&&ShipSystemsBootstrap.Log.Lines.Count==w16Lines&&HostWire.Sends.Count==w16Sends&&w16HealthyStation.Resets==0&&w16Healthy.AppliedEmergency==null,"[1760-W16A-R1] ShipHasLeft on a healthy ship with no spare does nothing: no broadcast, despawn, station reset or log");
var w16Aboard=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem,isInShipRoom=true};var w16Flashlight=new GrabbableObject{name="Flashlight"};
var w16Held=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem,NetworkObjectId=71,isHeld=true};
var w16Holder=new GameNetcodeStuff.PlayerControllerB{actualClientId=9,ServerSide=true,isHoldingObject=true,currentlyHeldObjectServer=w16Held};w16Holder.ItemSlots[0]=w16Held;w16Holder.ItemSlots[1]=w16Flashlight;w16Held.playerHeldBy=w16Holder;
// A held item follows the holder's item holder, a transform under the player (PlayerControllerB.cs:2599).
w16Holder.transform.Owner=w16Holder;w16Held.parentObject=new UnityEngine.Transform{parent=w16Holder.transform};
ShipSystemsController.WorldItems=new[]{w16Aboard,w16Held,w16Flashlight};
var w16Spares=new ShipSystemsController();w16Lines=ShipSystemsBootstrap.Log.Lines.Count;w16Sends=HostWire.Sends.Count;
w16Spares.OnShipHasLeft();var w16SpareLog=ShipSystemsBootstrap.Log.Lines.Skip(w16Lines).ToList();
Check(!w16Aboard.NetworkObject.IsSpawned&&w16Aboard.NetworkObject.DespawnCalls==1&&!w16Held.NetworkObject.IsSpawned&&w16Held.NetworkObject.DespawnCalls==1&&w16Holder.ItemSlots[0] is null&&w16Holder.ItemSlots[1]==w16Flashlight&&w16Flashlight.NetworkObject.DespawnCalls==0&&HostWire.Sends.Skip(w16Sends).SequenceEqual(new[]{"RestoreItemConsumed:9:0:71","DestroyItemInSlotClientRpc:9:0"}),"[1760-W16A-R2] ShipHasLeft on a healthy ship despawns a spare aboard and one a crewmate holds; the held one leaves only its own slot and the holder keeps the rest");
Check(w16Spares.Broadcasts==0&&w16SpareLog.Count==1&&w16SpareLog[0].Contains(" 2 "),"[1760-W16A-R2] removing two spares from a healthy ship logs one line with their count and broadcasts nothing");
var w16Key=new GrabbableObject{name="Key"};var w16Bag=new BeltBagItem{name="BeltBag"};var w16Bagged=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem};w16Bag.objectsInBag.Add(w16Key);w16Bag.objectsInBag.Add(w16Bagged);
ShipSystemsController.WorldItems=new GrabbableObject[]{w16Bag,w16Bagged,w16Key};new ShipSystemsController().OnShipHasLeft();
Check(!w16Bagged.NetworkObject.IsSpawned&&w16Bag.objectsInBag.Count==1&&w16Bag.objectsInBag[0]==w16Key&&w16Key.NetworkObject.DespawnCalls==0,"[1760-W16A-R8] the host takes a spare out of a belt bag's list and despawns it; the bag keeps its other items");
ShipSystemsController.Server=false;var w16ClientBag=new BeltBagItem{name="BeltBag"};var w16ClientDead=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem,Destroyed=true};var w16ClientLive=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem};
w16ClientBag.objectsInBag.AddRange(new[]{w16ClientDead,w16Key,w16ClientLive});ShipSystemsController.WorldItems=new GrabbableObject[]{w16ClientBag,w16ClientLive,w16Key};
new ShipSystemsController().OnShipHasLeft();ShipSystemsController.Server=true;
Check(w16ClientBag.objectsInBag.Count==1&&w16ClientBag.objectsInBag[0]==w16Key&&w16ClientLive.NetworkObject.DespawnCalls==0,"[1760-W16A-R8] a client takes a spare, and an entry the host's despawn already destroyed, out of its belt bag's list and despawns nothing");
// A client whose snapshot still shows the outage at its own ShipHasLeft, with a station the drop left damaged.
var w16ClientStation=new ExternalBatteryStation{Required=1000};w16ClientStation.ApplyDamage(3,"gun");
ShipSystemsController.Server=false;var w16ClientSpare=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem};ShipSystemsController.WorldItems=new[]{w16ClientSpare};
var w16Client=new ShipSystemsController();w16Client.Station=w16ClientStation;w16Client.TestReceivePowerState(0f,100f,false,true,true,true,false);
w16Lines=ShipSystemsBootstrap.Log.Lines.Count;w16Sends=HostWire.Sends.Count;w16Client.OnShipHasLeft();ShipSystemsController.Server=true;
Check(!w16Client.BatteryBroken&&w16Client.ShipPowerOnline&&w16Client.Power==100f&&!w16Client.RestoreObjectiveActive&&!w16Client.RestoreUsesSpareBattery&&w16Client.AppliedEmergency==false&&w16Client.VisualOnline==true&&w16ClientStation.TestAccumulatedHits==0&&w16ClientStation.Resets==1,"[1760-W16A-R4] a client whose snapshot shows a broken battery clears it locally at ShipHasLeft: emergency protocol off, lights on, station residue reset");
Check(w16Client.Broadcasts==0&&HostWire.Sends.Count==w16Sends&&ShipSystemsBootstrap.Log.Lines.Count==w16Lines&&w16ClientSpare.NetworkObject.DespawnCalls==0,"[1760-W16A-R4] a client's ShipHasLeft sends, despawns and logs nothing");
// The host's healthy snapshot can reach a client before that client's own ShipHasLeft.
var w16LateStation=new ExternalBatteryStation{Required=1000};w16LateStation.ApplyDamage(3,"gun");ShipSystemsController.Server=false;
var w16Late=new ShipSystemsController();w16Late.Station=w16LateStation;w16Late.TestReceivePowerState(0f,100f,false,true,true,true,false);w16Late.TestReceivePowerState(100f,100f,true,false,false,false,false);
w16Lines=ShipSystemsBootstrap.Log.Lines.Count;w16Late.OnShipHasLeft();int w16LateResets=w16LateStation.Resets;w16Late.OnShipHasLeft();ShipSystemsController.Server=true;
Check(w16LateResets==1&&w16LateStation.TestAccumulatedHits==0&&w16LateStation.Resets==1&&w16Late.Broadcasts==0&&ShipSystemsBootstrap.Log.Lines.Count==w16Lines,"[1760-W16A-R9] a client that got the host's healthy snapshot before its own ShipHasLeft still resets its station residue there, once");
// An outage with two spares in the world, the first of which fails to despawn.
var w16Throw=F10HostOutage(out var w16ThrowStation);var w16Stuck=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem};w16Stuck.NetworkObject.Throws=true;
var w16Loose=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem};ShipSystemsController.WorldItems=new[]{w16Stuck,w16Loose};
int w16ThrowBroadcasts=w16Throw.Broadcasts,w16ThrowRelights=F10Logs("[LGUShipSystems.Battery] Ship left the moon: outage cleared");w16Lines=ShipSystemsBootstrap.Log.Lines.Count;int w16ThrowWarnings=ShipSystemsBootstrap.Log.WarningCount;
w16Throw.OnShipHasLeft();var w16ThrowLog=ShipSystemsBootstrap.Log.Lines.Skip(w16Lines).ToList();
Check(!w16Throw.BatteryBroken&&w16Throw.ShipPowerOnline&&w16Throw.Power==100f&&!w16Throw.RestoreObjectiveActive&&!w16Throw.RestoreUsesSpareBattery&&w16Throw.AppliedEmergency==false&&w16ThrowStation.Resets==1&&w16Throw.Broadcasts==w16ThrowBroadcasts+1&&F10Logs("[LGUShipSystems.Battery] Ship left the moon: outage cleared")==w16ThrowRelights+1,"[1760-W16A-R10] a spare whose despawn throws does not stop the relight: the outage is cleared and one power snapshot is broadcast");
Check(w16Stuck.NetworkObject.DespawnCalls==1&&!w16Loose.NetworkObject.IsSpawned&&w16Loose.NetworkObject.DespawnCalls==1&&w16ThrowLog.Count==3&&w16ThrowLog.Count(line=>line.Contains(" 1 "))==1&&ShipSystemsBootstrap.Log.WarningCount==w16ThrowWarnings+1&&w16ThrowLog.Count(line=>line=="[LGUShipSystems.SpareBattery] Despawning a spare battery as the ship left the moon failed; it stays in the world and may be saved with the ship; turn on General > Verbose Logging for the detail.")==1,"[1760-W16A-R10] after one spare's despawn throws, the other spare is still despawned and the count logs only the one removed");
// Another mod's item whose name matches the socket's spare-battery name rule, aboard and in a belt bag.
var w16Foreign=new GrabbableObject{name="OtherMod_SpareBattery",itemProperties=new Item{itemName="Spare battery"},isInShipRoom=true};var w16ForeignBagged=new GrabbableObject{name="OtherMod_SpareBattery",itemProperties=new Item{itemName="Ship battery"}};
var w16ForeignBag=new BeltBagItem{name="BeltBag"};w16ForeignBag.objectsInBag.Add(w16ForeignBagged);ShipSystemsController.WorldItems=new GrabbableObject[]{w16Foreign,w16ForeignBag,w16ForeignBagged};
var w16ForeignShip=new ShipSystemsController();w16Lines=ShipSystemsBootstrap.Log.Lines.Count;w16ForeignShip.OnShipHasLeft();
Check(SpareBatteryItemRegistry.IsSpareBatteryObject(w16Foreign)&&w16Foreign.NetworkObject.DespawnCalls==0&&w16ForeignBagged.NetworkObject.DespawnCalls==0&&w16ForeignBag.objectsInBag.Count==1&&w16ForeignBag.objectsInBag[0]==w16ForeignBagged&&w16ForeignShip.Broadcasts==0&&ShipSystemsBootstrap.Log.Lines.Count==w16Lines,"[1760-W16A-R11] ShipHasLeft leaves another mod's item named like a spare battery, aboard or in a belt bag, and logs nothing");
// A hoarding bug points the item's parentObject at its grab target and never sets isHeldByEnemy (HoarderBugAI.cs:940-942).
var w16Bug=new EnemyAI{enemyName="Hoarding bug"};w16Bug.transform.Owner=w16Bug;
var w16BugSpare=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem,parentObject=new UnityEngine.Transform{parent=w16Bug.transform}};
var w16HawkSpare=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",itemProperties=w16SpareItem,isHeldByEnemy=true};ShipSystemsController.WorldItems=new[]{w16BugSpare,w16HawkSpare};
var w16EnemyShip=new ShipSystemsController();w16Lines=ShipSystemsBootstrap.Log.Lines.Count;w16EnemyShip.OnShipHasLeft();
Check(w16BugSpare.NetworkObject.DespawnCalls==0&&w16HawkSpare.NetworkObject.DespawnCalls==0&&w16EnemyShip.Broadcasts==0&&ShipSystemsBootstrap.Log.Lines.Count==w16Lines,"[1760-W16A-R12] ShipHasLeft leaves a spare an enemy carries to vanilla's end-of-round despawn, whether or not the enemy sets isHeldByEnemy");
ShipSystemsController.WorldItems=Array.Empty<GrabbableObject>();
ShipSystemsController.Server=true;ShipSystemsController.Landed=f10Landed;f10Sor.inShipPhase=f10Phase;f10Sor.shipHasLanded=false;
// #1480 S9: surveyed HangarShip-local ladder and hull geometry drives the r3 bay and its dock.
bool MountNear(Vector3 actual,Vector3 expected,float tolerance=1e-4f)=>(actual-expected).sqrMagnitude<=tolerance*tolerance;
bool MountAxes(Quaternion rotation)=>MountNear(rotation*Vector3.right,Vector3.forward)&&MountNear(rotation*Vector3.up,Vector3.right)&&MountNear(rotation*Vector3.forward,Vector3.up);
// Transform.TransformPoint for a child of the ship root: the station's root under elevatorTransform.
static Vector3 ToShip(Vector3 pos,Quaternion rot,float scale,Vector3 p)=>pos+rot*(p*scale);
Vector3 mountNormal=new(0,0,-1),mountRear=new(BatteryHullMount.DefaultRearExtent,0,0);
// S9-DESIGN.md chosen numbers; collider faces and catwalk ends retain the offline ship-geometry survey.
var mountLayouts=new (string Layout,float LadderX,Vector3 Root,float ColliderZ,float FaceZ,float FloorY,float RailTop,float CornerClear,Vector3 Socket,float CatwalkEndX)[]{
    (Layout:"Vanilla",LadderX:-6.59394f,Root:new Vector3(-6.59394f,2.0226f,-9.8326f),ColliderZ:-9.648965f,FaceZ:-9.7073f,FloorY:-.0694f,RailTop:1.43447f,CornerClear:.028f,Socket:new Vector3(-6.730f,2.096f,-9.840f),CatwalkEndX:-5.13f),
    ("Wider",-6.52394f,new Vector3(-6.52394f,2.0241f,-14.7743f),-14.649003f,-14.649f,-.0679f,1.46731f,.098f,new Vector3(-6.660f,2.098f,-14.782f),-5.13f),
    ("TwoStory",-8.59394f,new Vector3(-6.6015f,1.8796f,-9.8326f),-9.649001f,-9.7073f,-.2124f,1.0416f,.020f,new Vector3(-6.738f,1.953f,-9.840f),-5.50f),
    ("WiderAndTwoStory",-8.59394f,new Vector3(-6.6015f,1.8796f,-14.7743f),-14.648860f,-14.649f,-.2124f,1.0416f,.020f,new Vector3(-6.738f,1.953f,-14.782f),-5.50f)
};
var mountPoses=new (Vector3 Face,Vector3 Position,Quaternion Rotation,Vector3 Socket)[mountLayouts.Length];
const float MountRailClearance=.05f,CatwalkNavMeshEndX=-5.81f,CatwalkOuterX=-7.5f;
for(int mountIndex=0;mountIndex<mountLayouts.Length;mountIndex++){
    var layout=mountLayouts[mountIndex];
    var spec=BatteryHullMount.GetSpec(layout.Layout,WiderShipSide.Both);
    Vector3 spot=BatteryHullMount.SpotFromLadder(spec,layout.LadderX);
    Check(MathF.Abs(BatteryHullMount.MountCentreX(layout.LadderX)-layout.Root.x)<1e-4f&&MathF.Abs(BatteryHullMount.MountCentreY(spec)-layout.Root.y)<1e-4f&&MountNear(spot,new(layout.Root.x,layout.Root.y,layout.FaceZ)),$"#1480 S9 {layout.Layout}: ladder centres the bay where the wall allows, otherwise at the corner");
    // Bracket 0.03 m rather than adding exactly 0.03f to a large negative float (which can round outside).
    Check(BatteryHullMount.LadderAgrees(spec,layout.LadderX)&&BatteryHullMount.LadderAgrees(spec,layout.LadderX-.0299f)&&BatteryHullMount.LadderAgrees(spec,layout.LadderX+.0299f)&&!BatteryHullMount.LadderAgrees(spec,layout.LadderX-.0301f)&&!BatteryHullMount.LadderAgrees(spec,layout.LadderX+.0301f),$"#1480 S9 {layout.Layout}: live ladder agreement accepts the survey and both sides within 0.03 m, rejecting both sides beyond it");
    Check(MountNear(BatteryHullMount.ProbeOrigin(spot),spot+mountNormal*6f)&&MountNear(BatteryHullMount.ProbeDirection,-mountNormal),$"#1480 S9 {layout.Layout}: hull probe starts outside the ladder spot and points inward");
    Vector3 face=BatteryHullMount.VisibleFace(new(spot.x,spot.y,layout.ColliderZ),mountNormal,spec.SkinOutset);
    Check(MountNear(face,new(layout.Root.x,layout.Root.y,layout.FaceZ),1e-3f),$"#1480 S9 {layout.Layout}: collider and skin produce the surveyed visible face");
    BatteryHullMount.ComputePose(face,mountNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 position,out Quaternion rotation);
    Check(MountNear(position,layout.Root,1e-3f)&&MountAxes(rotation),$"#1480 S9 {layout.Layout}: root matches the chosen pose with +X inward, +Y along the wall and +Z up");
    Vector3 rear=ToShip(position,rotation,BatteryHullMount.MountScale,mountRear);
    Check(MountNear(rear,face)&&MountNear(position-face,mountNormal*(BatteryHullMount.DefaultRearExtent*BatteryHullMount.MountScale)),$"#1480 S9 {layout.Layout}: rear plate is flush with the visible face at the scaled outward root offset");
    float bandCentre=ToShip(position,rotation,BatteryHullMount.MountScale,new(0,0,(BatteryHullMount.CellBandMinLocalZ+BatteryHullMount.CellBandMaxLocalZ)*.5f)).y;
    Check(MathF.Abs(bandCentre-(spec.StandFloorY+2.05f))<=.15f&&MathF.Abs(bandCentre-(layout.FloorY+2.05f))<=.15f,$"#1480 S9 {layout.Layout}: cell band centre is within 0.15 m of the Masked swing hand peak");
    Check(position.y-BatteryHullMount.BayHalfHeight*BatteryHullMount.MountScale>=layout.RailTop+MountRailClearance,$"#1480 S9 {layout.Layout}: bay bottom clears the visible rail top by at least 0.05 m");
    float bayMinX=position.x-BatteryHullMount.BayHalfWidth*BatteryHullMount.MountScale,bayMaxX=position.x+BatteryHullMount.BayHalfWidth*BatteryHullMount.MountScale;
    Check(bayMinX>=BatteryHullMount.HullWallEdgeX&&MathF.Abs(bayMinX-BatteryHullMount.HullWallEdgeX-layout.CornerClear)<.001f,$"#1480 S9 {layout.Layout}: the complete bay clears the surveyed wall corner");
    Vector3 socket=ToShip(position,rotation,BatteryHullMount.MountScale,BatteryHullMount.SocketLocalPosition);
    Check(MountNear(socket,ToShip(position,rotation,BatteryHullMount.MountScale,new(-.011f,-.195f,.105f)))&&Vector3.Dot(socket-face,mountNormal)>0f&&MountNear(socket,layout.Socket,.005f),$"#1480 S9 {layout.Layout}: socket is the authored dock outside the rear plate, within 0.005 m of the chosen socket");
    Check(bayMinX>=CatwalkOuterX&&bayMaxX<=layout.CatwalkEndX&&socket.x<=CatwalkNavMeshEndX,$"#1480 S9 {layout.Layout}: the full bay hangs over the catwalk and its socket stays over the surveyed NavMesh span");
    if(layout.Layout=="Vanilla"||layout.Layout=="TwoStory")
        Check(rear.z< -9.55f&&MathF.Abs((-9.55f-rear.z)-.1573f)<.001f,$"#1480 S9 {layout.Layout}: the open door leaf stays inside the bay rear plane");
    if(layout.Layout=="WiderAndTwoStory")
        Check(bayMaxX< -5.5196f&&MathF.Abs((-5.5196f-bayMaxX)-.1964f)<.001f,$"#1480 S9 {layout.Layout}: bay +X edge clears SideMachineryLeft at z -15.240 to -14.680");
    Vector3 fallbackFace=BatteryHullMount.SpotFromLadder(spec,spec.LadderX);
    BatteryHullMount.ComputePose(fallbackFace,mountNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 fallbackPosition,out Quaternion fallbackRotation);
    Check(MountNear(fallbackPosition,position,1e-3f)&&MountNear(fallbackRotation*Vector3.right,rotation*Vector3.right)&&MountNear(fallbackRotation*Vector3.forward,rotation*Vector3.forward),$"#1480 S9 {layout.Layout}: fallback pose reproduces the authored pose on the surveyed face");
    BatteryHullMount.ComputePose(new(face.x,.8518f,face.z),mountNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 oldPosition,out Quaternion oldRotation);
    float oldBandCentre=ToShip(oldPosition,oldRotation,BatteryHullMount.MountScale,new(0,0,(BatteryHullMount.CellBandMinLocalZ+BatteryHullMount.CellBandMaxLocalZ)*.5f)).y;
    Check(MathF.Abs(oldBandCentre-(layout.FloorY+2.05f))>.15f,$"#1480 S9 {layout.Layout}: old-height negative control misses the Masked swing hand band");
    Check(oldPosition.y-BatteryHullMount.BayHalfHeight*BatteryHullMount.MountScale<layout.RailTop+MountRailClearance,$"#1480 S9 {layout.Layout}: old 0.8518 m height negative control leaves the bay below the required rail clearance");
    mountPoses[mountIndex]=(face,position,rotation,socket);
}
Check(-8.59394f-BatteryHullMount.BayHalfWidth*BatteryHullMount.MountScale<BatteryHullMount.HullWallEdgeX,"#1480 S9 TwoStory ladder-centred negative control puts the bay -X edge past the hull wall");
Check(!BatteryHullMount.LadderAgrees(BatteryHullMount.GetSpec("Wider",WiderShipSide.Both),-6.59394f),"#1480 S9 stale Vanilla ladder negative control is rejected on Wider (0.07 m from its survey)");
var (mountVanillaFace,mountVanillaPosition,mountVanillaRotation,mountVanillaSocket)=mountPoses[0];
Vector3 mountTiltedNormal=new Vector3(.2f,0,-1).normalized;
BatteryHullMount.ComputePose(mountVanillaFace,mountTiltedNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 mountTiltedPosition,out Quaternion mountTiltedRotation);
Check(MountNear(ToShip(mountTiltedPosition,mountTiltedRotation,BatteryHullMount.MountScale,mountRear),mountVanillaFace)&&MountNear(mountTiltedRotation*Vector3.right,-mountTiltedNormal),"#1461 tilted hull keeps the rear plane flush and root X inward");
// Missing or unknown layout identity must reproduce the entire Vanilla ladder pose, not just its hull depth.
bool mountUnknownUsesVanilla=true;
foreach(string mountUnknownLayout in new string[]{"unknown",""," \t",null}){
 var mountSpec=BatteryHullMount.GetSpec(mountUnknownLayout,WiderShipSide.Both);
 Vector3 mountFace=BatteryHullMount.SpotFromLadder(mountSpec,mountSpec.LadderX);
 BatteryHullMount.ComputePose(mountFace,mountNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 mountPosition,out Quaternion mountRotation);
 mountUnknownUsesVanilla&=MountNear(mountPosition,mountVanillaPosition,1e-3f)&&MountAxes(mountRotation)&&MountNear(ToShip(mountPosition,mountRotation,BatteryHullMount.MountScale,BatteryHullMount.SocketLocalPosition),mountVanillaSocket,1e-3f);
}
Check(mountUnknownUsesVanilla,"#1461 unknown and blank layouts use the vanilla mount");
// #1904 S2: the bay hangs on the -Z (Left) face. Each Wider side composes the production mount layout with the spec of
// the hull standing there; ShipRight's -Z face (offline survey z -9.649) carries the vanilla ShipHull skin.
var mountSides=new (WiderShipSide Side,string Layout,string Collider,string Skin,float ColliderZ,float FaceZ,float LadderX,int Pose)[]{
    (WiderShipSide.Left,"Wider","ShipInsideLeft/ship",null,-14.649003f,-14.649f,-6.52394f,1),
    (WiderShipSide.Right,"Vanilla","ShipInsideRight/ship","ShipHull",-9.649f,-9.7073f,-6.59394f,0),
    (WiderShipSide.Both,"Wider","ShipInsideBoth/ship",null,-14.649003f,-14.649f,-6.52394f,1)
};
foreach(var mountSide in mountSides){
    ShipLayoutType sideLayout=BatteryHullMount.MountLayout(ShipLayoutType.Wider,mountSide.Side);
    var sideSpec=BatteryHullMount.GetSpec(sideLayout.ToString(),mountSide.Side);
    Check(sideLayout.ToString()==mountSide.Layout&&sideSpec.Layout==mountSide.Layout&&sideSpec.HullColliderPath==mountSide.Collider&&sideSpec.SkinRendererName==mountSide.Skin&&MathF.Abs(sideSpec.FallbackFaceZ-mountSide.FaceZ)<1e-4f&&MathF.Abs(sideSpec.LadderX-mountSide.LadderX)<1e-4f,$"#1904 S2 Wider {mountSide.Side}: the bay mounts for {mountSide.Layout} on {mountSide.Collider}");
    Vector3 sideSpot=BatteryHullMount.SpotFromLadder(sideSpec,sideSpec.LadderX);
    Vector3 sideFace=BatteryHullMount.VisibleFace(new(sideSpot.x,sideSpot.y,mountSide.ColliderZ),mountNormal,sideSpec.SkinOutset);
    BatteryHullMount.ComputePose(sideFace,mountNormal,Vector3.up,BatteryHullMount.DefaultRearExtent,BatteryHullMount.MountScale,out Vector3 sidePosition,out Quaternion sideRotation);
    Check(MathF.Abs(sideFace.z-mountSide.FaceZ)<1e-3f&&MountNear(sidePosition,mountPoses[mountSide.Pose].Position,1e-3f)&&MountAxes(sideRotation),$"#1904 S2 Wider {mountSide.Side}: the standing hull's face gives the {mountSide.Layout} bay pose");
}
Check(BatteryHullMount.MountLayout(ShipLayoutType.Vanilla,WiderShipSide.Left)==ShipLayoutType.Vanilla&&BatteryHullMount.MountLayout(ShipLayoutType.TwoStory,WiderShipSide.Right)==ShipLayoutType.TwoStory&&BatteryHullMount.MountLayout(ShipLayoutType.WiderAndTwoStory,WiderShipSide.Right)==ShipLayoutType.WiderAndTwoStory,"#1904 S2 only a one-side Wider hull changes the bay's mount layout");
Check(BatteryHullMount.GetSpec("Vanilla",WiderShipSide.Both).HullColliderPath=="ShipInside"&&BatteryHullMount.GetSpec("Vanilla",WiderShipSide.Left).HullColliderPath=="ShipInside"&&BatteryHullMount.GetSpec("Wider",WiderShipSide.Right).HullColliderPath=="ShipInsideBoth/ship"&&BatteryHullMount.GetSpec("TwoStory",WiderShipSide.Right).HullColliderPath=="MelanieShip_LGU/WallOut","#1904 S2 the vanilla hull and the other layouts keep their probe targets on every side");
// #1480 S9: broken CellB scenes in HangarShip-local metres. S9-DESIGN.md supplies room bounds;
// ladder/catwalk-boxes-scout.md supplies floor sections, hull faces and actual rail boxes.
// Floors are rectangular proxies (Wider's slight slope is flattened); hulls are wall proxies, not solid room triggers.
Bounds DropBox(float minX,float maxX,float minY,float maxY,float minZ,float maxZ)=>new(new Vector3((minX+maxX)*.5f,(minY+maxY)*.5f,(minZ+maxZ)*.5f),new Vector3(maxX-minX,maxY-minY,maxZ-minZ));
const float dropFloorY=-.0694f,dropRailTop=1.3238f;
Bounds dropRoom=new(new Vector3(1.4367f,1.781f,-6.6742f),new Vector3(17.523f,5.342f,6.995f));
Bounds[] dropRails={DropBox(-10.2465f,-7.0735f,-.045f,dropRailTop,-11.1811f,-11.0569f),DropBox(-6.1366f,-5.1942f,-.045f,dropRailTop,-11.1811f,-11.0569f),DropBox(-5.3221f,-5.1979f,-.045f,dropRailTop,-11.1612f,-9.6354f)};
Bounds dropCatwalk=DropBox(-10.3034f,-5.1338f,-.17f,dropFloorY,-11.2002f,-9.7073f),dropHull=DropBox(-7.5066f,10.2f,-.9f,4.45f,-9.648965f,-3.18f),dropGround=DropBox(-40f,40f,-2.5f,-2f,-40f,40f);
DropScene DropLayout(Bounds catwalk,Bounds hull,Bounds[] rails,Bounds[] obstructions){
    var scene=new DropScene();
    scene.Solids.AddRange(rails);scene.Solids.AddRange(obstructions);scene.Solids.AddRange(new[]{catwalk,hull,dropGround});
    scene.Walkable.AddRange(rails);scene.Walkable.AddRange(new[]{catwalk,dropGround});
    return scene;
}
DropScene DropVanilla()=>DropLayout(dropCatwalk,dropHull,dropRails,Array.Empty<Bounds>());
Vector3 dropStart=mountVanillaPosition;Quaternion dropMounted=mountVanillaRotation;
Vector3 dropSocket=mountVanillaSocket,dropSocketGround=new(dropSocket.x,dropFloorY,dropSocket.z);
// #883 D10 (S8 follow-up): only the replaceable cell, CellB, falls. Its broken mesh bounds about its own pivot (offline-read
// from the bundle), and the fall starts at that pivot, which sits off the station root by the authored CellB offset.
Bounds dropBounds=new(new Vector3(.0012f,0f,-.0027f),new Vector3(.293f,.58f,.2738f));Vector3 dropScale=Vector3.one*BatteryHullMount.MountScale;
dropStart+=dropMounted*Vector3.Scale(new Vector3(-.031f,-.195f,.105f),dropScale);
Vector3 dropForward=BatteryHullMount.MountOutward(dropMounted);dropForward.y=0;
Vector3 dropOutward=BatteryExteriorPlacement.OutwardDirection(dropRoom,dropSocket,dropForward.normalized);
Quaternion dropOnBack=BatteryDropSearch.PoseRotation(BatteryDropPose.OnBack,dropMounted),dropUpright=BatteryDropSearch.PoseRotation(BatteryDropPose.Upright,dropMounted);
BatteryDropResult DropResolve(DropScene scene,BatteryDropCandidate[] hits,Bounds? bounds=null)=>BatteryDropSearch.Resolve(ref scene,hits,bounds??dropBounds,dropScale,dropStart,dropMounted,true,dropRoom,dropSocketGround,dropOutward,new Vector3[BatteryDropSearch.LegacyCandidateCount]);
bool DropBlocked(DropScene scene,Vector3 end,Quaternion rotation,Bounds? bounds=null){BatteryDropSearch.BoxAt(bounds??dropBounds,dropScale,end,rotation,out Vector3 centre,out Vector3 half);return scene.Overlaps(centre,half,rotation);}
bool DropOnRail(Vector3 end,Quaternion rotation){BatteryDropSearch.BoxAt(dropBounds,dropScale,end,rotation,out Vector3 centre,out Vector3 half);return dropRails.Any(rail=>DropScene.BoxOverlaps(centre,half,rotation,rail));}
bool DropInsideCatwalk(BatteryDropResult landing,Bounds catwalk,float outerRailZ,float endRailX){
    Vector3 centre=landing.End+landing.Rotation*Vector3.Scale(dropBounds.center,dropScale),half=Vector3.Scale(dropBounds.extents,dropScale);
    Vector3 right=landing.Rotation*Vector3.right,up=landing.Rotation*Vector3.up,forward=landing.Rotation*Vector3.forward;
    float halfX=MathF.Abs(right.x)*half.x+MathF.Abs(up.x)*half.y+MathF.Abs(forward.x)*half.z;
    float halfZ=MathF.Abs(right.z)*half.x+MathF.Abs(up.z)*half.y+MathF.Abs(forward.z)*half.z;
    return centre.x-halfX>=catwalk.min.x&&centre.x+halfX<=endRailX&&centre.z-halfZ>=outerRailZ&&centre.z+halfZ<=catwalk.max.z;
}
void DropInfo(string layout,BatteryDropResult landing,string proxies)=>Console.WriteLine(FormattableString.Invariant($"INFO #1480 S9 {layout}: pose={landing.Pose} ground=({landing.Ground.x:F5}, {landing.Ground.y:F5}, {landing.Ground.z:F5}) end=({landing.End.x:F5}, {landing.End.y:F5}, {landing.End.z:F5}) synthetic={proxies}"));
Check(MountNear(dropOutward,new Vector3(0,0,-1),1e-3f)&&(dropOnBack*Vector3.right).y< -.999f&&Vector3.Dot(dropOnBack*Vector3.forward,-dropOutward)>.999f&&MathF.Abs((dropOnBack*Vector3.up).x)>.999f&&(dropUpright*Vector3.forward).y>.999f&&MathF.Abs((dropUpright*Vector3.up).x)>.999f,"#1461 both drop poses keep the battery's long axis along the hull: OnBack rear plate down and top toward the hull, Upright as mounted");
var dropBase=DropVanilla();var dropLanding=DropResolve(dropBase,dropBase.Cast(dropSocket,dropOutward));
Check(dropLanding.Clear&&dropLanding.Pose==BatteryDropPose.OnBack&&MathF.Abs(dropLanding.Ground.x-dropSocket.x)<1e-3f&&MathF.Abs(dropLanding.Ground.y-dropFloorY)<1e-4f&&MathF.Abs(dropLanding.End.y-dropFloorY)<=.4f&&!BatteryExteriorPlacement.IsInsideFootprint(dropRoom,dropLanding.End,BatteryExteriorPlacement.DropRoomMargin)&&!BatteryExteriorPlacement.IsInsideShipRoom(dropRoom,dropLanding.End,BatteryExteriorPlacement.DropRoomMargin)&&!DropOnRail(dropLanding.End,dropLanding.Rotation)&&DropInsideCatwalk(dropLanding,dropCatwalk,-11.0569f,-5.3221f),"#1480 S9 Vanilla: CellB lands OnBack on the catwalk floor in line with the dock, inside the railing and outside the room margin");
DropInfo("Vanilla",dropLanding,"floor slab, hull wall; surveyed rail boxes");
// The S9 dock starts far enough out that the first real ray already clears the room margin.
// Supply an earlier inside hit to retain the room-rejection and OnBack-before-Upright behavioral row.
var dropRoomHits=dropBase.Cast(dropSocket,dropOutward);dropRoomHits[0]=new BatteryDropCandidate{Hit=true,Point=dropSocketGround,Normal=Vector3.up};
var dropPastRoom=DropResolve(dropBase,dropRoomHits);
Check(dropPastRoom.Clear&&dropPastRoom.Pose==BatteryDropPose.OnBack&&MountNear(dropPastRoom.Ground,dropRoomHits[1].Point)&&dropPastRoom.RejectedRoom>0&&dropPastRoom.RejectedBlocked==0&&dropPastRoom.RejectedSupport==0&&dropPastRoom.RejectedPath==0&&!DropBlocked(dropBase,BatteryDropSearch.LandedEnd(dropBounds,dropScale,dropUpright,dropPastRoom.Ground),dropUpright),"#1461 the nearest catwalk hit past the room margin wins, OnBack ahead of an Upright landing that also fits there");
// Independently reconstruct the old nine-ray choice for fallback parity and the historical rail-clipping control.
Vector3 DropLegacyGround(DropScene scene,Vector3 socket){
    Vector3[] hits=new Vector3[9];int count=0;Vector3 side=new(-dropOutward.z,0,dropOutward.x);
    for(int ring=0;ring<3;ring++)for(int lateral=0;lateral<3;lateral++){
        Vector3 origin=socket+dropOutward*(ring==0?1.1f:ring==1?1.6f:2.2f)+side*(lateral==0?0f:lateral==1?-.45f:.45f)+Vector3.up*.6f;
        if(scene.TryGroundHeight(origin,8f,out float y))hits[count++]=new(origin.x,y,origin.z);
    }
    return BatteryExteriorPlacement.ChooseDropPoint(hits,count,dropRoom,new(socket.x,dropFloorY,socket.z),dropOutward);
}
Vector3 dropOldGround=DropLegacyGround(dropBase,dropSocket);
// Keep the old door-side socket for this historical failure: S9's ladder-centred socket faces the rail opening.
Vector3 dropLegacyGround=DropLegacyGround(dropBase,new(-6.18f,2.12f,-9.53f));
Quaternion dropOldRotation=Quaternion.AngleAxis(25f,Vector3.up)*Quaternion.Euler(90f,0f,0f);
Check(!BatteryExteriorPlacement.IsInsideFootprint(dropRoom,dropLegacyGround,BatteryExteriorPlacement.DropRoomMargin)&&MathF.Abs(dropLegacyGround.y-dropFloorY)<1e-4f&&DropOnRail(BatteryDropSearch.LandedEnd(dropBounds,dropScale,dropOldRotation,dropLegacyGround),dropOldRotation),"#1461 old-behaviour negative control: the pre-search drop (old door-side socket, first old ray outside the room, 25-degree pose) lies through the catwalk railing");
// At S9's 0.70 scale the cell can balance on this rail's centre; its inner edge still lacks footprint support.
var dropRailTopHits=new BatteryDropCandidate[BatteryDropSearch.CandidateCount];dropRailTopHits[0]=new BatteryDropCandidate{Hit=true,Point=new(-5.6654f,dropRailTop,-11.065f),Normal=Vector3.up};
var dropRailTopLanding=DropResolve(dropBase,dropRailTopHits);
Check(!dropRailTopLanding.Clear&&dropRailTopLanding.Pose==BatteryDropPose.Fallback&&dropRailTopLanding.Candidates==1&&dropRailTopLanding.RejectedSupport==2&&dropRailTopLanding.RejectedRoom==0&&dropRailTopLanding.RejectedBlocked==0&&dropRailTopLanding.RejectedPath==0,"#1461 a ground hit near a rail top's inner edge is rejected: the footprint corners find no ground near its height");
Vector3 dropBeyondGround=new(-5.6654f,-2f,-12.12f);Vector3 dropBeyondEnd=BatteryDropSearch.LandedEnd(dropBounds,dropScale,dropOnBack,dropBeyondGround);
var dropBeyondHits=new BatteryDropCandidate[BatteryDropSearch.CandidateCount];dropBeyondHits[0]=new BatteryDropCandidate{Hit=true,Point=dropBeyondGround,Normal=Vector3.up};
var dropBeyondLanding=DropResolve(dropBase,dropBeyondHits);
BatteryDropMotion.Evaluate(dropStart,dropMounted,dropBeyondEnd,dropOnBack,.5f,out Vector3 dropMidFall,out Quaternion dropMidTurn);
Check(!DropBlocked(dropBase,dropBeyondEnd,dropOnBack)&&DropOnRail(dropMidFall,dropMidTurn)&&!dropBeyondLanding.Clear&&dropBeyondLanding.RejectedPath==2&&dropBeyondLanding.RejectedRoom==0&&dropBeyondLanding.RejectedBlocked==0&&dropBeyondLanding.RejectedSupport==0,"#1461 a clear, supported landing beyond the rail is rejected when the fall passes through the rail");
// CellB is about as deep as it is tall, so OnBack fits wherever Upright does. A wide synthetic drop (the pre-split two-cell
// pack's broken bounds) keeps the OnBack-then-Upright precedence covered.
Bounds dropWide=new(new Vector3(0f,0f,-.0007f),new Vector3(.3054f,1.1838f,.7414f));
var dropNarrow=DropVanilla();Bounds dropNarrowRail=DropBox(-10.2465f,-5.134f,-.045f,dropRailTop,-11f,-10.9f);dropNarrow.Solids.Add(dropNarrowRail);dropNarrow.Walkable.Add(dropNarrowRail);
var dropNarrowLanding=DropResolve(dropNarrow,dropNarrow.Cast(dropSocket,dropOutward),dropWide);
Check(dropNarrowLanding.Clear&&dropNarrowLanding.Pose==BatteryDropPose.Upright&&MathF.Abs(dropNarrowLanding.Ground.y-dropFloorY)<1e-4f&&!DropBlocked(dropNarrow,dropNarrowLanding.End,dropNarrowLanding.Rotation,dropWide)&&DropBlocked(dropNarrow,BatteryDropSearch.LandedEnd(dropWide,dropScale,dropOnBack,dropNarrowLanding.Ground),dropOnBack,dropWide),"#1461 a catwalk band too narrow for a wide drop's OnBack footprint lands it Upright");
var dropWalled=DropVanilla();dropWalled.Solids.Add(DropBox(-12f,-3f,-3f,3f,-14f,-9.7f));
var dropWalledLanding=DropResolve(dropWalled,dropWalled.Cast(dropSocket,dropOutward));
Check(!dropWalledLanding.Clear&&dropWalledLanding.Pose==BatteryDropPose.Fallback&&dropWalledLanding.Candidates==BatteryDropSearch.CandidateCount&&dropWalledLanding.RejectedBlocked>0&&MountNear(dropWalledLanding.Ground,dropOldGround,1e-4f)&&MountNear(dropWalledLanding.Rotation*Vector3.right,dropMounted*Vector3.right,1e-4f)&&MountNear(dropWalledLanding.Rotation*Vector3.forward,dropMounted*Vector3.forward,1e-4f),"#1461 with no clear landing the drop keeps the pre-search ground point, Upright, and reports clear=false");
// T/C have no +X outer-rail or end-rail BoxCollider. Their separate outer MeshCollider component
// bounds are conservative obstruction-only envelopes, NEVER walkable slabs or a box bridging the ladder opening.
// The far-side rail is an actual box. Combined's SideMachineryLeft is also solid-only, not walkable.
var dropOtherLayouts=new (int MountIndex,Bounds Room,Bounds Catwalk,Bounds Hull,Bounds[] Rails,Bounds[] Obstructions,float OuterRailZ,float EndRailX)[]{
    (MountIndex:1,Room:new Bounds(new Vector3(1.4367f,1.781f,-6.64f),new Vector3(17.52326f,5.341722f,16f)),
        Catwalk:DropBox(-10.3034f,-5.1338f,-.1680f,-.0679f,-16.2002f,-14.6895f),
        Hull:DropBox(-7.5066f,10.198330f,-.889861f,4.451861f,-14.649003f,1.36f),
        Rails:new[]{DropBox(-10.096f,-7.096f,-.045040f,1.323840f,-16.089057f,-15.964944f),DropBox(-6.136186f,-5.193814f,-.045040f,1.323840f,-16.130057f,-16.005945f),DropBox(-5.272056f,-5.147944f,-.045040f,1.323840f,-16.124f,-14.644f)},
        Obstructions:Array.Empty<Bounds>(),OuterRailZ:-15.964944f,EndRailX:-5.272056f),
    (2,new Bounds(new Vector3(1.4f,6.8f,-5.7f),new Vector3(17.6f,15.4f,9f)),
        DropBox(-10.43f,-5.5f,-.3124f,-.2124f,-11.0952f,-9.7073f),
        DropBox(-7.5066f,10.2f,-.9f,14.5f,-9.649001f,-1.2f),
        new[]{DropBox(-10.2f,-9.2f,-.386725f,1.113275f,-10.950213f,-10.900213f)},
        new[]{DropBox(-8.122111f,-5.683793f,.913788f,1.044498f,-10.996805f,-10.695225f)},-10.996805f,-5.683793f),
    (3,new Bounds(new Vector3(1.4f,6.8f,-6.7f),new Vector3(17.6f,15.4f,17f)),
        DropBox(-10.43f,-5.5f,-.3124f,-.2124f,-16.0952f,-14.6489f),
        DropBox(-7.5066f,10.2f,-.9f,14.5f,-14.648860f,1.8f),
        new[]{DropBox(-10.2f,-9.2f,-.386725f,1.113275f,-15.950213f,-15.900213f)},
        new[]{DropBox(-8.121991f,-5.683617f,.913826f,1.044392f,-15.996690f,-15.695156f),DropBox(-5.519562f,-2.086103f,-.196541f,2.220303f,-15.240245f,-14.679765f)},-15.996690f,-5.683617f)
};
foreach(var fixture in dropOtherLayouts){
    var layout=mountLayouts[fixture.MountIndex];var mount=mountPoses[fixture.MountIndex];
    var scene=DropLayout(fixture.Catwalk,fixture.Hull,fixture.Rails,fixture.Obstructions);
    Vector3 start=ToShip(mount.Position,mount.Rotation,BatteryHullMount.MountScale,new(-.031f,-.195f,.105f));
    Vector3 socketGround=new(mount.Socket.x,layout.FloorY,mount.Socket.z);
    Vector3 outward=BatteryExteriorPlacement.OutwardDirection(fixture.Room,mount.Socket,BatteryHullMount.MountOutward(mount.Rotation));
    var landing=BatteryDropSearch.Resolve(ref scene,scene.Cast(mount.Socket,outward),dropBounds,dropScale,start,mount.Rotation,true,fixture.Room,socketGround,outward,new Vector3[BatteryDropSearch.LegacyCandidateCount]);
    Check(landing.Clear&&landing.Pose==BatteryDropPose.OnBack&&MathF.Abs(landing.Ground.y-layout.FloorY)<1e-4f&&MathF.Abs(landing.End.y-layout.FloorY)<=.4f&&DropInsideCatwalk(landing,fixture.Catwalk,fixture.OuterRailZ,fixture.EndRailX)&&!BatteryExteriorPlacement.IsInsideFootprint(fixture.Room,landing.End,BatteryExteriorPlacement.DropRoomMargin)&&!BatteryExteriorPlacement.IsInsideShipRoom(fixture.Room,landing.End,BatteryExteriorPlacement.DropRoomMargin)&&!DropBlocked(scene,landing.End,landing.Rotation),$"#1480 S9 {layout.Layout}: CellB lands OnBack on the catwalk, inside the railing and outside the room margin");
    DropInfo(layout.Layout,landing,fixture.MountIndex==1?"flat floor slab, hull wall; surveyed rail boxes":"floor slab, hull wall, obstruction-only rail mesh envelope; surveyed far-side rail box"+(fixture.MountIndex==3?", solid-only machinery box":""));
}

// #1560: Furniture uses the surveyed hull mounts as defaults, not an interior-only root test.
bool FurnitureRotationNear(Quaternion actual,Quaternion expected)=>
    MountNear(actual*Vector3.right,expected*Vector3.right)&&MountNear(actual*Vector3.up,expected*Vector3.up)&&MountNear(actual*Vector3.forward,expected*Vector3.forward);
for(int furnitureIndex=0;furnitureIndex<mountLayouts.Length;furnitureIndex++){
    var layout=mountLayouts[furnitureIndex];var mount=mountPoses[furnitureIndex];
    Bounds room=furnitureIndex==0?dropRoom:dropOtherLayouts[furnitureIndex-1].Room;
    var source=BatteryFurniturePose.Resolve(false,new Vector3(100,-100,100),Quaternion.identity,
        mount.Position,mount.Rotation,room,true,out var position,out var rotation,out var verdict);
    Check(source==BatteryPoseSource.Default&&verdict==BatteryPoseVerdict.Valid&&MountNear(position,mount.Position)&&MountAxes(rotation),
        $"#1560 {layout.Layout}: with no saved pose the furniture uses the layout hull mount");
    Check(BatteryFurniturePose.EvaluatePlacement(mount.Position,mount.Rotation,mount.Position,room,true,30f)==BatteryPoseVerdict.Valid,
        $"#1560 {layout.Layout}: the default hull mount passes the exterior placement rule");
}
Vector3 furnitureCatwalk=new(-6f,-.0694f+.415f,-10.6f),furnitureRoof=new(4f,4.452f+.6f,-6.6f);
Quaternion furnitureCatwalkRotation=mountVanillaRotation,furnitureRoofRotation=Quaternion.AngleAxis(90f,Vector3.up)*mountVanillaRotation;
Check(BatteryFurniturePose.EvaluatePlacement(furnitureCatwalk,furnitureCatwalkRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.Valid&&
    BatteryFurniturePose.EvaluatePlacement(furnitureRoof,furnitureRoofRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.Valid,
    "#1560 a hull-attached pose within range is accepted");
Vector3 furnitureGround=new(-6.6f,-2.6f,-11.5f),furnitureBesideHull=new(20f,.3f,-6f);
Check(BatteryFurniturePose.EvaluateGeometry(furnitureGround,mountVanillaRotation,dropRoom,true)==BatteryPoseVerdict.OffHull&&
    BatteryFurniturePose.EvaluatePlacement(furnitureGround,mountVanillaRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.OffHull&&
    BatteryFurniturePose.EvaluateGeometry(furnitureBesideHull,mountVanillaRotation,dropRoom,true)==BatteryPoseVerdict.OffHull&&
    BatteryFurniturePose.EvaluatePlacement(furnitureBesideHull,mountVanillaRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.OffHull,
    "#1560 a ground pose is rejected as off the hull");
Vector3 furnitureDeepInterior=new(0f,.4f,-6.6f),furnitureInwardWall=new(-3f,.4f,-9.3f);
Quaternion furnitureInwardRotation=Quaternion.AngleAxis(180f,Vector3.up)*mountVanillaRotation;
Check(BatteryFurniturePose.EvaluateGeometry(furnitureDeepInterior,mountVanillaRotation,dropRoom,true)==BatteryPoseVerdict.Interior&&
    BatteryFurniturePose.EvaluatePlacement(furnitureDeepInterior,mountVanillaRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.Interior&&
    BatteryFurniturePose.EvaluateGeometry(furnitureInwardWall,furnitureInwardRotation,dropRoom,true)==BatteryPoseVerdict.Interior&&
    BatteryFurniturePose.EvaluatePlacement(furnitureInwardWall,furnitureInwardRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.Interior,
    "#1560 an interior pose is rejected");
Check(BatteryFurniturePose.EvaluatePlacement(furnitureRoof,furnitureRoofRotation,mountVanillaPosition,dropRoom,true,10f)==BatteryPoseVerdict.OutOfRange&&
    BatteryFurniturePose.EvaluatePlacement(furnitureRoof,furnitureRoofRotation,mountVanillaPosition,dropRoom,true,30f)==BatteryPoseVerdict.Valid&&
    BatteryFurniturePose.ClampMaxDistance(float.NaN)==30f&&BatteryFurniturePose.ClampMaxDistance(0f)==2f&&BatteryFurniturePose.ClampMaxDistance(100f)==60f,
    "#1560 a hull pose beyond Max Placement Distance is rejected");
var furnitureMovedSource=BatteryFurniturePose.Resolve(true,furnitureCatwalk,furnitureCatwalkRotation,
    mountVanillaPosition,mountVanillaRotation,dropRoom,true,out var furnitureMovedPosition,out var furnitureMovedRotation,out var furnitureMovedVerdict);
Vector3 furnitureMovedSocket=BatteryFurniturePose.SocketLocal(furnitureMovedPosition,furnitureMovedRotation,BatteryHullMount.MountScale);
Vector3 furnitureMovedOutward=BatteryExteriorPlacement.OutwardDirection(dropRoom,furnitureMovedSocket,BatteryHullMount.MountOutward(furnitureMovedRotation));
Check(furnitureMovedSource==BatteryPoseSource.Saved&&furnitureMovedVerdict==BatteryPoseVerdict.Valid&&
    MountNear(furnitureMovedPosition,furnitureCatwalk)&&FurnitureRotationNear(furnitureMovedRotation,furnitureCatwalkRotation)&&
    MountNear(furnitureMovedSocket,furnitureCatwalk+furnitureCatwalkRotation*(BatteryHullMount.SocketLocalPosition*BatteryHullMount.MountScale))&&
    Vector3.Distance(furnitureMovedSocket,mountVanillaSocket)>.5f&&MountNear(furnitureMovedOutward,new Vector3(0,0,-1)),
    "#1560 the sabotage socket follows a moved pose");
bool furnitureRoundTrips=true;
foreach(var frame in new (Vector3 Position,Quaternion Rotation)[]{(new(1.27f,.28f,-7.50f),Quaternion.identity),(new(10f,-3f,4f),Quaternion.AngleAxis(37f,Vector3.up))}){
    foreach(var pose in new (Vector3 Position,Quaternion Rotation)[]{(mountVanillaPosition,mountVanillaRotation),(furnitureRoof,furnitureRoofRotation)}){
        BatteryFurniturePose.ToSaved(pose.Position,pose.Rotation,frame.Position,frame.Rotation,out var savedPosition,out var savedEuler);
        BatteryFurniturePose.FromSaved(savedPosition,savedEuler,frame.Position,frame.Rotation,out var localPosition,out var localRotation);
        furnitureRoundTrips&=MountNear(localPosition,pose.Position)&&FurnitureRotationNear(localRotation,pose.Rotation);
    }
}
BatteryFurniturePose.ToSaved(mountVanillaPosition,mountVanillaRotation,new Vector3(1.27f,.28f,-7.50f),Quaternion.identity,out var furnitureWorldPosition,out _);
Check(furnitureRoundTrips&&MountNear(furnitureWorldPosition,mountVanillaPosition+new Vector3(1.27f,.28f,-7.50f)),
    "#1560 the saved pose round-trips through the save codec");
var furnitureGroundSource=BatteryFurniturePose.Resolve(true,furnitureGround,mountVanillaRotation,
    mountVanillaPosition,mountVanillaRotation,dropRoom,true,out var furnitureGroundPosition,out var furnitureGroundRotation,out var furnitureGroundVerdict);
var furnitureInteriorSource=BatteryFurniturePose.Resolve(true,furnitureDeepInterior,mountVanillaRotation,
    mountVanillaPosition,mountVanillaRotation,dropRoom,true,out var furnitureInteriorPosition,out var furnitureInteriorRotation,out var furnitureInteriorVerdict);
Check(furnitureGroundSource==BatteryPoseSource.Default&&furnitureGroundVerdict==BatteryPoseVerdict.OffHull&&
    MountNear(furnitureGroundPosition,mountVanillaPosition)&&MountAxes(furnitureGroundRotation)&&
    furnitureInteriorSource==BatteryPoseSource.Default&&furnitureInteriorVerdict==BatteryPoseVerdict.Interior&&
    MountNear(furnitureInteriorPosition,mountVanillaPosition)&&MountAxes(furnitureInteriorRotation),
    "#1560 an invalid saved pose falls back to the default mount");
var furnitureWider=mountPoses[1];
var furnitureRefitSource=BatteryFurniturePose.Resolve(true,mountVanillaPosition,mountVanillaRotation,
    furnitureWider.Position,furnitureWider.Rotation,dropOtherLayouts[0].Room,true,out var furnitureRefitPosition,out var furnitureRefitRotation,out var furnitureRefitVerdict);
Check(furnitureRefitSource==BatteryPoseSource.Default&&furnitureRefitVerdict==BatteryPoseVerdict.Interior&&
    MountNear(furnitureRefitPosition,furnitureWider.Position)&&MountAxes(furnitureRefitRotation),
    "#1560 a Vanilla-hull pose saved before a Wider refit falls back to the Wider mount");

// Front targets use the same S9 sockets, inner rooms and catwalk floors as the drop scenes.
var standExpectations=new (float Distance,float Z,float BayClearance)[]{(.6317f,-10.4717f,.512f),(.519f,-15.301f,.400f),(.660f,-10.500f,.541f),(.718f,-15.500f,.599f)};
Vector3[] standArrivalDirections={Vector3.zero,Vector3.forward,-Vector3.forward,Vector3.right,-Vector3.right,Vector3.up,-Vector3.up,new(1,0,1),new(-1,0,1),new(1,0,-1),new(-1,0,-1),new(1,1,1),new(-1,1,1),new(1,-1,1),new(-1,-1,1)};
for(int standIndex=0;standIndex<mountLayouts.Length;standIndex++){
    var layout=mountLayouts[standIndex];var mount=mountPoses[standIndex];var expected=standExpectations[standIndex];
    Bounds room=standIndex==0?dropRoom:dropOtherLayouts[standIndex-1].Room,catwalk=standIndex==0?dropCatwalk:dropOtherLayouts[standIndex-1].Catwalk;
    Vector3 outward=BatteryExteriorPlacement.OutwardDirection(room,mount.Socket,BatteryHullMount.MountOutward(mount.Rotation));
    float frontDistance=BatteryExteriorPlacement.FrontStandDistance(room,mount.Socket,outward,BatteryHullMount.SocketToBayFront);
    Vector3 target=mount.Socket+outward*frontDistance;target.y=layout.FloorY;
    Check(MathF.Abs(frontDistance-expected.Distance)<=.002f&&MathF.Abs(target.z-expected.Z)<=.002f,$"#1480 S9 {layout.Layout}: the front target uses the surveyed room exit or bay clearance, whichever binds");
    Check(target.z>=catwalk.min.z&&target.z<=catwalk.max.z&&MathF.Abs(target.x-mount.Socket.x)<1e-4f&&!BatteryExteriorPlacement.IsInsideFootprint(room,target,.25f),$"#1480 S9 {layout.Layout}: the front target stays on the catwalk z band, in line with the dock and outside the arrival footprint");
    Vector3[] candidates=new Vector3[17];candidates[0]=target;
    for(int ring=0;ring<2;ring++)for(int direction=0;direction<8;direction++){float halfYaw=direction*MathF.PI/8f;Quaternion yaw=new(0,MathF.Sin(halfYaw),0,MathF.Cos(halfYaw));Vector3 candidate=mount.Socket+yaw*outward*(.8f+ring*.6f);candidate.y=layout.FloorY;candidates[1+ring*8+direction]=candidate;}
    Check(BatteryExteriorPlacement.TryChooseStand(candidates,candidates.Length,room,target,out Vector3 stand,out _)&&MountNear(stand,target),$"#1480 S9 {layout.Layout}: the front probe is chosen over the 0.8 and 1.4 m rings");
    float reach=Vector3.Distance(stand+Vector3.up*1.35f,mount.Socket);
    Check(reach<=2.4f,$"#1480 S9 {layout.Layout}: the chosen stand reaches the socket from the Masked attack origin");
    Vector3 bayFront=ToShip(mount.Position,mount.Rotation,BatteryHullMount.MountScale,new Vector3(-BatteryHullMount.BayFrontExtent,0,0));
    float bayClearance=Vector3.Dot(stand-bayFront,outward);
    Check(bayClearance>=BatteryExteriorPlacement.StandBayClearance-1e-4f&&MathF.Abs(bayClearance-expected.BayClearance)<=.002f,$"#1480 S9 {layout.Layout}: the stand clears the bay front by the surveyed recoil-foot distance");
    // The historical stand was about 1.14 m off the hull. The old ranking on these S9
    // probes would instead choose candidates[9], the straight-out 1.4 m ring point.
    Vector3 preS9Stand=new(mount.Socket.x,layout.FloorY,mount.Face.z-1.14f);
    float chosenDistance=BatteryExteriorPlacement.HorizontalDistanceSquared(stand,target);
    Check(BatteryExteriorPlacement.HorizontalDistanceSquared(preS9Stand,target)>chosenDistance&&BatteryExteriorPlacement.HorizontalDistanceSquared(candidates[9],target)>chosenDistance&&!MountNear(stand,candidates[9]),$"#1480 S9 {layout.Layout}: the pre-S9 stand and max-outward ring negative controls are farther from the front target");
    // Even the full arrival-radius step toward the room stays beyond its host gate.
    // This near-face bound covers the whole arrival ball, not just the sampled directions.
    Check(stand.z+BatteryExteriorPlacement.StandArrivalRadius<room.min.z-BatteryExteriorPlacement.StandRoomMargin&&standArrivalDirections.All(direction=>!BatteryExteriorPlacement.IsInsideShipRoom(room,stand+direction.normalized*BatteryExteriorPlacement.StandArrivalRadius)),$"#1480 S9 {layout.Layout}: every root within 0.10 m of the chosen stand remains outside the host room gate");
    Check(BatteryExteriorPlacement.IsInsideShipRoom(room,stand-outward*BatteryExteriorPlacement.SharedStandArrivalRadius),$"#1480 S9 {layout.Layout}: the old 1.15 m arrival-radius negative control can stop inside the host room gate");
    Console.WriteLine(FormattableString.Invariant($"INFO #1480 S9 {layout.Layout}: frontDistance={frontDistance:F5} stand=({stand.x:F5}, {stand.y:F5}, {stand.z:F5}) bayFaceDistance={bayClearance:F5} reach={reach:F5}"));
}
Vector3 dropCurveStart=new(1,2,3),dropCurveEnd=new(5,-6,7);Quaternion dropCurveTurn=Quaternion.Euler(0f,90f,0f);
BatteryDropMotion.Evaluate(dropCurveStart,Quaternion.identity,dropCurveEnd,dropCurveTurn,0f,out Vector3 dropCurve0,out Quaternion dropTurn0);
BatteryDropMotion.Evaluate(dropCurveStart,Quaternion.identity,dropCurveEnd,dropCurveTurn,1f,out Vector3 dropCurve1,out Quaternion dropTurn1);
BatteryDropMotion.Evaluate(dropCurveStart,Quaternion.identity,dropCurveEnd,dropCurveTurn,.5f,out Vector3 dropCurveHalf,out Quaternion dropTurnHalf);
Check(MountNear(dropCurve0,dropCurveStart)&&MountNear(dropTurn0*Vector3.right,Vector3.right)&&MountNear(dropCurve1,dropCurveEnd)&&MountNear(dropTurn1*Vector3.right,dropCurveTurn*Vector3.right),"#1461 the drop's fall starts at the mount pose and ends at the landed pose");
Check(MountNear(dropCurveHalf,new Vector3(3,0,5))&&MountNear(dropTurnHalf*Vector3.right,new Vector3(MathF.Sqrt(.5f),0,-MathF.Sqrt(.5f))),"#1461 halfway through the fall the drop is halfway across, a quarter of the way down (t squared) and half turned");
RoundLatchRows.Run();
LeverDepartureRows.Run();
Console.WriteLine($"PASS: {Passed} production battery damage and emergency lifecycle checks");

// #1461 S2c: the drop search's scene for the rows above. Solids answer box overlaps by the separating-axis test; a down-ray
// meets the highest walkable top under it within reach.
sealed class DropScene : IBatteryDropProbe
{
    internal readonly List<Bounds> Solids=new();
    internal readonly List<Bounds> Walkable=new();
    public bool Overlaps(Vector3 centre,Vector3 halfExtents,Quaternion rotation)=>Solids.Any(solid=>BoxOverlaps(centre,halfExtents,rotation,solid));
    public bool TryGroundHeight(Vector3 origin,float distance,out float height)
    {
        height=float.NegativeInfinity;
        foreach(Bounds top in Walkable)
        {
            float y=top.max.y;
            if(origin.x>=top.min.x&&origin.x<=top.max.x&&origin.z>=top.min.z&&origin.z<=top.max.z&&y<=origin.y&&y>=origin.y-distance&&y>height)height=y;
        }
        return height>float.NegativeInfinity;
    }
    internal BatteryDropCandidate[] Cast(Vector3 socket,Vector3 outward)
    {
        var hits=new BatteryDropCandidate[BatteryDropSearch.CandidateCount];
        for(int lateral=0;lateral<BatteryDropSearch.LateralCount;lateral++)for(int distance=0;distance<BatteryDropSearch.DistanceCount;distance++)
        {
            Vector3 origin=BatteryDropSearch.RayOrigin(socket,outward,lateral,distance);
            if(TryGroundHeight(origin,BatteryDropSearch.RayLength,out float y))hits[BatteryDropSearch.CandidateIndex(lateral,distance)]=new BatteryDropCandidate{Hit=true,Point=new(origin.x,y,origin.z),Normal=Vector3.up};
        }
        return hits;
    }
    // Oriented box against an axis-aligned one: overlapping unless one of the 15 candidate axes separates them.
    internal static bool BoxOverlaps(Vector3 centre,Vector3 half,Quaternion rotation,Bounds box)
    {
        Vector3[] boxAxes={rotation*Vector3.right,rotation*Vector3.up,rotation*Vector3.forward};
        Vector3[] worldAxes={Vector3.right,Vector3.up,Vector3.forward};
        float[] boxHalf={half.x,half.y,half.z};Vector3 extents=box.extents;float[] worldHalf={extents.x,extents.y,extents.z};
        Vector3 offset=box.center-centre;
        bool Separates(Vector3 axis)
        {
            if(axis.sqrMagnitude<1e-8f)return false;
            float reach=0;
            for(int i=0;i<3;i++)reach+=boxHalf[i]*MathF.Abs(Vector3.Dot(boxAxes[i],axis))+worldHalf[i]*MathF.Abs(Vector3.Dot(worldAxes[i],axis));
            return MathF.Abs(Vector3.Dot(offset,axis))>reach;
        }
        for(int i=0;i<3;i++)
        {
            if(Separates(boxAxes[i])||Separates(worldAxes[i]))return false;
            for(int j=0;j<3;j++)if(Separates(Vector3.Cross(boxAxes[i],worldAxes[j])))return false;
        }
        return true;
    }
}
