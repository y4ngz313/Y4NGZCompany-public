namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>What a scan node's tag text shows.</summary>
    internal enum HudScanTextPhase
    {
        /// <summary>Empty and transparent (before +50 ms).</summary>
        None = 0,

        /// <summary>Scrambled glyphs locking left to right; <see cref="HudScanNodeDraw.TextStep"/> is the decode step.</summary>
        Decode = 1,

        /// <summary>Every glyph scrambled (the hide); <see cref="HudScanNodeDraw.TextStep"/> is the scramble step.</summary>
        Scramble = 2,

        /// <summary>The real text.</summary>
        Settled = 3
    }

    /// <summary>What a scan node's barcode shows.</summary>
    internal enum HudScanBarcodePhase
    {
        /// <summary>Not drawn yet.</summary>
        None = 0,

        /// <summary>A pattern other than its own (<see cref="HudBarcode.SwapIndex"/> of <see cref="HudScanNodeDraw.BarcodeStep"/>), dim.</summary>
        Swap = 1,

        /// <summary>Its own pattern at full alpha.</summary>
        Own = 2
    }

    /// <summary>One frame of a scan node's motion.</summary>
    internal readonly struct HudScanNodeDraw
    {
        internal HudScanNodeDraw(
            bool active,
            float scale,
            float boxAlpha,
            float tagAlpha,
            HudScanTextPhase textPhase,
            int textStep,
            HudScanBarcodePhase barcodePhase,
            int barcodeStep)
        {
            Active = active;
            Scale = scale;
            BoxAlpha = boxAlpha;
            TagAlpha = tagAlpha;
            TextPhase = textPhase;
            TextStep = textStep;
            BarcodePhase = barcodePhase;
            BarcodeStep = barcodeStep;
        }

        /// <summary>False at rest and after a hide: the node draws nothing and its object may be deactivated.</summary>
        internal bool Active { get; }

        /// <summary>The box size as a fraction of its final size, about its centre (0..1).</summary>
        internal float Scale { get; }

        /// <summary>The box strokes' opacity (0..1).</summary>
        internal float BoxAlpha { get; }

        /// <summary>The tag and barcode's opacity (0..1).</summary>
        internal float TagAlpha { get; }

        internal HudScanTextPhase TextPhase { get; }

        /// <summary>The step index for <c>HudDecodeLine.Decode</c> or <c>Scramble</c>; 0 in the other phases.</summary>
        internal int TextStep { get; }

        internal HudScanBarcodePhase BarcodePhase { get; }

        /// <summary>The step index for <see cref="HudBarcode.SwapIndex"/>; 0 in the other phases.</summary>
        internal int BarcodeStep { get; }
    }

    /// <summary>
    /// One scan node's box, tag and barcode motion (#2066 S3, the mock's motion_scan.py): the box grows from its
    /// centre in 150 ms while its opacity rises over 50 ms; the tag and barcode follow from +50 ms on the shared
    /// 50 ms steps; a hide shrinks the box in 100 ms; an appear on a showing node replays (shrink, then grow). The
    /// state is the recorded start times, so <see cref="Evaluate"/> is a pure function of them and the clock: a long
    /// frame skips steps and never an end state. The clock is unscaled seconds the caller reads once per frame.
    /// Engine-free; no allocation.
    /// </summary>
    internal struct HudScanNodeMotion
    {
        /// <summary>The grow in seconds (cubic ease-out of the scale).</summary>
        internal const float GrowSeconds = 0.15f;

        /// <summary>The box opacity's rise in seconds.</summary>
        internal const float FadeInSeconds = 0.05f;

        /// <summary>The hide in seconds; a replay shrinks for the same time.</summary>
        internal const float HideSeconds = 0.10f;

        /// <summary>When the tag and barcode start, after the grow's start.</summary>
        internal const float TagDelaySeconds = 0.05f;

        /// <summary>The last decode step (the last glyph locks on it; the text is settled after).</summary>
        internal const int LastDecodeStep = 4;

        /// <summary>The last barcode swap step (its own pattern shows from the step after).</summary>
        internal const int LastSwapStep = 2;

        private enum Mode : byte
        {
            Rest = 0,
            Grow = 1,
            Hide = 2,
            Replay = 3
        }

        private Mode _mode;

        // The grow: its start (a replay's lies after its shrink) and the scale and box opacity it rises from.
        private float _growStart;
        private float _growFromScale;
        private float _growFromAlpha;

        // The shrink: its start and what the node showed then, so the hide continues from the current look.
        private float _hideStart;
        private float _hideScale;
        private float _hideBoxAlpha;
        private float _hideTagAlpha;

        /// <summary>
        /// Starts the grow. From rest it grows from scale 0; on a showing node it replays (the 100 ms shrink, then
        /// the grow from 0 starting 100 ms later); during a hide it grows from the scale and opacity the hide has
        /// reached, so nothing jumps. The decode restarts with the grow.
        /// </summary>
        internal void Appear(float now)
        {
            HudScanNodeDraw d = Evaluate(now);
            if (!d.Active)
            {
                StartGrow(now, 0f, 0f);
                return;
            }

            if (InShrink(now))
            {
                StartGrow(now, d.Scale, d.BoxAlpha);
                return;
            }

            StartShrink(now, d);
            _growStart = now + HideSeconds;
            _growFromScale = 0f;
            _growFromAlpha = 0f;
            _mode = Mode.Replay;
        }

        /// <summary>
        /// Starts the 100 ms hide from the node's current look. A hide already running keeps its clock; one that
        /// interrupts a replay's shrink drops the pending grow.
        /// </summary>
        internal void Hide(float now)
        {
            if (_mode == Mode.Rest)
                return;

            HudScanNodeDraw d = Evaluate(now);
            if (!d.Active)
            {
                _mode = Mode.Rest;
                return;
            }

            if (InShrink(now))
            {
                _mode = Mode.Hide;
                return;
            }

            StartShrink(now, d);
            _mode = Mode.Hide;
        }

        /// <summary>Rest at once, with no hide (a node vanilla cut, a view change).</summary>
        internal void Cut() => _mode = Mode.Rest;

        /// <summary>The look at <paramref name="now"/>. Changes no state.</summary>
        internal readonly HudScanNodeDraw Evaluate(float now)
        {
            switch (_mode)
            {
                case Mode.Grow:
                    return Growing(now);
                case Mode.Hide:
                    return now >= _hideStart + HideSeconds ? default : Shrinking(now);
                case Mode.Replay:
                    return now < _growStart ? Shrinking(now) : Growing(now);
                default:
                    return default;
            }
        }

        private readonly bool InShrink(float now) => _mode == Mode.Hide || (_mode == Mode.Replay && now < _growStart);

        private void StartGrow(float now, float fromScale, float fromAlpha)
        {
            _growStart = now;
            _growFromScale = fromScale;
            _growFromAlpha = fromAlpha;
            _mode = Mode.Grow;
        }

        private void StartShrink(float now, in HudScanNodeDraw d)
        {
            _hideStart = now;
            _hideScale = d.Scale;
            _hideBoxAlpha = d.BoxAlpha;
            _hideTagAlpha = d.TagAlpha;
        }

        // The grow's scale runs from where it started to 1 on the out-cubic; the opacity rises linearly to 1.
        private readonly HudScanNodeDraw Growing(float now)
        {
            float t = now - _growStart;
            float scale = _growFromScale + (1f - _growFromScale) * HudEasing.Evaluate(HudEase.OutCubic, t / GrowSeconds);
            float alpha = _growFromAlpha + (1f - _growFromAlpha) * Clamp01(t / FadeInSeconds);

            int k = HudMotionStep.Index(_growStart + TagDelaySeconds, now);
            HudScanTextPhase text = k < 0 ? HudScanTextPhase.None : k <= LastDecodeStep ? HudScanTextPhase.Decode : HudScanTextPhase.Settled;
            HudScanBarcodePhase barcode = k < 0 ? HudScanBarcodePhase.None : k <= LastSwapStep ? HudScanBarcodePhase.Swap : HudScanBarcodePhase.Own;
            return new HudScanNodeDraw(
                true,
                scale,
                alpha,
                k < 0 ? 0f : 1f,
                text,
                text == HudScanTextPhase.Decode ? k : 0,
                barcode,
                barcode == HudScanBarcodePhase.Swap ? k : 0);
        }

        // The hide's scale is the mock's ease-in, scale * (1 - u^3) for u = t / 0.1 (out-cubic of 1 - u); the box
        // opacity holds for the first half and falls to 0 over the second; the tag and barcode fade over all of it.
        private readonly HudScanNodeDraw Shrinking(float now)
        {
            float u = Clamp01((now - _hideStart) / HideSeconds);
            float scale = _hideScale * HudEasing.Evaluate(HudEase.OutCubic, 1f - u);
            float alpha = _hideBoxAlpha * (u <= 0.5f ? 1f : 2f * (1f - u));
            int step = HudMotionStep.Index(_hideStart, now);
            return new HudScanNodeDraw(
                true,
                scale,
                alpha,
                _hideTagAlpha * (1f - u),
                HudScanTextPhase.Scramble,
                step,
                HudScanBarcodePhase.Swap,
                step);
        }

        private static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;
    }
}
