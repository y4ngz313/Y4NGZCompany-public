using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Contracts._Shared;
int checks=0;
void Check(bool condition,string name){checks++;if(!condition)throw new Exception(name);}
for(int size=1;size<=10;size++)
{
    int guards=Enumerable.Range(0,size).Count(i=>BlacksiteDeploymentPolicy.Duty(i,size)==BlacksiteDeploymentDuty.ShipGuard);
    Check(guards==(size==1?0:size<=3?1:2),$"guard allocation {size}");
    for(int index=0;index<size;index++)for(int survivors=1;survivors<=size;survivors++)
        Check(BlacksiteDeploymentPolicy.Duty(index,size)==(index>=size-guards?BlacksiteDeploymentDuty.ShipGuard:BlacksiteDeploymentDuty.Raider),"casualties retain deployment index");
}
// #936: the rifle exists only with the Better Armory pack loaded; without it every duty carries a baton.
Check(BlacksiteDeploymentPolicy.Equipment(BlacksiteDeploymentDuty.ShipGuard,true)==BlacksiteDeploymentPolicy.RifleEquipment,"guard with the pack is a rifle guard");
Check(BlacksiteDeploymentPolicy.Equipment(BlacksiteDeploymentDuty.Raider,true)==BlacksiteDeploymentPolicy.BatonEquipment,"raider with the pack is a baton raider");
Check(BlacksiteDeploymentPolicy.Equipment(BlacksiteDeploymentDuty.ShipGuard,false)==BlacksiteDeploymentPolicy.BatonEquipment,"guard without the pack carries a baton (#936)");
Check(BlacksiteDeploymentPolicy.Equipment(BlacksiteDeploymentDuty.Raider,false)==BlacksiteDeploymentPolicy.BatonEquipment,"raider without the pack carries a baton");
for(int size=1;size<=8;size++) Check(Enumerable.Range(0,size).All(i=>BlacksiteDeploymentPolicy.Equipment(BlacksiteDeploymentPolicy.Duty(i,size),false)==BlacksiteDeploymentPolicy.BatonEquipment),$"no rifle guard in a squad of {size} without the pack");
Check(BlacksiteDeploymentPolicy.BatonEquipment==1&&BlacksiteDeploymentPolicy.RifleEquipment==2,"equipment codes are the spawn-state codes");
Check(!BlacksiteDeploymentPolicy.CanGuardPursue(false,0),"guards never pursue inside");
Check(BlacksiteDeploymentPolicy.CanGuardPursue(true,BlacksiteDeploymentPolicy.GuardLeash),"guard leash boundary");
Check(!BlacksiteDeploymentPolicy.CanGuardPursue(true,BlacksiteDeploymentPolicy.GuardLeash+.01f),"guard over leash");
for(int mask=0;mask<64;mask++)
{
    bool[] b=Enumerable.Range(0,6).Select(i=>(mask&(1<<i))!=0).ToArray();
    Check(BlacksiteObjectivePolicy.CanReserve(b[0],b[1],b[2],b[3],b[4],b[5])==(mask==35),"reservations respect players and object existence");
}
// #874 Q9 (F6): the departure takes every Loaded record that exists and is not in a player's
// hands; where the object stands at that instant is not an input any more.
for(int mask=0;mask<32;mask++)
{
    bool[] b=Enumerable.Range(0,5).Select(i=>(mask&(1<<i))!=0).ToArray();
    Check(BlacksiteObjectivePolicy.CanExtract(b[0],b[1],b[2],b[3],b[4])==(mask==19),"departure extraction: loaded, existing, not player-held, cart not player-attached, departure confirmed");
}
// 2026-09-23 round 2: four rack items Loaded in slots 0-3, one knocked off its shelf while the hull
// climbed. All four leave with the ship; before Q9 the displaced one failed the hold-bounds test
// and hung in the air where the ship had been.
var rack=new[]{(slot:0,displaced:false,playerHeld:false),(slot:1,displaced:true,playerHeld:false),(slot:2,displaced:false,playerHeld:false),(slot:3,displaced:false,playerHeld:false)};
Check(rack.Count(item=>BlacksiteObjectivePolicy.CanExtract(true,true,item.playerHeld,false,true))==4,"four rack items, one displaced: all four depart with the ship");
Check(rack.Select((item,i)=>i==2?(item.slot,item.displaced,playerHeld:true):item).Count(item=>BlacksiteObjectivePolicy.CanExtract(true,true,item.playerHeld,false,true))==3,"a rack item in a player's hands stays with the player");
for(int mask=0;mask<32;mask++)
{
    bool[] b=Enumerable.Range(0,5).Select(i=>(mask&(1<<i))!=0).ToArray();
    Check(BlacksiteObjectivePolicy.CarrierInterrupted(b[0],b[1],b[2],b[3],b[4])==(mask!=1),"interrupted carrier drops recoverable object");
}
Check(BlacksiteObjectivePolicy.ReturnRule(4,true,479,true,false)==BlacksiteReturnRule.None,"live objective remains contested");
Check(BlacksiteObjectivePolicy.ReturnRule(4,true,480,true,false)==BlacksiteReturnRule.Clock,"bounded failed route");
Check(BlacksiteObjectivePolicy.ReturnRule(4,false,29,true,false)==BlacksiteReturnRule.None,"initial discovery grace");
Check(BlacksiteObjectivePolicy.ReturnRule(4,false,30,true,false,cargoAboard:true)==BlacksiteReturnRule.ObjectivesDone,"no fabricated replacement");
Check(BlacksiteObjectivePolicy.ReturnRule(0,true,31,true,false)==BlacksiteReturnRule.RaidersGone,"guards do not replace dead raiders");
Check(BlacksiteObjectivePolicy.ReturnRule(4,false,179,false,false)==BlacksiteReturnRule.None,"missing delivery allows a facility search");
Check(BlacksiteObjectivePolicy.ReturnRule(4,false,180,false,false)!=BlacksiteReturnRule.None,"missing delivery search is bounded");
Check(BlacksiteObjectivePolicy.ReturnRule(4,true,480,false,false)==BlacksiteReturnRule.Clock,"raid deadline remains bounded");
Check(!BlacksiteDeploymentPolicy.CanClaimObjective(true,false),"outside equipment cannot intercept initial four-raider deployment");
Check(BlacksiteDeploymentPolicy.CanClaimObjective(true,true),"returning raiders recover outside equipment");
Check(BlacksiteDeploymentPolicy.CanClaimObjective(false,false),"interior objectives remain assignable before entry");
Check(!BlacksiteRaidPolicy.WithdrawSquad(4,4,100),"healthy squad continues its mission");
Check(!BlacksiteRaidPolicy.WithdrawSquad(4,3,100),"one casualty does not abort the raid");
Check(BlacksiteRaidPolicy.WithdrawSquad(4,2,100),"half-strength squad withdraws");
Check(BlacksiteRaidPolicy.WithdrawSquad(4,4,480),"raid has a hard deadline");
// #1072: the casualty term is armed and it is never read while the squad is still being spawned.
// The two rows are the 2026-09-15 Dine/March tick and the same tick a raid later.
Check(!BlacksiteRaidPolicy.WithdrawSquad(4,2,0),"a half-strength reading at elapsed 0 is not a casualty report");
Check(!BlacksiteRaidPolicy.WithdrawSquad(4,2,BlacksiteRaidPolicy.WithdrawSquadArmSeconds-.01f),"the casualty term is still unarmed one frame short of a squad sample");
Check(BlacksiteRaidPolicy.WithdrawSquad(4,2,BlacksiteRaidPolicy.WithdrawSquadArmSeconds),"one full squad sample arms the casualty term");
Check(BlacksiteRaidPolicy.WithdrawSquadArmSeconds==BlacksiteObjectivePolicy.SquadMoveSampleSeconds,"the arm is the squad's own motion sample, not a new number");
Check(BlacksiteRaidPolicy.WithdrawSquad(4,4,480,false)&&!BlacksiteRaidPolicy.WithdrawSquad(4,4,480,true),"even the 480 s deadline waits for the squad to finish deploying");
Check(!BlacksiteRaidPolicy.WithdrawSquad(2,1,100),"a squad observed at two men never meets the four-raider casualty term");
Check(!BlacksiteRaidPolicy.WithdrawSquad(2,2,0,true)&&!BlacksiteRaidPolicy.WithdrawSquad(2,2,0,false),"2 of 6 registered mid-deployment commits no withdrawal either way");
Check(BlacksiteRaidPolicy.WithdrawSquad(4,2,120,false),"the same squad at full observed strength withdraws on genuine casualties");
// #1072 rework A1: four raiders and two rifle guards deploy, the backup rule calls BOTH guards in,
// the guards return to post, one raider dies. The peak the withdrawal rule measures is counted by
// deployment DUTY, which is a pure function of the member index, so the call-in - which flips
// IsShipGuard false for its duration (BlacksiteSoldierAI.cs:567) - can never raise it.
bool[] guardCalledIn={false,false,false,false,true,true};
int peakByShipGuard=Enumerable.Range(0,6).Count(i=>!(BlacksiteDeploymentPolicy.Duty(i,6)==BlacksiteDeploymentDuty.ShipGuard && !guardCalledIn[i]));
int peakByDuty=Enumerable.Range(0,6).Count(i=>BlacksiteDeploymentPolicy.Duty(i,6)!=BlacksiteDeploymentDuty.ShipGuard);
Check(peakByShipGuard==6,"the IsShipGuard predicate counts both called-in guards as raiders - the defect");
Check(peakByDuty==4,"deployment duty counts four raiders whatever the backup rule has dispatched");
Check(peakByDuty==6-BlacksiteDeploymentPolicy.GuardCount(6),"a fully deployed squad's observed peak reproduces the baseline planned denominator exactly");
Check(BlacksiteRaidPolicy.WithdrawSquad(peakByShipGuard,3,120,false),"a latched six-man peak withdraws on a SINGLE casualty");
Check(!BlacksiteRaidPolicy.WithdrawSquad(peakByDuty,3,120,false),"after the guards return, one raider down out of four does not withdraw");
Check(BlacksiteRaidPolicy.WithdrawSquad(peakByDuty,2,120,false),"two of four still withdraws, exactly as the baseline rule did");
// #874 N4 (decision 1): the casualty withdrawal waits while a raider inside is making progress on
// the primary. Round 1 of 2026-09-23: fit=1/4 at elapsed 39 s, the lone survivor inside with the
// Payload reserved, committed on the tick the backup hold ended (log 6212).
Check(BlacksiteRaidPolicy.WithdrawSquad(4,1,39,false)&&BlacksiteRaidPolicy.DeferWithdrawalForObjective(39,true,true,false),"round 1: the casualty rule holds and the survivor working the cart inside defers it");
Check(!BlacksiteRaidPolicy.DeferWithdrawalForObjective(39,true,false,false),"a holder still outside is not progressing inside, so the withdrawal commits");
Check(!BlacksiteRaidPolicy.DeferWithdrawalForObjective(39,true,true,true),"a holder that is leaving no longer defers the withdrawal");
Check(!BlacksiteRaidPolicy.DeferWithdrawalForObjective(39,false,true,false),"a raider that gave the objective up (second stall, fallback, death) defers nothing");
Check(BlacksiteRaidPolicy.DeferWithdrawalForObjective(BlacksiteRaidPolicy.RaidDeadlineSeconds-.01f,true,true,false),"the deferral lasts right up to the raid deadline");
Check(!BlacksiteRaidPolicy.DeferWithdrawalForObjective(BlacksiteRaidPolicy.RaidDeadlineSeconds,true,true,false)&&BlacksiteRaidPolicy.WithdrawSquad(4,4,BlacksiteRaidPolicy.RaidDeadlineSeconds),"the hard deadline withdraws even while the holder is progressing");
Check(BlacksiteRaidPolicy.WithdrawMember(1,false,false),"critically wounded raider withdraws");
Check(BlacksiteRaidPolicy.WithdrawMember(4,true,false),"out-of-ammunition raider withdraws");
Check(!BlacksiteRaidPolicy.WithdrawMember(1,true,true),"ship guard retains exterior security duty");
Check(!BlacksiteRaidPolicy.RegroupOutnumbered(2,4,true),"two threats do not scatter a four-member group");
Check(BlacksiteRaidPolicy.RegroupOutnumbered(2,1,true),"isolated raider breaks contact with multiple enemies");
Check(!BlacksiteRaidPolicy.RegroupOutnumbered(3,1,false),"unseen threats cannot trigger omniscient retreat");
// #874 Q10 (Lawson, 2026-09-24, decision 3): a raid with a contract objective never takes
// substitute work - no apparatus, however available - and a raid without one takes an eligible
// apparatus every time. The seeded one-in-four coin (PreferApparatus) is deleted.
foreach(var contract in Enum.GetValues<MoonContractType>())
foreach(bool escort in new[]{false,true})
{
    var mode=BlacksiteContractModes.Mode(contract);
    bool primary=BlacksiteContractModes.HasPrimaryObjective(mode,escort);
    bool expectedPrimary=contract==MoonContractType.Payload||contract==MoonContractType.ShadowRaid||(contract==MoonContractType.Whistleblower&&escort);
    Check(primary==expectedPrimary,$"primary objective for {contract} (escort={escort})");
    Check(BlacksiteContractModes.Fallback(primary,true)==(expectedPrimary?BlacksiteFallbackMission.None:BlacksiteFallbackMission.Apparatus),$"{contract} (escort={escort}) with an eligible apparatus: {(expectedPrimary?"never registers it":"registers it")}");
    Check(BlacksiteContractModes.Fallback(primary,false)==(expectedPrimary?BlacksiteFallbackMission.None:BlacksiteFallbackMission.Salvage),$"{contract} (escort={escort}) without an apparatus: {(expectedPrimary?"no substitute work":"salvage")}");
}
// #941 S11 U3: the contract mode table is the single source for scheduling eligibility and for the
// Discover() adapter. This block replaces the "CanSchedule is true for every contract" loop, which
// pinned the System.Enum.IsDefined gate that let Containment Breach and contract=None raid.
var expectedModes=new Dictionary<MoonContractType,BlacksiteContractMode>
{
 // #1075: no contract is the Salvage round, and it runs the bounded fallback raid.
 [MoonContractType.None]=BlacksiteContractMode.Default,
 [MoonContractType.ContainmentBreach]=BlacksiteContractMode.Excluded,
 [MoonContractType.Payload]=BlacksiteContractMode.PayloadCart,
 [MoonContractType.ShadowRaid]=BlacksiteContractMode.HardDrive,
 [MoonContractType.Whistleblower]=BlacksiteContractMode.WitnessEscort,
 [MoonContractType.BlackoutAudit]=BlacksiteContractMode.Default,
 [MoonContractType.Survey]=BlacksiteContractMode.Default,
 [MoonContractType.Defuse]=BlacksiteContractMode.Default,
 [MoonContractType.PestControl]=BlacksiteContractMode.Default,
 [MoonContractType.WasteDisposal]=BlacksiteContractMode.Default,
 [MoonContractType.LguDataRetrieval]=BlacksiteContractMode.Default,
 [MoonContractType.LguExtermination]=BlacksiteContractMode.Default,
 [MoonContractType.LguExtraction]=BlacksiteContractMode.Default,
 [MoonContractType.LguExorcism]=BlacksiteContractMode.Default,
 [MoonContractType.LguDefusal]=BlacksiteContractMode.Default
};
// A contract added to MoonContractType without a decided mode fails here, not in a live raid.
Check(expectedModes.Count==Enum.GetValues<MoonContractType>().Length,"every MoonContractType value has an explicit contract mode");
foreach(var contract in Enum.GetValues<MoonContractType>())
{
 Check(expectedModes.ContainsKey(contract),$"contract mode decided for {contract}");
 var mode=BlacksiteContractModes.Mode(contract);
 Check(mode==expectedModes[contract],$"contract mode table for {contract}");
 Check(BlacksiteRetrievalRules.IsContractEligible(contract)==(mode!=BlacksiteContractMode.Excluded),$"eligibility is the mode table for {contract}");
 Check(BlacksiteRetrievalRules.CanSchedule(contract,true,true)==(mode!=BlacksiteContractMode.Excluded),$"scheduling is the mode table for {contract}");
 // #1075: the readiness half. A resolved reading schedules exactly on the mode table; an
 // unresolved one additionally refuses None, because there None means "not told yet".
 Check(BlacksiteRetrievalRules.IsContractReadyToSchedule(contract,true)==(mode!=BlacksiteContractMode.Excluded),$"a resolved contract schedules on the mode table for {contract}");
 Check(BlacksiteRetrievalRules.IsContractReadyToSchedule(contract,false)==(mode!=BlacksiteContractMode.Excluded && contract!=MoonContractType.None),$"resolution only ever gates None, not {contract}");
 Check(!BlacksiteRetrievalRules.CanSchedule(contract,false,true),"moon eligibility still required");
 Check(!BlacksiteRetrievalRules.CanSchedule(contract,true,false),"disabled escalation never rolls");
 Check(!BlacksiteRetrievalRules.CreatesEventHardDrive(contract),"no fake fallback drive");
}
Check(!BlacksiteRetrievalRules.CanSchedule(MoonContractType.ContainmentBreach,true,true),"Containment Breach never schedules Blacksite (#941 S11 U3)");
// #1075 reverses the S11 U3 exclusion of "no contract": a salvage round is a round, and the squad
// raids it under the bounded fallback. The exclusion is replaced by a readiness requirement, so
// the None that means "this peer has not been told yet" still schedules nothing.
Check(BlacksiteRetrievalRules.CanSchedule(MoonContractType.None,true,true),"a no-contract salvage round is eligible for Blacksite (#1075)");
Check(BlacksiteContractModes.Mode(MoonContractType.None)==BlacksiteContractMode.Default,"no contract runs the bounded fallback salvage raid (#1075)");
Check(BlacksiteRetrievalRules.IsContractReadyToSchedule(MoonContractType.None,true),"a resolved no-contract round schedules Blacksite (#1075)");
Check(!BlacksiteRetrievalRules.IsContractReadyToSchedule(MoonContractType.None,false),"an unresolved contract reading never schedules Blacksite (#1075)");
Check(!BlacksiteRetrievalRules.IsContractReadyToSchedule(MoonContractType.ContainmentBreach,true),"Containment Breach stays excluded however resolved (#1075)");
Check(!BlacksiteRetrievalRules.IsContractReadyToSchedule((MoonContractType)99,true),"an undefined contract value stays excluded however resolved (#1075)");
// An undefined value off the wire fails closed rather than raiding.
Check(BlacksiteContractModes.Mode((MoonContractType)99)==BlacksiteContractMode.Excluded,"an undefined contract value is excluded");
Check(!BlacksiteRetrievalRules.CanSchedule((MoonContractType)99,true,true),"an undefined contract value never schedules Blacksite");
// #1305 C1 (D6): the cart always spawns, so a Payload raid only ever waits for it, and only for Payload.
Check(BlacksiteRetrievalRules.WaitsForPayloadCart(MoonContractType.Payload,false),"#1305 C1 D6: a Payload raid waits while the cart has not network-spawned");
Check(!BlacksiteRetrievalRules.WaitsForPayloadCart(MoonContractType.Payload,true),"#1305 C1 D6: a spawned cart schedules the raid");
foreach(var contract in new[]{MoonContractType.Whistleblower,MoonContractType.ShadowRaid,MoonContractType.None,MoonContractType.Survey})
    foreach(bool cartSpawned in new[]{false,true})
        Check(!BlacksiteRetrievalRules.WaitsForPayloadCart(contract,cartSpawned),$"#1305 C1 D6: the wait is Payload-only ({contract}, cartSpawned={cartSpawned})");
