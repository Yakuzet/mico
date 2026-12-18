using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.Core;

namespace Mico.App.Library;

/// <summary>A small ARGB canvas with the few 2D-canvas calls ui.js uses for generated box art.</summary>
public sealed class PixelCanvas
{
    public readonly int W, H;
    public readonly uint[] Px;
    public PixelCanvas(int w, int h) { W = w; H = h; Px = new uint[w * h]; }

    public static uint Rgb((byte R, byte G, byte B) c) => 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B;
    public static uint Rgba(byte r, byte g, byte b, double a) => (uint)Math.Round(a * 255) << 24 | (uint)r << 16 | (uint)g << 8 | b;

    void Blend(int i, uint c)
    {
        var a = c >> 24;
        if (a == 255) { Px[i] = c; return; }
        if (a == 0) return;
        var d = Px[i];
        uint Ch(int sh) => (((c >> sh) & 255) * a + ((d >> sh) & 255) * (255 - a) + 127) / 255;
        var da = d >> 24;
        Px[i] = Math.Max(da, a) << 24 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    public void FillRect(int x, int y, int w, int h, uint c)
    {
        int x0 = Math.Max(0, x), y0 = Math.Max(0, y), x1 = Math.Min(W, x + w), y1 = Math.Min(H, y + h);
        for (var yy = y0; yy < y1; yy++) for (var xx = x0; xx < x1; xx++) Blend(yy * W + xx, c);
    }

    /// <summary>drawImage(src, sx, sy, sw, sh, dx, dy, dw, dh); smooth = imageSmoothingEnabled (bilinear).</summary>
    public void DrawImage(PixelCanvas s, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh, bool smooth = false)
    {
        for (var y = 0; y < dh; y++)
        {
            var ty = dy + y; if (ty < 0 || ty >= H) continue;
            for (var x = 0; x < dw; x++)
            {
                var tx = dx + x; if (tx < 0 || tx >= W) continue;
                if (!smooth)
                {
                    int u = sx + (int)((x + 0.5) * sw / dw), v = sy + (int)((y + 0.5) * sh / dh);
                    if (u >= 0 && v >= 0 && u < s.W && v < s.H) Blend(ty * W + tx, s.Px[v * s.W + u]);
                    continue;
                }
                // bilinear at the pixel centre, like a canvas with imageSmoothingQuality 'low' (Chrome)
                double fu = sx + (x + 0.5) * sw / dw - 0.5, fv = sy + (y + 0.5) * sh / dh - 0.5;
                int u0 = (int)Math.Floor(fu), v0 = (int)Math.Floor(fv);
                double tu = fu - u0, tv = fv - v0;
                uint At(int u, int v) => s.Px[Math.Clamp(v, sy, sy + sh - 1) * s.W + Math.Clamp(u, sx, sx + sw - 1)];
                uint p00 = At(u0, v0), p10 = At(u0 + 1, v0), p01 = At(u0, v0 + 1), p11 = At(u0 + 1, v0 + 1);
                uint Ch(int sh8) => (uint)Math.Round(((p00 >> sh8 & 255) * (1 - tu) + (p10 >> sh8 & 255) * tu) * (1 - tv) + ((p01 >> sh8 & 255) * (1 - tu) + (p11 >> sh8 & 255) * tu) * tv);
                Px[ty * W + tx] = 0xFF000000u | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
            }
        }
    }

    public BitmapSource ToBitmap()
    {
        var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, Px, W * 4);
        b.Freeze();
        return b;
    }

    public static PixelCanvas FromFramebuffer(uint[] argb, int w, int h)
    {
        var c = new PixelCanvas(w, h);
        for (var i = 0; i < c.Px.Length && i < argb.Length; i++) c.Px[i] = argb[i] | 0xFF000000u;
        return c;
    }
}

