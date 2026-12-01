using System;using System.Linq;using System.Reflection;using HarmonyLib;using UnityEngine;
// Actual bundled avatars/controllers, driven through the compiled equipment swap and aim helper.
public static class BlacksiteEquipmentLifecycleChecks
{
    static object Get(object o,string n)=>AccessTools.Field(o.GetType(),n).GetValue(o);
    static void Set(object o,string n,object v)=>AccessTools.Field(o.GetType(),n).SetValue(o,v);
    static object Prop(object o,string n)=>AccessTools.Property(o.GetType(),n).GetValue(o);
    static object Call(object o,string n,params object[] args)=>AccessTools.Method(o.GetType(),n).Invoke(o,args);
    static void Check(bool condition,string why){if(!condition)throw new Exception(why);}
    public static void Run(Assembly assembly, EnemyAI soldier)
    {
        var args=Environment.GetCommandLineArgs();int c=Array.IndexOf(args,"-contractsBundlePath"),e=Array.IndexOf(args,"-equipmentBundlePath");
        if(c<0||e<0){Debug.LogWarning("UNRESOLVED actual controller lifecycle: pass contracts and equipment bundles");return;}
        var contracts=AssetBundle.LoadFromFile(args[c+1]);var equipment=AssetBundle.LoadFromFile(args[e+1]);
        Check(contracts!=null&&equipment!=null,"actual controller bundle loadback");
        var prefab=contracts.LoadAsset<GameObject>("assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab");
        Check(prefab!=null,"actual rifle visual prefab");
        var visual=UnityEngine.Object.Instantiate(prefab);visual.transform.SetParent(soldier.transform,false);
        foreach(var b in visual.GetComponentsInChildren<MonoBehaviour>(true))if(b!=null)b.enabled=false;
        var animator=visual.GetComponentInChildren<Animator>(true);var rifleController=animator.runtimeAnimatorController;var rifleAvatar=animator.avatar;
        var batonController=equipment.LoadAsset<RuntimeAnimatorController>("BlacksiteBatonRuntime");var batonAvatar=equipment.LoadAsset<Avatar>("BlacksiteBatonAvatar");
        Check(batonController!=null&&batonAvatar!=null,"actual baton controller/avatar");
        var oldAnimator=Get(soldier,"_animator");var oldAim=Get(soldier,"_aimPose");var oldHead=Get(soldier,"_headAnchor");
        int warnings=0;Application.LogCallback capture=(text,trace,type)=>{if(text.Contains("Layer index")||text.Contains("does not exist")&&text.Contains("Parameter"))warnings++;};
        Application.logMessageReceived+=capture;
        try
        {
            Set(soldier,"_animator",animator);Set(soldier,"_headAnchor",animator.GetBoneTransform(HumanBodyBones.Head));
            animator.enabled=true;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            // #874 S3.3: a rope traversal swaps the whole controller and rebinds the animator. The
            // hosted weapon model the equipment writer hid, and the holster it drew, must both keep
            // the state their own writer gave them across every rebind; a rebind that resurrected
            // the model would put a rifle back on a rope-climbing actor for the whole traversal.
            var weaponRoot=visual.GetComponentsInChildren<Transform>(true).First(x=>x.name=="BlacksiteWeaponRoot");
            var hosted=GameObject.CreatePrimitive(PrimitiveType.Cube);hosted.name="FixtureHostedModel";
            UnityEngine.Object.DestroyImmediate(hosted.GetComponent<Collider>());
            hosted.transform.SetParent(weaponRoot,false);hosted.transform.localScale=Vector3.one*.1f;hosted.SetActive(false);
            var holster=GameObject.CreatePrimitive(PrimitiveType.Cube);holster.name="FixtureHolster";
            UnityEngine.Object.DestroyImmediate(holster.GetComponent<Collider>());
            holster.transform.SetParent(animator.transform,false);holster.transform.localScale=Vector3.one*.1f;
            for(int swap=0;swap<20;swap++)
            {
                Call(soldier,"SwitchEquipmentController",batonAvatar,batonController);
                var aim=Get(soldier,"_aimPose");animator.Play("BatonReady",0,0);animator.Update(1f/60);
                Call(aim,"Drive",false,false,Vector3.zero,1f/60,true,false);
                Check((int)Prop(aim,"AimLayerIndex")==-1,"Generic baton cannot retain rifle layer index");
                Check(!(bool)Prop(aim,"IkPassObserved"),"Generic baton has no active Humanoid IK pass");
                Call(soldier,"SwitchEquipmentController",rifleAvatar,rifleController);
                aim=Get(soldier,"_aimPose");animator.Play("StandingPatrol",0,0);animator.Update(1f/60);
                Check((bool)Prop(aim,"IkPassObserved"),"rifle native IK pass evaluates after restore");
                var run=rifleController.animationClips.First(x=>x.name=="RunForward");
                Check(run.events.Count(x=>x.functionName=="OnBlacksiteLeftStep"||x.functionName=="OnBlacksiteRightStep")==2,"run keeps exactly two footstep markers across swaps");
                Check(!hosted.activeSelf&&!hosted.activeInHierarchy,"a hidden hosted weapon model stays hidden across the controller swap");
                Check(hosted.transform.parent==weaponRoot,"the hosted weapon model stays under the authored weapon root across the swap");
                Check(holster.activeInHierarchy&&holster.transform.parent==animator.transform,"the holster stays drawn and parented across the controller swap");
            }
            Quaternion previousRotation = soldier.transform.rotation;
            var poseFlags = Get(soldier, "_poseFlags"); var previousFlags = Prop(poseFlags, "Value");
            Set(poseFlags, "m_InternalValue", (byte)1);
            try
            {
                foreach (int fps in new[] { 30, 60, 120 })
                {
                    animator.Rebind();animator.Play("StandingAimed",0,0);animator.SetBool("Aiming",true);
                    Set(soldier,"_lastCombatHitPoseAt",float.NegativeInfinity);
                    var aim=Get(soldier,"_aimPose");int ready=0,eligible=0;float nextDecision=0,blockedSince=-1,longest=0;string lastState=null;
                    for(int frame=0;frame<fps*30;frame++)
                    {
                        float now=frame/(float)fps,dt=1f/fps;
                        if(frame%fps==0)Call(soldier,"PresentRifleHit",false,now);
                        if(frame%Mathf.RoundToInt(fps*1.5f)==0)Call(soldier,"TriggerAnimationNetworked","Signal");
                        animator.SetBool("Crouched",now%6.5f<4.5f);
                        Call(aim,"Drive",true,true,soldier.transform.position+Vector3.forward*20+Vector3.up*2,dt,false,false);
                        animator.Update(dt);
                        string state = animator.GetCurrentAnimatorStateInfo(0).shortNameHash + "/" + string.Join(",", animator.GetCurrentAnimatorClipInfo(0).Select(x => x.clip.name)) + "/" + Prop(aim,"FireReadiness");
                        if (fps == 30 && state != lastState) { Debug.Log("READINESS_STATE t=" + now + " " + state); lastState = state; }
                        if(now<nextDecision)continue;nextDecision=now+.14f;eligible++;
                        if(Prop(aim,"FireReadiness").ToString()=="Ready") {ready++;blockedSince=-1;}
                        else {if(blockedSince<0)blockedSince=now;longest=Mathf.Max(longest,now-blockedSince);}
                    }
                    Debug.Log("READINESS fps="+fps+" ready="+ready+" eligible="+eligible+" fraction="+(ready/(float)eligible)+" longest="+longest);
                    Check(ready/(float)eligible>=.5f && longest<=2f,"bounded cosmetic interruption under hit/noise/crouch cadence");
                    soldier.transform.rotation=Quaternion.identity;float elapsed=0;
                    var nav=Prop(soldier,"Navigator");
                    while(Quaternion.Angle(soldier.transform.rotation,Quaternion.Euler(0,90,0))>.1f && elapsed<1)
                    {Call(nav,"FaceCombatPointAtStep",soldier.transform.position+Vector3.right*10,300f,1f/fps);elapsed+=1f/fps;}
                    Check(elapsed<=.35f*1.1f,"baton faces ninety degrees within the frame-rate-independent deadline");
                }
            }
            finally {Set(poseFlags,"m_InternalValue",previousFlags);soldier.transform.rotation=previousRotation;}
            var loader=assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader",true);
            var enemy=(EnemyType)AccessTools.Method(loader,"CreateBlacksiteSoldierEnemyType").Invoke(null,new object[]{prefab});
            Check(!enemy.disableAnimatorWhenFar,"Blacksite animation evaluation is not visibility-culled by native EnemyAI");UnityEngine.Object.DestroyImmediate(enemy);
            Check(warnings==0,"no invalid layer or missing-parameter warnings during 20 bidirectional swaps");
            Debug.Log("PASS actual controllers: 20 bidirectional swaps; Generic IK absent, restored Humanoid IK active; two footstep markers; a hidden hosted weapon model and a drawn holster keep their own writer's state and their parents across every rebind; native visibility culling disabled; zero invalid layer/parameter warnings.");
        }
        finally
        {
            Application.logMessageReceived-=capture;Set(soldier,"_animator",oldAnimator);Set(soldier,"_aimPose",oldAim);Set(soldier,"_headAnchor",oldHead);
            UnityEngine.Object.DestroyImmediate(visual);contracts.Unload(false);equipment.Unload(false);
        }
    }
}
