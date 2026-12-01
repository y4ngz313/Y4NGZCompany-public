using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DunGen;
using Unity.Netcode;
using UnityEngine;

// Copied into the isolated Unity project by the native fixture runner, not compiled
// against CctvGameplayRegression's Unity stubs. All decisions run in the candidate DLLs.
public static class CameraDamageNativeChecks
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static;
    private const int MeleeMask = 1084754248;
    private static readonly Vector3 FixturePosition = new Vector3(4096f, 4096f, 4096f);
    private static readonly string[] AudioFiles =
    {
        "cctv_camera_hit.wav", "cctv_camera_break.wav", "radio_static_mx_1_loop.wav"
    };
    private const string SnapshotMessage = "Y4NGZCompany.CctvCameraShutdown.v2";
    private const string BreakRequestMessage = "Y4NGZCompany.CctvCameraBreakRequest.v1";
    // NGO's own non-public members: a host or join is the same NetworkManager with a new messaging manager.
    private static readonly MethodInfo SetSingleton = typeof(NetworkManager).GetProperty("Singleton", Members)?.GetSetMethod(true);
    private static readonly PropertyInfo Listening = typeof(NetworkManager).GetProperty("IsListening", Members);
    private static readonly PropertyInfo Messaging = typeof(NetworkManager).GetProperty("CustomMessagingManager", Members);
    private static readonly PropertyInfo ServerFlag = typeof(NetworkClient).GetProperty("IsServer", Members);
    private static readonly ConstructorInfo NewMessaging = typeof(CustomMessagingManager).GetConstructor(
        BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(NetworkManager) }, null);
    private static readonly FieldInfo NameLookup = typeof(CustomMessagingManager).GetField("m_MessageHandlerNameLookup64", Members);
    private static readonly FieldInfo Handlers = typeof(CustomMessagingManager).GetField("m_NamedMessageHandlers64", Members);

    public static IEnumerator Run(Assembly cctv, Assembly core, Action<string> record, Action<string> fail)
    {
        Context context = null;
        yield return Row("prerequisites", () => Prerequisites(cctv, core, value => context = value), record, fail);
        if (context == null)
            yield break;

        yield return Row("melee_hit_transform_and_rotating_head", () => MeleeAttachment(context, record), record, fail);
        yield return Row("hit_audio_flag_preserves_sparks", () => HitAudioFlag(context), record, fail);
        foreach (int health in new[] { 3, 6 })
        {
            foreach (int force in new[] { 1, 2, 3 })
            {
                int hp = health;
                int damage = force;
                yield return Row("hp" + hp + "_force" + damage,
                    () => DamageThreshold(context, hp, damage), record, fail);
            }
        }
        yield return Row("nonpositive_force_clamps_to_one", () => NonpositiveForce(context), record, fail);
        yield return Row("config_off_rejects_damage", () => ConfigOff(context), record, fail);
        yield return Row("refused_break_latch_real_time_retry", () => RefusedBreak(context, record), record, fail);
        yield return Row("shotgun_near_force3", () => Shotgun(context, 5f, 0f, true, false, 3), record, fail);
        yield return Row("shotgun_six_metre_boundary_force2", () => Shotgun(context, 6f, 0f, true, false, 2), record, fail);
        yield return Row("shotgun_far_force2", () => Shotgun(context, 20f, 0f, true, false, 2), record, fail);
        yield return Row("shotgun_outside_cone", () => Shotgun(context, 5f, 31f, true, false, 0), record, fail);
        yield return Row("shotgun_outside_range", () => Shotgun(context, 30.25f, 0f, true, false, 0), record, fail);
        yield return Row("shotgun_real_occluder", () => Shotgun(context, 5f, 0f, true, true, 0), record, fail);
        yield return Row("shotgun_nonowner", () => Shotgun(context, 5f, 0f, false, false, 0), record, fail);
        yield return Row("prebuilt_sparks_and_replicated_break_once", () => Sparks(context, record), record, fail);
        yield return Row("shutdown_handlers_follow_second_lobby", () => SecondLobby(context), record, fail);
    }

    private static IEnumerator Prerequisites(Assembly cctv, Assembly core, Action<Context> ready)
    {
        Require(cctv != null && core != null, "candidate assemblies are required");
        Require(Application.isPlaying, "native rows require Unity PlayMode");
        Require(StartOfRound.Instance != null && RoundManager.Instance != null && RoundManager.Instance.IsServer,
            "the existing native host fixture must be initialized");
        Require(NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening,
            "these isolated rows must not mutate a live network session");
        Require(LayerMask.NameToLayer("Props") >= 0, "the fixture must import the game's Props layer");
        Physics.SyncTransforms();
        Require(!Physics.CheckBox(FixturePosition, Vector3.one * 40f, Quaternion.identity, ~0,
            QueryTriggerInteraction.Collide), "camera-damage fixture region overlaps existing geometry");
        ready(new Context(cctv, core));
        yield break;
    }

    private static IEnumerator MeleeAttachment(Context context, Action<string> record)
    {
        using (var settings = new Settings(context, 6f))
        using (var world = new World(context, true))
        {
            Require(world.Hitbox.isTrigger, "camera hitbox must be a trigger");
            Require(world.Hitbox.gameObject.layer == LayerMask.NameToLayer("Props"), "hitbox is not on Props");
            Rigidbody body = world.Hitbox.GetComponent<Rigidbody>();
            Require(body != null && body.isKinematic && !body.useGravity, "hitbox must own a kinematic, gravity-free body");
            Require(world.Hitbox.attachedRigidbody == body, "hitbox inherited the dungeon parent's Rigidbody");
            Require(world.Breakable.gameObject == world.Hitbox.gameObject, "IHittable must share the collider object");
            Require(world.Hitbox.transform.parent == world.Head, "hitbox is not attached to the actual rotating head");
            Vector3 localCenter = world.Hitbox.transform.localPosition;
            MeshRenderer visibleHead = LargestMesh(world.Head);
            Require(visibleHead != null && visibleHead.enabled && visibleHead.gameObject.activeInHierarchy,
                "production visual has no visible head mesh");
            AssertMeleeRay(world, visibleHead);

            world.Root.transform.rotation = Quaternion.Euler(0f, 73f, 0f);
            world.Camera.transform.localRotation = Quaternion.Euler(17f, -36f, 0f);
            yield return null;
            yield return null;
            AssertMeleeRay(world, visibleHead);
            // Rotate the actual mesh-bearing pivot too, not a stand-in target transform.
            world.Head.localRotation *= Quaternion.Euler(-21f, 29f, 7f);
            IHittable meleeTarget = AssertMeleeRay(world, visibleHead);
            Require(Vector3.Distance(localCenter, world.Hitbox.transform.localPosition) < 0.001f,
                "hitbox moved relative to the rotating mesh");
            Require(meleeTarget.Hit(1, -world.Head.forward, null, false, -1),
                "real melee ray target rejected damage");
            Near(world.Health, 5f, "damage dispatched through RaycastHit.transform");

            // Keep the first request owner alive while the real async loader settles.
            // No clip injection: optional audio assertions only use decoded production files.
            float deadline = Time.realtimeSinceStartup + 10f;
            while (context.HasPendingAudio && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(!context.HasPendingAudio, "production audio loading did not settle within 10 seconds");
            AudioClip hit = Field<AudioClip>(world.Breakable, "_hitClip");
            AudioClip broken = Field<AudioClip>(world.Breakable, "_breakClip");
            AudioClip noise = Field<AudioClip>(world.Breakable, "_staticClip");
            if (hit != null && broken != null && noise != null)
            {
                Require(hit.name == "Y4NGZ_cctv_camera_hit" && broken.name == "Y4NGZ_cctv_camera_break" &&
                        noise.name == "Y4NGZ_radio_static_mx_1_loop", "decoded clip identities are incorrect");
                Require(hit != broken && hit != noise && broken != noise, "damage clips alias each other");
                AudioSource source = Field<AudioSource>(world.Breakable, "_hitSource");
                Require(source != null && !source.playOnAwake && !source.loop && source.spatialBlend == 1f &&
                        source.rolloffMode == AudioRolloffMode.Linear && source.dopplerLevel == 0f,
                    "damage source is not a non-autoplay, spatial one-shot source");
                record("CAMERA_DAMAGE audio_loaded_clip_identity_and_source_flags PASS");
            }
            else
            {
                record("CAMERA_DAMAGE_NOTE audio UNVERIFIED: real async loader did not supply all three clips; no fake clips used");
            }
        }
    }

    private static IEnumerator HitAudioFlag(Context context)
    {
        using (var simulation = new ParticleSimulationClock())
        using (var settings = new Settings(context, 6f))
        using (var world = new World(context, true))
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (context.HasPendingAudio && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(!context.HasPendingAudio, "production hit-audio loading did not settle within 10 seconds");
            // Cached clips can make the loader wait zero frames. Let Unity complete
            // the newly added AudioSource's first update before measuring playback.
            yield return null;
            AudioClip clip = Field<AudioClip>(world.Breakable, "_hitClip");
            AudioSource source = Field<AudioSource>(world.Breakable, "_hitSource");
            ParticleSystem sparks = Field<ParticleSystem>(world.Breakable, "_hitSparks");
            Require(clip != null && clip.name == "Y4NGZ_cctv_camera_hit" &&
                    clip.loadState == AudioDataLoadState.Loaded,
                "audio flag proof requires the real decoded hit clip");
            Require(source != null && source.isActiveAndEnabled && !AudioListener.pause,
                "audio flag proof requires an active, unpaused native AudioSource");
            Require(!source.isPlaying,
                "fresh camera hit AudioSource is playing; clip=" + (source.clip == null ? "null" : source.clip.name));
            Require(sparks != null && sparks.isStopped,
                "fresh camera hit sparks are not stopped; playing=" + (sparks != null && sparks.isPlaying) +
                " particles=" + (sparks == null ? -1 : sparks.particleCount));

            IHittable target = (IHittable)world.Breakable;
            Require(target.Hit(1, Vector3.back, null, false, -1), "silent hit was rejected");
            Near(world.Health, 5f, "silent hit damage");
            Require(!source.isPlaying, "playHitSFX=false started hit audio");
            Require(sparks.isPlaying, "playHitSFX=false suppressed hit sparks");
            yield return null;
            Require(!source.isPlaying, "playHitSFX=false started hit audio on the next frame");
            Require(sparks.particleCount > 0, "silent hit emitted no native spark particles");
            world.AssertBroken(false, true);

            // Same healthy camera, source and decoded clip: the positive branch must
            // demonstrate real playback, so an inert/headless audio backend cannot
            // make the suppression assertion pass vacuously.
            Require(target.Hit(1, Vector3.back, null, true, -1), "audible hit was rejected");
            Near(world.Health, 4f, "audible hit damage");
            Require(Field<AudioSource>(world.Breakable, "_hitSource") == source,
                "audible hit replaced the source used by the silent hit");
            bool observedPlaying = source.isPlaying;
            Require(sparks.isPlaying, "playHitSFX=true suppressed hit sparks");
            yield return null;
            Require(observedPlaying || source.isPlaying,
                "playHitSFX=true playback was not observed; missing playback or unavailable native audio backend");
            Require(sparks.particleCount > 0, "audible hit emitted no native spark particles");
            world.AssertBroken(false, true);
        }
    }

    private static IHittable AssertMeleeRay(World world, MeshRenderer visibleHead)
    {
        Physics.SyncTransforms();
        MeshFilter mesh = visibleHead.GetComponent<MeshFilter>();
        Require(mesh != null && mesh.sharedMesh != null, "head renderer has no real mesh");
        Vector3 meshCenter = mesh.transform.TransformPoint(mesh.sharedMesh.bounds.center);
        Require(Vector3.Distance(world.Hitbox.ClosestPoint(meshCenter), meshCenter) < 0.02f,
            "visible head centre lies outside its hitbox");
        Vector3 origin = meshCenter + world.Head.forward * 2f;
        Require(Physics.Raycast(origin, -world.Head.forward, out RaycastHit hit, 3f, MeleeMask,
            QueryTriggerInteraction.Collide), "vanilla melee mask missed the real camera trigger");
        Require(hit.collider == world.Hitbox && hit.transform == world.Breakable.transform,
            "RaycastHit.transform resolved an ancestor instead of the camera IHittable");
        IHittable target = hit.transform.GetComponent<IHittable>();
        Require(ReferenceEquals(target, world.Breakable),
            "vanilla IHittable lookup on RaycastHit.transform did not resolve the camera");
        bool ignoredHit = Physics.Raycast(origin, -world.Head.forward, out RaycastHit ignored, 3f, MeleeMask,
            QueryTriggerInteraction.Ignore);
        Require(!ignoredHit || ignored.collider != world.Hitbox, "ignore-trigger geometry queries hit the camera");
        return target;
    }

    private static IEnumerator DamageThreshold(Context context, int health, int force)
    {
        using (var settings = new Settings(context, health))
        using (var world = new World(context, true))
        {
            int hits = (health + force - 1) / force;
            for (int index = 1; index <= hits; index++)
            {
                Require(world.Hit(force), "hit was rejected before the expected break");
                Near(world.Health, health - index * force, "HP after accepted hit");
                world.AssertBroken(index == hits, true);
            }
            float afterBreak = world.Health;
            Require(!world.Hit(force), "already-broken camera accepted another hit");
            Near(world.Health, afterBreak, "already-broken hit changed HP");
            Require(!Field<ParticleSystem>(world.Breakable, "_hitSparks").isPlaying,
                "already-broken hit restarted normal sparks");
        }
        yield break;
    }

    private static IEnumerator NonpositiveForce(Context context)
    {
        using (var settings = new Settings(context, 3f))
        using (var world = new World(context, true))
        {
            Require(world.Hit(0), "zero-force hit was rejected");
            Near(world.Health, 2f, "zero force must remove one HP");
            world.AssertBroken(false, true);
            Require(world.Hit(-5), "negative-force hit was rejected");
            Near(world.Health, 1f, "negative force must remove one HP");
            world.AssertBroken(false, true);
            Require(world.Hit(0), "final clamped hit was rejected");
            world.AssertBroken(true, true);
        }
        yield break;
    }

    private static IEnumerator ConfigOff(Context context)
    {
        using (var settings = new Settings(context, 3f))
        using (var world = new World(context, true))
        {
            settings.SetBreakable(false);
            Require(!world.Hit(3), "disabled config accepted physical damage");
            Near(world.Health, 3f, "disabled config changed HP");
            Require(!Field<bool>(world.Breakable, "_breakRequested"), "disabled hit latched a request");
            Require(!Field<ParticleSystem>(world.Breakable, "_hitSparks").isPlaying,
                "disabled hit played sparks");
            world.AssertBroken(false, true);
            settings.SetBreakable(true);
            Require(world.Hit(1), "re-enabled config still refused damage");
            Near(world.Health, 2f, "re-enabled hit damage");
        }
        yield break;
    }

    private static IEnumerator RefusedBreak(Context context, Action<string> record)
    {
        using (var settings = new Settings(context, 3f))
        using (var world = new World(context, false))
        {
            Require(Call(context.Registry, "Find", world.Camera) == null, "refusal camera unexpectedly registered");
            Require(world.Hit(3), "initial lethal hit was rejected");
            Require(Field<bool>(world.Breakable, "_breakRequested"), "refused request did not latch");
            Require(context.Set(context.Shutdown, "RejectionLoggedIndices").Contains(world.Index),
                "real shutdown path did not reject the unregistered camera");
            world.AssertBroken(false, false);
            float requestedAt = Field<float>(world.Breakable, "_breakRequestedAt");
            int firstFrame = Time.frameCount;
            yield return null;
            Require(Time.unscaledTime < requestedAt + 4f, "fixture frame exceeded the latch window");
            Require(!world.Hit(1), "pending request accepted a hit before four seconds");
            Near(world.Health, 0f, "pending rejection changed HP");
            Near(Field<float>(world.Breakable, "_breakRequestedAt"), requestedAt, "pending hit reset the deadline");
            float watchdog = Time.realtimeSinceStartup + 12f;
            while (Time.unscaledTime < requestedAt + 4.05f && Time.realtimeSinceStartup < watchdog)
                yield return null;
            Require(Time.unscaledTime >= requestedAt + 4.05f && Time.frameCount > firstFrame,
                "real Unity frames did not advance beyond the latch deadline");
            Require(world.Hit(1), "expired refusal latch did not permit retry");
            Near(world.Health, 0f, "retry did not restore one HP before applying damage");
            Require(Field<float>(world.Breakable, "_breakRequestedAt") >= requestedAt + 4f,
                "retry did not issue a fresh production break request");
            Require(context.Set(context.Breakable, "LatchTimeoutLoggedIndices").Contains(world.Index),
                "production timeout path was not reached");
            world.AssertBroken(false, false);
            record("CAMERA_DAMAGE_DETAIL latch_elapsed=" + (Time.unscaledTime - requestedAt).ToString("F3") +
                   " frames=" + (Time.frameCount - firstFrame));
        }
    }

    private static IEnumerator Shotgun(Context context, float distance, float angle, bool owner, bool occluded, int damage)
    {
        using (var settings = new Settings(context, 6f))
        using (var world = new World(context, true))
        {
            // Inactive vanilla subclass avoids unrelated GrabbableObject lifecycle. Only
            // NGO's ownership fixture input is seeded; the production owner gate still runs.
            GameObject gunObject = new GameObject("CameraDamageShotgun");
            gunObject.SetActive(false);
            gunObject.transform.SetParent(world.Root.transform, false);
            ShotgunItem gun = gunObject.AddComponent<CameraDamageFixtureShotgun>();
            FieldInfo ownerField = typeof(NetworkBehaviour).GetField("<IsOwner>k__BackingField", Members);
            Require(ownerField != null, "NGO IsOwner backing field was not found");
            ownerField.SetValue(gun, owner);
            Require(gun.IsOwner == owner, "native ownership input was not applied");
            Require(gun.playerHeldBy == null, "fixture must also exercise owner gunfire without a player holder");
            Physics.SyncTransforms();
            Vector3 point = (Vector3)Property(world.Breakable, "WorldHitPoint");
            Vector3 muzzle = point + Vector3.forward * distance;
            Vector3 forward = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.back;
            int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            Require((mask & 1) != 0, "vanilla world occlusion mask must include Default");
            BoxCollider blocker = null;
            if (occluded)
            {
                GameObject wall = new GameObject("CameraDamageShotBlocker");
                wall.transform.SetParent(world.Root.transform, false);
                wall.transform.position = (muzzle + point) * 0.5f;
                blocker = wall.AddComponent<BoxCollider>();
                blocker.size = new Vector3(2f, 2f, 0.25f);
            }
            Physics.SyncTransforms();
            bool blocked = Physics.Linecast(muzzle, point, out RaycastHit obstruction, mask,
                QueryTriggerInteraction.Ignore);
            Require(blocked == occluded && (!occluded || obstruction.collider == blocker),
                "shot fixture's real linecast did not match its intended occlusion");
            Near(Vector3.Distance(muzzle, point), distance, "shot range input");
            Call(context.Shotgun, "TryHitCameras", gun, muzzle, forward);
            Near(world.Health, 6f - damage, "production shotgun damage");
            world.AssertBroken(false, true);
            if (damage == 0)
            {
                // A positive control on the same camera proves rejection was not a
                // missing registry member, broken method invocation or inert component.
                ownerField.SetValue(gun, true);
                if (blocker != null)
                    UnityEngine.Object.DestroyImmediate(blocker.gameObject);
                Physics.SyncTransforms();
                Call(context.Shotgun, "TryHitCameras", gun, point + Vector3.forward * 5f, Vector3.back);
                Near(world.Health, 3f, "shotgun positive control after rejection");
            }
        }
        yield break;
    }

    private static IEnumerator Sparks(Context context, Action<string> record)
    {
        using (var simulation = new ParticleSimulationClock())
        using (var settings = new Settings(context, 6f))
        using (var world = new World(context, true))
        {
            ParticleSystem normal = Field<ParticleSystem>(world.Breakable, "_hitSparks");
            ParticleSystem broken = Field<ParticleSystem>(world.Breakable, "_breakSparks");
            Require(normal != null && broken != null && normal != broken, "distinct sparks were not prebuilt");
            Require(normal.transform.parent == world.Head && broken.transform.parent == world.Head,
                "sparks are not parented to the real mesh pivot");
            Require(!normal.main.playOnAwake && !broken.main.playOnAwake && normal.isStopped && broken.isStopped,
                "prebuilt sparks started before damage");
            Require(!normal.main.loop && !broken.main.loop, "damage bursts must not loop");
            Require(normal.emission.burstCount == 1 && broken.emission.burstCount == 1,
                "sparks must have one finite emission burst");
            float smallCount = normal.emission.GetBurst(0).count.constantMax;
            float largeCount = broken.emission.GetBurst(0).count.constantMax;
            Require(smallCount > 0f && largeCount > smallCount &&
                    broken.main.startSize.constantMax > normal.main.startSize.constantMax &&
                    broken.main.startSpeed.constantMax > normal.main.startSpeed.constantMax &&
                    broken.shape.radius > normal.shape.radius,
                "builder scale two did not produce a larger burst");
            Material shared = normal.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Require(shared != null && shared == broken.GetComponent<ParticleSystemRenderer>().sharedMaterial,
                "spark bursts do not reuse their shared material");
            record("CAMERA_DAMAGE_NOTE material_shader=" + shared.shader.name +
                   " rendered_additive_blending=UNVERIFIED; requires HDRP presentation proof");
            Require(world.Hit(1), "normal spark hit was rejected");
            Require(normal.isPlaying && !broken.isPlaying, "accepted hit did not select normal sparks");
            yield return null;
            Require(normal.particleCount > 0, "normal sparks emitted no native particles");
            Require((bool)Call(context.Breakable, "ApplyReplicatedBreak", world.Camera),
                "replicated break did not find the attached camera");
            world.AssertBroken(true, false);
            Require(!normal.isPlaying && broken.isPlaying, "replicated break did not replace normal sparks");
            yield return null;
            Require(broken.particleCount > normal.particleCount && broken.particleCount > 0,
                "replicated break emitted no native burst");
            float deadline = Time.realtimeSinceStartup + 3f;
            while ((broken.isPlaying || broken.particleCount != 0) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(!broken.isPlaying && broken.particleCount == 0, "break burst did not finish on real frames");
            Require((bool)Call(context.Breakable, "ApplyReplicatedBreak", world.Camera),
                "repeat snapshot could not find the existing broken camera");
            Require(!broken.isPlaying && broken.particleCount == 0, "repeat break snapshot restarted sparks");
            yield return null;
            Require(!broken.isPlaying && broken.particleCount == 0, "repeat break emitted particles on the next frame");
            record("CAMERA_DAMAGE_DETAIL sparks_bursts=" + smallCount + "/" + largeCount +
                   " shader=" + shared.shader.name + " visual_quality=UNVERIFIED");
        }
    }

    // A host or join gives the same NetworkManager a new CustomMessagingManager. Tick, the per-frame
    // registration point, must move both shutdown handlers onto the new one, and the handlers in its
    // tables must apply the host's snapshot on a client and a client's break request on the host.
    // Payloads follow the wire layout: a snapshot is int disabledCount, the disabled indices, int
    // brokenCount, the broken indices; a break request is one int camera index. The fixture
    // NetworkManager sits on an inactive object (no Awake or OnDestroy) and never starts, so the
    // break request runs with its messaging manager removed: the host's answering snapshot finds
    // no messaging manager and stays off NGO's unstarted transport.
    private static IEnumerator SecondLobby(Context context)
    {
        Require(SetSingleton != null && Listening != null && Messaging != null && ServerFlag != null &&
                NewMessaging != null && NameLookup != null && Handlers != null,
            "this Unity.Netcode has no Singleton, IsListening, CustomMessagingManager or NetworkClient.IsServer setter, " +
            "no CustomMessagingManager(NetworkManager) constructor or no 64-bit name and handler tables");
        using (var settings = new Settings(context, 3f))
        using (var world = new World(context, true))
        {
            int disabledIndex = context.AllocateIndex();
            int brokenIndex = context.AllocateIndex();
            HashSet<int> disabled = context.Set(context.Shutdown, "DisabledIndices");
            HashSet<int> broken = context.Set(context.Shutdown, "BrokenIndices");
            NetworkManager savedSingleton = NetworkManager.Singleton;
            Action restoreStatics = SnapshotStatics(context.Shutdown);
            var host = new GameObject("CameraDamageSecondLobby");
            host.SetActive(false);
            try
            {
                disabled.Clear();
                broken.Clear();
                var network = host.AddComponent<NetworkManager>();
                Listening.SetValue(network, true);
                SetSingleton.Invoke(null, new object[] { network });
                CustomMessagingManager first = Lobby(network);
                Call(context.Shutdown, "Tick");
                RequireHandlers(first, "on the first messaging manager");
                CustomMessagingManager second = Lobby(network);
                Call(context.Shutdown, "Tick");
                RequireHandlers(second, "on a second messaging manager of the same NetworkManager");
                Require(Handler(first, SnapshotMessage) == null && Handler(first, BreakRequestMessage) == null,
                    "the first messaging manager still maps a shutdown handler after the second lobby registered");

                Deliver(Handler(second, SnapshotMessage), NetworkManager.ServerClientId, 1, disabledIndex, 1, brokenIndex);
                Require(disabled.Count == 1 && disabled.Contains(disabledIndex) && broken.Count == 1 && broken.Contains(brokenIndex),
                    "the second lobby's snapshot handler did not apply the host's snapshot on a client");

                ServerFlag.SetValue(network.LocalClient, true);
                Messaging.SetValue(network, null);
                Require(network.IsServer, "the fixture NetworkManager did not take the server flag");
                Deliver(Handler(second, BreakRequestMessage), 1UL, world.Index);
                Require(broken.Contains(world.Index),
                    "the second lobby's break-request handler did not break the registered camera on the host");
                world.AssertBroken(true, true);
            }
            finally
            {
                SetSingleton.Invoke(null, new object[] { savedSingleton });
                restoreStatics();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
        yield break;
    }

    // What a host or join does to the messaging manager: a new one on the same NetworkManager.
    private static CustomMessagingManager Lobby(NetworkManager network)
    {
        var messaging = (CustomMessagingManager)NewMessaging.Invoke(new object[] { network });
        Messaging.SetValue(network, messaging);
        Require(NetworkManager.Singleton == network && network.IsListening && network.CustomMessagingManager == messaging &&
                !network.IsServer, "the fixture NetworkManager is not the listening non-server singleton holding the new messaging manager");
        return messaging;
    }

    private static void RequireHandlers(CustomMessagingManager messaging, string where)
    {
        var missing = new List<string>();
        foreach (string name in new[] { SnapshotMessage, BreakRequestMessage })
            if (Handler(messaging, name) == null)
                missing.Add(name);
        Require(missing.Count == 0,
            where + ", CctvCameraShutdownSync.Tick registered no handler for " + string.Join(", ", missing));
    }

    // The handler the messaging manager's own 64-bit tables map the name to, or null.
    private static CustomMessagingManager.HandleNamedMessageDelegate Handler(CustomMessagingManager messaging, string name)
    {
        var handlers = (IDictionary)Handlers.GetValue(messaging);
        foreach (DictionaryEntry entry in (IDictionary)NameLookup.GetValue(messaging))
            if (name.Equals(entry.Value) && handlers.Contains(entry.Key))
                return (CustomMessagingManager.HandleNamedMessageDelegate)handlers[entry.Key];
        return null;
    }

    // Hands the handler what a peer sends: the ints in order, from that sender.
    private static void Deliver(CustomMessagingManager.HandleNamedMessageDelegate handler, ulong sender, params int[] values)
    {
        using (var writer = new FastBufferWriter(sizeof(int) * values.Length, Unity.Collections.Allocator.Temp))
        {
            foreach (int value in values)
                writer.WriteValueSafe(value);
            using (var reader = new FastBufferReader(writer, Unity.Collections.Allocator.Temp))
                handler(sender, reader);
        }
    }

    // Every static field of the type as it is now: a set keeps its entries and an object of ours (a
    // message registration) keeps its own fields. The returned action puts all of it back.
    private static Action SnapshotStatics(Type type)
    {
        var restores = new List<Action>();
        foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (field.IsLiteral)
                continue;
            object value = field.GetValue(null);
            if (!field.IsInitOnly)
                restores.Add(() => field.SetValue(null, value));
            if (value is HashSet<int> set)
            {
                var entries = new List<int>(set);
                restores.Add(() => { set.Clear(); set.UnionWith(entries); });
            }
            else if (value != null && !(value is UnityEngine.Object) && value.GetType().Namespace?.StartsWith("Y4NGZ") == true)
            {
                foreach (FieldInfo inner in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (inner.IsInitOnly)
                        continue;
                    object held = inner.GetValue(value);
                    restores.Add(() => inner.SetValue(value, held));
                }
            }
        }
        return () => { foreach (Action restore in restores) restore(); };
    }

    private sealed class Context
    {
        internal readonly Type Camera;
        internal readonly Type Visual;
        internal readonly Type Breakable;
        internal readonly Type Registry;
        internal readonly Type Shutdown;
        internal readonly Type Shotgun;
        internal readonly Type AudioLoader;
        internal readonly object Config;
        private int _nextIndex = 1000000;

        internal Context(Assembly cctv, Assembly core)
        {
            Camera = cctv.GetType("Y4NGZCompany.Facility.Cameras.CCTVCamera", true);
            Visual = cctv.GetType("Y4NGZCompany.Facility.Cameras.CCTVCameraVisual", true);
            Breakable = cctv.GetType("Y4NGZCompany.Facility.Cameras.CctvBreakableCamera", true);
            Registry = cctv.GetType("Y4NGZCompany.Facility.Security.CctvSecurityCameraRegistry", true);
            Shutdown = cctv.GetType("Y4NGZCompany.Facility.Security.CctvCameraShutdownSync", true);
            Shotgun = cctv.GetType("Y4NGZCompany.Facility.Cameras.CctvShotgunCameraPatch", true);
            AudioLoader = core.GetType("Y4NGZCompany.Facility.Shared.FacilityAudioClipLoader", true);
            Config = Read(cctv.GetType("Y4NGZCompany.Bootstrap.SurveillanceBootstrap", true), null, "Config");
            Require(Config != null, "native fixture has not bound real CCTV config");
        }

        internal HashSet<int> Set(Type type, string name)
        {
            return (HashSet<int>)type.GetField(name, Members).GetValue(null);
        }

        internal int AllocateIndex()
        {
            IDictionary breakables = (IDictionary)Breakable.GetField("BreakablesByIndex", Members).GetValue(null);
            int index = _nextIndex++;
            Require(!breakables.Contains(index) && !Set(Shutdown, "BrokenIndices").Contains(index) &&
                    !Set(Shutdown, "DisabledIndices").Contains(index) &&
                    !Set(Shutdown, "RejectionLoggedIndices").Contains(index) &&
                    !Set(Breakable, "LatchTimeoutLoggedIndices").Contains(index), "fixture camera index collision");
            foreach (object state in (IEnumerable)Read(Registry, null, "RegisteredCameras"))
                Require((int)Read(state.GetType(), state, "CameraIndex") != index, "registered camera index collision");
            return index;
        }

        internal bool HasPendingAudio
        {
            get
            {
                IDictionary pending = (IDictionary)AudioLoader.GetField("Pending", Members).GetValue(null);
                foreach (string file in AudioFiles)
                    if (pending.Contains(file)) return true;
                return false;
            }
        }
    }

    private sealed class Settings : IDisposable
    {
        private readonly object _health;
        private readonly object _breakable;
        private readonly object _visuals;
        private readonly object _oldHealth;
        private readonly object _oldBreakable;
        private readonly object _oldVisuals;

        internal Settings(Context context, float health)
        {
            _health = Read(context.Config.GetType(), context.Config, "CameraHealth");
            _breakable = Read(context.Config.GetType(), context.Config, "BreakableCameras");
            _visuals = Read(context.Config.GetType(), context.Config, "PhysicalCameraVisualsEnabled");
            Require(!(bool)Property(_health, "ValueOverridden") && !(bool)Property(_breakable, "ValueOverridden"),
                "fixture requires host-local config, not remote overridden values");
            _oldHealth = Property(_health, "LocalValue");
            _oldBreakable = Property(_breakable, "LocalValue");
            _oldVisuals = Property(_visuals, "Value");
            try
            {
                SetProperty(_health, "LocalValue", health);
                SetBreakable(true);
                SetProperty(_visuals, "Value", true);
                Near((float)Property(_health, "Value"), health, "effective camera health config");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void SetBreakable(bool value)
        {
            SetProperty(_breakable, "LocalValue", value);
            Require((bool)Property(_breakable, "Value") == value, "effective breakable config did not change");
        }

        public void Dispose()
        {
            try { SetProperty(_health, "LocalValue", _oldHealth); }
            finally
            {
                try { SetProperty(_breakable, "LocalValue", _oldBreakable); }
                finally { SetProperty(_visuals, "Value", _oldVisuals); }
            }
        }
    }

    private sealed class ParticleSimulationClock : IDisposable
    {
        private readonly float _previous = Time.captureDeltaTime;

        internal ParticleSimulationClock()
        {
            // A slow editor frame can outlive the entire spark burst. Advance Unity's
            // real particle simulation at a fixed step, without injecting particles.
            Time.captureDeltaTime = 1f / 60f;
        }

        public void Dispose() => Time.captureDeltaTime = _previous;
    }

    private sealed class World : IDisposable
    {
        private readonly Context _context;
        internal readonly int Index;
        internal readonly GameObject Root;
        internal Component Camera;
        internal Component Breakable;
        internal Transform Head;
        internal BoxCollider Hitbox;

        internal World(Context context, bool register)
        {
            _context = context;
            Index = context.AllocateIndex();
            Root = new GameObject("CameraDamageNativeWorld_" + Index);
            try
            {
                Root.transform.position = FixturePosition;
                Tile tile = Root.AddComponent<Tile>();
                Rigidbody parentBody = Root.AddComponent<Rigidbody>();
                parentBody.isKinematic = true;
                parentBody.useGravity = false;
                GameObject wall = new GameObject("CameraDamageMountWall");
                wall.transform.SetParent(Root.transform, false);
                wall.transform.localPosition = new Vector3(0f, 0f, -0.55f);
                BoxCollider support = wall.AddComponent<BoxCollider>();
                support.size = new Vector3(3f, 3f, 0.1f);
                GameObject holder = new GameObject("CameraDamageInteriorHolder");
                holder.transform.SetParent(Root.transform, false);
                Camera = holder.AddComponent(context.Camera);
                // Scan-node Start is outside this contract. Visuals and damage behaviours
                // remain enabled and use Unity's actual LateUpdate/coroutine scheduling.
                ((Behaviour)Camera).enabled = false;
                SetProperty(Camera, "CameraIndex", Index);
                SetProperty(Camera, "OwningTile", tile);
                SetProperty(Camera, "DisplayLabel", "Native damage " + Index);
                UnityEngine.Camera feed = holder.AddComponent<UnityEngine.Camera>();
                feed.enabled = false;
                SetProperty(Camera, "Cam", feed);
                SetProperty(Camera, "PlacementSurfaceNormal", Vector3.forward);
                context.Camera.GetField("PlacementSurfaceDistanceM", Members).SetValue(Camera, 0.5f);
                Physics.SyncTransforms();
                Require(Physics.Raycast(holder.transform.position, Vector3.back, out RaycastHit mount, 1f, ~0,
                    QueryTriggerInteraction.Ignore) && mount.collider == support, "fixture has no real mounting wall");
                Require((bool)Property(Camera, "IsInteriorFeed"), "fixture camera is not an actual interior feed");
                if (register)
                    Call(context.Registry, "RegisterSupplementaryCamera", Camera);
                Call(context.Visual, "AttachTo", Camera);
                Call(context.Visual, "BuildNow", Camera);
                Head = (Transform)Call(context.Visual, "TryGetRotatingHead", Camera);
                Require(Head != null, "production visual build did not produce a rotating head");
                Breakable = Head.GetComponentInChildren(context.Breakable, true);
                Require(Breakable != null, "production visual did not attach a breakable camera");
                Hitbox = Breakable.GetComponent<BoxCollider>();
                Require(Hitbox != null, "production breakable has no BoxCollider");
                Physics.SyncTransforms();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal float Health => Field<float>(Breakable, "_health");

        internal bool Hit(int force)
        {
            return ((IHittable)Breakable).Hit(force, Vector3.back, null, false, -1);
        }

        internal void AssertBroken(bool expected, bool checkHostSnapshot)
        {
            Require(Field<bool>(Breakable, "_broken") == expected, "local broken state disagrees with expected damage");
            Require((bool)Property(Camera, "IsSecurityBroken") == expected, "holder broken state disagrees");
            Require((bool)Call(_context.Registry, "IsCameraBroken", Camera) == expected,
                "security registry broken state disagrees");
            if (checkHostSnapshot)
                Require(_context.Set(_context.Shutdown, "BrokenIndices").Contains(Index) == expected,
                    "real host shutdown snapshot does not match damage state");
        }

        public void Dispose()
        {
            try
            {
                if (!ReferenceEquals(Camera, null))
                    Call(_context.Registry, "UnregisterCamera", Camera);
            }
            finally
            {
                try
                {
                    // Never ResetRound here: the enclosing spawn fixture owns its cameras.
                    _context.Set(_context.Shutdown, "BrokenIndices").Remove(Index);
                    _context.Set(_context.Shutdown, "DisabledIndices").Remove(Index);
                    _context.Set(_context.Shutdown, "RejectionLoggedIndices").Remove(Index);
                    _context.Set(_context.Breakable, "LatchTimeoutLoggedIndices").Remove(Index);
                }
                finally
                {
                    try
                    {
                        // Let visual teardown unregister its renderers/head while its
                        // holder is still alive, before destroying the entire tile.
                        if (Camera != null)
                        {
                            Component visual = Camera.GetComponent(_context.Visual);
                            if (visual != null)
                                UnityEngine.Object.DestroyImmediate(visual);
                        }
                    }
                    finally
                    {
                        if (Root != null)
                            UnityEngine.Object.DestroyImmediate(Root);
                        // Destroy order may destroy the holder before the hitbox's OnDestroy.
                        ((IDictionary)_context.Breakable.GetField("BreakablesByIndex", Members).GetValue(null)).Remove(Index);
                        Physics.SyncTransforms();
                    }
                }
            }
        }
    }

    private static MeshRenderer LargestMesh(Transform root)
    {
        MeshRenderer result = null;
        float largest = -1f;
        foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            Vector3 size = renderer.bounds.size;
            float volume = size.x * size.y * size.z;
            if (volume > largest)
            {
                largest = volume;
                result = renderer;
            }
        }
        return result;
    }

    private static IEnumerator Row(string name, Func<IEnumerator> body, Action<string> record, Action<string> fail)
    {
        IEnumerator iterator = null;
        Exception error = null;
        try { iterator = body(); }
        catch (Exception ex) { error = ex; }
        while (error == null && iterator != null)
        {
            bool next = false;
            try { next = iterator.MoveNext(); }
            catch (Exception ex) { error = ex; }
            if (!next || error != null)
                break;
            yield return iterator.Current;
        }
        try { (iterator as IDisposable)?.Dispose(); }
        catch (Exception ex) { error = error ?? ex; }
        if (error == null)
        {
            record("CAMERA_DAMAGE " + name + " PASS");
        }
        else
        {
            while (error is TargetInvocationException && error.InnerException != null)
                error = error.InnerException;
            string message = "CAMERA_DAMAGE " + name + " FAIL " + error.GetType().Name + ": " + error.Message;
            record(message);
            fail(message);
        }
    }

    private static object Call(Type type, string name, params object[] arguments)
    {
        MethodInfo method = type.GetMethod(name, Members);
        if (method == null) throw new MissingMethodException(type.FullName, name);
        return method.Invoke(null, arguments);
    }

    private static object Read(Type type, object target, string name)
    {
        FieldInfo field = type.GetField(name, Members);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, Members);
        if (property == null) throw new MissingMemberException(type.FullName, name);
        return property.GetValue(target);
    }

    private static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, Members).GetValue(target);
    }

    private static object Property(object target, string name)
    {
        return target.GetType().GetProperty(name, Members).GetValue(target);
    }

    private static void SetProperty(object target, string name, object value)
    {
        target.GetType().GetProperty(name, Members).SetValue(target, value);
    }

    private static void Near(float actual, float expected, string label)
    {
        Require(Mathf.Abs(actual - expected) < 0.005f, label + ": expected " + expected + ", got " + actual);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

// Like the enclosing spawn fixture's vanilla subclasses, this provides an
// editor-attachable script without replacing ShotgunItem or its ownership getter.
public sealed class CameraDamageFixtureShotgun : ShotgunItem
{
}