// Payload keeps the cart, Shadow Raid keeps the drive, everything else shares the bounded fallback.
Check(BlacksiteContractModes.Mode(MoonContractType.Payload)==BlacksiteContractMode.PayloadCart,"Payload is the cart mode");
Check(BlacksiteContractModes.Mode(MoonContractType.ShadowRaid)==BlacksiteContractMode.HardDrive,"Shadow Raid is the drive mode");
Check(BlacksiteContractModes.Mode(MoonContractType.Whistleblower)==BlacksiteContractMode.WitnessEscort,"Whistleblower is the escort seam");
Check(new[]{MoonContractType.Survey,MoonContractType.Defuse,MoonContractType.BlackoutAudit,MoonContractType.PestControl,MoonContractType.WasteDisposal}.All(c=>BlacksiteContractModes.Mode(c)==BlacksiteContractMode.Default),"the demoted and unadapted contracts run the default raid");
Check(Enum.GetValues<MoonContractType>().Where(c=>c.ToString().StartsWith("Lgu")).All(c=>BlacksiteContractModes.Mode(c)==BlacksiteContractMode.Default),"every Lgu contract runs the default raid");
Check(BlacksiteRetrievalRules.UsesEmbeddedHardDrive(MoonContractType.ShadowRaid),"only Shadow Raid carries an embedded drive");
Check(Enum.GetValues<MoonContractType>().Count(c=>BlacksiteRetrievalRules.UsesEmbeddedHardDrive(c))==1,"no other contract claims the embedded drive");
// ---- #874 S5.3 (RC2/RC3): the cabin, measured. ----
// A 2.5 m square cabin with its door on +x, the shape the run's refusal positions describe
// (x -9.7 to -13.3, z 74.1 to 75.1 across the cabin mouth) and the size the elevator findings give.
var cabinBounds=new UnityEngine.Bounds(new UnityEngine.Vector3(0f,1.25f,0f),new UnityEngine.Vector3(2.5f,2.5f,2.5f));
var cabin=BlacksiteElevatorGeometry.Build(cabinBounds,UnityEngine.Vector3.right,UnityEngine.Vector3.forward,new UnityEngine.Vector3(4f,0f,0f));
Check(cabin.HasValue,"a cabin with bounds and a door anchor measures");
Check(Math.Abs(cabin.DoorNormal.x-1f)<1e-4 && Math.Abs(cabin.DoorNormal.z)<1e-4,"the door normal is the cabin face the bottom door anchor lies beyond");
Check(Math.Abs(cabin.DoorNormal.y)<1e-6,"the door normal is horizontal");
Check(Math.Abs(UnityEngine.Vector3.Dot(cabin.DoorNormal,cabin.DoorTangent))<1e-5,"the door tangent is across the door face");
Check(Math.Abs(cabin.HalfDepth-1.25f)<1e-4 && Math.Abs(cabin.HalfWidth-1.25f)<1e-4,"cabin half-extents are the box's support along each door axis");
// ---- #874 S9.1 (RC-E1): the cabin-shaped test, and the shaft that fails it. ----
Check(Math.Abs(BlacksiteElevatorGeometry.MaxCabinHeightMetres-BlacksiteWorldLadderColumn.BodyColumnMetres*2f)<1e-6,
    "the cabin-height guard is two body columns, not a number of its own");
