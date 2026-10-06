using System;

// #1018 S4: the smallest UnityEngine surface BlacksiteSquadAssignment and the order types it
// projects use, so the assignment record and its ToMemberOrder() projection can be driven headlessly
// beside the budget and the idle rules they are planned with. Copied VERBATIM from
// tests/BlacksiteMotionStallRegression/UnityEngineStubs.cs with Vector3.forward added, which is
// the one member BlacksiteSquadOrder's constructor needs and the motion suite did not.
//
// Same pattern as tests/BlacksiteTierTwoThreeRegression/UnityEngineStubs.cs. Semantics match
// UnityEngine exactly for every member defined here; anything the production type does not use is
// deliberately absent, so a future dependency on a Unity API fails to compile rather than
// silently diverging.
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

        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;

        // #990 S16 D2: the three members the knowledge models use. Semantics match UnityEngine
        // exactly: ProjectOnPlane subtracts the component of the vector along the (unnormalised)
        // plane normal, which for Vector3.up is "drop y".
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        // #1018 S4: BlacksiteSquadOrder's constructor substitutes this for a zero forward vector.
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            float squared = Dot(planeNormal, planeNormal);
            return squared < 1e-15f ? vector : vector - planeNormal * (Dot(vector, planeNormal) / squared);
        }

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 value) => new Vector3(-value.x, -value.y, -value.z);
        public static Vector3 operator *(Vector3 value, float scalar) => new Vector3(value.x * scalar, value.y * scalar, value.z * scalar);
        public static Vector3 operator *(float scalar, Vector3 value) => value * scalar;
        public static Vector3 operator /(Vector3 value, float scalar) => new Vector3(value.x / scalar, value.y / scalar, value.z / scalar);

        // #1018 S4: Unity's own equality, which is APPROXIMATE - the squared magnitude of the
        // difference under 1e-10 (i.e. a 1e-5 magnitude). The assignment record's projection rows
        // compare points, and an exact float comparison would be a different and stricter test than
        // the runtime's.
        public static bool operator ==(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-10f;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object other) => other is Vector3 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);

        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    public static class Mathf
    {
        public static float Abs(float value) => Math.Abs(value);
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Clamp(int value, int low, int high) => value < low ? low : value > high ? high : value;
        // #956 S12A U3: the four members BlacksiteRetrievalTuning uses, so the seeded think phase
        // is pinned against the production file rather than against a copy of its arithmetic.
        // Semantics match UnityEngine exactly, Lerp included: the interpolant is clamped to [0, 1].
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Lerp(float a, float b, float t)
            => a + (b - a) * (t < 0f ? 0f : t > 1f ? 1f : t);
        public static float InverseLerp(float a, float b, float value)
            => b - a == 0f ? 0f : Clamp01((value - a) / (b - a));
        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
        public static int RoundToInt(float value) => (int)Math.Round(value, MidpointRounding.ToEven);
    }
}
