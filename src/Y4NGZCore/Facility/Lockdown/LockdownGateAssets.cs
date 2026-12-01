using System;
using BepInEx.Logging;
using UnityEngine;

namespace Y4NGZCompany.Facility.Lockdown
{
    /// <summary>
    /// What a gate owner hands Core through <see cref="LockdownGates.UseAssets"/>. Core loads no asset:
    /// it reads each delegate when it needs the value. <see cref="LogTag"/> is the tag gate lines print
    /// (<c>[&lt;tag&gt;]</c>, <c>[&lt;tag&gt;.Perf]</c>). <see cref="Prefab"/> returns null after reporting its own
    /// miss; <see cref="SlamClip"/> returns null until the owner's clip is loaded.
    /// </summary>
    internal sealed class LockdownGateAssets
    {
        internal LockdownGateAssets(
            int priority,
            string logTag,
            string bundleName,
            Func<ManualLogSource> log,
            Func<GameObject> prefab,
            Func<Material> fallbackDoorMaterial,
            Func<AudioClip> slamClip)
        {
            Priority = priority;
            LogTag = logTag;
            BundleName = bundleName;
            Log = log;
            Prefab = prefab;
            FallbackDoorMaterial = fallbackDoorMaterial;
            SlamClip = slamClip;
        }

        internal int Priority { get; }

        internal string LogTag { get; }

        internal string BundleName { get; }

        internal Func<ManualLogSource> Log { get; }

        internal Func<GameObject> Prefab { get; }

        internal Func<Material> FallbackDoorMaterial { get; }

        internal Func<AudioClip> SlamClip { get; }
    }
}