Check(Math.Abs(BlacksiteElevatorGeometry.MaxCabinHeightMetres-3.92f)<1e-5,
    "two 1.96 m body columns is 3.92 m of generous headroom for a car a member can stand in");
Check(Math.Abs(cabin.CabinHeight-2.5f)<1e-4,"the measured cabin height is the bounds' own y extent");
Check(cabin.BoundsAreCabinShaped,"a 2.5 m cabin is believed to be a cabin");
// The run's own shaft: cabinBounds=(-12.16, -220.20, 72.44)-(-10.13, -177.61, 74.24), 42.59 m tall
// against a 37.39 m travel, expressed here as an extent so no map coordinate enters the fixture.
var cabinShaftBounds=new UnityEngine.Bounds(new UnityEngine.Vector3(0f,0f,0f),new UnityEngine.Vector3(2.5f,42.59f,2.5f));
var cabinShaft=BlacksiteElevatorGeometry.Build(cabinShaftBounds,UnityEngine.Vector3.right,UnityEngine.Vector3.forward,new UnityEngine.Vector3(4f,0f,0f));
Check(cabinShaft.HasValue,"the horizontal derivation still succeeds on a shaft: only y is in question");
Check(Math.Abs(cabinShaft.CabinHeight-42.59f)<1e-4,"the shaft measures 42.59 m tall");
Check(!cabinShaft.BoundsAreCabinShaped,"a 42.59 m column is refused as a cabin (10.9x the guard)");
Check(Math.Abs(cabinShaft.HalfDepth-cabin.HalfDepth)<1e-4 && Math.Abs(cabinShaft.HalfWidth-cabin.HalfWidth)<1e-4,
    "refusing the bounds' HEIGHT changes nothing horizontal: the run's door corridor reproduces either way");
Check(Math.Abs(BlacksiteElevatorGeometry.SlotInset-0.42f)<1e-5,"the corridor inset is the 0.32 m sweep radius plus the 0.10 m profile reach margin");
Check(Math.Abs(BlacksiteElevatorGeometry.SlotSeparation-0.9f)<1e-5,"a body diameter is two agent radii");
Check(Math.Abs(BlacksiteElevatorGeometry.StagingDistance-BlacksiteElevatorGeometry.BoardCommitDistance)<1e-5
    && Math.Abs(BlacksiteElevatorGeometry.StagingDistance-2.4f)<1e-5,
    "#1157: the staging point is the board commit distance, 2.4 m, back from the door face, so a member stands where the link starts");
Check(BlacksiteElevatorGeometry.StagingDistance-BlacksiteElevatorGeometry.LandingStandoff>=BlacksiteElevatorGeometry.SlotSeparation,
    "a staged member still stands a whole body clear of the landing point the car's riders exit onto");
