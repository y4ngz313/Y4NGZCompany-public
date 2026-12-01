using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>A canvas position in units, y up: the panel's anchored position, engine-free.</summary>
    internal readonly struct VisorMenuPoint : IEquatable<VisorMenuPoint>
    {
        internal readonly float X;
        internal readonly float Y;

        internal VisorMenuPoint(float x, float y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(VisorMenuPoint other) => X == other.X && Y == other.Y;

        public override bool Equals(object obj) => obj is VisorMenuPoint other && Equals(other);

        public override int GetHashCode() => X.GetHashCode() * 31 + Y.GetHashCode();
    }

    /// <summary>
    /// The menu's canvas scaler and root panel as <see cref="VisorPlayerMenuPlacement"/> reaches them: the scaler's scale mode
    /// (an int; <see cref="VisorPlayerMenuPlacement.ConstantPixelSize"/> is the theme's), its scale factor, the panel's anchored
    /// position and its width. The attachment implements it over the real <c>CanvasScaler</c> and <c>RectTransform</c>.
    /// </summary>
    internal interface IVisorPlayerMenuTargets
    {
        object Scaler { get; }

        object Panel { get; }

        /// <summary>False once either target is destroyed; the ledger then skips its entries.</summary>
        bool ScalerAlive { get; }

        bool PanelAlive { get; }

        int ScaleMode { get; set; }

        float ScaleFactor { get; set; }

        VisorMenuPoint Position { get; set; }

        /// <summary>The panel's width, menu units: its <c>sizeDelta</c>'s x alone; the y is never read or written.</summary>
        float Width { get; set; }
    }

    /// <summary>
    /// Writes the player menu's scaler mode and factor and the panel's anchored position, only through the
    /// <see cref="HudStockRestoreLedger"/>: each entry is registered by its first <c>Apply</c> (which reads the stock before it
    /// writes) and a moved place re-applies the same entries with the new themed value, so the ledger's stock stays the
    /// consumer's own. The ledger's <c>RestoreAll</c> (the attachment calls it at detach) puts them all back. Nothing of the place
    /// is written before the first good place or while the place is unchanged. A placement made with <c>placesPanel</c> false
    /// writes the scaler only and never registers the panel's position. One made with <c>placesPanel</c> and <c>reflowsWidth</c>
    /// also writes the panel's width, x alone, through one entry of the same ledger each time the width rule's width moves
    /// (<see cref="UpdateWidth"/>), so <c>RestoreAll</c> hands back the width the panel had before the first write. Engine-free;
    /// a change allocates nothing.
    /// </summary>
    internal sealed class VisorPlayerMenuPlacement
    {
        /// <summary>The scaler's Constant Pixel Size mode (<c>CanvasScaler.ScaleMode.ConstantPixelSize</c>).</summary>
        internal const int ConstantPixelSize = 0;

        private const string ModeKey = "scaleMode";
        private const string FactorKey = "scaleFactor";
        private const string PositionKey = "anchoredPosition";
        private const string WidthKey = "sizeDelta.x";

        private readonly HudStockRestoreLedger _ledger;
        private readonly IVisorPlayerMenuTargets _targets;
        private readonly VisorPlayerMenuPlace _place = new VisorPlayerMenuPlace();
        private readonly VisorPlayerMenuWidth _width = new VisorPlayerMenuWidth();
        private readonly bool _placesPanel;
        private readonly bool _writesWidth;
        private bool _writeFailed;

        // One delegate each, made once: a re-apply on a moved place reuses them.
        private readonly Func<int> _readMode;
        private readonly Action<int> _writeMode;
        private readonly Func<int, int> _themedMode;
        private readonly Func<float> _readFactor;
        private readonly Action<float> _writeFactor;
        private readonly Func<float, float> _themedFactor;
        private readonly Func<VisorMenuPoint> _readPosition;
        private readonly Action<VisorMenuPoint> _writePosition;
        private readonly Func<VisorMenuPoint, VisorMenuPoint> _themedPosition;
        private readonly Func<float> _readWidth;
        private readonly Action<float> _writeWidth;
        private readonly Func<float, float> _themedWidth;
        private readonly Func<bool> _scalerAlive;
        private readonly Func<bool> _panelAlive;

        /// <param name="placesPanel">False when the panel's position is not the place rule's to write (its anchors or pivot are not centred, or its parent does not cover the canvas): the scaler is still written.</param>
        /// <param name="reflowsWidth">True when the menu lays out its columns for the panel's width (<see cref="Shared.PlayerMenuParts.WidthReflow"/>): with <paramref name="placesPanel"/>, the width is written.</param>
        internal VisorPlayerMenuPlacement(HudStockRestoreLedger ledger, IVisorPlayerMenuTargets targets, bool placesPanel = true,
            bool reflowsWidth = false)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _targets = targets ?? throw new ArgumentNullException(nameof(targets));
            _placesPanel = placesPanel;
            _writesWidth = placesPanel && reflowsWidth;
            _readMode = () => _targets.ScaleMode;
            _writeMode = value => _targets.ScaleMode = value;
            _themedMode = _ => ConstantPixelSize;
            _readFactor = () => _targets.ScaleFactor;
            _writeFactor = value => _targets.ScaleFactor = value;
            _themedFactor = _ => _place.ScaleFactor;
            _readPosition = () => _targets.Position;
            _writePosition = value => _targets.Position = value;
            _themedPosition = _ => new VisorMenuPoint(_place.PositionX, _place.PositionY);
            _readWidth = () => _targets.Width;
            _writeWidth = value => _targets.Width = value;
            _themedWidth = _ => _width.Width;
            _scalerAlive = () => _targets.ScalerAlive;
            _panelAlive = () => _targets.PanelAlive;
        }

        /// <summary>The place rule's last good result.</summary>
        internal VisorPlayerMenuPlace Place => _place;

        /// <summary>
        /// One frame's width, run before <see cref="Update"/>: the width rule (<see cref="VisorPlayerMenuWidth.Update"/>) on the
        /// gains and the frame's pulls and, when its width moved, that width written to the panel through the ledger, so the place
        /// that follows reads it. Returns whether the width moved. Nothing for a placement that does not write the width; bad input
        /// keeps the last width. The width written is the rule's, finite and within <see cref="VisorPlayerMenuWidth.StockWidth"/>
        /// and <see cref="VisorPlayerMenuWidth.WidestWidth"/>.
        /// </summary>
        internal bool UpdateWidth(float gainX, float gainY, float[] pulls)
        {
            if (!_writesWidth || !_width.Update(gainX, gainY, pulls))
                return false;

            _ledger.Apply(_targets.Panel, WidthKey, _readWidth, _writeWidth, _themedWidth, _panelAlive);
            return true;
        }

        /// <summary>
        /// One frame: runs the place rule on the map, the panel's width and its current scale and, when the place moved (or an
        /// earlier write failed), writes it through the ledger. Returns whether it wrote. A bad map, width or scale writes nothing
        /// and the menu keeps its last good place.
        /// </summary>
        internal bool Update(float mapX, float mapY, float gainX, float gainY, float panelWidth, float screenWidth, float screenHeight,
            float panelScale)
        {
            bool moved = _place.Update(mapX, mapY, gainX, gainY, panelWidth, screenWidth, screenHeight, panelScale);
            if (!moved && !(_writeFailed && _place.HasPlace))
                return false;

            bool scaler = _ledger.Apply(_targets.Scaler, ModeKey, _readMode, _writeMode, _themedMode, _scalerAlive)
                & _ledger.Apply(_targets.Scaler, FactorKey, _readFactor, _writeFactor, _themedFactor, _scalerAlive);
            bool panel = !_placesPanel
                || _ledger.Apply(_targets.Panel, PositionKey, _readPosition, _writePosition, _themedPosition, _panelAlive);
            _writeFailed = !(scaler & panel);
            return true;
        }
    }
}
