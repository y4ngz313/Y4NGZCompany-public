using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 F2 (P3): hides one stock scan root (a pooled <c>HUDManager.scanElements</c> entry or
    /// the total readout's branch) while Y4NGZUI's Scan renderer owns the scan, with a nested
    /// <c>Canvas</c> kept disabled. Every Graphic under a disabled nested Canvas stops drawing,
    /// whatever writes the root's authored <c>CanvasGroup</c>, its <c>Animator</c> or its active
    /// flag, and nothing else writes that Canvas: no vanilla code, and no <c>ScanObject</c> clip
    /// binds a Canvas (v81 <c>level3</c>, offline read).
    ///
    /// <para><b>Copies strip themselves.</b> Contracted's <c>SurveyDeploymentScan</c> instantiates
    /// <c>scanElements[0]</c> as its survey marks (SurveyDeploymentScan.cs:62-71), so a mark cloned
    /// from a concealed element carries the disabled Canvas and a concealer. The marker fields are
    /// private and not serialized, and Unity's <c>Instantiate</c> copies serialized data only, so a
    /// copy is not the original: its <see cref="Awake"/> destroys the copied Canvas and itself.
    /// The copied Canvas is destroyed rather than re-enabled by code (Unity 2021.3+ reports of
    /// nested-canvas corruption on a scripted re-enable); the deferred destroy hides a mark for at
    /// most its first frame.</para>
    ///
    /// <para>No per-frame work: attached on activation, detached on hand-back.</para>
    /// </summary>
    internal sealed class ScanStockConcealer : MonoBehaviour
    {
        // True only inside Attach's AddComponent: on an active object Awake runs there, before
        // _original is set.
        private static bool _attaching;

        // Private and not serialized on purpose (see the class remarks): false on every copy.
        private bool _original;
        private bool _concealing;
        private Canvas _canvas;
        private bool _addedCanvas;
        private bool _canvasWasEnabled;

        /// <summary>
        /// Conceals <paramref name="root"/> with a disabled nested Canvas: the root's own Canvas when
        /// it has one (its <c>enabled</c> flag is remembered and the Canvas is never destroyed),
        /// otherwise one added here. Idempotent: a root already concealed returns its concealer. A
        /// concealer detached earlier this frame, whose destroy is still pending, is destroyed at
        /// once with the Canvas it added, so a same-frame re-own after a hand-back conceals again.
        /// </summary>
        /// <returns>The live concealer; null for a null root.</returns>
        internal static ScanStockConcealer Attach(Transform root)
        {
            if (root == null)
                return null;

            ScanStockConcealer existing = root.GetComponent<ScanStockConcealer>();
            if (existing != null)
            {
                if (existing._concealing)
                    return existing;

                if (existing._addedCanvas && existing._canvas != null)
                    UnityEngine.Object.DestroyImmediate(existing._canvas);
                UnityEngine.Object.DestroyImmediate(existing);
            }

            Canvas canvas = root.GetComponent<Canvas>();
            bool added = canvas == null;
            bool wasEnabled = !added && canvas.enabled;
            if (added)
                canvas = root.gameObject.AddComponent<Canvas>();

            ScanStockConcealer concealer;
            _attaching = true;
            try
            {
                concealer = root.gameObject.AddComponent<ScanStockConcealer>();
            }
            finally
            {
                _attaching = false;
            }

            concealer._original = true;
            concealer._concealing = true;
            concealer._canvas = canvas;
            concealer._addedCanvas = added;
            concealer._canvasWasEnabled = wasEnabled;
            canvas.enabled = false;
            return concealer;
        }

        /// <summary>
        /// Ends the concealment: clears the concealing flag at once, so <see cref="Conceals"/> is
        /// false for the rest of the frame, then destroys the Canvas it added (deferred) or restores
        /// a pre-existing Canvas's <c>enabled</c> flag, and destroys itself (deferred). Idempotent.
        /// </summary>
        internal void Detach()
        {
            if (!_concealing)
                return;

            _concealing = false;
            Canvas canvas = _canvas;
            if (canvas != null)
            {
                if (_addedCanvas)
                    UnityEngine.Object.Destroy(canvas);
                else
                    canvas.enabled = _canvasWasEnabled;
            }

            UnityEngine.Object.Destroy(this);
        }

        /// <summary>
        /// True while <paramref name="hud"/>'s stock scan objects are concealed: its first non-null
        /// <c>scanElements</c> entry carries a concealer that is still concealing. Never allocates.
        /// </summary>
        internal static bool Conceals(HUDManager hud)
        {
            if (hud == null)
                return false;

            RectTransform[] elements = hud.scanElements;
            if (elements == null)
                return false;

            for (int i = 0; i < elements.Length; i++)
            {
                RectTransform element = elements[i];
                if (element == null)
                    continue;

                ScanStockConcealer concealer = element.GetComponent<ScanStockConcealer>();
                return concealer != null && concealer._concealing;
            }

            return false;
        }

        /// <summary>
        /// The color preset may tint <paramref name="hud"/>'s stock scan objects: not while a third
        /// party owns Scan (<see cref="StockScanTintGate.MayTint"/>) and not while the Scan renderer
        /// conceals them.
        /// </summary>
        internal static bool MayPresetTint(HUDManager hud)
        {
            return StockScanTintGate.MayTint && !Conceals(hud);
        }

        // An original runs Awake inside Attach's AddComponent (active object) or on its first
        // activation (_original already set); anything else is an Instantiate copy.
        private void Awake()
        {
            if (_attaching || _original)
                return;

            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
                UnityEngine.Object.Destroy(canvas);
            UnityEngine.Object.Destroy(this);
        }
    }
}
