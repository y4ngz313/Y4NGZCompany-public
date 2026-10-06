using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Y4NGZCompany.ShipSystems.Fuel;

int checks=0;
void Check(bool ok,string message) { if(!ok)throw new Exception(message);checks++; }
var normal=new Color(.2f,.6f,.9f,.45f);
var gold=new Color(239/255f,185/255f,57/255f,.45f);
var dark=new Color(.055f,.045f,.02f,.45f);
var root=new RectTransform();
var frame=new Graphic { color=normal };
var spriteMesh=new TMP_SubMeshUI { color=normal };
var title=new TMP_Text { text="Medium fuel source",color=normal };
var detail=new TMP_Text { text="+7.25 fuel",color=normal,richText=false };
var outline=new Outline { effectColor=normal };
var line=new LineRenderer { startColor=normal,endColor=normal };
root.Children.AddRange(new object[]{frame,title,detail,spriteMesh,outline,line});
var type=typeof(FuelScanDisplay).GetNestedType("Binding",BindingFlags.NonPublic)!;
object binding=Activator.CreateInstance(type,BindingFlags.NonPublic|BindingFlags.Instance,null,new object[]{root},null)!;
void Invoke(string method,params object[] args)=>type.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(binding,args);
foreach(float value in new[]{4f,7f,12f,7.25f}) {
 Invoke("Apply",value);
 Check(frame.color==gold,"Fuel frame is gold and keeps its alpha");
 Check(title.color==dark&&detail.color==dark&&spriteMesh.color==dark&&outline.effectColor==gold&&line.startColor==gold,"Dark text and icon contrast with gold frames");
 Check(detail.text==Y4NGZCompany.ShipSystems.Fuel.FuelPresentation.Amount(value)+FuelTerminalSprite.Icon,"Configured fuel units and icon survive");
 Check(detail.richText&&detail.spriteAsset!=null,"Sprite works without a terminal");
 Invoke("Restore");
 Check(frame.color==normal&&title.color==normal&&spriteMesh.color==normal&&outline.effectColor==normal&&line.endColor==normal,"Normal colours restored for pool reuse");
 Check(detail.text=="+7.25 fuel"&&detail.spriteAsset==null&&!detail.richText,"Normal text/atlas/rich-text restored");
}
Invoke("Apply",4f);
var foreign=new Color(1,0,1,1);var foreignAtlas=new TMP_SpriteAsset();
frame.color=foreign;detail.text="ordinary scrap";detail.spriteAsset=foreignAtlas;
Invoke("Restore");
Check(frame.color==foreign&&detail.text=="ordinary scrap"&&detail.spriteAsset==foreignAtlas,"Later owner's values are preserved");
// Exercise the actual HUD selection: ordinary nodes receive no fuel styling.
var hud=new HUDManager();hud.scanNodes[root]=new ScanNodeProperties();
var display=new FuelScanDisplay();display.Initialize(hud);
void Late()=>typeof(FuelScanDisplay).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(display,null);
Late();Check(frame.color==foreign&&detail.text=="ordinary scrap","Non-fuel node is untouched");
hud.scanNodes[root].Children.Add(new FuelLootItem());Late();Check(detail.text=="7.25"+FuelTerminalSprite.Icon,"Bound fuel node is styled");
hud.scanNodes[root]=new ScanNodeProperties();Late();Check(frame.color==foreign&&detail.text=="ordinary scrap","Fuel-to-normal reassignment releases styling");
// A late HUD writer must not erase the fuel style before Canvas rebuilds.
hud.scanNodes[root].Children.Add(new FuelLootItem());
frame.color=normal;detail.text="Value: $0";
Canvas.Render();
Check(frame.color==gold&&detail.text=="7.25"+FuelTerminalSprite.Icon,"Canvas callback repairs late vanilla text/color writes");
// Chute receives the same gold treatment, with its interaction detail preserved.
display.Restore();hud.scanNodes[root]=new ScanNodeProperties();hud.scanNodes[root].Children.Add(new FuelChuteController());
frame.color=normal;detail.text="drop fuel into pit";Canvas.Render();
Check(frame.color==gold && detail.text=="drop fuel into pit","Chute scan is gold without substituting a fuel quantity");
hud.scanNodes[root]=new ScanNodeProperties();Canvas.Render();Check(frame.color==normal && detail.text=="drop fuel into pit","Chute releases scan styling for ordinary nodes");
hud.scanNodes[root].Children.Add(new FuelLootItem());
var disable=typeof(FuelScanDisplay).GetMethod("OnDisable",BindingFlags.Instance|BindingFlags.NonPublic)!;
disable.Invoke(display,null);
frame.color=foreign;detail.text="after disable";Canvas.Render();
Check(frame.color==foreign&&detail.text=="after disable","Disabled displays unsubscribe from canvas updates");
display.Initialize(hud);Canvas.Render();
Check(detail.text=="7.25"+FuelTerminalSprite.Icon,"Re-enabled or reinitialized HUD resumes its scan binding");
disable.Invoke(display,null);
Console.WriteLine($"PASS: {checks} fuel scan presentation checks (Unity boundary stubbed)");
