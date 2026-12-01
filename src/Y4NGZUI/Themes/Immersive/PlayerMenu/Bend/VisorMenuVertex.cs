using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Four floats of one vertex channel: what a uGUI <c>UIVertex</c> keeps in a <c>Vector4</c> (uv0 to uv3, the tangent).</summary>
    internal struct VisorMenuFloat4
    {
        internal float X, Y, Z, W;

        internal VisorMenuFloat4(float x, float y, float z, float w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }
    }

    /// <summary>
    /// One vertex with every channel a uGUI <c>UIVertex</c> carries, in plain fields the engine-free cut reads and writes: the position in
    /// canvas px (<see cref="VisorMenuBendMap"/>, z carried as it is), the colour, uv0 to uv3, the normal and the tangent. The caller copies
    /// a <c>UIVertex</c> in with its position moved to canvas px, and copies the cut's vertices back out with the position moved to the
    /// graphic's local space; the other channels copy across unchanged.
    /// </summary>
    internal struct VisorMenuVertex
    {
        internal Vector3 Position;
        internal Color32 Color;
        internal VisorMenuFloat4 Uv0, Uv1, Uv2, Uv3;
        internal Vector3 Normal;
        internal VisorMenuFloat4 Tangent;

        // Two floats of one channel this near (relative to their size) are one value.
        private const float PlaneTolerance = 1e-5f;

        /// <summary>
        /// The vertex <paramref name="wb"/> of the way to <paramref name="b"/> and <paramref name="wc"/> of the way to <paramref name="c"/>
        /// from <paramref name="a"/>: every channel <c>a + wb (b - a) + wc (c - a)</c>, so a channel the three share stays exact; the colour
        /// rounded to the nearest byte within 0 to 255.
        /// </summary>
        internal static VisorMenuVertex Mix(in VisorMenuVertex a, in VisorMenuVertex b, in VisorMenuVertex c, float wb, float wc) =>
            new VisorMenuVertex
            {
                Position = new Vector3(Mix(a.Position.x, b.Position.x, c.Position.x, wb, wc), Mix(a.Position.y, b.Position.y, c.Position.y, wb, wc),
                    Mix(a.Position.z, b.Position.z, c.Position.z, wb, wc)),
                Color = new Color32(Mix(a.Color.r, b.Color.r, c.Color.r, wb, wc), Mix(a.Color.g, b.Color.g, c.Color.g, wb, wc),
                    Mix(a.Color.b, b.Color.b, c.Color.b, wb, wc), Mix(a.Color.a, b.Color.a, c.Color.a, wb, wc)),
                Uv0 = Mix(a.Uv0, b.Uv0, c.Uv0, wb, wc),
                Uv1 = Mix(a.Uv1, b.Uv1, c.Uv1, wb, wc),
                Uv2 = Mix(a.Uv2, b.Uv2, c.Uv2, wb, wc),
                Uv3 = Mix(a.Uv3, b.Uv3, c.Uv3, wb, wc),
                Normal = new Vector3(Mix(a.Normal.x, b.Normal.x, c.Normal.x, wb, wc), Mix(a.Normal.y, b.Normal.y, c.Normal.y, wb, wc),
                    Mix(a.Normal.z, b.Normal.z, c.Normal.z, wb, wc)),
                Tangent = Mix(a.Tangent, b.Tangent, c.Tangent, wb, wc),
            };

        /// <summary>True when every field of <paramref name="a"/> equals <paramref name="b"/>'s: one indexed vertex met twice in a triangle stream.</summary>
        internal static bool Same(in VisorMenuVertex a, in VisorMenuVertex b) =>
            a.Position.x == b.Position.x && a.Position.y == b.Position.y && a.Position.z == b.Position.z
            && a.Color.r == b.Color.r && a.Color.g == b.Color.g && a.Color.b == b.Color.b && a.Color.a == b.Color.a
            && Same(a.Uv0, b.Uv0) && Same(a.Uv1, b.Uv1) && Same(a.Uv2, b.Uv2) && Same(a.Uv3, b.Uv3)
            && a.Normal.x == b.Normal.x && a.Normal.y == b.Normal.y && a.Normal.z == b.Normal.z && Same(a.Tangent, b.Tangent);

        /// <summary>
        /// True when the parallelogram <paramref name="a"/>, <paramref name="b"/>, <paramref name="c"/>, <paramref name="d"/> (in that order
        /// round it) carries every channel as one plane, <c>b + d = a + c</c>: the position's z, the colour exactly, and every float within a
        /// relative 1e-5. Then triangle a, b, c gives every channel anywhere in it.
        /// </summary>
        internal static bool Planar(in VisorMenuVertex a, in VisorMenuVertex b, in VisorMenuVertex c, in VisorMenuVertex d) =>
            Planar(a.Position.z, b.Position.z, c.Position.z, d.Position.z)
            && a.Color.r + c.Color.r == b.Color.r + d.Color.r && a.Color.g + c.Color.g == b.Color.g + d.Color.g
            && a.Color.b + c.Color.b == b.Color.b + d.Color.b && a.Color.a + c.Color.a == b.Color.a + d.Color.a
            && Planar(a.Uv0, b.Uv0, c.Uv0, d.Uv0) && Planar(a.Uv1, b.Uv1, c.Uv1, d.Uv1) && Planar(a.Uv2, b.Uv2, c.Uv2, d.Uv2)
            && Planar(a.Uv3, b.Uv3, c.Uv3, d.Uv3) && Planar(a.Normal.x, b.Normal.x, c.Normal.x, d.Normal.x)
            && Planar(a.Normal.y, b.Normal.y, c.Normal.y, d.Normal.y) && Planar(a.Normal.z, b.Normal.z, c.Normal.z, d.Normal.z)
            && Planar(a.Tangent, b.Tangent, c.Tangent, d.Tangent);

        private static float Mix(float a, float b, float c, float wb, float wc) => a + wb * (b - a) + wc * (c - a);

        private static byte Mix(byte a, byte b, byte c, float wb, float wc)
        {
            float value = a + wb * (b - a) + wc * (c - a);
            return value <= 0f ? (byte)0 : value >= 255f ? (byte)255 : (byte)(value + 0.5f);
        }

        private static VisorMenuFloat4 Mix(in VisorMenuFloat4 a, in VisorMenuFloat4 b, in VisorMenuFloat4 c, float wb, float wc) =>
            new VisorMenuFloat4(Mix(a.X, b.X, c.X, wb, wc), Mix(a.Y, b.Y, c.Y, wb, wc), Mix(a.Z, b.Z, c.Z, wb, wc), Mix(a.W, b.W, c.W, wb, wc));

        private static bool Same(in VisorMenuFloat4 a, in VisorMenuFloat4 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.W == b.W;

        private static bool Planar(float a, float b, float c, float d) =>
            Math.Abs(a + c - b - d) <= PlaneTolerance * (1f + Math.Abs(a) + Math.Abs(b) + Math.Abs(c) + Math.Abs(d));

        private static bool Planar(in VisorMenuFloat4 a, in VisorMenuFloat4 b, in VisorMenuFloat4 c, in VisorMenuFloat4 d) =>
            Planar(a.X, b.X, c.X, d.X) && Planar(a.Y, b.Y, c.Y, d.Y) && Planar(a.Z, b.Z, c.Z, d.Z) && Planar(a.W, b.W, c.W, d.W);
    }
}
