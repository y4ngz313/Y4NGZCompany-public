using System;
using UnityEngine;

using Y4NGZCompany.Contracts.ContainmentBreach;
namespace Y4NGZCompany.Facility.Lockdown
{
    internal sealed partial class LockdownGates
    {
        private enum GateDoorClass
        {
            MainEntrance,
            FireExit
        }

        private readonly struct EntranceDoorRendererMatch
        {
            internal EntranceDoorRendererMatch(Renderer renderer, Bounds bounds, float score)
            {
                Renderer = renderer;
                Bounds = bounds;
                Score = score;
            }

            internal Renderer Renderer { get; }
            internal Bounds Bounds { get; }
            internal float Score { get; }
        }


        private struct GateAnchor
        {
            internal readonly Vector3 ClosedPosition;
            internal readonly Quaternion Rotation;
            internal readonly float Width;
            internal readonly float Height;
            internal readonly GateDoorClass DoorClass;
            internal readonly bool OpeningMeasured;
            internal readonly int EntranceId;
            internal readonly string EndpointSide;
            internal readonly string MeasurementProvenance;

            internal GateAnchor(
                Vector3 closedPosition,
                Quaternion rotation,
                float width,
                float height,
                GateDoorClass doorClass,
                bool openingMeasured,
                int entranceId = -1,
                string endpointSide = "service",
                string measurementProvenance = "fixed-fire-exit-fallback")
            {
                ClosedPosition = closedPosition;
                Rotation = rotation;
                Width = width;
                Height = height;
                DoorClass = doorClass;
                OpeningMeasured = openingMeasured;
                EntranceId = entranceId;
                EndpointSide = endpointSide ?? "unknown";
                MeasurementProvenance = measurementProvenance ?? "unknown";
            }
        }

        private sealed class EntranceTeleportLeaf : IContainmentEntranceLeaf
        {
            private readonly EntranceTeleport _entrance;

            internal EntranceTeleportLeaf(EntranceTeleport entrance)
            {
                _entrance = entrance;
            }

            public int EntranceId => _entrance.entranceId;

            public string Label =>
                (_entrance.entranceId == ContainmentEntranceLeafLatch.MainEntranceId ? "main entrance" : "fire exit " + _entrance.entranceId)
                + (_entrance.isEntranceToBuilding ? " outside '" : " inside '")
                + _entrance.gameObject.name + "'";

            public bool IsOpen => _entrance.thisEntranceAnimator != null && _entrance.thisEntranceAnimator.GetBool("Open");

            // Local only: without the shut audio vanilla sends no network message.
            public void CloseLocal() => _entrance.FinishOpeningEntrance(playShutAudio: false);
        }

        /// <summary>
        /// A measured frame opening: the span the two sliding halves must fill, and the centre
        /// of that span in world space.
        /// </summary>
        private struct GateOpening
        {
            internal readonly float Width;
            internal readonly float Height;
            internal readonly Vector3 Center;
            internal readonly bool Measured;
            internal readonly string Provenance;
            /// <summary>
            /// How far, along the door's forward axis from <see cref="Center"/>, the door assembly
            /// reaches inside the opening (leaf face, handles, push bars). The gate plate is placed
            /// in front of this so the vanilla door cannot intersect it.
            /// </summary>
            internal readonly float FrontExtent;

            internal GateOpening(float width, float height, Vector3 center, string provenance, float frontExtent)
            {
                Width = width;
                Height = height;
                Center = center;
                Provenance = provenance ?? "unknown";
                Measured = !Provenance.StartsWith("fixed-", StringComparison.Ordinal);
                FrontExtent = frontExtent;
            }
        }

        private struct EntranceInteractionState
        {
            private readonly InteractTrigger _trigger;
            private readonly bool _enabled;
            private readonly bool _interactable;
            private readonly string _hoverTip;
            private readonly string _disabledHoverTip;

            internal EntranceInteractionState(InteractTrigger trigger)
            {
                _trigger = trigger;
                _enabled = trigger != null && trigger.enabled;
                _interactable = trigger != null && trigger.interactable;
                _hoverTip = trigger != null ? trigger.hoverTip : string.Empty;
                _disabledHoverTip = trigger != null ? trigger.disabledHoverTip : string.Empty;
            }

            internal bool Restore()
            {
                if (_trigger == null)
                    return false;

                _trigger.enabled = _enabled;
                _trigger.interactable = _interactable;
                _trigger.hoverTip = _hoverTip;
                _trigger.disabledHoverTip = _disabledHoverTip;
                return true;
            }
        }

        private struct GateVisualFit
        {
            internal readonly Bounds LocalBounds;
            internal readonly Bounds WorldBounds;
            internal readonly string OrientationLabel;
            internal readonly Vector3 VisualScale;
            internal readonly Vector3 VisualLocalPosition;

            internal GateVisualFit(
                Bounds localBounds,
                Bounds worldBounds,
                string orientationLabel,
                Vector3 visualScale,
                Vector3 visualLocalPosition)
            {
                LocalBounds = localBounds;
                WorldBounds = worldBounds;
                OrientationLabel = orientationLabel;
                VisualScale = visualScale;
                VisualLocalPosition = visualLocalPosition;
            }
        }

        private struct GateVisualOrientation
        {
            internal readonly string Label;
            internal readonly Quaternion Rotation;
            internal readonly Bounds Bounds;

            internal GateVisualOrientation(string label, Quaternion rotation)
                : this(label, rotation, default)
            {
            }

            internal GateVisualOrientation(string label, Quaternion rotation, Bounds bounds)
            {
                Label = label;
                Rotation = rotation;
                Bounds = bounds;
            }
        }
    }
}
