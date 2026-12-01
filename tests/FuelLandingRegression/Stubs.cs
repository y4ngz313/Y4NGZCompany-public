using System;
namespace Unity.Collections { public enum Allocator { Temp } public struct FixedString64Bytes { private string value; public FixedString64Bytes(string v){value=v;} public static implicit operator FixedString64Bytes(string v)=>new(v); public override string ToString()=>value; } }
namespace Unity.Netcode {
 public enum NetworkDelivery { ReliableSequenced }
 // Core's real NamedMessages sends through here; Broadcasts counts the sends to every client.
 public sealed class CustomMessagingManager { public int Broadcasts; public void SendNamedMessageToAll(string name,FastBufferWriter writer,NetworkDelivery delivery)=>Broadcasts++; public void SendNamedMessage(string name,ulong clientId,FastBufferWriter writer,NetworkDelivery delivery){} }
 public sealed class NetworkManager { public static NetworkManager Singleton; public const ulong ServerClientId=0; public bool IsListening=true,IsServer=true,IsClient=true; public CustomMessagingManager CustomMessagingManager=new(); }
 public struct FastBufferReader { private System.Collections.Generic.Queue<object> q; private int n; public FastBufferReader(params object[] values){q=new(values);n=values.Length;} public int Length=>n; public int Position=>n-q.Count; public void ReadValueSafe<T>(out T value){value=(T)q.Dequeue();} }
 public struct FastBufferWriter:IDisposable { public FastBufferWriter(int size,Unity.Collections.Allocator allocator){} public void WriteValueSafe<T>(T value){} public void Dispose(){} }
}
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; } }
public class StartOfRound { public static StartOfRound Instance; public int currentLevelID; public bool shipHasLanded,inShipPhase; public SelectableLevel[] levels; public SelectableLevel currentLevel; }
namespace Y4NGZCompany.Bootstrap { public static class ShipSystemsBootstrap { public sealed class Entry { public bool Value=true; } public static Entry Enabled=new(),FuelSystemEnabled=new(),FuelOnlyTravel=new(){Value=false}; public static Logger Log=new(); public class Logger { public void LogInfo(string s){} public void LogWarning(string s){} } } }
public class SelectableLevel { public int levelID; public string PlanetName="20 Adamance",riskLevel="B"; }
namespace Y4NGZCompany.ShipSystems.Fuel {
 internal static class ShipFuelConfig {
  internal static string NormalizeKey(string s)=>s?.ToLowerInvariant()??"";
  internal static bool IsEmergencyMoon(string name)=>name.Contains("Experimentation");
  internal static bool IsCompanyMoonName(string name)=>name.Contains("Company");
  internal static float GetConstellationEntryFuelCost(string moon,string name,bool company)=>company?0:14;
  internal static float GetMoonFuelCostForConstellation(string moon,string risk,string name,bool company)=>company||IsEmergencyMoon(moon)?0:18;
 }
 internal static class ShipFuelConstellationMap {
  internal static bool Known;
  internal static bool TryResolveRoute(int route,SelectableLevel level,SelectableLevel[] levels,out string key,out string name,out int[] routes){key=Known?"orion":"";name=key;routes=new[]{route};return Known;}
 }
 internal static class FuelRouteConstellationIndexCache {
  internal static void Remember(string key,int[] routes){}
  internal static bool TryGetConstellationKeyForRoute(int route,out string key){key="";return false;}
  internal static int[] GetRouteIndexes(string key)=>new[]{0,5};
  internal static int[] GetKnownRouteIndexesOrFallback(SelectableLevel[] levels)=>new[]{0,5};
 }
}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {
  internal static ShipSystemsController Instance;
  // This fixture exercises routes without a refit; FuelEfficiencyRegression owns effect preparation.
  internal Upgrades.FuelEfficiency.IFuelCostModifier FuelCostModifier;
  private void PrepareFuelCostModifier(){}
  internal ShipSystemsController(){Instance=this;Unity.Netcode.NetworkManager.Singleton=new();Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.Enabled.Value=true;Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.FuelSystemEnabled.Value=true;}
  private bool _fuelInitialized; private float _replicatedFuelCapacity,_nextStateBroadcastAt;
  private sealed class Chute { internal void SetFuelLevel01(float value){} } private Chute _fuelChute;
  internal bool HasReservation=>_reservedFuelRouteKey.Length>0;
  internal void Snapshot(ulong sender,float fuel,float reserved,int route) => OnReceiveFuelState(sender,new Unity.Netcode.FastBufferReader(true,true,fuel,100f,reserved,route,false,new Unity.Collections.FixedString64Bytes("")));
  internal bool Server { get=>Unity.Netcode.NetworkManager.Singleton.IsServer; set=>Unity.Netcode.NetworkManager.Singleton.IsServer=value; }
  internal bool Enabled { get=>Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.FuelSystemEnabled.Value; set=>Y4NGZCompany.Bootstrap.ShipSystemsBootstrap.FuelSystemEnabled.Value=value; }
  internal bool Cleared; internal int Dirties; internal int Broadcasts=>Unity.Netcode.NetworkManager.Singleton.CustomMessagingManager.Broadcasts;
  private float _fuel=100,_reservedRouteFuel; private string _reservedFuelRouteKey="",_currentFuelConstellationKey="";
  private Fuel.ShipFuelRouteRequest _reservedFuelRoute;
  private Fuel.ShipFuelQuote DisabledFuelQuote()=>default;
  private static SelectableLevel ResolveSelectableLevel(SelectableLevel[] levels,int route)=>levels!=null&&route>=0&&route<levels.Length?levels[route]:null;
  internal Fuel.ShipFuelQuote QuoteRoute(int route) { if(!TryBuildServerRouteRequest(route,out var request,out var indexes))throw new Exception("No route");return GetFuelQuote(request,indexes); }
  internal void ReserveQuote(int route) {TryBuildServerRouteRequest(route,out var request,out var indexes);var quote=GetFuelQuote(request,indexes);_reservedFuelRoute=request;_reservedFuelRouteKey=request.RouteKey;_reservedRouteFuel=quote.TotalFuelCost;}
  internal void CurrentConstellation(string key)=>_currentFuelConstellationKey=key;
  internal float Fuel=>_fuel; internal string Constellation=>_currentFuelConstellationKey;
  private float FuelCapacity=>100;
  private void EnsureFuelInitialized(){}
  private void MarkPowerDisplayDirty()=>Dirties++;
  private void ApplySystemsEnabledState(){}
  private void BroadcastPowerState(ulong? targetClientId=null){}
  private void ClearReservedFuelRoute(bool refundFuel,bool broadcast) { Cleared=true;_reservedFuelRouteKey="";_reservedRouteFuel=0; }
  internal void Reserve(int route,float cost) { _reservedFuelRouteKey="test";_reservedRouteFuel=cost;_reservedFuelRoute=new(route,route,"test","B","test","test",false); }
 }
}
