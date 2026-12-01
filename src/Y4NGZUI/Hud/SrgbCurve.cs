using System;

namespace Y4NGZUI
{
    /// <summary>
    /// The sRGB transfer curve, exact, on 0..1 channels: <see cref="Linear"/> is what <c>Color.linear</c> applies and
    /// HDRP blends in, <see cref="Display"/> is the encoding it writes to the screen. Engine-free so the rows run it.
    /// </summary>
    internal static class SrgbCurve
    {
        private const double LinearBreak = 0.04045;
        private const double DisplayBreak = 0.04045 / 12.92;

        /// <summary>The linear-light value of the display value <paramref name="display"/>.</summary>
        internal static double Linear(double display) =>
            display <= LinearBreak ? display / 12.92 : Math.Pow((display + 0.055) / 1.055, 2.4);

        /// <summary>The display value of the linear-light value <paramref name="linear"/>; the inverse of <see cref="Linear"/>.</summary>
        internal static double Display(double linear) =>
            linear <= DisplayBreak ? linear * 12.92 : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
    }
}
