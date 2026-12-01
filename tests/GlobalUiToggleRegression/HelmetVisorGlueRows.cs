using System;
using UnityEngine;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// When the helmet rig writes the visor (<see cref="HelmetVisorGlue"/>) and the pose it writes. Vanilla snaps the visor
    /// onto its target point (a child of the camera); a camera mod that turns the camera after that moves the point and not
    /// the visor. The rig writes when the visor is on its point (within 1 mm) or exactly where vanilla put it on its point
    /// this frame (a re-snapped visor passes the first, a turned camera the second); a visor anywhere else is left alone,
    /// as is one off its point whose note is missing, of another frame or taken off the point; a frame nothing turns the
    /// camera in is the write of old, exactly; and the helmet the Immersive frame measures from the written pose is the
    /// same with the mod as without it.
    /// </summary>
    internal static class HelmetVisorGlueRows
    {
        private const int Frame = 100;
        private const float OneMillimetre = 0.001f;
        private const float PlaceMeters = 1e-5f; // the written pose in the camera's space against the no-mod frame's: float noise at 2 m is ~1e-6
        private const float PlaceQuaternion = 1e-5f; // the same, per quaternion component
        private const float MeasureMeters = 1e-5f; // the glass's shift and the marks' places, with and without the mod
        private const float SkippedShiftMeters = 0.005f; // the skipped write's shift misses the written one by more than this
        private const float MarkDepth = 0.3f; // metres ahead of the camera a glass mark sits at

        // The camera at rest: its pitch, yaw and roll (degrees, Unity's Euler order).
        private const float BasePitch = 12f;
        private const float BaseYaw = 35f;
        private const float BaseRoll = 2f;
        // The rig's offsets for the write: degrees.
        private const float RigYaw = 0.3f;
        private const float RigPitch = -0.2f;
        private const float RigRoll = 0.05f;

        private static readonly Vector3 Eye = new Vector3(1f, 1.6f, 2f);
        private static readonly Vector3 PointOffset = new Vector3(0.0112f, -0.0538f, -0.0594f); // vanilla's, world scale, in camera space
        private static readonly Quaternion PointTilt = Quaternion.Euler(10f, 0f, 0f); // the target point's rest rotation in camera space

        internal static void Run(Action<bool, string> assert)
        {
            ALeanedCameraStillTakesTheWrite(assert);
            AVisorResnappedOntoItsPointTakesTheWrite(assert);
            AMovedVisorIsLeftAlone(assert);
            NoNoteNoWrite(assert);
            AStaleNoteDoesNotCount(assert);
            AFrameNothingTurnedIsTodaysWrite(assert);
            TheHelmetMeasuresTheSameWithTheMod(assert);
            TheGlueAllocatesNothing(assert);
        }

        // ---------------------------------------------------------------- HVG-LEAN

        private static void ALeanedCameraStillTakesTheWrite(Action<bool, string> assert)
        {
            Quaternion look0 = Look(0f, 0f, 0f);
            Vector3 point0 = PointOf(look0);
            Quaternion pointRotation0 = PointRotationOf(look0);
            HelmetVisorGlue.Place(Eye, look0, RigYaw, RigPitch, RigRoll, point0, pointRotation0, out Vector3 position0, out Quaternion rotation0);
            Vector3 inCamera0 = Quaternion.Inverse(look0) * (position0 - Eye);
            Quaternion rotationInCamera0 = Quaternion.Inverse(look0) * rotation0;

            foreach ((string name, float lean, float bank, float sway) in Turns())
            {
                Quaternion look1 = Look(lean, sway, bank);
                Vector3 point1 = PointOf(look1);
                Quaternion pointRotation1 = PointRotationOf(look1);
                var snap = default(VisorSnap);
                HelmetVisorGlue.Note(ref snap, Frame, point0, point0);

                float gap = (point0 - point1).magnitude;
                bool oldCheckRefused = !HelmetVisorGlue.Glued(point0, point1);
                bool writes = HelmetVisorGlue.Writes(snap, Frame, point0, point1);
                HelmetVisorGlue.Place(Eye, look1, 0f, 0f, 0f, point1, pointRotation1, out Vector3 restPosition, out Quaternion restRotation);
                bool exact = restPosition.Equals(point1) && restRotation.Equals(pointRotation1);
                HelmetVisorGlue.Place(Eye, look1, RigYaw, RigPitch, RigRoll, point1, pointRotation1, out Vector3 position1, out Quaternion rotation1);
                float positionMiss = Apart(Quaternion.Inverse(look1) * (position1 - Eye), inCamera0);
                float rotationMiss = Apart(Quaternion.Inverse(look1) * rotation1, rotationInCamera0);

                assert(oldCheckRefused && writes && exact && positionMiss <= PlaceMeters && rotationMiss <= PlaceQuaternion,
                    $"HVG-LEAN: {name}: the visor vanilla left on the unturned camera's point sits {gap * 1000f:F2} mm off the turned camera's point (the old 1 mm check refuses: {oldCheckRefused}), "
                    + $"so the frame must still write ({writes}); with no offsets the write must be exactly the point and its rotation (got position {restPosition.ToString("F6")} for {point1.ToString("F6")}, exact {exact}); "
                    + $"with the offsets it must be the no-mod frame's in the camera's space within {PlaceMeters:E0} m and {PlaceQuaternion:E0} (got {positionMiss:E2} m, {rotationMiss:E2}).");
            }
        }

        // ---------------------------------------------------------------- HVG-RESNAP

        private static void AVisorResnappedOntoItsPointTakesTheWrite(Action<bool, string> assert)
        {
            Quaternion look0 = Look(0f, 0f, 0f);
            Vector3 point0 = PointOf(look0);
            foreach ((string name, float lean, float bank, float sway) in Turns())
            {
                Vector3 point1 = PointOf(Look(lean, sway, bank));
                var snap = default(VisorSnap);
                HelmetVisorGlue.Note(ref snap, Frame, point0, point0);
                bool withNote = HelmetVisorGlue.Writes(snap, Frame, point1, point1);
                bool withoutNote = HelmetVisorGlue.Writes(default, Frame, point1, point1);
                assert(withNote && withoutNote,
                    $"HVG-RESNAP: {name}: a mod that snapped the visor onto the turned camera's point must be written, with vanilla's note and without one (got {withNote} and {withoutNote}).");
            }
        }

        // ---------------------------------------------------------------- HVG-MOVED

        private static void AMovedVisorIsLeftAlone(Action<bool, string> assert)
        {
            Quaternion look0 = Look(0f, 0f, 0f);
            Vector3 point0 = PointOf(look0);
            Vector3[] directions = { Vector3.forward, Vector3.right, Vector3.up };
            foreach (float millimetres in new[] { 2f, 5f })
            {
                foreach (Vector3 direction in directions)
                {
                    Vector3 visor = point0 + look0 * (direction * (millimetres * OneMillimetre));
                    var snap = default(VisorSnap);
                    HelmetVisorGlue.Note(ref snap, Frame, point0, point0);
                    foreach ((string name, float lean, float bank, float sway) in new[] { ("an unturned camera", 0f, 0f, 0f), ("lean 4.9", 4.9f, 0f, 0f), ("lean 4.9, bank 3.9, sway 1", 4.9f, 3.9f, 1f) })
                    {
                        Vector3 point = PointOf(Look(lean, sway, bank));
                        bool offPoint = !HelmetVisorGlue.Glued(visor, point);
                        bool writes = HelmetVisorGlue.Writes(snap, Frame, visor, point);
                        assert(offPoint && !writes,
                            $"HVG-MOVED: a visor another writer moved {millimetres} mm along {direction.ToString("F0")} after vanilla's snap, under {name}, is off its point ({offPoint}, {(visor - point).magnitude * 1000f:F2} mm) and must never be written (got writes {writes}).");
                    }
                }
            }

            foreach (float millimetres in new[] { 0.5f, 0.01f })
            {
                foreach (Vector3 direction in directions)
                {
                    Vector3 visor = point0 + look0 * (direction * (millimetres * OneMillimetre));
                    Vector3 point = PointOf(Look(4.9f, 0f, 0f));
                    var snap = default(VisorSnap);
                    HelmetVisorGlue.Note(ref snap, Frame, point0, point0);
                    bool offPoint = !HelmetVisorGlue.Glued(visor, point);
                    bool moved = !visor.Equals(point0);
                    bool writes = HelmetVisorGlue.Writes(snap, Frame, visor, point);
                    assert(snap.Placed && offPoint && moved && !writes,
                        $"HVG-MOVED: a visor another writer nudged {millimetres} mm along {direction.ToString("F0")} after vanilla's snap, under lean 4.9, is off its turned point ({offPoint}, {(visor - point).magnitude * 1000f:F2} mm), no longer exactly where vanilla put it ({moved}) and must never be written (got writes {writes}).");
                }
            }
        }

        // ---------------------------------------------------------------- HVG-NEVER

        private static void NoNoteNoWrite(Action<bool, string> assert)
        {
            Quaternion look0 = Look(0f, 0f, 0f);
            Vector3 point0 = PointOf(look0);
            Vector3 off = point0 + look0 * (Vector3.forward * (5f * OneMillimetre));
            Vector3 point1 = PointOf(Look(4.9f, 0f, 3.9f));

            var other = default(VisorSnap);
            HelmetVisorGlue.Note(ref other, Frame - 1, off, off);
            var offNote = default(VisorSnap);
            HelmetVisorGlue.Note(ref offNote, Frame, off, point0);

            bool noneNow = HelmetVisorGlue.Writes(default, Frame, off, point0);
            bool noneAtZero = HelmetVisorGlue.Writes(default, 0, off, point0);
            bool otherFrame = HelmetVisorGlue.Writes(other, Frame, off, point0);
            bool offAtNote = HelmetVisorGlue.Writes(offNote, Frame, off, point0);
            bool offAtNoteTurned = HelmetVisorGlue.Writes(offNote, Frame, off, point1);
            assert(!noneNow && !noneAtZero && !otherFrame && !offAtNote && !offAtNoteTurned && !offNote.Placed,
                "HVG-NEVER: a visor 5 mm off its point must never be written without vanilla's note of this frame having it on its point: "
                + $"with no note (got writes {noneNow}, and at frame 0 {noneAtZero}), with another frame's note ({otherFrame}), with a note taken with the visor already 5 mm off its point "
                + $"({offAtNote} with the camera unturned, {offAtNoteTurned} turned; the note's Placed {offNote.Placed}, expected false).");
        }

        // ---------------------------------------------------------------- HVG-STALE

        private static void AStaleNoteDoesNotCount(Action<bool, string> assert)
        {
            Vector3 point0 = PointOf(Look(0f, 0f, 0f));
            Vector3 point1 = PointOf(Look(4.9f, 0f, 3.9f));
            var snap = default(VisorSnap);
            HelmetVisorGlue.Note(ref snap, Frame - 1, point0, point0);
            bool stale = HelmetVisorGlue.Writes(snap, Frame, point0, point1);
            bool sameFrame = HelmetVisorGlue.Writes(snap, Frame - 1, point0, point1);
            assert(!stale && sameFrame,
                $"HVG-STALE: a note from the previous frame must not let a turned camera's frame write (got {stale}), while the same note in its own frame does (got {sameFrame}).");
        }

        // ---------------------------------------------------------------- HVG-TODAY

        private static void AFrameNothingTurnedIsTodaysWrite(Action<bool, string> assert)
        {
            const int fps = 60;
            const int frames = 7 * fps;
            var state = default(HelmetMotionState);
            bool landed = false;
            int notWritten = -1;
            int notToday = -1;
            int notExact = -1;
            int turned = 0;
            for (int k = 0; k < frames; k++)
            {
                double t = k / (double)fps;
                if (!landed && t >= 2.0)
                {
                    landed = true;
                    HelmetMotionModel.Land(ref state, 13f);
                }

                double yaw = 120.0 * (Math.Min(Math.Max(t, 5.0), 6.0) - 5.0) + 450.0 * (Math.Min(Math.Max(t, 6.0), 6.2) - 6.0);
                float pitch = 8f * (float)Math.Sin(t * 1.3);
                var input = new HelmetMotionInput
                {
                    YawDegrees = (float)yaw,
                    PitchDegrees = pitch,
                    Dt = 1f / fps,
                    FovDegrees = 66f,
                    Aspect = 16f / 9f,
                    Sway = 1f,
                    GroundSpeed = t < 1.0 ? 0f : t < 3.0 ? 4.6f : t < 5.0 ? 10.35f : 0f,
                    Grounded = true,
                };
                HelmetMotionModel.Step(ref state, input, out HelmetMotionPose pose);

                Quaternion look = Look(pitch, (float)yaw, 0f);
                Vector3 point = PointOf(look);
                Quaternion pointRotation = PointRotationOf(look);
                var snap = default(VisorSnap);
                HelmetVisorGlue.Note(ref snap, k + 1, point, point);
                bool writes = HelmetVisorGlue.Writes(snap, k + 1, point, point);
                if (!writes && notWritten < 0)
                    notWritten = k;
                if (writes != HelmetVisorGlue.Glued(point, point) && notToday < 0)
                    notToday = k;

                HelmetVisorGlue.Place(Eye, look, pose.YawDegrees, pose.PitchDegrees, pose.RollDegrees, point, pointRotation, out Vector3 position, out Quaternion rotation);
                (Vector3 todayPosition, Quaternion todayRotation) = TodayWrite(Eye, look, pose.YawDegrees, pose.PitchDegrees, pose.RollDegrees, point, pointRotation);
                if (!(position.Equals(todayPosition) && rotation.Equals(todayRotation)) && notExact < 0)
                    notExact = k;
                if (pose.YawDegrees != 0f || pose.PitchDegrees != 0f || pose.RollDegrees != 0f)
                    turned++;
            }

            assert(notWritten < 0 && notToday < 0 && notExact < 0 && turned > frames / 2,
                $"HVG-TODAY: over {frames} frames at {fps} fps (stand, walk with a landing, sprint, a turn, a flick) with vanilla's snap and nothing turning the camera after it, every frame must write (first frame that did not: {notWritten}), "
                + $"as today's check does (first frame that differs from it: {notToday}), and Place must equal today's formula exactly (first frame that differs: {notExact}; -1 is none), with the helmet turned in more than half of them (got {turned}).");
        }

        // The visor pose the rig wrote before the glue: exactly the target pose with no turn, else the target pose turned about the eye.
        private static (Vector3 Position, Quaternion Rotation) TodayWrite(Vector3 eye, Quaternion look, float yawDegrees, float pitchDegrees,
            float rollDegrees, Vector3 targetPosition, Quaternion targetRotation)
        {
            if (yawDegrees == 0f && pitchDegrees == 0f && rollDegrees == 0f)
                return (targetPosition, targetRotation);

            Quaternion turn = look * Quaternion.Euler(-pitchDegrees, yawDegrees, rollDegrees) * Quaternion.Inverse(look);
            return (eye + turn * (targetPosition - eye), turn * targetRotation);
        }

        // ---------------------------------------------------------------- HVG-MEASURE

        private static void TheHelmetMeasuresTheSameWithTheMod(Action<bool, string> assert)
        {
            Quaternion look0 = Look(0f, 0f, 0f);
            Vector3 point0 = PointOf(look0);
            Quaternion pointRotation0 = PointRotationOf(look0);
            HelmetVisorGlue.Place(Eye, look0, RigYaw, RigPitch, RigRoll, point0, pointRotation0, out Vector3 written0, out Quaternion writtenRotation0);
            VisorGlassMotion.Compute(Eye, look0, point0, pointRotation0, written0, writtenRotation0, Vector3.one,
                out Quaternion turn0, out Vector3 shift0, out _, out _);

            Quaternion look1 = Look(4.9f, 0f, 3.9f);
            Vector3 point1 = PointOf(look1);
            Quaternion pointRotation1 = PointRotationOf(look1);
            var snap = default(VisorSnap);
            HelmetVisorGlue.Note(ref snap, Frame, point0, point0);
            bool writes = HelmetVisorGlue.Writes(snap, Frame, point0, point1);
            HelmetVisorGlue.Place(Eye, look1, RigYaw, RigPitch, RigRoll, point1, pointRotation1, out Vector3 written1, out Quaternion writtenRotation1);
            VisorGlassMotion.Compute(Eye, look1, point1, pointRotation1, written1, writtenRotation1, Vector3.one,
                out Quaternion turn1, out Vector3 shift1, out _, out _);
            float turnMiss = Apart(turn1, turn0);
            float shiftMiss = Apart(shift1, shift0);

            // What Camera Overhaul's StickVisor leaves when the write is skipped: the visor where vanilla put it, turned with the camera.
            VisorGlassMotion.Compute(Eye, look1, point1, pointRotation1, point0, pointRotation1, Vector3.one,
                out _, out Vector3 skippedShift, out _, out _);
            float skippedMiss = Apart(skippedShift, shift0);

            assert(writes && turnMiss <= MeasureMeters && shiftMiss <= MeasureMeters && skippedMiss > SkippedShiftMeters,
                $"HVG-MEASURE: with the camera turned (lean 4.9, bank 3.9) after vanilla's snap, the rig's write must give the Immersive frame the same turn and shift as the no-mod frame within {MeasureMeters:E0} "
                + $"(got writes {writes}, turn {turnMiss:E2}, shift {shiftMiss:E2} m), while the skipped write's shift must miss it by more than {SkippedShiftMeters * 1000f:F0} mm (got {skippedMiss * 1000f:F2} mm).");

            foreach (Vector3 direction in new[] { new Vector3(0.3f, 0.2f, 1f), new Vector3(-0.3f, -0.2f, 1f) })
            {
                Vector3 mark0 = MarkInCamera(direction, look0, point0, pointRotation0, written0, writtenRotation0);
                Vector3 mark1 = MarkInCamera(direction, look1, point1, pointRotation1, written1, writtenRotation1);
                Vector3 skipped = MarkInCamera(direction, look1, point1, pointRotation1, point0, pointRotation1);
                float markMiss = Apart(mark1, mark0);
                float skippedMark = Apart(skipped, mark0);
                assert(markMiss <= MeasureMeters && skippedMark > SkippedShiftMeters,
                    $"HVG-MEASURE: the glass mark at direction {direction.ToString("F1")} must land on the same camera-space point with the mod as without it within {MeasureMeters:E0} m (got {markMiss:E2} m, "
                    + $"{mark1.ToString("F6")} against {mark0.ToString("F6")}), and miss it by more than {SkippedShiftMeters * 1000f:F0} mm when the write is skipped (got {skippedMark * 1000f:F2} mm).");
            }
        }

        // A camera-space point GlassDepth ahead along dir, taken into the rest pose and carried out by the live pose
        // (HelmetRig.MeasurePieces), back into camera space.
        private static Vector3 MarkInCamera(Vector3 direction, Quaternion look, Vector3 restPosition, Quaternion restRotation,
            Vector3 livePosition, Quaternion liveRotation)
        {
            Vector3 point = Eye + look * (direction * MarkDepth);
            Vector3 moved = livePosition + liveRotation * (Quaternion.Inverse(restRotation) * (point - restPosition));
            return Quaternion.Inverse(look) * (moved - Eye);
        }

        // ---------------------------------------------------------------- HVG-ALLOC

        private static void TheGlueAllocatesNothing(Action<bool, string> assert)
        {
            Quaternion look = Look(4.9f, 0f, 3.9f);
            var snap = default(VisorSnap);
            int writes = 0;
            long before = 0;
            for (int i = 0; i < 1100; i++)
            {
                if (i == 100)
                {
                    before = GC.GetAllocatedBytesForCurrentThread();
                    writes = 0;
                }

                float step = i * 1e-4f;
                Vector3 visor = new Vector3(1f + step, 1.6f, 2f);
                Vector3 point = visor + new Vector3(0f, 0.003f, 0f);
                HelmetVisorGlue.Note(ref snap, i, visor, visor);
                if (HelmetVisorGlue.Writes(snap, i, visor, point))
                    writes++;
                HelmetVisorGlue.Place(Eye, look, RigYaw + step, RigPitch, RigRoll, point, look, out Vector3 position, out Quaternion rotation);
                if (float.IsNaN(position.x + rotation.w))
                    writes = -1;
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(bytes == 0 && writes == 1000,
                $"HVG-ALLOC: 1000 frames of Note, Writes and Place must allocate 0 bytes and write every frame (got {bytes} bytes, {writes} writes).");
        }

        // ---------------------------------------------------------------- shared

        private static (string Name, float Lean, float Bank, float Sway)[] Turns() => new[]
        {
            ("lean 4.9", 4.9f, 0f, 0f),
            ("lean 1", 1f, 0f, 0f),
            ("lean 4.9, bank 3.9, sway 1", 4.9f, 3.9f, 1f),
        };

        // The camera at the base pose turned by a mod: pitch, yaw and roll added.
        private static Quaternion Look(float pitch, float yaw, float roll) => Quaternion.Euler(BasePitch + pitch, BaseYaw + yaw, BaseRoll + roll);

        private static Vector3 PointOf(Quaternion look) => Eye + look * PointOffset;

        private static Quaternion PointRotationOf(Quaternion look) => look * PointTilt;

        private static float Apart(Vector3 a, Vector3 b) => (a - b).magnitude;

        // The largest component miss between two rotations, the second taken to the first's side.
        private static float Apart(Quaternion a, Quaternion b)
        {
            float side = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f ? -1f : 1f;
            return Math.Max(Math.Max(Math.Abs(a.x - side * b.x), Math.Abs(a.y - side * b.y)),
                Math.Max(Math.Abs(a.z - side * b.z), Math.Abs(a.w - side * b.w)));
        }
    }
}
