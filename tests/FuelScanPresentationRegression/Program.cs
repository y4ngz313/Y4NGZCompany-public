using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.Experience.UITheme;
using static Checks;

void InstanceCall(object target,string method,params object[] args)=>target.GetType().GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(target,args);
void PatchCall(string method,params object[] args)=>typeof(FuelScanDisplayPatch).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,args);
(FuelLootItem Item,ScanNodeProperties Node) CreateFuel(float value=7.25f,string label="Medium fuel source") {
 var node=new ScanNodeProperties();
 var item=new FuelLootItem();
 item.Children.Add(node);node.Children.Add(item);
 item.Initialize(value,3,label);
 return (item,node);
}
(FuelChuteController Chute,ScanNodeProperties Node) CreateChute() {
 var chute=new FuelChuteController();var node=new ScanNodeProperties();
 InstanceCall(chute,"BindScanNode",node);
 node.Children.Add(chute);
 return (chute,node);
}

// Ownership changes use the real selection path, including each late repaint entry point.
ScanNodeLabelOverrides.ResetForTests();
{
 var slot=new RectTransform();
 var plate=new Graphic { color=new Color(.2f,.6f,.9f,.45f) };
 var header=new TMP_Text { text="stock header",color=new Color(.8f,.1f,.2f,.6f) };
 var text=new TMP_Text { text="stock detail",color=new Color(.7f,.4f,.3f,.8f),richText=false };
 var mesh=new TMP_SubMeshUI { color=new Color(.3f,.9f,.1f,.5f) };
 var border=new Outline { effectColor=new Color(.5f,.2f,.9f,.4f) };
 var lead=new LineRenderer { startColor=new Color(.2f,.3f,.4f,.5f),endColor=new Color(.6f,.7f,.8f,.9f) };
 slot.Children.AddRange(new object[]{plate,header,text,mesh,border,lead});
 var graphics=slot.GetComponentsInChildren<Graphic>(true);
 var colours=graphics.Select(g=>g.color).ToArray();
 var borderColour=border.effectColor;var lineStart=lead.startColor;var lineEnd=lead.endColor;
 string stockDetail=text.text;TMP_SpriteAsset stockAtlas=text.spriteAsset;
 bool StockUntouched()=>graphics.Select((g,i)=>g.color==colours[i]).All(same=>same)
  &&text.text==stockDetail&&text.spriteAsset==stockAtlas&&!text.richText
  &&border.effectColor==borderColour&&lead.startColor==lineStart&&lead.endColor==lineEnd;
 var fuel=CreateFuel();
 var ownerHud=new HUDManager();ownerHud.scanNodes[slot]=fuel.Node;
 var ownerDisplay=new FuelScanDisplay();ownerHud.Children.Add(ownerDisplay);ownerDisplay.Initialize(ownerHud);
 ownerDisplay.ApplyVisible();
 var plateGold=new Color(FuelPalette.Gold.r,FuelPalette.Gold.g,FuelPalette.Gold.b,colours[0].a);
 Check(text.text=="7.25"+FuelTerminalSprite.Icon&&plate.color==plateGold,
  "F1: No reader applies the fuel amount/icon and gold plate fallback");
 var reader=new object();ScanNodeLabelOverrides.AttachReader(reader);
 ownerDisplay.ApplyVisible();
 bool handedBack=StockUntouched();
 for(int i=0;i<graphics.Length;i++)colours[i]=graphics[i].color=new Color(.1f*(i+1),.8f,.3f,.15f*(i+1));
 stockDetail=text.text="later stock detail";stockAtlas=text.spriteAsset=new TMP_SpriteAsset();
 ownerDisplay.ApplyVisible();bool untouched=StockUntouched();
 PatchCall("Postfix",ownerHud);untouched&=StockUntouched();
 InstanceCall(ownerDisplay,"LateUpdate");untouched&=StockUntouched();
 Canvas.Render();untouched&=StockUntouched();
 Check(handedBack&&untouched,
  "F2: Attaching a reader restores the fallback and every repaint leaves stock graphics and detail untouched");
 ScanNodeLabelOverrides.DetachReader(reader);
 ownerDisplay.ApplyVisible();
 plateGold=new Color(FuelPalette.Gold.r,FuelPalette.Gold.g,FuelPalette.Gold.b,colours[0].a);
 Check(text.text=="7.25"+FuelTerminalSprite.Icon&&plate.color==plateGold,
  "F3: Detaching the reader resumes the fuel fallback");
 InstanceCall(ownerDisplay,"OnDisable");
}

