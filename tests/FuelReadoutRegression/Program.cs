using Y4NGZCompany.ShipSystems.Fuel;
int checks=0; void Check(bool value,string name){if(!value)throw new Exception(name);checks++;}
var readout=new FuelReadoutAnimation();Check(readout.Sample(100,100,0)==100,"Initial attachment shows real fuel immediately");
Check(readout.Sample(82,100,1)==99,"Landing starts countdown on first refresh");
Check(readout.Sample(82,100,1.01f)==99,"No extra step before 30Hz interval");
for(int i=1;i<=17;i++)Check(readout.Sample(82,100,1+i/30f)==99-i,"Every descending integer appears");
Check(readout.Sample(82,100,5)==82,"Completed reading holds exact fuel");
Check(readout.Sample(94,100,6)==83,"Refill redirects from visible value");
Check(readout.Sample(80.5f,100,6.01f)==82,"A new debit redirects without snapping");
Check(readout.Sample(80.5f,100,6.05f)==81,"Fractional target still visits intermediate integer");
Check(readout.Sample(80.5f,100,6.1f)==80.5f,"Fractional endpoint stays exact");
Check(readout.Sample(20,100,7)==79.5f,"Low frame rate never skips values");
Check(readout.Sample(20,100,17)==78.5f,"Frame hitch does not skip whole animation");
readout.Reset();Check(readout.Sample(180,200,20)==180,"Reconnect attaches to new tank directly");
Check(readout.Sample(180,150,21)==150,"Capacity reduction cannot display overfull tank");
Check(readout.Sample(float.NaN,150,22)==150,"Invalid snapshot cannot poison display");
Console.WriteLine($"PASS: {checks} production readout animation checks");
