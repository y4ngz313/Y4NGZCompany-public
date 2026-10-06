using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Object = UnityEngine.Object;

// Run in a minimal Unity 2022.3 project with the production BlacksiteRappelDavit.cs.
// The fixture pins the existing traversal anchor without pulling the entire navigation subsystem
// into the mesh review. No mocked ship: all contact/clearance checks use the shipped bundle.

public static class DavitChecks
{
    private static readonly StringBuilder Report = new StringBuilder();
    private static void Require(bool ok, string message)
    { if (!ok) throw new Exception(message); Report.AppendLine("PASS "+message); }
    public static void Run()
    {
        try
        {
            var args=Environment.GetCommandLineArgs();
            string output=args[Array.IndexOf(args,"-davitOutput")+1];
            Directory.CreateDirectory(output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var bundle=AssetBundle.LoadFromFile(args[Array.IndexOf(args,"-blacksiteBundlePath")+1]);
            var ship=Object.Instantiate(bundle.LoadAllAssets<GameObject>().Single(g=>g.name=="BlacksiteShip"));
            ship.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            var originalMaterials=new HashSet<Material>(ship.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials));
            var vanillaBeam=ship.GetComponentsInChildren<MeshFilter>().First(p=>p.name=="ShipSupportBeams");
            var densities=new List<float>(); var beamMesh=vanillaBeam.sharedMesh; var bv=beamMesh.vertices; var bu=beamMesh.uv; var bt=beamMesh.triangles;
            for(int i=0;i<bt.Length;i+=3)for(int edge=0;edge<3;edge++)
            {
                int a=bt[i+edge],b=bt[i+(edge+1)%3];
                float world=Vector3.Distance(vanillaBeam.transform.TransformPoint(bv[a]),vanillaBeam.transform.TransformPoint(bv[b]));
                float uv=Vector2.Distance(bu[a],bu[b]); if(world>.05f && uv>.0001f)densities.Add(uv/world);
            }
            densities.Sort(); Report.AppendLine("Vanilla beam median UV/metre="+densities[densities.Count/2]);
            Require(Mathf.Abs(BlacksiteRappelDavit.TextureUvPerMetre/densities[densities.Count/2]-1)<.1f,"texture density matches measured vanilla beam within ten percent");
            var davit=BlacksiteRappelDavit.Create(ship.transform);
            Require(BlacksiteRappelDavit.Create(ship.transform)==davit,"creation is idempotent");
            Require(davit.transform.parent==ship.transform,"equipment follows ship root, independent of retracting cable");
            Require(BlacksiteRappelDavit.CableAnchor==new Vector3(0,2.5f,12.65f),"original rappel/cargo anchor preserved");
            var parts=davit.GetComponentsInChildren<MeshFilter>();
            Require(parts.Length==3,"three consolidated meshes");
            int triangles=0;
            foreach(var part in parts)
            {
                var material=part.GetComponent<Renderer>().sharedMaterial;
                Require(material!=null && originalMaterials.Contains(material),part.name+" borrows actual vanilla ship material "+material?.name);
                triangles+=part.sharedMesh.triangles.Length/3;
                Require(part.sharedMesh.vertices.All(v=>!float.IsNaN(v.x+v.y+v.z)),part.name+" vertices finite");
            }
            Require(parts[0].GetComponent<Renderer>().sharedMaterial.GetTexture("_BaseColorMap")!=null,"frame uses vanilla galvanized texture");
            Report.AppendLine("Triangles="+triangles);
            Require(triangles<1500,"modest low-poly budget");
            Require(davit.GetComponentsInChildren<Collider>().Length==0,"presentation adds no gameplay blockers");
            Require(davit.GetComponentsInChildren<LineRenderer>().Length==0,"support is solid geometry, not a billboard line");

            var frame=parts.Single(p=>p.name=="GalvanizedFrame");
            var temporary=new List<Collider>();
            foreach(var part in parts){var c=part.gameObject.AddComponent<MeshCollider>();c.sharedMesh=part.sharedMesh;temporary.Add(c);}
            var stringer=ship.GetComponentsInChildren<MeshFilter>().Single(p=>p.name=="CatwalkUnderneathSupports");
            var hull=ship.GetComponentsInChildren<MeshFilter>().Single(p=>p.name=="ShipSupportBeams");
            foreach(var filter in new[]{stringer,hull})if(filter.GetComponent<MeshCollider>()==null)
            {var c=filter.gameObject.AddComponent<MeshCollider>();c.sharedMesh=filter.sharedMesh;temporary.Add(c);}
            foreach(var pose in new[]{Quaternion.identity,Quaternion.Euler(0,137,0),Quaternion.Euler(8,41,-8)})
            {
                ship.transform.SetPositionAndRotation(new Vector3(17,24,-9),pose);Physics.SyncTransforms();
                var probe=ship.transform.TransformPoint(new Vector3(1.8f,.5f,11.15f));
                var ray=new Ray(probe,-ship.transform.up);
                Require(stringer.GetComponent<MeshCollider>().Raycast(ray,out var top,2),"actual under-deck stringer under mount, rotation "+pose.eulerAngles);
                Require(hull.GetComponent<MeshCollider>().Raycast(ray,out var lower,2),"actual solid hull beam under mount");
                // The first two frame primitives are the upper saddle plate and lower shoe.
                var v=frame.sharedMesh.vertices;
                for(int plate=0;plate<2;plate++)
                {
                    var bounds=new Bounds(v[plate*24],Vector3.zero);
                    for(int i=1;i<24;i++)bounds.Encapsulate(v[plate*24+i]);
                    var point=ship.transform.InverseTransformPoint(plate==0?top.point:lower.point);
                    Require(bounds.Contains(point),"mount plate "+plate+" overlaps actual support surface at "+point.ToString("F4"));
                }
                // Soldier/player body column, deck approach and descent. Check authored geometry,
                // not production colliders (the visual equipment intentionally has none).
                for(float z=9.6f;z<=12.66f;z+=.06f)
                {
                    var center=ship.transform.TransformPoint(new Vector3(0,.9f,z));
                    var hits=Physics.OverlapBox(center,new Vector3(.65f,.85f,.30f),pose,~0,QueryTriggerInteraction.Ignore);
                    Require(!hits.Any(h=>h.transform.IsChildOf(davit.transform)),"boarding body clear z="+z.ToString("F2"));
                }
                for(float y=-18;y<=0;y+=.2f)
                {
                    var center=ship.transform.TransformPoint(new Vector3(0,y+.9f,12.65f));
                    var hits=Physics.OverlapBox(center,new Vector3(.65f,.85f,.35f),pose,~0,QueryTriggerInteraction.Ignore);
                    Require(!hits.Any(h=>h.transform.IsChildOf(davit.transform)),"rappel column clear y="+y.ToString("F2"));
                }
            }
            foreach(var c in temporary)Object.DestroyImmediate(c);
            ship.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            File.WriteAllText(Path.Combine(output,"geometry-checks.txt"),Report.ToString());
            var ropeObject=new GameObject("ReviewRope"); ropeObject.transform.SetParent(ship.transform,false);
            var rope=ropeObject.AddComponent<BlacksiteRopeVisual>();rope.Initialize();
            rope.Pose(BlacksiteRappelDavit.CableAnchor,new Vector3(0,-8,12.65f),0,1,true);
            Render(ship,output);
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }

    // A built-in-pipeline review of the real meshes/base maps. In-game HDRP lighting remains a
    // live check; this preview does not pretend to reproduce fog, grading or post processing.
    private static void Render(GameObject ship,string output)
    {
        foreach(var p in ship.GetComponentsInChildren<ParticleSystem>(true))p.gameObject.SetActive(false);
        foreach(var a in ship.GetComponentsInChildren<Animator>(true))a.enabled=false;
        foreach(var light in ship.GetComponentsInChildren<Light>(true))light.enabled=false;
        var converted=new Dictionary<Material,Material>();
        foreach(var r in ship.GetComponentsInChildren<Renderer>(true))
        {
            r.sharedMaterials=r.sharedMaterials.Select(source=>
            {
                if(source==null)return null;
                if(converted.TryGetValue(source,out var cached))return cached;
                var m=new Material(Shader.Find("Standard"));
                if(source.HasProperty("_BaseColor"))m.color=source.GetColor("_BaseColor");
                if(source.HasProperty("_BaseColorMap"))
                {m.mainTexture=source.GetTexture("_BaseColorMap");m.mainTextureScale=source.GetTextureScale("_BaseColorMap");m.mainTextureOffset=source.GetTextureOffset("_BaseColorMap");}
                else
                {m.color=source.color;m.mainTexture=source.mainTexture;m.mainTextureScale=source.mainTextureScale;m.mainTextureOffset=source.mainTextureOffset;}
                m.SetFloat("_Glossiness",source.HasProperty("_Smoothness")?source.GetFloat("_Smoothness"):.2f);
                if(source.HasProperty("_Metallic"))m.SetFloat("_Metallic",source.GetFloat("_Metallic"));
                if(source.HasProperty("_AlphaCutoffEnable") && source.GetFloat("_AlphaCutoffEnable")>.5f)
                {m.SetFloat("_Mode",1);m.SetFloat("_Cutoff",.5f);m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;}
                converted.Add(source,m);return m;
            }).ToArray();
        }
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.48f,.51f,.56f);
        var sun=new GameObject("ReviewLight").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.2f;
        sun.transform.rotation=Quaternion.Euler(40,-35,0);sun.shadows=LightShadows.Soft;
        var camera=new GameObject("ReviewCamera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.24f,.28f,.31f);camera.nearClipPlane=.05f;camera.farClipPlane=100;
        var target=new RenderTexture(1400,1100,24);camera.targetTexture=target;
        void Shot(string name,Vector3 position,Vector3 look,float fov)
        {
            camera.transform.position=position;camera.transform.LookAt(look);camera.fieldOfView=fov;camera.Render();
            RenderTexture.active=target;var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
            File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());Object.DestroyImmediate(image);RenderTexture.active=null;
        }
        Shot("davit-mounted",new Vector3(9,-2,19),new Vector3(.2f,1,9.6f),53);
        Shot("davit-mount-detail",new Vector3(4.6f,-1.3f,13.2f),new Vector3(1.8f,-.2f,11.15f),42);
        Shot("davit-front-clearance",new Vector3(0,1,18),new Vector3(.6f,1,10.5f),55);
    }
}
