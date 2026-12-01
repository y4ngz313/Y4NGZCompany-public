using System;
using System.IO;
using System.Text;
using Y4NGZCompany.ShipSystems.Surveillance;

// Test-only consumer of the production contours. This is primitive/style evidence,
// not a substitute for Unity mesh/material/TMP composition or the live radar camera.
internal sealed class RadarRaster
{
    internal static readonly RadarColor Background = new RadarColor(43, 57, 62);
    internal readonly int Width;
    internal readonly int Height;
    internal readonly int[] Pixels;
    private RadarPoint[] _transformed = new RadarPoint[32];

    internal RadarRaster(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new int[width * height];
        Clear();
    }

    internal void Clear() => Array.Fill(Pixels, Pack(Background));
    internal static int Pack(RadarColor color) => (color.R << 16) | (color.G << 8) | color.B;
    internal int Pixel(int x, int y) => Pixels[y * Width + x];

    internal static RadarColor Composite(RadarColor foreground, RadarColor background)
    {
        int alpha = foreground.A;
        return new RadarColor(
            (byte)((foreground.R * alpha + background.R * (255 - alpha) + 127) / 255),
            (byte)((foreground.G * alpha + background.G * (255 - alpha) + 127) / 255),
            (byte)((foreground.B * alpha + background.B * (255 - alpha) + 127) / 255));
    }

