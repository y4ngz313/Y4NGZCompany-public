using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Host-owned, per-round fixture reservations. Callers are responsible for
    /// invoking the mutating API only from the authoritative placement path.
    /// </summary>
    public static class FixtureReservationRegistry
    {
        public const float HorizontalPadding = 0.10f;
        public const float VerticalPadding = 0.05f;

        private static readonly object Sync = new object();
        private static readonly List<ReservationEntry> Reservations = new List<ReservationEntry>();
        private static long _nextId = 1;

        public static FixtureReservationObb CreateObb(
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation)
        {
            Vector3 axisX = SafeAxis(rotation * Vector3.right, Vector3.right);
            Vector3 axisY = SafeAxis(rotation * Vector3.up, Vector3.up);
            Vector3 axisZ = SafeAxis(rotation * Vector3.forward, Vector3.forward);
            Vector3 bottomAxis = SafeAxis(rotation * footprint.LocalUp, axisY);
            Vector3 center = position + bottomAxis * (footprint.BottomOffset + footprint.Size.y * 0.5f);
            Vector3 halfExtents = new Vector3(
                footprint.Size.x * 0.5f + HorizontalPadding,
                footprint.Size.y * 0.5f + VerticalPadding,
                footprint.Size.z * 0.5f + HorizontalPadding);

            return new FixtureReservationObb(center, halfExtents, axisX, axisY, axisZ);
        }

        /// <summary>Full 3D OBB separating-axis test, including all nine cross axes.</summary>
        public static bool Overlaps(FixtureReservationObb a, FixtureReservationObb b)
        {
            Vector3[] axesA = { a.AxisX, a.AxisY, a.AxisZ };
            Vector3[] axesB = { b.AxisX, b.AxisY, b.AxisZ };
            float[] extentsA = { a.HalfExtents.x, a.HalfExtents.y, a.HalfExtents.z };
            float[] extentsB = { b.HalfExtents.x, b.HalfExtents.y, b.HalfExtents.z };
            var rotation = new float[3, 3];
            var absoluteRotation = new float[3, 3];

            const float parallelAxisEpsilon = 1e-6f;
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    rotation[i, j] = Vector3.Dot(axesA[i], axesB[j]);
                    absoluteRotation[i, j] = Mathf.Abs(rotation[i, j]) + parallelAxisEpsilon;
                }
            }

            Vector3 centerDelta = b.Center - a.Center;
            float[] translation =
            {
                Vector3.Dot(centerDelta, axesA[0]),
                Vector3.Dot(centerDelta, axesA[1]),
                Vector3.Dot(centerDelta, axesA[2])
            };

            for (int i = 0; i < 3; i++)
            {
                float radiusA = extentsA[i];
                float radiusB = extentsB[0] * absoluteRotation[i, 0]
                              + extentsB[1] * absoluteRotation[i, 1]
                              + extentsB[2] * absoluteRotation[i, 2];
                if (Mathf.Abs(translation[i]) > radiusA + radiusB)
                    return false;
            }

            for (int j = 0; j < 3; j++)
            {
                float projectedTranslation = Mathf.Abs(
                    translation[0] * rotation[0, j]
                    + translation[1] * rotation[1, j]
                    + translation[2] * rotation[2, j]);
                float radiusA = extentsA[0] * absoluteRotation[0, j]
                              + extentsA[1] * absoluteRotation[1, j]
                              + extentsA[2] * absoluteRotation[2, j];
                float radiusB = extentsB[j];
                if (projectedTranslation > radiusA + radiusB)
                    return false;
            }

            for (int i = 0; i < 3; i++)
            {
                int i1 = (i + 1) % 3;
                int i2 = (i + 2) % 3;
                for (int j = 0; j < 3; j++)
                {
                    int j1 = (j + 1) % 3;
                    int j2 = (j + 2) % 3;
                    float projectedTranslation = Mathf.Abs(
                        translation[i2] * rotation[i1, j]
                        - translation[i1] * rotation[i2, j]);
                    float radiusA = extentsA[i1] * absoluteRotation[i2, j]
                                  + extentsA[i2] * absoluteRotation[i1, j];
                    float radiusB = extentsB[j1] * absoluteRotation[i, j2]
                                  + extentsB[j2] * absoluteRotation[i, j1];
                    if (projectedTranslation > radiusA + radiusB)
                        return false;
                }
            }

            return true;
        }

        public static bool TryGetConflict(
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            out FixtureReservationConflict conflict)
        {
            FixtureReservationObb candidate = CreateObb(footprint, position, rotation);
            lock (Sync)
            {
                return TryFindConflict(candidate, null, null, out _, out conflict);
            }
        }

        public static bool TryReserve(
            string label,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            out FixtureReservationConflict conflict)
        {
            return TryReserve(label, label, footprint, position, rotation, out _, out conflict);
        }

        public static bool TryReserve(
            string label,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            out FixtureReservationHandle handle,
            out FixtureReservationConflict conflict)
        {
            return TryReserve(label, label, footprint, position, rotation, out handle, out conflict);
        }

        public static bool TryReserve(
            string label,
            string source,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            out FixtureReservationHandle handle,
            out FixtureReservationConflict conflict)
        {
            return TryReserveEntry(label, source, footprint, position, rotation, false, out handle, out conflict);
        }

        /// <summary>
        /// Claims an obstacle volume such as another mod's prop or a decoration. An obstacle
        /// claim blocks overlap for every placer exactly like <c>TryReserve</c>,
        /// but <see cref="GetNearestReservationCenterDistance"/> ignores it, so it never pushes
        /// fixtures away through the fixture separation or crowding scores. Reserving the same
        /// label and source at approximately the same volume again returns the existing handle.
        /// </summary>
        public static bool TryReserveObstacle(
            string label,
            string source,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            out FixtureReservationHandle handle,
            out FixtureReservationConflict conflict)
        {
            return TryReserveEntry(label, source, footprint, position, rotation, true, out handle, out conflict);
        }

        private static bool TryReserveEntry(
            string label,
            string source,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation,
            bool isObstacle,
            out FixtureReservationHandle handle,
            out FixtureReservationConflict conflict)
        {
            string safeLabel = Normalize(label, "unlabeled-fixture");
            string safeSource = Normalize(source, safeLabel);
            FixtureReservationObb candidate = CreateObb(footprint, position, rotation);

            lock (Sync)
            {
                if (TryFindConflict(candidate, safeLabel, safeSource, out ReservationEntry existing, out conflict))
                {
                    handle = default;
                    return false;
                }

                if (existing != null)
                {
                    handle = new FixtureReservationHandle(existing.Id, existing.Label);
                    conflict = default;
                    return true;
                }

                long id = _nextId++;
                Reservations.Add(new ReservationEntry(id, safeLabel, safeSource, candidate, isObstacle));
                handle = new FixtureReservationHandle(id, safeLabel);
                conflict = default;
                return true;
            }
        }

        /// <summary>
        /// Atomically claims several related volumes. Members of the same group may overlap
        /// each other; the group is rejected as a whole when any member conflicts with a live
        /// reservation owned by another fixture.
        /// </summary>
        public static bool TryReserveGroup(
            IReadOnlyList<FixtureReservationRequest> requests,
            out FixtureReservationGroup group,
            out FixtureReservationConflict conflict)
        {
            group = default;
            conflict = default;
            if (requests == null || requests.Count == 0)
                return false;

            var candidates = new GroupCandidate[requests.Count];
            lock (Sync)
            {
                for (int i = 0; i < requests.Count; i++)
                {
                    FixtureReservationRequest request = requests[i];
                    string safeLabel = Normalize(request.Label, "unlabeled-fixture");
                    string safeSource = Normalize(request.Source, safeLabel);
                    FixtureReservationObb candidate = CreateObb(
                        request.Footprint,
                        request.Position,
                        request.Rotation);

                    if (TryFindConflict(candidate, safeLabel, safeSource, out ReservationEntry existing, out conflict))
                        return false;

                    candidates[i] = new GroupCandidate(safeLabel, safeSource, candidate, existing);
                }

                var handles = new FixtureReservationHandle[candidates.Length];
                for (int i = 0; i < candidates.Length; i++)
                {
                    GroupCandidate candidate = candidates[i];
                    ReservationEntry entry = candidate.Existing;
                    if (entry == null)
                    {
                        long id = _nextId++;
                        entry = new ReservationEntry(id, candidate.Label, candidate.Source, candidate.Obb, false);
                        Reservations.Add(entry);
                    }

                    handles[i] = new FixtureReservationHandle(entry.Id, entry.Label);
                }

                group = new FixtureReservationGroup(handles);
                return true;
            }
        }

        public static bool TryGetConflict(
            IReadOnlyList<FixtureReservationRequest> requests,
            out int requestIndex,
            out FixtureReservationConflict conflict)
        {
            requestIndex = -1;
            conflict = default;
            if (requests == null || requests.Count == 0)
                return false;

            lock (Sync)
            {
                for (int i = 0; i < requests.Count; i++)
                {
                    FixtureReservationRequest request = requests[i];
                    FixtureReservationObb candidate = CreateObb(request.Footprint, request.Position, request.Rotation);
                    if (!TryFindConflict(candidate, null, null, out _, out conflict))
                        continue;

                    requestIndex = i;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Horizontal (XZ) distance from <paramref name="position"/> to the nearest live
        /// fixture reservation's OBB center. Obstacle claims from <see cref="TryReserveObstacle"/>
        /// are ignored. Positive infinity means there is no live fixture reservation; zero means
        /// a fixture is directly above/below this point and still needs separation.
        /// </summary>
        public static float GetNearestReservationCenterDistance(Vector3 position)
        {
            lock (Sync)
            {
                float nearestSquared = float.PositiveInfinity;
                for (int i = 0; i < Reservations.Count; i++)
                {
                    ReservationEntry entry = Reservations[i];
                    if (entry.IsObstacle)
                        continue;

                    Vector3 center = entry.Obb.Center;
                    float dx = center.x - position.x;
                    float dz = center.z - position.z;
                    float distanceSquared = dx * dx + dz * dz;
                    if (distanceSquared < nearestSquared)
                        nearestSquared = distanceSquared;
                }

                return Mathf.Sqrt(nearestSquared);
            }
        }

        public static bool Release(FixtureReservationHandle handle)
        {
            if (!handle.IsValid)
                return false;

            lock (Sync)
            {
                for (int i = 0; i < Reservations.Count; i++)
                {
                    if (Reservations[i].Id != handle.Id)
                        continue;

                    Reservations.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public static bool Release(FixtureReservationGroup group)
        {
            FixtureReservationHandle[] handles = group.Handles;
            if (handles == null || handles.Length == 0)
                return false;

            bool removed = false;
            lock (Sync)
            {
                for (int handleIndex = 0; handleIndex < handles.Length; handleIndex++)
                {
                    FixtureReservationHandle handle = handles[handleIndex];
                    if (!handle.IsValid)
                        continue;

                    for (int reservationIndex = Reservations.Count - 1; reservationIndex >= 0; reservationIndex--)
                    {
                        if (Reservations[reservationIndex].Id != handle.Id)
                            continue;

                        Reservations.RemoveAt(reservationIndex);
                        removed = true;
                        break;
                    }
                }
            }

            return removed;
        }

        public static bool Release(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                return false;

            bool removed = false;
            lock (Sync)
            {
                for (int i = Reservations.Count - 1; i >= 0; i--)
                {
                    if (!string.Equals(Reservations[i].Label, label.Trim(), StringComparison.Ordinal))
                        continue;

                    Reservations.RemoveAt(i);
                    removed = true;
                }
            }

            return removed;
        }

        public static void ResetRunState()
        {
            lock (Sync)
            {
                Reservations.Clear();
            }
        }

        private static bool TryFindConflict(
            FixtureReservationObb candidate,
            string label,
            string source,
            out ReservationEntry idempotentEntry,
            out FixtureReservationConflict conflict)
        {
            idempotentEntry = null;
            for (int i = 0; i < Reservations.Count; i++)
            {
                ReservationEntry existing = Reservations[i];
                if (!Overlaps(candidate, existing.Obb))
                    continue;

                if (label != null
                    && string.Equals(existing.Label, label, StringComparison.Ordinal)
                    && string.Equals(existing.Source, source, StringComparison.Ordinal)
                    && ApproximatelySame(candidate, existing.Obb))
                {
                    idempotentEntry = existing;
                    conflict = default;
                    return false;
                }

                conflict = new FixtureReservationConflict(existing.Label, existing.Source);
                return true;
            }

            conflict = default;
            return false;
        }

        private static bool ApproximatelySame(FixtureReservationObb a, FixtureReservationObb b)
        {
            const float positionToleranceSquared = 1e-6f;
            const float extentToleranceSquared = 1e-8f;
            const float axisDotTolerance = 0.99999f;
            return (a.Center - b.Center).sqrMagnitude <= positionToleranceSquared
                   && (a.HalfExtents - b.HalfExtents).sqrMagnitude <= extentToleranceSquared
                   && Mathf.Abs(Vector3.Dot(a.AxisX, b.AxisX)) >= axisDotTolerance
                   && Mathf.Abs(Vector3.Dot(a.AxisY, b.AxisY)) >= axisDotTolerance
                   && Mathf.Abs(Vector3.Dot(a.AxisZ, b.AxisZ)) >= axisDotTolerance;
        }

        private static Vector3 SafeAxis(Vector3 value, Vector3 fallback)
        {
            if (value.sqrMagnitude >= 1e-8f)
                return value.normalized;
            return fallback.normalized;
        }

        private static string Normalize(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private sealed class ReservationEntry
        {
            internal readonly long Id;
            internal readonly string Label;
            internal readonly string Source;
            internal readonly FixtureReservationObb Obb;
            internal readonly bool IsObstacle;

            internal ReservationEntry(long id, string label, string source, FixtureReservationObb obb, bool isObstacle)
            {
                Id = id;
                Label = label;
                Source = source;
                Obb = obb;
                IsObstacle = isObstacle;
            }
        }

        private readonly struct GroupCandidate
        {
            internal readonly string Label;
            internal readonly string Source;
            internal readonly FixtureReservationObb Obb;
            internal readonly ReservationEntry Existing;

            internal GroupCandidate(string label, string source, FixtureReservationObb obb, ReservationEntry existing)
            {
                Label = label;
                Source = source;
                Obb = obb;
                Existing = existing;
            }
        }
    }

    public readonly struct FixtureReservationRequest
    {
        public readonly string Label;
        public readonly string Source;
        public readonly FixtureFootprint Footprint;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public FixtureReservationRequest(
            string label,
            string source,
            FixtureFootprint footprint,
            Vector3 position,
            Quaternion rotation)
        {
            Label = label;
            Source = source;
            Footprint = footprint;
            Position = position;
            Rotation = rotation;
        }
    }

    public readonly struct FixtureReservationGroup
    {
        internal readonly FixtureReservationHandle[] Handles;

        internal FixtureReservationGroup(FixtureReservationHandle[] handles)
        {
            Handles = handles;
        }

        public int Count => Handles?.Length ?? 0;

        public bool IsValid
        {
            get
            {
                if (Handles == null || Handles.Length == 0)
                    return false;

                for (int i = 0; i < Handles.Length; i++)
                {
                    if (!Handles[i].IsValid)
                        return false;
                }

                return true;
            }
        }
    }

    public readonly struct FixtureReservationObb
    {
        public readonly Vector3 Center;
        public readonly Vector3 HalfExtents;
        public readonly Vector3 AxisX;
        public readonly Vector3 AxisY;
        public readonly Vector3 AxisZ;

        public FixtureReservationObb(
            Vector3 center,
            Vector3 halfExtents,
            Vector3 axisX,
            Vector3 axisY,
            Vector3 axisZ)
        {
            Center = center;
            HalfExtents = new Vector3(
                Mathf.Abs(halfExtents.x),
                Mathf.Abs(halfExtents.y),
                Mathf.Abs(halfExtents.z));
            AxisX = axisX.sqrMagnitude >= 1e-8f ? axisX.normalized : Vector3.right;
            AxisY = axisY.sqrMagnitude >= 1e-8f ? axisY.normalized : Vector3.up;
            AxisZ = axisZ.sqrMagnitude >= 1e-8f ? axisZ.normalized : Vector3.forward;
        }
    }

    public readonly struct FixtureReservationHandle
    {
        internal readonly long Id;
        public readonly string Label;

        internal FixtureReservationHandle(long id, string label)
        {
            Id = id;
            Label = label;
        }

        public bool IsValid => Id > 0;
    }

    public readonly struct FixtureReservationConflict
    {
        public readonly string ExistingLabel;
        public readonly string ExistingSource;

        public FixtureReservationConflict(string existingLabel, string existingSource)
        {
            ExistingLabel = existingLabel ?? "unknown";
            ExistingSource = existingSource ?? "unknown";
        }

        public bool HasConflict => !string.IsNullOrEmpty(ExistingLabel);

        public string ToDiagnosticString()
        {
            return $"reservation-conflict existing-label='{ExistingLabel ?? "unknown"}' existing-source='{ExistingSource ?? "unknown"}'";
        }
    }
}
