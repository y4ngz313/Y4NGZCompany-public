namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The one timing rule of a row that arrives with a block reveal and leaves with it reversed, shared by the
    /// pick-up stack and any single card. With <c>a</c> the reveal start and <c>e</c> the exit start, every value
    /// lands on a <see cref="HudMotionStep"/>: reveal stages 0, 1, 2 at a, a + 1, a + 2 steps, settled from a + 3; the
    /// text clears until a + 1, decodes with locks on steps 1 to 4 after that and scrambles from e; the barcode is
    /// hidden until a + 1, swaps until a + 4, rests on its own pattern, and swaps again from e; exit stages 2, 1, 0 at
    /// e, e + 1, e + 2 and gone from e + 3. All state is a function of the clock, so a long frame skips steps but never an end state.
    /// Engine-free, allocation-free.
    /// </summary>
    internal static class HudPickupRowTimeline
    {
        /// <summary>The settled stage: no mask, no blocks.</summary>
        internal const int Settled = -1;

        /// <summary>The stage before <c>a</c>.</summary>
        internal const int Waiting = -2;

        /// <summary>The stage from the end of the exit.</summary>
        internal const int Gone = -3;

        /// <summary>Seconds from the reveal start to the exit start unless the row is forced out earlier.</summary>
        internal const float HoldSeconds = 3.5f;

        /// <summary>Seconds the rows take to slide one pitch.</summary>
        internal const float SlideSeconds = 0.12f;

        /// <summary>The text key that is a cleared line: before the decode starts.</summary>
        internal const int TextCleared = -1;

        private const int RevealSteps = 3;
        private const int ExitSteps = 3;
        private const int TextStartStep = 1;
        private const int FirstLockStep = 1;
        private const int LastLockStep = 4;
        private const int BarcodeStartStep = 1;
        private const int BarcodeLockStep = 4;

        // Keys of the exit's scramble start here, above every decode key.
        private const int HideKeyBase = 16;

        // Keeps the exit's barcode swaps off the decode's.
        private const int HideSeed = 0x2F0B4A93;

        /// <summary>The exit start of a row that is not forced out early.</summary>
        internal static float ExitStart(float a) => a + HoldSeconds;

        /// <summary>0 to 2 during the reveal, <see cref="Settled"/>, 2 down to 0 during the exit, <see cref="Waiting"/> before <paramref name="a"/> and <see cref="Gone"/> after the exit.</summary>
        internal static int Stage(float a, float e, float now)
        {
            if (now < a)
                return Waiting;
            if (now >= e)
            {
                int exit = HudMotionStep.Index(e, now);
                return exit >= ExitSteps ? Gone : ExitSteps - 1 - exit;
            }

            int reveal = HudMotionStep.Index(a, now);
            return reveal >= RevealSteps ? Settled : reveal;
        }

        /// <summary>
        /// Which output the row's text lines hold at <paramref name="now"/>: <see cref="TextCleared"/> before the
        /// decode, its step (0 to 4, held once every glyph has locked), or a scramble step above that. Equal keys mean
        /// equal output, so a caller applies the text only when the key changes.
        /// </summary>
        internal static int TextKey(float a, float e, float now)
        {
            if (now >= e)
            {
                int hide = HudMotionStep.Index(e, now);
                return HideKeyBase + (hide < ExitSteps ? hide : ExitSteps - 1);
            }

            // Steps counted from a + 1 step are the reveal's own steps less one.
            int step = HudMotionStep.Index(a, now) - TextStartStep;
            if (step < 0)
                return TextCleared;
            return step < LastLockStep ? step : LastLockStep;
        }

        /// <summary>Applies the output of <paramref name="key"/> to <paramref name="line"/>; true when the line's output changed.</summary>
        internal static bool ApplyText(HudDecodeLine line, int key, int seed, bool digitsOnly, float unlockedFactor)
        {
            if (key >= HideKeyBase)
                return line.Scramble(key - HideKeyBase, seed, digitsOnly, unlockedFactor);
            return line.Decode(key, FirstLockStep, LastLockStep, seed, digitsOnly, unlockedFactor);
        }

        /// <summary>
        /// The barcode's pattern (-1 hidden, with alpha 0) and alpha factor: hidden before a + 1 step, swapping at
        /// <paramref name="dim"/> until a + 4 steps, then <paramref name="own"/> at 1 (at <paramref name="dim"/> when
        /// <paramref name="dimOwn"/>), and swapping at <paramref name="dim"/> again from <paramref name="e"/>.
        /// </summary>
        internal static void BarcodeState(int own, bool dimOwn, float a, float e, float now, int seed, float dim, out int pattern, out float alpha)
        {
            if (now >= e)
            {
                pattern = HudBarcode.SwapIndex(own, HudMotionStep.Index(e, now), seed ^ HideSeed);
                alpha = dim;
                return;
            }

            int step = HudMotionStep.Index(a, now);
            if (step < BarcodeStartStep)
            {
                pattern = -1;
                alpha = 0f;
            }
            else if (step < BarcodeLockStep)
            {
                pattern = HudBarcode.SwapIndex(own, step - BarcodeStartStep, seed);
                alpha = dim;
            }
            else
            {
                pattern = own;
                alpha = dimOwn ? dim : 1f;
            }
        }
    }
}
