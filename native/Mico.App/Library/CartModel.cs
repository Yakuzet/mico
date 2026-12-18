using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Mico.App.Library;

/// <summary>
/// The 3D cartridge (index.html .cart3d: 210 x 236 x 30 CSS pixels) as a WPF model in CSS units, centred
/// on the origin: label face towards +z, the end with the title banner on top, the connector at the bottom.
/// Used inside the Library boxes. (Home has its own Controls/CartVisual.)
/// </summary>
public static class CartModel
{
    public const double CW = 210, CH = 236, THICK = 30;
    static readonly Dictionary<string, (BitmapSource face, BitmapSource end, BitmapSource side, BitmapSource bot)> cache = [];
    public static readonly FontFamily Ui = new("Trebuchet MS, Segoe UI");

    public static Model3DGroup Build(GameInfo i)
    {
        var key = i.Name + "|" + i.Title + "|" + i.Shell + "|" + i.Accent + "|" + i.Label.GetHashCode() + "|" + i.Side?.GetHashCode();
        if (!cache.TryGetValue(key, out var t)) cache[key] = t = (Face(i), End(i), Side(i.Shell, i.Side), Bottom(i.Shell));
        var g = new Model3DGroup();
        var o = Css3D.Translate(-CW / 2, -CH / 2);        // the cart's own box, centred on the origin
        var back = Css3D.Mat(Css3D.Mix(i.Shell, .8, Colors.Black));
        g.Children.Add(Css3D.Rect(CW, CH, back, Css3D.Css(o, Css3D.Element(0, 0, CW / 2, CH / 2, Css3D.RotateY(180), Css3D.TranslateZ(15)))));
        g.Children.Add(Css3D.Rect(CW, 30, Css3D.Mat(t.bot), Css3D.Css(o, Css3D.Element(0, CH - 30 + 15, CW / 2, 15, Css3D.RotateX(-90)))));
        g.Children.Add(Css3D.Rect(30, CH, Css3D.Mat(t.side), Css3D.Css(o, Css3D.Element(-15, 0, 15, CH / 2, Css3D.RotateY(-90)))));
        g.Children.Add(Css3D.Rect(30, CH, Css3D.Mat(t.side), Css3D.Css(o, Css3D.Element(CW - 30 + 15, 0, 15, CH / 2, Css3D.RotateY(90)))));
        g.Children.Add(Css3D.Rect(CW, 30, Css3D.Mat(t.end), Css3D.Css(o, Css3D.Element(0, -15, CW / 2, 15, Css3D.RotateX(90), Css3D.RotateZ(180)))));
        g.Children.Add(Css3D.Rect(CW, CH, Css3D.Mat(t.face), Css3D.Css(o, Css3D.Element(0, 0, CW / 2, CH / 2, Css3D.TranslateZ(15)))));
        return g;
    }

