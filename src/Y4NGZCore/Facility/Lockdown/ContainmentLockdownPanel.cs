using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Facility.Shared;
namespace Y4NGZCompany.Contracts.ContainmentBreach
{
    /// <summary>
    /// Drives a containment lockdown gate. The gate root sits in the doorway permanently and the
    /// two authored door halves slide laterally in their own local space, retracting
    /// into the frame jambs when open. While retracted the halves are hidden and non-blocking, so
    /// nothing is visible or solid until the lockdown actually fires.
    ///
    /// The single-panel vertical drop serves a doors prefab that exposes fewer than two slidable
    /// halves.
    /// </summary>
    internal sealed class ContainmentLockdownPanel : MonoBehaviour
    {
        private const float GateCloseDuration = 0.28f;
        private const float GateOpenDuration = 0.42f;

        internal struct SlidingHalf
        {
            internal readonly Transform Transform;
            internal readonly Vector3 ClosedLocalPosition;
            internal readonly Vector3 OpenLocalPosition;
            /// <summary>Hides the part of the leaf outside the jamb while it travels; null keeps a plain slide.</summary>
            internal readonly SlidingLeafJambClipper Clipper;

            internal SlidingHalf(Transform transform, Vector3 closedLocalPosition, Vector3 openLocalPosition)
                : this(transform, closedLocalPosition, openLocalPosition, null)
            {
            }

            internal SlidingHalf(
                Transform transform,
                Vector3 closedLocalPosition,
                Vector3 openLocalPosition,
                SlidingLeafJambClipper clipper)
            {
                Transform = transform;
                ClosedLocalPosition = closedLocalPosition;
                OpenLocalPosition = openLocalPosition;
                Clipper = clipper;
            }
        }

        private readonly List<SlidingHalf> _halves = new List<SlidingHalf>();
        private NavMeshObstacle _obstacle;
        private Coroutine _routine;
        private bool _slidingMode;
        private Vector3 _openPosition;
        private Vector3 _closedPosition;

        internal void PrepareSlidingHalves(List<SlidingHalf> halves, NavMeshObstacle obstacle)
        {
            _slidingMode = true;
            _obstacle = obstacle;
            _halves.Clear();
            if (halves != null)
                _halves.AddRange(halves);

            _closedPosition = transform.position;
            _openPosition = transform.position;
            foreach (SlidingHalf half in _halves)
            {
                if (half.Transform != null)
                    half.Transform.localPosition = half.OpenLocalPosition;
            }

            ApplyJambClips();
            SetObstacleArmed(false);
            SetGateVisible(false);
        }

        private void OnDestroy()
        {
            foreach (SlidingHalf half in _halves)
                half.Clipper?.Dispose();
        }

        /// <summary>
        /// Re-clips every half against its jamb for the halves' current positions. Runs before
        /// the renderers are shown and after every position write, so no frame ever draws a leaf
        /// outside the opening.
        /// </summary>
        private void ApplyJambClips()
        {
            foreach (SlidingHalf half in _halves)
                half.Clipper?.Apply();
        }

        internal void Prepare(Vector3 openPosition, Vector3 closedPosition, NavMeshObstacle obstacle = null)
        {
            _slidingMode = false;
            _obstacle = obstacle;
            _openPosition = openPosition;
            _closedPosition = closedPosition;
            transform.position = _openPosition;
            SetObstacleArmed(false);
        }

        internal void Close()
        {
            if (_slidingMode)
            {
                ApplyJambClips();
                SetGateVisible(true);
                Restart(AnimateHalves(closing: true, GateCloseDuration, destroyWhenDone: false));
                return;
            }

            Restart(AnimateRoot(transform.position, _closedPosition, GateCloseDuration, destroyWhenDone: false, armObstacle: true));
        }

        internal void OpenAndDestroy()
        {
            SetObstacleArmed(false);
            if (_slidingMode)
            {
                Restart(AnimateHalves(closing: false, GateOpenDuration, destroyWhenDone: true));
                return;
            }

            Restart(AnimateRoot(transform.position, _openPosition, GateOpenDuration, destroyWhenDone: true, armObstacle: false));
        }

        private void Restart(IEnumerator routine)
        {
            if (_routine != null)
                StopCoroutine(_routine);

            _routine = StartCoroutine(routine);
        }

        private IEnumerator AnimateHalves(bool closing, float duration, bool destroyWhenDone)
        {
            var from = new Vector3[_halves.Count];
            var to = new Vector3[_halves.Count];
            for (int i = 0; i < _halves.Count; i++)
            {
                SlidingHalf half = _halves[i];
                from[i] = half.Transform != null ? half.Transform.localPosition : Vector3.zero;
                to[i] = closing ? half.ClosedLocalPosition : half.OpenLocalPosition;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float eased = Ease(Mathf.Clamp01(elapsed / duration));
                for (int i = 0; i < _halves.Count; i++)
                {
                    Transform half = _halves[i].Transform;
                    if (half != null)
                        half.localPosition = Vector3.Lerp(from[i], to[i], eased);
                }

                ApplyJambClips();
                yield return null;
            }

            for (int i = 0; i < _halves.Count; i++)
            {
                Transform half = _halves[i].Transform;
                if (half != null)
                    half.localPosition = to[i];
            }

            ApplyJambClips();
            if (closing)
                SetObstacleArmed(true);
            else
                SetGateVisible(false);

            if (destroyWhenDone)
                Destroy(gameObject);
        }

        private IEnumerator AnimateRoot(Vector3 from, Vector3 to, float duration, bool destroyWhenDone, bool armObstacle)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                transform.position = Vector3.Lerp(from, to, Ease(Mathf.Clamp01(elapsed / duration)));
                yield return null;
            }

            transform.position = to;
            if (armObstacle)
                SetObstacleArmed(true);

            if (destroyWhenDone)
                Destroy(gameObject);
        }

        private static float Ease(float t)
        {
            return 1f - Mathf.Pow(1f - t, 3f);
        }

        private void SetGateVisible(bool visible)
        {
            foreach (SlidingHalf half in _halves)
            {
                if (half.Transform == null)
                    continue;

                foreach (Renderer renderer in half.Transform.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer != null)
                        renderer.enabled = visible;
                }

                foreach (Collider collider in half.Transform.GetComponentsInChildren<Collider>(true))
                {
                    if (collider != null)
                        collider.enabled = visible;
                }
            }
        }

        /// <summary>
        /// Carving is only switched on once the gate has stopped moving, so the navmesh is never
        /// re-cut against a travelling obstacle.
        /// </summary>
        private void SetObstacleArmed(bool armed)
        {
            if (_obstacle == null)
                return;

            _obstacle.enabled = armed;
        }
    }
}