ScanNodeLabelOverrides.ResetForTests();
{
 var fuel=CreateFuel();
 bool initial=ScanNodeLabelOverrides.TryGet(fuel.Node,out var label)
  &&label.Header=="Medium fuel source"&&label.Subtext=="7.25 fuel"
  &&label.HasColorHint&&label.ColorHint==FuelPalette.Gold
  &&fuel.Node.headerText==label.Header&&fuel.Node.subText==label.Subtext;
 int version=ScanNodeLabelOverrides.Version;
 fuel.Node.headerText="vanilla header";fuel.Node.subText="Value: $0";
 fuel.Item.RefreshScanText();
 bool unchanged=ScanNodeLabelOverrides.Version==version&&fuel.Node.headerText=="Medium fuel source"&&fuel.Node.subText=="7.25 fuel";
 fuel.Node.subText="Value: $0";PatchCall("AssignPrefix",fuel.Node);
 unchanged&=ScanNodeLabelOverrides.Version==version&&fuel.Node.subText=="7.25 fuel";
 var grabbable=new GrabbableObject();grabbable.Children.Add(fuel.Item);
 fuel.Node.subText="Value: $0";PatchCall("ScrapValuePostfix",grabbable);
 unchanged&=ScanNodeLabelOverrides.Version==version&&fuel.Node.subText=="7.25 fuel";
 fuel.Item.Initialize(12f,3,"Large fuel source");
 bool changed=ScanNodeLabelOverrides.TryGet(fuel.Node,out label)
  &&label.Header=="Large fuel source"&&label.Subtext=="12 fuel"
  &&label.HasColorHint&&label.ColorHint==FuelPalette.Gold&&ScanNodeLabelOverrides.Version==version+1;
 Check(initial&&unchanged&&changed,
  "F4: Fuel overrides follow item labels and amounts without a version bump for unchanged refreshes");
}

ScanNodeLabelOverrides.ResetForTests();
{
 var chute=CreateChute();bool correct=true;
 foreach(var state in new[]{(Open:false,Full:false,Text:"interact to open"),(Open:true,Full:false,Text:"drop fuel into pit"),
  (Open:true,Full:true,Text:"Tank Full"),(Open:false,Full:true,Text:"Tank Full")}) {
  InstanceCall(chute.Chute,"ApplyScanText",state.Open,state.Full);
  correct&=ScanNodeLabelOverrides.TryGet(chute.Node,out var label)&&label.Header=="FUEL CHUTE"
   &&label.Subtext==state.Text&&label.HasColorHint&&label.ColorHint==FuelPalette.Gold
   &&chute.Node.headerText==label.Header&&chute.Node.subText==label.Subtext;
 }
 Check(correct,"F5: Chute overrides carry the FUEL CHUTE header, state detail and gold hint");
}

ScanNodeLabelOverrides.ResetForTests();
{
 var fuel=CreateFuel();var chute=CreateChute();
 InstanceCall(chute.Chute,"ApplyScanText",false,false);
 int version=ScanNodeLabelOverrides.Version;
 InstanceCall(fuel.Item,"OnDestroy");
 bool fuelReleased=!ScanNodeLabelOverrides.TryGet(fuel.Node,out _)&&ScanNodeLabelOverrides.Version==version+1;
 version=ScanNodeLabelOverrides.Version;
 InstanceCall(chute.Chute,"OnDestroy");
 Check(fuelReleased&&!ScanNodeLabelOverrides.TryGet(chute.Node,out _)&&ScanNodeLabelOverrides.Version==version+1,
  "F6: Destroying fuel and chute producers clears their overrides and advances the version");
}

