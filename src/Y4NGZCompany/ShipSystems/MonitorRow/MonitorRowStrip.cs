using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// GPU-resident ring holding whole row pages. A page is exactly one visible
    /// row wide, so the row is only ever at rest on an aligned page; motion is
    /// one bounded sweep between two adjacent pages and only changes UV
    /// offsets. Composition is a texture copy and never invokes a Camera.
    /// </summary>
    internal sealed class MonitorRowStrip
    {
        internal const int HeightPixels = 192;
        internal const int VisibleWidthPixels = 832;
        internal const int RingWidthPixels = 2112;

        /// <summary>
        /// The width one period of the travelling wipe is composed at. It is the
        /// widest render that still tiles the ring a whole number of times, so
        /// the belt has no seam and the loop never has to be repainted.
        /// </summary>
        internal static int BeltTileWidthPixels =>
            MonitorRowRingMath.ComputeBeltTileWidth(RingWidthPixels, VisibleWidthPixels);

        private RenderTexture _texture;
        private RenderTexture _fallbackSegment;
        private Texture2D _fillTexture;
        private Color32 _fillTextureColor;
        private int _fillTextureWidth;
        private int _currentPageStart;
        private int _pendingPageStart;
        private float _offset;
        private float _sweepElapsed;
        private bool _sweeping;
        private bool _staticMode;
        private bool _beltRunning;
        private float _beltPosition;
        private int _beltOrigin = -1;
        private int _beltTileWidth;
        private MonitorRowScrollDirection _sweepDirection = MonitorRowScrollDirection.LeftToRight;
        private MonitorRowScrollDirection _beltDirection = MonitorRowScrollDirection.LeftToRight;

        internal RenderTexture Texture => _texture;
        internal float Offset => _offset;
        internal bool StaticMode => _staticMode;
        internal bool IsSweeping => _sweeping;
        internal bool IsBeltRunning => _beltRunning;

        /// <summary>
        /// Where a belt is in its travel, for a claimant that is about to lose
        /// the row. Handing this back to <see cref="ResumeBelt"/> continues the
        /// composition rather than restarting it.
        /// </summary>
        internal MonitorRowBeltTravel BeltTravel => _beltRunning
            ? new MonitorRowBeltTravel(_beltOrigin, _beltPosition)
            : MonitorRowBeltTravel.None;
        internal long OffsetWriteCount { get; private set; }
        internal long CopyCount { get; private set; }

        internal bool Ensure()
        {
            if (_texture != null && _texture.IsCreated())
                return true;

            Destroy();
            _texture = new RenderTexture(
                RingWidthPixels,
                HeightPixels,
                0,
                RenderTextureFormat.ARGB32)
            {
                name = "LGUShipSystems_MonitorRowStripRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            if (!_texture.Create())
            {
                Destroy();
                return false;
            }
            Clear(ShipUiTheme.MonitorBackground);
            _currentPageStart = 0;
            _pendingPageStart = 0;
            _offset = 0f;
            _sweepElapsed = 0f;
            _sweeping = false;
            _staticMode = false;
            _beltRunning = false;
            _beltPosition = 0f;
            _beltOrigin = -1;
            _beltTileWidth = 0;
            return true;
        }

        /// <summary>
        /// Writes the next page immediately adjacent to the resident one and
        /// either sweeps onto it or snaps. The incoming page never overlaps the
        /// sampled window, so a sweep can begin in the same pass that composes.
        /// </summary>
        internal bool ShowPage(
            Texture page,
            MonitorRowScrollDirection direction,
            bool sweep)
        {
            if (_texture == null || !_texture.IsCreated() || page == null || _staticMode)
                return false;

            int target = MonitorRowRingMath.ComputePageWriteStart(
                RingWidthPixels,
                VisibleWidthPixels,
                _currentPageStart,
                direction);
            WritePage(page, target);

            if (sweep)
            {
                _sweepDirection = direction;
                _pendingPageStart = target;
                _sweepElapsed = 0f;
                _sweeping = true;
                return true;
            }

            SnapToPage(target);
            return true;
        }

        /// <summary>
        /// Replaces the resident page in place, with no sweep. Used for pinned
        /// status the crew must read immediately, such as descent, touchdown,
        /// and priority alerts.
        /// </summary>
        internal bool ShowPinnedPage(Texture page)
        {
            if (_texture == null || !_texture.IsCreated() || page == null || _staticMode)
                return false;

            WritePage(page, _currentPageStart);
            SnapToPage(_currentPageStart);
            return true;
        }

        /// <summary>
        /// Turns the whole ring into one endlessly repeating composition. The
        /// tile grid is phase-locked to the page currently on screen, so the
        /// tile written over that page reproduces it exactly and the handover
        /// from the entry sweep is invisible. After this the wipe costs nothing
        /// but the offset write every other motion on this row already pays:
        /// a timer-driven repaint of these panels is what dragged the ship from
        /// ~144fps to ~60 on 2026-07-22.
        /// </summary>
        internal bool BeginBelt(Texture tile, MonitorRowScrollDirection direction)
        {
            return LayBelt(tile, direction, _currentPageStart, _currentPageStart);
        }

        /// <summary>
        /// Re-lays a belt that lost the row to a higher claimant and is getting
        /// it back. The tile grid goes down on its original origin and travel
        /// picks up at the position it was suppressed at, so the composition
        /// continues from where it stopped instead of starting again.
        /// </summary>
        internal bool ResumeBelt(
            Texture tile,
            MonitorRowScrollDirection direction,
            MonitorRowBeltTravel travel)
        {
            if (!travel.HasTravel)
                return false;
            return LayBelt(tile, direction, travel.Origin, travel.Position);
        }

        private bool LayBelt(
            Texture tile,
            MonitorRowScrollDirection direction,
            int origin,
            float position)
        {
            if (_texture == null || !_texture.IsCreated() || tile == null || _staticMode)
                return false;

            int tileWidth = tile.width;
            if (tileWidth <= 0 || RingWidthPixels % tileWidth != 0)
                return false;

            origin = MonitorRowRingMath.WrapIndex(origin, RingWidthPixels);
            int[] starts = MonitorRowRingMath.ComputeBeltTileStarts(
                RingWidthPixels,
                tileWidth,
                origin);
            if (starts.Length == 0)
                return false;

            for (int i = 0; i < starts.Length; i++)
                WriteTexture(tile, starts[i], tileWidth);

            _beltDirection = direction;
            _beltOrigin = origin;
            _beltTileWidth = tileWidth;
            _beltPosition = position;
            _beltRunning = true;
            _sweeping = false;
            _sweepElapsed = 0f;

            // A resumed belt lands mid-composition, so the sampled window has
            // to follow the restored position rather than the tile grid.
            _currentPageStart = MonitorRowRingMath.WrapIndex(
                Mathf.RoundToInt(_beltPosition),
                RingWidthPixels);
            _pendingPageStart = _currentPageStart;
            _offset = MonitorRowRingMath.Wrap01(_beltPosition / RingWidthPixels);
            OffsetWriteCount++;
            return true;
        }

        /// <summary>
        /// Rewrites the belt's tiles in place, leaving its grid and its travel
        /// exactly where they were. Every write is a texture copy, so the
        /// composition can change as fast as it likes without anything being
        /// rendered — which is the whole reason the Seraphim scramble is a pool
        /// of pre-rendered variants being cycled rather than characters being
        /// repainted on a timer.
        ///
        /// Fails closed rather than partially: a pool entry that has been
        /// evicted and not yet re-rendered leaves the belt on the tiles it
        /// already has, which still travels and still churns on the next cycle.
        /// </summary>
        internal bool RefreshBeltTiles(IList<Texture> tiles)
        {
            if (_texture == null || !_beltRunning || _staticMode)
                return false;
            if (tiles == null || tiles.Count == 0)
                return false;
            if (_beltTileWidth <= 0 || RingWidthPixels % _beltTileWidth != 0)
                return false;

            int[] starts = MonitorRowRingMath.ComputeBeltTileStarts(
                RingWidthPixels,
                _beltTileWidth,
                _beltOrigin);
            if (starts.Length == 0 || tiles.Count < starts.Length)
                return false;

            for (int i = 0; i < starts.Length; i++)
            {
                Texture tile = tiles[i];
                if (tile == null || tile.width != _beltTileWidth)
                    return false;
            }

            for (int i = 0; i < starts.Length; i++)
                WriteTexture(tiles[i], starts[i], _beltTileWidth);
            return true;
        }

        /// <summary>
        /// How many copies of a belt's composition the ring holds. The scramble
        /// needs it to decide how many pooled variants to place per cycle.
        /// </summary>
        internal int BeltTileCount =>
            _beltTileWidth > 0 ? RingWidthPixels / _beltTileWidth : 0;

        internal bool TickBelt(float unscaledDeltaTime, float pixelsPerSecond)
        {
            if (_texture == null || !_beltRunning || _staticMode)
                return false;

            _beltPosition = MonitorRowRingMath.AdvanceBeltPosition(
                _beltPosition,
                RingWidthPixels,
                _beltDirection,
                Mathf.Max(0f, unscaledDeltaTime) * pixelsPerSecond);

            // Kept in step so an exit sweep can start from wherever the belt
            // happens to be, with no snap back to a page boundary first.
            _currentPageStart = MonitorRowRingMath.WrapIndex(
                Mathf.RoundToInt(_beltPosition),
                RingWidthPixels);
            _pendingPageStart = _currentPageStart;
            _offset = MonitorRowRingMath.Wrap01(_beltPosition / RingWidthPixels);
            OffsetWriteCount++;
            return true;
        }

        /// <summary>
        /// Leaves the belt the same way it was entered: one bounded sweep onto
        /// ordinary content, rather than cutting straight back to it.
        /// </summary>
        internal bool ExitBelt(Texture page, MonitorRowScrollDirection direction)
        {
            if (!_beltRunning)
                return false;

            _beltRunning = false;
            return ShowPage(page, direction, sweep: true);
        }

        internal void EndBelt()
        {
            _beltRunning = false;
        }

        internal bool TickSweep(float unscaledDeltaTime, float sweepSeconds)
        {
            if (_texture == null || !_sweeping || _staticMode)
                return false;

            _sweepElapsed += Mathf.Max(0f, unscaledDeltaTime);
            float duration = Mathf.Max(0.05f, sweepSeconds);
            float normalized = Mathf.Clamp01(_sweepElapsed / duration);
            _offset = MonitorRowRingMath.SweepOffset(
                RingWidthPixels,
                _currentPageStart,
                VisibleWidthPixels,
                _sweepDirection,
                normalized);
            OffsetWriteCount++;

            if (normalized >= 1f)
                SnapToPage(_pendingPageStart);
            return true;
        }

        internal void Prime(Texture page, MonitorRowScrollDirection direction)
        {
            if (_texture == null || page == null)
                return;

            _sweepDirection = direction;
            _sweeping = false;
            _sweepElapsed = 0f;
            WritePage(page, _currentPageStart);
            SnapToPage(_currentPageStart);
        }

        internal void DegradeToStatic()
        {
            _staticMode = true;
            _sweeping = false;
            _beltRunning = false;
        }

        /// <summary>
        /// Undoes <see cref="DegradeToStatic"/>. Degrading tears nothing down —
        /// it only freezes the write, sweep and belt paths — so resuming is the
        /// flag and nothing else. The ring still holds whatever page was on it
        /// when the row froze, so the director re-primes on the pass after this
        /// rather than leaving a stale composition travelling.
        /// </summary>
        internal void ResumeFromStatic()
        {
            _staticMode = false;
            _sweeping = false;
            _sweepElapsed = 0f;
            _beltRunning = false;
            _beltPosition = 0f;
            _beltOrigin = -1;
            _beltTileWidth = 0;
        }

        internal void ResetContent(
            Texture placeholder,
            MonitorRowScrollDirection direction,
            Color background)
        {
            if (_texture == null)
                return;

            bool restoreStaticMode = _staticMode;
            Clear(background);
            _currentPageStart = 0;
            _pendingPageStart = 0;
            _offset = 0f;
            _sweepElapsed = 0f;
            _sweeping = false;
            _staticMode = false;
            _beltRunning = false;
            _beltPosition = 0f;
            _beltOrigin = -1;
            _beltTileWidth = 0;
            Prime(placeholder, direction);
            _staticMode = restoreStaticMode;
        }

        internal void Destroy()
        {
            if (_texture != null)
            {
                if (_texture.IsCreated()) _texture.Release();
                Object.Destroy(_texture);
            }
            _texture = null;
            if (_fallbackSegment != null)
            {
                if (_fallbackSegment.IsCreated()) _fallbackSegment.Release();
                Object.Destroy(_fallbackSegment);
            }
            _fallbackSegment = null;
            if (_fillTexture != null)
                Object.Destroy(_fillTexture);
            _fillTexture = null;
            _fillTextureColor = default;
            _fillTextureWidth = 0;
            _currentPageStart = 0;
            _pendingPageStart = 0;
            _offset = 0f;
            _sweepElapsed = 0f;
            _sweeping = false;
            _staticMode = false;
            _beltRunning = false;
            _beltPosition = 0f;
            _beltOrigin = -1;
            _beltTileWidth = 0;
            _sweepDirection = MonitorRowScrollDirection.LeftToRight;
            _beltDirection = MonitorRowScrollDirection.LeftToRight;
        }

        private void SnapToPage(int pageStart)
        {
            _currentPageStart = MonitorRowRingMath.WrapIndex(pageStart, RingWidthPixels);
            _pendingPageStart = _currentPageStart;
            _offset = MonitorRowRingMath.PageOffset(RingWidthPixels, _currentPageStart);
            _sweeping = false;
            _sweepElapsed = 0f;
            // Landing on a page is authoritative: the row is at rest on aligned
            // content, which the free-running belt is by definition not.
            _beltRunning = false;
            OffsetWriteCount++;
        }

        private void WritePage(Texture page, int pageStart)
        {
            int width = Mathf.Clamp(page.width, 1, VisibleWidthPixels);
            WriteTexture(page, pageStart, width);

            // A page shorter than the row would otherwise leave the previous
            // occupant of those ring pixels visible on the trailing screens.
            ClearBand(pageStart + width, VisibleWidthPixels - width);
        }

        /// <summary>
        /// Copies exactly the requested width into ring space and nothing else.
        /// Belt tiles abut, so clearing past the end of one would erase the
        /// start of the next.
        /// </summary>
        private void WriteTexture(Texture source, int destinationX, int width)
        {
            int height = Mathf.Min(source.height, HeightPixels);
            MonitorRowCopySegment[] segments = MonitorRowRingMath.SplitWrite(
                RingWidthPixels,
                destinationX,
                width);
            for (int i = 0; i < segments.Length; i++)
                CopySegment(source, segments[i], height);
            CopyCount += segments.Length;
        }

        private void ClearBand(int start, int width)
        {
            if (width <= 0)
                return;

            Texture2D fill = EnsureFillTexture(ShipUiTheme.MonitorBackground, width);
            MonitorRowCopySegment[] segments = MonitorRowRingMath.SplitWrite(
                RingWidthPixels,
                start,
                width);
            for (int i = 0; i < segments.Length; i++)
                CopySegment(fill, segments[i], HeightPixels);
        }

        private Texture2D EnsureFillTexture(Color color, int width)
        {
            Color32 target = color;
            if (_fillTexture != null &&
                _fillTextureWidth >= width &&
                _fillTextureColor.Equals(target))
            {
                return _fillTexture;
            }

            if (_fillTexture != null)
                Object.Destroy(_fillTexture);
            _fillTextureColor = target;
            _fillTextureWidth = Mathf.Clamp(width, 1, VisibleWidthPixels);
            _fillTexture = new Texture2D(
                _fillTextureWidth,
                HeightPixels,
                TextureFormat.RGBA32,
                mipChain: false)
            {
                name = "LGUShipSystems_MonitorRowFill",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Color32[] pixels = new Color32[_fillTextureWidth * HeightPixels];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = target;
            _fillTexture.SetPixels32(pixels);
            _fillTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return _fillTexture;
        }

        private void CopySegment(Texture source, MonitorRowCopySegment segment, int height)
        {
            if ((SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0)
            {
                try
                {
                    Graphics.CopyTexture(
                        source,
                        0,
                        0,
                        segment.SourceX,
                        0,
                        segment.Width,
                        height,
                        _texture,
                        0,
                        0,
                        segment.DestinationX,
                        0);
                    return;
                }
                catch
                {
                    // Some drivers advertise Basic support but reject RT region
                    // copies. The scoped draw below is the allocation-free fallback.
                }
            }

            RenderTexture cropped = EnsureFallbackSegment(segment.Width, height);
            Graphics.Blit(
                source,
                cropped,
                new Vector2(segment.Width / (float)source.width, height / (float)source.height),
                new Vector2(segment.SourceX / (float)source.width, 0f));

            RenderTexture previous = RenderTexture.active;
            bool matrixPushed = false;
            try
            {
                RenderTexture.active = _texture;
                GL.PushMatrix();
                matrixPushed = true;
                GL.LoadPixelMatrix(0f, RingWidthPixels, 0f, HeightPixels);
                Rect destination = new Rect(segment.DestinationX, 0f, segment.Width, height);
                Graphics.DrawTexture(destination, cropped, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0);
            }
            finally
            {
                if (matrixPushed)
                    GL.PopMatrix();
                RenderTexture.active = previous;
            }
        }

        private RenderTexture EnsureFallbackSegment(int width, int height)
        {
            if (_fallbackSegment != null &&
                _fallbackSegment.width == width &&
                _fallbackSegment.height == height &&
                _fallbackSegment.IsCreated())
            {
                return _fallbackSegment;
            }

            if (_fallbackSegment != null)
            {
                if (_fallbackSegment.IsCreated()) _fallbackSegment.Release();
                Object.Destroy(_fallbackSegment);
            }
            _fallbackSegment = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "LGUShipSystems_MonitorRowFallbackSegment",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _fallbackSegment.Create();
            return _fallbackSegment;
        }

        private void Clear(Color color)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = _texture;
                GL.Clear(clearDepth: true, clearColor: true, backgroundColor: color);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }
    }
}
