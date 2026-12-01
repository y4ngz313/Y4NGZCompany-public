#nullable disable
using System;

namespace UnityEngine
{
    // Unity's +Z-forward, +Y-up frame.
    public partial struct Quaternion : IEquatable<Quaternion>
    {
        public float x, y, z, w;

        public Quaternion(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);

        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            Vector3 f = forward.normalized;
            if (f.sqrMagnitude == 0f)
                return new Quaternion(0f, 0f, 0f, 1f);
            Vector3 r = Vector3.Cross(up.normalized, f).normalized;
            if (r.sqrMagnitude == 0f)
            {
                // With no usable up axis, Unity aligns +Z to forward by the shortest rotation.
                if (f.z <= -1f)
                    return new Quaternion(0f, 1f, 0f, 0f);
                float inverse = 1f / MathF.Sqrt(2f * (1f + f.z));
                return new Quaternion(-f.y * inverse, f.x * inverse, 0f, (1f + f.z) * inverse);
            }

            Vector3 u = Vector3.Cross(f, r);
            float trace = r.x + u.y + f.z;
            if (trace > 0f)
            {
                float s = 2f * MathF.Sqrt(trace + 1f);
                return new Quaternion((u.z - f.y) / s, (f.x - r.z) / s, (r.y - u.x) / s, s * .25f);
            }

            if (r.x > u.y && r.x > f.z)
            {
                float s = 2f * MathF.Sqrt(1f + r.x - u.y - f.z);
                return new Quaternion(s * .25f, (u.x + r.y) / s, (f.x + r.z) / s, (u.z - f.y) / s);
            }

            if (u.y > f.z)
            {
                float s = 2f * MathF.Sqrt(1f + u.y - r.x - f.z);
                return new Quaternion((u.x + r.y) / s, s * .25f, (f.y + u.z) / s, (f.x - r.z) / s);
            }

            float last = 2f * MathF.Sqrt(1f + f.z - r.x - u.y);
            return new Quaternion((f.x + r.z) / last, (f.y + u.z) / last, last * .25f, (r.y - u.x) / last);
        }

        public static Quaternion AngleAxis(float degrees, Vector3 axis)
        {
            Vector3 n = axis.normalized;
            float half = degrees * MathF.PI / 360f;
            float s = MathF.Sin(half);
            return new Quaternion(n.x * s, n.y * s, n.z * s, MathF.Cos(half));
        }

        // Unity's Euler applies z, then x, then y; compare mapped axes, not quaternion signs.
        public static Quaternion Euler(float x, float y, float z) =>
            AngleAxis(y, Vector3.up) * AngleAxis(x, Vector3.right) * AngleAxis(z, Vector3.forward);

        public static Quaternion Euler(Vector3 angles) => Euler(angles.x, angles.y, angles.z);

        public static Quaternion Inverse(Quaternion q)
        {
            float norm = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            return new Quaternion(-q.x / norm, -q.y / norm, -q.z / norm, q.w / norm);
        }

        public Vector3 eulerAngles
        {
            get
            {
                double xx = (double)x * x, yy = (double)y * y, zz = (double)z * z, ww = (double)w * w;
                double xy = (double)x * y, xz = (double)x * z, yz = (double)y * z;
                double wx = (double)w * x, wy = (double)w * y, wz = (double)w * z;
                double s = 2d / (xx + yy + zz + ww), rightY = (xy + wz) * s, upY = 1d - (xx + zz) * s;
                double cosX = Math.Sqrt(rightY * rightY + upY * upY);
                double rx = Math.Atan2((wx - yz) * s, cosX);
                // At the vertical-forward singularity, fold roll into yaw; the reconstructed axes stay identical.
                double ry = cosX > 1e-6 ? Math.Atan2((xz + wy) * s, 1d - (xx + yy) * s) : Math.Atan2((wy - xz) * s, 1d - (yy + zz) * s);
                double rz = cosX > 1e-6 ? Math.Atan2(rightY, upY) : 0d;
                return new Vector3(Degrees(rx), Degrees(ry), Degrees(rz));
            }
        }

        private static float Degrees(double radians)
        {
            float degrees = (float)(radians * 180d / Math.PI);
            return degrees < 0f ? degrees + 360f : degrees;
        }

        public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            float xx = rotation.x * rotation.x, yy = rotation.y * rotation.y, zz = rotation.z * rotation.z;
            float xy = rotation.x * rotation.y, xz = rotation.x * rotation.z, yz = rotation.y * rotation.z;
            float wx = rotation.w * rotation.x, wy = rotation.w * rotation.y, wz = rotation.w * rotation.z;
            return new Vector3(
                (1f - 2f * (yy + zz)) * point.x + 2f * (xy - wz) * point.y + 2f * (xz + wy) * point.z,
                2f * (xy + wz) * point.x + (1f - 2f * (xx + zz)) * point.y + 2f * (yz - wx) * point.z,
                2f * (xz - wy) * point.x + 2f * (yz + wx) * point.y + (1f - 2f * (xx + yy)) * point.z);
        }

        public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            if (dot < 0f)
            {
                dot = -dot;
                b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
            }

            float wa = 1f - t, wb = t;
            if (dot < .9995f)
            {
                float theta = MathF.Acos(dot), sin = MathF.Sin(theta);
                wa = MathF.Sin((1f - t) * theta) / sin;
                wb = MathF.Sin(t * theta) / sin;
            }

            Quaternion q = new Quaternion(wa * a.x + wb * b.x, wa * a.y + wb * b.y, wa * a.z + wb * b.z, wa * a.w + wb * b.w);
            float length = MathF.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
        }

        // Unity's == compares by rotation (dot product near one); Equals is exact per component.
        public static bool operator ==(Quaternion a, Quaternion b) =>
            a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w > 0.999999f;
        public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);

        public bool Equals(Quaternion other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z) && w.Equals(other.w);
        public override bool Equals(object other) => other is Quaternion q && Equals(q);
        public override int GetHashCode() => HashCode.Combine(x, y, z, w);
    }
}
