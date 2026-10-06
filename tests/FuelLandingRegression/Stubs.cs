using System;
namespace Unity.Collections { public struct FixedString64Bytes { private string value; public FixedString64Bytes(string v){value=v;} public override string ToString()=>value; } }
namespace Unity.Netcode { public struct FastBufferReader { private System.Collections.Generic.Queue<object> q; public FastBufferReader(params object[] values){q=new(values);} public void ReadValueSafe<T>(out T value){value=(T)q.Dequeue();} } }
namespace UnityEngine { public static class Mathf { public static float Max(float a,float b)=>Math.Max(a,b); public static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi); } }
public class StartOfRound { public static StartOfRound Instance; public int currentLevelID; public bool shipHasLanded,inShipPhase; public SelectableLevel[] levels; public SelectableLevel currentLevel; }
namespace Y4NGZCompany.Bootstrap { public static class ShipSystemsBootstrap { public static Logger Log=new(); public class Logger { public void LogInfo(string s){} public void LogWarning(string s){} } } }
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
 internal static class ShipFuelSourceAssignments {internal static string LastKey;internal static bool HasSource(int route,string key,int[] routes,int seed){LastKey=key;return true;} }
}
namespace Y4NGZCompany.ShipSystems.Layout {
 internal sealed partial class ShipSystemsController {
  private bool _fuelSystemEnabled,_fuelSystemEnabledReplicated,_fuelInitialized; private float _replicatedFuelCapacity;
  private static bool IsServerMessage(ulong sender)=>sender==0;
  internal bool HasReservation=>_reservedFuelRouteKey.Length>0;
  internal void Snapshot(ulong sender,float fuel,float reserved,int route) => OnReceiveFuelState(sender,new Unity.Netcode.FastBufferReader(true,fuel,100f,reserved,route,false,new Unity.Collections.FixedString64Bytes("")));
  internal bool Server=true,Enabled=true,Cleared; internal int Broadcasts,Dirties;
  private float _fuel=100,_reservedRouteFuel; private string _reservedFuelRouteKey="",_currentFuelConstellationKey="";
  private Fuel.ShipFuelRouteRequest _reservedFuelRoute;
  private Fuel.ShipFuelQuote DisabledFuelQuote()=>default;
  private int GetFuelGenerationSeed()=>123;
  private static SelectableLevel ResolveSelectableLevel(SelectableLevel[] levels,int route)=>levels!=null&&route>=0&&route<levels.Length?levels[route]:null;
  internal Fuel.ShipFuelQuote QuoteRoute(int route) { if(!TryBuildServerRouteRequest(route,out var request,out var indexes))throw new Exception("No route");return GetFuelQuote(request,indexes); }
  internal void ReserveQuote(int route) {TryBuildServerRouteRequest(route,out var request,out var indexes);var quote=GetFuelQuote(request,indexes);_reservedFuelRoute=request;_reservedFuelRouteKey=request.RouteKey;_reservedRouteFuel=quote.TotalFuelCost;}
  internal void CurrentConstellation(string key)=>_currentFuelConstellationKey=key;
  internal float Fuel=>_fuel; internal string Constellation=>_currentFuelConstellationKey;
  private float FuelCapacity=>100; private bool FuelSystemEnabled=>Enabled;
  private bool IsServer()=>Server; private void EnsureFuelInitialized(){}
  private void BroadcastFuelState()=>Broadcasts++; private void MarkPowerDisplayDirty()=>Dirties++;
  private void ClearReservedFuelRoute(bool refundFuel,bool broadcast) { Cleared=true;_reservedFuelRouteKey="";_reservedRouteFuel=0; }
  internal void Reserve(int route,float cost) { _reservedFuelRouteKey="test";_reservedRouteFuel=cost;_reservedFuelRoute=new(route,route,"test","B","test","test",false); }
 }
}
