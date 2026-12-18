using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Mico.App.Library;

/// <summary>
/// CSS 3D transforms in WPF. Everything is built in CSS coordinates (x right, y DOWN, z towards the
/// viewer, pixels) with WPF row-vector matrices; <see cref="ToWpf"/> flips y at the end. This lets the
/// Library port index.html's .box / .box3d / .cart3d rules face by face with the same numbers.
/// </summary>
public static class Css3D
{
    static double Rad(double deg) => deg * Math.PI / 180;

    public static Matrix3D Translate(double x, double y, double z = 0) { var m = Matrix3D.Identity; m.OffsetX = x; m.OffsetY = y; m.OffsetZ = z; return m; }
    public static Matrix3D TranslateZ(double z) => Translate(0, 0, z);
    public static Matrix3D Scale(double s) { var m = Matrix3D.Identity; m.M11 = s; m.M22 = s; m.M33 = s; return m; }

    // the CSS matrices (column vectors) transposed for WPF's row vectors
    public static Matrix3D RotateX(double deg) { double c = Math.Cos(Rad(deg)), s = Math.Sin(Rad(deg)); var m = Matrix3D.Identity; m.M22 = c; m.M23 = s; m.M32 = -s; m.M33 = c; return m; }
    public static Matrix3D RotateY(double deg) { double c = Math.Cos(Rad(deg)), s = Math.Sin(Rad(deg)); var m = Matrix3D.Identity; m.M11 = c; m.M13 = -s; m.M31 = s; m.M33 = c; return m; }
    public static Matrix3D RotateZ(double deg) { double c = Math.Cos(Rad(deg)), s = Math.Sin(Rad(deg)); var m = Matrix3D.Identity; m.M11 = c; m.M12 = s; m.M21 = -s; m.M22 = c; return m; }

    /// <summary>"transform: a b c" in CSS order (the last one is applied to the points first).</summary>
    public static Matrix3D Css(params Matrix3D[] list)
    {
        var r = Matrix3D.Identity;
        for (var k = list.Length - 1; k >= 0; k--) r *= list[k];
        return r;
    }

    /// <summary>The matrix of an element laid out at (left, top) with this transform and transform-origin (ox, oy) in its own box.</summary>
    public static Matrix3D Element(double left, double top, double ox, double oy, params Matrix3D[] transform)
        => Css(Translate(left + ox, top + oy), Css(transform), Translate(-ox, -oy));

    public static readonly Matrix3D FlipY = new(1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
    public static Matrix3D ToWpf(Matrix3D css) => css * FlipY;
    /// <summary>The transform of a group whose children are faces made with <see cref="Rect"/> (already flipped):
    /// the CSS transform conjugated by the flip.</summary>
    public static Matrix3D Group(Matrix3D css) => FlipY * css * FlipY;

    /// <summary>A w x h rectangle at the origin of its own box, front side towards +z (CSS), drawn with this material.</summary>
    public static GeometryModel3D Rect(double w, double h, Material front, Matrix3D cssMatrix, Rect? uv = null)
    {
        var u = uv ?? new Rect(0, 0, 1, 1);
        var mesh = new MeshGeometry3D
        {
            // CSS y down: top-left, bottom-left, bottom-right, top-right. WPF decides the front side from the winding
            // before the y flip (a mirror) of ToWpf, so the triangles go TL, TR, BR here to face +z (CSS) in the end.
            Positions = [new Point3D(0, 0, 0), new Point3D(0, h, 0), new Point3D(w, h, 0), new Point3D(w, 0, 0)],
            TextureCoordinates = [new Point(u.Left, u.Top), new Point(u.Left, u.Bottom), new Point(u.Right, u.Bottom), new Point(u.Right, u.Top)],
            TriangleIndices = [0, 3, 2, 0, 2, 1],
        };
        mesh.Freeze();
        return new GeometryModel3D(mesh, front) { Transform = new MatrixTransform3D(ToWpf(cssMatrix)) };
    }

    /// <summary>A camera that shows the z = 0 plane at 1:1, like CSS "perspective: d" seen from (ox, oy).
    /// The Viewport3D it is used in must be vw pixels wide and centred on (ox, oy).</summary>
    public static PerspectiveCamera Camera(double ox, double oy, double d, double vw)
        => new(new Point3D(ox, -oy, d), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(vw / 2 / d) * 180 / Math.PI)
        { NearPlaneDistance = 1, FarPlaneDistance = d * 20 };

    /// <summary>An unlit material: the picture exactly as it is (CSS has no lighting). Needs a white AmbientLight.</summary>
    public static Material Mat(Brush b) { var m = new DiffuseMaterial(b) { AmbientColor = Colors.White }; return m; }
    public static Material Mat(Color c) => Mat(Frozen(new SolidColorBrush(c)));
    public static Material Mat(ImageSource img, double brightness = 1)
    {
        var src = brightness == 1 ? img : Darken((BitmapSource)img, brightness);
        var b = new ImageBrush(src) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.NearestNeighbor);
        b.Freeze();
        return Mat(b);
    }

