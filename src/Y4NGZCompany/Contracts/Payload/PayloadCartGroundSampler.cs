using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZCompany.Contracts.Payload
{
    internal static class PayloadCartGroundSampler
    {
        internal const float DefaultWheelHalfLength = 0.65f;
        internal const float DefaultWheelHalfWidth = 0.36f;
        internal const float GroundProbeOriginHeight = 0.5f;
        internal const float GroundProbeDistance = 2.5f;

        private const float MinWheelBase = 0.35f;
        private const float MinTrackWidth = 0.25f;

        internal static bool TrySampleCartGround(Transform cartRoot, SampleState state, out GroundSample sample)
        {
            if (cartRoot == null)
            {
                sample = default;
                return false;
            }

            return TrySampleCartGround(cartRoot, cartRoot.position, cartRoot.rotation, state, out sample);
        }

        internal static bool TrySampleCartGround(
            Transform cartRoot,
            Vector3 rootPosition,
            Quaternion rootRotation,
            SampleState state,
            out GroundSample sample)
        {
            sample = default;
            if (cartRoot == null)
                return false;

            state = state ?? new SampleState();
            CartFootprint footprint = ResolveFootprint(cartRoot, rootPosition, rootRotation);

            CornerHeight frontLeft = SampleCorner(footprint.FrontLeft, cartRoot);
            CornerHeight frontRight = SampleCorner(footprint.FrontRight, cartRoot);
            CornerHeight rearLeft = SampleCorner(footprint.RearLeft, cartRoot);
            CornerHeight rearRight = SampleCorner(footprint.RearRight, cartRoot);

            ResolveCornerHeight(ref frontLeft, state.HasFrontLeftY, state.FrontLeftY, frontRight, rearLeft, rearRight, rootPosition.y);
            ResolveCornerHeight(ref frontRight, state.HasFrontRightY, state.FrontRightY, frontLeft, rearRight, rearLeft, rootPosition.y);
            ResolveCornerHeight(ref rearLeft, state.HasRearLeftY, state.RearLeftY, rearRight, frontLeft, frontRight, rootPosition.y);
            ResolveCornerHeight(ref rearRight, state.HasRearRightY, state.RearRightY, rearLeft, frontRight, frontLeft, rootPosition.y);

            if (frontLeft.Fresh)
            {
                state.FrontLeftY = frontLeft.Y;
                state.HasFrontLeftY = true;
            }
            if (frontRight.Fresh)
            {
                state.FrontRightY = frontRight.Y;
                state.HasFrontRightY = true;
            }
            if (rearLeft.Fresh)
            {
                state.RearLeftY = rearLeft.Y;
                state.HasRearLeftY = true;
            }
            if (rearRight.Fresh)
            {
                state.RearRightY = rearRight.Y;
                state.HasRearRightY = true;
            }

            int freshHits = FreshCount(frontLeft, frontRight, rearLeft, rearRight);
            if (freshHits == 0
                && !state.HasFrontLeftY
                && !state.HasFrontRightY
                && !state.HasRearLeftY
                && !state.HasRearRightY)
            {
                return false;
            }

            sample = new GroundSample(
                rootPosition.y,
                footprint.Forward,
                footprint.Right,
                footprint.WheelBase,
                footprint.TrackWidth,
                frontLeft.Y,
                frontRight.Y,
                rearLeft.Y,
                rearRight.Y,
                freshHits);
            return true;
        }

        private static CornerHeight SampleCorner(Vector3 point, Transform ignoreRoot)
        {
            if (TryRaycastGround(point, ignoreRoot, out RaycastHit hit))
                return new CornerHeight(hit.point.y, fresh: true, hasHeight: true);

            return default;
        }

        private static bool TryRaycastGround(Vector3 position, Transform ignoreRoot, out RaycastHit hit)
        {
            hit = default;
            int mask = StartOfRound.Instance != null
                ? StartOfRound.Instance.collidersAndRoomMaskAndDefault
                : Physics.DefaultRaycastLayers;
            Vector3 origin = position + Vector3.up * GroundProbeOriginHeight;
            RaycastHit[] hits = Physics.RaycastAll(
                origin,
                Vector3.down,
                GroundProbeOriginHeight + GroundProbeDistance,
                mask,
                QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (IsIgnoredPayloadGroundCollider(collider, ignoreRoot))
                    continue;

                if (hits[i].distance < bestDistance)
                {
                    bestDistance = hits[i].distance;
                    hit = hits[i];
                    found = true;
                }
            }

            return found;
        }

        private static bool IsIgnoredPayloadGroundCollider(Collider collider, Transform ignoreRoot)
        {
            if (collider == null)
                return true;

            Transform colliderTransform = collider.transform;
            if (ignoreRoot != null && (colliderTransform == ignoreRoot || colliderTransform.IsChildOf(ignoreRoot)))
                return true;

            return collider.GetComponentInParent<PlayerControllerB>() != null;
        }

        private static void ResolveCornerHeight(
            ref CornerHeight corner,
            bool hasLast,
            float lastY,
            CornerHeight mirror,
            CornerHeight adjacent,
            CornerHeight diagonal,
            float fallbackY)
        {
            if (corner.HasHeight)
                return;

            if (hasLast)
            {
                corner = new CornerHeight(lastY, fresh: false, hasHeight: true);
                return;
            }

            if (mirror.HasHeight)
            {
                corner = new CornerHeight(mirror.Y, fresh: false, hasHeight: true);
                return;
            }

            if (adjacent.HasHeight)
            {
                corner = new CornerHeight(adjacent.Y, fresh: false, hasHeight: true);
                return;
            }

            if (diagonal.HasHeight)
                corner = new CornerHeight(diagonal.Y, fresh: false, hasHeight: true);
            else
                corner = new CornerHeight(fallbackY, fresh: false, hasHeight: true);
        }

        private static int FreshCount(CornerHeight a, CornerHeight b, CornerHeight c, CornerHeight d)
        {
            int count = 0;
            if (a.Fresh)
                count++;
            if (b.Fresh)
                count++;
            if (c.Fresh)
                count++;
            if (d.Fresh)
                count++;
            return count;
        }

        private static CartFootprint ResolveFootprint(Transform root, Vector3 rootPosition, Quaternion rootRotation)
        {
            if (TryResolveWheelChildFootprint(root, rootPosition, rootRotation, out CartFootprint wheelFootprint))
                return wheelFootprint;

            if (TryResolveColliderFootprint(root, rootPosition, rootRotation, out CartFootprint colliderFootprint))
                return colliderFootprint;

            return CartFootprint.FromLocalExtents(rootPosition, rootRotation, Vector3.zero, DefaultWheelHalfWidth, DefaultWheelHalfLength);
        }

        private static bool TryResolveWheelChildFootprint(
            Transform root,
            Vector3 rootPosition,
            Quaternion rootRotation,
            out CartFootprint footprint)
        {
            footprint = default;
            Transform[] children = root.GetComponentsInChildren<Transform>(includeInactive: true);
            bool initialized = false;
            float minX = 0f;
            float maxX = 0f;
            float minZ = 0f;
            float maxZ = 0f;
            int count = 0;

            for (int i = 0; i < children.Length; i++)
            {
                Transform child = children[i];
                if (child == null || child == root || child.name == null)
                    continue;

                if (child.name.IndexOf("wheel", System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                Vector3 local = root.InverseTransformPoint(child.position);
                if (!initialized)
                {
                    minX = maxX = local.x;
                    minZ = maxZ = local.z;
                    initialized = true;
                }
                else
                {
                    minX = Mathf.Min(minX, local.x);
                    maxX = Mathf.Max(maxX, local.x);
                    minZ = Mathf.Min(minZ, local.z);
                    maxZ = Mathf.Max(maxZ, local.z);
                }

                count++;
            }

            if (count < 4)
                return false;

            float halfWidth = (maxX - minX) * 0.5f;
            float halfLength = (maxZ - minZ) * 0.5f;
            if (halfWidth < MinTrackWidth * 0.5f || halfLength < MinWheelBase * 0.5f)
                return false;

            Vector3 localCenter = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            footprint = CartFootprint.FromLocalExtents(rootPosition, rootRotation, localCenter, halfWidth, halfLength);
            return true;
        }

        private static bool TryResolveColliderFootprint(
            Transform root,
            Vector3 rootPosition,
            Quaternion rootRotation,
            out CartFootprint footprint)
        {
            footprint = default;
            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 size = box.size;
                float halfWidth = Mathf.Max(MinTrackWidth * 0.5f, Mathf.Abs(size.x) * 0.5f);
                float halfLength = Mathf.Max(MinWheelBase * 0.5f, Mathf.Abs(size.z) * 0.5f);
                Vector3 localCenter = new Vector3(box.center.x, 0f, box.center.z);
                footprint = CartFootprint.FromLocalExtents(rootPosition, rootRotation, localCenter, halfWidth, halfLength);
                return true;
            }

            Collider collider = root.GetComponent<Collider>();
            if (collider == null)
                return false;

            Bounds bounds = collider.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            Vector3[] corners =
            {
                new Vector3(min.x, min.y, min.z),
                new Vector3(min.x, min.y, max.z),
                new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, max.y, min.z),
                new Vector3(min.x, max.y, max.z),
                new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z),
            };

            bool initialized = false;
            float minX = 0f;
            float maxX = 0f;
            float minZ = 0f;
            float maxZ = 0f;
            Matrix4x4 worldToRequestedLocal = Matrix4x4.TRS(rootPosition, rootRotation, root.lossyScale).inverse;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 local = worldToRequestedLocal.MultiplyPoint3x4(corners[i]);
                if (!initialized)
                {
                    minX = maxX = local.x;
                    minZ = maxZ = local.z;
                    initialized = true;
                }
                else
                {
                    minX = Mathf.Min(minX, local.x);
                    maxX = Mathf.Max(maxX, local.x);
                    minZ = Mathf.Min(minZ, local.z);
                    maxZ = Mathf.Max(maxZ, local.z);
                }
            }

            float colliderHalfWidth = Mathf.Max(MinTrackWidth * 0.5f, (maxX - minX) * 0.5f);
            float colliderHalfLength = Mathf.Max(MinWheelBase * 0.5f, (maxZ - minZ) * 0.5f);
            Vector3 colliderLocalCenter = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            footprint = CartFootprint.FromLocalExtents(rootPosition, rootRotation, colliderLocalCenter, colliderHalfWidth, colliderHalfLength);
            return true;
        }

        internal sealed class SampleState
        {
            internal bool HasFrontLeftY;
            internal bool HasFrontRightY;
            internal bool HasRearLeftY;
            internal bool HasRearRightY;
            internal float FrontLeftY;
            internal float FrontRightY;
            internal float RearLeftY;
            internal float RearRightY;
        }

        internal readonly struct GroundSample
        {
            internal readonly float RootY;
            internal readonly Vector3 Forward;
            internal readonly Vector3 Right;
            internal readonly float WheelBase;
            internal readonly float TrackWidth;
            internal readonly float FrontLeftY;
            internal readonly float FrontRightY;
            internal readonly float RearLeftY;
            internal readonly float RearRightY;
            internal readonly float FrontY;
            internal readonly float RearY;
            internal readonly float LeftY;
            internal readonly float RightY;
            internal readonly float AverageY;
            internal readonly float AverageHeightOffset;
            internal readonly float SignedPitchDegrees;
            internal readonly float SignedRollDegrees;
            internal readonly int FreshHitCount;

            internal GroundSample(
                float rootY,
                Vector3 forward,
                Vector3 right,
                float wheelBase,
                float trackWidth,
                float frontLeftY,
                float frontRightY,
                float rearLeftY,
                float rearRightY,
                int freshHitCount)
            {
                RootY = rootY;
                Forward = FlattenNormalized(forward, Vector3.forward);
                Right = FlattenNormalized(right, Vector3.right);
                WheelBase = Mathf.Max(MinWheelBase, wheelBase);
                TrackWidth = Mathf.Max(MinTrackWidth, trackWidth);
                FrontLeftY = frontLeftY;
                FrontRightY = frontRightY;
                RearLeftY = rearLeftY;
                RearRightY = rearRightY;
                FrontY = (frontLeftY + frontRightY) * 0.5f;
                RearY = (rearLeftY + rearRightY) * 0.5f;
                LeftY = (frontLeftY + rearLeftY) * 0.5f;
                RightY = (frontRightY + rearRightY) * 0.5f;
                AverageY = (frontLeftY + frontRightY + rearLeftY + rearRightY) * 0.25f;
                AverageHeightOffset = AverageY - rootY;
                SignedPitchDegrees = Mathf.Atan2(FrontY - RearY, WheelBase) * Mathf.Rad2Deg;
                SignedRollDegrees = Mathf.Atan2(RightY - LeftY, TrackWidth) * Mathf.Rad2Deg;
                FreshHitCount = freshHitCount;
            }

            internal float ForwardGrade => (FrontY - RearY) / Mathf.Max(MinWheelBase, WheelBase);
            internal float RightGrade => (RightY - LeftY) / Mathf.Max(MinTrackWidth, TrackWidth);
            internal float SlopeAngleDegrees => Mathf.Atan(Mathf.Sqrt(ForwardGrade * ForwardGrade + RightGrade * RightGrade)) * Mathf.Rad2Deg;

            internal Vector3 DownhillDirection
            {
                get
                {
                    Vector3 uphill = Forward * ForwardGrade + Right * RightGrade;
                    uphill.y = 0f;
                    if (uphill.sqrMagnitude < 0.0001f)
                        return Vector3.zero;
                    return -uphill.normalized;
                }
            }

            internal float VerticalGradeAlong(Vector3 flatDirection)
            {
                flatDirection.y = 0f;
                if (flatDirection.sqrMagnitude < 0.0001f)
                    return 0f;

                Vector3 normalized = flatDirection.normalized;
                return Vector3.Dot(normalized, Forward) * ForwardGrade + Vector3.Dot(normalized, Right) * RightGrade;
            }

            internal float SignedSlopeAngleAlong(Vector3 flatDirection)
            {
                return Mathf.Atan(VerticalGradeAlong(flatDirection)) * Mathf.Rad2Deg;
            }
        }

        private readonly struct CornerHeight
        {
            internal readonly float Y;
            internal readonly bool Fresh;
            internal readonly bool HasHeight;

            internal CornerHeight(float y, bool fresh, bool hasHeight)
            {
                Y = y;
                Fresh = fresh;
                HasHeight = hasHeight;
            }
        }

        private readonly struct CartFootprint
        {
            internal readonly Vector3 FrontLeft;
            internal readonly Vector3 FrontRight;
            internal readonly Vector3 RearLeft;
            internal readonly Vector3 RearRight;
            internal readonly Vector3 Forward;
            internal readonly Vector3 Right;
            internal readonly float WheelBase;
            internal readonly float TrackWidth;

            private CartFootprint(Vector3 frontLeft, Vector3 frontRight, Vector3 rearLeft, Vector3 rearRight, Vector3 forward, Vector3 right)
            {
                FrontLeft = frontLeft;
                FrontRight = frontRight;
                RearLeft = rearLeft;
                RearRight = rearRight;
                Forward = FlattenNormalized(forward, Vector3.forward);
                Right = FlattenNormalized(right, Vector3.right);
                WheelBase = Mathf.Max(MinWheelBase, Vector3.Distance((frontLeft + frontRight) * 0.5f, (rearLeft + rearRight) * 0.5f));
                TrackWidth = Mathf.Max(MinTrackWidth, Vector3.Distance((frontLeft + rearLeft) * 0.5f, (frontRight + rearRight) * 0.5f));
            }

            internal static CartFootprint FromLocalExtents(
                Vector3 rootPosition,
                Quaternion rootRotation,
                Vector3 localCenter,
                float halfWidth,
                float halfLength)
            {
                Vector3 forward = FlattenNormalized(rootRotation * Vector3.forward, Vector3.forward);
                Vector3 right = FlattenNormalized(rootRotation * Vector3.right, Vector3.right);
                Vector3 center = rootPosition + right * localCenter.x + forward * localCenter.z;
                halfWidth = Mathf.Max(MinTrackWidth * 0.5f, Mathf.Abs(halfWidth));
                halfLength = Mathf.Max(MinWheelBase * 0.5f, Mathf.Abs(halfLength));

                return new CartFootprint(
                    center + forward * halfLength - right * halfWidth,
                    center + forward * halfLength + right * halfWidth,
                    center - forward * halfLength - right * halfWidth,
                    center - forward * halfLength + right * halfWidth,
                    forward,
                    right);
            }
        }

        private static Vector3 FlattenNormalized(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude < 0.0001f)
            {
                fallback.y = 0f;
                return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
            }

            return value.normalized;
        }
    }
}
