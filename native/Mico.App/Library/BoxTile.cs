using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Mico.App.Library;

/// <summary>
/// One game in the Library (ui.js buildLibrary(): .game = .boxWrap + .meta): a real 3D box whose cover is a
/// lid hinged at the spine; it turns towards the mouse, and opens to let the cartridge rise out.
/// </summary>
public sealed class BoxTile : Grid
{
    public readonly GameInfo Info;
    public string Name2 => Info.Name;
    readonly Grid wrap = new() { Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true, FocusVisualStyle = null };
    readonly Viewport3D vp = new() { IsHitTestVisible = false, ClipToBounds = false };
    readonly ModelVisual3D world = new();
    readonly Model3DGroup boxGroup = new(), lidGroup = new(), cartHolder = new();
    readonly MatrixTransform3D boxTf = new(), lidTf = new(), cartTf = new();
    readonly RadialGradientBrush glare;
    readonly Border star, hov;
    readonly Button del, favBtn, playBtn;
    readonly TextBlock title, sub;
    readonly Tween tz = new(0), ry = new(18), rx = new(3), lid = new(0), glareOn = new(0);
    double W = 178, H = 267;
    bool hover, open, rendering;
    public bool Busy { get; private set; }
    (double x, double y, double z, double s)? cartPose;

    public event Action<BoxTile>? OpenViewer, Play, Fav, RemoveMe;

    const double PERSP = 900, MX = 72, TOP = 96;

    public BoxTile(GameInfo i)
    {
        Info = i;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(wrap);
        var meta = new StackPanel { Margin = new Thickness(4, 10, 4, 0) };
        SetRow(meta, 1);
        title = new TextBlock { Text = i.Title, FontSize = 15, FontWeight = FontWeights.Bold, LineHeight = 21.75, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = R("Fg") };
        sub = new TextBlock { FontSize = 11.7, TextWrapping = TextWrapping.Wrap, Foreground = R("Dim"), LineHeight = 20.3, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        meta.Children.Add(title); meta.Children.Add(sub);
        Children.Add(meta);
        Panel.SetZIndex(wrap, 1);   // the box (and its 3D overflow) stays above the title, as in the page
        UpdateSub();

        // ---- the 3D box ----
        vp.Children.Add(world);
        var all = Css3D.Lit();
        all.Children.Add(boxGroup);
        world.Content = all;
        boxGroup.Transform = boxTf;
        lidGroup.Transform = lidTf;
        cartHolder.Transform = cartTf;
        glare = new RadialGradientBrush(Color.FromArgb(36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { RadiusX = .5, RadiusY = .5, Opacity = 0 };
        wrap.Children.Add(vp);

        // ---- 2D bits over the box: star, remove, hover buttons ----
        star = new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = R("Gold"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 8, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false,
            Child = new TextBlock { Text = "\u2605", FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(0x4a, 0x30, 0)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        star.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 0, ShadowDepth = 2, Direction = 270, Opacity = .35 };
        del = new Button
        {
            Content = new TextBlock { Text = "\U0001F5D1", FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 13 },
            Width = 28, Height = 28, Padding = new Thickness(0), ToolTip = "Remove from the Library", Tag = "14",
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 8, 0, 0), Opacity = 0,
            Style = (Style)Res["Btn"], Background = new SolidColorBrush(Color.FromArgb(204, 10, 5, 25)),
        };
        del.MouseEnter += (_, _) => del.Background = R("Bad");
        del.MouseLeave += (_, _) => del.Background = new SolidColorBrush(Color.FromArgb(204, 10, 5, 25));
        del.Click += (_, e) => { e.Handled = true; RemoveMe?.Invoke(this); };
        favBtn = new Button { Style = (Style)Res["Btn"], MinHeight = 32.9, Padding = new Thickness(12, 7, 12, 7), FontSize = 13 };
        playBtn = new Button { Style = (Style)Res["BtnHot"], MinHeight = 32.9, Padding = new Thickness(12, 7, 12, 7), FontSize = 13, Content = Label2("\u25B6 Play") };
        favBtn.Click += (_, e) => { e.Handled = true; Fav?.Invoke(this); };
        playBtn.Click += (_, e) => { e.Handled = true; Play?.Invoke(this); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(favBtn); row.Children.Add(new Border { Width = 8 }); row.Children.Add(playBtn);
        hov = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(10, 40, 10, 12), CornerRadius = new CornerRadius(0, 0, 9, 7),
            Background = new LinearGradientBrush(Color.FromArgb(0, 10, 5, 25), Color.FromArgb(235, 10, 5, 25), 90), Child = row, Opacity = 0,
            RenderTransform = new TranslateTransform(0, 8),
        };
        wrap.Children.Add(star); wrap.Children.Add(del); wrap.Children.Add(hov);
        Panel.SetZIndex(hov, 2); Panel.SetZIndex(star, 2); Panel.SetZIndex(del, 2);
        SyncFav();

        wrap.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(wrap);
            double x = p.X / W, y = p.Y / H;
            Point((x - 0.5) * 2, (y - 0.5) * 2, x, y);
        };
        wrap.MouseEnter += (_, _) => SetHover(true);
        wrap.MouseLeave += (_, _) => { SetHover(false); Point(0, 0, null, null); };
        wrap.MouseLeftButtonUp += (_, e) => { if (!Busy && !(e.OriginalSource is DependencyObject d && IsInButton(d))) OpenViewer?.Invoke(this); };
        wrap.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; OpenViewer?.Invoke(this); } };
        wrap.GotKeyboardFocus += (_, _) => SetHover(true);
        wrap.LostKeyboardFocus += (_, _) => SetHover(wrap.IsMouseOver);
        SizeChanged += (_, _) => { };
        Unloaded += (_, _) => StopRendering();
        Build();
    }

