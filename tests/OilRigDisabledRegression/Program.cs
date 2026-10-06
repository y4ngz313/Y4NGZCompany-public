using Y4NGZCompany.ShipSystems.Fuel;
using Unity.Netcode;
using UnityEngine;
int checks=0;void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;}
Check(!FuelSourceSpawner.Enabled,"Rigs are hard-disabled independently of fuel config");
NetworkManager.Singleton=new(){IsServer=true};
FuelSourceSpawner.EnsureRegistered();for(int i=0;i<100;i++){Time.unscaledTime=i*6;FuelSourceSpawner.Tick();Check(!FuelSourceSpawner.TrySpawnCurrentLevelSource(),"No spawn path may run");}
Check(UnityEngine.Object.Sources.Count==0,"Registration and 100 spawn/tick cycles create no rigs");
var stale=Enumerable.Range(0,60).Select(_=>new FuelSourceController()).ToArray();
foreach(var s in stale){s.Net=new(){gameObject=s.gameObject};UnityEngine.Object.Sources.Add(s);}
var local=new FuelSourceController();UnityEngine.Object.Sources.Add(local);
NetworkManager.Singleton.IsServer=false;FuelSourceSpawner.EnsureRegistered();Check(UnityEngine.Object.Sources.Count==61,"Clients cannot destroy authoritative rigs");
NetworkManager.Singleton.IsServer=true;FuelSourceSpawner.ClearRoundSource();
Check(stale.All(x=>x.Net.Despawns==1 && x.gameObject.Destroyed),"Host despawns all 60 rigs exactly once");
Check(local.gameObject.Destroyed,"Unspawned local orphan cleaned");
FuelSourceSpawner.Tick();Check(stale.All(x=>x.Net.Despawns==1),"Cleanup is idempotent");
var asset=new FuelSourceController();asset.gameObject.scene.Valid=false;UnityEngine.Object.Sources.Add(asset);FuelSourceSpawner.EnsureRegistered();Check(!asset.gameObject.Destroyed,"Asset outside live scene is untouched");
Console.WriteLine($"PASS: {checks} disabled oil-rig lifecycle checks (production entry points, stubbed Unity/network boundary)");
