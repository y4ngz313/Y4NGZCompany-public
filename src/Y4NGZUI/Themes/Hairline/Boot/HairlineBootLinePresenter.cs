using System;
using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 B1: which <c>SystemsOnline</c> object Hairline's boot line is bound to and whether it is drawn.
    /// <see cref="Bind"/> follows the HUD (a new HUDManager after a scene reload brings a new object, and the old
    /// line is handed back first); <see cref="ThemeChanged"/> is the one edge that styles or restores it, and does
    /// nothing when the state already matches. The theme test, the font and the version are injected, so the
    /// suites drive it without the plugin. Engine-light.
    /// </summary>
    internal sealed class HairlineBootLinePresenter
    {
        private readonly Func<bool> _isHairline;
        private readonly Func<TMP_FontAsset> _font;
        private readonly string _version;
        private Transform _bound;
        private HairlineBootLine _line;
        private int _handedBackFailures;

        internal HairlineBootLinePresenter(Func<bool> isHairline, Func<TMP_FontAsset> font, string version)
        {
            _isHairline = isHairline ?? throw new ArgumentNullException(nameof(isHairline));
            _font = font ?? throw new ArgumentNullException(nameof(font));
            _version = version;
        }

        /// <summary>True while the boot line is styled.</summary>
        internal bool Applied => _line != null;

        /// <summary>Ledger entries that threw, over every line this presenter drew; the host logs the first once.</summary>
        internal int LedgerFailures => _handedBackFailures + (_line != null ? _line.Failures : 0);

        /// <summary>
        /// Binds <paramref name="systemsOnline"/> (null unbinds). The same object again changes nothing; another
        /// one restores and drops the old line, and draws nothing until <see cref="ThemeChanged"/>.
        /// </summary>
        internal void Bind(Transform systemsOnline)
        {
            if (_bound != null && ReferenceEquals(_bound, systemsOnline))
                return;

            DropLine();
            _bound = systemsOnline;
        }

        /// <summary>
        /// Hairline and not drawn: style it. Not Hairline and drawn: hand it back. Anything else: nothing. A bound
        /// object the scene destroyed is forgotten.
        /// </summary>
        internal void ThemeChanged()
        {
            if (_bound == null)
            {
                DropLine();
                _bound = null;
                return;
            }

            bool hairline = _isHairline();
            if (hairline && _line == null)
                _line = HairlineBootLine.Apply(_bound, _font(), _version);
            else if (!hairline && _line != null)
                DropLine();
        }

        /// <summary>Teardown: hands the line back and forgets the object.</summary>
        internal void Release()
        {
            DropLine();
            _bound = null;
        }

        /// <summary>True while the boot line is drawn and <paramref name="target"/> is its text or rule (the preset walks skip it).</summary>
        internal bool Owns(Transform target) => _line != null && _line.Owns(target);

        private void DropLine()
        {
            HairlineBootLine line = _line;
            if (line == null)
                return;

            _line = null;
            line.Restore();
            _handedBackFailures += line.Failures;
        }
    }
}
