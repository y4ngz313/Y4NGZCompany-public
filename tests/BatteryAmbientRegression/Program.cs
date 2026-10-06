using Y4NGZCompany.ShipSystems.Power;
int checks=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
var battery=new ExternalBatteryStation();StartOfRound.Instance=new(){inShipPhase=true};battery.Tick();Check(!battery.Working&&!battery.Broken,"Orbit starts silent");
StartOfRound.Instance.inShipPhase=false;battery.Tick();Check(!battery.Working,"Flight stays silent before touchdown");
StartOfRound.Instance.shipHasLanded=true;battery.Tick();Check(battery.Working&&battery.WorkingVolume<=.08f,"Landed battery plays at reduced gain");
battery.DuckWorkingLoop(1);battery.Tick();Check(battery.WorkingVolume<=.0241f,"Hit feedback still ducks the quieter loop");
StartOfRound.Instance.inShipPhase=true;battery.Tick();Check(!battery.Working,"Orbit stops an existing working loop");
battery.Break();battery.Tick();Check(!battery.Broken,"Broken battery is also silent in orbit");
StartOfRound.Instance.inShipPhase=false;battery.Tick();Check(battery.Broken&&battery.BrokenVolume<=.08f&&!battery.Working,"Landed broken loop is quieter and excludes working hum");
StartOfRound.Instance.shipHasLanded=false;battery.Tick();Check(!battery.Broken,"Takeoff stops broken loop");
StartOfRound.Instance.shipHasLanded=true;battery.Tick();Check(battery.Broken,"Re-landing resumes existing broken loop");
battery.Repair();battery.Tick();Check(battery.Working&&!battery.Broken,"Repair resumes working hum and stops broken loop");
StartOfRound.Instance=null;battery.Tick();Check(!battery.Working&&!battery.Broken,"Missing ship is silent");
Console.WriteLine($"PASS: {checks} production battery ambient lifecycle checks");