    static ResourceDictionary? res;
    public static ResourceDictionary Res => res ??= new ResourceDictionary { Source = new Uri("pack://application:,,,/MICO;component/Library/LibraryStyles.xaml") };
    static Brush R(string k) => (Brush)Res[k];

    static bool IsInButton(DependencyObject d)
    {
        for (var x = d; x != null; x = x is Visual or Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is Button) return true;
        return false;
    }

    static TextBlock Label2(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };

    public void UpdateSub()
    {
        var sz = Games.SizeOf(Info.Name);
        var parts = new[] { Info.Developer, Info.Genre, sz > 0 ? Games.SizeText(sz) : "" }.Where(s => !string.IsNullOrEmpty(s)).ToList();
        sub.Text = parts.Count > 0 ? string.Join(" \u00B7 ", parts) : "MICO cartridge";
    }

    public void SyncFav()
    {
        var on = Games.IsFav(Info.Name);
        star.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        favBtn.Content = Label2(on ? "\u2605 Favorite" : "\u2606 Add to favorites");
        favBtn.Background = on ? R("Gold") : new SolidColorBrush(Color.FromArgb(41, 255, 255, 255));
        favBtn.Foreground = on ? new SolidColorBrush(Color.FromRgb(0x4a, 0x30, 0)) : R("Fg");
        FitButtons();
    }

    // flex-shrink: the two buttons share the width, their text wraps when it does not fit
    void FitButtons()
    {
        double avail = W - 20 - 8 - 48;
        if (favBtn.Content is not TextBlock a || playBtn.Content is not TextBlock b) return;
        a.MaxWidth = b.MaxWidth = double.PositiveInfinity;
        a.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double wa = a.DesiredSize.Width, wb = b.DesiredSize.Width;
        if (wa + wb > avail) { var k = avail / (wa + wb); a.MaxWidth = Math.Max(20, wa * k); b.MaxWidth = Math.Max(20, wb * k); }
    }