// The landings are outside the bounds on the door normal, on both floors, and the staging point is
// further out again. Never the car's own parking point in the shaft (RC3).
foreach(float floorY in new[]{-182.19f,-219.35f})
{
    var landing=cabin.LandingPosition(floorY);
    var staging=cabin.StagingPosition(floorY);
    Check(cabin.DepthOf(landing)>cabin.HalfDepth,"the landing is outside the cabin bounds on the door normal");
    Check(Math.Abs(cabin.DepthOf(landing)-(cabin.HalfDepth+BlacksiteElevatorGeometry.LandingStandoff))<1e-4,"the landing stands one agent radius plus the settle slack off the door face");
    Check(Math.Abs(cabin.LateralOf(landing))<1e-4 && Math.Abs(cabin.LateralOf(staging))<1e-4,"the landing and staging points are centred on the door face");
    Check(Math.Abs(cabin.DepthOf(staging)-(cabin.HalfDepth+BlacksiteElevatorGeometry.StagingDistance))<1e-4,"the staging point is StagingDistance back from the door face");
    Check(cabin.DepthOf(staging)-cabin.DepthOf(cabin.DoorwayWaypoint(floorY))>=BlacksiteElevatorGeometry.BoardCommitDistance-1e-4,"a staged member stands at the commit boundary, never inside it");
    // #1157: the 2 m NavMesh sample the adapter spends on the staging point may correct it WITHIN
    // the landing corridor and never past it. Round 4's own answer - the stair tile 0.9 m further
    // out than the staging point and one 0.32 m step up - goes back onto the landing plane.
    var stairTile=staging+cabin.DoorNormal*0.9f+new UnityEngine.Vector3(0f,0.34f,0f);
    var clampedTile=cabin.ClampToLanding(stairTile,floorY);
    Check(cabin.DepthOf(clampedTile)<=cabin.HalfDepth+BlacksiteElevatorGeometry.StagingDistance+1e-4
        && Math.Abs(clampedTile.y-floorY)<1e-4,
        "a sample past the staging point on a stair tile is clamped back onto the landing plane at the staging depth");
    Check(Math.Abs(cabin.LateralOf(cabin.ClampToLanding(staging+cabin.DoorTangent*3f,floorY)))
            <=cabin.HalfWidth-BlacksiteElevatorGeometry.SlotInset+1e-4,
        "a sample dragged off the side of the door corridor is clamped back into the door's own clear width");
    Check(cabin.DepthOf(cabin.ClampToLanding(cabin.DoorwayWaypoint(floorY),floorY))
            >=cabin.HalfDepth+BlacksiteElevatorGeometry.LandingStandoff-1e-4,
        "a sample pulled inside the door face is clamped back out to the landing point");
    var withinCorridor=staging+cabin.DoorTangent*0.4f-cabin.DoorNormal*0.3f;
    Check(UnityEngine.Vector3.Distance(cabin.ClampToLanding(withinCorridor,floorY),withinCorridor)<1e-4,
        "a sample already inside the landing corridor is believed exactly as it stands");
    Check(Math.Abs(landing.y-floorY)<1e-4 && Math.Abs(staging.y-floorY)<1e-4,"both floors use the same measured door face at their own height");
}
// The door side is a cabin-local axis, so the top floor - which vanilla ships no
// elevatorTopPointDoor for - resolves to the same face as the bottom.
foreach(var (anchor,expected) in new[]{
    (new UnityEngine.Vector3(4f,0f,0f),new UnityEngine.Vector3(1f,0f,0f)),
    (new UnityEngine.Vector3(-4f,0f,0f),new UnityEngine.Vector3(-1f,0f,0f)),
    (new UnityEngine.Vector3(0f,0f,4f),new UnityEngine.Vector3(0f,0f,1f)),
    (new UnityEngine.Vector3(0f,-9f,-4f),new UnityEngine.Vector3(0f,0f,-1f))})
{
    var sided=BlacksiteElevatorGeometry.Build(cabinBounds,UnityEngine.Vector3.right,UnityEngine.Vector3.forward,anchor);
    Check(UnityEngine.Vector3.Distance(sided.DoorNormal,expected)<1e-4,$"the door face follows the door anchor to {expected}");
    Check(sided.DepthOf(sided.LandingPosition(0f))>sided.HalfDepth,"the landing follows the door face");
}
// The measurement holds for cabins of other sizes: the landing is outside the door face, the
// staging point further out, and a body on the landing point is in the door corridor.
for(float width=1.0f;width<=5.01f;width+=.25f)for(float depth=1.0f;depth<=5.01f;depth+=.25f)
{
    var box=new UnityEngine.Bounds(new UnityEngine.Vector3(3f,1.25f,-7f),new UnityEngine.Vector3(depth,2.5f,width));
    var swept=BlacksiteElevatorGeometry.Build(box,UnityEngine.Vector3.right,UnityEngine.Vector3.forward,new UnityEngine.Vector3(20f,0f,-7f));
    Check(swept.DepthOf(swept.LandingPosition(0f))>swept.HalfDepth,$"a {depth:0.00} x {width:0.00} m cabin's landing is outside its door face");
    var sweptNext=swept.BoardingTarget(swept.LandingPosition(0f),new UnityEngine.Vector3(3f,0f,-7f),0f);
    Check(Math.Abs(swept.LateralOf(sweptNext))<1e-4,$"from a {depth:0.00} x {width:0.00} m cabin's landing the next point is on the door's centreline");
    Check(swept.DepthOf(swept.StagingPosition(0f))>swept.DepthOf(swept.LandingPosition(0f)),"the staging point is always further out than the landing");
}

// #874 S5.1: the world-ladder column. The ladder's queue still orders the members waiting at the
// foot and still evicts a head that cannot reach the mount; the column decides how many of them
// may be on the rungs at once, and which of them may back down.
var ladderColumn=new BlacksiteWorldLadderColumn();
Check(BlacksiteWorldLadderColumn.HeadwayMetres==2.4f,"the column headway is the 1.96m body column plus 0.44m of clearance");
Check(ladderColumn.MaxOccupants==1,"a column with no measured span is single occupancy");
ladderColumn.SetSpan(7.86f,16.37f);
Check(ladderColumn.Rise>8.50f&&ladderColumn.Rise<8.52f,"the 2026-09-09 Offense ladder rises 8.51m");
Check(ladderColumn.MaxOccupants==3,"an 8.51m column carries floor(8.51/2.40)=3 bodies");
var shortLadder=new BlacksiteWorldLadderColumn(); shortLadder.SetSpan(0f,2.5f);
Check(shortLadder.MaxOccupants==1,"a 2.5m interior ladder stays single occupancy rather than shrinking the headway");
var shaft=new BlacksiteWorldLadderColumn(); shaft.SetSpan(0f,40f);
Check(shaft.MaxOccupants==BlacksiteWorldLadderColumn.OccupantCeiling,"a tall shaft is capped at the raider count");
Check(ladderColumn.TryAdmit(1,true,7.86f,0f,out _),"the first climber mounts an empty column");
Check(!ladderColumn.TryAdmit(2,true,7.86f,0f,out var tooClose)&&tooClose.Contains("2.40m is required"),"a second climber at the mount is refused by headway: "+tooClose);
ladderColumn.Report(1,7.86f+2.4f,0f);
Check(ladderColumn.TryAdmit(2,true,7.86f,0f,out _),"a climber one headway up admits the next");
Check(!ladderColumn.TryAdmit(3,false,16.37f,0f,out var opposed)&&opposed.Contains("up"),"opposing directions never share a column: "+opposed);
ladderColumn.Report(1,7.86f+4.8f,0f); ladderColumn.Report(2,7.86f+2.4f,0f);
Check(ladderColumn.TryAdmit(3,true,7.86f,0f,out _),"the third climber mounts at two headways");
Check(!ladderColumn.TryAdmit(4,true,7.86f,0f,out var noSpan)&&noSpan.Contains("column full"),"a fourth body waits: three spans, three bodies: "+noSpan);
Check(ladderColumn.TryLeadAhead(2,true,7.86f+2.4f,out ulong ahead,out float toLead)&&ahead==1UL&&toLead>2.39f&&toLead<2.41f,"headwayToLead reports the nearest body ahead");
Check(ladderColumn.CanRetreat(3)&&!ladderColumn.CanRetreat(2)&&!ladderColumn.CanRetreat(1),"only the lowest occupant of an ascending stack may back down");
ladderColumn.Release(3);
Check(ladderColumn.CanRetreat(2)&&!ladderColumn.CanRetreat(1),"the stack unwinds bottom-first as it empties");
Check(!ladderColumn.IsOccupant(3)&&ladderColumn.Occupants==2,"a released climber leaves no occupant");
ladderColumn.Report(1,16.37f,0f);
Check(ladderColumn.Occupants==2&&ladderColumn.SpanOccupants==1,"a body at the top of the rise is on the dismount, not on a span");
Check(ladderColumn.TryAdmit(5,true,7.86f,3f,out _)&&ladderColumn.Occupants==1,"a climber that stops reporting is forgotten on the queue's own stale schedule");
// The per-step body test: admission spaces bodies at the headway, but a follower closing on a
// stalled climber is governed by this body column.
Check(BlacksiteWorldLadderColumn.BodyColumnMetres==1.96f,"the body column is the 1.96m capsule from BlacksitePhysicalStep");
// #1016 S2 (G7): the doorway lane and the entrance column must keep answering "how far behind is
// the next man" the same way. BlacksiteEntranceColumn.HeadwaySeconds:88 is DEFINED as the passage
// queue's, and the lane's table has to be the same number or the two drift apart.
Check(BlacksiteResourceLeasePolicy.HeadwaySeconds(BlacksiteResourceKind.Doorway)==BlacksiteEntranceColumn.HeadwaySeconds,
    "#1016 S2: the Doorway lane and the entrance column share one headway");
Check(BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.RouteDoorway)==BlacksiteEntranceColumn.ColumnCeiling,
    "#1016 S2: a route column still carries BlacksiteEntranceColumn.ColumnCeiling bodies in order");
// #1016 S2 decision 5: the ladder COLUMN is not a facade. Its occupancy stays its own, so the
// lane's one head and the column's bodies are deliberately different numbers and must stay so.
// (#1293 R4: no lane carries a wait bound or a held ceiling; that rule is
// BlacksiteJobLifecycleRegression's, over every kind, and so is the car's command lease.)
Check(BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.WorldLadder)==1
    &&BlacksiteWorldLadderColumn.OccupantCeiling==4,
    "#1016 S2: the ladder lane admits one head while the column still carries up to four bodies");
var spacing=new BlacksiteWorldLadderColumn(); spacing.SetSpan(0f,8.51f);
Check(spacing.TryAdmit(1,true,0f,0f,out _),"a climber on the spacing column");
spacing.Report(1,4f,0f);
Check(spacing.SpaceFree(2,2.04f)&&!spacing.SpaceFree(2,2.05f),"a follower stops exactly at the body column");
Check(spacing.SpaceFree(1,4f),"a climber is never refused by its own body");
Check(spacing.SpaceFree(9,0f),"a member the column does not own is unconstrained");
var descending=new BlacksiteWorldLadderColumn(); descending.SetSpan(7.86f,16.37f);
Check(descending.TryAdmit(1,false,16.37f,0f,out _),"the first descender mounts at the top");
Check(!descending.TryAdmit(2,false,16.37f,0f,out _),"the descent rule is the ascent rule sign-flipped");
descending.Report(1,16.37f-2.4f,0f);
Check(descending.TryAdmit(2,false,16.37f,0f,out _),"a descender one headway down admits the next");
Check(!descending.TryAdmit(3,true,7.86f,0f,out _),"an ascent never joins a descending column");
Check(descending.CanRetreat(2)&&!descending.CanRetreat(1),"a descending stack unwinds from its own mount end first");
// #874 S5.4 (#873) failing reproduction: the entrance queue positions as BlacksiteSquadDirector
// .BuildInteractionQueuePosition builds them today, transcribed exactly (line 1054 of the file at
// 521485a). Positions are expressed in the entrance's own frame: +back is metres behind the
// approach point along the approach direction, +side is metres to the left of it.
(float back, float side) LegacyQueueSlot(int memberIndex, int queueIndex)
{
    float sign = ((memberIndex + queueIndex) & 1) == 0 ? 1f : -1f;
    return (1.5f + queueIndex * 0.85f, sign * (1.15f + queueIndex * 0.35f));
}
float LegacyGap((float back, float side) a, (float back, float side) b)
    => MathF.Sqrt((a.back - b.back) * (a.back - b.back) + (a.side - b.side) * (a.side - b.side));