ScanNodeLabelOverrides.ResetForTests();
{
 var chute=CreateChute();
 var openField=typeof(FuelChuteController).GetField("_isOpen",BindingFlags.NonPublic|BindingFlags.Instance)!;
 var ownerField=typeof(FuelChuteController).GetField("_owner",BindingFlags.NonPublic|BindingFlags.Instance)!;
 openField.SetValue(chute.Chute,true);
 var replacement=new ScanNodeProperties();
 InstanceCall(chute.Chute,"BindScanNode",replacement);
 bool rebound=!ScanNodeLabelOverrides.TryGet(chute.Node,out _)
  &&ScanNodeLabelOverrides.TryGet(replacement,out var label)&&label.Header=="FUEL CHUTE"
  &&label.Subtext=="drop fuel into pit"&&label.HasColorHint&&label.ColorHint==FuelPalette.Gold
  &&replacement.headerText==label.Header&&replacement.subText==label.Subtext;
 int version=ScanNodeLabelOverrides.Version;
 InstanceCall(chute.Chute,"BindScanNode",replacement);
 bool unchanged=ScanNodeLabelOverrides.Version==version;
 openField.SetValue(chute.Chute,false);
 ownerField.SetValue(chute.Chute,new Y4NGZCompany.ShipSystems.Layout.ShipSystemsController { Fuel=100f,FuelCapacity=100f });
 var fullNode=new ScanNodeProperties();
 InstanceCall(chute.Chute,"BindScanNode",fullNode);
 bool full=!ScanNodeLabelOverrides.TryGet(replacement,out _)
  &&ScanNodeLabelOverrides.TryGet(fullNode,out label)&&label.Subtext=="Tank Full"&&fullNode.subText==label.Subtext;
 InstanceCall(chute.Chute,"BindScanNode",(object)null);
 bool released=!ScanNodeLabelOverrides.TryGet(fullNode,out _);
 Check(rebound&&unchanged&&full&&released,
  "F7: Rebinding a chute clears the previous override and immediately publishes its current-state label");
}

ScanNodeLabelOverrides.ResetForTests();
var normal=new Color(.2f,.6f,.9f,.45f);
var gold=new Color(239/255f,185/255f,57/255f,.45f);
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
 ScanNodeLabelOverrides.ResetForTests();
 Invoke("Apply",value);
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
ScanNodeLabelOverrides.ResetForTests();
// Exercise the actual HUD selection: ordinary nodes receive no fuel styling.
var hud=new HUDManager();hud.scanNodes[root]=new ScanNodeProperties();
var display=new FuelScanDisplay();display.Initialize(hud);
void Late()=>typeof(FuelScanDisplay).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(display,null);
Late();Check(frame.color==foreign&&detail.text=="ordinary scrap","Non-fuel node is untouched");
hud.scanNodes[root].Children.Add(CreateFuel().Item);Late();Check(detail.text=="7.25"+FuelTerminalSprite.Icon,"Bound fuel node is styled");
hud.scanNodes[root]=new ScanNodeProperties();Late();Check(frame.color==foreign&&detail.text=="ordinary scrap","Fuel-to-normal reassignment releases styling");
// A late HUD writer must not erase the fuel style before Canvas rebuilds.
ScanNodeLabelOverrides.ResetForTests();
hud.scanNodes[root].Children.Add(CreateFuel().Item);
frame.color=normal;detail.text="Value: $0";
Canvas.Render();
Check(frame.color==gold&&detail.text=="7.25"+FuelTerminalSprite.Icon,"Canvas callback repairs late vanilla text/color writes");
// Chute receives the same gold treatment, with its interaction detail preserved.
display.Restore();ScanNodeLabelOverrides.ResetForTests();hud.scanNodes[root]=new ScanNodeProperties();hud.scanNodes[root].Children.Add(new FuelChuteController());
frame.color=normal;detail.text="drop fuel into pit";Canvas.Render();
Check(frame.color==gold && detail.text=="drop fuel into pit","Chute scan is gold without substituting a fuel quantity");
hud.scanNodes[root]=new ScanNodeProperties();Canvas.Render();Check(frame.color==normal && detail.text=="drop fuel into pit","Chute releases scan styling for ordinary nodes");
ScanNodeLabelOverrides.ResetForTests();
hud.scanNodes[root].Children.Add(CreateFuel().Item);
var disable=typeof(FuelScanDisplay).GetMethod("OnDisable",BindingFlags.Instance|BindingFlags.NonPublic)!;
disable.Invoke(display,null);
frame.color=foreign;detail.text="after disable";Canvas.Render();
Check(frame.color==foreign&&detail.text=="after disable","Disabled displays unsubscribe from canvas updates");
display.Initialize(hud);Canvas.Render();
Check(detail.text=="7.25"+FuelTerminalSprite.Icon,"Re-enabled or reinitialized HUD resumes its scan binding");
disable.Invoke(display,null);
ScanNodeLabelOverrides.ResetForTests();
Console.WriteLine($"PASS: {Passed} fuel scan presentation checks (Unity boundary stubbed)");
