namespace UnityEngine
{
    internal struct Vector2
    {
        internal float x;
        internal float y;

        internal Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }
    }

    internal static class Mathf
    {
        internal static float Max(float left, float right) => left > right ? left : right;
        internal static int Max(int left, int right) => left > right ? left : right;
        internal static float Min(float left, float right) => left < right ? left : right;
        internal static float Clamp(float value, float min, float max) =>
            value < min ? min : value > max ? max : value;
    }
}