// Only two queue depths exist today: queueIndex is 1 (preferred operator deferral) or 2 (the
// reservation is occupied). Four raiders arriving 2.65s apart need four distinct standing places.
// The reproduction: the fan violated all three of the bounds asserted below it. Kept as the
// contrast the column replaced, never as a contract.
Check(LegacyGap(LegacyQueueSlot(0, 2), LegacyQueueSlot(2, 2)) == 0f,
    "reproduction: the fan gave members 0 and 2 the same waiting place");
Check(LegacyGap(LegacyQueueSlot(0, 2), LegacyQueueSlot(0, 1)) > 3.4f,
    "reproduction: advancing one place in the fan crossed the doorway mouth");
Check(MathF.Abs(LegacyQueueSlot(0, 2).back - LegacyQueueSlot(0, 1).back) < BlacksiteArrivalPolicy.MinDestinationChange,
    "reproduction: the fan's along-column advance was below S4.2's re-issue threshold");

// The column that replaced it. Places are metres back along the approach direction, with no
// lateral term: S4.3's crowd claim owns lateral separation for anyone sharing a place.
Check(BlacksiteEntranceColumn.BackMetres(0) == 0f, "the member being served stands on the approach point");
for (int place = 1; place < BlacksiteEntranceColumn.ColumnCeiling; place++)
{
    float step = BlacksiteEntranceColumn.BackMetres(place) - BlacksiteEntranceColumn.BackMetres(place - 1);
    Check(MathF.Abs(step - BlacksiteEntranceColumn.SpacingMetres) < 0.001f,
        $"entrance queue place {place} is one column spacing behind place {place - 1}");
    Check(step > BlacksiteArrivalPolicy.MinDestinationChange,
        $"advancing to place {place - 1} moves the issued point past S4.2's MinDestinationChange");
    Check(step >= 2f * BlacksiteArrivalPolicy.AgentRadius,
        $"two members at places {place - 1} and {place} clear each other's bodies");
}
Check(BlacksiteEntranceColumn.BackMetres(9) == BlacksiteEntranceColumn.BackMetres(BlacksiteEntranceColumn.ColumnCeiling - 1),
    "a fifth waiter shares the last place rather than being sent further and further away");
// Two neighbours that both settle toward each other end exactly one body diameter apart, which is
// the separation S4.3 already guarantees for a shared destination.
float settled = BlacksiteEntranceColumn.SpacingMetres
    - 2f * (BlacksiteEntranceColumn.QueueStopMetres + BlacksiteArrivalPolicy.SettleSlack);
Check(MathF.Abs(settled - 2f * BlacksiteArrivalPolicy.AgentRadius) < 0.001f,
    $"the queue stop distance is the exact bound that keeps two settled neighbours one body diameter apart (actual {settled:0.00}m)");
Check(BlacksiteEntranceColumn.QueueStopMetres > 0.15f,
    "the queue stop distance survives BlacksiteApproachProfile's 0.15m floor unchanged");

// Waiting order: first asked, first served, and the member holding the threshold leads.
var column = new BlacksiteEntranceColumn();
Check(column.Place(10UL, 0f) == 0 && column.Place(11UL, 0f) == 1 && column.Place(12UL, 0f) == 2,
    "the waiting order is first-asked-first-served");
Check(column.Place(11UL, 0.5f) == 1, "a member keeps its place across the frames it walks to it");
column.Serve(12UL, 0.5f);
Check(column.Place(12UL, 0.5f) == 0 && column.Place(10UL, 0.5f) == 1 && column.Place(11UL, 0.5f) == 2,
    "the member holding the reservation leads the column it is about to walk through");
column.Leave(10UL);
Check(column.Place(11UL, 0.5f) == 1 && !column.IsWaiting(10UL),
    "everyone behind a member that leaves moves up one place, in order");
Check(column.Place(13UL, 3f) == 0 && !column.IsWaiting(11UL) && column.Size == 1,
    "a member that stops asking for one reservation lifetime drops out of the order");

// The cleared-group measurement behind [UAT][Entrance] event=cleared. #1219 B4: columnSize is the
// distinct members that cleared in one direction in the column.
var cleared = new BlacksiteEntranceColumn();
cleared.NoteCleared(100f, 1UL, false, out float spread0, out int size0);
Check(spread0 == 0f && size0 == 1, "the first member of a column clears at spread 0");
cleared.NoteCleared(102f, 2UL, false, out float spread1, out int size1);
cleared.NoteCleared(104f, 3UL, false, out float spread2, out int size2);
cleared.NoteCleared(106f, 4UL, false, out float spread3, out int size3);
Check(size1 == 2 && size2 == 3 && size3 == 4, "columnSize counts the distinct members of the group, not the member index");
Check(MathF.Abs(spread3 - 6f) < 0.001f && spread3 <= BlacksiteEntranceColumn.TargetSpreadSeconds,
    $"four members arriving at S5.1's 2.0s derived mount interval clear inside the 6s target (actual {spread3:0.00}s)");
Check(spread1 == 2f && spread2 == 4f, "spread is measured from the first clear of the column, not the previous one");
cleared.NoteCleared(120f, 5UL, false, out float spread4, out int size4);
Check(spread4 == 0f && size4 == 1, "a clear more than a whole target spread later starts a new column, and its count");
cleared.NoteCleared(121f, 5UL, false, out _, out int sizeAgain);
Check(sizeAgain == 1, "one member clearing twice in a column counts once (round 3's columnSize=47 was four members looping)");
cleared.NoteCleared(122f, 1UL, true, out _, out int sizeOut);
cleared.NoteCleared(123f, 2UL, false, out _, out int sizeIn);
Check(sizeOut == 1 && sizeIn == 2, "the two directions count separately: member 1 outward counts alone, member 2 joins member 5 inward");

// The service model the reservation rule was measured against. The far-side settle runs on the far
// side of the doorway and is deliberately not part of the threshold's service time.
Check(BlacksiteEntranceColumn.ThresholdServiceSeconds == 1f,
    "one member owns the threshold for Align 0.45 + TransferSettle 0.55 = 1.00s");
Check(BlacksiteEntranceColumn.FarSideSettleSeconds == 0.75f
    && BlacksiteEntranceColumn.ThresholdServiceSeconds < 2f,
    "the 0.75s far-side hold does not occupy the threshold");
foreach (float interval in new[] { 2f, 2.65f })
{
    float service = BlacksiteEntranceColumn.ThresholdServiceSeconds;
    float entranceContribution = 3f * MathF.Max(0f, service - interval);
    Check(entranceContribution == 0f,
        $"at S5.1's {interval:0.00}s mount interval the entrance adds nothing to the far-side spread");
}
Check(4f * BlacksiteEntranceColumn.ThresholdServiceSeconds <= BlacksiteEntranceColumn.TargetSpreadSeconds,
    "four members of pure threshold service fit inside the 6s target");
// #1293 R4: the 6 s target no longer answers the deleted elevator rendezvous window. It is four
// members of threshold service plus 2 s of walk-in jitter, and three of S5.1's 2.0 s mount intervals
// (BlacksiteWorldLadderColumn.HeadwayMetres 2.4 / BlacksiteLandingGearPolicy.ClimbSpeed 1.2).
Check(MathF.Abs(BlacksiteEntranceColumn.TargetSpreadSeconds - 4f * BlacksiteEntranceColumn.ThresholdServiceSeconds - 2f) < 1e-4f,
    "the 6s target leaves 2s of walk-in jitter over four members of threshold service");
Check(MathF.Abs(BlacksiteEntranceColumn.TargetSpreadSeconds
        - 3f * (BlacksiteWorldLadderColumn.HeadwayMetres / BlacksiteLandingGearPolicy.ClimbSpeed)) < 1e-4f,
    "the 6s target is exactly three of S5.1's 2.0s ladder mount intervals");
Check(BlacksiteEntranceColumn.HeadwaySeconds == BlacksitePassageQueue.HeadwaySeconds,
    "the doorway reports the ship passage's headway rather than a second number");

