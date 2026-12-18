using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Mico.App.Shell;

/// <summary>The animated 16-bit MICO logo of the header (ui.js logo()): 51x16 pixels, a shine sweep and sparks, 30 fps.</summary>
public sealed class MicoLogo : Image
{
    const int Wd = 51, Ht = 16;
    static readonly Dictionary<char, string[]> L = new()
    {
        ['M'] = ["11000000011", "11100000111", "11110001111", "11011011011", "11001110011", "11000100011", "11000000011", "11000000011", "11000000011"],
        ['I'] = ["111111", "001100", "001100", "001100", "001100", "001100", "001100", "001100", "111111"],
        ['C'] = ["001111110", "011111111", "111000011", "110000000", "110000000", "110000000", "111000011", "011111111", "001111110"],
        ['O'] = ["001111100", "011111110", "111000111", "110000011", "110000011", "110000011", "111000111", "011111110", "001111100"],
    };
    static readonly Dictionary<char, uint[]> GR = new()
    {
        ['M'] = [0xffe0f0, 0xff8cc4, 0xff4596, 0xe0206f, 0xa8104f], ['I'] = [0xfff6c0, 0xffdf55, 0xffb21e, 0xf08800, 0xb35a00],
        ['C'] = [0xddffd6, 0x82ff90, 0x2fe46c, 0x14a64e, 0x0a6e36], ['O'] = [0xd8f6ff, 0x74dcff, 0x2fa8ff, 0x1a6fe0, 0x1444a6],
    };
    readonly (char ch, int y)?[] mask = new (char, int)?[Wd * Ht];
    readonly WriteableBitmap bmp = new(Wd, Ht, 96, 96, PixelFormats.Bgra32, null);
    readonly uint[] px = new uint[Wd * Ht];
    readonly List<(int x, int y, int life)> sparks = [];
    readonly Random rnd = new();
    int t;

    public MicoLogo()
    {
        var x0 = 5;
        foreach (var ch in "MICO")
        {
            var rows = L[ch];
            for (var y = 0; y < rows.Length; y++)
                for (var x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '1') mask[(y + 3) * Wd + x0 + x] = (ch, y);
            x0 += rows[0].Length + 2;
        }
        Source = bmp;
        Height = 40;
        Width = 40.0 * Wd / Ht;
        Stretch = Stretch.Fill;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, Opacity = 0.35, BlurRadius = 0, ShadowDepth = 3, Direction = 270 };
        Cursor = System.Windows.Input.Cursors.Hand;
        ToolTip = "MICO";
        Draw();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => { if (IsVisible) Draw(); };
        timer.Start();
    }

    (char ch, int y)? At(int x, int y) => x >= 0 && y >= 0 && x < Wd && y < Ht ? mask[y * Wd + x] : null;

    void Put(int x, int y, uint rgb, double a = 1)
    {
        if (x < 0 || y < 0 || x >= Wd || y >= Ht) return;
        if (a >= 1) { px[y * Wd + x] = 0xFF000000 | rgb; return; }
        // source-over on what is there (the sparks' soft tips)
        var d = px[y * Wd + x];
        double da = (d >> 24) / 255.0, oa = a + da * (1 - a);
        uint Ch(int s) => (uint)Math.Round((((rgb >> s) & 255) * a + ((d >> s) & 255) * da * (1 - a)) / Math.Max(oa, 1e-6));
        px[y * Wd + x] = (uint)Math.Round(oa * 255) << 24 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    void Draw()
    {
        t++;
        Array.Clear(px);
        for (var y = 0; y < Ht; y++)
            for (var x = 0; x < Wd; x++)
            {
                if (At(x, y) != null) continue;
                if (At(x - 1, y - 1) != null || At(x - 1, y - 2) != null) Put(x, y, 0x12082a);     // drop shadow
                if (At(x - 1, y) != null || At(x + 1, y) != null || At(x, y - 1) != null || At(x, y + 1) != null) Put(x, y, 0x1a0f33);
            }
        var g = (t * 0.9) % 110 - 25;
        for (var y = 0; y < Ht; y++)
            for (var x = 0; x < Wd; x++)
            {
                if (At(x, y) is not { } p) continue;
                var col = GR[p.ch][Math.Min(4, p.y * 5 / 9)];
                if (At(x, y - 1) == null) col = GR[p.ch][0];                 // highlight on top edges
                var d = x + y * 0.7 - g;
                if (d >= 0 && d < 2.2) col = 0xffffff;
                else if (d >= 3.5 && d < 4.4) col = 0xfff8d8;
                Put(x, y, col);
            }
        if (rnd.NextDouble() < 0.08 && sparks.Count < 3)
        {
            int x, y, n = 0;
            do { x = 4 + rnd.Next(43); y = 2 + rnd.Next(11); n++; } while (At(x, y) == null && n < 30);
            sparks.Add((x, y, 12));
        }
        for (var i = 0; i < sparks.Count; i++)
        {
            var s = sparks[i];
            var k = s.life > 8 ? 12 - s.life : s.life > 4 ? 4 : s.life;
            Put(s.x, s.y, 0xfffbe6);
            if (k >= 2) { for (var j = -1; j <= 1; j++) { Put(s.x + j, s.y, 0xfffbe6); Put(s.x, s.y + j, 0xfffbe6); } }
            if (k >= 4) { Put(s.x - 2, s.y, 0xfffbe6, 0.6); Put(s.x + 2, s.y, 0xfffbe6, 0.6); Put(s.x, s.y - 2, 0xfffbe6, 0.6); Put(s.x, s.y + 2, 0xfffbe6, 0.6); }
            sparks[i] = s with { life = s.life - 1 };
        }
        sparks.RemoveAll(s => s.life <= 0);
        bmp.WritePixels(new System.Windows.Int32Rect(0, 0, Wd, Ht), px, Wd * 4, 0);
    }
}
