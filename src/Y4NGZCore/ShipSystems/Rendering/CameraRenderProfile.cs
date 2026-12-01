using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Y4NGZCompany.ShipSystems.Rendering
{
    /// <summary>
    /// The one writer of a camera's HDRP <c>customRenderingSettings</c>,
    /// <c>renderingPathCustomFrameSettings</c> and <c>renderingPathCustomFrameSettingsOverrideMask</c>
    /// for every Y4NGZ plugin (#1219 G2).
    /// </summary>
    /// <remarks>
    /// <para>Each field a camera's settings are touched on is layered: the camera's original bit and
    /// override-mask bit, captured on first touch; the owner's profile value
    /// (<see cref="ApplyProfile"/>, <see cref="ApplyFeedProfile(Camera, bool, bool, bool)"/>); and a ref-counted lease value
    /// (<see cref="TryAcquireFrameSetting"/>). The written value is the lease's while any lease holds
    /// the field, else the profile's, else the original, which is written back and forgotten. So leases
    /// from different plugins coexist, a profile converted to another restores the fields the new one
    /// no longer covers, and releasing everything leaves the camera as it was found.</para>
    ///
    /// <para>A <see cref="CameraRenderRole.Feed"/> camera refuses settings leases: a feed effect is an
    /// overlay (<see cref="TryBeginOverlay"/>) composited after the feed renders, which writes nothing
    /// but lets a feed-health guard observe its start and <see cref="Revoke"/> it.</para>
    ///
    /// <para>Lives in Core so LethalCCTV and Contracted share the counts without referencing each other.
    /// Entries die with the camera through <see cref="CameraRenderProfileOwner"/>.</para>
    /// </remarks>
    internal static class CameraRenderProfile
    {
        private static readonly FrameSettingsField[] UnlitFields =
        {
            FrameSettingsField.Postprocess,
            FrameSettingsField.CustomPostProcess,
            FrameSettingsField.AfterPostprocess,
            FrameSettingsField.ExposureControl,
            FrameSettingsField.Volumetrics
        };

        private static readonly FrameSettingsField[] UiCompositorFields =
        {
            FrameSettingsField.Postprocess,
            FrameSettingsField.CustomPostProcess,
            FrameSettingsField.AfterPostprocess,
            FrameSettingsField.ExposureControl,
            FrameSettingsField.Volumetrics,
            FrameSettingsField.ShadowMaps,
            FrameSettingsField.ContactShadows,
            FrameSettingsField.ScreenSpaceShadows,
            FrameSettingsField.SSR,
            FrameSettingsField.SSAO,
            FrameSettingsField.SSGI,
            FrameSettingsField.Decals,
            FrameSettingsField.CustomPass,
            FrameSettingsField.MotionVectors,
            FrameSettingsField.ReflectionProbe,
            FrameSettingsField.PlanarProbe,
            FrameSettingsField.SubsurfaceScattering,
            FrameSettingsField.Distortion,
            FrameSettingsField.Refraction
        };

        // The CCTV strip set. TransparentObjects stays on: some enemies and items use transparent or
        // cutout HDRP materials and vanished from feeds without it. AtmosphericScattering stays on so
        // dungeon fog still reads. ShadowMaps, SSAO and Volumetrics are the owner's choices.
        private static readonly FrameSettingsField[] FeedStrippedFields =
        {
            FrameSettingsField.Postprocess,
            FrameSettingsField.CustomPostProcess,
            FrameSettingsField.AfterPostprocess,
            FrameSettingsField.ContactShadows,
            FrameSettingsField.ScreenSpaceShadows,
            FrameSettingsField.SSR,
            FrameSettingsField.SSGI,
            FrameSettingsField.Decals,
            FrameSettingsField.CustomPass,
            FrameSettingsField.MotionVectors,
            FrameSettingsField.ReflectionProbe,
            FrameSettingsField.PlanarProbe,
            FrameSettingsField.ExposureControl,
            FrameSettingsField.SubsurfaceScattering,
            FrameSettingsField.Distortion,
            FrameSettingsField.Refraction
        };

        private static readonly Dictionary<Camera, CameraState> States = new Dictionary<Camera, CameraState>();
        private static readonly List<Camera> PruneBuffer = new List<Camera>();
        private static int _overlaySerial;

        /// <summary>
        /// Gives <paramref name="camera"/> an <see cref="CameraRenderRole.Unlit"/> or
        /// <see cref="CameraRenderRole.UiCompositor"/> profile. The camera must already carry
        /// <see cref="HDAdditionalCameraData"/>; false when it does not, or for any other role.
        /// Idempotent; a different UI role converts the profile. A <see cref="CameraRenderRole.Feed"/>
        /// camera is refused: its profile changes only through its owner's
        /// <see cref="ReleaseProfile"/>.
        /// </summary>
        internal static bool ApplyProfile(Camera camera, CameraRenderRole role)
        {
            FrameSettingsField[] fields;
            if (role == CameraRenderRole.Unlit)
                fields = UnlitFields;
            else if (role == CameraRenderRole.UiCompositor)
                fields = UiCompositorFields;
            else
                return false;

            CameraState state = ResolveWithData(camera);
            if (state == null || state.Role == CameraRenderRole.Feed)
                return false;

            BeginProfile(state, role);
            for (int i = 0; i < fields.Length; i++)
                SetProfileField(state, fields[i], false);
            EndProfile(state);
            return true;
        }

        /// <summary>
        /// <see cref="ApplyFeedProfile(Camera, bool, bool, bool)"/> with volumetrics off, exactly the feed
        /// profile before the opt-in (LethalCCTV's feeds). Kept for published consumers: LethalCCTV 1.3.2
        /// binds this three-argument signature (#1760).
        /// </summary>
        internal static bool ApplyFeedProfile(Camera camera, bool shadowMaps, bool ambientOcclusion)
        {
            return ApplyFeedProfile(camera, shadowMaps, ambientOcclusion, volumetrics: false);
        }

        /// <summary>
        /// Marks <paramref name="camera"/> a <see cref="CameraRenderRole.Feed"/> and applies the fixed
        /// CCTV strip set with the owner's shadow-map, ambient-occlusion and volumetrics choices;
        /// <paramref name="volumetrics"/> lets an owner opt in to HDRP volumetric fog (#1760). Any
        /// settings lease already on the camera is revoked first. False without
        /// <see cref="HDAdditionalCameraData"/>.
        /// </summary>
        internal static bool ApplyFeedProfile(Camera camera, bool shadowMaps, bool ambientOcclusion, bool volumetrics)
        {
            CameraState state = ResolveWithData(camera);
            if (state == null)
                return false;

            BeginProfile(state, CameraRenderRole.Feed);
            for (int i = state.Leases.Count - 1; i >= 0; i--)
            {
                CameraRenderLease lease = state.Leases[i];
                if (!lease.IsOverlay)
                    EndLease(state, lease, revoked: true);
            }

            for (int i = 0; i < FeedStrippedFields.Length; i++)
                SetProfileField(state, FeedStrippedFields[i], false);
            SetProfileField(state, FrameSettingsField.ShadowMaps, shadowMaps);
            SetProfileField(state, FrameSettingsField.SSAO, ambientOcclusion);
            SetProfileField(state, FrameSettingsField.Volumetrics, volumetrics);
            EndProfile(state);
            return true;
        }

        /// <summary>
        /// Removes the camera's profile: its original <c>customRenderingSettings</c> and every
        /// profile-owned bit and mask bit go back to their captured values (fields a live lease still
        /// holds land on the original when that lease ends). Overlays on the camera end and its
        /// overlay suppressions clear. No-op for an unregistered camera.
        /// </summary>
        internal static void ReleaseProfile(Camera camera)
        {
            if (camera is null || !States.TryGetValue(camera, out CameraState state))
                return;

            if (state.Role != CameraRenderRole.None)
            {
                state.ProfileEpoch++;
                state.Role = CameraRenderRole.None;
                for (int i = state.Fields.Count - 1; i >= 0; i--)
                {
                    FieldState field = state.Fields[i];
                    if (!field.HasProfile)
                        continue;
                    field.HasProfile = false;
                    Write(state, field);
                }

                RelaxCustomRendering(state);
            }

            for (int i = state.Leases.Count - 1; i >= 0; i--)
            {
                CameraRenderLease lease = state.Leases[i];
                if (lease.IsOverlay)
                    EndLease(state, lease, revoked: false);
            }

            state.SuppressedOverlays.Clear();
            RemoveIfIdle(state);
        }

        internal static CameraRenderRole RoleOf(Camera camera)
        {
            return camera != null && States.TryGetValue(camera, out CameraState state) ? state.Role : CameraRenderRole.None;
        }

        internal static bool IsFeed(Camera camera)
        {
            return RoleOf(camera) == CameraRenderRole.Feed;
        }

        /// <summary>
        /// Holds <paramref name="field"/> at <paramref name="enabled"/> on <paramref name="camera"/>
        /// until the lease is disposed. The hold is effective on a camera running the pipeline
        /// defaults too: custom settings are switched on with only the owned fields overridden, and
        /// the whole custom state is put back when the last profile or lease goes. Refused (false, null
        /// lease) on a feed camera, a camera without <see cref="HDAdditionalCameraData"/>, or while
        /// another lease holds the field at the other value. Leases at the same value share a count;
        /// the last one out restores the layer below.
        /// </summary>
        internal static bool TryAcquireFrameSetting(Camera camera, FrameSettingsField field, bool enabled, string effect,
            out CameraRenderLease lease)
        {
            lease = null;
            if (camera == null || IsFeed(camera))
                return false;

            CameraState state = ResolveWithData(camera);
            if (state == null)
                return false;

            FieldState held = FindField(state, field);
            if (held != null && held.LeaseCount > 0 && held.LeaseEnabled != enabled)
                return false;

            if (held == null)
            {
                EnsureCustomRendering(state);
                held = AddField(state, field);
            }
            held.LeaseCount++;
            held.LeaseEnabled = enabled;
            Write(state, held);

            lease = new CameraRenderLease(camera, effect, isOverlay: false, field, enabled);
            state.Leases.Add(lease);
            return true;
        }

        /// <summary>
        /// Records that <paramref name="effect"/> is composited over <paramref name="camera"/>'s output
        /// from now until the lease ends. Writes nothing. Refused while the effect is suppressed on the
        /// camera by an earlier <see cref="Revoke"/>.
        /// </summary>
        internal static bool TryBeginOverlay(Camera camera, string effect, out CameraRenderLease lease)
        {
            lease = null;
            if (camera == null)
                return false;

            CameraState state = States.TryGetValue(camera, out CameraState existing)
                ? existing
                : Resolve(camera, camera.GetComponent<HDAdditionalCameraData>());
            string key = effect ?? string.Empty;
            if (state.SuppressedOverlays.Contains(key))
            {
                RemoveIfIdle(state);
                return false;
            }

            lease = new CameraRenderLease(camera, key, isOverlay: true, default, false);
            state.Leases.Add(lease);
            state.OverlayGeneration = ++_overlaySerial;
            return true;
        }

        /// <summary>
        /// A process-wide serial that changes every time an overlay starts on
        /// <paramref name="camera"/>; 0 when none has.
        /// </summary>
        internal static int OverlayGeneration(Camera camera)
        {
            return camera != null && States.TryGetValue(camera, out CameraState state) ? state.OverlayGeneration : 0;
        }

        /// <summary>The most recently started overlay still active on <paramref name="camera"/>.</summary>
        internal static CameraRenderLease NewestOverlay(Camera camera)
        {
            if (camera == null || !States.TryGetValue(camera, out CameraState state))
                return null;

            for (int i = state.Leases.Count - 1; i >= 0; i--)
            {
                CameraRenderLease lease = state.Leases[i];
                if (lease.IsOverlay && lease.IsActive)
                    return lease;
            }

            return null;
        }

        /// <summary>
        /// Ends <paramref name="lease"/> on behalf of a guard. An overlay's effect stays suppressed on
        /// that camera until its profile is released. True only for the call that ended the lease.
        /// </summary>
        internal static bool Revoke(CameraRenderLease lease)
        {
            if (lease == null || !lease.IsActive)
                return false;

            if (!(lease.Camera is null) && States.TryGetValue(lease.Camera, out CameraState state))
            {
                if (lease.IsOverlay && !state.SuppressedOverlays.Contains(lease.Effect))
                    state.SuppressedOverlays.Add(lease.Effect);
                EndLease(state, lease, revoked: true);
                return true;
            }

            lease.MarkEnded(revoked: true);
            return true;
        }

        internal static void End(CameraRenderLease lease)
        {
            if (lease == null || !lease.IsActive)
                return;

            if (!(lease.Camera is null) && States.TryGetValue(lease.Camera, out CameraState state))
                EndLease(state, lease, revoked: false);
            else
                lease.MarkEnded(revoked: false);
        }

        internal static void Forget(CameraRenderProfileOwner owner)
        {
            CameraState state = owner.State;
            owner.State = null;
            if (state == null)
                return;

            for (int i = 0; i < state.Leases.Count; i++)
                state.Leases[i].MarkEnded(revoked: false);
            state.Leases.Clear();
            state.Fields.Clear();
            state.Data = null;
            if (States.TryGetValue(state.Camera, out CameraState registered) && ReferenceEquals(registered, state))
                States.Remove(state.Camera);
        }

        private static CameraState ResolveWithData(Camera camera)
        {
            if (camera == null)
                return null;

            HDAdditionalCameraData data = States.TryGetValue(camera, out CameraState known) && known.Data != null
                ? known.Data
                : camera.GetComponent<HDAdditionalCameraData>();
            return data == null ? null : Resolve(camera, data);
        }

        private static CameraState Resolve(Camera camera, HDAdditionalCameraData data)
        {
            if (States.TryGetValue(camera, out CameraState state))
            {
                if (state.Data == null && data != null)
                    state.Data = data;
                return state;
            }

            Prune();
            state = new CameraState { Camera = camera, Data = data };
            CameraRenderProfileOwner owner = camera.GetComponent<CameraRenderProfileOwner>();
            if (owner == null)
            {
                owner = camera.gameObject.AddComponent<CameraRenderProfileOwner>();
                owner.hideFlags = HideFlags.HideInInspector;
            }

            owner.State = state;
            state.Owner = owner;
            States[camera] = state;
            return state;
        }

        /// <summary>Backstop for a camera destroyed before its owner component ever woke.</summary>
        private static void Prune()
        {
            PruneBuffer.Clear();
            foreach (KeyValuePair<Camera, CameraState> pair in States)
            {
                if (pair.Key == null)
                    PruneBuffer.Add(pair.Key);
            }

            for (int i = 0; i < PruneBuffer.Count; i++)
            {
                if (!States.TryGetValue(PruneBuffer[i], out CameraState dead))
                    continue;
                for (int j = 0; j < dead.Leases.Count; j++)
                    dead.Leases[j].MarkEnded(revoked: false);
                States.Remove(PruneBuffer[i]);
            }

            PruneBuffer.Clear();
        }

        private static void BeginProfile(CameraState state, CameraRenderRole role)
        {
            EnsureCustomRendering(state);
            state.Role = role;
            state.ProfileEpoch++;
        }

        /// <summary>
        /// Makes the camera's overrides effective while a profile or a settings lease needs them. A
        /// camera already on custom settings keeps them; its fields are restored one by one. A camera
        /// on the pipeline defaults has its whole custom struct and override mask saved, the mask
        /// cleared so only owned fields override the defaults, and <c>customRenderingSettings</c>
        /// turned on; <see cref="RelaxCustomRendering"/> puts all three back exactly.
        /// </summary>
        private static void EnsureCustomRendering(CameraState state)
        {
            HDAdditionalCameraData data = state.Data;
            if (state.CustomHeld || data == null)
                return;

            state.CustomHeld = true;
            state.OriginalCustomRendering = data.customRenderingSettings;
            if (state.OriginalCustomRendering)
                return;

            state.SavedSettings = data.renderingPathCustomFrameSettings;
            state.SavedMask = data.renderingPathCustomFrameSettingsOverrideMask;
            data.renderingPathCustomFrameSettingsOverrideMask = new FrameSettingsOverrideMask();
            data.customRenderingSettings = true;
        }

        /// <summary>Ends the hold once no profile and no settings lease is left.</summary>
        private static void RelaxCustomRendering(CameraState state)
        {
            if (!state.CustomHeld || state.Role != CameraRenderRole.None || state.Fields.Count > 0)
                return;

            state.CustomHeld = false;
            HDAdditionalCameraData data = state.Data;
            if (data == null || state.OriginalCustomRendering)
                return;

            data.renderingPathCustomFrameSettings = state.SavedSettings;
            data.renderingPathCustomFrameSettingsOverrideMask = state.SavedMask;
            data.customRenderingSettings = false;
        }

        private static void SetProfileField(CameraState state, FrameSettingsField field, bool enabled)
        {
            FieldState held = FindField(state, field) ?? AddField(state, field);
            held.HasProfile = true;
            held.ProfileEnabled = enabled;
            held.ProfileEpoch = state.ProfileEpoch;
            Write(state, held);
        }

        /// <summary>Fields the previous profile owned and the new one does not go back to the layer below.</summary>
        private static void EndProfile(CameraState state)
        {
            for (int i = state.Fields.Count - 1; i >= 0; i--)
            {
                FieldState field = state.Fields[i];
                if (!field.HasProfile || field.ProfileEpoch == state.ProfileEpoch)
                    continue;
                field.HasProfile = false;
                Write(state, field);
            }
        }

        private static void EndLease(CameraState state, CameraRenderLease lease, bool revoked)
        {
            lease.MarkEnded(revoked);
            state.Leases.Remove(lease);
            if (!lease.IsOverlay)
            {
                FieldState held = FindField(state, lease.Field);
                if (held != null && held.LeaseCount > 0)
                {
                    held.LeaseCount--;
                    Write(state, held);
                }
            }

            RelaxCustomRendering(state);
            RemoveIfIdle(state);
        }

        private static void RemoveIfIdle(CameraState state)
        {
            if (state.Role != CameraRenderRole.None || state.Fields.Count > 0 || state.Leases.Count > 0 ||
                state.SuppressedOverlays.Count > 0)
                return;

            if (States.TryGetValue(state.Camera, out CameraState registered) && ReferenceEquals(registered, state))
                States.Remove(state.Camera);
            if (state.Owner != null && ReferenceEquals(state.Owner.State, state))
                state.Owner.State = null;
        }

        private static FieldState FindField(CameraState state, FrameSettingsField field)
        {
            for (int i = 0; i < state.Fields.Count; i++)
            {
                if (state.Fields[i].Field == field)
                    return state.Fields[i];
            }

            return null;
        }

        private static FieldState AddField(CameraState state, FrameSettingsField field)
        {
            HDAdditionalCameraData data = state.Data;
            var held = new FieldState
            {
                Field = field,
                OriginalEnabled = data != null && data.renderingPathCustomFrameSettings.IsEnabled(field),
                OriginalOverridden = data != null && data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field]
            };
            state.Fields.Add(held);
            return held;
        }

        /// <summary>Writes the field's top layer; a field with no layer left is restored and forgotten.</summary>
        private static void Write(CameraState state, FieldState field)
        {
            bool enabled;
            bool overridden;
            if (field.LeaseCount > 0)
            {
                enabled = field.LeaseEnabled;
                overridden = true;
            }
            else if (field.HasProfile)
            {
                enabled = field.ProfileEnabled;
                overridden = true;
            }
            else
            {
                enabled = field.OriginalEnabled;
                overridden = field.OriginalOverridden;
                state.Fields.Remove(field);
            }

            HDAdditionalCameraData data = state.Data;
            if (data == null)
                return;

            data.renderingPathCustomFrameSettings.SetEnabled(field.Field, enabled);
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field.Field] = overridden;
        }

        internal sealed class CameraState
        {
            internal Camera Camera;
            internal HDAdditionalCameraData Data;
            internal CameraRenderProfileOwner Owner;
            internal CameraRenderRole Role;
            internal bool CustomHeld;
            internal bool OriginalCustomRendering;
            internal FrameSettings SavedSettings;
            internal FrameSettingsOverrideMask SavedMask;
            internal int ProfileEpoch;
            internal int OverlayGeneration;
            internal readonly List<FieldState> Fields = new List<FieldState>(4);
            internal readonly List<CameraRenderLease> Leases = new List<CameraRenderLease>(2);
            internal readonly List<string> SuppressedOverlays = new List<string>(1);
        }

        internal sealed class FieldState
        {
            internal FrameSettingsField Field;
            internal bool OriginalEnabled;
            internal bool OriginalOverridden;
            internal bool HasProfile;
            internal bool ProfileEnabled;
            internal int ProfileEpoch;
            internal int LeaseCount;
            internal bool LeaseEnabled;
        }
    }
}