// #1293 R2: a doorway queue is declared progress. Nothing times the member waiting behind a live
// holder - the entrance task's queued bound is gone with its 12 s task deadline - so its place in the
// order stands for as long as it keeps asking, and it is granted once the holder lets go: crossed, or
// withdrawn by the planner's stall answer (the interrupt's ReleaseReservation is column.Leave). The
// call order is BlacksiteSquadDirector.TryAcquireInteraction's, as in the #1062 WP1 fixture below.
{
    const ulong Holder = 501UL, Tail = 502UL;
    var queueBroker = new BlacksiteResourceBroker();
    var queued = new BlacksiteEntranceColumn();
    queued.Bind(queueBroker, BlacksiteResourceKey.Doorway(4343));
    BlacksiteResourceLane queuedLane = queued.Resource;
    bool Ask(ulong member, float now)
    {
        queued.Place(member, now);
        if (queuedLane.TryGetHolder(out BlacksiteResourceLease standing) && standing.Holder != member
            && standing.ExpiresIn(now) > 0f)
            return false;
        queued.Serve(member, now);
        return queuedLane.Request(member, now, "reservation:Entrance").Admitted;
    }
    Check(Ask(Holder, 0f) && !Ask(Tail, 0f),
        "#1293 R2: the first asker holds the doorway and the second queues behind it");
    bool keptPlace = true;
    for (float t = 0.25f; t <= 60f; t += 0.25f)
    {
        Ask(Holder, t);
        keptPlace &= !Ask(Tail, t) && queued.Place(Tail, t) == 1 && queued.IsWaiting(Tail);
    }
    Check(keptPlace,
        "#1293 R2: a member queued behind a live holder keeps place 1 for 60 s of asking - no queue clock drops it from the order");
    queued.Leave(Holder);
    float releasedAt = 60.25f, grantedAt = -1f;
    for (float t = releasedAt; t <= releasedAt + BlacksiteEntranceColumn.HeadwaySeconds + 0.5f && grantedAt < 0f; t += 0.05f)
        if (Ask(Tail, t)) grantedAt = t;
    Check(grantedAt >= 0f && queuedLane.Holds(Tail),
        $"#1293 R2: the holder letting go hands the doorway to the queued member within one headway (granted at +{grantedAt - releasedAt:0.00} s)");
}

// #1062 WP1 (#1016 S2 regression): the entrance doorway lease deadlocked between its holder and the
// preferred operator. BlacksiteSquadDirector.ColumnFor binds BlacksiteResourceKey.Doorway(key) and
// LaneFor builds the same key, so for an Entrance the COLUMN and the RESERVATION are one lane
// object - which is what let the two refusal branches refuse each other:
//
//   1. the holder was turned away by the preferred-operator branch before it ever reached
//      lane.Request, so its lease was never re-asserted (expiresIn=0.00 on every later tick);
//   2. the preferred operator was turned away by the standing-holder branch, which was a pure read
//      of a holder that was expired but never swept;
//   3. the holder was never swept because column.Place -> Enrol refreshed its SeenAt on every
//      refused poll, so the 2 s stale window could not elapse.
//
// The fixture is the director's own call order as a pure function of the lane, so it fails against
// any of the three and passes only when a holder both keeps its turn and can lose it.
{
    const ulong Holder = 396UL, Preferred = 397UL;
    const int DoorwayKey = 4242;
    var brokerD = new BlacksiteResourceBroker();
    var doorway = new BlacksiteEntranceColumn();
    doorway.Bind(brokerD, BlacksiteResourceKey.Doorway(DoorwayKey));
    BlacksiteResourceLane door = doorway.Resource;
    Check(door.Key.Kind == BlacksiteResourceKind.Doorway && door.Capacity == 1,
        "#1062 WP1: an entrance column and its reservation are one capacity-one Doorway lane");

    // BlacksiteSquadDirector.TryAcquireInteraction, in its own order: Place (which sweeps and
    // enrols), the preferred-operator branch, the standing-holder branch, then Serve and Request.
    bool Acquire(ulong member, ulong preferred, float now)
    {
        doorway.Place(member, now);
        // A LIVE lease of this member's own: bare membership of the holder list would let a member
        // that stopped asking skip the preferred-operator deferral on the pass before the sweep.
        bool holdsLane = door.TryGetHolder(member, out BlacksiteResourceLease own)
            && own.ExpiresIn(now) > 0f;
        if (!holdsLane && preferred != 0UL && preferred != member) return false;
        if (!holdsLane
            && door.TryGetHolder(out BlacksiteResourceLease standing)
            && standing.Holder != member
            && standing.ExpiresIn(now) > 0f)
        {
            return false;
        }
        doorway.Serve(member, now);
        return door.Request(member, now, "reservation:Entrance").Admitted;
    }

    // The 2026-09-15 opening: the holder wins the lease while the preferred operator is still in
    // its threshold pause and cannot pre-empt.
    Check(Acquire(Holder, 0UL, 0f) && door.Holds(Holder),
        "#1062 WP1: the first asker takes the doorway while nobody is preferred");

    // From here the preferred operator is somebody else and BOTH keep asking, every think.
    float stale = BlacksiteResourceLeasePolicy.StaleSeconds;
    for (float t = 0.1f; t <= 6f; t += 0.1f)
    {
        Check(Acquire(Holder, Preferred, t),
            $"#1062 WP1: a member that already holds the doorway is never deferred to the preferred operator (t={t:0.0})");
        Check(!Acquire(Preferred, Preferred, t),
            $"#1062 WP1: and the live holder still refuses the preferred operator (t={t:0.0})");
        Check(door.TryGetHolder(out BlacksiteResourceLease live)
                && live.Holder == Holder
                && live.ExpiresIn(t) > 0f,
            $"#1062 WP1: the holder's lease is RENEWED rather than frozen at expiresIn=0.00 (t={t:0.0})");
    }

    // And it is still bounded: the holder stops asking (it crossed, failed, died or was re-tasked)
    // and the doorway frees itself inside one stale window, with the preferred operator next.
    bool granted = false;
    for (float t = 6.1f; t <= 6f + stale + 1f && !granted; t += 0.1f)
    {
        granted = Acquire(Preferred, Preferred, t);
        Check(granted || t <= 6f + stale + BlacksitePassageQueue.HeadwaySeconds + 0.11f,
            $"#1062 WP1: the abandoned lease frees inside one stale window plus a headway (t={t:0.0})");
    }
    Check(granted && door.Holds(Preferred) && !door.Holds(Holder),
        "#1062 WP1: a holder that stops asking loses the doorway and the preferred operator is granted next");
}

// #1062 WP1: the sweep half, on the lane alone. Enrol is a PLACE-stamp - it records where a member
// stands in the order - and a place-stamp is not a re-assert, so it may not move a holder's
// liveness. Only Request (Reassert) and Serve may, and both of those are reached only once the
// grant is decided. Without this a refused holder renewed its own claim from its own refused poll.
{
    var stamped = new BlacksiteResourceLane(
        BlacksiteResourceKey.Doorway(77),
        BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.Doorway),
        BlacksiteResourceLeasePolicy.HeadwaySeconds(BlacksiteResourceKind.Doorway));
    Check(stamped.Request(50UL, 0f, "held").Outcome == BlacksiteWaitOutcome.Granted,
        "#1062 WP1: the lane grants the first asker");
    Check(stamped.Enrol(50UL, 0.1f) == 0, "#1062 WP1: Enrol still answers the holder's place");
    for (float t = 0.1f; t <= BlacksiteResourceLeasePolicy.StaleSeconds + 0.5f; t += 0.1f)
    {
        stamped.Sweep(t);
        stamped.Enrol(50UL, t);
    }
    Check(!stamped.Holds(50UL),
        "#1062 WP1: a holder that only ever Enrols is swept at the stale window - a place-stamp is not a re-assert");

    var reasserted = new BlacksiteResourceLane(
        BlacksiteResourceKey.Doorway(78),
        BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.Doorway),
        BlacksiteResourceLeasePolicy.HeadwaySeconds(BlacksiteResourceKind.Doorway));
    reasserted.Request(51UL, 0f, "held");
    for (float t = 0.1f; t <= 10f; t += 0.1f)
    {
        reasserted.Sweep(t);
        reasserted.Enrol(51UL, t);
        Check(reasserted.Request(51UL, t, "held").Outcome == BlacksiteWaitOutcome.Renewed
                && reasserted.TryGetHolder(out BlacksiteResourceLease renewing)
                && renewing.ExpiresIn(t) > 0f,
            $"#1062 WP1: a holder that re-asserts keeps a live renewing lease however long it holds (t={t:0.0})");
    }

    // And a waiter IS refreshed by enrolling: a waiter's liveness is exactly "it is still asking",
    // which is what keeps a member's place while it walks to it (the pin above at :714).
    var waiting = new BlacksiteResourceLane(
        BlacksiteResourceKey.RouteDoorway(79),
        BlacksiteEntranceColumn.ColumnCeiling, 0f);
    waiting.Enrol(60UL, 0f);
    waiting.Enrol(61UL, 0f);
    for (float t = 0.1f; t <= 5f; t += 0.1f) { waiting.Sweep(t); waiting.Enrol(61UL, t); }
    Check(waiting.IsWaiting(61UL) && !waiting.IsWaiting(60UL) && waiting.Place(61UL) == 0,
        "#1062 WP1: enrolling still refreshes a WAITER, and the one that stopped asking drops out");
}

// #951 S11H U3 (c): the disconnect latch. A Harmony postfix cannot be pinned without an editor, so
// the RULE the postfix consults is pure and lives in MoonContractRunGate. Test 3's teardown:
// GameNetworkManager.Disconnect's postfix calls MoonContractState.ResetRunState() while
// NetworkManager.IsListening is still true, so the very next RoundManager.Update postfix re-rolled
// Blacksite and re-ran interior injection on the level being torn down (log 80181-80322, the
// 133.84 ms frame). IsListening alone cannot see that, because at that moment it is still true.
MoonContractRunGate.NoteRunStarted();
Check(MoonContractRunGate.ShouldRunRuntimePass(true, false),
    "a listening session with no disconnect in flight runs the contract runtime pass");
Check(!MoonContractRunGate.ShouldRunRuntimePass(false, false),
    "and the #944 S11 U6 IsListening guard is unchanged");
MoonContractRunGate.NoteDisconnect();
Check(MoonContractRunGate.Disconnecting,
    "a disconnect latches before ResetRunState runs");
Check(!MoonContractRunGate.ShouldRunRuntimePass(true, MoonContractRunGate.Disconnecting),
    "after a disconnect reset, the runtime pass is refused until StartGame, even while netcode is still listening");
