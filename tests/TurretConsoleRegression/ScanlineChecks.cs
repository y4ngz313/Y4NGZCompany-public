using System;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 U3 R10-R14: the console feed's scanline overlay numbers (pattern, pitch on the real feed, lift).
    internal static class ScanlineChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-U3-R10", "ScanlinePeriodIsFourRows", ScanlinePeriodIsFourRows),
            ("1560-U3-R11", "ScanlinePatternHasOneRestrainedPeakRow", ScanlinePatternHasOneRestrainedPeakRow),
            ("1560-U3-R12", "ScanlineShouldersSoftenWithoutADarkGrid", ScanlineShouldersSoftenWithoutADarkGrid),
            ("1560-U3-R13", "ScanlineTilingGivesOnePeriodPerFourVisibleFeedRows", ScanlineTilingGivesOnePeriodPerFourVisibleFeedRows),
            ("1560-U3-R14", "ScanlineLiftSitsBetweenTheGlassAndTheSight", ScanlineLiftSitsBetweenTheGlassAndTheSight),
        };

        private const int FeedWidth = 512;
        private const int FeedHeight = 384;

        // The tiling the screen computes for a feed of this size: the same FillScale the feed binding uses.
        private static float FeedTilingY(int width, int height)
        {
            TurretConsoleScreenText.FillScale(
                (float)width / height,
                TurretConsoleScreenText.ScreenWidthMetres / TurretConsoleScreenText.ScreenHeightMetres,
                out _, out float scaleY, out _, out _);
            return TurretConsoleScanlines.TilingY(height, scaleY);
        }

        private static void ScanlinePeriodIsFourRows()
        {
            Check.Equal(4, TurretConsoleScanlines.PeriodRows, "period rows");
            for (int row = 0; row < 12; row++)
            {
                Check.Equal(TurretConsoleScanlines.RowAlpha(row % 4), TurretConsoleScanlines.RowAlpha(row), "row " + row + " repeats the pattern");
                Check.Equal(TurretConsoleScanlines.RowAlphaByte(row % 4), TurretConsoleScanlines.RowAlphaByte(row), "row byte " + row + " repeats the pattern");
            }

            Check.Equal(TurretConsoleScanlines.RowAlpha(3), TurretConsoleScanlines.RowAlpha(-1), "negative rows wrap into the period");
        }

        private static void ScanlinePatternHasOneRestrainedPeakRow()
        {
            float peak = 0f;
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
                peak = Math.Max(peak, TurretConsoleScanlines.RowAlpha(row));

            Check.That(peak >= 0.08f && peak <= 0.12f, "peak attenuation is 8 to 12 percent, got " + peak);
            int atPeak = 0;
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
            {
                if (TurretConsoleScanlines.RowAlpha(row) == peak)
                    atPeak++;
            }

            Check.Equal(1, atPeak, "exactly one row per period is at the peak");

            // The 8-bit texture keeps the peak in range, so the quantised overlay is as restrained as the design.
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
            {
                if (TurretConsoleScanlines.RowAlpha(row) != peak)
                    continue;
                float stored = TurretConsoleScanlines.RowAlphaByte(row) / 255f;
                Check.That(stored >= 0.08f && stored <= 0.12f, "stored peak is 8 to 12 percent, got " + stored);
            }
        }

        private static void ScanlineShouldersSoftenWithoutADarkGrid()
        {
            float peak = 0f;
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
                peak = Math.Max(peak, TurretConsoleScanlines.RowAlpha(row));

            int shoulders = 0;
            int clear = 0;
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
            {
                float alpha = TurretConsoleScanlines.RowAlpha(row);
                byte stored = TurretConsoleScanlines.RowAlphaByte(row);
                if (alpha == peak)
                    continue;
                if (alpha > 0f)
                {
                    Check.That(alpha < peak, "a shoulder is softer than the peak row " + row);
                    Check.That(stored > 0, "a shoulder survives 8-bit storage, row " + row);
                    shoulders++;
                }
                else
                {
                    clear++;
                }
            }

            Check.Equal(2, shoulders, "two shoulders per period");
            Check.Equal(1, clear, "one untouched row per period");
            // The peak sits between the shoulders: the dim row is the only one with neighbours on both sides.
            int peakRow = -1;
            for (int row = 0; row < TurretConsoleScanlines.PeriodRows; row++)
            {
                if (TurretConsoleScanlines.RowAlpha(row) == peak)
                    peakRow = row;
            }

            Check.That(TurretConsoleScanlines.RowAlpha(peakRow - 1) > 0f && TurretConsoleScanlines.RowAlpha(peakRow + 1) > 0f, "shoulders flank the peak");
            Check.That(TurretConsoleScanlines.RowAlpha(peakRow - 1) < peak && TurretConsoleScanlines.RowAlpha(peakRow + 1) < peak, "flanks are below the peak");
        }

        private static void ScanlineTilingGivesOnePeriodPerFourVisibleFeedRows()
        {
            // 512x384 (4:3) on the 0.50 x 0.34 m glass (about 1.47:1): the feed fills the width and crops
            // the height, so 384 x scaleY rows are visible.
            TurretConsoleScreenText.FillScale(
                (float)FeedWidth / FeedHeight,
                TurretConsoleScreenText.ScreenWidthMetres / TurretConsoleScreenText.ScreenHeightMetres,
                out _, out float scaleY, out _, out _);
            float visibleRows = FeedHeight * scaleY;
            Check.That(visibleRows < FeedHeight, "the 4:3 feed is cropped vertically on the wider glass");

            float tiling = FeedTilingY(FeedWidth, FeedHeight);
            Check.Near(visibleRows / TurretConsoleScanlines.PeriodRows, tiling, 1e-3f, "one period per four visible feed rows");
            Check.Near(visibleRows, tiling * TurretConsoleScanlines.PeriodRows, 1e-3f, "periods times period rows is the visible rows");

            // A feed already matching the glass shows every row.
            Check.Near(100f, TurretConsoleScanlines.TilingY(400, 1f), 1e-4f, "uncropped feed");
            // Doubling the feed height doubles the number of periods.
            Check.Near(2f * tiling, FeedTilingY(FeedWidth * 2, FeedHeight * 2), 1e-3f, "twice the rows, twice the periods");

            Check.Equal(0f, TurretConsoleScanlines.TilingY(0, 1f), "no rows, no lines");
            Check.Equal(0f, TurretConsoleScanlines.TilingY(-384, 1f), "negative height, no lines");
            Check.Equal(0f, TurretConsoleScanlines.TilingY(384, 0f), "zero fill scale, no lines");
            Check.Equal(0f, TurretConsoleScanlines.TilingY(384, -0.5f), "negative fill scale, no lines");
            Check.Equal(0f, TurretConsoleScanlines.TilingY(384, float.NaN), "NaN fill scale, no lines");
            Check.Equal(0f, TurretConsoleScanlines.TilingY(384, float.PositiveInfinity), "infinite fill scale, no lines");
        }

        private static void ScanlineLiftSitsBetweenTheGlassAndTheSight()
        {
            Check.That(TurretConsoleScanlines.LiftMetres > 0f, "the overlay is in front of the glass");
            Check.That(TurretConsoleScanlines.LiftMetres < TurretConsoleScanlines.SightLiftMetres, "the overlay is behind the sight plane");

            // The overlay is the bowed glass mesh moved forward, so its front-most point is the face centre plus the lift;
            // the sight plane is flat at the face centre plus the sight lift.
            float overlayFront = TurretConsoleScreenText.ScreenFaceCentreZ + TurretConsoleScanlines.LiftMetres;
            float sightPlane = TurretConsoleScreenText.ScreenFaceCentreZ + TurretConsoleScanlines.SightLiftMetres;
            Check.That(overlayFront < sightPlane, "the front-most overlay point is behind the sight plane");
            Check.Near(0.004f, TurretConsoleScanlines.SightLiftMetres, 1e-6f, "the sight lift is the 4 mm of the sight layer");
        }
    }
}
