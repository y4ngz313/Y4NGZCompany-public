using System;
using System.Collections;
using System.IO;
using Y4NGZCompany.ShipSystems;
using Y4NGZCompany.ShipSystems.Power;
using Y4NGZCompany.ShipSystems.Fuel;
class Program {
 static int count;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
 static void Main(string[] args){
  if(args.Length==2 && args[0]=="--migrate"){Console.Write(ShipSystemsConfigSchema.Rewrite(File.ReadAllText(args[1])));return;}
  string old="[Fuel]\nTank Size = 175\n[Power]\nRegeneration = 3\n[Fuel Sources]\nEnabled = true\n[Fuel Loot]\nFuel Values = Small=5,Medium=8,Large=19\nScrap Values = Small=21,Medium=32,Large=60\n[Fuel Moon Prices]\n20 Adamance = 29\n[Fuel Constellations]\nCustom Group = 31\n";
  string s=ShipSystemsConfigSchema.Rewrite(old);
  Check(s.Contains("Tank Capacity = 175"),"tank value");
  Check(!s.Contains("[Power]")&&!s.Contains("[Fuel Sources]"),"retired sections");
  Check(s.Contains("Light Fuel - Fuel Units = 5"),"light units");
  Check(s.Contains("Dense Fuel - Fuel Units = 8"),"dense units");
  Check(s.Contains("Natural Fuel - Fuel Units = 19"),"natural units");
  Check(s.Contains("Natural Fuel - Sell Value = 60"),"sale map");
  Check(s.Contains("20 Adamance = 29")&&s.Contains("Custom Group = 31"),"generated prices retained");
  Check(ShipSystemsConfigSchema.Rewrite(s)==s,"idempotence");
  Check(ShipSystemsConfigSchema.Rewrite("[Fuel]\nTank Size = 175\nTank Capacity = 150\n").Contains("Tank Capacity = 150"),"new key wins");
  string zero="[Fuel Items]\nLight Fuel - Spawn Weight = 0\n";Check(ShipSystemsConfigSchema.Rewrite(zero)==zero,"zero untouched");
  string malformed=old+"broken line";Check(ShipSystemsConfigSchema.Rewrite(malformed)==malformed,"malformed untouched");
  Check(BatteryAttackerNames.Matches(" Nutcracker, JesterAI ","nutcracker","OtherAI"),"name match");
  Check(BatteryAttackerNames.Matches(" Nutcracker, JesterAI ","Jack","JesterAI"),"class match");
  Check(!BatteryAttackerNames.Matches("Nut","Nutcracker","OtherAI"),"no substring match");
  Check(!BatteryAttackerNames.Matches("","Nutcracker","OtherAI"),"cache clear");
  var native=new Doors();int fired=0;var observed=FuelLandingDoorSequence.Observe(native,()=>native.Closed,()=>fired++);
  Check(observed.MoveNext()&&ReferenceEquals(observed.Current,native.First)&&fired==0,"preserve pre-open yield");
  Check(observed.MoveNext()&&ReferenceEquals(observed.Current,native.AfterOpen)&&fired==1,"notify at doors before native five second wait");
  Check(observed.MoveNext()&&fired==1,"no duplicate callback");
  Check(!observed.MoveNext()&&native.Disposed,"dispose native");
  native=new Doors();observed=FuelLandingDoorSequence.Observe(native,()=>native.Closed,()=>{});observed.MoveNext();((IDisposable)observed).Dispose();Check(native.Disposed,"cancel disposes native");
  string leftovers="[74 - Terminal - Shared]\nEnabled = false\n[Fuel]\nEnable Fuel Monitor Display = true\n";
  Check(ShipSystemsConfigSchema.Rewrite(leftovers).Contains("[74 - Terminal - Shared]"),"retain terminal import source before migration");
  Check(!ShipSystemsConfigSchema.Rewrite(leftovers,true).Contains("[74 - Terminal - Shared]"),"prune migrated terminal copies");
  Check(!ShipSystemsConfigSchema.Rewrite(leftovers).Contains("Enable Fuel Monitor Display"),"remove obsolete monitor alias");
  Console.WriteLine($"PASS {count} config, attacker and landing-door checks");
 }
 sealed class Doors:IEnumerator,IDisposable {
  int step;public bool Closed=true,Disposed;public object First=new object(),AfterOpen=new object();public object Current{get;private set;}
  public bool MoveNext(){step++;if(step==1){Current=First;return true;}if(step==2){Closed=false;Current=AfterOpen;return true;}if(step==3)return true;return false;}
  public void Reset()=>throw new NotSupportedException();public void Dispose()=>Disposed=true;
 }
}
