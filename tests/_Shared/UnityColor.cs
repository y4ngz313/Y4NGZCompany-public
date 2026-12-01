#nullable disable
using System;

namespace UnityEngine
{
    public partial struct Color : IEquatable<Color>
    {
        public float r, g, b, a;

        public Color(float r, float g, float b, float a = 1f)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);

        public static Color operator *(Color left, Color right) =>
            new Color(left.r * right.r, left.g * right.g, left.b * right.b, left.a * right.a);

        // The interpolant is clamped to [0, 1], as Unity's.
        public static Color Lerp(Color a, Color b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }

        public static Color operator *(Color color, float scale) =>
            new Color(color.r * scale, color.g * scale, color.b * scale, color.a * scale);

        public static Color HSVToRGB(float hue, float saturation, float value)
        {
            Color color = white;
            if (saturation == 0f)
                color = new Color(value, value, value);
            else if (value == 0f)
                color = black;
            else
            {
                float scaledHue = hue * 6f;
                int sector = (int)MathF.Floor(scaledHue);
                float fraction = scaledHue - sector;
                float p = value * (1f - saturation);
                float q = value * (1f - saturation * fraction);
                float t = value * (1f - saturation * (1f - fraction));
                switch (sector)
                {
                    case 0:
                    case 6:
                        color = new Color(value, t, p);
                        break;
                    case 1:
                        color = new Color(q, value, p);
                        break;
                    case 2:
                        color = new Color(p, value, t);
                        break;
                    case 3:
                        color = new Color(p, q, value);
                        break;
                    case 4:
                        color = new Color(t, p, value);
                        break;
                    case 5:
                    case -1:
                        color = new Color(value, p, q);
                        break;
                }
            }

            // Unity's three-argument overload clamps RGB (HDR is false) and keeps alpha at one.
            color.r = Math.Clamp(color.r, 0f, 1f);
            color.g = Math.Clamp(color.g, 0f, 1f);
            color.b = Math.Clamp(color.b, 0f, 1f);
            return color;
        }

        public static void RGBToHSV(Color rgbColor, out float H, out float S, out float V)
        {
            if (rgbColor.b > rgbColor.g && rgbColor.b > rgbColor.r)
                RGBToHSVHelper(4f, rgbColor.b, rgbColor.r, rgbColor.g, out H, out S, out V);
            else if (rgbColor.g > rgbColor.r)
                RGBToHSVHelper(2f, rgbColor.g, rgbColor.b, rgbColor.r, out H, out S, out V);
            else
                RGBToHSVHelper(0f, rgbColor.r, rgbColor.g, rgbColor.b, out H, out S, out V);
        }

        private static void RGBToHSVHelper(float offset, float dominant, float one, float two, out float H, out float S, out float V)
        {
            V = dominant;
            if (V == 0f)
            {
                S = 0f;
                H = 0f;
                return;
            }

            float diff = V - (one > two ? two : one);
            S = diff != 0f ? diff / V : 0f;
            H = (offset + (diff != 0f ? (one - two) / diff : one - two)) / 6f;
            if (H < 0f)
                H += 1f;
        }

        // Unity's == is approximate (squared distance over r, g, b and a under 1e-10); Equals is exact per component.
        public static bool operator ==(Color lhs, Color rhs)
        {
            float dr = lhs.r - rhs.r, dg = lhs.g - rhs.g, db = lhs.b - rhs.b, da = lhs.a - rhs.a;
            return dr * dr + dg * dg + db * db + da * da < 9.99999944E-11f;
        }

        public static bool operator !=(Color lhs, Color rhs) => !(lhs == rhs);

        public bool Equals(Color other) => r.Equals(other.r) && g.Equals(other.g) && b.Equals(other.b) && a.Equals(other.a);
        public override bool Equals(object other) => other is Color color && Equals(color);
        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
    }

    public partial struct Color32
    {
        public byte r, g, b, a;

        public Color32(byte r, byte g, byte b, byte a)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

        // Each channel is clamped and rounded to a byte, as Unity's.
        public static implicit operator Color32(Color c) =>
            new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));

        private static byte ToByte(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
    }

    public static partial class ColorUtility
    {
        public static string ToHtmlStringRGBA(Color color) =>
            $"{ToByte(color.r):X2}{ToByte(color.g):X2}{ToByte(color.b):X2}{ToByte(color.a):X2}";

        private static byte ToByte(float value) =>
            (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
    }
}
