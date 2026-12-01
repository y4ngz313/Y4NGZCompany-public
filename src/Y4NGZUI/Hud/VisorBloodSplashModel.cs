using System;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W4-F): the pure rules of the visor blood splash. One BloodVFX gore burst lands blood on the local visor
    /// when it is near the camera but not the local player's own body, in front of the camera and on the view (give or
    /// take a margin), and sprays toward the camera or has no direction. A gib burst (#1863 D3) lands on distance alone:
    /// within <see cref="GibRangeMetres"/>, whichever way it sprays or you face, at the view edge toward it when it is off
    /// the view. <see cref="VisorBloodSplashRateGate"/> caps how often splashes land. Engine-free apart from the
    /// <see cref="Vector2"/> and <see cref="Vector3"/> values it reads and returns
    /// (plain field math), so the regression rows can link it without Unity.
    /// </summary>
    internal static class VisorBloodSplashModel
    {
        internal const float OwnTorsoMetres = 0.6f; // gore nearer the camera than this is the local player's own body; LocalHitFeedback owns those hits
        internal const float OwnBodyRadiusMetres = 0.45f; // gore this near the player's feet (sideways only) and below the camera is the local player's own wound
        internal const float RangeBaseMetres = 2.5f; // the reach of a burst of no weight
        internal const float RangePerWeightMetres = 2.5f; // reach added per unit of weight: a weight-1 burst reaches 5 m
        internal const float ViewportMargin = 0.1f; // a burst this far past a view edge, in view fractions, still lands at that edge
        internal const float SprayFacingMin = 0.2f; // a directional burst lands only when its spray's cosine toward the camera is above this
        internal const float GibRangeMetres = 5f; // #1863 D3: a gib burst this near the camera always splashes, whatever its weight, spray or place on the view
        internal const int MaxSplashesPerSecond = 3; // at most this many splashes land within RateWindowSeconds
        internal const float RateWindowSeconds = 1f; // the window MaxSplashesPerSecond counts over
        internal const float MinSplashGapSeconds = 0.15f; // and never two within this many seconds of each other
        internal const float SplashJitter = 0.05f; // a splash lands up to this fraction of the view from the burst's point, either way

        internal const float DirectionEpsilonSqr = 0.0001f; // a direction with a squared length at or below this is no direction
        private const float ViewCentreEpsilon = 0.0001f; // an off-view gib burst this near the view centre (dead ahead or behind) lands at the centre

        /// <summary>
        /// Whether one gore burst at <paramref name="origin"/> lands a splash, and where. The camera is at
        /// <paramref name="cameraPosition"/>; <paramref name="viewportPoint"/> is the origin as the camera's
        /// <c>WorldToViewportPoint</c> gives it (x and y 0..1 across the view from the bottom left, z the depth in
        /// front of the camera). <paramref name="bodyPosition"/> is the local player's feet (root) position: gore under
        /// <see cref="OwnBodyRadiusMetres"/> from it sideways and below the camera is the player's own wound (#1789).
        /// <paramref name="direction"/> is the spray (any length; zero means every way) and
        /// <paramref name="weight"/> the burst's weight, clamped to 0..1. <paramref name="isGib"/> marks a burst of a gib
        /// death, which takes the gib rule (#1863 D3) past the own-body misses. A miss is <c>default</c>.
        /// </summary>
        internal static VisorBloodSplash Evaluate(Vector3 cameraPosition, Vector3 bodyPosition, Vector3 viewportPoint, Vector3 origin, Vector3 direction, float weight, bool isGib = false)
        {
            // No weight (or NaN) is no burst.
            if (!(weight > 0f))
                return default;
            float w = Math.Min(1f, weight);

            // The local player's own body sits under the camera, and gore past the burst's reach is too far to land.
            float toCameraX = cameraPosition.x - origin.x;
            float toCameraY = cameraPosition.y - origin.y;
            float toCameraZ = cameraPosition.z - origin.z;
            float distance = (float)Math.Sqrt(toCameraX * toCameraX + toCameraY * toCameraY + toCameraZ * toCameraZ);
            if (distance < OwnTorsoMetres)
                return default;

            // Looking down, or with a finisher chute on you, your own wound can sit past the torso radius: skip gore around your own body below the camera.
            float fromBodyX = origin.x - bodyPosition.x;
            float fromBodyZ = origin.z - bodyPosition.z;
            if (fromBodyX * fromBodyX + fromBodyZ * fromBodyZ < OwnBodyRadiusMetres * OwnBodyRadiusMetres && origin.y < cameraPosition.y)
                return default;

            if (isGib)
                return EvaluateGib(viewportPoint, distance);

            float range = RangeBaseMetres + RangePerWeightMetres * w;
            if (distance > range)
                return default;

            // Behind the camera, or off the view by more than the margin: the glass is not between you and it.
            if (viewportPoint.z <= 0f)
                return default;
            if (!WithinViewMargin(viewportPoint.x) || !WithinViewMargin(viewportPoint.y))
                return default;

            // A directional burst must spray your way; one with no direction sprays every way, so some of it reaches you.
            float directionSqr = direction.x * direction.x + direction.y * direction.y + direction.z * direction.z;
            if (directionSqr > DirectionEpsilonSqr)
            {
                float along = direction.x * toCameraX + direction.y * toCameraY + direction.z * toCameraZ;
                float facing = along / ((float)Math.Sqrt(directionSqr) * distance);
                if (facing <= SprayFacingMin)
                    return default;
            }

            return new VisorBloodSplash(new Vector2(Clamp01(viewportPoint.x), Clamp01(viewportPoint.y)), distance);
        }

        // #1863 D3: a gib burst lands on distance alone; its weight does not set its reach.
        private static VisorBloodSplash EvaluateGib(Vector3 viewportPoint, float distance)
        {
            if (!(distance <= GibRangeMetres)) // NaN misses too
                return default;

            return new VisorBloodSplash(GibViewPoint(viewportPoint), distance);
        }

        // On the view (give or take the margin) a gib splash lands where the burst shows; off it or behind the camera, on
        // the view edge toward the burst.
        private static Vector2 GibViewPoint(Vector3 viewportPoint)
        {
            if (viewportPoint.z > 0f && WithinViewMargin(viewportPoint.x) && WithinViewMargin(viewportPoint.y))
                return new Vector2(Clamp01(viewportPoint.x), Clamp01(viewportPoint.y));

            float dx = viewportPoint.x - 0.5f;
            float dy = viewportPoint.y - 0.5f;
            // WorldToViewportPoint mirrors a point behind the camera through the view centre.
            if (viewportPoint.z <= 0f)
            {
                dx = -dx;
                dy = -dy;
            }

            float ax = Math.Abs(dx);
            float ay = Math.Abs(dy);
            float extent = Math.Max(ax, ay);
            if (!(extent > ViewCentreEpsilon))
                return new Vector2(0.5f, 0.5f);

            // Scaled out to the nearer edge: the longer axis sits exactly on its edge.
            if (ax >= ay)
                return new Vector2(dx > 0f ? 1f : 0f, Clamp01(0.5f + dy * (0.5f / ax)));
            return new Vector2(Clamp01(0.5f + dx * (0.5f / ay)), dy > 0f ? 1f : 0f);
        }

        private static bool WithinViewMargin(float t) => t >= -ViewportMargin && t <= 1f + ViewportMargin;

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            return value >= 1f ? 1f : value;
        }
    }

    /// <summary>
    /// #1789 (W4-F): one evaluated gore burst: whether it lands, its view point (0..1 from the bottom left) and, for a
    /// hit, its distance from the camera in metres (#1863).
    /// </summary>
    internal readonly struct VisorBloodSplash
    {
        internal readonly bool Hit;
        internal readonly Vector2 Viewport;
        internal readonly float Distance;

        internal VisorBloodSplash(Vector2 viewport, float distance)
        {
            Hit = true;
            Viewport = viewport;
            Distance = distance;
        }
    }

    /// <summary>
    /// #1789 (W4-F): how often splashes land, on unscaled seconds passed in. A splash is dropped when it comes under
    /// <see cref="VisorBloodSplashModel.MinSplashGapSeconds"/> after the last one that landed, or when
    /// <see cref="VisorBloodSplashModel.MaxSplashesPerSecond"/> have landed within the last
    /// <see cref="VisorBloodSplashModel.RateWindowSeconds"/>. The splashes already on the glass stay; a dropped one is
    /// not counted. A fixed ring of the last landed times, so accepting allocates nothing.
    /// </summary>
    internal sealed class VisorBloodSplashRateGate
    {
        private readonly float[] _times = new float[VisorBloodSplashModel.MaxSplashesPerSecond];
        private int _count; // landed times held, up to the ring's length
        private int _oldest; // ring index of the oldest held time

        private int Newest => (_oldest + _count - 1) % _times.Length;

        /// <summary>True, and counted, when a splash at <paramref name="now"/> may land.</summary>
        internal bool TryAccept(float now)
        {
            if (_count > 0 && now - _times[Newest] < VisorBloodSplashModel.MinSplashGapSeconds)
                return false;
            if (_count == _times.Length && now - _times[_oldest] < VisorBloodSplashModel.RateWindowSeconds)
                return false;

            if (_count < _times.Length)
            {
                _times[(_oldest + _count) % _times.Length] = now;
                _count++;
            }
            else
            {
                // Full: the newest time takes the oldest's slot.
                _times[_oldest] = now;
                _oldest = (_oldest + 1) % _times.Length;
            }
            return true;
        }

        /// <summary>Forgets every landed time, so the next splash lands at once.</summary>
        internal void Reset()
        {
            _count = 0;
            _oldest = 0;
        }
    }
}
