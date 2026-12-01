using System;
using UnityEngine;
using Y4NGZUI.Themes;
using Y4NGZUI.Themes.Hairline;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// In Hairline's <c>BeltDock</c> the scrolling belt label starts clear of the prefab's warning glyph.
    /// Runs the production <see cref="HairlineContractLook.BeltLabelInset"/> and the ledger entry
    /// <see cref="HairlineContractLook.TrackBeltLabelInset"/> the escalation belt attachment's dock and undock call
    /// (<c>RestoreAll</c> is what undock, theme loss and Dispose run), against a stand-in for Contracted's
    /// <c>TickerViewport</c>. The attachment itself (TMP, Graphic, the dock's <c>Glyph</c> lookup) needs the engine and
    /// is not run here.
    /// </summary>
    internal static class HairlineBeltLabelInsetRows
    {
        // The shipped prefab: the glyph at x 0 and 16 px (21.333 cu) wide, the label 8 px (10.667 cu) after it: the rows'
        // text column, 32 cu.
        private const float GlyphX = 0f;
        private const float GlyphWidth = 64f / 3f;
        private const float StockX = 40f;
        private const float StockY = 3f;
        private const float Tolerance = 0.01f;

        internal static void Run(Action<bool, string> assert)
        {
            LabelStartsClearOfTheGlyphAndHandsBack(assert);
        }

        // ---------------------------------------------------------------- W8-3-BL1

        private static void LabelStartsClearOfTheGlyphAndHandsBack(Action<bool, string> assert)
        {
            var viewport = new Viewport(StockX, StockY);
            var ledger = new HudStockRestoreLedger();

            Track(ledger, viewport, GlyphX, GlyphWidth);
            assert(Near(viewport.OffsetMin.x, 32f) && Near(viewport.OffsetMin.y, StockY),
                $"W8-3-BL1: docked, the viewport's offsetMin must be (32, 3): the glyph's inset, its width and 8 px after it, y kept (got ({viewport.OffsetMin.x:0.###}, {viewport.OffsetMin.y:0.###})).");

            // A refresh re-derives from the stock and writes nothing while the geometry stands.
            int writes = viewport.Writes;
            ledger.ReapplyAll();
            ledger.ReapplyAll();
            assert(viewport.Writes == writes,
                $"W8-3-BL1: a refresh with unchanged glyph geometry must not write the viewport again (writes {viewport.Writes - writes}).");

            // The glyph's geometry changing re-derives from the same stock, not from the written value.
            Track(ledger, viewport, GlyphX, 2f * GlyphWidth);
            float wide = GlyphX + 2f * GlyphWidth + 8f / 0.75f;
            assert(Near(viewport.OffsetMin.x, wide),
                $"W8-3-BL1: a wider glyph must move the label window to its new edge (expected {wide:0.###}, got {viewport.OffsetMin.x:0.###}).");

            int failures = ledger.RestoreAll();
            assert(failures == 0 && Near(viewport.OffsetMin.x, StockX) && Near(viewport.OffsetMin.y, StockY),
                $"W8-3-BL1: undock must hand Contracted's offsetMin (40, 3) back (got ({viewport.OffsetMin.x:0.###}, {viewport.OffsetMin.y:0.###}), failures {failures}).");

            // A dock with no glyph keeps Contracted's own inset, untouched.
            viewport = new Viewport(StockX, StockY);
            ledger = new HudStockRestoreLedger();
            Track(ledger, viewport, GlyphX, 0f);
            assert(Near(viewport.OffsetMin.x, StockX) && Near(viewport.OffsetMin.y, StockY) && viewport.Writes == 0,
                $"W8-3-BL1: a dock with no glyph must leave offsetMin at Contracted's (40, 3) with no write (got {viewport.OffsetMin.x:0.###}, writes {viewport.Writes}).");

            // The inset has no floor at Contracted's: a small glyph puts the label where it ends, 8 px on.
            Track(ledger, viewport, 4f, 6f);
            float small = 4f + 6f + 8f / 0.75f;
            assert(Near(viewport.OffsetMin.x, small) && small < StockX,
                $"W8-3-BL1: a glyph ending inside Contracted's inset must still set the label {small:0.###} cu in, not floor it at the stock inset (got {viewport.OffsetMin.x:0.###}).");
        }

        private static void Track(HudStockRestoreLedger ledger, Viewport viewport, float glyphX, float glyphWidth) =>
            HairlineContractLook.TrackBeltLabelInset(ledger, viewport,
                () => viewport.OffsetMin,
                value =>
                {
                    viewport.OffsetMin = value;
                    viewport.Writes++;
                },
                () => true, glyphX, glyphWidth);

        private static bool Near(float a, float b) => MathF.Abs(a - b) <= Tolerance;

        /// <summary>Contracted's <c>TickerViewport</c> rect: its <c>offsetMin</c> and how often it was written.</summary>
        private sealed class Viewport
        {
            internal Viewport(float x, float y)
            {
                OffsetMin = new Vector2(x, y);
            }

            internal Vector2 OffsetMin;
            internal int Writes;
        }
    }
}
