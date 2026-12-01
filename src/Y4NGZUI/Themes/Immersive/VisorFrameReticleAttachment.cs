using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The combat reticle on the Immersive frame: the reticle's theme drawer (<see cref="IReticleThemeDrawer"/>), so it
    /// draws none of its own bars and hands each frame here. Its weapon bars, cues, centre mark and hit marker draw in the visor's ink
    /// on <see cref="ImmersiveFrame.Under"/> (<see cref="VisorCrosshairModel.Reticle"/>), centred on the camera picture,
    /// with the reticle's units measured live through the UI camera; a glow and an ink graphic over one set of strokes,
    /// under a group that ignores the HUD root's fade, since the frame carries the reticle's own turret fade. The strokes
    /// are built again only when the frame, the picture or the units changed. The shared <see cref="VisorCrosshairReach"/>
    /// gets the reticle's rest reach and weapon radius (<see cref="VisorCrosshairModel.Rest"/>), worked out again only
    /// when the shapes, the rest radius, the picture or the units changed, and is zeroed when it clears. With the HUD light
    /// the ink takes its stencil-writing material and the drawn marks have one region under the glass
    /// (<see cref="VisorUnderLight"/>). No stock claim: the reticle hides its own bars while it has a drawer, and gets them
    /// back at the dispose.
    /// </summary>
    internal sealed class VisorFrameReticleAttachment : VisorFrameAttachment, IReticleThemeDrawer
    {
        private readonly VisorCrosshairReach _reach;
        private readonly VisorFrameStrokes _strokes = new VisorFrameStrokes();
        private readonly VisorUnderLight _cover;
        private readonly ReticleSegment[] _drawnSegments = new ReticleSegment[ReticleGeometry.PoolSize];
        private readonly ReticleSegment[] _restSegments = new ReticleSegment[ReticleGeometry.PoolSize];
        private CombatReticleHud _hud;
        private Transform _reticle;
        private RectTransform _marks; // null while the objects do not exist
        private VisorFrameInk _glow;
        private VisorFrameInk _ink;
        private Camera _ui;
        private bool _drawn; // the strokes hold the marks of the frame below
        private ReticleFrame _drawnFrame; // its segments are copied into _drawnSegments, never kept
        private VisorPictureView _drawnView;
        private float _drawnUnitX;
        private float _drawnUnitY;
        private bool _boxed; // the drawn marks' ink box below holds
        private float _left, _top, _right, _bottom;
        private bool _rested; // the shared reach holds the rest inputs below
        private ReticleShape _restWeapon; // None without weapon segments
        private ReticleShape _restTarget; // None without cue segments
        private bool _restMark; // the rest reach holds the centre mark
        private float _restRadius;
        private float _restUnitX;
        private float _restUnitY;
        private VisorPictureView _restView;

        internal VisorFrameReticleAttachment(VisorCrosshairReach reach)
            : base("VisorFrameReticle")
        {
            _reach = reach;
            _cover = new VisorUnderLight(this);
        }

        public void DrawReticle(in ReticleFrame frame)
        {
            if (_ink == null)
                return;

            _ui = VisorUnderProjection.UiCamera();
            if (!VisorUnderProjection.View(_ui, out VisorPictureView view) || !ReadUnits(out float unitX, out float unitY))
            {
                ClearReticle();
                return;
            }

            if (!_drawn || !Same(in frame, in view, unitX, unitY))
            {
                Remember(in frame, in view, unitX, unitY);
                VisorCrosshairModel.Reticle(_strokes, in view, unitX, unitY, in frame);
                _boxed = VisorCrosshairModel.InkBox(_strokes, out _left, out _top, out _right, out _bottom);
                _drawn = true;
                _glow.SetVerticesDirty();
                _ink.SetVerticesDirty();
            }

            Rest(in frame, in view, unitX, unitY);
            Light();
        }

        public void ClearReticle()
        {
            _reach.Clear();
            _rested = false;
            _cover.Clear();
            if (!_drawn)
                return;

            _drawn = false;
            _boxed = false;
            _strokes.Clear();
            if (_ink != null)
            {
                _glow.SetVerticesDirty();
                _ink.SetVerticesDirty();
            }
        }

        /// <summary>The light's material on the ink and its region over the drawn marks; without its objects what is left goes.</summary>
        public override void UseLight(VisorHudLight light)
        {
            _cover.Use(light);
            if (!Built || _ink == null)
            {
                Drop();
                return;
            }

            _ink.material = light != null ? light.GraphicMaterial : null;
            Light();
        }

        protected override HudSurfaceAttachment ClaimStock(Transform stockRoot)
        {
            _reticle = stockRoot;
            _hud = stockRoot.GetComponent<CombatReticleHud>();
            if (_hud != null)
                ((IReticleThemeHost)_hud).SetThemeDrawer(this);
            return null;
        }

        protected override void Build(RectTransform root)
        {
            RectTransform under = ImmersiveFrame.Under;
            if (under == null)
                return;

            _marks = HairlineChrome.CreateRect(under, "VisorReticle");
            CanvasGroup group = _marks.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.interactable = false;
            group.blocksRaycasts = false;
            _glow = VisorFrameInk.Create(_marks, "ReticleGlow", _strokes, true);
            _ink = VisorFrameInk.Create(_marks, "ReticleInk", _strokes, false);
            _drawn = false;
        }

        // The reticle draws its own bars again from its next frame; a reticle destroyed with its canvas has nothing to take back.
        protected override void ReleaseOtherStock()
        {
            CombatReticleHud hud = _hud;
            _hud = null;
            _reticle = null;
            if (hud != null)
                ((IReticleThemeHost)hud).SetThemeDrawer(null);
            Drop();
        }

        // Frame px per reticle unit across and down: the reticle root's origin and its unit points through the UI camera onto Under.
        private bool ReadUnits(out float unitX, out float unitY)
        {
            unitX = unitY = 0f;
            RectTransform under = ImmersiveFrame.Under;
            Transform reticle = _reticle;
            if (reticle == null
                || !VisorUnderProjection.Point(under, _ui, reticle.TransformPoint(Vector3.zero), out _, out float x0, out float y0)
                || !VisorUnderProjection.Point(under, _ui, reticle.TransformPoint(Vector3.right), out _, out float x1, out float y1)
                || !VisorUnderProjection.Point(under, _ui, reticle.TransformPoint(Vector3.up), out _, out float x2, out float y2))
                return false;

            unitX = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            unitY = (float)Math.Sqrt((x2 - x0) * (x2 - x0) + (y2 - y0) * (y2 - y0));
            return unitX > 0f && unitY > 0f;
        }

        private bool Same(in ReticleFrame frame, in VisorPictureView view, float unitX, float unitY)
        {
            ref readonly ReticleFrame d = ref _drawnFrame;
            if (frame.WeaponCount != d.WeaponCount || frame.TargetCount != d.TargetCount || frame.MarkCount != d.MarkCount
                || frame.WeaponShare != d.WeaponShare
                || frame.TargetShare != d.TargetShare || frame.TargetDisabled != d.TargetDisabled || frame.WeaponRadius != d.WeaponRadius
                || frame.HitStrength != d.HitStrength || frame.HitScale != d.HitScale || frame.Fade != d.Fade
                || unitX != _drawnUnitX || unitY != _drawnUnitY || !Same(in view, in _drawnView))
                return false;

            int count = SegmentCount(in frame);
            for (int i = 0; i < count; i++)
            {
                ReticleSegment a = frame.Segments[i];
                ReticleSegment b = _drawnSegments[i];
                if (a.X != b.X || a.Y != b.Y || a.Width != b.Width || a.Height != b.Height
                    || a.RotationDegrees != b.RotationDegrees || a.Opacity != b.Opacity)
                    return false;
            }

            return true;
        }

        private void Remember(in ReticleFrame frame, in VisorPictureView view, float unitX, float unitY)
        {
            _drawnFrame = new ReticleFrame(null, frame.WeaponShape, frame.WeaponCount, frame.TargetShape, frame.TargetCount,
                frame.WeaponShare, frame.TargetShare, frame.WeaponRadius, frame.RestRadius, frame.HitStrength, frame.HitScale,
                frame.Fade, frame.MarkCount);
            _drawnView = view;
            _drawnUnitX = unitX;
            _drawnUnitY = unitY;
            int count = SegmentCount(in frame);
            for (int i = 0; i < count; i++)
                _drawnSegments[i] = frame.Segments[i];
        }

        // The rest reach and weapon radius on the shared reach, worked out again only when a rest input changed.
        private void Rest(in ReticleFrame frame, in VisorPictureView view, float unitX, float unitY)
        {
            ReticleShape weapon = frame.WeaponCount > 0 ? frame.WeaponShape : ReticleShape.None;
            ReticleShape target = frame.TargetCount > 0 ? frame.TargetShape : ReticleShape.None;
            bool mark = frame.MarkCount > 0;
            if (_rested && weapon == _restWeapon && target == _restTarget && mark == _restMark && frame.RestRadius == _restRadius
                && unitX == _restUnitX && unitY == _restUnitY && Same(in view, in _restView))
                return;

            _rested = true;
            _restWeapon = weapon;
            _restTarget = target;
            _restMark = mark;
            _restRadius = frame.RestRadius;
            _restUnitX = unitX;
            _restUnitY = unitY;
            _restView = view;
            VisorCrosshairModel.Rest(in view, unitX, unitY, in frame, _restSegments, out float reach, out float weaponRadius);
            _reach.Reach = reach;
            _reach.WeaponRadius = weaponRadius;
        }

        private static bool Same(in VisorPictureView a, in VisorPictureView b) =>
            a.CentreX == b.CentreX && a.CentreY == b.CentreY && a.GainX == b.GainX && a.GainY == b.GainY;

        // The segments a frame draws, as many as both buffers hold.
        private int SegmentCount(in ReticleFrame frame) => frame.Segments == null ? 0
            : Math.Max(0, Math.Min(frame.WeaponCount + frame.TargetCount + frame.MarkCount, Math.Min(frame.Segments.Length, _drawnSegments.Length)));

        // The drawn marks' region, laid again only once their box leaves it; none while nothing is drawn or the turret fade is 0.
        private void Light()
        {
            if (_drawn && _boxed && _drawnFrame.Fade > 0f)
                _cover.Cover(_ui, _left, _top, _right, _bottom);
            else
                _cover.Clear();
        }

        // At a dispose, a hand-back or a layer's loss: the marks cleared and their objects destroyed now, unless Unity already did.
        private void Drop()
        {
            ClearReticle();
            if (_marks != null)
                UnityEngine.Object.DestroyImmediate(_marks.gameObject);
            _marks = null;
            _glow = null;
            _ink = null;
        }
    }
}
