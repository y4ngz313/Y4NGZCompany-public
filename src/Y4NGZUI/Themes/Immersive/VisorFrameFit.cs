using System;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>A group of the frame's surfaces that the fit moves sideways as a whole (<see cref="VisorFrameFit"/>).</summary>
    internal enum VisorFrameGroup
    {
        None = -1,
        Chat,
        Radar,
        Vitals, // the vitals and the perk row above their track
        MoonCard,
        ContractCard,
        ControlTips,
    }

    /// <summary>
    /// How the frame fits a screen that does not show all of it, in frame px, engine-free. Each side group
    /// (<see cref="VisorFrameGroup"/>) is pulled as a whole, only sideways and only as far as its outer ink needs to keep
    /// <see cref="Margin"/> inside the screen's edge, and never past its room: the most it moves inward before it comes within
    /// <see cref="Margin"/> of a surface that shows with it, measured on the reference screen (2560 x 1440, stock picture,
    /// field of view 66). When the rooms cannot bring every group inside, or the frame's ink is taller than the screen, the
    /// whole frame is also drawn smaller about the stock picture's centre (<see cref="VisorGlassPoseModel.OriginX"/>,
    /// <see cref="VisorGlassPoseModel.OriginY"/>) by the largest factor up to 1 at which everything fits, and the pulls are
    /// taken at that factor. Where the screen shows the whole frame the factor is exactly 1 and every pull exactly 0.
    /// </summary>
    internal static class VisorFrameFit
    {
        internal const int Groups = 6;

        /// <summary>The gap, frame px, a pulled group's outer ink keeps inside the screen's edge and outside its neighbours.</summary>
        internal const float Margin = 8f;

        // The vitals cross in vitals.fbx: its ink's and its halo's left edges, frame px, as VisorVitalsRows pins the part.
        private const float CrossInkLeft = 60.13f;
        private const float CrossHaloLeft = 48.63f;

        // The chat spine's ink x in the chat bundle, frame px, as VisorChatRows pins it. Its halo is not in source: it is
        // estimated as the cross's authored halo reach beyond its ink.
        private const float SpineX = -46.2f;

        /// <summary>
        /// The topmost ink of every glass surface, frame px: the contract card's cover. The bottommost is the utility slot's
        /// outline at eight slots, as the resolution rows box it (the outline's extent is not in source), rounded up to 0.1 px.
        /// </summary>
        internal const float InkTop = VisorContractCardTable.CoverTop;

        internal const float InkBottom = 1416.7f;

        private readonly struct Side
        {
            internal readonly bool Left;
            internal readonly float Edge;
            internal readonly float Room;
            internal readonly HudSurface Neighbour;

            internal Side(bool left, float edge, float room, HudSurface neighbour)
            {
                Left = left;
                Edge = edge;
                Room = room;
                Neighbour = neighbour;
            }
        }

        // Per group: its side, its outer ink edge, its room and the surface that limits the room. The rooms are the resolution
        // rows' measure on the reference screen, rounded down to 0.1 px.
        private static readonly Side[] Table =
        {
            new Side(true, SpineX - (CrossInkLeft - CrossHaloLeft), 123.5f, HudSurface.Quota),
            new Side(true, VisorRadarTable.Left - VisorRadarTable.CoverMargin, 153.9f, HudSurface.PlayerMenu),
            new Side(true, CrossHaloLeft, 53.2f, HudSurface.Clock),
            new Side(true, VisorMoonCardModel.CoverLeft, 831.7f, HudSurface.ControlTips),
            new Side(false, VisorContractCardTable.CoverRight, 141.3f, HudSurface.Clock),
            new Side(false, VisorTipsTable.RightEdge + VisorTipsTable.CoverMargin, 106.8f, HudSurface.PlayerMenu),
        };

        /// <summary>True for a group on the frame's left, which is pulled right.</summary>
        internal static bool IsLeft(VisorFrameGroup group) => Table[(int)group].Left;

        /// <summary>The group's outer ink edge, frame x: its left edge on the left, its right edge on the right.</summary>
        internal static float Edge(VisorFrameGroup group) => Table[(int)group].Edge;

        /// <summary>The most the group may be pulled inward, frame px.</summary>
        internal static float Room(VisorFrameGroup group) => Table[(int)group].Room;

        /// <summary>The surface the group's room ends at.</summary>
        internal static HudSurface Neighbour(VisorFrameGroup group) => Table[(int)group].Neighbour;

        /// <summary>
        /// The fit for a screen that shows frame x <paramref name="left"/>..<paramref name="right"/> and frame y
        /// <paramref name="top"/>..<paramref name="bottom"/> of the frame at its full size
        /// (<see cref="VisorGlassPoseModel.VisibleSpan"/>), a span that holds the stock picture's centre: the frame's
        /// <paramref name="factor"/> (at most 1) and each group's pull into <paramref name="pulls"/> (<see cref="Groups"/>
        /// long), frame px, positive right, at that factor.
        /// </summary>
        internal static void Solve(float left, float right, float top, float bottom, out float factor, float[] pulls)
        {
            const double centreX = VisorGlassPoseModel.OriginX;
            const double centreY = VisorGlassPoseModel.OriginY;
            double largest = 1.0;
            for (int g = 0; g < Groups; g++)
            {
                Side side = Table[g];
                largest = Math.Min(largest, side.Left
                    ? Largest(left - centreX, side.Edge + side.Room - Margin - centreX)
                    : Largest(centreX - right, centreX - (side.Edge - side.Room + Margin)));
            }

            largest = Math.Min(largest, Largest(top - centreY, InkTop - Margin - centreY));
            largest = Math.Min(largest, Largest(centreY - bottom, centreY - (InkBottom + Margin)));
            factor = (float)largest;

            // The screen's edges in the frame's own px at the factor.
            float shownLeft = Unfit(left, VisorGlassPoseModel.OriginX, factor);
            float shownRight = Unfit(right, VisorGlassPoseModel.OriginX, factor);
            for (int g = 0; g < Groups; g++)
            {
                Side side = Table[g];
                pulls[g] = side.Left
                    ? Math.Min(Math.Max(0f, shownLeft + Margin - side.Edge), side.Room)
                    : Math.Max(Math.Min(0f, shownRight - Margin - side.Edge), -side.Room);
            }
        }

        /// <summary>
        /// A coordinate of the helmet, frame px where the frame at its full size lands (the rim), in the frame's own px at
        /// <paramref name="factor"/>: <paramref name="origin"/> is <see cref="VisorGlassPoseModel.OriginX"/> or
        /// <see cref="VisorGlassPoseModel.OriginY"/>. Unchanged at 1.
        /// </summary>
        internal static float Unfit(float frame, float origin, float factor) => factor == 1f ? frame : origin + (frame - origin) / factor;

        // The largest factor f with reach / f no farther out than limit: reach is where the screen's edge stands, limit how far
        // out the ink may stand, both from the centre and negative outward. No bound while the limit is on the inner side.
        private static double Largest(double reach, double limit) => limit < 0.0 ? reach / limit : double.PositiveInfinity;
    }

    /// <summary>
    /// The fit the frame draws now (<see cref="VisorFrameFit.Solve"/>'s factor and pulls) and what each pull moves: the roots
    /// it is written to and the owners whose ink box and light region ride them. Engine-free: a root is held as the object
    /// the engine writes. Fixed arrays: nothing allocates after construction.
    /// </summary>
    internal sealed class VisorFramePulls
    {
        internal const int Max = 16;

        /// <summary>The least move of the factor <see cref="Take"/> counts; a smaller one is the helmet rig's rounding noise.</summary>
        internal const float FactorStep = 1e-5f;

        /// <summary>The least move of a pull <see cref="Take"/> counts, frame px.</summary>
        internal const float PullStep = 1f / 64f;

        private readonly object[] _owners = new object[Max];
        private readonly object[] _roots = new object[Max];
        private readonly VisorFrameGroup[] _groups = new VisorFrameGroup[Max];
        private readonly bool[] _stays = new bool[Max];
        private readonly float[] _pulls = new float[VisorFrameFit.Groups];
        private int _count;

        /// <summary>The frame's factor now, 1 at its full size.</summary>
        internal float Factor { get; private set; } = 1f;

        /// <summary>How many roots ride a pull.</summary>
        internal int Count => _count;

        /// <summary>
        /// <paramref name="owner"/>'s <paramref name="root"/> rides <paramref name="group"/>'s pull from now on, and so do the
        /// owner's ink box and light region. A root that <paramref name="stays"/> is a child of a root the group moves and keeps
        /// its place on the frame: it is written back by the pull, and its owner's boxes do not move. An owner already in takes
        /// the new root; past <see cref="Max"/> owners it is dropped.
        /// </summary>
        internal void Join(object owner, object root, VisorFrameGroup group, bool stays)
        {
            if (owner == null || group == VisorFrameGroup.None)
                return;

            int at = IndexOf(owner);
            if (at < 0)
            {
                if (_count == Max)
                    return;
                at = _count++;
                _owners[at] = owner;
            }

            _roots[at] = root;
            _groups[at] = group;
            _stays[at] = stays;
        }

        /// <summary><paramref name="owner"/>'s root and boxes ride no pull now; nothing for an owner not in.</summary>
        internal void Leave(object owner)
        {
            int at = owner == null ? -1 : IndexOf(owner);
            if (at < 0)
                return;

            _count--;
            for (int i = at; i < _count; i++)
            {
                _owners[i] = _owners[i + 1];
                _roots[i] = _roots[i + 1];
                _groups[i] = _groups[i + 1];
                _stays[i] = _stays[i + 1];
            }

            _owners[_count] = null;
            _roots[_count] = null;
        }

        /// <summary>The pull <paramref name="owner"/>'s ink box and light region ride, frame px: 0 for an owner not in or one that stays.</summary>
        internal float Of(object owner)
        {
            int at = owner == null ? -1 : IndexOf(owner);
            return at < 0 || _stays[at] ? 0f : _pulls[(int)_groups[at]];
        }

        /// <summary><paramref name="group"/>'s pull now, frame px.</summary>
        internal float Pull(VisorFrameGroup group) => _pulls[(int)group];

        /// <summary>Root <paramref name="index"/>, below <see cref="Count"/>, as the owner handed it.</summary>
        internal object Root(int index) => _roots[index];

        /// <summary>The x root <paramref name="index"/> is written at, frame px: its group's pull, or that pull back for one that stays.</summary>
        internal float RootX(int index)
        {
            float pull = _pulls[(int)_groups[index]];
            return _stays[index] ? -pull : pull;
        }

        /// <summary>The x <paramref name="owner"/>'s root is written at; 0 for an owner not in.</summary>
        internal float RootX(object owner)
        {
            int at = owner == null ? -1 : IndexOf(owner);
            return at < 0 ? 0f : RootX(at);
        }

        /// <summary>
        /// Takes a new <paramref name="factor"/> and <paramref name="pulls"/> when either moved from what was taken last: the factor
        /// by more than <see cref="FactorStep"/>, a pull by more than <see cref="PullStep"/>, or either onto or off its rest value
        /// (factor 1, pull 0). True when taken, and then every value is held as given, so the rest values are held exactly. Nothing
        /// is held otherwise, so drift below the steps adds up against what was taken until it counts.
        /// </summary>
        internal bool Take(float factor, float[] pulls)
        {
            bool moved = Moved(Factor, factor, 1f, FactorStep);
            for (int g = 0; g < VisorFrameFit.Groups && !moved; g++)
                moved = Moved(_pulls[g], pulls[g], 0f, PullStep);
            if (!moved)
                return false;

            Factor = factor;
            Array.Copy(pulls, _pulls, VisorFrameFit.Groups);
            return true;
        }

        // True when `now` is more than `step` from `held`, or one of them is `rest` and the other is not.
        private static bool Moved(float held, float now, float rest, float step) =>
            Math.Abs(now - held) > step || (held == rest) != (now == rest);

        private int IndexOf(object owner)
        {
            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_owners[i], owner))
                    return i;
            }

            return -1;
        }
    }
}