/// <summary>
/// The 5x7 pixel font and the generated box art (front, back, spine, label) ui.js makes for carts
/// without cart.json art, plus the screenshots it takes by running the cart. Same pixels as genArt().
/// </summary>
public static class PixelArt
{
    static readonly Dictionary<char, int[]> FONT = new()
    {
        ['A'] = [14, 17, 17, 31, 17, 17, 17], ['B'] = [30, 17, 17, 30, 17, 17, 30], ['C'] = [14, 17, 16, 16, 16, 17, 14], ['D'] = [30, 17, 17, 17, 17, 17, 30],
        ['E'] = [31, 16, 16, 30, 16, 16, 31], ['F'] = [31, 16, 16, 30, 16, 16, 16], ['G'] = [14, 17, 16, 23, 17, 17, 15], ['H'] = [17, 17, 17, 31, 17, 17, 17],
        ['I'] = [14, 4, 4, 4, 4, 4, 14], ['J'] = [7, 2, 2, 2, 2, 18, 12], ['K'] = [17, 18, 20, 24, 20, 18, 17], ['L'] = [16, 16, 16, 16, 16, 16, 31],
        ['M'] = [17, 27, 21, 21, 17, 17, 17], ['N'] = [17, 17, 25, 21, 19, 17, 17], ['O'] = [14, 17, 17, 17, 17, 17, 14], ['P'] = [30, 17, 17, 30, 16, 16, 16],
        ['Q'] = [14, 17, 17, 17, 21, 18, 13], ['R'] = [30, 17, 17, 30, 20, 18, 17], ['S'] = [15, 16, 16, 14, 1, 1, 30], ['T'] = [31, 4, 4, 4, 4, 4, 4],
        ['U'] = [17, 17, 17, 17, 17, 17, 14], ['V'] = [17, 17, 17, 17, 17, 10, 4], ['W'] = [17, 17, 17, 21, 21, 21, 10], ['X'] = [17, 17, 10, 4, 10, 17, 17],
        ['Y'] = [17, 17, 10, 4, 4, 4, 4], ['Z'] = [31, 1, 2, 4, 8, 16, 31],
        ['0'] = [14, 17, 19, 21, 25, 17, 14], ['1'] = [4, 12, 4, 4, 4, 4, 14], ['2'] = [14, 17, 1, 2, 4, 8, 31], ['3'] = [31, 2, 4, 2, 1, 17, 14],
        ['4'] = [2, 6, 10, 18, 31, 2, 2], ['5'] = [31, 16, 30, 1, 1, 17, 14], ['6'] = [6, 8, 16, 30, 17, 17, 14], ['7'] = [31, 1, 2, 4, 8, 8, 8],
        ['8'] = [14, 17, 17, 14, 17, 17, 14], ['9'] = [14, 17, 17, 15, 1, 2, 12],
        [' '] = [0, 0, 0, 0, 0, 0, 0], ['!'] = [4, 4, 4, 4, 4, 0, 4], ['?'] = [14, 17, 1, 2, 4, 0, 4], ['.'] = [0, 0, 0, 0, 0, 12, 12],
        [','] = [0, 0, 0, 0, 12, 4, 8], [':'] = [0, 12, 12, 0, 12, 12, 0], ['-'] = [0, 0, 0, 31, 0, 0, 0], ['\''] = [4, 4, 8, 0, 0, 0, 0],
        ['/'] = [1, 1, 2, 4, 8, 16, 16], ['+'] = [0, 4, 4, 31, 4, 4, 0], ['&'] = [12, 18, 20, 8, 21, 18, 13], ['('] = [2, 4, 8, 8, 8, 4, 2],
        [')'] = [8, 4, 2, 2, 2, 4, 8], ['#'] = [10, 10, 31, 10, 31, 10, 10], ['_'] = [0, 0, 0, 0, 0, 0, 31],
    };

    static uint P(int i) => PixelCanvas.Rgb(Hw.PALETTE_RGB[i]);
    /// <summary>hueCol(h, l): palette entry 4 + h*5 + l.</summary>
    public static uint HueCol(int h, int l) => P(4 + h * 5 + l);
    public static Color HueColor(int h, int l) { var c = Hw.PALETTE_RGB[4 + h * 5 + l]; return Color.FromRgb(c.R, c.G, c.B); }