    /// <summary>Called by the grid with the column width.</summary>
    public void SetWidth(double w)
    {
        if (Math.Abs(w - W) < 0.01 && wrap.Width == w) return;
        W = w; H = w * 1.5;
        Width = w;
        wrap.Width = W; wrap.Height = H;
        // the viewport is bigger than the box (the lid swings out, the cartridge rises) and centred on the perspective origin (50% 40%)
        var bottom = TOP - 0.2 * H;
        vp.Margin = new Thickness(-MX, -TOP, -MX, -bottom);
        vp.Width = W + 2 * MX; vp.Height = H + TOP + bottom;
        vp.Camera = Css3D.Camera(W / 2, 0.4 * H, PERSP, W + 2 * MX);
        Build();
        FitButtons();
    }

    void Build()
    {
        boxGroup.Children.Clear();
        lidGroup.Children.Clear();
        var i = Info;
        // .bBack, .bSpine, .bSide, .bTop, .bBot, .bTray (CSS numbers, depth 26)
        boxGroup.Children.Add(Css3D.Rect(W, H, Css3D.Mat(Tex(i.Back)), Css3D.Element(0, 0, W / 2, H / 2, Css3D.RotateY(180), Css3D.TranslateZ(13))));
        boxGroup.Children.Add(Css3D.Rect(26, H, Css3D.Mat(SpineTex(i.Spine), .9), Css3D.Element(-26, 0, 26, H / 2, Css3D.TranslateZ(13), Css3D.RotateY(-90))));
        boxGroup.Children.Add(Css3D.Rect(26, H - 6, Css3D.Mat(Pages), Css3D.Element(W, 3, 0, (H - 6) / 2, Css3D.TranslateZ(13), Css3D.RotateY(90))));
        boxGroup.Children.Add(Css3D.Rect(W, 26, Css3D.Mat(Edge(1)), Css3D.Element(0, -26, W / 2, 26, Css3D.TranslateZ(13), Css3D.RotateX(90))));
        boxGroup.Children.Add(Css3D.Rect(W, 26, Css3D.Mat(Edge(.6)), Css3D.Element(0, H, W / 2, 0, Css3D.TranslateZ(13), Css3D.RotateX(-90))));
        boxGroup.Children.Add(Css3D.Rect(W - 6, H - 6, Css3D.Mat(Tray), Css3D.Element(3, 3, (W - 6) / 2, (H - 6) / 2, Css3D.TranslateZ(-11))));
        boxGroup.Children.Add(cartHolder);
        // the lid: cover outside, MICO lining inside; hinged at the spine (transform-origin: left center)
        var cover = new MaterialGroup();
        cover.Children.Add(Css3D.Mat(CoverTex(i.Front)));
        cover.Children.Add(new EmissiveMaterial(glare));
        lidGroup.Children.Add(Css3D.Rect(W, H, cover, Matrix3D.Identity));
        lidGroup.Children.Add(Css3D.Rect(W, H, Css3D.Mat(LidInside), Css3D.Element(0, 0, W / 2, H / 2, Css3D.RotateY(180))));
        boxGroup.Children.Add(lidGroup);
        Apply();
    }

