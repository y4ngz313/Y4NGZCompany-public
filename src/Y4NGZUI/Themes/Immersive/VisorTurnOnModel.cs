using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The frame's parts that rise in turn at a HUD start, each a group of surfaces that share one start.</summary>
    internal enum VisorTurnOnPart
    {
        None,
        Compass,
        Top,
        Lower,
        Hotbar,
    }

    /// <summary>
    /// The frame's turn-on, engine-free: each part rises 0 to 1 over <see cref="VisorStartupTable.TurnOnRamp"/> from its own
    /// start, seconds after the HUD start, and from <see cref="VisorStartupTable.TurnOnEnd"/> on nothing is scaled.
    /// </summary>
    internal static class VisorTurnOnModel
    {
        /// <summary>The part <paramref name="surface"/> belongs to; <see cref="VisorTurnOnPart.None"/> for every surface that is never scaled.</summary>
        internal static VisorTurnOnPart PartOf(HudSurface surface)
        {
            switch (surface)
            {
                case HudSurface.Clock:
                    return VisorTurnOnPart.Compass;
                case HudSurface.Vitals:
                case HudSurface.ContractCard:
                    return VisorTurnOnPart.Top;
                case HudSurface.Chat:
                case HudSurface.ControlTips:
                    return VisorTurnOnPart.Lower;
                case HudSurface.Hotbar:
                    return VisorTurnOnPart.Hotbar;
                default:
                    return VisorTurnOnPart.None;
            }
        }

        /// <summary>The part's level 0..1 <paramref name="seconds"/> after the HUD start; 1 for <see cref="VisorTurnOnPart.None"/>.</summary>
        internal static float Level(VisorTurnOnPart part, float seconds)
        {
            float start;
            switch (part)
            {
                case VisorTurnOnPart.Compass:
                    start = VisorStartupTable.TurnOnCompass;
                    break;
                case VisorTurnOnPart.Top:
                    start = VisorStartupTable.TurnOnTop;
                    break;
                case VisorTurnOnPart.Lower:
                    start = VisorStartupTable.TurnOnLower;
                    break;
                case VisorTurnOnPart.Hotbar:
                    start = VisorStartupTable.TurnOnHotbar;
                    break;
                default:
                    return 1f;
            }

            float level = (seconds - start) / VisorStartupTable.TurnOnRamp;
            return level <= 0f ? 0f : level >= 1f ? 1f : level;
        }
    }

    /// <summary>One HUD start's turn-on: armed at the start, ended by <see cref="Cancel"/> or by <see cref="Expire"/> at the end.</summary>
    internal sealed class VisorTurnOnState
    {
        private float _start;

        /// <summary>True from <see cref="Arm"/> under Immersive until the end or <see cref="Cancel"/>.</summary>
        internal bool Running { get; private set; }

        /// <summary>Starts the turn-on at <paramref name="now"/>; it runs only when <paramref name="themeIsImmersive"/>.</summary>
        internal void Arm(float now, bool themeIsImmersive)
        {
            _start = now;
            Running = themeIsImmersive;
        }

        /// <summary>Ends the turn-on at once.</summary>
        internal void Cancel() => Running = false;

        /// <summary>Ends the turn-on when <paramref name="now"/> is at or past <see cref="VisorStartupTable.TurnOnEnd"/> after the start.</summary>
        internal void Expire(float now)
        {
            if (Running && now - _start >= VisorStartupTable.TurnOnEnd)
                Running = false;
        }

        /// <summary>
        /// <paramref name="source"/> times the part's level at <paramref name="now"/>; <paramref name="source"/> itself while not
        /// running, for <see cref="VisorTurnOnPart.None"/> and, ending the turn-on, from the end on.
        /// </summary>
        internal float Apply(VisorTurnOnPart part, float source, float now)
        {
            Expire(now);
            return Running && part != VisorTurnOnPart.None ? source * VisorTurnOnModel.Level(part, now - _start) : source;
        }
    }
}