    static int TextW(string s, int k = 1) => (s.Length * 6 - 1) * k;

    // rot: the canvas is turned -90 degrees around (x, y) (ctx.translate(x, y); ctx.rotate(-PI/2))
    static void Glyphs(PixelCanvas c, string str, int x, int y, uint col, int k, (int X, int Y)? rot)
    {
        var n = 0;
        foreach (var ch0 in str.ToUpperInvariant())
        {
            var g = FONT.TryGetValue(ch0, out var gg) ? gg : FONT['?'];
            for (var r = 0; r < 7; r++)
                for (var b = 0; b < 5; b++)
                    if ((g[r] >> (4 - b) & 1) != 0)
                    {
                        int u = x + (n * 6 + b) * k, v = y + r * k;
                        if (rot is { } o) c.FillRect(o.X + v, o.Y - u - k, k, k, col);
                        else c.FillRect(u, v, k, k, col);
                    }
            n++;
        }
    }

    static void PText(PixelCanvas c, string str, int x, int y, uint col, int k = 1, bool center = false, uint? shadow = null, uint? outline = null, int ow = 1, (int, int)? rot = null)
    {
        if (center) x = (int)Math.Floor(x - TextW(str, k) / 2.0 + 0.5);
        if (shadow is { } s) Glyphs(c, str, x + k, y + k, s, k, rot);
        if (outline is { } o)
            foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (-1, 1), (1, -1) })
                Glyphs(c, str, x + dx * ow, y + dy * ow, o, k, rot);
        Glyphs(c, str, x, y, col, k, rot);
    }

    static List<string> Wrap(string str, int cols)
    {
        var o = new List<string>();
        var line = "";
        foreach (var w in str.Split((char[])[' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            if ((line + " " + w).Trim().Length > cols) { if (line.Length > 0) o.Add(line); line = w; }
            else line = (line + " " + w).Trim();
        }
        if (line.Length > 0) o.Add(line);
        return o;
    }

    static string Cut(string s, int n) => s.Length > n ? s[..n] : s;

    static void BrandBand(PixelCanvas c, int w)
    {
        c.FillRect(0, 0, w, 15, P(0)); c.FillRect(0, 15, w, 1, P(1));
        int[] hs = [0, 2, 4, 7, 9];
        for (var k = 0; k < hs.Length; k++) for (var j = 0; j < 15; j++) c.FillRect(w - 44 + k * 7 + ((15 - j) >> 1), j, 5, 1, HueCol(hs[k], 2));
        PText(c, "MICO", 5, 4, P(3), 1, shadow: HueCol(7, 1));
    }

    /// <summary>Runs a cart in a private machine (no boot logo) and photographs frames 75 and 210 (button 2 held after frame 100).</summary>
    public static List<PixelCanvas> AutoShots(byte[] rom)
    {
        var o = new List<PixelCanvas>();
        int[] at = [75, 210];
        try
        {
            var m = CoreBridge.NewMachine(rom);
            if (m == null) return o;
            for (var f = 0; f <= at[^1]; f++)
            {
                m.Buttons = f > 100 ? 2 : 0;
                m.RunFrame();
                if (m.Error) break;
                if (at.Contains(f)) o.Add(PixelCanvas.FromFramebuffer(m.Screen(), Hw.W, Hw.H));
            }
        }
        catch { }
        return o;
    }

    public sealed record Art(BitmapSource Front, BitmapSource Back, BitmapSource Spine, BitmapSource Label);

    public static Art Generate(int h, string titleIn, string? developer, string? description, string? tagline, List<PixelCanvas> shots)
    {
        var title = titleIn.ToUpperInvariant();
        var dev = Cut((developer ?? "").ToUpperInvariant(), 18);
        var tk = title.Length <= 5 ? 4 : title.Length <= 7 ? 3 : title.Length <= 11 ? 2 : 1;
        // front
        var c = new PixelCanvas(150, 225);
        for (var y = 0; y < 225; y++) c.FillRect(0, y, 150, 1, HueCol(h, Math.Min(4, (int)Math.Floor(y / 225.0 * 4.99))));
        for (var y = 18; y < 210; y += 6) for (var x = (y % 12) / 2; x < 150; x += 12) c.FillRect(x, y, 2, 2, PixelCanvas.Rgba(255, 255, 255, .08));
        BrandBand(c, 150);
        PText(c, Cut(title, 24), 75, 26, P(3), tk, center: true, outline: P(0), ow: tk > 1 ? 2 : 1, shadow: HueCol(h, 0));
        if (shots.Count > 0)
        {
            var y0 = 40 + tk * 7;
            c.FillRect(13, y0 + 2, 128, 107, P(0)); c.FillRect(9, y0 - 2, 128, 107, P(3));
            c.DrawImage(shots[0], 32, 25, 124, 103, 11, y0, 124, 103);
        }
        c.FillRect(0, 211, 150, 14, P(0)); PText(c, dev, 5, 215, P(3));
        var front = c.ToBitmap();
        // back
        c = new PixelCanvas(150, 225);
        for (var y = 0; y < 225; y++) c.FillRect(0, y, 150, 1, y < 112 ? HueCol(h, 0) : P(0));
        BrandBand(c, 150);
        PText(c, Cut(title, 12), 75, 21, P(3), 2, center: true, outline: P(0));
        var yy = 42;
        var desc = !string.IsNullOrEmpty(description) ? description : !string.IsNullOrEmpty(tagline) ? tagline : "A GAME FOR THE MICO MINI ENTERTAINMENT COMPUTER.";
        foreach (var line in Wrap(desc.ToUpperInvariant(), 23).Take(7)) { PText(c, line, 6, yy, P(3)); yy += 9; }
        yy += 4;
        for (var k = 0; k < Math.Min(2, shots.Count); k++)
        {
            var x = 8 + k * 70;
            c.FillRect(x - 1, yy - 1, 66, 55, P(3));
            c.DrawImage(shots[k], 0, 0, shots[k].W, shots[k].H, x, yy, 64, 53, smooth: true);
        }
        c.FillRect(6, 195, 40, 16, P(3));
        for (var k = 0; k < 34; k++) if ((k * 7 + (k >> 2)) % 3 != 0) c.FillRect(9 + k, 197, 1, 10, P(0));
        PText(c, "MICO", 112, 200, P(3));
        var back = c.ToBitmap();
        // spine
        c = new PixelCanvas(24, 225);
        for (var y = 0; y < 225; y++) c.FillRect(0, y, 24, 1, HueCol(h, 1 + (int)Math.Floor(y / 225.0 * 3)));
        c.FillRect(0, 0, 24, 30, P(0));
        int[] hs = [0, 2, 4, 7, 9];
        for (var k = 0; k < hs.Length; k++) c.FillRect(3 + k * 4, 22, 3, 3, HueCol(hs[k], 2));
        PText(c, "MICO", 0, 0, P(3), rot: (8, 27));
        PText(c, Cut(title, 13), 0, 0, P(3), 2, outline: P(0), rot: (5, 205));
        var spine = c.ToBitmap();
        // label
        c = new PixelCanvas(80, 60);
        if (shots.Count > 0) c.DrawImage(shots[0], 56, 40, 80, 60, 0, 0, 80, 60); else c.FillRect(0, 0, 80, 60, HueCol(h, 2));
        c.FillRect(0, 0, 80, 60, PixelCanvas.Rgba(0, 0, 0, .35));
        var lk = title.Length <= 6 ? 2 : 1;
        PText(c, Cut(title, 13), 40, 24 - lk * 3, P(3), lk, center: true, outline: P(0));
        var label = c.ToBitmap();
        return new Art(front, back, spine, label);
    }
}
