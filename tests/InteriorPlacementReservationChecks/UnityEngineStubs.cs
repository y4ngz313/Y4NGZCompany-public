using System;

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
        public static Vector3 back => new Vector3(0f, 0f, -1f);

        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized
        {
            get
            {
                float length = magnitude;
                return length > 1e-8f ? this / length : zero;
            }
        }

        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;

        public static Vector3 operator +(Vector3 a, Vector3 b) =>
            new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);

        public static Vector3 operator -(Vector3 a, Vector3 b) =>
            new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);

        public static Vector3 operator *(Vector3 value, float scalar) =>
            new Vector3(value.x * scalar, value.y * scalar, value.z * scalar);

        public static Vector3 operator /(Vector3 value, float scalar) =>
            new Vector3(value.x / scalar, value.y / scalar, value.z / scalar);
    }

    public struct Quaternion
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public Quaternion(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Quaternion identity => new Quaternion(0f, 0f, 0f, 1f);

        public static Quaternion Euler(float x, float y, float z)
        {
            double halfX = x * Math.PI / 360d;
            double halfY = y * Math.PI / 360d;
            double halfZ = z * Math.PI / 360d;
            double sinX = Math.Sin(halfX);
            double cosX = Math.Cos(halfX);
            double sinY = Math.Sin(halfY);
            double cosY = Math.Cos(halfY);
            double sinZ = Math.Sin(halfZ);
            double cosZ = Math.Cos(halfZ);
            return new Quaternion(
                (float)(sinX * cosY * cosZ - cosX * sinY * sinZ),
                (float)(cosX * sinY * cosZ + sinX * cosY * sinZ),
                (float)(cosX * cosY * sinZ - sinX * sinY * cosZ),
                (float)(cosX * cosY * cosZ + sinX * sinY * sinZ));
        }

        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            float xx = rotation.x * rotation.x;
            float yy = rotation.y * rotation.y;
            float zz = rotation.z * rotation.z;
            float xy = rotation.x * rotation.y;
            float xz = rotation.x * rotation.z;
            float yz = rotation.y * rotation.z;
            float wx = rotation.w * rotation.x;
            float wy = rotation.w * rotation.y;
            float wz = rotation.w * rotation.z;
            return new Vector3(
                (1f - 2f * (yy + zz)) * point.x + 2f * (xy - wz) * point.y + 2f * (xz + wy) * point.z,
                2f * (xy + wz) * point.x + (1f - 2f * (xx + zz)) * point.y + 2f * (yz - wx) * point.z,
                2f * (xz - wy) * point.x + 2f * (yz + wx) * point.y + (1f - 2f * (xx + yy)) * point.z);
        }
    }

    public struct Bounds
    {
        public Vector3 center;
        public Vector3 size;

        public Bounds(Vector3 center, Vector3 size)
        {
            this.center = center;
            this.size = size;
        }
    }

    public static class Mathf
    {
        public static float Abs(float value) => Math.Abs(value);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Sqrt(float value) => (float)Math.Sqrt(value);
    }
}
