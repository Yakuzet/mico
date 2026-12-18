using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using Mico.App.Library;

namespace Mico.App.Views;

/// <summary>
/// The manual reader (ui.js "Manual"): the cartridge's markdown, split into pages by "---", printed as an
/// old paper booklet. Two pages side by side (one when the window is narrow), pages turn in 3D, arrow keys turn them.
/// </summary>
public sealed class ManualView : Grid
{
    static ManualView? current;
    static Grid? layer;

    readonly string title;
    readonly List<string> pages;
    int at;
    bool single, busy;
    double pw, ph;
    readonly Grid bookGrid = new() { ClipToBounds = false };
    readonly StackPanel spread = new() { Orientation = Orientation.Horizontal };
    readonly Viewport3D turnVp = new() { IsHitTestVisible = false, ClipToBounds = false };
    readonly Button prev, next;
    readonly TextBlock pgInfo = new() { Foreground = Brushes.White, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, FontSize = 15 };
    static readonly FontFamily Serif = new("Georgia, Times New Roman");
    static readonly FontFamily Ui = new("Trebuchet MS, Segoe UI");
    static readonly FontFamily Mono = new("Consolas, Cascadia Mono, Courier New");

    ManualView(GameInfo info)
    {
        title = info.Title;
        pages = Regex.Split(info.Manual ?? "", @"^---\s*$", RegexOptions.Multiline).ToList();
        Resources.MergedDictionaries.Add(BoxTile.Res);
        var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        bookGrid.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 24, Direction = 270, Opacity = .55, Color = Colors.Black };
        bookGrid.Children.Add(spread);
        bookGrid.Children.Add(turnVp);
        col.Children.Add(bookGrid);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        prev = new Button { Style = (Style)BoxTile.Res["Btn"], Content = "\u25C0 Prev" };
        next = new Button { Style = (Style)BoxTile.Res["Btn"], Content = "Next \u25B6" };
        prev.Click += (_, _) => _ = Turn(-1);
        next.Click += (_, _) => _ = Turn(1);
        pgInfo.Margin = new Thickness(12, 0, 12, 0);
        nav.Children.Add(prev); nav.Children.Add(pgInfo); nav.Children.Add(next);
        col.Children.Add(nav);
        Children.Add(col);
        var x = new Button
        {
            Style = (Style)BoxTile.Res["Btn"], Width = 34, Height = 34, MinHeight = 0, Padding = new Thickness(0), Tag = 17.0,
            Background = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255)), FontSize = 18, FontWeight = FontWeights.Normal, Content = "\u00D7",
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -6, 0),
        };
        x.Click += (_, _) => CloseIfOpen();
        Children.Add(x);
        TextElement.SetFontFamily(this, Ui);
        TextElement.SetForeground(this, Brushes.White);
    }

    public static void Open(GameInfo i)
    {
        if (string.IsNullOrWhiteSpace(i.Manual)) return;
        CloseIfOpen();
        var w = Application.Current.MainWindow!;
        current = new ManualView(i);
        current.Layout(w.ActualWidth, w.ActualHeight);
        current.RenderSpread();
        w.PreviewKeyDown += Keys;
        layer = ModalHost.Show(current, () => { w.PreviewKeyDown -= Keys; current = null; layer = null; });
    }

    public static void CloseIfOpen() { if (layer != null) ModalHost.Close(layer); }

    /// <summary>For --manual-turn: where to hold the page turn (0..1).</summary>
    public static double? DebugFreeze;
    public static void DebugTurn() => _ = current?.Turn(1);

    static void Keys(object s, KeyEventArgs e)
    {
        if (current == null || !ModalHost.IsTop(layer)) return;
        if (e.Key == Key.Right) { _ = current.Turn(1); e.Handled = true; }
        else if (e.Key == Key.Left) { _ = current.Turn(-1); e.Handled = true; }
    }

    // .page { width:min(380px, 44vw); height:min(540px, 76vh) }; single page under 820 px
    void Layout(double vw, double vh)
    {
        if (vw <= 0) { vw = 1280; vh = 800; }
        pw = Math.Min(380, vw * .44); ph = Math.Min(540, vh * .76);
        single = vw < 820;
        bookGrid.Width = single ? pw : 2 * pw; bookGrid.Height = ph;
        // the turning leaves are seen from the spine, 1800 px away; leave room for the lifted edge
        turnVp.Margin = new Thickness(-120);
        turnVp.Camera = Css3D.Camera(pw, ph / 2, 1800, 2 * pw + 240);
    }

    void RenderSpread()
    {
        spread.Children.Clear();
        if (single) spread.Children.Add(Page(at, "right"));
        else { spread.Children.Add(Page(at, "left")); spread.Children.Add(Page(at + 1, "right")); }
        var n = pages.Count;
        pgInfo.Text = single ? $"Page {at + 1} of {n}" : $"Pages {at + 1}\u2013{Math.Min(at + 2, n)} of {n}";
        prev.IsEnabled = at > 0;
        next.IsEnabled = at + (single ? 1 : 2) < n;
    }

    async Task Turn(int dir)
    {
        if (busy) return;
        var per = single ? 1 : 2;
        var to = at + dir * per;
        if (to < 0 || to >= pages.Count) return;
        if (single) { at = to; RenderSpread(); return; }
        busy = true;
        Audio.Sfx.Page();
        FrameworkElement front, back;
        bool frontRight = dir > 0;
        if (dir > 0) { front = Page(at + 1, "right"); back = Page(to, "left"); Swap(1, Page(to + 1, "right")); }
        else { front = Page(at, "left"); back = Page(to + 1, "right"); Swap(0, Page(to, "left")); }
        double up = dir > 0 ? -90 : 90;   // the free edge comes towards the reader
        var (fModel, fTf, fShade) = Leaf(front, frontRight);
        var (bModel, bTf, bShade) = Leaf(back, !frontRight);
        var root = Css3D.Lit();
        root.Children.Add(fModel);
        turnVp.Children.Clear();
        turnVp.Children.Add(new ModelVisual3D { Content = root });
        void Pose(MatrixTransform3D tf, bool right, double deg)
            => tf.Matrix = Css3D.Group(right ? Css3D.Element(pw, 0, 0, ph / 2, Css3D.RotateY(deg)) : Css3D.Element(0, 0, pw, ph / 2, Css3D.RotateY(deg)));
        Pose(fTf, frontRight, 0);
        var e1 = Ease.Bezier(.45, .05, .8, .6);
        var e2 = Ease.Bezier(.2, .4, .55, .95);
        if (DebugFreeze is { } f)
        {
            // --manual-turn <0..1>: hold the turn at this point, for screenshots
            if (f < .5) { Pose(fTf, frontRight, up * e1(f * 2)); fShade.Opacity = .5 * Ease.EaseIn(f * 2); }
            else { root.Children.Remove(fModel); root.Children.Add(bModel); Pose(bTf, !frontRight, -up * (1 - e2(f * 2 - 1))); bShade.Opacity = .5 * (1 - Ease.EaseOut(f * 2 - 1)); }
            return;
        }
        await Ease.Run(340, Ease.Linear, t => { Pose(fTf, frontRight, up * e1(t)); fShade.Opacity = .5 * Ease.EaseIn(t); });
        root.Children.Remove(fModel);
        root.Children.Add(bModel);
        await Ease.Run(340, Ease.Linear, t => { Pose(bTf, !frontRight, -up * (1 - e2(t))); bShade.Opacity = .5 * (1 - Ease.EaseOut(t)); });
        at = to;
        RenderSpread();
        turnVp.Children.Clear();
        busy = false;
    }

    void Swap(int k, UIElement e) { spread.Children.RemoveAt(k); spread.Children.Insert(k, e); }

    // one side of a turning leaf: the page as a picture, with the .shade gradient on top
    (Model3DGroup model, MatrixTransform3D tf, Brush shade) Leaf(FrameworkElement page, bool right)
    {
        var bmp = Snapshot(page);
        var g = new Model3DGroup();
        var tf = new MatrixTransform3D();
        g.Transform = tf;
        var img = new ImageBrush(bmp) { Stretch = Stretch.Fill };
        g.Children.Add(Css3D.Rect(pw, ph, Css3D.Mat(img), Matrix3D.Identity));
        var shade = new LinearGradientBrush(Color.FromArgb(140, 40, 25, 10), Color.FromArgb(38, 40, 25, 10), 0) { Opacity = 0 };
        g.Children.Add(Css3D.Rect(pw, ph, Css3D.Mat(shade), Css3D.TranslateZ(.5)));
        return (g, tf, shade);
    }

    BitmapSource Snapshot(FrameworkElement page)
    {
        page.Measure(new Size(pw, ph));
        page.Arrange(new Rect(0, 0, pw, ph));
        page.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(pw * 2), (int)Math.Ceiling(ph * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(page);
        bmp.Freeze();
        return bmp;
    }

    // ---------------------------------------------------------------- pages

    static Brush Radial(double cx, double cy, double w, double h, params (double at, string c)[] stops)
    {
        // CSS radial-gradient(ellipse at cx cy, ...): farthest-corner ellipse
        var dx = Math.Max(cx, 1 - cx) * w * Math.Sqrt(2);
        var dy = Math.Max(cy, 1 - cy) * h * Math.Sqrt(2);
        var b = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, Center = new Point(cx * w, cy * h), GradientOrigin = new Point(cx * w, cy * h),
            RadiusX = dx, RadiusY = dy,
        };
        foreach (var (a, c) in stops) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c), a));
        b.Freeze();
        return b;
    }

    static ImageBrush? grain;
    static Brush Grain()
    {
        if (grain != null) return grain;
        var rnd = new Random(7);
        const int S = 180;
        var px = new byte[S * S * 4];
        for (var i = 0; i < S * S; i++) px[i * 4 + 3] = (byte)(rnd.NextDouble() * rnd.NextDouble() * 90);
        var bmp = BitmapSource.Create(S, S, 96, 96, PixelFormats.Bgra32, null, px, S * 4);
        grain = new ImageBrush(bmp) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, S, S), ViewportUnits = BrushMappingMode.Absolute, Opacity = .18 };
        grain.Freeze();
        return grain;
    }

    FrameworkElement Page(int k, string side)
    {
        var p = new Grid { Width = pw, Height = ph, ClipToBounds = true };
        var radius = side == "left" ? new CornerRadius(8, 0, 0, 8) : new CornerRadius(0, 8, 8, 0);
        p.Clip = new RectangleGeometry(new Rect(0, 0, pw, ph), 0, 0);
        var bg = new Border { CornerRadius = radius };
        p.Children.Add(bg);
        if (k >= pages.Count)
        {
            bg.Background = Radial(.5, .4, pw, ph, (0, "#f6ecd2"), (1, "#e6d3a8"));
            p.Children.Add(new Border { CornerRadius = radius, Background = Grain() });
            return Rounded(p, radius);
        }
        bg.Background = side == "left"
            ? Radial(.7, .2, pw, ph, (0, "#fdf6e3"), (.7, "#f1e4c4"), (1, "#e6d3a8"))
            : Radial(.3, .2, pw, ph, (0, "#fdf6e3"), (.7, "#f1e4c4"), (1, "#e6d3a8"));
        // the shadow of the spine
        var spine = side == "left"
            ? new LinearGradientBrush { StartPoint = new Point(1, 0), EndPoint = new Point(0, 0), GradientStops = { new(Color.FromArgb(36, 0, 0, 0), 0), new(Colors.Transparent, .09) } }
            : new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), GradientStops = { new(Color.FromArgb(20, 0, 0, 0), 0), new(Colors.Transparent, .08) } };
        p.Children.Add(new Border { CornerRadius = radius, Background = spine });
        p.Children.Add(new Border { CornerRadius = radius, Background = Grain() });

        // .hdr
        var hdr = new Grid { Margin = new Thickness(34, 12, 34, 0), VerticalAlignment = VerticalAlignment.Top };
        var hdrBorder = new Border { BorderBrush = Hex("#d8c69e"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 4), Child = hdr, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(34, 12, 34, 0) };
        hdr.Margin = new Thickness(0);
        LetterText H(string s, TextAlignment a) => new()
        {
            Text = s.ToUpperInvariant(), FontFamily = Ui, FontWeight = FontWeights.Bold, FontSize = 9, Spacing = 3,
            Foreground = Hex("#9b8a6a"), TextAlignment = a, HorizontalAlignment = a == TextAlignment.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
        };
        hdr.Children.Add(H(title, TextAlignment.Left));
        hdr.Children.Add(H("Instruction booklet", TextAlignment.Right));
        p.Children.Add(hdrBorder);

        // .num
        var num = new TextBlock
        {
            Text = (k + 1).ToString(), FontFamily = Serif, FontWeight = FontWeights.Bold, FontSize = 11, Foreground = Hex("#8a7a5a"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 14),
        };
        p.Children.Add(num);

        // the text, fitted: smaller type (down to 12 px) when it runs into the page number
        num.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var limit = ph - 14 - num.DesiredSize.Height - 6;
        StackPanel body = null!;
        for (var fs = 15.0; fs >= 12; fs -= .5)
        {
            body = Blocks(pages[k], fs, pw - 68);
            body.Measure(new Size(pw - 68, double.PositiveInfinity));
            if (34 + body.DesiredSize.Height <= limit) break;
        }
        var canvas = new Canvas { Margin = new Thickness(34, 34, 34, 0) };
        canvas.Children.Add(body);
        body.Width = pw - 68;
        p.Children.Add(canvas);
        return Rounded(p, radius);
    }

    static FrameworkElement Rounded(Grid p, CornerRadius r)
    {
        // overflow:hidden with rounded outer corners
        p.Loaded += (_, _) => RoundClip(p, r);
        p.SizeChanged += (_, _) => RoundClip(p, r);
        RoundClip(p, r);
        return p;
    }

    static void RoundClip(Grid p, CornerRadius r)
    {
        double w = p.Width, h = p.Height, k = 8;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r.TopLeft > 0 ? k : 0, 0), true, true);
            c.LineTo(new Point(w - (r.TopRight > 0 ? k : 0), 0), false, false);
            if (r.TopRight > 0) c.ArcTo(new Point(w, k), new Size(k, k), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(w, h - (r.BottomRight > 0 ? k : 0)), false, false);
            if (r.BottomRight > 0) c.ArcTo(new Point(w - k, h), new Size(k, k), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(r.BottomLeft > 0 ? k : 0, h), false, false);
            if (r.BottomLeft > 0) c.ArcTo(new Point(0, h - k), new Size(k, k), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(0, r.TopLeft > 0 ? k : 0), false, false);
            if (r.TopLeft > 0) c.ArcTo(new Point(k, 0), new Size(k, k), 0, false, SweepDirection.Clockwise, false, false);
        }
        g.Freeze();
        p.Clip = g;
    }

    static SolidColorBrush Hex(string s) => Css3D.Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)));

    // ---------------------------------------------------------------- markdown (ui.js mdPage)

    abstract record Block;
    sealed record Heading(int Level, string Text) : Block;
    sealed record Figure(string Alt, string Path) : Block;
    sealed record Quote(string Text) : Block;
    sealed record Para(string Text) : Block;
    sealed record ListBlock(bool Ordered, List<string> Items) : Block;

    static List<Block> Parse(string src)
    {
        var outp = new List<Block>();
        ListBlock? list = null;
        var para = new List<string>();
        void Flush()
        {
            if (para.Count > 0) { outp.Add(new Para(string.Join(" ", para))); para.Clear(); }
            if (list != null) { outp.Add(list); list = null; }
        }
        foreach (var raw in src.Split('\n'))
        {
            var l = raw.Trim();
            Match m;
            if (l.Length == 0) { Flush(); continue; }
            if ((m = Regex.Match(l, @"^(#{1,3})\s+(.*)$")).Success) { Flush(); outp.Add(new Heading(m.Groups[1].Length, m.Groups[2].Value)); continue; }
            if ((m = Regex.Match(l, @"^!\[([^\]]*)\]\((\S+)\)$")).Success)
            {
                Flush();
                var path = m.Groups[2].Value;
                if (System.IO.Path.IsPathRooted(path) && File.Exists(path) && Regex.IsMatch(path, @"\.(png|jpe?g|gif|webp)$", RegexOptions.IgnoreCase))
                    outp.Add(new Figure(m.Groups[1].Value, path));
                continue;
            }
            if ((m = Regex.Match(l, @"^>\s?(.*)$")).Success) { Flush(); outp.Add(new Quote(m.Groups[1].Value)); continue; }
            if ((m = Regex.Match(l, @"^([-*]|\d+\.)\s+(.*)$")).Success)
            {
                if (para.Count > 0) { outp.Add(new Para(string.Join(" ", para))); para.Clear(); }
                var ordered = char.IsDigit(m.Groups[1].Value[0]);
                if (list != null && list.Ordered != ordered) Flush();
                list ??= new ListBlock(ordered, []);
                list.Items.Add(m.Groups[2].Value);
                continue;
            }
            if (list != null) Flush();
            para.Add(l);
        }
        Flush();
        return outp;
    }

    // inline `code`, **bold**, *italic*
    static void Inline(InlineCollection into, string s)
    {
        var tokens = Regex.Split(s, @"(`[^`]+`|\*\*[^*]+\*\*|\*[^*]+\*)");
        foreach (var t in tokens)
        {
            if (t.Length == 0) continue;
            if (t.Length > 2 && t[0] == '`' && t[^1] == '`')
                into.Add(new Run("\u2009" + t[1..^1] + "\u2009") { FontFamily = Mono, FontSize = 13, Background = new SolidColorBrush(Color.FromArgb(18, 0, 0, 0)) });
            else if (t.Length > 4 && t.StartsWith("**") && t.EndsWith("**")) into.Add(new Bold(new Run(t[2..^2])));
            else if (t.Length > 2 && t[0] == '*' && t[^1] == '*') into.Add(new Italic(new Run(t[1..^1])));
            else into.Add(new Run(t));
        }
    }

    static string Plain(string s) => Regex.Replace(s, @"`([^`]+)`|\*\*([^*]+)\*\*|\*([^*]+)\*", m => m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value);

    static readonly Brush Ink = Hex("#2a2230");

    /// <summary>The page's blocks with CSS margins (adjacent margins collapse to the larger one).</summary>
    static StackPanel Blocks(string md, double fs, double width)
    {
        var panel = new StackPanel();
        var blocks = Parse(md);
        double prevBottom = 0;
        Block? prev = null;
        for (var k = 0; k < blocks.Count; k++)
        {
            var b = blocks[k];
            FrameworkElement e;
            double top, bottom;
            switch (b)
            {
                case Heading { Level: 1 } h:
                    e = new LetterText
                    {
                        Text = Plain(h.Text), FontFamily = Ui, FontWeight = FontWeights.Black, FontSize = 40, Spacing = 4, LineHeight = 40,
                        Foreground = Hex("#d6293c"), Shadow = Hex("#ffd36b"), ShadowOffset = new Vector(2, 2), TextAlignment = TextAlignment.Center,
                    };
                    (top, bottom) = (18, 4);
                    break;
                case Heading h when prev is Heading { Level: 1 }:
                    // .page h1 + h2: a centred subtitle
                    e = new LetterText
                    {
                        Text = Plain(h.Text).ToUpperInvariant(), FontFamily = Ui, FontWeight = FontWeights.Black, FontSize = 13, Spacing = 4,
                        Foreground = Hex("#6a5a3a"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 3),
                    };
                    (top, bottom) = (12, 8);
                    break;
                case Heading h:
                    {
                        var st = new LetterText
                        {
                            Text = Plain(h.Text).ToUpperInvariant(), FontFamily = Ui, FontWeight = FontWeights.Black, FontSize = h.Level == 2 ? 19 : 17, Spacing = 1,
                            Foreground = Hex("#2f4fb0"),
                        };
                        var g = new StackPanel();
                        g.Children.Add(st);
                        var line = Hex("#c9b48a");
                        g.Children.Add(new Border { Height = 3, Margin = new Thickness(0, 3, 0, 0), BorderBrush = line, BorderThickness = new Thickness(0, 1, 0, 1) });
                        e = g;
                        (top, bottom) = (12, 8);
                        break;
                    }
                case Figure f:
                    {
                        var g = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                        var src = new BitmapImage();
                        src.BeginInit(); src.UriSource = new Uri(f.Path); src.CacheOption = BitmapCacheOption.OnLoad; src.EndInit(); src.Freeze();
                        double iw = src.PixelWidth + 8, ih = src.PixelHeight + 8;
                        var s = Math.Min(1, Math.Min(width / iw, 190 / ih));
                        var img = new Image { Source = src, Stretch = Stretch.Fill, Width = iw * s - 8, Height = ih * s - 8 };
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
                        g.Children.Add(new Border
                        {
                            BorderBrush = Brushes.White, BorderThickness = new Thickness(4), Child = img, HorizontalAlignment = HorizontalAlignment.Center,
                            RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-1.2),
                            Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 2, Direction = 270, Opacity = .35 },
                        });
                        if (f.Alt.Length > 0)
                            g.Children.Add(new TextBlock
                            {
                                Text = f.Alt, FontFamily = Serif, FontStyle = FontStyles.Italic, FontSize = 12, Foreground = Hex("#7a6a4a"),
                                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), MaxWidth = width,
                            });
                        e = g;
                        (top, bottom) = (8, 12);
                        break;
                    }
                case Quote q:
                    {
                        var tb = new TextBlock { FontFamily = Serif, FontStyle = FontStyles.Italic, FontSize = 14, Foreground = Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 10, 14, 10) };
                        Inline(tb.Inlines, q.Text);
                        var g = new Grid();
                        g.Children.Add(new Rectangle
                        {
                            RadiusX = 8, RadiusY = 8, Stroke = Hex("#d6293c"), StrokeThickness = 2, StrokeDashArray = [3, 2],
                            Fill = new SolidColorBrush(Color.FromArgb(64, 255, 211, 107)),
                        });
                        g.Children.Add(tb);
                        e = g;
                        (top, bottom) = (10, 10);
                        break;
                    }
                case ListBlock lb:
                    {
                        var g = new StackPanel();
                        for (var n = 0; n < lb.Items.Count; n++)
                        {
                            var row = new Grid { Margin = new Thickness(0, n == 0 ? 0 : 3, 0, 0) };
                            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                            row.ColumnDefinitions.Add(new ColumnDefinition());
                            var marker = new TextBlock
                            {
                                Text = lb.Ordered ? $"{n + 1}." : "\u2022", FontFamily = Serif, FontSize = fs, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Right,
                                Margin = new Thickness(0, 0, lb.Ordered ? 5 : 8, 0), LineHeight = fs * 1.55, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                            };
                            var tb = Text(lb.Items[n], fs);
                            Grid.SetColumn(tb, 1);
                            row.Children.Add(marker); row.Children.Add(tb);
                            g.Children.Add(row);
                        }
                        e = g;
                        (top, bottom) = (3, 10);
                        break;
                    }
                case Para pa:
                    e = Text(pa.Text, fs);
                    (top, bottom) = (0, 10);
                    break;
                default: continue;
            }
            var t = k == 0 ? top : Math.Max(0, Math.Max(top, prevBottom) - prevBottom);
            e.Margin = new Thickness(e.Margin.Left, e.Margin.Top + t, e.Margin.Right, e.Margin.Bottom + (k == blocks.Count - 1 ? 0 : bottom));
            prevBottom = bottom;
            prev = b;
            panel.Children.Add(e);
        }
        return panel;
    }

    static TextBlock Text(string s, double fs)
    {
        var tb = new TextBlock
        {
            FontFamily = Serif, FontSize = fs, Foreground = Ink, TextWrapping = TextWrapping.Wrap,
            LineHeight = fs * 1.55, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        Inline(tb.Inlines, s);
        return tb;
    }
}
