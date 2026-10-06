using System;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.HighDefinition;
using Unity.Netcode;
using GameNetcodeStuff;
using LethalNetworkAPI;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Cameras;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCompany.ShipSystems.Surveillance.OutlineEffect;
using Y4NGZCompany.ShipSystems.Rendering;
public static class CctvSquadPingChecks {
 static string Arg(string key){var args=Environment.GetCommandLineArgs();return args[Array.IndexOf(args,key)+1];}
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);Debug.Log("PASS "+message);}
 static void Call(object obj,string name)=>obj.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)?.Invoke(obj,null);
    static string Settings(Camera camera)
    {
        var data = camera.GetComponent<HDAdditionalCameraData>();
        string settings = data.customRenderingSettings ? "C" : "c";
        foreach (FrameSettingsField field in Enum.GetValues(typeof(FrameSettingsField)))
        {
            int index = (int)field;
            if (index < 0 || index >= 128) continue;
            settings += (data.renderingPathCustomFrameSettings.IsEnabled(field) ? "1" : "0") +
                (data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)index] ? "m" : "-");
        }
        return settings;
    }

    static bool Bit(Camera camera, FrameSettingsField field, out bool mask)
    {
        var data = camera.GetComponent<HDAdditionalCameraData>();
        mask = data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field];
        return data.renderingPathCustomFrameSettings.IsEnabled(field);
    }

    static System.Collections.Generic.Dictionary<FrameSettingsField, string> FieldSnapshot(Camera camera)
    {
        var result = new System.Collections.Generic.Dictionary<FrameSettingsField, string>();
        foreach (FrameSettingsField field in Enum.GetValues(typeof(FrameSettingsField)))
        {
            int index = (int)field;
            if (index < 0 || index >= 128 || result.ContainsKey(field)) continue;
            result[field] = (Bit(camera, field, out bool mask) ? "1" : "0") + (mask ? "m" : "-");
        }
        return result;
    }

    static Camera LeaseCamera(string name)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.enabled = false;
        var data = camera.gameObject.AddComponent<HDAdditionalCameraData>();
        data.customRenderingSettings = false;
        data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.CustomPass, false);
        data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass] = false;
        return camera;
    }

    // Counted leases in either disposal order, Feed refusal, and exact baseline restoration.
    static void LeaseChecks()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var camera = LeaseCamera(reverse ? "LeaseReverse" : "LeaseForward");
            string baseline = Settings(camera);
            bool grantedA = CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, true, "cctv-outline", out var a);
            bool grantedB = CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, true, "objective-hint", out var b);
            Check(grantedA && grantedB && Bit(camera, FrameSettingsField.CustomPass, out bool leasedMask) && leasedMask,
                "overlapping CustomPass leases granted and hold the bit on (" + (reverse ? "reverse" : "forward") + ")");
            Check(!CameraRenderProfile.TryAcquireFrameSetting(camera, FrameSettingsField.CustomPass, false, "opposite", out var c) && c == null,
                "opposite-value lease refused while held");
            var first = reverse ? b : a;
            var second = reverse ? a : b;
            first.Dispose();
            first.Dispose();
            Check(Bit(camera, FrameSettingsField.CustomPass, out bool held) && held,
                "first disposal (twice) keeps the shared bit on while another lease holds it");
            second.Dispose();
            Check(Settings(camera) == baseline && !a.IsActive && !b.IsActive && !a.IsRevoked,
                "last disposal restores the camera's original bit and mask");
        }

        // A stale override mask must not become effective when the first lease enables custom settings.
        var stale = LeaseCamera("LeaseStale");
        var staleData = stale.GetComponent<HDAdditionalCameraData>();
        staleData.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.SSR, false);
        staleData.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.SSR] = true;
        string staleOriginal = Settings(stale);
        Check(CameraRenderProfile.TryAcquireFrameSetting(stale, FrameSettingsField.CustomPass, true, "cctv-outline", out var staleLease) &&
            staleData.customRenderingSettings && FieldSnapshot(stale).All(p => p.Key == FrameSettingsField.CustomPass ? p.Value == "1m" : p.Value.EndsWith("-")),
            "first lease on a custom-off camera turns custom settings on with only its own mask bit");
        staleLease.Dispose();
        Check(Settings(stale) == staleOriginal && !staleData.customRenderingSettings,
            "last release restores custom-off, the bits and the stale mask exactly");

        var feed = LeaseCamera("LeaseFeed");
        string feedBaseline = Settings(feed);
        Check(CameraRenderProfile.TryAcquireFrameSetting(feed, FrameSettingsField.CustomPass, true, "early", out var early),
            "lease granted before the feed profile");
        Check(CameraRenderProfile.ApplyFeedProfile(feed, true, true) && early.IsRevoked &&
            !Bit(feed, FrameSettingsField.CustomPass, out bool feedMask) && feedMask,
            "feed profile revokes an earlier settings lease and strips CustomPass");
        string stripped = Settings(feed);
        Check(!CameraRenderProfile.ApplyProfile(feed, CameraRenderRole.Unlit) &&
            !CameraRenderProfile.ApplyProfile(feed, CameraRenderRole.UiCompositor) &&
            CameraRenderProfile.IsFeed(feed) && Settings(feed) == stripped,
            "a Feed camera cannot be reclassified by ApplyProfile");
        Check(!CameraRenderProfile.TryAcquireFrameSetting(feed, FrameSettingsField.CustomPass, true, "cctv-outline", out var refused) &&
            refused == null && Settings(feed) == stripped,
            "feed refuses settings leases and stays stripped");
        Check(CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var overlay) &&
            Settings(feed) == stripped && CameraRenderProfile.NewestOverlay(feed) == overlay,
            "feed overlay lease writes no frame setting");
        int generation = CameraRenderProfile.OverlayGeneration(feed);
        Check(CameraRenderProfile.Revoke(overlay) && overlay.IsRevoked && !overlay.IsActive && !CameraRenderProfile.Revoke(overlay),
            "guard revocation ends the overlay once");
        Check(!CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var suppressed) &&
            suppressed == null && CameraRenderProfile.OverlayGeneration(feed) == generation,
            "revoked effect stays suppressed on the feed");
        Check(CameraRenderProfile.TryBeginOverlay(feed, "objective-hint", out var otherOverlay), "suppression is per effect");
        otherOverlay.Dispose();
        CameraRenderProfile.ReleaseProfile(feed);
        Check(Settings(feed) == feedBaseline, "releasing a converted Feed restores the pre-lease camera baseline exactly");
        bool reboundGranted = CameraRenderProfile.TryBeginOverlay(feed, "cctv-outline", out var rebound);
        Check(!CameraRenderProfile.IsFeed(feed) && reboundGranted, "releasing the feed profile clears the suppression");
        rebound.Dispose();

        var ui = LeaseCamera("LeaseUnlit");
        var unlitFields = new[] { FrameSettingsField.Postprocess, FrameSettingsField.CustomPostProcess,
            FrameSettingsField.AfterPostprocess, FrameSettingsField.ExposureControl, FrameSettingsField.Volumetrics };
        var uiData = ui.GetComponent<HDAdditionalCameraData>();
        foreach (var field in unlitFields)
        {
            uiData.renderingPathCustomFrameSettings.SetEnabled(field, true);
            uiData.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = false;
        }
        string uiBaseline = Settings(ui);
        var before = FieldSnapshot(ui);
        Check(CameraRenderProfile.ApplyProfile(ui, CameraRenderRole.Unlit) && uiData.customRenderingSettings &&
            unlitFields.All(f => !Bit(ui, f, out bool mask) && mask), "Unlit profile disables its five fields");
        var afterUnlit = FieldSnapshot(ui);
        Check(before.Keys.Where(f => !unlitFields.Contains(f)).All(f => before[f][0] == afterUnlit[f][0] && afterUnlit[f][1] == '-'),
            "Unlit profile changes no other field's value and overrides no other field");
        string unlit = Settings(ui);
        Check(CameraRenderProfile.TryAcquireFrameSetting(ui, FrameSettingsField.ExposureControl, true, "fixture-exposure", out var exposure) &&
            Bit(ui, FrameSettingsField.ExposureControl, out _), "lease on an Unlit field wins while held");
        Check(CameraRenderProfile.TryAcquireFrameSetting(ui, FrameSettingsField.CustomPass, true, "objective-hint", out var hint) &&
            Bit(ui, FrameSettingsField.CustomPass, out _), "CustomPass lease granted on an Unlit camera");
        exposure.Dispose();
        hint.Dispose();
        Check(Settings(ui) == unlit, "Unlit profile preserved after its leases end");
        CameraRenderProfile.ReleaseProfile(ui);
        Check(Settings(ui) == uiBaseline && !uiData.customRenderingSettings, "releasing the Unlit profile restores the original settings");
        foreach (string name in new[] { "LeaseForward", "LeaseReverse", "LeaseStale", "LeaseFeed", "LeaseUnlit" })
            UnityEngine.Object.DestroyImmediate(GameObject.Find(name));
    }
 public static void Run(){
  UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline=null;QualitySettings.renderPipeline=null;
  var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);SceneManager.SetActiveScene(scene);
  AssetBundle.LoadFromFile(Arg("-outlineBundle"));
  var camera=new GameObject("SquadEye").AddComponent<Camera>();camera.transform.position=new Vector3(1000,0,0);camera.enabled=false;
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=60;camera.aspect=1;
  var holder=new GameObject("CctvEye").AddComponent<CCTVCamera>();holder.Cam=holder.gameObject.AddComponent<Camera>();holder.Cam.CopyFrom(camera);holder.transform.position=camera.transform.position;holder.CameraIndex=7;
  var hd=holder.gameObject.AddComponent<HDAdditionalCameraData>();Check(CameraRenderProfile.ApplyFeedProfile(holder.Cam,true,true),"CCTV camera takes the Feed profile");string feedSettings=Settings(holder.Cam);
  QuadCameraAssignment.AllAssignedCameras.Add(holder);
  var player=new GameObject("Operator").AddComponent<PlayerControllerB>();player.gameplayCamera=camera;player.actualClientId=123;player.isPlayerControlled=true;player.transform.position=camera.transform.position;
  GameNetworkManager.Instance=new GameNetworkManager{localPlayerController=player};CCTVOperatorStation.OperatorPoseAnchor=player.transform;
  StartOfRound.Instance=new StartOfRound{randomMapSeed=41,allPlayerScripts=new[]{player}};
  NetworkManager.Singleton=new NetworkManager{IsServer=true};NetworkManager.Singleton.ServerTime.Time=100;
  var target=GameObject.CreatePrimitive(PrimitiveType.Cube);target.name="Enemy";target.transform.position=camera.transform.position+Vector3.forward*6;target.AddComponent<EnemyAI>();
  var owner=target.AddComponent<NetworkObject>();owner.IsSpawned=true;owner.NetworkObjectId=17;NetworkManager.Singleton.SpawnManager.SpawnedObjects[17]=owner;
  var mat=new Material(Shader.Find("Unlit/Color"));mat.color=new Color(.15f,.15f,.15f);target.GetComponent<Renderer>().sharedMaterial=mat;
  Physics.SyncTransforms();CctvSquadPing.Initialize();
  var request=new CctvSquadPingMessage{CameraIndex=7,MapSeed=41,Origin=camera.transform.position,Direction=Vector3.forward};
  var channel=LNetworkMessage<CctvSquadPingMessage>.Instance;
  LNetworkMessage<CctvSquadPingMessage>.Sender=999;channel.SendServer(request);Check(LNetworkMessage<CctvSquadPingMessage>.Broadcasts==0,"non-operator cannot broadcast ping");
  LNetworkMessage<CctvSquadPingMessage>.Sender=123;request.MapSeed=40;channel.SendServer(request);Check(LNetworkMessage<CctvSquadPingMessage>.Broadcasts==0,"stale round ping rejected");request.MapSeed=41;
  SurveillanceBootstrap.Config.AllowCameraPings.Value=false;channel.SendServer(request);Check(LNetworkMessage<CctvSquadPingMessage>.Broadcasts==0,"host ping permission enforced");SurveillanceBootstrap.Config.AllowCameraPings.Value=true;
  channel.SendServer(request);Check(LNetworkMessage<CctvSquadPingMessage>.Broadcasts==1,"host selects actual networked hit and broadcasts once");
  Check(CctvSquadPing.HasActivePings,"ping alone keeps non-operator marker updates alive");
  var outlines=target.GetComponentsInChildren<Outline>();Check(outlines.Length==1&&outlines[0].SquadHighlighted,"enemy receives silhouette component");
  var effect1=camera.GetComponent<OutlineEffect>();var effect2=holder.Cam.GetComponent<OutlineEffect>();Check(effect1!=null&&effect2!=null&&effect1!=effect2,"squad and CCTV cameras retain independent effects");
  Check(Settings(holder.Cam)==feedSettings&&!hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.CustomPass),"ping writes no frame setting on the stripped CCTV feed");
  foreach(var outline in outlines){Call(outline,"Awake");Call(outline,"OnEnable");}
  foreach(var effect in new[]{effect1,effect2}){Call(effect,"Awake");Call(effect,"OnEnable");Call(effect,"Start");}
  foreach(var pair in new[]{(camera,"squad"),(holder.Cam,"cctv")}){
   var rt=new RenderTexture(256,256,24);pair.Item1.targetTexture=rt;pair.Item1.Render();var effect=pair.Item1.GetComponent<OutlineEffect>();Call(effect,"OnPreRender");var result=new RenderTexture(256,256,0);typeof(OutlineEffect).GetMethod("OnRenderImage",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(effect,new object[]{rt,result});RenderTexture.active=result;var image=new Texture2D(256,256,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,256,256),0,0);image.Apply();
   int red=image.GetPixels().Count(c=>c.r>.3f&&c.r>c.g*2&&c.r>c.b*2);Debug.Log("OUTLINE_PIXELS "+pair.Item2+"="+red);File.WriteAllBytes(Path.Combine(Arg("-reviewOutput"),"ping-"+pair.Item2+".png"),image.EncodeToPNG());Check(red>30,"outline rendered on "+pair.Item2);
   RenderTexture.active=null;pair.Item1.targetTexture=null;rt.Release();result.Release();
  }
  CctvOutlineEffectBridge.DisableActiveEffect();Check(effect1.enabled&&effect2.enabled,"ordinary target clear cannot disable squad pings");
  target.transform.position+=Vector3.right;Check(outlines[0].transform.IsChildOf(target.transform),"outline follows moving network target");
  NetworkManager.Singleton.ServerTime.Time=103.99;CctvSquadPing.Tick();Check(effect1.enabled&&effect2.enabled,"ping remains visible just before four seconds");
  NetworkManager.Singleton.ServerTime.Time=104.01;CctvSquadPing.Tick();Check(!effect1.enabled&&!effect2.enabled,"ping expires after four seconds on both cameras");Check(Settings(holder.Cam)==feedSettings,"CCTV feed frame settings unchanged after expiry");
  Check(!CctvSquadPing.HasActivePings,"expired ping releases non-operator update gate");
  Check(CctvOutlineEffectBridge.ShowSquadPing(camera,target,CctvOutlineChannel.Hostile,4),"same-frame expired target accepts a fresh ping");CctvOutlineEffectBridge.ClearSquadPing(target);Check(!outlines[0].enabled,"clear disables silhouette immediately");Check(CctvOutlineEffectBridge.ShowSquadPing(camera,target,CctvOutlineChannel.Hostile,4)&&outlines[0].enabled,"same-frame cleared target reuses live silhouette");CctvOutlineEffectBridge.ClearSquadPing(target);CctvOutlineEffectBridge.ClearSquadCameras();
  var parent=new GameObject("RepeatedTile").transform;parent.position=new Vector3(40,0,0);var a=new GameObject("Door(Clone)/A").transform;a.SetParent(parent);var b=new GameObject(a.name).transform;b.SetParent(parent);b.localPosition=Vector3.right;
  string path=CctvPingTargetPath.Capture(b,null);Check(CctvPingTargetPath.Resolve(path,null,b.position)==b,"static same-name doorway identity and escaped slash round-trip");
  Check(CctvPingTargetPath.Resolve(path,null,b.position+Vector3.one*10)==null,"wrong static scene position rejected");
  string sub=CctvPingTargetPath.Capture(b,parent);Check(CctvPingTargetPath.Resolve(sub,parent,Vector3.zero)==b,"network root relative path resolves duplicate child");
  var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=camera.transform.position+Vector3.forward*2;wall.transform.localScale=new Vector3(10,10,.2f);Physics.SyncTransforms();Check(CctvSquadPing.TryRayHit(camera.transform.position,Vector3.forward,out var hit)&&hit.collider.gameObject==wall,"foreground opaque geometry blocks target behind it");
  CctvSquadPing.Shutdown();LeaseChecks();Debug.Log("CCTV SQUAD PING CHECKS PASSED");
 }
}
