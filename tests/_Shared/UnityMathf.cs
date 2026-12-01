#nullable disable
using System;

namespace UnityEngine
{
    // Unity's formulas: Clamp, Max and Min are ternaries (no Math.Clamp, which throws when min > max),
    // Lerp's interpolant is clamped to [0, 1], and rounding is to-even.
    public static partial class Mathf
    {
        public const float PI = MathF.PI;
        public const float Rad2Deg = 57.29578f;
        public const float Deg2Rad = 0.0174532924f;

        public static float Abs(float value) => Math.Abs(value);
        public static int Abs(int value) => Math.Abs(value);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Sign(float value) => value >= 0f ? 1f : -1f;

        public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
        public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0f;

        public static float SmoothStep(float from, float to, float t)
        {
            t = Clamp01(t);
            t = -2.0F * t * t * t + 3.0F * t * t;
            return to * t + from * (1F - t);
        }

        public static float MoveTowards(float current, float target, float maxDelta) =>
            Abs(target - current) <= maxDelta ? target : current + Sign(target - current) * maxDelta;

        public static float Round(float value) => MathF.Round(value, MidpointRounding.ToEven);
        public static int RoundToInt(float value) => (int)MathF.Round(value, MidpointRounding.ToEven);
        public static float Floor(float value) => MathF.Floor(value);
        public static int FloorToInt(float value) => (int)Math.Floor(value);
        public static int CeilToInt(float value) => (int)Math.Ceiling(value);

        public static float Sqrt(float value) => MathF.Sqrt(value);
        public static float Sin(float value) => MathF.Sin(value);
        public static float Cos(float value) => MathF.Cos(value);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);

        public static float Repeat(float value, float length) => Clamp(value - MathF.Floor(value / length) * length, 0f, length);

        public static float DeltaAngle(float current, float target)
        {
            float delta = Repeat(target - current, 360f);
            return delta > 180f ? delta - 360f : delta;
        }

        public static bool Approximately(float a, float b) =>
            Abs(b - a) < Max(0.000001f * Max(Abs(a), Abs(b)), float.Epsilon * 8f);
    }
}
