using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
// Real Animator transitions queried by the built soldier aim component, not mocked state hashes.
public static class BlacksiteFirePoseChecks
{
    public static void Run(Assembly assembly)
    {
        const string path = "Assets/BlacksiteFirePoseFixture.controller";
        var go = new GameObject("FirePoseFixture");
        try
        {
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddLayer("Aim");
            var machine = controller.layers[0].stateMachine;
            foreach (var name in new[] { "StandingAimed", "StandingFire", "StandingPatrol", "Reload", "Hit", "Death" })
            {
                var clip = new AnimationClip();
                clip.SetCurve("", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0, 1, 0));
                AssetDatabase.AddObjectToAsset(clip, controller);
                var state = machine.AddState(name); state.motion = clip;
                if (name == "StandingAimed") machine.defaultState = state;
            }
            var animator = go.AddComponent<Animator>(); animator.runtimeAnimatorController = controller;
            var type = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAimPose", true);
            var pose = go.AddComponent(type);
            void Set(string name, object value) => AccessTools.Field(type, name).SetValue(pose, value);
            string Read() => AccessTools.Property(type, "FireReadiness").GetValue(pose).ToString();
            void Check(bool condition, string name) { if (!condition) throw new Exception(name); }
            Set("_animator", animator); Set("_engaged", true); Set("_poseWeight", 1f); Set("_aimLayer", 1); Set("_layerWeight", 1f);
            foreach (string from in new[] { "StandingAimed", "StandingFire", "StandingPatrol" })
            foreach (string to in new[] { "StandingAimed", "StandingFire", "StandingPatrol", "Reload", "Hit", "Death" })
            {
                animator.Play(from, 0, 0); animator.Update(0);
                animator.CrossFadeInFixedTime(to, .25f, 0); animator.Update(.01f);
                Check(animator.IsInTransition(0), "fixture must exercise a real crossfade");
                bool safe = to == "StandingAimed" || to == "StandingFire" || to == "StandingPatrol";
                Check((Read() == "Ready") == safe, "fire readiness through " + from + " -> " + to);
            }
            animator.Play("StandingAimed", 0, 0); animator.Update(0);
            Set("_releaseSupport", true); Check(Read() == "HandsBusy", "hands-busy still blocks fire"); Set("_releaseSupport", false);
            Set("_poseWeight", .5f); Check(Read() == "PoseBlending", "unfinished aim still blocks fire"); Set("_poseWeight", 1f);
            animator.Play("StandingPatrol", 0, 0); animator.Update(0); Set("_layerWeight", .5f);
            Check(Read() != "Ready", "unblended patrol aim overlay cannot fire");
            Debug.Log("PASS built fire readiness: aimed/recoil/patrol crossfades retain fire; reload/hit/death, busy hands and unfinished aim remain blocked.");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); AssetDatabase.DeleteAsset(path); }
    }
}
