#nullable disable
using System;

namespace UnityEngine
{
    // Stored as center plus extents, as Unity's.
    public partial struct Bounds
    {
        public Vector3 center;
        private Vector3 _extents;

        public Bounds(Vector3 center, Vector3 size)
        {
            this.center = center;
            _extents = size * .5f;
        }

        public Vector3 extents
        {
            get => _extents;
            set => _extents = value;
        }

        public Vector3 size
        {
            get => _extents * 2f;
            set => _extents = value * .5f;
        }

        public Vector3 min => center - _extents;
        public Vector3 max => center + _extents;

        public void Expand(float amount) => _extents += new Vector3(amount, amount, amount) * .5f;

        public bool Contains(Vector3 point) =>
            point.x >= min.x && point.x <= max.x &&
            point.y >= min.y && point.y <= max.y &&
            point.z >= min.z && point.z <= max.z;

        public Vector3 ClosestPoint(Vector3 point) => new Vector3(
            Clamp(point.x, min.x, max.x), Clamp(point.y, min.y, max.y), Clamp(point.z, min.z, max.z));

        public float SqrDistance(Vector3 point) => (point - ClosestPoint(point)).sqrMagnitude;

        public override string ToString() => min + "-" + max;

        private static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;
    }
}