MoonContractRunGate.NoteRunStarted();
Check(!MoonContractRunGate.Disconnecting && MoonContractRunGate.ShouldRunRuntimePass(true, MoonContractRunGate.Disconnecting),
    "and StartGame (or the ship being made ready to land on a client) releases it for the next round");

// #312 / #1056 / #1293 R4: the measured vanilla mineshaft footprint. The hand step starts only in
// the landing corridor, and its next point is decided by where the body stands alone: from the
// landing point it stays inside the door's clear width and reaches the ride point inside the
// footprint. A body beside the door - #1056's BottomRoomPillar2 side - is sent to the landing
// point, never along the doorway diagonal past it.
var mineBounds = new UnityEngine.Bounds(
    new UnityEngine.Vector3(-11.145f, -198.905f, 73.34f),
    new UnityEngine.Vector3(2.03f, 42.59f, 1.80f));
var mine = BlacksiteElevatorGeometry.Build(mineBounds, UnityEngine.Vector3.right,
    UnityEngine.Vector3.forward, new UnityEngine.Vector3(-12.85f, -219.58f, 73.34f));
float mineClearWidth = mine.HalfWidth - BlacksiteElevatorGeometry.SlotInset;
foreach (float floor in new[] { -182.19f, -219.58f })
{
    var ride = new UnityEngine.Vector3(mineBounds.center.x, floor, mineBounds.center.z);
    var pos = mine.LandingPosition(floor);
    bool towardRide = false;
    int frame;
    for (frame = 0; frame < 500; frame++)
    {
        var target = mine.BoardingTarget(pos, ride, floor);
        towardRide = UnityEngine.Vector3.Distance(target, ride) < .001f;
        var delta = target - pos;
        pos += delta.normalized * Math.Min(delta.magnitude, 3.6f / 50f);
        Check(Math.Abs(mine.LateralOf(pos)) <= mineClearWidth + 1e-4,
            $"the stepped stretch stays inside the door's clear width on floor {floor}");
        if (UnityEngine.Vector3.Distance(pos, ride) <= .10f) break;
    }
    Check(frame < 500 && towardRide, $"from the landing the hand step reaches the ride point on floor {floor}");
    Check(mineBounds.Contains(new UnityEngine.Vector3(pos.x, mineBounds.center.y, pos.z)),
        "the rider's feet lie inside the measured horizontal footprint");
    var justOutside = mine.DoorwayWaypoint(floor) + mine.DoorNormal * .10f;
    Check(UnityEngine.Vector3.Distance(mine.BoardingTarget(justOutside, ride, floor), ride) < .001f,
        "ten centimetres outside the cabin is inside the corridor: the next point is the ride point");
}
// #1305 G3: the car carries the squad. Capacity is the slots on the measured cabin floor, each axis
// floor(2*(half-SlotInset)/SlotSeparation)+1: the vanilla mine cabin (2.03 x 1.80) and the 2.5 m test
// cabin hold four, a 1.0 m cabin one. Slots are a body apart, inside the usable floor, back row first.
var tinyCabin = BlacksiteElevatorGeometry.Build(new UnityEngine.Bounds(new UnityEngine.Vector3(0f, .5f, 0f),
    new UnityEngine.Vector3(1f, 1f, 1f)), UnityEngine.Vector3.right, UnityEngine.Vector3.forward, new UnityEngine.Vector3(4f, 0f, 0f));
Check(mine.Capacity == 4 && cabin.Capacity == 4 && tinyCabin.Capacity == 1,
    $"#1305 G3: the vanilla mine cabin holds 4 (was {mine.Capacity}), the 2.5 m cabin 4 (was {cabin.Capacity}), a 1.0 m cabin 1 (was {tinyCabin.Capacity})");
foreach (var (car, floor) in new[] { (mine, -219.58f), (cabin, 0f) })
{
    var slots = Enumerable.Range(0, car.Capacity).Select(i => car.RideSlot(i, floor)).ToArray();
    for (int i = 0; i < slots.Length; i++)
    {
        Check(Math.Abs(slots[i].y - floor) < 1e-4
                && Math.Abs(car.DepthOf(slots[i])) <= car.HalfDepth - BlacksiteElevatorGeometry.SlotInset + 1e-4
                && Math.Abs(car.LateralOf(slots[i])) <= car.HalfWidth - BlacksiteElevatorGeometry.SlotInset + 1e-4,
            $"#1305 G3: ride slot {i} stands on the cabin floor inside its usable area: {slots[i]}");
        for (int j = i + 1; j < slots.Length; j++)
            Check(UnityEngine.Vector3.Distance(slots[i], slots[j]) >= BlacksiteElevatorGeometry.SlotSeparation - 1e-4,
                $"#1305 G3: ride slots {i} and {j} stand a body apart ({UnityEngine.Vector3.Distance(slots[i], slots[j]):0.000} m)");
    }
    Check(car.DepthOf(slots[0]) <= slots.Min(p => car.DepthOf(p)) + 1e-4,
        "#1305 G3: slot 0 is in the back row, farthest from the door");
}
Console.WriteLine("PASS #1305 G3 cabin capacity: the vanilla mine cabin and the 2.5 m cabin each hold four ride slots, pairwise a body apart on the usable floor with the back row first; a 1.0 m cabin holds one.");
{
    // F5's pose (tests/BlacksiteLandingCombatChecks ElevatorBoardingChecks CheckPillarDoorwayLine,
    // F5PoseDepth/F5PoseLateral): 2.355 m out from the cabin centre and 1.56 m across, beside the
    // door on the pillar's side.
    var ride0 = new UnityEngine.Vector3(mineBounds.center.x, 0f, mineBounds.center.z);
    var anchor0 = mine.LandingPosition(0f) - mine.DoorNormal * (mine.HalfDepth + BlacksiteElevatorGeometry.LandingStandoff);
    foreach (float side in new[] { -1f, 1f })
    {
        var beside = anchor0 + mine.DoorNormal * 2.355f + mine.DoorTangent * (1.56f * side);
        var target = mine.BoardingTarget(beside, ride0, 0f);
        Check(UnityEngine.Vector3.Distance(target, mine.LandingPosition(0f)) < .001f,
            $"#1056: a body beside the door (side {side}) is sent to the landing point, never along the doorway diagonal past the pillar");
    }
    Check(UnityEngine.Vector3.Distance(mine.BoardingTarget(mine.LandingPosition(0f) + mine.DoorTangent * (mineClearWidth + .01f), ride0, 0f),
            mine.LandingPosition(0f)) < .001f,
        "a body just outside the door's clear width is sent to the landing point, not the ride point");
    Check(UnityEngine.Vector3.Distance(mine.BoardingTarget(mine.LandingPosition(0f) + UnityEngine.Vector3.up * 2f, ride0, 0f),
            mine.DoorwayWaypoint(0f)) < .001f,
        "a body on another floor is not in the corridor: the next point is the door face, not the ride point");
}

// #874 (2026-09-23, P-HOVER): a hover ship leaves after deployment with its crate on the moon.
// Round 1 (Humidity, log 7089) held station 210 s because the crate set down hooked at the rope foot
// read as a rope occupant for ever. Only a crate ON the rope (OnCable) is the cable's; one standing on
// the moon, hooked or parked, is the ground cache.
byte parkedCrate = BlacksiteCablePhase.Unhook(BlacksiteCablePhase.Ground);
Check(parkedCrate == BlacksiteCablePhase.Parked && !BlacksiteCablePhase.OnCable(parkedCrate)
        && !BlacksiteCablePhase.AtCableFoot(parkedCrate) && !BlacksiteCablePhase.BlocksPersonnel(parkedCrate)
        && BlacksiteCablePhase.OnMoon(parkedCrate),
    "leaving unhooks the crate: parked is off the rope, blocks no body and is still the ground cache carriers load into");
foreach (byte onRope in new[] { BlacksiteCablePhase.Lowering, BlacksiteCablePhase.Raising })
{
    Check(BlacksiteCablePhase.Unhook(onRope) == onRope && BlacksiteCablePhase.Rehook(onRope) == onRope,
        $"a crate on the rope is never let go or re-hooked, motion={onRope}");
}
byte rehooked = BlacksiteCablePhase.Rehook(parkedCrate);
Check(rehooked == BlacksiteCablePhase.Ground && BlacksiteCablePhase.AtCableFoot(rehooked),
    "the recalled ship re-hooks the parked crate into the one phase the lift starts from");
Check(BlacksiteCablePhase.BlocksPersonnel(rehooked) && BlacksiteCablePhase.BlocksPersonnel(BlacksiteCablePhase.Raising)
        && !BlacksiteCablePhase.BlocksPersonnel(BlacksiteCablePhase.Aboard),
    "a boarding member is kept off the rope from the re-hook until the lifted crate is aboard, then climbs");
Check(!BlacksiteCablePhase.OwesFootprintClearance(false),
    "the lift owes the touchdown footprint nothing: a body beside the parked crate never vetoes it");
Check(BlacksiteCablePhase.Unhook(BlacksiteCablePhase.Aboard) == BlacksiteCablePhase.Aboard
        && BlacksiteCablePhase.Rehook(BlacksiteCablePhase.Aboard) == BlacksiteCablePhase.Aboard,
    "a crate aboard (retained, or never deployed) is untouched by leaving and returning");