    public static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public static Model3DGroup Lit()
    {
        var g = new Model3DGroup();
        g.Children.Add(new AmbientLight(Colors.White));
        return g;
    }

    /// <summary>CSS filter: brightness(k) baked into a picture.</summary>
    public static BitmapSource Darken(BitmapSource src, double k)
    {
        var s = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = s.PixelWidth, h = s.PixelHeight;
        var px = new byte[w * h * 4];
        s.CopyPixels(px, w * 4, 0);
        for (var i = 0; i < px.Length; i += 4) { px[i] = (byte)(px[i] * k); px[i + 1] = (byte)(px[i + 1] * k); px[i + 2] = (byte)(px[i + 2] * k); }
        return Frozen(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4));
    }

    /// <summary>Pixel art for a texture: scaled up with whole pixels so the GPU's smoothing keeps the edges sharp.</summary>
    public static BitmapSource Pixelated(BitmapSource src, int minSize = 600)
    {
        var k = Math.Max(1, (int)Math.Ceiling(minSize / (double)Math.Max(src.PixelWidth, src.PixelHeight)));
        if (k == 1) return src;
        var s = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = s.PixelWidth, h = s.PixelHeight, W = w * k, H = h * k;
        var a = new int[w * h];
        s.CopyPixels(a, w * 4, 0);
        var b = new int[W * H];
        for (var y = 0; y < H; y++) { var row = (y / k) * w; for (var x = 0; x < W; x++) b[y * W + x] = a[row + x / k]; }
        return Frozen(BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, b, W * 4));
    }

    /// <summary>Draws WPF content into a bitmap (textures made of gradients and text).</summary>
    public static BitmapSource Draw(int w, int h, Action<DrawingContext> paint, double scale = 2)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) { dc.PushTransform(new ScaleTransform(scale, scale)); paint(dc); dc.Pop(); }
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    public static Color Hex(string? s, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        try { return (Color)ColorConverter.ConvertFromString(s.Trim()); } catch { return fallback; }
    }

    /// <summary>CSS color-mix(in srgb, a p%, b).</summary>
    public static Color Mix(Color a, double p, Color b)
        => Color.FromArgb(255, (byte)Math.Round(a.R * p + b.R * (1 - p)), (byte)Math.Round(a.G * p + b.G * (1 - p)), (byte)Math.Round(a.B * p + b.B * (1 - p)));

    public static Color A(Color c, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B);
}

/// <summary>CSS timing functions and small tweens driven by CompositionTarget.Rendering.</summary>
public static class Ease
{
    /// <summary>cubic-bezier(x1, y1, x2, y2) as a function of time 0..1.</summary>
    public static Func<double, double> Bezier(double x1, double y1, double x2, double y2)
    {
        double Bx(double t) => 3 * (1 - t) * (1 - t) * t * x1 + 3 * (1 - t) * t * t * x2 + t * t * t;
        double By(double t) => 3 * (1 - t) * (1 - t) * t * y1 + 3 * (1 - t) * t * t * y2 + t * t * t;
        return x =>
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            double lo = 0, hi = 1, t = x;
            for (var k = 0; k < 30; k++) { t = (lo + hi) / 2; if (Bx(t) < x) lo = t; else hi = t; }
            return By(t);
        };
    }
    public static readonly Func<double, double> CssEase = Bezier(.25, .1, .25, 1);
    public static readonly Func<double, double> EaseOut = Bezier(0, 0, .58, 1);
    public static readonly Func<double, double> EaseIn = Bezier(.42, 0, 1, 1);
    public static readonly Func<double, double> Linear = t => t;
    public static double InOutQuad(double t) => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Runs f(progress 0..1, eased) every frame for ms milliseconds; completes when done.</summary>
    public static Task Run(double ms, Func<double, double> ease, Action<double> f)
    {
        var tcs = new TaskCompletionSource();
        var start = DateTime.UtcNow;
        f(ease(0));
        EventHandler? h = null;
        h = (_, _) =>
        {
            var p = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / ms);
            f(ease(p));
            if (p >= 1) { CompositionTarget.Rendering -= h; tcs.TrySetResult(); }
        };
        CompositionTarget.Rendering += h;
        return tcs.Task;
    }
}

/// <summary>A CSS "transition": a value that glides to its target with a duration and a timing function.</summary>
public sealed class Tween
{
    double from, to, start;
    double ms = 1;
    Func<double, double> ease = Ease.CssEase;
    DateTime t0 = DateTime.UtcNow;
    public Tween(double v) { from = to = start = v; }
    public double Target => to;
    public bool Done => (DateTime.UtcNow - t0).TotalMilliseconds >= ms;
    public double Value
    {
        get
        {
            var p = Math.Min(1, (DateTime.UtcNow - t0).TotalMilliseconds / ms);
            return from + (to - from) * ease(p);
        }
    }
    public void Set(double target, double durationMs, Func<double, double> e)
    {
        if (target == to && !Done) return;
        from = Value; to = target; ms = Math.Max(1, durationMs); ease = e; t0 = DateTime.UtcNow;
    }
    public void Jump(double v) { from = to = v; ms = 1; t0 = DateTime.UtcNow.AddSeconds(-1); }
}
