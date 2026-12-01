using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.ShipSystems.Power;

static class SpareBatteryItemRows
{
    internal static void Run(Action<bool,string> check)
    {
        string iconDirectory=Path.Combine(Path.GetTempPath(),"ShipBatteryItem-"+Guid.NewGuid().ToString("N"));
        string missingDirectory=Path.Combine(Path.GetTempPath(),"ShipBatteryItem-Missing-"+Guid.NewGuid().ToString("N"));
        var previousLog=ShipSystemsBootstrap.Log;
        ShipSystemsBootstrap.Log=new ShipSystemsBootstrap.Logger();
        try
        {
            string batteryDirectory=Path.Combine(iconDirectory,"Assets","Battery");
            Directory.CreateDirectory(batteryDirectory);
            File.Copy(Path.Combine(RepoRoot.Find(),"src","Y4NGZShipSystems","assets","battery",SpareBatteryHotbarIcon.FileName),
                Path.Combine(batteryDirectory,SpareBatteryHotbarIcon.FileName));
            Sprite icon=SpareBatteryHotbarIcon.Load(iconDirectory);
            var item=new Item();
            SpareBatteryItemDefinition.Apply(item,icon,.72f,new Vector3(0,-.69f,0));
            check(icon!=null&&icon.rect.width==128&&icon.rect.height==128&&item.itemIcon!=null,
                "[1560-D1-R1] the shipped PNG loads as a 128x128 hotbar sprite assigned to the spare battery");

            Directory.CreateDirectory(missingDirectory);
            int warnings=ShipSystemsBootstrap.Log.WarningCount;
            Sprite missing=null;
            Sprite noDirectory=null;
            bool missingWarnedOnce=false;
            bool threw=false;
            try
            {
                missing=SpareBatteryHotbarIcon.Load(missingDirectory);
                missingWarnedOnce=ShipSystemsBootstrap.Log.WarningCount==warnings+1;
                warnings=ShipSystemsBootstrap.Log.WarningCount;
                noDirectory=SpareBatteryHotbarIcon.Load(null);
            }
            catch(Exception)
            {
                threw=true;
            }
            check(!threw&&missing==null&&missingWarnedOnce&&noDirectory==null&&ShipSystemsBootstrap.Log.WarningCount==warnings+1,
                "[1560-D1-R2] a missing PNG or null directory returns no icon without throwing and warns once per load");

            check(item.toolTips!=null&&item.toolTips.Length==0,
                "[1560-D1-R3] the spare battery supplies no item control tip");

            Vector3 holderPosition=new(1.5f,1.2f,-3f);
            Vector3[] visualPositions={new(0,-.69f,0),new(.03f,-.49f,-.02f)};
            Quaternion[] holderRotations={Quaternion.identity,Quaternion.Euler(30,70,-15),Quaternion.Euler(-80,200,45)};
            bool heldPivotAtHolder=true;
            foreach(Vector3 visualPosition in visualPositions)
            {
                SpareBatteryItemDefinition.Apply(item,icon,.72f,visualPosition);
                foreach(Quaternion holderRotation in holderRotations)
                {
                    Quaternion rootRotation=holderRotation*Quaternion.Euler(item.rotationOffset);
                    Vector3 rootPosition=holderPosition+holderRotation*item.positionOffset;
                    Vector3 cell=rootPosition+rootRotation*visualPosition;
                    heldPivotAtHolder&=Vector3.Distance(cell,holderPosition)<1e-4f;
                }
            }
            check(heldPivotAtHolder,
                "[1560-D1-R4] the held cell pivot stays on the hand holder for both visual offsets and all holder rotations");

            Vector3 droppedVisualPosition=new(0,-.69f,0);
            SpareBatteryItemDefinition.Apply(item,icon,.72f,droppedVisualPosition);
            Vector3 floorHit=new(2,-1.5f,7);
            bool dropClearanceKept=true;
            foreach(float yaw in new[]{0f,137f})
            {
                Vector3 rootPosition=floorHit+Vector3.up*(.04f+item.verticalOffset);
                Quaternion restRotation=Quaternion.Euler(item.restingRotation.x,yaw,item.restingRotation.z);
                Vector3 cell=rootPosition+restRotation*droppedVisualPosition;
                dropClearanceKept&=MathF.Abs(cell.y-(floorHit.y+.04f+.72f-.69f))<1e-4f;
            }
            check(dropClearanceKept,
                "[1560-D1-R5] dropping keeps the existing floor clearance at both rest yaws independently of the held offset");
        }
        finally
        {
            ShipSystemsBootstrap.Log=previousLog;
            if(Directory.Exists(iconDirectory))Directory.Delete(iconDirectory,true);
            if(Directory.Exists(missingDirectory))Directory.Delete(missingDirectory,true);
        }
    }
}
