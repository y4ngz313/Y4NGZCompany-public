using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCore.Modules;

// #1560 B1: the Field Mechanic III battery repair, the battery socket's prompt and the docked restore item leaving the
// docker's hands. Rows drive the linked TechnicianUpgradeBridge, BatteryRecovery, BatterySocketPrompt and
// RestoreItemConsumption; each host row starts the item-required second outage on a fresh controller (#1760).
static class RepairPathRows
{
    internal static void Run(Action<bool,string> check)
    {
        int Logs(string text)=>ShipSystemsBootstrap.Log.Lines.Count(line=>line.Contains(text));
        ShipSystemsController Outage(){ShipSystemsController.Server=true;var ship=new ShipSystemsController();ship.TestBeginItemRequiredOutage();return ship;}
        PlayerControllerB Crew(ulong clientId,Vector3 at,bool fieldMechanic){var crew=new PlayerControllerB{actualClientId=clientId};crew.transform.position=at;if(fieldMechanic)FieldMechanicRanks.Rank2.Add(crew);return crew;}
        TechnicianUpgradeBridge.BindAccessorForTests(typeof(FieldMechanicRanks));
        // The host's own player holds Field Mechanic III throughout; the requester's rank alone must decide on the second break.
        var host=Crew(0,Vector3.zero,true);host.IsOwner=true;host.ServerSide=true;
        GameNetworkManager.Instance.localPlayerController=host;

        var mechanic=Crew(31,Vector3.zero,true);var flashlight=new GrabbableObject{name="Flashlight",NetworkObjectId=301};
        mechanic.ItemSlots[0]=flashlight;mechanic.currentlyHeldObjectServer=flashlight;mechanic.isHoldingObject=true;
        var repaired=Outage();int sends=HostWire.Sends.Count;repaired.TestTechnicianRequest(31,mechanic);
        check(repaired.Restores==1&&repaired.RestoredBy==mechanic&&!repaired.RestoredWithApparatus&&!repaired.BatteryBroken&&mechanic.ItemSlots[0]==flashlight&&mechanic.Calls.Count==0&&HostWire.Sends.Count==sends,"[1560-B1-R1] on the second break a client with Field Mechanic III and no restore item in hand repairs at the socket, credited to that client and consuming nothing");
        var crewman=Crew(32,Vector3.zero,false);var refused=Outage();
        const string notMechanic="[LGUShipSystems] Rejected technician repair from client 32: the sender does not hold Field Mechanic III.";int notMechanicLogs=Logs(notMechanic);
        refused.TestTechnicianRequest(32,crewman);refused.TestTechnicianRequest(32,crewman);
        check(refused.Restores==0&&refused.BatteryBroken&&Logs(notMechanic)==notMechanicLogs+1,"[1560-B1-R2] on the second break a client without Field Mechanic III is refused while the host holds it, and the refusal logs once");
        var reach=Outage();reach.Socket=new(20,0,0);
        var beyond=Crew(33,new(20,0,ShipSystemsController.BatteryRecoveryReachMeters+.5f),true);var within=Crew(34,new(20,0,ShipSystemsController.BatteryRecoveryReachMeters-.1f),true);
        const string tooFar="[LGUShipSystems] Rejected technician repair from client 33: the sender is out of reach of the battery.";int tooFarLogs=Logs(tooFar);
        reach.TestTechnicianRequest(33,beyond);bool beyondRefused=reach.Restores==0&&Logs(tooFar)==tooFarLogs+1;reach.TestTechnicianRequest(34,within);
        check(beyondRefused&&reach.Restores==1&&reach.RestoredBy==within,"[1560-B1-R3] on the second break repair reaches 7 m from the socket: a mechanic just beyond is refused and one just inside repairs");

        var contract=TechnicianUpgradeBridge.FindRepairAccessor(typeof(FieldMechanicRanks));
        check(contract!=null&&contract.GetParameters().Length==1&&TechnicianUpgradeBridge.FindRepairAccessor(typeof(MismatchedFieldMechanic))==null,"[1560-B1-R4] the accessor is static bool CanRepairBatteries(PlayerControllerB) only: chosen over the host-only parameterless overload, and an int-returning one is no match");
        const string accessorKey="shipsystems.battery.technicianAccessor";int warned=ModuleDiagnostics.WarnedKeys.Count(key=>key==accessorKey);
        TechnicianUpgradeBridge.BindAccessorForTests(typeof(MismatchedFieldMechanic));
        check(!TechnicianUpgradeBridge.CanRepairBatteries(host)&&ModuleDiagnostics.WarnedKeys.Count(key=>key==accessorKey)==warned+1,"[1560-B1-R5] an Upgrades build without the per-player accessor entitles nobody and warns");
        TechnicianUpgradeBridge.BindAccessorForTests(typeof(ThrowingFieldMechanic));
        check(!TechnicianUpgradeBridge.CanRepairBatteries(host),"[1560-B1-R6] an accessor that throws counts as not entitled");
        TechnicianUpgradeBridge.BindAccessorForTests(null);
        check(!TechnicianUpgradeBridge.CanRepairBatteries(host),"[1560-B1-R7] without Y4NGZUpgrades nobody is entitled");

        var prompt=BatterySocketPrompt.Decide(true,true,false,true,BatterySocketHeldItem.Apparatus,true);
        check(prompt.Action==BatterySocketAction.Dock&&prompt.HoverTip=="Dock apparatus : Hold "&&prompt.HoldTip=="Docking apparatus"&&!prompt.UsesTechnicianRepairHold,"[1560-B1-R8] on the second break an apparatus in hand docks as the apparatus, ahead of an entitled repair");
        prompt=BatterySocketPrompt.Decide(true,true,false,true,BatterySocketHeldItem.Spare,true);
        check(prompt.Action==BatterySocketAction.Dock&&prompt.HoverTip=="Dock spare battery : Hold "&&prompt.HoldTip=="Docking spare battery"&&!prompt.UsesTechnicianRepairHold,"[1560-B1-R9] on the second break a spare battery in hand docks as the spare, ahead of an entitled repair");
        prompt=BatterySocketPrompt.Decide(true,true,false,true,BatterySocketHeldItem.None,true);
        check(prompt.Action==BatterySocketAction.TechnicianRepair&&prompt.HoverTip=="Repair battery : Hold "&&prompt.HoldTip=="Repairing battery"&&prompt.UsesTechnicianRepairHold,"[1560-B1-R11] on the second break a Field Mechanic III with nothing accepted in hand repairs on the repair hold");
        prompt=BatterySocketPrompt.Decide(true,false,false,true,BatterySocketHeldItem.None,true);
        check(!prompt.Interactable&&prompt.DisabledHoverTip=="[ Requires apparatus or spare battery in hand ]","[1560-B1-R12] with power offline but the battery intact a Field Mechanic III gets no repair");
        prompt=BatterySocketPrompt.Decide(true,true,false,true,BatterySocketHeldItem.None,false);
        check(!prompt.Interactable&&prompt.DisabledHoverTip=="[ Requires apparatus or spare battery in hand ]","[1560-B1-R13] on the second break without Field Mechanic III empty hands get the apparatus-or-spare requirement");
        prompt=BatterySocketPrompt.Decide(false,false,false,true,BatterySocketHeldItem.Spare,true);
        check(!prompt.Interactable,"[1560-B1-R14] without an outage the socket offers nothing, even to a mechanic holding a spare");

        var apparatus=new LungProp{NetworkObjectId=11};host.ItemSlots[2]=apparatus;host.currentItemSlot=2;host.currentlyHeldObjectServer=apparatus;host.isHoldingObject=true;
        var consumer=new ShipSystemsController();sends=HostWire.Sends.Count;int clears=HUDManager.Instance.Clears;consumer.TestConsume(host,apparatus);
        check(host.ItemSlots[2] is null&&!host.isHoldingObject&&apparatus.NetworkObject.DespawnCalls==1&&!HostWire.Sends.Skip(sends).Any(send=>send.StartsWith("RestoreItemConsumed:"))&&HUDManager.Instance.Clears>clears,"[1560-B1-R15] the host's own dock clears its slot through vanilla's synced slot destroy, despawns the item once and clears the host's tips");
        var remote=new PlayerControllerB{actualClientId=7,ServerSide=true};var remoteSpare=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",NetworkObjectId=42};
        remote.ItemSlots[0]=flashlight;remote.ItemSlots[1]=remoteSpare;remote.currentItemSlot=1;remote.currentlyHeldObjectServer=remoteSpare;remote.isHoldingObject=true;
        sends=HostWire.Sends.Count;clears=HUDManager.Instance.Clears;int flashlightTips=flashlight.TipSets;consumer.TestConsume(remote,remoteSpare);
        check(HostWire.Sends.Skip(sends).SequenceEqual(new[]{"RestoreItemConsumed:7:1:42","DestroyItemInSlotClientRpc:7:1"})&&remote.ItemSlots[1] is null&&remoteSpare.NetworkObject.DespawnCalls==1&&HUDManager.Instance.Clears==clears&&remoteSpare.TipSets==0&&flashlight.TipSets==flashlightTips,"[1560-B1-R16] a client's dock tells that client first, then runs vanilla's slot ClientRpc, leaving the host's tips alone");
        var holder=new PlayerControllerB{actualClientId=8,ServerSide=true};var loose=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",NetworkObjectId=50};
        sends=HostWire.Sends.Count;consumer.TestConsume(holder,loose);
        check(loose.NetworkObject.DespawnCalls==1&&HostWire.Sends.Count==sends&&holder.Calls.Count==0,"[1560-B1-R17] a docked item in no hotbar slot is despawned by the host directly");

        PlayerControllerB LocalOwner(int selected,GrabbableObject inSlot1,GrabbableObject held){var owner=new PlayerControllerB{IsOwner=true,currentItemSlot=selected,currentlyHeldObjectServer=held,isHoldingObject=held is not null};owner.ItemSlots[1]=inSlot1;owner.ItemSlots[selected]??=held;GameNetworkManager.Instance.localPlayerController=owner;return owner;}
        var docked=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",NetworkObjectId=42};var holding=LocalOwner(1,docked,docked);
        clears=HUDManager.Instance.Clears;consumer.TestApplyConsumed(1,42);
        check(holding.ItemSlots[1] is null&&!holding.isHoldingObject&&HUDManager.Instance.Clears>clears&&docked.TipSets==0,"[1560-B1-R18] the docking client drops the consumed item it holds from its hand and clears its tips");
        var switchedFrom=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",NetworkObjectId=43};var wrench=new GrabbableObject{name="Wrench",NetworkObjectId=302};var switched=LocalOwner(2,switchedFrom,wrench);
        clears=HUDManager.Instance.Clears;consumer.TestApplyConsumed(1,43);
        check(switched.ItemSlots[1] is null&&switched.isHoldingObject&&switched.currentlyHeldObjectServer==wrench&&wrench.TipSets==1&&HUDManager.Instance.Clears==clears,"[1560-B1-R19] a docking client that switched to another item loses the consumed one and gets the held item's tips back");
        var despawned=new GrabbableObject{name="LGUShipSystems_SpareBatteryItem",NetworkObjectId=44,Destroyed=true};var late=LocalOwner(1,despawned,despawned);
        consumer.TestApplyConsumed(1,44);
        check(late.ItemSlots[1] is null&&!late.isHoldingObject,"[1560-B1-R20] a consumed item the host's despawn already destroyed still leaves the docking client's slot and hand");
        var other=new GrabbableObject{name="Flashlight",NetworkObjectId=99};var replaced=LocalOwner(1,other,other);
        consumer.TestApplyConsumed(1,42);
        check(replaced.ItemSlots[1]==other&&replaced.isHoldingObject&&replaced.Calls.Count==0&&other.TipSets==1,"[1560-B1-R21] a different live item in the named slot stays in hand with its tips");

        GameNetworkManager.Instance.localPlayerController=null;FieldMechanicRanks.Rank2.Clear();
    }
}

// The accessor as Y4NGZUpgrades ships it: Field Mechanic rank III per player. The host-only parameterless shape comes first, so
// a lookup by name alone would bind it.
static class FieldMechanicRanks
{
    internal static readonly HashSet<PlayerControllerB> Rank2=new();
    public static bool CanRepairBatteries()=>true;
    private static bool CanRepairBatteries(PlayerControllerB player)=>Rank2.Contains(player);
}

// An Upgrades build without the per-player contract.
static class MismatchedFieldMechanic
{
    public static bool CanRepairBatteries()=>true;
    public static int CanRepairBatteries(PlayerControllerB player)=>1;
}

static class ThrowingFieldMechanic
{
    public static bool CanRepairBatteries(PlayerControllerB player)=>throw new InvalidOperationException("rank sync unavailable");
}