    static readonly Random rnd = new(7);
    /// <summary>The page's --grain (fractal noise, multiplied) as a few dark specks.</summary>
    public static void Grain(DrawingContext dc, double w, double h, double strength)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var n = 0; n < w * h / 9; n++)
            {
                double x = rnd.NextDouble() * w, y = rnd.NextDouble() * h;
                c.BeginFigure(new Point(x, y), true, true);
                c.LineTo(new Point(x + 1, y), false, false); c.LineTo(new Point(x + 1, y + 1), false, false); c.LineTo(new Point(x, y + 1), false, false);
            }
        g.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(255 * strength), 40, 30, 20)), null, g);
    }

    public static void Text(DrawingContext dc, string s, double size, FontWeight weight, Brush fg, double x, double y, double spacing = 0, TextAlignment align = TextAlignment.Left, double maxW = double.MaxValue, FontStyle? style = null, FontFamily? font = null, Brush? shadow = null)
    {
        var tf = new Typeface(font ?? Ui, style ?? FontStyles.Normal, weight, FontStretches.Normal);
        var glyphs = new List<(FormattedText t, double w)>();
        double total = 0;
        foreach (var ch in s)
        {
            var ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, fg, 1.0);
            var w = ch == ' ' ? ft.WidthIncludingTrailingWhitespace : ft.WidthIncludingTrailingWhitespace;
            glyphs.Add((ft, w)); total += w + spacing;
        }
        total -= spacing;
        if (total > maxW && maxW < double.MaxValue)
        {
            // CSS text-overflow: ellipsis
            while (glyphs.Count > 1 && total > maxW) { total -= glyphs[^1].w + spacing; glyphs.RemoveAt(glyphs.Count - 1); }
            var e = new FormattedText("…", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, fg, 1.0);
            glyphs.Add((e, e.Width)); total += e.Width + spacing;
        }
        var cx = align == TextAlignment.Center ? x - total / 2 : align == TextAlignment.Right ? x - total : x;
        foreach (var (t, w) in glyphs)
        {
            if (shadow != null) { t.SetForegroundBrush(shadow); dc.DrawText(t, new Point(cx, y + 1)); t.SetForegroundBrush(fg); }
            dc.DrawText(t, new Point(cx, y)); cx += w + spacing;
        }
    }

    static Brush Lin(double angleDeg, params (Color c, double at)[] stops)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.RelativeToBoundingBox };
        // CSS angles: 180deg = top to bottom, 90deg = left to right
        if (angleDeg == 180) { b.StartPoint = new Point(0, 0); b.EndPoint = new Point(0, 1); }
        else if (angleDeg == 90) { b.StartPoint = new Point(0, 0); b.EndPoint = new Point(1, 0); }
        else if (angleDeg == 270) { b.StartPoint = new Point(1, 0); b.EndPoint = new Point(0, 0); }
        else { b.StartPoint = new Point(0, 1); b.EndPoint = new Point(0, 0); }
        foreach (var (c, at) in stops) b.GradientStops.Add(new GradientStop(c, at));
        b.Freeze();
        return b;
    }

    static readonly Color White = Colors.White, Black = Colors.Black, Clear = Color.FromArgb(0, 0, 0, 0);

    static BitmapSource Face(GameInfo i)
    {
        var s = i.Shell; var a = i.Accent;
        return Css3D.Draw((int)CW, (int)CH, dc =>
        {
            var shape = new RectangleGeometry(new Rect(0, 0, CW, CH), 8, 8);
            dc.PushClip(shape);
            dc.DrawRectangle(Lin(180, (Css3D.Mix(s, 100 / 120.0, White), 0), (s, .3), (Css3D.Mix(s, .82, Black), 1)), null, new Rect(0, 0, CW, CH));
            dc.DrawRectangle(Lin(90, (Css3D.A(Black, .16), 0), (Clear, .09), (Clear, .91), (Css3D.A(Black, .2), 1)), null, new Rect(0, 0, CW, CH));
            Grain(dc, CW, CH, .09);
            dc.DrawRectangle(new SolidColorBrush(Css3D.A(White, .55)), null, new Rect(0, 0, CW, 2));
            dc.DrawRectangle(new SolidColorBrush(Css3D.A(Black, .18)), null, new Rect(0, CH - 3, CW, 3));
            // ridges: repeating 6px: dark 2px, light 1px, clear 3px
            for (double y = 9; y < 31; y += 6)
            {
                dc.DrawRectangle(new SolidColorBrush(Css3D.A(Black, .22)), null, new Rect(28, y, CW - 56, Math.Min(2, 31 - y)));
                if (y + 2 < 31) dc.DrawRectangle(new SolidColorBrush(Css3D.A(White, .35)), null, new Rect(28, y + 2, CW - 56, 1));
            }
            // label
            dc.DrawRoundedRectangle(new SolidColorBrush(Css3D.A(White, .5)), null, new Rect(12, 39, CW - 24, 162), 6, 6);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x11)), null, new Rect(12, 38, CW - 24, 162), 6, 6);
            var img = new Rect(17, 43, CW - 34, 126);
            dc.PushClip(new RectangleGeometry(img, 3, 3));
            // object-fit: cover
            double iw = i.Label.PixelWidth, ih = i.Label.PixelHeight, k = Math.Max(img.Width / iw, img.Height / ih);
            var lbl = Css3D.Pixelated(i.Label, 400);
            dc.DrawImage(lbl, new Rect(img.X + (img.Width - iw * k) / 2, img.Y + (img.Height - ih * k) / 2, iw * k, ih * k));
            dc.Pop();
            var band = new Rect(17, 169, CW - 34, 26);
            dc.DrawRectangle(Lin(90, (a, 0), (Css3D.Mix(a, .6, Black), 1)), null, band);
            Text(dc, i.Title.ToUpperInvariant(), 13, FontWeights.Black, Brushes.White, CW / 2, 169 + 5, 2, TextAlignment.Center, band.Width - 12, shadow: new SolidColorBrush(Css3D.A(Black, .5)));
            // embossed MICO with the two arrows
            var emb = new SolidColorBrush(Css3D.Mix(s, .7, Black));
            var hi = new SolidColorBrush(Css3D.A(White, .45));
            Text(dc, "MICO", 12, FontWeights.Black, emb, CW / 2 + 2.5, CH - 10 - 15, 5, TextAlignment.Center, shadow: hi);
            Text(dc, "\u25BC", 9, FontWeights.Black, emb, 18, CH - 10 - 13, 0, shadow: hi);
            Text(dc, "\u25BC", 9, FontWeights.Black, emb, CW - 18, CH - 10 - 13, 0, TextAlignment.Right, shadow: hi);
            dc.Pop();
        });
    }

    static BitmapSource End(GameInfo i)
    {
        var s = i.Shell; var a = i.Accent;
        // the end that shows in the console slot: the cart's side picture (cart.json art.side) turned a
        // quarter clockwise, so its bottom-to-top text reads left to right, under a light plastic shade
        if (i.Side is { } art) return Css3D.Draw((int)CW, 30, dc =>
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, CW, 30), 5, 5));
            dc.PushTransform(new MatrixTransform(0, 1, -1, 0, CW, 0));
            dc.DrawImage(Css3D.Pixelated(art, 1000), new Rect(0, 0, 30, CW));
            dc.Pop();
            dc.DrawRectangle(Lin(180, (Css3D.A(White, .14), 0), (Css3D.A(Black, 0), .4), (Css3D.A(Black, .22), 1)), null, new Rect(0, 0, CW, 30));
            dc.DrawRectangle(new SolidColorBrush(Css3D.A(White, .5)), null, new Rect(0, 0, CW, 1));
            dc.Pop();
        });
        return Css3D.Draw((int)CW, 30, dc =>
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, CW, 30), 5, 5));
            dc.DrawRectangle(Lin(180, (Css3D.Mix(s, .8, White), 0), (s, .45), (Css3D.Mix(s, .75, Black), 1)), null, new Rect(0, 0, CW, 30));
            Grain(dc, CW, 30, .09);
            dc.DrawRectangle(new SolidColorBrush(Css3D.A(White, .5)), null, new Rect(0, 0, CW, 1));
            var notch = new SolidColorBrush(Css3D.A(Black, .18));
            dc.DrawRoundedRectangle(notch, null, new Rect(6, 8, 7, 14), 2, 2);
            dc.DrawRoundedRectangle(notch, null, new Rect(CW - 13, 8, 7, 14), 2, 2);
            var tag = new Rect(20, 4, CW - 40, 22);
            dc.DrawRoundedRectangle(Lin(90, (a, 0), (Css3D.Mix(a, .55, Black), 1)), null, tag, 3, 3);
            var dev = i.Developer;
            double devW = 0;
            if (dev.Length > 0)
            {
                var ft = new FormattedText(dev, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 8, Brushes.White, 1.0);
                devW = ft.Width + dev.Length * 1;
                Text(dc, dev, 8, FontWeights.Bold, new SolidColorBrush(Css3D.A(White, .8)), tag.Right - 8, 4 + 6, 1, TextAlignment.Right);
            }
            Text(dc, i.Title.ToUpperInvariant(), 10, FontWeights.Black, Brushes.White, tag.X + 8, 4 + 4, 2, maxW: tag.Width - 16 - (devW > 0 ? devW + 8 : 0), shadow: new SolidColorBrush(Css3D.A(Black, .5)));
            dc.Pop();
        });
    }

    /// <summary>Both narrow sides: the shell plastic, or the cart's own side picture (cart.json art.side) stretched
    /// over the whole face, pixelated, under the same shade the plain plastic has (top of the picture = the label end).</summary>
    static BitmapSource Side(Color s, BitmapSource? art) => Css3D.Draw(30, (int)CH, dc =>
    {
        var r = new Rect(0, 0, 30, CH);
        if (art == null) { dc.DrawRoundedRectangle(Lin(90, (Css3D.Mix(s, .7, Black), 0), (Css3D.Mix(s, .88, Black), 1)), null, r, 4, 4); return; }
        dc.PushClip(new RectangleGeometry(r, 4, 4));
        dc.DrawImage(Css3D.Pixelated(art, 1000), r);
        dc.DrawRectangle(Lin(90, (Css3D.A(Black, .3), 0), (Css3D.A(Black, .12), 1)), null, r);
        dc.Pop();
    });

    static BitmapSource Bottom(Color s) => Css3D.Draw((int)CW, 30, dc =>
    {
        dc.DrawRoundedRectangle(Lin(180, (Css3D.Mix(s, .6, Black), 0), (Css3D.Mix(s, .45, Black), 1)), null, new Rect(0, 0, CW, 30), 4, 4);
        var r = new Rect(26, 10, CW - 52, 10);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1a, 0x14, 0x0c)), null, r, 2, 2);
        for (var x = r.X + 2; x < r.Right - 2; x += 7) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xd9, 0xb4, 0x5a)), null, new Rect(x, r.Y + 2, Math.Min(4, r.Right - 2 - x), r.Height - 4));
    });
}