    // .cover: the art with box-shadow: inset 3px 0 0 rgba(255,255,255,.22), inset 7px 0 0 rgba(0,0,0,.25)
    static readonly Dictionary<BitmapSource, BitmapSource> coverCache = [];
    BitmapSource CoverTex(BitmapSource b)
    {
        if (coverCache.TryGetValue(b, out var t)) return t;
        var big = Tex(b);
        double k = big.PixelWidth / 178.0;   // the shading in CSS pixels of a 178 px wide box
        return coverCache[b] = Css3D.Draw(big.PixelWidth, big.PixelHeight, dc =>
        {
            dc.DrawImage(big, new Rect(0, 0, big.PixelWidth, big.PixelHeight));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(64, 0, 0, 0)), null, new Rect(0, 0, 7 * k, big.PixelHeight));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)), null, new Rect(0, 0, 3 * k, big.PixelHeight));
        }, 1);
    }

    // the spine is seen narrow and edge-on: a texture near its size on screen, smoothed, so it does not shimmer
    static readonly Dictionary<BitmapSource, BitmapSource> spineCache = [];
    static BitmapSource SpineTex(BitmapSource b) => spineCache.TryGetValue(b, out var t) ? t : spineCache[b] = Css3D.Draw(26, 390, dc =>
    {
        var g = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality);
        using (var c = g.Open()) c.DrawImage(b, new Rect(0, 0, 26, 390));
        dc.DrawDrawing(g);
    }, 2);

    static readonly Dictionary<BitmapSource, BitmapSource> texCache = [];
    static BitmapSource Tex(BitmapSource b) => texCache.TryGetValue(b, out var t) ? t : texCache[b] = Css3D.Pixelated(b, 700);

    static BitmapSource? pages, tray, lidIn;
    static readonly Dictionary<double, BitmapSource> edges = [];
    static BitmapSource Pages => pages ??= Css3D.Draw(26, 260, dc =>
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xec, 0xe6, 0xd8)), null, new Rect(0, 0, 26, 260));
        for (var y = 2; y < 260; y += 3) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xd6, 0xcd, 0xb8)), null, new Rect(0, y, 26, 1));
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x1d, 0x19, 0x30)), 2), new Rect(1, 1, 24, 258));
    });
    static BitmapSource Edge(double k) => edges.TryGetValue(k, out var e) ? e : edges[k] = Css3D.Draw(200, 26, dc =>
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        b.GradientStops.Add(new GradientStop(Dk("#15121f", k), 0)); b.GradientStops.Add(new GradientStop(Dk("#2b2640", k), .12)); b.GradientStops.Add(new GradientStop(Dk("#221e33", k), 1));
        dc.DrawRectangle(b, null, new Rect(0, 0, 200, 26));
    });
    static Color Dk(string hex, double k) { var c = Css3D.Hex(hex, Colors.Black); return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k)); }
    static BitmapSource Tray => tray ??= Css3D.Draw(172, 261, dc =>
    {
        var r = new Rect(0, 0, 172, 261);
        var g = new RadialGradientBrush(Css3D.Hex("#3b3460", Colors.Black), Css3D.Hex("#17132a", Colors.Black)) { Center = new Point(.5, .45), GradientOrigin = new Point(.5, .45), RadiusX = .7 * 0.75, RadiusY = .7 * 0.75 };
        dc.DrawRoundedRectangle(g, null, r, 5, 5);
        // inset 0 0 26px #000: a soft dark rim
        for (var k = 0; k < 13; k++)
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(70 - k * 5), 0, 0, 0)), 2), new Rect(k * 2 + 1, k * 2 + 1, 170 - k * 4, 259 - k * 4), 5, 5);
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Css3D.Hex("#2b2546", Colors.Black)), 3), new Rect(1.5, 1.5, 169, 258), 5, 5);
        // the cartridge-shaped hollow
        var hollow = new Rect(172 * .14, 261 * .16, 172 * .72, 261 * .68);
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), 1), new Rect(hollow.X, hollow.Y + 1, hollow.Width, hollow.Height), 8, 8);
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), 3), new Rect(hollow.X + 1.5, hollow.Y + 2.5, hollow.Width - 3, hollow.Height - 3), 7, 7);
    });
    static BitmapSource LidInside => lidIn ??= Css3D.Draw(178, 267, dc =>
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        b.GradientStops.Add(new GradientStop(Css3D.Hex("#1d1f2b", Colors.Black), 0)); b.GradientStops.Add(new GradientStop(Css3D.Hex("#2e3142", Colors.Black), .35)); b.GradientStops.Add(new GradientStop(Css3D.Hex("#24263a", Colors.Black), 1));
        dc.DrawRoundedRectangle(b, null, new Rect(0, 0, 178, 267), 6, 6);
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Css3D.Hex("#15161f", Colors.Black)), 5), new Rect(2.5, 2.5, 173, 262), 5, 5);
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(13, 255, 255, 255)), 2), new Rect(6, 6, 166, 255));
        string[] st = ["#e2524a", "#f0a23a", "#f3d548", "#5fc06a", "#4f8fe0", "#8a67d8"];
        var band = new Rect(178 * .1, 267 * .06, 178 * .8, 267 * .12);
        dc.PushOpacity(.55);
        dc.PushClip(new RectangleGeometry(band, 3, 3));
        for (double y = band.Y; y < band.Bottom; y += 2) dc.DrawRectangle(new SolidColorBrush(Css3D.Hex(st[(int)((y - band.Y) / 2) % 6], Colors.Black)), null, new Rect(band.X, y, band.Width, 2));
        dc.Pop(); dc.Pop();
        CartModel.Text(dc, "MICO", 18, FontWeights.Black, new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)), 89 + 3, 267 * .46, 6, TextAlignment.Center);
    });

    // ---- state and animation ----
    void SetHover(bool on) { hover = on; Retarget(); Panel.SetZIndex(this, on || open ? 5 : 0); }
    /// <summary>For --dump-layout: the parts to compare with the browser's .boxWrap / .meta b / .meta small.</summary>
    public (FrameworkElement wrap, FrameworkElement title, FrameworkElement sub) DebugParts() => (wrap, title, sub);

    /// <summary>For --hover shots: the hovered look, pointer a little right of centre.</summary>
    public void DebugHover() { hover = true; Point(.4, -.2, .7, .4); Panel.SetZIndex(this, 5); }
    double mx, my;
    void Point(double x, double y, double? gx, double? gy)
    {
        mx = x; my = y;
        if (gx is { } a && gy is { } b) { glare.Center = glare.GradientOrigin = new Point(a, b); }
        Retarget();
    }

    void Retarget()
    {
        var show = (hover || wrap.IsKeyboardFocusWithin) && !Busy;
        Fade(hov, show ? 1 : 0, 220, true);
        Fade(del, hover && !Busy ? 1 : 0, 200, false);
        star.Opacity = Busy ? 0 : 1;
        if (open) { Go(60, 6, 4, 450, Ease.Bezier(.2, .8, .3, 1)); }
        else if (hover) Go(34, 18 + mx * 26, 3 - my * 18, 140, Ease.EaseOut);
        else Go(0, 18, 3, 550, Ease.Bezier(.2, .9, .3, 1.1));
        glareOn.Set(hover && !open ? 1 : 0, 250, Ease.CssEase);
        StartRendering();
    }

    static void Fade(UIElement e, double to, double ms, bool slide)
    {
        if (Math.Abs(e.Opacity - to) < 0.001 && e.Visibility == Visibility.Visible) return;
        e.IsHitTestVisible = to > 0;
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
        if (slide && e.RenderTransform is TranslateTransform t) t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(to > 0 ? 0 : 8, TimeSpan.FromMilliseconds(ms)));
    }

    void Go(double z, double y, double x, double ms, Func<double, double> e) { tz.Set(z, ms, e); ry.Set(y, ms, e); rx.Set(x, ms, e); }

    void StartRendering() { if (!rendering) { rendering = true; CompositionTarget.Rendering += Frame; } }
    void StopRendering() { if (rendering) { rendering = false; CompositionTarget.Rendering -= Frame; } }
    void Frame(object? s, EventArgs e)
    {
        Apply();
        if (tz.Done && ry.Done && rx.Done && lid.Done && glareOn.Done && cartAnim == null) StopRendering();
    }

    Action? cartAnim;
    Matrix3D boxCss = Matrix3D.Identity;
    void Apply()
    {
        // .box { transform: translateZ() rotateY() rotateX() } around its centre
        boxCss = Css3D.Element(0, 0, W / 2, H / 2, Css3D.TranslateZ(tz.Value), Css3D.RotateY(ry.Value), Css3D.RotateX(rx.Value));
        boxTf.Matrix = Css3D.Group(boxCss);
        lidTf.Matrix = Css3D.Group(Css3D.Element(0, 0, 0, H / 2, Css3D.TranslateZ(13), Css3D.RotateY(lid.Value)));
        glare.Opacity = glareOn.Value;
        cartAnim?.Invoke();
        if (cartPose is { } p)
            cartTf.Matrix = Css3D.Group(Css3D.Css(Css3D.Translate(p.x, p.y, p.z), Css3D.Scale(p.s)));
    }

    /// <summary>
    /// The box opens (the cover swings round on the spine) and the cartridge inside rises out of it (ui.js openBox).
    /// Returns where the cartridge's label side is on the window, for the flight that follows.
    /// </summary>
    public async Task<Rect> OpenBox()
    {
        Busy = true; open = true; Retarget();
        Panel.SetZIndex(this, 6);
        var s = W * 0.74 / CartModel.CW;
        var inBox = (x: W / 2, y: H / 2, z: -11 + CartModel.THICK / 2 * s, s);
        cartHolder.Children.Clear();
        cartHolder.Children.Add(CartModel.Build(Info));
        cartPose = inBox;
        lid.Set(-155, 650, Ease.Bezier(.3, .7, .25, 1));
        StartRendering();
        Audio.Sfx.BoxOpen();
        await Task.Delay(620);
        Audio.Sfx.CartOut();
        var up = (x: inBox.x, y: H * 0.34, z: inBox.z + 90, s);
        var e = Ease.Bezier(.2, .8, .3, 1.1);
        var t0 = DateTime.UtcNow;
        var done = new TaskCompletionSource();
        cartAnim = () =>
        {
            var p = Math.Min(1, (DateTime.UtcNow - t0).TotalMilliseconds / 430);
            var k = e(p);
            cartPose = (inBox.x, Ease.Lerp(inBox.y, up.y, k), Ease.Lerp(inBox.z, up.z, k), s);
            if (p >= 1) { cartAnim = null; done.TrySetResult(); }
        };
        StartRendering();
        await done.Task;
        Apply();
        var rect = CartFaceRect();
        // the cartridge leaves the box (Home flies it from here); the box closes
        _ = Task.Delay(300).ContinueWith(_ => Dispatcher.Invoke(CloseBox));
        return rect;
    }

    /// <summary>Hides the cartridge (it has been handed over) and closes the box.</summary>
    public void CloseBox()
    {
        cartHolder.Children.Clear(); cartPose = null;
        open = false; Busy = false;
        lid.Set(0, 650, Ease.Bezier(.3, .7, .25, 1));
        Retarget();
    }

    /// <summary>The cartridge's label side on the window: its four corners projected like the camera does.</summary>
    Rect CartFaceRect()
    {
        if (cartPose is not { } p) return Rect.Empty;
        double hw = CartModel.CW / 2, hh = CartModel.CH / 2, z = CartModel.THICK / 2;
        var m = Css3D.Css(boxCss, Css3D.Translate(p.x, p.y, p.z), Css3D.Scale(p.s));
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var c in new[] { new Point3D(-hw, -hh, z), new Point3D(hw, -hh, z), new Point3D(hw, hh, z), new Point3D(-hw, hh, z) })
        {
            var q = m.Transform(c);
            // perspective 900 from (W/2, 0.4H)
            double ox = W / 2, oy = 0.4 * H, k = PERSP / (PERSP - q.Z);
            double sx = ox + (q.X - ox) * k, sy = oy + (q.Y - oy) * k;
            minX = Math.Min(minX, sx); maxX = Math.Max(maxX, sx); minY = Math.Min(minY, sy); maxY = Math.Max(maxY, sy);
        }
        var win = Window.GetWindow(this);
        var tl = wrap.TranslatePoint(new Point(minX, minY), (UIElement?)win?.Content ?? wrap);
        return new Rect(tl.X, tl.Y, maxX - minX, maxY - minY);
    }

    public void Flash()
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900) };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.55, KeyTime.FromPercent(0.3)));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)));
        wrap.BeginAnimation(OpacityProperty, a);
    }
}
