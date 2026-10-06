using Y4NGZCompany.ShipSystems.Layout;
var c = new ShipSystemsController();
void Check(bool ok,string text) { if(!ok) throw new Exception(text); }
// Match vanilla ordering: the callback runs while shipHasLanded is still false.
StartOfRound.Instance = new() { currentLevelID=5, shipHasLanded=false, inShipPhase=false };
c.Reserve(5,18); c.OnShipLanded();
Check(c.Fuel==82 && c.Broadcasts==1 && c.Dirties==1,"Landing must debit and notify the UI/clients before the later vanilla flag");
c.OnShipLanded(); Check(c.Fuel==82 && c.Broadcasts==1,"Duplicate landing callbacks must not charge twice");
c.Reserve(5,7.25f); c.OnShipLanded(); Check(c.Fuel==74.75f,"Fractional fuel is retained");
c.Server=false;c.Reserve(5,10);c.OnShipLanded();Check(c.Fuel==74.75f,"Clients never charge fuel independently");
c.Server=true;c.Enabled=false;c.OnShipLanded();Check(c.Fuel==74.75f,"Disabled fuel never charges");
c.Enabled=true;c.Reserve(6,26);c.OnShipLanded();Check(c.Fuel==74.75f && c.Cleared,"Mismatched routes discard the hold without debit");
c.Reserve(5,0);c.OnShipLanded();Check(c.Fuel==74.75f && c.Constellation=="test","Free routes still establish the current constellation");
c.Reserve(5,100);c.OnShipLanded();Check(c.Fuel==0,"A landing charge cannot make fuel negative");
c.Reserve(5,0);c.Snapshot(0,100,0,5);Check(c.Fuel==0 && c.HasReservation,"Host loopback cannot erase a free-route reservation or overwrite authoritative fuel");
c.Server=false;c.Snapshot(42,99,0,-1);Check(c.Fuel==0,"Untrusted clients cannot replace fuel state");
c.Snapshot(0,82,0,-1);Check(c.Fuel==82,"Remote monitor receives the host's post-landing fuel amount");

// Reproduce Test 3: a normal Adamance route was priced 18 + a synthetic 14 entry fee.
StartOfRound.Instance.levels=new SelectableLevel[6];
StartOfRound.Instance.levels[0]=new(){levelID=0,PlanetName="41 Experimentation"};
StartOfRound.Instance.levels[5]=new(){levelID=5};
StartOfRound.Instance.currentLevelID=0;
var routeController=new ShipSystemsController();
var quote=routeController.QuoteRoute(5);
Check(quote.TotalFuelCost==18 && quote.EntryFuelCost==0,"Ungrouped Adamance must match the 18-unit catalogue price");
Check(quote.ConstellationKey=="","The synthetic frontier source pool must not become a billable constellation");
Check(!quote.HasFuelSource,"Disabled oil rigs must not be advertised on a route");
routeController.ReserveQuote(5);Check(routeController.Fuel==100,"Reservation is not a debit");
StartOfRound.Instance.currentLevelID=5;routeController.OnShipLanded();routeController.OnShipLanded();
Check(routeController.Fuel==82,"One Adamance reservation plus repeated landing callbacks must leave 82");
Y4NGZCompany.ShipSystems.Fuel.ShipFuelConstellationMap.Known=true;
StartOfRound.Instance.currentLevelID=0;routeController.CurrentConstellation("atlas");
Check(routeController.QuoteRoute(5).TotalFuelCost==32,"A real cross-constellation trip retains the configured entry fee");
routeController.CurrentConstellation("orion");Check(routeController.QuoteRoute(5).TotalFuelCost==18,"Same-constellation trip has no entry fee");
routeController.CurrentConstellation("atlas");Check(routeController.QuoteRoute(0).TotalFuelCost==0,"Emergency route remains free");
Console.WriteLine("PASS: 19 fuel route/landing/snapshot checks (production request, quote and debit; game/config/network boundaries stubbed)");