    private void SetPixel(int x, int y, RadarColor color)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return;
        int index = y * Width + x;
        if (color.A == 255)
        {
            Pixels[index] = Pack(color);
            return;
        }
        int old = Pixels[index];
        Pixels[index] = Pack(Composite(color, new RadarColor((byte)(old >> 16), (byte)(old >> 8), (byte)old)));
    }

    internal void DrawGlyph(RadarMarkerKind kind, float x, float y, float radius, RadarColor color, float radians = 0f)
    {
        RadarContour[] contours = RadarMarkerStyle.GetContours(kind);
        // Draw every dark backing before any foreground so crossing circuit traces
        // retain their colored junctions. Contour coordinates remain source-owned.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < contours.Length; i++)
                DrawContour(contours[i].Points, contours[i].Mode, contours[i].Closed,
                    x, y, radius, radians, color, pass == 0);
    }

    internal void DrawPath(RadarPoint[] points, RadarContourMode mode, bool closed,
        float x, float y, float radius, RadarColor color, float radians = 0f)
    {
        DrawContour(points, mode, closed, x, y, radius, radians, color, true);
        DrawContour(points, mode, closed, x, y, radius, radians, color, false);
    }

    private void DrawContour(RadarPoint[] points, RadarContourMode mode, bool closed,
        float x, float y, float radius, float radians, RadarColor color, bool backing)
    {
        if (_transformed.Length < points.Length) Array.Resize(ref _transformed, points.Length);
        float cosine = (float)Math.Cos(radians), sine = (float)Math.Sin(radians);
        float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            float px = x + radius * (points[i].X * cosine - points[i].Y * sine);
            float py = y - radius * (points[i].X * sine + points[i].Y * cosine);
            _transformed[i] = new RadarPoint(px, py);
            minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
            minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
        }
        float edge = mode == RadarContourMode.Stroke ? RadarMarkerStyle.StrokePixels * 0.5f : 0f;
        if (backing) edge += RadarMarkerStyle.OutlinePixels;
        float edgeSquared = edge * edge;
        int left = Math.Max(0, (int)Math.Floor(minX - edge));
        int right = Math.Min(Width - 1, (int)Math.Ceiling(maxX + edge));
        int top = Math.Max(0, (int)Math.Floor(minY - edge));
        int bottom = Math.Min(Height - 1, (int)Math.Ceiling(maxY + edge));
        for (int py = top; py <= bottom; py++)
            for (int px = left; px <= right; px++)
            {
                float sampleX = px + 0.5f, sampleY = py + 0.5f;
                bool covered = mode == RadarContourMode.Fill && Inside(sampleX, sampleY, points.Length);
                if (!covered && edge > 0f)
                {
                    int segments = closed ? points.Length : points.Length - 1;
                    for (int i = 0; i < segments; i++)
                    {
                        RadarPoint a = _transformed[i], b = _transformed[(i + 1) % points.Length];
                        float dx = b.X - a.X, dy = b.Y - a.Y;
                        float lengthSquared = dx * dx + dy * dy;
                        float t = lengthSquared == 0f ? 0f : Math.Clamp(((sampleX - a.X) * dx + (sampleY - a.Y) * dy) / lengthSquared, 0f, 1f);
                        float ex = sampleX - (a.X + t * dx), ey = sampleY - (a.Y + t * dy);
                        if (ex * ex + ey * ey <= edgeSquared) { covered = true; break; }
                    }
                }
                if (covered) SetPixel(px, py, backing ? RadarMarkerStyle.Outline : color);
            }
    }

    private bool Inside(float x, float y, int count)
    {
        bool inside = false;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            RadarPoint a = _transformed[i], b = _transformed[j];
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    internal void DrawPlayer(float x, float y, float radius, int health, int floorDelta, bool highlighted, string name,
        bool marked = false, float markPulse = 1f)
    {
        bool otherFloor = floorDelta != 0;
        RadarMarkerKind kind = otherFloor ? RadarMarkerKind.PlayerOtherFloor : RadarMarkerKind.Player;
        if (highlighted)
            DrawGlyph(RadarMarkerKind.PlayerOtherFloor, x, y,
                radius + RadarMarkerStyle.OutlinePixels + RadarMarkerStyle.StrokePixels, RadarMarkerStyle.Highlight);
        // The body is crew yellow at every health; only the inner core carries health or a mark.
        DrawGlyph(kind, x, y, radius, RadarMarkerStyle.GetColor(kind));
        if (RadarMarkerStyle.HasPlayerCore(otherFloor, marked))
            DrawGlyph(RadarMarkerKind.Player, x, y, RadarMarkerStyle.ResolvePlayerCoreRadius(radius, markPulse),
                RadarMarkerStyle.ResolvePlayerCoreColor(health, marked));
        if (!otherFloor)
            DrawPath(RadarMarkerStyle.FacingWedge, RadarContourMode.Fill, true, x, y, radius, RadarMarkerStyle.Facing);
        else
            DrawPath(RadarMarkerStyle.FloorChevron, RadarContourMode.Stroke, false,
                x + radius * 1.8f, y, radius, RadarMarkerStyle.OtherFloor, floorDelta > 0 ? 0f : (float)Math.PI);
        DrawLabel(x, y, radius, name, highlighted);
    }

    internal void DrawLabel(float x, float y, float radius, string text, bool highlighted = false)
    {
        int count = Math.Min(text.Length, RadarMarkerStyle.LabelMaxChars);
        if (count == 0) return;
        int textWidth = count * 6 - 1;
        float halfWidth = textWidth * 0.5f + RadarMarkerStyle.PillPaddingPixels;
        float halfHeight = 3.5f + RadarMarkerStyle.PillPaddingPixels;
        float centerY = y + RadarMarkerStyle.LabelOffsetPixels(radius, highlighted);
        float corner = Math.Min(halfHeight, RadarMarkerStyle.PillPaddingPixels);
        for (int py = (int)Math.Floor(centerY - halfHeight); py <= (int)Math.Ceiling(centerY + halfHeight); py++)
            for (int px = (int)Math.Floor(x - halfWidth); px <= (int)Math.Ceiling(x + halfWidth); px++)
            {
                float dx = Math.Max(0f, Math.Abs(px + 0.5f - x) - (halfWidth - corner));
                float dy = Math.Max(0f, Math.Abs(py + 0.5f - centerY) - (halfHeight - corner));
                if (dx * dx + dy * dy <= corner * corner) SetPixel(px, py, RadarMarkerStyle.LabelPill);
            }
        DrawText((int)Math.Round(x - textWidth * 0.5f), (int)Math.Round(centerY - 3.5f), text, RadarMarkerStyle.LabelText, 1, count);
    }

    // A small diagnostic font, not TMP or a claimed match for the game's font.
    internal void DrawText(int x, int y, string text, RadarColor color, int scale = 1, int count = int.MaxValue)
    {
        count = Math.Min(text.Length, count);
        for (int i = 0; i < count; i++)
        {
            string rows = FontRows(char.ToUpperInvariant(text[i]));
            for (int row = 0; row < 7; row++)
                for (int column = 0; column < 5; column++)
                    if (rows[row * 5 + column] == '1')
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                                SetPixel(x + (i * 6 + column) * scale + sx, y + row * scale + sy, color);
        }
    }

    private static string FontRows(char value)
    {
        switch (value)
        {
            case 'A': return "01110100011000111111100011000110001";
            case 'B': return "11110100011000111110100011000111110";
            case 'C': return "01111100001000010000100001000001111";
            case 'D': return "11110100011000110001100011000111110";
            case 'E': return "11111100001000011110100001000011111";
            case 'F': return "11111100001000011110100001000010000";
            case 'G': return "01111100001000010111100011000101111";
            case 'H': return "10001100011000111111100011000110001";
            case 'I': return "11111001000010000100001000010011111";
            case 'J': return "00111000100001000010000101001001100";
            case 'K': return "10001100101010011000101001001010001";
            case 'L': return "10000100001000010000100001000011111";
            case 'M': return "10001110111010110101100011000110001";
            case 'N': return "10001110011010110011100011000110001";
            case 'O': return "01110100011000110001100011000101110";
            case 'P': return "11110100011000111110100001000010000";
            case 'Q': return "01110100011000110001101011001001101";
            case 'R': return "11110100011000111110101001001010001";
            case 'S': return "01111100001000001110000010000111110";
            case 'T': return "11111001000010000100001000010000100";
            case 'U': return "10001100011000110001100011000101110";
            case 'V': return "10001100011000110001100010101000100";
            case 'W': return "10001100011000110101101011101110001";
            case 'X': return "10001100010101000100010101000110001";
            case 'Y': return "10001100010101000100001000010000100";
            case 'Z': return "11111000010001000100010001000011111";
            case '0': return "01110100011001110101110011000101110";
            case '1': return "00100011000010000100001000010001110";
            case '2': return "01110100010000100010001000100011111";
            case '3': return "11110000010000101110000010000111110";
            case '4': return "00010001100101010010111110001000010";
            case '5': return "11111100001000011110000010000111110";
            case '6': return "01110100001000011110100011000101110";
            case '7': return "11111000010001000100010000100001000";
            case '8': return "01110100011000101110100011000101110";
            case '9': return "01110100011000101111000010000101110";
            case '-': return "00000000000000011111000000000000000";
            case '.': return "00000000000000000000000000011000110";
            case '/': return "00001000010001000100010001000010000";
            case ':': return "00000001000010000000001000010000000";
            case ' ': return "00000000000000000000000000000000000";
            default: return "01110100010001000100001000000000100";
        }
    }

    internal void WritePpm(string path)
    {
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
        using var stream = File.Create(fullPath);
        byte[] header = Encoding.ASCII.GetBytes("P6\n" + Width + " " + Height + "\n255\n");
        stream.Write(header);
        byte[] row = new byte[Width * 3];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int pixel = Pixel(x, y);
                row[x * 3] = (byte)(pixel >> 16);
                row[x * 3 + 1] = (byte)(pixel >> 8);
                row[x * 3 + 2] = (byte)pixel;
            }
            stream.Write(row);
        }
    }
}
