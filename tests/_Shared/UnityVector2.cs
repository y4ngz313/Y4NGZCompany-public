#nullable disable
using System;

namespace UnityEngine
{
    public partial struct Vector2 : IEquatable<Vector2>
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);

        public float sqrMagnitude => x * x + y * y;
        public float magnitude => MathF.Sqrt(sqrMagnitude);

        public static Vector2 operator -(Vector2 value) => new Vector2(-value.x, -value.y);

        // Unity's == is approximate (squared distance under 1e-10); Equals is exact per component.
        public static bool operator ==(Vector2 a, Vector2 b) =>
            (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) < 1e-10f;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);

        public bool Equals(Vector2 other) => x.Equals(other.x) && y.Equals(other.y);
        public override bool Equals(object other) => other is Vector2 vector && Equals(vector);
        public override int GetHashCode() => HashCode.Combine(x, y);
    }
}
