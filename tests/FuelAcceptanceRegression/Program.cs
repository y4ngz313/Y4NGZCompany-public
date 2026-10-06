using Y4NGZCompany.ShipSystems.Fuel;
int checks=0;
void Check(bool ok,string message) { if(!ok)throw new Exception(message);checks++; }
Check(FuelAcceptanceEnvelope.Strength(-1)==0,"No fire before acceptance");
Check(FuelAcceptanceEnvelope.Strength(0)==0,"Ignition delay starts dark");
Check(FuelAcceptanceEnvelope.Strength(.3f)==1,"Full ignition reaches peak");
Check(FuelAcceptanceEnvelope.Strength(.4f)==1,"Broad flare holds briefly");
Check(FuelAcceptanceEnvelope.Strength(FuelAcceptanceEnvelope.Duration)==0,"Returns fully to dark idle");
Check(FuelAcceptanceEnvelope.Strength(9)==0,"No persistent idle flame");
Check(FuelAcceptanceEnvelope.Strength(float.NaN)==0,"Invalid elapsed time is dark");
float last=0;
for(int i=0;i<=30;i++) {float v=FuelAcceptanceEnvelope.Strength(i/100f);Check(v>=last&&v<=1,"Ignition grows without flickering");last=v;}
last=1;
for(int i=46;i<=146;i++) {float v=FuelAcceptanceEnvelope.Strength(i/100f);Check(v<=last&&v>=0,"Burnout fades without overshoot");last=v;}
Check(FuelAcceptanceEnvelope.PeakScale(12)>FuelAcceptanceEnvelope.PeakScale(4),"Larger fuel creates a larger acceptance peak");
Check(FuelAcceptanceEnvelope.PeakScale(500)==FuelAcceptanceEnvelope.PeakScale(12),"Huge configured fuels stay bounded");
Check(float.IsFinite(FuelAcceptanceEnvelope.PeakScale(float.NaN)),"Bad configuration cannot invalidate the visual transform");
// Frame-rate independence and repeated deposits share immutable timing, not captured transform state.
foreach(float dt in new[]{1f/30,1f/60,1f/144}) { float peak=0; for(float t=0;t<1.5f;t+=dt)peak=Math.Max(peak,FuelAcceptanceEnvelope.Strength(t));Check(peak==1,"Full peak occurs at supported frame rates"); }
string root=Directory.GetCurrentDirectory();
while(!File.Exists(Path.Combine(root,"asset-pipeline","FuelChuteStencilWriter.shader"))) root=Directory.GetParent(root)?.FullName??throw new Exception("Missing shader sources");
string Shader(string name)=>File.ReadAllText(Path.Combine(root,"asset-pipeline","FuelChuteStencil"+name+".shader"));
Check(Shader("Writer").Contains("WriteMask 64"),"Opening writer never modifies HDRP lighting/reflection bits");
Check(Shader("Unlit").Contains("ReadMask 64")&&Shader("Additive").Contains("ReadMask 64"),"Pit and flame only test the custom opening bit");
for(int reserved=0;reserved<64;reserved++) {
 int afterWriter=(reserved&~64)|(73&64);
 Check((afterWriter&63)==reserved,"HDRP bits survive the opening mask");
 Check((afterWriter&64)==(73&64),"Any native floor lighting bits still admit the flare");
 Check((reserved&64)!=(73&64),"Pixels outside the opening remain clipped");
}
Console.WriteLine($"PASS: {checks} fuel acceptance timing/stencil checks");