// #874 Q4 (2026-09-24): one extraction sequence, the two landing modes of Lawson's decision 1, and
// the one climb serialiser. Round 1 of 23 September is the reproduction: cart staged t=174.47 and
// apparatus t=229.54 with the hover ship away; a 60 s delivery window that needed a grounded ship
// abandoned both (15521-15523), and the climb then ran through two serialisers (52 s for six).
BlacksiteExtractionStep Walk(BlacksiteExtractionStep from, List<BlacksiteExtractionStep> visited, in BlacksiteExtractionFacts facts)
{
    var step = from;
    for (int i = 0; i < 8; i++)
    {
        var next = BlacksiteExtractionSequence.Next(step, facts);
        if (next == step) break;
        visited.Add(next); step = next;
    }
    return step;
}
// Hover + staged cart: the staging IS the pickup request.
Check(BlacksiteObjectivePolicy.ReturnRule(6, true, 1f, true, false, false, primaryStaged: true) == BlacksiteReturnRule.PrimaryStaged,
    "hover departure row: the cart put down at the rendezvous requests the pickup that tick");
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.Raid,
        new BlacksiteExtractionFacts(false, true, false, false, true, false, false)) == BlacksiteExtractionStep.Raid,
    "hover departure row: nothing moves while no pickup is requested");
var hoverSteps = new List<BlacksiteExtractionStep>();
var away = new BlacksiteExtractionFacts(true, true, false, false, true, false, false);
var hoverStep = Walk(BlacksiteExtractionStep.Raid, hoverSteps, away);
Check(hoverStep == BlacksiteExtractionStep.ShipReturning
        && hoverSteps.SequenceEqual(new[] { BlacksiteExtractionStep.PickupRequested, BlacksiteExtractionStep.ShipReturning }),
    "hover departure row: the request recalls the away ship and waits for it - no cargo clock is running");
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.ShipReturning,
        new BlacksiteExtractionFacts(true, true, true, false, true, false, false)) == BlacksiteExtractionStep.ShipReturning,
    "hover departure row: back on station is not ready until its cable is down");
var onStation = new BlacksiteExtractionFacts(true, true, true, true, true, false, false);
hoverStep = Walk(hoverStep, hoverSteps, onStation);
Check(hoverStep == BlacksiteExtractionStep.CargoLift && !BlacksiteExtractionSequence.BoardingOpen(hoverStep),
    "hover departure row: grounded with the cable down, the ship is ready and the lift starts; nobody climbs yet");
// #1293 R2: the lift ends on the cargo, never on a clock: while anything is owed it holds.
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.CargoLift, onStation) == BlacksiteExtractionStep.CargoLift,
    "hover departure row: the cable keeps lifting while the cart is still owed - no lift budget ends the step");
hoverStep = Walk(hoverStep, hoverSteps, new BlacksiteExtractionFacts(true, true, true, true, false, false, false));
Check(hoverStep == BlacksiteExtractionStep.PersonnelClimb && BlacksiteExtractionSequence.BoardingOpen(hoverStep),
    "hover departure row: cart winched aboard, the climb opens at once");
hoverStep = Walk(hoverStep, hoverSteps, new BlacksiteExtractionFacts(true, true, false, true, false, true, false));
Check(hoverStep == BlacksiteExtractionStep.Departed
        && hoverSteps.SequenceEqual(new[] { BlacksiteExtractionStep.PickupRequested, BlacksiteExtractionStep.ShipReturning,
            BlacksiteExtractionStep.ShipReady, BlacksiteExtractionStep.CargoLift, BlacksiteExtractionStep.PersonnelClimb,
            BlacksiteExtractionStep.Departed }),
    "hover departure row: pickup at staging, return, lift, climb, departed - each step once, in order");
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.Departed, onStation) == BlacksiteExtractionStep.Departed,
    "a departed sequence is terminal");
// Six climbs through ONE serialiser: the ship's own capacity-1 FIFO admits exactly one member at a
// time, in the order they asked. There is no second token.
var climb = BlacksitePassageQueue.ShipLadder();
float clock = 0f;
var boarded = new List<ulong>();
for (int climber = 0; climber < 6; climber++)
{
    int admitted = 0; ulong head = 0UL;
    for (ulong member = 1; member <= 6; member++)
    {
        if (boarded.Contains(member)) continue;
        if (climb.Request(member, clock)) { admitted++; head = member; }
    }
    Check(admitted == 1 && climb.TryGetAdmittedHead(out ulong lane) && lane == head,
        $"hover departure row: climb {climber + 1} of 6 admits exactly one member");
    Check(head == (ulong)(climber + 1), $"hover departure row: climb {climber + 1} is the member that queued {climber + 1}");
    climb.Release(head); boarded.Add(head);
    clock += BlacksitePassageQueue.HeadwaySeconds + .01f;
}
Check(boarded.Count == 6, "hover departure row: all six climb through the one lane");
// Ground + staged cart: the ship never leaves station, the sequence never returns, and the lift
// (magnet or crate) runs with the ship where it landed.
var groundSteps = new List<BlacksiteExtractionStep>();
var groundStep = Walk(BlacksiteExtractionStep.Raid, groundSteps, new BlacksiteExtractionFacts(true, false, true, false, true, false, false));
Check(groundStep == BlacksiteExtractionStep.CargoLift && !groundSteps.Contains(BlacksiteExtractionStep.ShipReturning),
    "ground departure row: the pickup request finds the ship ready at once and lifts without leaving");
groundStep = Walk(groundStep, groundSteps, new BlacksiteExtractionFacts(true, false, true, false, false, false, false));
Check(groundStep == BlacksiteExtractionStep.PersonnelClimb && !groundSteps.Contains(BlacksiteExtractionStep.ShipReturning),
    "ground departure row: cart on the magnet, the climb opens; the ship never left");
// A hover ship that never left (the drop was still running at the request) is ready at once.
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.PickupRequested, onStation) == BlacksiteExtractionStep.ShipReady,
    "a hover ship still on station at the request skips the return");
// #1219 A1 (D2/D3) / #1233 S4: the station rule, the pickup-to-ready deadline and the departure
// verdict are pure. 2026-09-26 round 3 held a hover ship six minutes past its last rope exit; round 2
// held six soldiers under a grounded ship 250 s on a boarding rule with no progress judge.
const float grace = BlacksiteExtractionSequence.StationLeaveGraceSeconds;
Check(!BlacksiteExtractionSequence.StationLeave(grace - .1f, BlacksiteStationVeto.None),
    "#1219 station: a tenth of a second inside the grace the hover ship holds");
Check(BlacksiteExtractionSequence.StationLeave(grace, BlacksiteStationVeto.None),
    "#1219 station: at the grace, with nothing on the rope, the hover ship leaves");
Check(!BlacksiteExtractionSequence.StationLeave(-1f, BlacksiteStationVeto.None),
    "#1233 S4 station: somebody aboard (sinceOff -1) starts no grace, so the ship never leaves on hold time alone, 600 s in or ever");
foreach (var veto in new[] { BlacksiteStationVeto.MemberOnRope, BlacksiteStationVeto.PlayerOnRope,
    BlacksiteStationVeto.CargoOnCable, BlacksiteStationVeto.PlayerAboard })
    Check(!BlacksiteExtractionSequence.StationLeave(60f, veto),
        $"#1219 station: a physical veto ({BlacksiteExtractionSequence.Label(veto)}) holds past the grace");
Check(BlacksiteExtractionSequence.Label(BlacksiteStationVeto.None) == "none"
    && BlacksiteExtractionSequence.Label(BlacksiteStationVeto.MemberOnRope | BlacksiteStationVeto.PlayerOnRope) == "memberOnRope|playerOnRope",
    "#1219 station: the veto label is the [UAT] spelling");
Check(BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.ShipReturning,
        new BlacksiteExtractionFacts(true, true, false, false, true, false, true)) == BlacksiteExtractionStep.ShipReady
    && BlacksiteExtractionSequence.Next(BlacksiteExtractionStep.PickupRequested,
        new BlacksiteExtractionFacts(true, true, false, false, true, false, true)) == BlacksiteExtractionStep.ShipReady,
    "#1219 ready: an expired ShipReady wait moves the sequence on without the ship");
var sixAboard = new[] { BlacksiteBoardingFact.Boarded, BlacksiteBoardingFact.Boarded, BlacksiteBoardingFact.Boarded,
    BlacksiteBoardingFact.Boarded, BlacksiteBoardingFact.Boarded, BlacksiteBoardingFact.Boarded };
Check(BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep.CargoLift, sixAboard) == BlacksiteDepartureVerdict.Hold,
    "#1219 departure: nothing departs outside the climb");
Check(BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep.PersonnelClimb, sixAboard) == BlacksiteDepartureVerdict.AllBoarded
    && BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep.PersonnelClimb, ReadOnlySpan<BlacksiteBoardingFact>.Empty) == BlacksiteDepartureVerdict.AllBoarded,
    "#1219 departure: every living member aboard (an empty roster included) departs");
Check(Math.Abs(BlacksiteExtractionSequence.ShipLandingTimeoutSeconds - 90f) < .0001f,
    "#1219 ready: the ShipReady wait is the landing's own 90 s bound");
bool infiniteRefused = false;
try { BlacksiteWait.Open(BlacksiteWaitKind.ShipReady, 0f, float.PositiveInfinity); }
catch (ArgumentOutOfRangeException) { infiniteRefused = true; }
Check(infiniteRefused, "#1219 waits: a wait with an infinite bound is refused where it is opened");
CargoSiteRows.Run(Check);
TouchdownFrameRows.Run(Check);

Console.WriteLine($"PASS: {checks} Blacksite tier 2/3 policy checks.");
