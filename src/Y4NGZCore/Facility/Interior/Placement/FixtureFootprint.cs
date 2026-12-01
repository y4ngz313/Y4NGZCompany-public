using UnityEngine;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public readonly struct FixtureFootprint
    {
        public readonly Vector3 LocalFront;
        public readonly Vector3 LocalBack;
        public readonly Vector3 LocalUp;
        public readonly Vector3 Size;
        public readonly float BackPlaneOffset;
        public readonly float BottomOffset;
        public readonly float FrontClearance;
        public readonly float InteractionHeight;

        public FixtureFootprint(
            Vector3 localFront,
            Vector3 localBack,
            Vector3 localUp,
            Vector3 size,
            float backPlaneOffset,
            float bottomOffset,
            float frontClearance,
            float interactionHeight)
        {
            LocalFront = SafeAxis(localFront, Vector3.forward);
            LocalBack = SafeAxis(localBack, Vector3.back);
            LocalUp = SafeAxis(localUp, Vector3.up);
            Size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            BackPlaneOffset = Mathf.Max(0f, backPlaneOffset);
            BottomOffset = bottomOffset;
            FrontClearance = Mathf.Max(0.35f, frontClearance);
            InteractionHeight = Mathf.Max(0.2f, interactionHeight);
        }

        public static FixtureFootprint Mainframe(float backOffset)
        {
            return new FixtureFootprint(
                Vector3.back,
                Vector3.forward,
                Vector3.up,
                new Vector3(1.55f, 2.2f, 0.82f),
                backOffset,
                0f,
                1.35f,
                1.15f);
        }

        public static FixtureFootprint Alarm(float backOffset)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(0.72f, 1.0f, 0.36f),
                backOffset,
                0.85f,
                1.05f,
                1.2f);
        }

        public static FixtureFootprint Vault(float backOffset)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(1.0f, 1.45f, 0.86f),
                backOffset,
                0f,
                1.15f,
                0.95f);
        }

        public static FixtureFootprint LargeBackWall(
            float width,
            float height,
            float depth,
            float backOffset,
            float frontClearance,
            float interactionHeight)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(width, height, depth),
                backOffset,
                0f,
                frontClearance,
                interactionHeight);
        }

        /// <summary>
        /// A prop with no wall to back onto (<see cref="InteriorPlacementRole.FreeStandingFloorProp"/>):
        /// local +Z is its front, +Y up, base on the floor, no back plane. The front clearance is the
        /// depth plus 0.5 m so the interaction point, which the placement service puts 0.55 of it
        /// ahead of the centre, lands just past the front rim (0.05 × depth + 0.275 m beyond it)
        /// rather than inside the body; the interaction height is 0.6 m, about rim height.
        /// </summary>
        public static FixtureFootprint FreeStanding(float width, float height, float depth)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(width, height, depth),
                0f,
                0f,
                Mathf.Abs(depth) + 0.5f,
                0.6f);
        }

        private static Vector3 SafeAxis(Vector3 value, Vector3 fallback)
        {
            if (value.sqrMagnitude < 1e-6f) return fallback;
            return value.normalized;
        }
    }
}
