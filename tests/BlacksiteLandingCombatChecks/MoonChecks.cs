using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;
public static class BlacksiteMoonChecks
{
    // Dine's measured crew ship datum; the extracted moons carry no crew ship to measure.
    const float FootToDeck = .67f;
    public static void Run()
    {
        if (!Directory.Exists(Path.Combine(Application.dataPath,"Moons"))) { Debug.Log("SKIP optional extracted moon fixtures (pass -MoonAssetRoot)"); return; }
        foreach (string moon in new[]{"Level7Offense","Level4March"})
            if (File.Exists(Path.Combine(Application.dataPath,"Moons/"+moon+".unity"))) TestMoon(moon);
    }
    static void TestMoon(string moon)
    {
        EditorSceneManager.OpenScene("Assets/Moons/"+moon+".unity"); Physics.SyncTransforms();
        string guid=File.ReadAllText(Path.Combine(Application.dataPath,"Moons/"+moon+".navguid"));
        var navData=UnityEditor.AssetDatabase.LoadAssetAtPath<NavMeshData>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
        if(navData==null)throw new Exception("Missing original moon navigation data");
        var surface=Object.FindObjectsOfType<Transform>().Single(t=>t.name=="FixtureNavSurface");
        var navigation=NavMesh.AddNavMeshData(navData,surface.position,surface.rotation);
        var main=Object.FindObjectsOfType<Transform>().Single(t=>t.name=="FixtureMainEntrance").position;
        Debug.Log("surface="+surface.position+" data="+navData.position+" links="+Object.FindObjectsOfType<OffMeshLink>().Length);
        var nodes=Object.FindObjectsOfType<Transform>().Where(t=>t.name.StartsWith("FixtureOutsideNode")).Select(t=>t.position).ToArray();
        Debug.Log(moon+" nodes="+nodes.Length+" navTriangles="+NavMesh.CalculateTriangulation().indices.Length+" entrance="+main);
        var seeds=new List<Vector3>(); foreach(var n in nodes)foreach(var offset in new[]{Vector3.zero,Vector3.right*6,Vector3.left*6,Vector3.forward*6,Vector3.back*6})seeds.Add(n+offset);
        foreach(float r in new[]{32f,45f,60f,78f,98f,120f})for(int i=0;i<24;i++)seeds.Add(main+Quaternion.Euler(0,i*15f,0)*Vector3.forward*r);
        var failures=new Dictionary<string,int>();var candidates=new List<Vector3>();int accepted=0; double maxBatch=0;
        foreach(var seed in seeds)
        {
            if(!BlacksiteLandingGeometry.ProbeGround(seed,32,2305,null,out var floor,out _) || !BlacksiteLandingGeometry.TryFloorNav(floor.point,2305,out var candidate,.6f))continue;
            float distance=Vector3.ProjectOnPlane(candidate-main,Vector3.up).magnitude;if(distance<30||distance>150||candidates.Any(c=>Vector3.Distance(c,candidate)<3))continue;
            candidates.Add(candidate);
            var baseRotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(main-candidate,Vector3.up));
            for(int a=0;a<8;a++)
            {
                var rotation=baseRotation*Quaternion.Euler(0,a*45f,0);
                if(!BlacksiteLandingGeometry.TrySupport(candidate,rotation,2305,FootToDeck,out var origin,out var reason)){Reject(failures,reason);continue;}
                for(int option=0;option<BlacksiteBoardingGeometry.Options;option++)
                {
                    if(!BlacksiteBoardingGeometry.TryAccess(origin,rotation,2305,FootToDeck,out var access,out var exit,out reason)){Reject(failures,reason);continue;}
                    var route=new BlacksiteLandingGeometry.RouteCheck(BlacksitePhysicalStep.ProbeTransform,exit,main,2305,8f);
                    while(!route.Complete){var clock=System.Diagnostics.Stopwatch.StartNew();route.Advance();maxBatch=Math.Max(maxBatch,clock.Elapsed.TotalMilliseconds);}
                    if(!route.Success){
                        if(!failures.ContainsKey(route.Reason)){
                            BlacksiteLandingGeometry.TryFloorNav(main,2305,out var endpoint,1.5f);
                            var diagnostic=new NavMeshPath();NavMesh.CalculatePath(exit,endpoint,NavMesh.AllAreas,diagnostic);
                            Debug.Log("failed path from="+exit+" to="+endpoint+" corners="+string.Join(";",diagnostic.corners));
                        }
                        Reject(failures,route.Reason);continue;}
                    if(!InstalledAccess(origin,rotation,exit,main,out reason)){Reject(failures,"installed: "+reason);continue;}
                    Debug.Log(moon+" accepted origin="+origin+" yaw="+rotation.eulerAngles.y+" "+BlacksiteLandingGeometry.LastSupportDetail+" drop="+access.DropHeight.ToString("F2")+" ladder="+access.LadderSide+" exit="+exit);
                    accepted++;goto NextCandidate;
                }
            }
            NextCandidate: if(accepted>=3)break;
        }
        string report=moon+" candidates="+candidates.Count+" accepted="+accepted+" maxRouteBatchMs="+maxBatch.ToString("F3")+" failures="+string.Join(", ",failures.Select(p=>p.Key+":"+p.Value));
        Debug.Log(report);File.AppendAllText(Path.Combine(Application.dataPath,"../moon-results.txt"),report+Environment.NewLine);
        navigation.Remove();
        if(accepted==0)throw new Exception(moon+" has no physically supported reachable landing");
    }
    static bool InstalledAccess(Vector3 origin,Quaternion rotation,Vector3 ground,Vector3 main,out string reason)
    {
        var args=Environment.GetCommandLineArgs();var bundle=AssetBundle.LoadFromFile(args[Array.IndexOf(args,"-blacksiteBundlePath")+1]);
        var prefab=bundle.LoadAllAssets<GameObject>().Single(p=>p.name=="BlacksiteShip");
        var ship=Object.Instantiate(prefab);ship.transform.SetPositionAndRotation(origin,rotation);BlacksiteBoardingGeometry.Apply(ship.transform);
        var door=ship.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="AnimatedShipDoor");foreach(var c in door.GetComponentsInChildren<Collider>(true))c.enabled=false;
        Physics.SyncTransforms();var data=BlacksiteShipNavigation.Build(ship.transform,door);var navigation=NavMesh.AddNavMeshData(data);
        var links=new List<NavMeshLinkInstance>();var actors=new List<GameObject>();reason=null;
        try
        {
            if(!BlacksiteLandingGeometry.TrySupport(origin,rotation,2305,FootToDeck,out var supported,out reason,ship.transform) || Mathf.Abs(supported.y-origin.y)>.1f)return false;
            // The landed hull re-proves its access with its own colliders present, as touchdown does.
            if(!BlacksiteBoardingGeometry.TryAccess(origin,rotation,2305,FootToDeck,out var access,out var outside,out reason,ship.transform))return false;
            Vector3 landing=ship.transform.TransformPoint(access.DropLandingLocal),mount=ship.transform.TransformPoint(access.LadderMountLocal);
            links=BlacksiteShipNavigation.ConnectAccess(ship.transform,landing,mount,access.LadderTopLocal);
            var probe=BlacksitePhysicalStep.ProbeTransform;
            if(!BlacksiteLandingGeometry.WalkRoute(probe,ship.transform.Find("BoardingPoint").position,ship.transform.Find("DoorApproach").position,2305,out _,out reason)
                || !BlacksiteShipNavigation.TryLipTail(ship.transform,probe,2305,true,out var lipNav,out _,out reason)
                || !BlacksiteLandingGeometry.WalkRoute(probe,ship.transform.Find("DoorApproach").position,lipNav,2305,out _,out reason)
                || !BlacksiteLandingGeometry.WalkRoute(probe,landing,outside,2305,out _,out reason)
                || !BlacksiteLandingGeometry.MoonRoute(outside,main,2305,out reason)
                || !BlacksiteShipNavigation.TryEgressSlots(ship.transform,outside,6,2305,out _,out reason))return false;
            var occupied=new List<Vector3>();
            for(int i=0;i<6;i++)
            {
                var actor=new GameObject("MoonRaider"+i);actors.Add(actor);
                var desired=ship.transform.TransformPoint(new Vector3(i%2==0?-.65f:.65f,.1f,5.3f-i/2*1.35f));
                if(!BlacksiteShipNavigation.TryDeploymentSlot(ship.transform,actor.transform,desired,ship.transform.Find("DoorApproach").position,occupied,2305,out var slot)){reason="no slot for member "+i;return false;}
                actor.transform.position=slot;occupied.Add(slot);
            }
            return true;
        }
        finally {foreach(var actor in actors)Object.DestroyImmediate(actor);foreach(var link in links)link.Remove();navigation.Remove();Object.DestroyImmediate(data);Object.DestroyImmediate(ship);bundle.Unload(true);Physics.SyncTransforms();}
    }
    static void Reject(Dictionary<string,int> failures,string reason){reason=reason??"unknown";failures.TryGetValue(reason,out int count);failures[reason]=count+1;}
}
