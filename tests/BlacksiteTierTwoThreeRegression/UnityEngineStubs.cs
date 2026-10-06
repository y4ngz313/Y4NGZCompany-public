using System;

// #874 S5.3: the smallest UnityEngine surface BlacksiteElevatorGeometry uses, so the cabin
// geometry can be pinned headlessly beside the rest of the tier 2/3 policy. Same pattern as
// tests/InteriorPlacementReservationChecks/UnityEngineStubs.cs and
// tests/MonitorLeaseRestoreRegression/UnityEngineStubs.cs. Semantics match UnityEngine exactly for
// every member defined here; anything the production type does not use is deliberately absent, so
// a future dependency on a Unity API fails to compile rather than silently diverging.
namespace UnityEngine
{
    public struct Vector3
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);

        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);

        public Vector3 normalized
        {
            get
            {
                float length = magnitude;
                return length > 1e-5f ? this / length : zero;
            }
        }

        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x);

        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;

        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 value) => new Vector3(-value.x, -value.y, -value.z);
        public static Vector3 operator *(Vector3 value, float scalar) => new Vector3(value.x * scalar, value.y * scalar, value.z * scalar);
        public static Vector3 operator *(float scalar, Vector3 value) => value * scalar;
        public static Vector3 operator /(Vector3 value, float scalar) => new Vector3(value.x / scalar, value.y / scalar, value.z / scalar);

        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    public struct Bounds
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

        public bool Contains(Vector3 point) =>
            point.x >= min.x && point.x <= max.x &&
            point.y >= min.y && point.y <= max.y &&
            point.z >= min.z && point.z <= max.z;

        public override string ToString() => min + "-" + max;
    }

    public static class Mathf
    {
        public static float Abs(float value) => Math.Abs(value);
        public static int Abs(int value) => Math.Abs(value);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;
        public static int Clamp(int value, int low, int high) => value < low ? low : value > high ? high : value;
        public static int FloorToInt(float value) => (int)Math.Floor(value);
        public static float Sqrt(float value) => (float)Math.Sqrt(value);
    }
}
