using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The glass boot line, as the presenter drives it: stepped with the model and the seconds since the stock object turned on, hidden, disposed to end it.</summary>
    internal interface IVisorBootLineView : IDisposable
    {
        /// <summary>Draws the model <paramref name="t"/> seconds after the activation, writing only what changed.</summary>
        void Step(VisorBootLineModel model, float t);

        /// <summary>Draws nothing from now until the dispose, writing only its alpha, which Unity allows inside any callback.</summary>
        void Hide();
    }

    /// <summary>
    /// Which <c>SystemsOnline</c> object the Immersive boot line is bound to and whether it is drawn. At the stock object's
    /// activation (<see cref="Activated"/>) it draws the line on the glass in place of vanilla's <c>SYSTEMS ONLINE</c> only
    /// when the frame draws under Immersive, the loading text is not shown, the stock text still reads
    /// <c>SYSTEMS ONLINE</c> and the view can be built; the stock text and its frame are then each held hidden by a group
    /// beside them, never <c>SystemsOnline</c>'s own, which vanilla's clip animates. Any other case draws and hides
    /// nothing. The line ends, hands the stock back and does not return for that bind when the stock object turns off, the
    /// frame stops drawing, the theme changes, the loading text shows or its fade is done; an end inside the stock object's
    /// <c>OnEnable</c> or <c>OnDisable</c> hides the view in that call and ends the line at the next tick (<see cref="EndAtNextTick"/>).
    /// The stock text is read only at the activation, and nothing of the stock text, its image or the object is written.
    /// Each activation logs one Info line, drawn or the condition that refused it, and each end of a drawn line one with its
    /// cause; a step logs nothing. The theme test, the loading test, the view and the log are injected, so the suites drive
    /// it without the plugin. Engine-light.
    /// </summary>
    internal sealed class ImmersiveBootLinePresenter
    {
        private const string TextName = "TipLeft1";
        private const string StockText = "SYSTEMS ONLINE";
        private const string LogPrefix = "[Y4NGZUI] Immersive boot line ";

        private static readonly string[] Leaves = { TextName, "Image (1)" };

        private readonly Func<bool> _draws;
        private readonly Func<bool> _loadingShown;
        private readonly Func<Transform, IVisorBootLineView> _open;
        private readonly Action<string> _info;
        private readonly VisorBootLineModel _model;
        private Transform _bound;
        private bool _ended;
        private IVisorBootLineView _view;
        private VisorStockLeaves _hold;
        private string _pendingEnd; // the cause EndAtNextTick left for the next tick; null when none
        private float _activatedAt;
        private float _lastT;

        /// <param name="draws">The theme is Immersive and the frame draws.</param>
        /// <param name="loadingShown">The loading text is on the glass.</param>
        /// <param name="open">The glass view over the bound stock object; null when it cannot be built.</param>
        /// <param name="info">Where the Info lines go; null logs nothing.</param>
        internal ImmersiveBootLinePresenter(Func<bool> draws, Func<bool> loadingShown, Func<Transform, IVisorBootLineView> open,
            string name, string version, Action<string> info)
        {
            _draws = draws ?? throw new ArgumentNullException(nameof(draws));
            _loadingShown = loadingShown ?? throw new ArgumentNullException(nameof(loadingShown));
            _open = open ?? throw new ArgumentNullException(nameof(open));
            _info = info;
            _model = new VisorBootLineModel(name, version);
        }

        /// <summary>True while the line has its view: drawn, or hidden until the next tick ends it.</summary>
        internal bool Drawn => _view != null;

        /// <summary>The line's model: the words and the places it prints.</summary>
        internal VisorBootLineModel Model => _model;

        /// <summary>
        /// Binds <paramref name="systemsOnline"/> (null unbinds). The same object again changes nothing and returns false;
        /// another one, or none, ends a drawn line, lets the new object's activation draw again and returns true.
        /// </summary>
        internal bool Bind(Transform systemsOnline)
        {
            if (_bound != null && ReferenceEquals(_bound, systemsOnline))
                return false;

            End("rebind");
            _ended = false;
            _bound = systemsOnline;
            return true;
        }

        /// <summary>
        /// The bound object turned on at <paramref name="now"/>: draws the line when every condition holds, else nothing is
        /// drawn or hidden and the bind does not draw later.
        /// </summary>
        internal void Activated(float now)
        {
            if (_view != null)
                return;

            string refused = _ended ? "the line already ended for this bind" : TryDraw(now);
            if (refused == null)
            {
                Log("drawn at " + Seconds(now) + " s (Time.time).");
                return;
            }

            _ended = true;
            Log("not drawn: " + refused + ".");
        }

        /// <summary>
        /// Steps the drawn line to <paramref name="now"/>; it ends without a step when an end waits for this tick
        /// (<see cref="EndAtNextTick"/>), the frame stops drawing or the loading text shows, and after the step that finishes
        /// the fade.
        /// </summary>
        internal void Tick(float now)
        {
            if (_view == null)
                return;

            if (_pendingEnd != null)
            {
                End(_pendingEnd);
                return;
            }

            if (!_draws())
            {
                End("frame stopped");
                return;
            }

            if (_loadingShown())
            {
                End("loading shown");
                return;
            }

            float t = now - _activatedAt;
            _lastT = t;
            _view.Step(_model, t);
            if (VisorBootLineModel.Done(t))
                End("faded");
        }

        /// <summary>The stock object turned off or was destroyed, in its <c>OnDisable</c> (<see cref="EndAtNextTick"/>).</summary>
        internal void Deactivated() => EndAtNextTick("stock off");

        /// <summary>
        /// Ends the line from inside the stock object's <c>OnEnable</c> or <c>OnDisable</c>. Vanilla's clip makes those calls,
        /// and there Unity refuses <c>DestroyImmediate</c>, so a dispose would leave the view's objects on the glass at their
        /// last alpha. The view is hidden in this call instead and the next tick ends the line with <paramref name="reason"/>;
        /// the bind does not draw again. Idempotent: the first reason stands.
        /// </summary>
        internal void EndAtNextTick(string reason)
        {
            _ended = true;
            if (_view == null || _pendingEnd != null)
                return;

            _pendingEnd = reason;
            _view.Hide();
        }

        /// <summary>The theme package changed: a drawn line ends when the frame no longer draws.</summary>
        internal void ThemeChanged()
        {
            if (_view != null && !_draws())
                End("theme changed");
        }

        /// <summary>
        /// Ends the line at once: the stock text and its frame are handed back, the view goes and the bind does not draw again.
        /// A drawn line logs <paramref name="reason"/> as its cause. Idempotent, and safe when the scene already destroyed the
        /// HUD. Not for the stock object's callbacks (<see cref="EndAtNextTick"/>).
        /// </summary>
        internal void End(string reason)
        {
            _ended = true;
            IVisorBootLineView view = _view;
            VisorStockLeaves hold = _hold;
            _view = null;
            _hold = null;
            _pendingEnd = null;
            if (view != null)
                Log("ended (" + reason + "); last step " + Seconds(_lastT) + " s after the activation.");

            try
            {
                view?.Dispose();
            }
            finally
            {
                hold?.Dispose();
            }
        }

        // Null when the line is drawn, else the condition that refused it.
        private string TryDraw(float now)
        {
            if (_bound == null)
                return "no SystemsOnline object is bound";
            if (!_draws())
                return "the theme is not Immersive or the frame does not draw";
            if (_loadingShown())
                return "the loading text is shown";

            Transform text = _bound.Find(TextName);
            TMP_Text stock = text != null ? text.GetComponent<TMP_Text>() : null;
            if (stock == null)
                return "the stock text " + TextName + " is missing";
            if (!string.Equals(stock.text, StockText, StringComparison.Ordinal))
                return "the stock text reads \"" + stock.text + "\", not \"" + StockText + "\"";

            IVisorBootLineView view = _open(_bound);
            if (view == null)
                return "the glass view could not be built (no glass plane or no caret part)";

            _view = view;
            _hold = new VisorStockLeaves(_bound, Leaves);
            _activatedAt = now;
            _lastT = 0f;
            view.Step(_model, 0f);
            return null;
        }

        private void Log(string text) => _info?.Invoke(LogPrefix + text);

        private static string Seconds(float seconds) => seconds.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
