using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>An object the light keeps a region for: a member, or one of a member's own parts, or a node under the glass.</summary>
    internal interface IVisorHudLightOwner
    {
        /// <summary>
        /// The alpha 0..1 the owner's lit ink is displayed at right now (its own group's, whatever source fade, turn-on, idle
        /// fade and flicker wrote there); 0 once its objects are gone. The owner's region takes it.
        /// </summary>
        float LightAlpha { get; }
    }

    /// <summary>A surface the frame's light treats.</summary>
    internal interface IVisorHudLightMember : IVisorHudLightOwner
    {
        /// <summary>
        /// The light came (<paramref name="light"/>) or went (null). With a light the member's strokes, icons and texts
        /// draw with <see cref="VisorHudLight.GraphicMaterial"/> and <see cref="VisorHudLight.TextMaterial"/> and it gives
        /// the light its rectangle (<see cref="VisorHudLight.Cover"/>); without one they take the stock UI and font
        /// materials. Called only while the member's objects exist, or after they were destroyed with the layer.
        /// </summary>
        void UseLight(VisorHudLight light);
    }

    /// <summary>
    /// The frame's projected-light treatment, one for every surface on the glass: it exists only while a surface draws on
    /// <see cref="ImmersiveFrame.Plane"/> and <c>Immersive Light</c> is above 0 (<see cref="VisorHudLightPlan.Exists"/>),
    /// and is destroyed with its materials when either ends.
    ///
    /// <para><b>Pixels.</b> The members' strokes, icons and texts carry a material that sets one stencil bit wherever they
    /// draw (alpha-clipped, so only inked pixels). One overlay mesh a member, drawn after them as the plane's last child,
    /// tests that bit and clears it: it darkens each lit pixel by the scan lines, the shimmer and the breathing, and
    /// brightens it by a running pulse and the rolling band, in one blend (<see cref="VisorHudLightPlan.Overlay"/>). A pixel two overlays cover is treated by
    /// the first only. The scan, drawn on <see cref="ImmersiveFrame.Under"/> before the plane, sets the same bit; its
    /// overlay is the last one. Nothing outside the strokes is touched; halos, stroke edges and dark fills draw with the
    /// stock material, unlit. The overlays sit in their own nested canvas (no override sorting, so it still draws in
    /// hierarchy order, after the members, into the same stencil): their rebuilds and the scan lines' drift re-batch only
    /// it, not the canvas the members share. Each overlay draws at its owner's displayed alpha
    /// (<see cref="IVisorHudLightOwner.LightAlpha"/>: the source fade, turn-on, idle fade and flicker its group carries), so a
    /// faded surface is lit as faintly as it is drawn.</para>
    ///
    /// <para><b>Time.</b> Unscaled. The scan lines sit in a child moved down by <see cref="VisorHudLightModel.ScanPhase"/>,
    /// held to a quarter px (<see cref="VisorHudLightSlots.DriftShift"/>) so the drift re-batches the canvas about ten times
    /// a second rather than every frame (an owner's alpha change, as each frame of a flicker, re-batches it too), and they
    /// drift without a mesh build. The members' meshes rebuild at most 15 times a second for the shimmer and the
    /// breathing (each surface breathes a little out of step, by its slot), every frame while a pulse runs or the rolling
    /// band is over the region's true vertical span (<see cref="VisorHudLightModel.BandOver"/>), and once after each
    /// (<see cref="VisorHudLightSlots.Rebuilds"/>); the band's centre is read once a frame in <see cref="Tick"/>. A region
    /// under the glass does not breathe, pulse or take the band; it
    /// rebuilds its shimmer every quarter second, at most two regions a frame, and a region whose bounds changed rebuilds at once. A
    /// change of the strength reaches the light through <see cref="Follow"/>, which the members call once a frame and the
    /// light's own LateUpdate calls too.</para>
    /// </summary>
    internal sealed class VisorHudLight : MonoBehaviour
    {
        private const int StencilBit = 128;
        private const float ShimmerSeconds = 1f / 15f;

        private static readonly List<IVisorHudLightMember> Members = new List<IVisorHudLightMember>(2);
        private static VisorHudLight _current;
        private static int _seenVersion;

        private readonly List<VisorHudLightRegion> _regions = new List<VisorHudLightRegion>(2); // slot i's region object
        private readonly VisorHudLightSlots _slots = new VisorHudLightSlots();
        private readonly List<Material> _textSources = new List<Material>(2);
        private readonly List<Material> _textMaterials = new List<Material>(2);
        private RectTransform _drift;
        private Material _graphic;
        private Material _overlay;
        private float _nextShimmer;
        private float _placedShift = float.NaN;

        /// <summary>The stencil-writing material for the members' graphics (UI/Default, alpha-clipped).</summary>
        internal Material GraphicMaterial => _graphic;

        internal float Strength { get; private set; }

        /// <summary>Unscaled seconds at the last tick.</summary>
        internal float Now { get; private set; }

        /// <summary>The scan lines' drift at the last tick, frame px down.</summary>
        internal float Shift { get; private set; }

        /// <summary>The rolling band's centre at the last tick (<see cref="VisorHudLightModel.BandCentre"/>), a share of the frame's height from its top; NaN while none crosses.</summary>
        internal float BandCentre { get; private set; }

        /// <summary>Adds <paramref name="member"/>, its objects just built; it gets the light when there is one.</summary>
        internal static void Join(IVisorHudLightMember member)
        {
            if (member == null || Members.Contains(member))
                return;
            Members.Add(member);
            Sync(member);
        }

        /// <summary>Removes <paramref name="member"/>, its objects about to go; the last one out destroys the light.</summary>
        internal static void Leave(IVisorHudLightMember member)
        {
            if (!Members.Remove(member))
                return;
            if (_current != null)
                _current.Uncover(member);
            if (Members.Count == 0)
                Drop();
        }

        /// <summary>Takes up a changed <c>Immersive Light</c>: builds, retunes or destroys the light. One int compare otherwise.</summary>
        internal static void Follow()
        {
            if (Members.Count > 0 && ImmersiveFrameSettings.LightVersion != _seenVersion)
                Sync(null);
        }

        /// <summary>The stencil-writing copy of a font's material, made once per material while the light exists.</summary>
        internal Material TextMaterial(Material source)
        {
            if (source == null)
                return null;
            int index = _textSources.IndexOf(source);
            if (index >= 0)
                return _textMaterials[index];

            Material material = Writer(new Material(source) { name = "VisorHudLight Text" });
            _textSources.Add(source);
            _textMaterials.Add(material);
            return material;
        }

        /// <summary>
        /// The frame px rectangle <paramref name="owner"/>'s strokes lie in; the overlay covers it. Bounds the owner's region
        /// already holds cost nothing; new ones rebuild that region alone. A region for graphics <paramref name="under"/> the
        /// glass (<see cref="ImmersiveFrame.Under"/>) draws after every other region and never pulses; it shimmers on its own
        /// clock a few regions a frame (<see cref="VisorHudLightSlots.TakeShimmerDue"/>). An owner is any object, a member
        /// or one of a member's own parts; the region stands where the owner's pull (<see cref="ImmersiveFrame.Fit"/>) moved
        /// its strokes. Its scan lines take <see cref="VisorHudScanLook.Default"/>.
        /// </summary>
        internal void Cover(object owner, float left, float top, float right, float bottom, bool under = false) =>
            Cover(owner, left, top, right, bottom, VisorHudScanLook.Default, under);

        /// <summary>
        /// <see cref="Cover(object, float, float, float, float, bool)"/> with the region's scan lines in
        /// <paramref name="look"/> (the top line's members pass <see cref="VisorHudScanLook.TopLine"/>); a changed look
        /// rebuilds the region as changed bounds do.
        /// </summary>
        internal void Cover(object owner, float left, float top, float right, float bottom, VisorHudScanLook look, bool under = false)
        {
            int index = _slots.Cover(owner, left, top, right, bottom, under, Time.unscaledTime, out VisorHudLightCover outcome);
            if (outcome == VisorHudLightCover.Unchanged)
            {
                _regions[index].UseLook(look);
                return;
            }

            VisorHudLightRegion region;
            if (outcome == VisorHudLightCover.Moved)
            {
                region = _regions[index];
                if (region.Under != under)
                    Order(region, under);
            }
            else
            {
                region = Seat(index, under);
            }

            region.SetBounds(left, top, right, bottom, look);
            region.Ride(ImmersiveFrame.Fit.Of(owner));
            region.FollowAlpha(AlphaOf(owner));
        }

        /// <summary>
        /// The factor on the top line's authored glow alphas now (<see cref="VisorHudLightModel.GlowFactor"/> at the light's
        /// strength), 0 without a light. Its owners read it once a frame and rebuild only when it changes.
        /// </summary>
        internal static float Glow => _current != null ? VisorHudLightModel.GlowFactor(_current.Strength) : 0f;

        /// <summary>The most a top-line glow alpha shows now (<see cref="VisorHudLightModel.GlowCapAt"/>), 0 without a light.</summary>
        internal static float GlowCap => _current != null ? VisorHudLightModel.GlowCapAt(_current.Strength) : 0f;

        // The alpha an owner's ink shows at; 1 for an owner that has none to tell (a region over graphics nothing fades).
        private static float AlphaOf(object owner) => owner is IVisorHudLightOwner lit ? lit.LightAlpha : 1f;

        /// <summary>The frame's fit changed: every region stands at its owner's pull again.</summary>
        internal static void Repull()
        {
            VisorHudLight light = _current;
            if (light == null)
                return;

            for (int i = 0; i < light._regions.Count; i++)
            {
                if (light._slots.Active(i) && light._regions[i] != null)
                    light._regions[i].Ride(ImmersiveFrame.Fit.Of(light._slots.Owner(i)));
            }
        }

        /// <summary>
        /// Starts <paramref name="element"/>'s pulse on <paramref name="member"/>'s <paramref name="channel"/> over a frame
        /// px rectangle when <paramref name="gate"/> accepts it (<see cref="VisorHudPulseChannel.TryStart"/>); a region
        /// under the glass refuses.
        /// </summary>
        internal bool Pulse(IVisorHudLightMember member, int channel, int element,
            float left, float top, float right, float bottom, ref VisorHudPulseGate gate)
        {
            int index = _slots.Find(member);
            return index >= 0 && !_slots.Under(index)
                && _regions[index].Pulse(channel, element, left, top, right, bottom, ref gate, Time.unscaledTime);
        }

        private static void Sync(IVisorHudLightMember joined)
        {
            _seenVersion = ImmersiveFrameSettings.LightVersion;
            float strength = ImmersiveFrameSettings.Light;
            RectTransform plane = ImmersiveFrame.Plane;
            if (!VisorHudLightPlan.Exists(Members.Count, plane != null, strength))
            {
                Drop();
                return;
            }

            if (_current != null && _current.transform.parent != plane)
                Drop();

            if (_current == null)
            {
                _current = Build(plane, strength);
                LightAll(_current);
                return;
            }

            _current.Strength = strength;
            _current._nextShimmer = 0f;
            _current._slots.RushShimmer();
            // A surface built after the light draws after it too: the overlay goes back to last.
            _current.transform.SetAsLastSibling();
            if (joined != null)
                joined.UseLight(_current);
        }

        private static void Drop()
        {
            VisorHudLight light = _current;
            if ((object)light == null)
                return;

            _current = null;
            LightAll(null);
            if (light != null)
                DestroyImmediate(light.gameObject);
        }

        // Hands every member the light, or none. A member's call may let another member go (the vitals let their utility
        // slot go), so after each call the walk carries on from where that member now stands; one that left is skipped.
        private static void LightAll(VisorHudLight light)
        {
            for (int i = 0; i < Members.Count; i++)
            {
                IVisorHudLightMember member = Members[i];
                member.UseLight(light);
                int at = Members.IndexOf(member);
                i = at >= 0 ? at : i - 1;
            }
        }

        private static VisorHudLight Build(RectTransform plane, float strength)
        {
            int layer = plane.gameObject.layer;
            RectTransform root = NewRect("VisorHudLight", plane, layer);
            root.SetAsLastSibling();
            root.gameObject.AddComponent<Canvas>();
            VisorHudLight light = root.gameObject.AddComponent<VisorHudLight>();
            light._drift = NewRect("Drift", root, layer);
            light.Strength = strength;
            light._graphic = Writer(new Material(Graphic.defaultGraphicMaterial) { name = "VisorHudLight Graphic" });
            light._overlay = Stencil(new Material(Graphic.defaultGraphicMaterial) { name = "VisorHudLight Overlay" },
                StencilOp.Zero, CompareFunction.Equal);
            light.Tick();
            return light;
        }

        private void LateUpdate()
        {
            Follow();
            if (ReferenceEquals(_current, this))
                Tick();
        }

        private void Tick()
        {
            long cost = VisorFrameCost.Begin();
            Now = Time.unscaledTime;
            Shift = VisorHudLightSlots.DriftShift(VisorHudLightModel.ScanPhase(Now) * VisorHudLightModel.ScanPitch);
            BandCentre = VisorHudLightModel.BandCentre(Now);
            if (Shift != _placedShift)
            {
                _placedShift = Shift;
                _drift.localPosition = new Vector3(0f, -Shift, 0f);
            }

            bool shimmer = Now >= _nextShimmer;
            if (shimmer)
                _nextShimmer = Now + ShimmerSeconds;
            for (int i = 0; i < _regions.Count; i++)
            {
                if (!_slots.Active(i))
                    continue;
                _regions[i].FollowAlpha(AlphaOf(_slots.Owner(i)));
                if (!_slots.Under(i))
                    _regions[i].Tick(Now, shimmer);
            }

            int due = _slots.TakeShimmerDue(Now);
            for (int d = 0; d < due; d++)
                _regions[_slots.Due(d)].Rebuild();

            VisorFrameCost.End(VisorFrameCost.Light, cost);
        }

        private void OnDestroy()
        {
            Release(_graphic);
            Release(_overlay);
            for (int i = 0; i < _textMaterials.Count; i++)
                Release(_textMaterials[i]);
            _textMaterials.Clear();
            _textSources.Clear();
            if (!ReferenceEquals(_current, this))
                return;

            // Destroyed with its layer rather than dropped: the members go back to the stock materials.
            _current = null;
            LightAll(null);
        }

        /// <summary>
        /// Parks <paramref name="owner"/>'s region for the next owner that covers something (nothing for an owner with none):
        /// its object goes inactive, so a later cover makes and allocates nothing.
        /// </summary>
        internal void Uncover(object owner)
        {
            int index = _slots.Uncover(owner);
            if (index >= 0 && _regions[index] != null)
                _regions[index].Park();
        }

        // The region object of slot `index`, made or woken, last in drawing order within its kind.
        private VisorHudLightRegion Seat(int index, bool under)
        {
            VisorHudLightRegion region = index < _regions.Count ? _regions[index] : null;
            if (region == null)
            {
                region = VisorHudLightRegion.Create(_drift, this, _overlay);
                if (index < _regions.Count)
                    _regions[index] = region;
                else
                    _regions.Add(region);
            }
            else
            {
                region.gameObject.SetActive(true);
            }

            Order(region, under);
            region.Phase = VisorHudLightModel.BreathPhase(index);
            return region;
        }

        // A region over graphics under the glass draws after every other region, so each member's own region treats its
        // strokes, pulses included, first. A region of the kind that draws first goes last and sends the under regions
        // after it; one of the other kind goes last alone.
        private void Order(VisorHudLightRegion region, bool under)
        {
            region.Under = under;
            region.transform.SetAsLastSibling();
            if (under)
                return;
            for (int i = 0; i < _regions.Count; i++)
            {
                if (_slots.Active(i) && _slots.Under(i))
                    _regions[i].transform.SetAsLastSibling();
            }
        }

        private static Material Writer(Material material)
        {
            Stencil(material, StencilOp.Replace, CompareFunction.Always);
            material.EnableKeyword("UNITY_UI_ALPHACLIP");
            material.SetFloat("_UseUIAlphaClip", 1f);
            return material;
        }

        private static Material Stencil(Material material, StencilOp op, CompareFunction comparison)
        {
            material.SetFloat("_Stencil", StencilBit);
            material.SetFloat("_StencilOp", (float)op);
            material.SetFloat("_StencilComp", (float)comparison);
            material.SetFloat("_StencilReadMask", StencilBit);
            material.SetFloat("_StencilWriteMask", StencilBit);
            material.SetFloat("_ColorMask", 15f);
            return material;
        }

        private static void Release(Material material)
        {
            if (material != null)
                Destroy(material);
        }

        private static RectTransform NewRect(string name, Transform parent, int layer)
        {
            var node = new GameObject(name, typeof(RectTransform)) { layer = layer };
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }
    }

    /// <summary>
    /// The light's overlay over one member's rectangle: a grid whose rows follow the scan lines (<see cref="VisorHudLightGrid"/>:
    /// four rows to a line, a flat band centred on each multiple of the 3 px pitch, the grid reaching one pitch above the
    /// rectangle for the drift; the band and its ramps are the region's <see cref="VisorHudScanLook"/>) and whose columns carry
    /// the shimmer and the breathing at most 160 px apart, plus each running pulse's rectangle edges and 4 px ramps.
    /// Vertex colours hold the one-blend dim and lift, the lift the rolling band's at the vertex's true frame y combined
    /// with the pulse's; the column buffers grow when a wider
    /// region first appears and are kept, so a build allocates nothing beyond the pooled VertexHelper. The overlay draws at
    /// its owner's displayed alpha (<see cref="IVisorHudLightOwner.LightAlpha"/>), set on its canvas renderer when it changes.
    /// </summary>
    internal sealed class VisorHudLightRegion : MaskableGraphic
    {
        internal const int Channels = 2;

        private const int BreakColumns = 4 * Channels; // the columns every running pulse may add
        private const float PulseRamp = 4f;

        private readonly VisorHudLightColumns _columns = new VisorHudLightColumns();
        private readonly VisorHudPulseChannel[] _channels = new VisorHudPulseChannel[Channels];
        private readonly Vector4[] _pulseRects = new Vector4[Channels]; // left, top, right, bottom, frame px

        private VisorHudLight _light;
        private float _left, _top, _right, _bottom;
        private float _pull;
        private VisorHudScanLook _look = VisorHudScanLook.Default; // its owner's, from Cover
        private VisorHudLightGrid _grid; // over the bounds, for _look
        private VisorHudLifts _built; // the lifts the last build carried
        private float _alpha = float.NaN; // the owner's alpha last set on the canvas renderer

        /// <summary>Over graphics under the glass rather than the visor's ink.</summary>
        internal bool Under { get; set; }

        /// <summary>How far out of step this region's surface breathes with the others, a share of a breath (<see cref="VisorHudLightModel.BreathPhase"/>).</summary>
        internal float Phase { get; set; }

        internal static VisorHudLightRegion Create(RectTransform parent, VisorHudLight light, Material overlay)
        {
            var node = new GameObject("Region", typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            VisorHudLightRegion region = node.AddComponent<VisorHudLightRegion>();
            region.raycastTarget = false;
            region.maskable = false;
            region.material = overlay;
            region._light = light;
            return region;
        }

        /// <summary>Takes new bounds (<see cref="VisorHudLightSlots"/> has said they differ) in <paramref name="look"/> and rebuilds the mesh.</summary>
        internal void SetBounds(float left, float top, float right, float bottom, VisorHudScanLook look)
        {
            _left = left;
            _top = top;
            _right = right;
            _bottom = bottom;
            _look = look;
            _grid = new VisorHudLightGrid(top, bottom, look);
            SetVerticesDirty();
        }

        /// <summary>Draws the scan lines in <paramref name="look"/> over the same bounds; nothing when it already does.</summary>
        internal void UseLook(VisorHudScanLook look)
        {
            if (look.Same(_look))
                return;
            SetBounds(_left, _top, _right, _bottom, look);
        }

        /// <summary>Stands the region <paramref name="pull"/> frame px right of its bounds, with the strokes it covers; nothing when it already stands there.</summary>
        internal void Ride(float pull)
        {
            if (pull == _pull)
                return;
            _pull = pull;
            rectTransform.anchoredPosition = new Vector2(pull, 0f);
        }

        /// <summary>Draws the overlay at <paramref name="alpha"/>, its owner's displayed alpha; nothing when it already does.</summary>
        internal void FollowAlpha(float alpha)
        {
            if (alpha == _alpha)
                return;
            _alpha = alpha;
            canvasRenderer.SetAlpha(alpha);
        }

        internal bool Pulse(int channel, int element, float left, float top, float right, float bottom,
            ref VisorHudPulseGate gate, float now)
        {
            if ((uint)channel >= Channels || !_channels[channel].TryStart(element, ref gate, now))
                return false;
            _pulseRects[channel] = new Vector4(left, top, right, bottom);
            SetVerticesDirty();
            return true;
        }

        internal void Tick(float now, bool shimmer)
        {
            if (VisorHudLightSlots.Rebuilds(shimmer, Lifts(now), _built))
                SetVerticesDirty();
        }

        /// <summary>Rebuilds the mesh for the shimmer.</summary>
        internal void Rebuild() => SetVerticesDirty();

        /// <summary>Goes inactive with no owner, bounds or running pulse, until <see cref="VisorHudLight.Cover"/> wakes it for another owner.</summary>
        internal void Park()
        {
            _left = _top = _right = _bottom = 0f;
            _built = VisorHudLifts.None;
            _alpha = float.NaN;
            for (int k = 0; k < Channels; k++)
                _channels[k] = default;
            gameObject.SetActive(false);
        }

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            _built = VisorHudLifts.None;
            if (_light == null || !(_right > _left) || !(_bottom > _top))
                return;

            // Every build counts as the light's cost on the Pilot; the scan's region, as big as the picture, as the scan's.
            long cost = VisorFrameCost.Begin();
            float now = _light.Now;
            float strength = _light.Strength;
            float shift = _light.Shift;
            float dimming = _look.Dimming(strength);
            float breath = Under ? 1f : VisorHudLightModel.Breath(now, Phase, strength);
            _built = Lifts(now);

            // Mesh rows in the drifting child's frame px (true y = row y + shift).
            VisorHudLightGrid grid = _grid;
            int columns = Columns(now, VisorHudLightColumns.EvenLimit(grid.Rows, BreakColumns));
            float[] xs = _columns.X;
            float[] shimmerTop = _columns.ShimmerTop;
            float[] shimmerBottom = _columns.ShimmerBottom;
            for (int c = 0; c < columns; c++)
            {
                float u = xs[c] / VisorFrameRim.FrameWidth;
                shimmerTop[c] = VisorHudLightModel.Shimmer(u, (grid.Start + shift) / VisorFrameRim.FrameHeight, now, strength) * breath;
                shimmerBottom[c] = VisorHudLightModel.Shimmer(u, (grid.End + shift) / VisorFrameRim.FrameHeight, now, strength) * breath;
            }

            for (int r = 0; r < grid.Rows; r++)
            {
                grid.Row(r, out float y, out float weight);
                Row(vh, y, weight, grid.Along(y), columns, shift, dimming, now, strength);
            }

            for (int r = 0; r + 1 < grid.Rows; r++)
            {
                int a = r * columns;
                int b = a + columns;
                for (int c = 0; c + 1 < columns; c++)
                {
                    vh.AddTriangle(a + c, b + c, b + c + 1);
                    vh.AddTriangle(a + c, b + c + 1, a + c + 1);
                }
            }

            VisorFrameCost.End(Under ? VisorFrameCost.Scan : VisorFrameCost.Light, cost);
        }

        // The shimmer columns already carry the breathing. A vertex's lift is the band at its true y combined with the
        // running pulse.
        private void Row(VertexHelper vh, float y, float scanWeight, float along, int columns, float shift,
            float dimming, float now, float strength)
        {
            float[] xs = _columns.X;
            float[] shimmerTop = _columns.ShimmerTop;
            float[] shimmerBottom = _columns.ShimmerBottom;
            float trueY = y + shift;
            float band = (_built & VisorHudLifts.Band) != 0
                ? VisorHudLightModel.Band(trueY / VisorFrameRim.FrameHeight, _light.BandCentre, strength)
                : 0f;
            for (int c = 0; c < columns; c++)
            {
                float x = xs[c];
                float shimmer = shimmerTop[c] + (shimmerBottom[c] - shimmerTop[c]) * along;
                float lift = (_built & VisorHudLifts.Pulse) != 0 ? Lift(x, trueY, now, strength) : 0f;

                VisorHudLightPlan.Vertex(dimming, scanWeight, shimmer, VisorHudLightModel.Lifted(band, lift), out byte white, out byte alpha);
                VisorGlassPoseModel.FramePoint(x, y, out float lx, out float ly);
                vh.AddVert(new Vector3(lx, ly, 0f), new Color32(white, white, white, alpha), Vector4.zero);
            }
        }

        // The column xs, ascending: even steps of at most VisorHudLightColumns.Step, and each running pulse's edges and ramp
        // ends. `limit` is the most even columns the mesh's vertex budget allows.
        private int Columns(float now, int limit)
        {
            _columns.Fill(_left, _right, limit);
            if ((_built & VisorHudLifts.Pulse) != 0)
            {
                for (int k = 0; k < Channels; k++)
                {
                    if (!_channels[k].Running(now))
                        continue;
                    Vector4 rect = _pulseRects[k];
                    _columns.Break(rect.x - PulseRamp);
                    _columns.Break(rect.x);
                    _columns.Break(rect.z);
                    _columns.Break(rect.z + PulseRamp);
                }
            }

            return _columns.Count;
        }

        // The highest lift of the running pulses at one mesh point; only called while a pulse runs.
        private float Lift(float x, float trueY, float now, float strength)
        {
            float lift = 0f;
            for (int k = 0; k < Channels; k++)
            {
                float pulse = _channels[k].Lift(_channels[k].Element, now, strength);
                if (pulse <= 0f)
                    continue;
                Vector4 rect = _pulseRects[k];
                pulse *= VisorHudLightPlan.Inside(x, rect.x, rect.z, PulseRamp) * VisorHudLightPlan.Inside(trueY, rect.y, rect.w, PulseRamp);
                lift = pulse > lift ? pulse : lift;
            }

            return lift;
        }

        private bool Pulsing(float now)
        {
            for (int k = 0; k < Channels; k++)
            {
                if (_channels[k].Running(now))
                    return true;
            }

            return false;
        }

        // The lifts a build at `now` carries: the running pulse and the band over the region's true vertical span.
        private VisorHudLifts Lifts(float now)
        {
            float shift = _light.Shift;
            bool band = VisorHudLightModel.BandOver(_light.BandCentre,
                (_grid.Start + shift) / VisorFrameRim.FrameHeight, (_grid.End + shift) / VisorFrameRim.FrameHeight);
            return VisorHudLightSlots.Lifts(Under, Pulsing(now), band);
        }
    }
}
