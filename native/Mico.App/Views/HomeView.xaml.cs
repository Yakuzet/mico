using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Mico.App.Audio;
using Mico.App.Controls;
using Mico.App.Dev;
using Mico.App.Library;
using Mico.App.Screen;
using Mico.App.Shell;
using Mico.Core;

namespace Mico.App.Views;

/// <summary>
/// Home (index.html #home + the Home half of ui.js): the all-in-one MICO render with the picture in its
/// screen, its buttons and front slot; the shelf with favourite / recent cartridges as 3D objects, the
/// Screen quick settings and the Performance meters. Cartridges fly from the shelf into the slot and back.
/// </summary>
public partial class HomeView : UserControl
{
    const double CW = CartVisual.CW, CH = CartVisual.CH, THICK = CartVisual.THICK;
    static readonly Brush Dim = B("#B7AED6"), Fg = B("#F6F1FF"), LineBr = B("#1FFFFFFF");
    static readonly FontFamily Ui = new("Trebuchet MS, Segoe UI"), Mono = new("Consolas, Cascadia Mono, Courier New");
    static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    readonly Rig? rig = Rig.Get();
    double K = 0.6;                       // render pixels -> screen pixels
    double homeZoom = Math.Clamp(Store.Get("mico.homeZoom", 1.0), 0.3, 1);
    bool bare;

    // rig
    readonly Grid rigHost = new() { ClipToBounds = false };
    readonly StackPanel rigCol = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 8, 18, 6) };
    readonly StackPanel cap = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6), Height = 13, ClipToBounds = false };
    readonly Canvas stage = new() { ClipToBounds = false, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TranslateTransform clunkT = new();
    readonly Image rigImg = new() { Stretch = Stretch.Fill };
    readonly Border glass = new() { ClipToBounds = true, CornerRadius = new CornerRadius(3) };
    readonly Grid glassIn = new();
    readonly ScreenView screen = new();
    readonly ScaleTransform screenScale = new(1, 1);
    readonly Rectangle crtLines = new() { IsHitTestVisible = false }, crtShine = new() { IsHitTestVisible = false };
    readonly Ellipse ledGlow = new() { IsHitTestVisible = false }, ledDot = new() { IsHitTestVisible = false };
    readonly Button rPower, rReset, rEject;
    readonly Canvas layer = new() { ClipToBounds = false };

    // shelf
    readonly Border shelf = new();
    readonly Grid shelfGrid = new();
    readonly Grid rail = new() { Visibility = Visibility.Collapsed, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    readonly StackPanel shelfTop = new() { Margin = new Thickness(16, 12, 16, 0) };
    readonly RadioButton tabFav, tabRecent;
    readonly ScrollViewer rackScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    readonly Canvas rack = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
    readonly Border quick = new();
    readonly RadioButton segTv, segBare;
    readonly Slider qSize = new() { Minimum = 30, Maximum = 100, SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1 };
    readonly TextBlock qSizeV = new();
    readonly ToggleButton qCrt = new() { Content = "CRT", ToolTip = "A simulated picture tube" };
    readonly StackPanel bareRow;
    readonly SplitHandle perfSplit, shelfSplit;
    readonly Border perf = new();
    readonly ScrollViewer perfScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly StackPanel perfBody = new();
    readonly TextBlock perfState = new(), perfFps = new(), perfCpu = new(), perfSpr = new(), perfCol = new(), perfRom = new();
    readonly MeterBar perfCpuBar = new();
    readonly Spark spark = new();
    readonly ToggleButton perfMore = new() { Content = "Details", ToolTip = "Every meter, like the Dev tab" };
    readonly Button rackMin = new(), perfMinB = new(), shelfHide = new() { Content = "»", ToolTip = "Hide this panel" };
    readonly Border perfDetail = new() { BorderBrush = LineBr, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 0), Margin = new Thickness(0, 2, 0, 0) };
    ResourcesPanel? res;

    // cartridges
    string shelfMode = "fav";
    double shelfS = 0.5;
    int cols = 2;
    readonly Dictionary<string, CartVisual> cartNodes = [];
    CartVisual? slotNode, held;
    GameInfo? slotInfo;
    bool busy, flying, lastPowered;
    sealed class RackItem
    {
        public required string Name;
        public required Border Cell;
        public required Canvas Host;
        public CartVisual? Cart;
        public required TextBlock Cap;
    }
    readonly List<RackItem> items = [];

    MainWindow? Win => Window.GetWindow(this) as MainWindow;
    bool OnHome => IsVisible && (Win?.Tab ?? "home") == "home";
    bool HomeOnScreen => OnHome && rig != null && !bare && Win?.WindowState != WindowState.Minimized;

    public HomeView()
    {
        InitializeComponent();
        Root.ClipToBounds = false;
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // ---------- the MICO ----------
        Panel.SetZIndex(rigHost, 2);
        Root.Children.Add(rigHost);
        rigHost.Children.Add(rigCol);
        cap.Children.Add(new SpacedText { Text = "MICO", Spacing = 6, FontSize = 11, Foreground = Brushes.White, Shadow = B("#59000000") });
        cap.Children.Add(new SpacedText { Text = " ENTERTAINMENT", Spacing = 5, FontSize = 11, Foreground = B("#B8FFFFFF"), Shadow = B("#59000000") });
        rigCol.Children.Add(cap);
        rigCol.Children.Add(stage);
        stage.RenderTransform = clunkT;
        if (rig?.Img != null) { rigImg.Source = rig.Img; RenderOptions.SetBitmapScalingMode(rigImg, BitmapScalingMode.HighQuality); }
        stage.Children.Add(rigImg);
        screen.RenderTransformOrigin = new Point(0.5, 0.5);
        screen.RenderTransform = screenScale;
        screen.Opacity = 0;
        glassIn.Children.Add(screen);
        glassIn.Children.Add(crtLines);
        glassIn.Children.Add(crtShine);
        glass.Child = glassIn;
        glass.MouseLeftButtonDown += (_, _) => { if (!AppState.Powered && AppState.Cart != null) AppState.Power(true); };
        stage.Children.Add(glass);
        stage.Children.Add(ledGlow);
        stage.Children.Add(ledDot);
        ledGlow.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 10 };
        rPower = RoundButton("Power on / off", () => { Sfx.Power(); AppState.Power(); if (AppState.Powered && AppState.Cart != null) screen.Focus(); });
        rReset = RoundButton("Reset", () => { Sfx.Button(); AppState.Reset(); screen.Focus(); });
        rEject = RoundButton("Eject the cartridge", () => { Sfx.Button(); _ = Eject(); });
        stage.Children.Add(layer);

        // ---------- the shelf ----------
        Grid.SetColumn(shelf, 1);
        shelf.Width = 350;
        shelf.Background = B("#6B0E0822");
        shelf.BorderBrush = LineBr;
        shelf.BorderThickness = new Thickness(1, 0, 0, 0);
        Root.Children.Add(shelf);
        var shelfOuter = new Grid();
        shelf.Child = shelfOuter;
        shelfOuter.Children.Add(shelfGrid);
        shelfOuter.Children.Add(rail);
        foreach (var h in new[] { "Auto", "*", "Auto", "Auto", "Auto" })
            shelfGrid.RowDefinitions.Add(new RowDefinition { Height = h == "*" ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        // CARTRIDGES head + Favorites / Recent
        rackMin.Click += (_, _) => { Flag("rackMin", !Flag("rackMin")); SyncPanels(); };
        shelfHide.Click += (_, _) => { Flag("shelfOff", true); SyncPanels(); };
        shelfTop.Children.Add(SecHead("CARTRIDGES", B("#FF5FA2"), null, rackMin, shelfHide));
        var seg = Seg(out tabFav, "★ Favorites", out tabRecent, "↻ Recent", 14, 8);
        seg.Margin = new Thickness(0, 10, 0, 0);
        tabFav.IsChecked = true;
        tabFav.Checked += (_, _) => { shelfMode = "fav"; RenderShelf(); };
        tabRecent.Checked += (_, _) => { shelfMode = "recent"; RenderShelf(); };
        shelfTop.Children.Add(seg);
        shelfGrid.Children.Add(shelfTop);

        rackScroll.Content = rack;
        rackScroll.MinHeight = 170;
        Grid.SetRow(rackScroll, 1);
        rackScroll.SizeChanged += (_, _) => ReposeShelf();
        shelfGrid.Children.Add(rackScroll);

        // SCREEN quick settings
        quick.BorderBrush = LineBr; quick.BorderThickness = new Thickness(0, 1, 0, 0);
        quick.Padding = new Thickness(16, 10, 16, 12);
        Grid.SetRow(quick, 2);
        var q = new StackPanel();
        quick.Child = q;
        q.Children.Add(SecHead("SCREEN", B("#A7F070"), null));
        var vseg = Seg(out segTv, "📺 TV", out segBare, "▢ Screen only", 12, 6);
        segTv.ToolTip = "Show the whole MICO"; segBare.ToolTip = "Show only the picture";
        vseg.Padding = new Thickness(3); vseg.MaxWidth = 280; vseg.Margin = new Thickness(0, 9, 0, 0);
        q.Children.Add(vseg);
        segTv.Checked += (_, _) => SetView("tv");
        segBare.Checked += (_, _) => SetView("bare");
        // .qRow: label 62 px, slider, value 44 px, so Size and Volume line up
        qSize.ToolTip = "Picture size (double-click: biggest)";
        qSize.ValueChanged += (_, _) => { homeZoom = qSize.Value / 100; ShowZoom(); Layout("fit"); };
        qSize.PreviewMouseLeftButtonUp += (_, _) => { Store.Set("mico.homeZoom", homeZoom); Layout(); };
        qSize.LostMouseCapture += (_, _) => { Store.Set("mico.homeZoom", homeZoom); Layout(); };
        qSize.MouseDoubleClick += (_, _) => { homeZoom = 1; Store.Set("mico.homeZoom", 1.0); ShowZoom(); Layout(); };
        q.Children.Add(QSlider("SIZE", qSize, qSizeV, null, 9));
        // volume, the same setting as Settings > Volume; the label or a double-click mutes and unmutes
        qVol.ToolTip = "Volume of the game and the console sounds (double-click: mute / unmute)";
        qVol.ValueChanged += (_, _) => { if (syncingVol) return; AppState.S.Vol = qVol.Value / 100; AppState.SaveSettings(); };
        qVol.MouseDoubleClick += (_, _) => Mute();
        q.Children.Add(QSlider("VOLUME", qVol, qVolV, "Click: mute / unmute", 9));
        ShowVol();
        var btnRow = new Grid { MaxWidth = 280, Margin = new Thickness(0, 9, 0, 0) };
        btnRow.ColumnDefinitions.Add(new ColumnDefinition());
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        btnRow.ColumnDefinitions.Add(new ColumnDefinition());
        qCrt.Style = (Style)FindResource("QuickBtn");
        qCrt.Click += (_, _) => { AppState.S.Crt = qCrt.IsChecked == true; AppState.SaveSettings(); };
        var fsB = new Button { Content = "⛶ Fullscreen", ToolTip = "Fullscreen (F)", Style = (Style)FindResource("QuickBtn") };
        fsB.Click += (_, _) => AppState.ToggleFullscreen();
        Grid.SetColumn(fsB, 2);
        btnRow.Children.Add(qCrt); btnRow.Children.Add(fsB);
        q.Children.Add(btnRow);
        bareRow = QRow(9);
        foreach (var (t, tip, act) in new (string, string, Action)[] {
            ("⏻ Power", "Power on / off", () => { Sfx.Power(); AppState.Power(); if (AppState.Powered && AppState.Cart != null) screen.Focus(); }),
            ("↺ Reset", "Reset", () => { Sfx.Button(); AppState.Reset(); screen.Focus(); }),
            ("⏏ Eject", "Eject the cartridge", () => { Sfx.Button(); _ = Eject(); }) })
        {
            var b = new Button { Content = t, ToolTip = tip, Style = (Style)FindResource("QuickBtn"), Width = 88, Margin = new Thickness(2, 0, 2, 0) };
            b.Click += (_, _) => act();
            bareRow.Children.Add(b);
        }
        q.Children.Add(bareRow);
        shelfGrid.Children.Add(quick);

        // PERFORMANCE
        perfSplit = new SplitHandle { Target = perf, Key = "perf", Min = () => 70, Max = () => Math.Max(70, shelf.ActualHeight - 150) };
        Grid.SetRow(perfSplit, 3);
        shelfGrid.Children.Add(perfSplit);
        perf.BorderBrush = LineBr; perf.BorderThickness = new Thickness(0, 1, 0, 0);
        Grid.SetRow(perf, 4);
        perf.Child = perfScroll;
        var perfIn = new StackPanel { Margin = new Thickness(16, 10, 16, 14) };
        perfScroll.Content = perfIn;
        perfState.FontFamily = Mono; perfState.FontSize = 12; perfState.Foreground = Dim; perfState.VerticalAlignment = VerticalAlignment.Center; perfState.Text = "off";
        perfMore.Style = (Style)FindResource("Mini");
        perfMore.Click += (_, _) => { Flag("perfDetail", perfMore.IsChecked == true); if (Flag("perfMin")) Flag("perfMin", false); SyncPanels(); };
        perfMinB.Click += (_, _) => { Flag("perfMin", !Flag("perfMin")); SyncPanels(); };
        perfIn.Children.Add(SecHead("PERFORMANCE", B("#A7F070"), perfState, perfMore, perfMinB));
        perfBody.Margin = new Thickness(0, 6, 0, 0);
        perfBody.Children.Add(spark);
        perfBody.Children.Add(Row("FPS", perfFps));
        perfBody.Children.Add(Row("CPU", perfCpu));
        perfCpuBar.Margin = new Thickness(0, 6, 0, 0);
        perfBody.Children.Add(perfCpuBar);
        perfBody.Children.Add(Row("SPRITES", perfSpr));
        perfBody.Children.Add(Row("COLOURS", perfCol));
        perfBody.Children.Add(Row("CARTRIDGE", perfRom));
        perfDetail.Margin = new Thickness(0, 8, 0, 0);
        perfBody.Children.Add(perfDetail);
        perfIn.Children.Add(perfBody);
        shelfGrid.Children.Add(perf);
        foreach (var c in new FrameworkElement[] { rackMin, perfMinB, shelfHide }) c.Style = (Style)FindResource("Mini");

        // the rail of a hidden shelf
        var railIn = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        railIn.Children.Add(new TextBlock { Text = "«", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) });
        railIn.Children.Add(new SpacedText { Text = "CARTRIDGES · PERFORMANCE", Spacing = 4, FontSize = 11, Foreground = Dim, LayoutTransform = new RotateTransform(90), HorizontalAlignment = HorizontalAlignment.Center });
        rail.Children.Add(railIn);
        rail.ToolTip = "Show cartridges and performance";
        rail.MouseEnter += (_, _) => rail.Background = B("#0DFFFFFF");
        rail.MouseLeave += (_, _) => rail.Background = Brushes.Transparent;
        rail.MouseLeftButtonUp += (_, _) => { Flag("shelfOff", false); SyncPanels(); };

        // the drag handle on the shelf's left edge (#shelfSplit: left -8px)
        shelfSplit = new SplitHandle { Vertical = true, Target = shelf, Key = "shelf", Min = () => 240, Max = () => Math.Min(720, (Win?.ActualWidth ?? 1280) * 0.6), After = () => { ReposeShelf(); Layout(); } };
        Grid.SetColumn(shelfSplit, 1);
        shelfSplit.HorizontalAlignment = HorizontalAlignment.Left;
        shelfSplit.Margin = new Thickness(-8, 0, 0, 0);
        Panel.SetZIndex(shelfSplit, 3);
        Root.Children.Add(shelfSplit);

        // ---------- wiring ----------
        rigHost.SizeChanged += (_, _) => Layout();
        shelf.SizeChanged += (_, _) => { if (!Flag("rackMin")) perf.MaxHeight = Math.Max(0, shelf.ActualHeight - 400); };
        AppState.ScaleChanged += () => Layout();
        AppState.SettingsChanged += ApplyCrt;
        AppState.SettingsChanged += ShowVol;
        AppState.Changed += OnState;
        AppState.FocusScreenHook = () => { if (OnHome) screen.Focus(); };
        Games.Changed += () => { if (!flying && !busy) RenderShelf(); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            Dispatcher.BeginInvoke(() => { Layout(); RenderShelf(); PlaceRes(); }, DispatcherPriority.Loaded);
        };
        Loaded += (_, _) =>
        {
            perfSplit.Restore(); shelfSplit.Restore();
            SetView(Store.Get("mico.view", "tv") == "bare" ? "bare" : "tv");
            ShowZoom();
            SyncPanels();
            ApplyCrt();
            if (Win is { } w) w.TabChanged += t => { if (t == "home") { RenderShelf(); PlaceRes(); } };
            // for checks: --insert <cart> plays that shelf cartridge a moment after start (the flight into the slot)
            var a = Environment.GetCommandLineArgs();
            var ii = Array.IndexOf(a, "--insert");
            if (ii >= 0 && ii + 1 < a.Length)
            {
                var name = a[ii + 1];
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                t.Tick += async (_, _) =>
                {
                    t.Stop();
                    if (items.FirstOrDefault(x => x.Name == name) is not { } it) return;
                    await Insert(Games.Info(name), new From(it));
                    if (a.Contains("--eject")) { await Delay(1500); await Eject(); }
                };
                t.Start();
            }
            // for checks: --powercycle switches off at 0.7 s and on again at 2.2 s (the tube's off / on animation)
            if (a.Contains("--powercycle"))
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                var n = 0;
                t.Tick += (_, _) => { AppState.Power(); if (++n == 2) t.Stop(); else t.Interval = TimeSpan.FromMilliseconds(1500); };
                t.Start();
            }
            // for checks: --turn <degrees>[,<zoom>] turns the shelf cartridges round (their sides: cart.json art.side)
            var ti = Array.IndexOf(a, "--turn");
            var tz = ti >= 0 && ti + 1 < a.Length ? a[ti + 1].Split(',') : [];
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (tz.Length > 0 && double.TryParse(tz[0], System.Globalization.NumberStyles.Float, inv, out var turn))
            {
                var zoom = tz.Length > 1 && double.TryParse(tz[1], System.Globalization.NumberStyles.Float, inv, out var zz) ? zz : 1;
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                t.Tick += (_, _) =>
                {
                    t.Stop();
                    foreach (var it in items) if (it.Cart is { } c && VisualTreeHelper.GetParent(c) == it.Host) { var p = ShelfPose(it); c.Pose = p with { Y = p.Y + CH * p.S * (zoom - 1) / 2, Ry = turn, Rx = -12, S = p.S * zoom }; }
                };
                t.Start();
            }
        };
        var perfTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        perfTimer.Tick += (_, _) => PerfTick();
        perfTimer.Start();

        // the hooks other views use
        AppState.PlayFromRect = PlayFromRect;
        AppState.ShelveFromRect = ShelveFromRect;
        AppState.EjectCart = () => Eject();
        AppState.InsertAnimated = InsertSlotCart;
    }

    // =====================================================================
    //  small builders
    // =====================================================================
    Button RoundButton(string tip, Action act)
    {
        var b = new Button { ToolTip = tip, Cursor = Cursors.Hand, Focusable = false };
        var t = new ControlTemplate(typeof(Button));
        var g = new FrameworkElementFactory(typeof(Grid));
        var ring = new FrameworkElementFactory(typeof(Ellipse)); ring.Name = "ring";
        ring.SetValue(Shape.StrokeProperty, B("#59FFFFFF")); ring.SetValue(Shape.StrokeThicknessProperty, 2.0);
        ring.SetValue(MarginProperty, new Thickness(-2)); ring.SetValue(VisibilityProperty, Visibility.Hidden);
        var face = new FrameworkElementFactory(typeof(Ellipse)); face.Name = "face";
        face.SetValue(Shape.FillProperty, Brushes.Transparent);
        g.AppendChild(face); g.AppendChild(ring);
        t.VisualTree = g;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "ring"));
        var down = new Trigger { Property = Button.IsPressedProperty, Value = true };
        down.Setters.Add(new Setter(Shape.FillProperty, PressFill, "face"));
        var tag = new Trigger { Property = TagProperty, Value = "down" };
        tag.Setters.Add(new Setter(Shape.FillProperty, PressFill, "face"));
        t.Triggers.Add(hover); t.Triggers.Add(down); t.Triggers.Add(tag);
        b.Template = t;
        b.Click += (_, _) =>
        {
            b.Tag = "down";
            var dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            dt.Tick += (_, _) => { dt.Stop(); b.Tag = null; };
            dt.Start();
            act();
        };
        stage.Children.Add(b);
        return b;
    }
    // .rbtn:active: radial-gradient(circle, rgba(0,0,0,.32), rgba(0,0,0,.18) 70%, transparent 72%) + inset shadow
    static readonly Brush PressFill = new RadialGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(82, 0, 0, 0), 0), new(Color.FromArgb(46, 0, 0, 0), 0.97), new(Colors.Transparent, 1),
    });

    static Grid SecHead(string title, Brush color, FrameworkElement? after, params FrameworkElement[] right)
    {
        var g = new Grid { MinHeight = 22 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new SpacedText { Text = title, Spacing = 3, FontSize = 11, Foreground = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        if (after != null) { Grid.SetColumn(after, 1); g.Children.Add(after); }
        var r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in right) r.Children.Add(e);
        Grid.SetColumn(r, 3);
        g.Children.Add(r);
        return g;
    }

    Border Seg(out RadioButton a, string ta, out RadioButton b, string tb, double font, double pad)
    {
        var name = "seg" + Guid.NewGuid().ToString("N");
        var g = new UniformGrid { Rows = 1 };
        a = new RadioButton { Content = ta, GroupName = name, Style = (Style)FindResource("Seg"), FontSize = font, Padding = new Thickness(pad, pad + font * 0.15, pad, pad + font * 0.15), Margin = new Thickness(0, 0, 2, 0) };
        b = new RadioButton { Content = tb, GroupName = name, Style = (Style)FindResource("Seg"), FontSize = font, Padding = new Thickness(pad, pad + font * 0.15, pad, pad + font * 0.15), Margin = new Thickness(2, 0, 0, 0) };
        g.Children.Add(a); g.Children.Add(b);
        return new Border { Background = B("#47000000"), CornerRadius = new CornerRadius(14), Padding = new Thickness(4), Child = g };
    }

    readonly Slider qVol = new() { Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1 };
    readonly TextBlock qVolV = new();
    bool syncingVol;
    double volBefore = 0.8;

    void Mute()
    {
        if (AppState.S.Vol > 0) { volBefore = AppState.S.Vol; AppState.S.Vol = 0; } else AppState.S.Vol = volBefore > 0 ? volBefore : 0.8;
        AppState.SaveSettings();
    }

    /// <summary>The quick volume row follows S.vol (also when Settings › Volume changes it).</summary>
    void ShowVol()
    {
        syncingVol = true;
        qVol.Value = Math.Round(AppState.S.Vol * 100);
        syncingVol = false;
        qVolV.Text = AppState.S.Vol > 0 ? $"{Math.Round(AppState.S.Vol * 100)}%" : "Muted";
    }

    /// <summary>A .qRow: a fixed-width label, the slider filling the middle, a fixed-width value; max 280 wide.</summary>
    FrameworkElement QSlider(string label, Slider slider, TextBlock value, string? labelClick, double top)
    {
        var row = new DockPanel { MaxWidth = 280, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, top, 0, 0), LastChildFill = true };
        var lbl = new SpacedText { Text = label, Spacing = 2, FontSize = 10, Foreground = Dim, Width = 62, VerticalAlignment = VerticalAlignment.Center };
        var lblHost = new Border { Width = 62 + 8, Background = Brushes.Transparent, Child = lbl, VerticalAlignment = VerticalAlignment.Center };
        if (labelClick != null) { lblHost.Cursor = Cursors.Hand; lblHost.ToolTip = labelClick; lblHost.MouseLeftButtonUp += (_, _) => Mute(); }
        DockPanel.SetDock(lblHost, Dock.Left);
        row.Children.Add(lblHost);
        value.FontFamily = Mono; value.FontSize = 11; value.Foreground = Dim; value.Width = 44; value.TextAlignment = TextAlignment.Right; value.VerticalAlignment = VerticalAlignment.Center;
        value.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        slider.Style = (Style)FindResource("Range");
        slider.VerticalAlignment = VerticalAlignment.Center;
        slider.MinWidth = 0;
        row.Children.Add(slider);
        return row;
    }

    static StackPanel QRow(double top) => new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, top, 0, 0) };

    static Grid Row(string label, TextBlock value)
    {
        var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        g.Children.Add(new TextBlock { Text = label, FontFamily = Mono, FontSize = 12, Foreground = Dim });
        value.FontFamily = Mono; value.FontSize = 12; value.FontWeight = FontWeights.Bold; value.Foreground = Fg;
        value.HorizontalAlignment = HorizontalAlignment.Right; value.Text = "–";
        g.Children.Add(value);
        return g;
    }

    static bool Flag(string k) => Store.Get("mico." + k, false);
    static void Flag(string k, bool on) => Store.Set("mico." + k, on);

    void ShowZoom()
    {
        var v = Math.Round(homeZoom * 100);
        if (Math.Abs(qSize.Value - v) > 0.5) qSize.Value = v;
        qSizeV.Text = v + "%";
    }

    // =====================================================================
    //  layout: the render scaled so its screen rectangle holds the picture (UI.layout)
    // =====================================================================
    public void Layout(string? mode = null)
    {
        mode ??= AppState.ScaleMode;
        if (rig == null) { LayoutNoRig(); return; }
        const double capH = 13;      // cap.offsetHeight: one 11px line
        double aw = rigHost.ActualWidth - 40, ah = rigHost.ActualHeight - 24 - (bare ? 44 : capH + 14);
        if (aw <= 0 || ah <= 0) return;
        var dpr = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var S = rig.Screen;
        var maxW = (bare ? Math.Min(aw, ah * AppState.W / AppState.H) : S.Width * Math.Min(aw / rig.W, ah / rig.H)) * homeZoom;
        double cssW;
        if (mode == "fit") cssW = maxW;
        else if (int.TryParse(mode, out var n) && n > 0) cssW = n * AppState.W;
        else
        {
            var k = Math.Floor(maxW * dpr / AppState.W);
            cssW = k >= 1 && k * AppState.W / dpr >= maxW * 0.94 ? k * AppState.W / dpr : maxW;
        }
        cssW = Math.Max(96, cssW);
        if (bare)
        {
            var cssH = cssW * AppState.H / AppState.W;
            stage.Width = cssW; stage.Height = cssH;
            Place(glass, 0, 0, cssW, cssH);
            return;
        }
        K = cssW / S.Width;
        stage.Width = rig.W * K; stage.Height = rig.H * K;
        Place(rigImg, 0, 0, stage.Width, stage.Height);
        Place(glass, S.X * K, S.Y * K, S.Width * K, S.Height * K);
        foreach (var (b, c) in new[] { (rPower, rig.Power), (rReset, rig.Reset), (rEject, rig.Eject) })
        {
            var d = c.R * 2.3 * K;
            Place(b, c.X * K - d / 2, c.Y * K - d / 2, d, d);
        }
        var ld = rig.Led.R * 2.6 * K;
        Place(ledDot, rig.Led.X * K - ld / 2, rig.Led.Y * K - ld / 2, ld, ld);
        Place(ledGlow, rig.Led.X * K - ld / 2 - 3, rig.Led.Y * K - ld / 2 - 3, ld + 6, ld + 6);
        layer.Width = stage.Width; layer.Height = stage.Height;
        if (slotNode != null && !flying) slotNode.Pose = SlotPose(1);
    }

    void LayoutNoRig()
    {
        double aw = rigHost.ActualWidth - 40, ah = rigHost.ActualHeight - 68;
        if (aw <= 0 || ah <= 0) return;
        var w = Math.Max(96, Math.Min(aw, ah * AppState.W / AppState.H) * homeZoom);
        stage.Width = w; stage.Height = w * AppState.H / AppState.W;
        Place(glass, 0, 0, stage.Width, stage.Height);
    }

    static void Place(FrameworkElement e, double x, double y, double w, double h)
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y); e.Width = Math.Max(0, w); e.Height = Math.Max(0, h);
    }

    void SetView(string v)
    {
        bare = v == "bare";
        Store.Set("mico.view", v);
        (bare ? segBare : segTv).IsChecked = true;
        var show = bare ? Visibility.Collapsed : Visibility.Visible;
        rigImg.Visibility = rPower.Visibility = rReset.Visibility = rEject.Visibility = ledDot.Visibility = ledGlow.Visibility = layer.Visibility = show;
        cap.Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
        bareRow.Visibility = bare ? Visibility.Visible : Visibility.Collapsed;
        glass.CornerRadius = new CornerRadius(bare ? 8 : AppState.S.Crt ? 3 : 3);
        glass.Background = bare ? Brushes.Black : Brushes.Transparent;
        glass.BorderBrush = bare ? B("#1AFFFFFF") : null;
        glass.BorderThickness = new Thickness(bare ? 1 : 0);
        glass.Effect = bare ? new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 24, Direction = 270, BlurRadius = 60, Opacity = 0.45, Color = Colors.Black } : null;
        screen.DrawGlass = bare;
        if (!bare) Glow();
        Layout();
    }

    bool crtActive;
    void ApplyCrt()
    {
        var on = AppState.S.Crt;
        qCrt.IsChecked = on;
        // crt.js draws the whole tube inside the screen view (Screen/Crt.cs); the plain CSS look is never needed
        crtLines.Visibility = crtShine.Visibility = Visibility.Collapsed;
        if (on && !crtActive) Crt.Power(AppState.Powered, true);
        crtActive = on;
        screen.BeginAnimation(OpacityProperty, null);
        screenScale.BeginAnimation(ScaleTransform.ScaleXProperty, null); screenScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        screenScale.ScaleX = screenScale.ScaleY = 1;
        screen.Opacity = on || AppState.Powered ? 1 : 0;
        Glow();
    }

    /// <summary>body.crt #stage.on #tvGlass: a soft blue glow round a lit tube.</summary>
    void Glow()
    {
        glass.Effect = bare ? glass.Effect : AppState.S.Crt && AppState.Powered
            ? new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 40, Color = Color.FromRgb(140, 170, 255), Opacity = 0.22 }
            : null;
    }

    // =====================================================================
    //  console state: power light, the tube switching on / off, the slot following APP.cart
    // =====================================================================
    void OnState()
    {
        var on = AppState.Powered;
        ledDot.Fill = on ? new RadialGradientBrush(new GradientStopCollection
        {
            new(Colors.White, 0), new(Colors.White, 0.18 / 0.72), new(Color.FromRgb(0xff, 0x4a, 0x3a), 0.30 / 0.72), new(Color.FromRgb(0xe0, 0x10, 0x10), 0.60 / 0.72), new(Colors.Transparent, 1),
        }) : Brushes.Transparent;
        ledGlow.Fill = on ? new SolidColorBrush(Color.FromArgb(153, 255, 50, 40)) : Brushes.Transparent;
        if (on != lastPowered)
        {
            if (!AppState.S.Crt) screen.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(350)));
            Crt.Power(on);                                          // with the tube on, it switches on / off itself
            screen.Invalidate();
            if (on) Sfx.TvOn(); else Sfx.TvOff();
            lastPowered = on;
            Glow();
        }
        SyncSlot();
    }

    /// <summary>A cartridge put in or taken out without this view (Dev tab, --play): the slot shows it.</summary>
    void SyncSlot()
    {
        if (busy || flying) return;
        var c = AppState.Cart;
        if (c != null && (slotNode == null || slotInfo?.Name != c.Name || slotInfo.Dev != c.Dev))
        {
            if (slotNode != null) Detach(slotNode);
            var i = AppState.SlotInfo;
            if (i == null) return;
            var node = NodeOf(i);
            Detach(node);
            layer.Children.Add(node);
            slotNode = node; slotInfo = i;
            node.Pose = SlotPose(1);
            Clickable(node);
            if (OnHome) RenderShelf();
        }
        else if (c == null && slotNode != null)
        {
            Detach(slotNode);
            slotNode = null; slotInfo = null;
            if (OnHome) RenderShelf();
        }
    }

    void Clickable(CartVisual node)
    {
        node.Cursor = Cursors.Hand;
        node.ToolTip = "Click to eject";
        node.MouseLeftButtonUp -= SlotClick;
        node.MouseLeftButtonUp += SlotClick;
    }
    void SlotClick(object s, MouseButtonEventArgs e) { if (ReferenceEquals(s, slotNode)) { e.Handled = true; _ = Eject(); } }

    CartVisual NodeOf(GameInfo i)
    {
        if (i.Dev || i.File) return new CartVisual(i);
        if (cartNodes.TryGetValue(i.Name, out var n) && ReferenceEquals(n.Info, i)) return n;
        if (n != null && ReferenceEquals(n, slotNode)) return n;
        return cartNodes[i.Name] = new CartVisual(i);
    }

    static void Detach(UIElement n)
    {
        if (VisualTreeHelper.GetParent(n) is Panel p) p.Children.Remove(n);
    }

    // =====================================================================
    //  poses
    // =====================================================================
    CartPose SlotPose(double depth)
    {
        // without assets/rig.json (no TV art) there is no slot: the cartridge goes in under the picture, at a third of its width
        var sl = rig?.Slot ?? new Rect(stage.Width / 3, stage.Height + 12, stage.Width / 3, stage.Width / 3 * THICK / CW);
        double k = rig == null ? 1 : K;
        double s = Math.Min(0.99 * sl.Width / CW, 0.99 * sl.Height / THICK) * k, L = CH * s;
        double o = L / 2 + 30 * k, home = -L / 2 + 3 * k;
        return new CartPose((sl.X + sl.Width / 2) * k, (sl.Y + sl.Height / 2) * k, o + (home - o) * depth, -180, 90, s);
    }

    CartPose ShelfPose(RackItem it) => new(it.Cell.Width / 2, 12 + CH * shelfS / 2, 0, 0, 0, shelfS);

    CartPose ShelfPoseInLayer(RackItem it)
    {
        var p = ShelfPose(it);
        var pt = it.Cell.TransformToVisual(layer).Transform(new Point(p.X, p.Y));
        return p with { X = pt.X, Y = pt.Y };
    }

    static double InOut(double t) => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;

    /// <summary>arc(): a curve that rises, crosses over and comes down in front of the target.</summary>
    static Task Arc(CartVisual node, CartPose a, CartPose b, double lift, double ms, Action<double>? extra = null)
    {
        double cx = (a.X + b.X) / 2, cy = Math.Min(a.Y, b.Y) - lift, cz = Math.Max(a.Z, b.Z) + 80;
        return node.Animate(ms, Ease.Linear, u =>
        {
            double t = InOut(u), v = 1 - t, r = Math.Min(1, InOut(u) * 1.15);
            return new CartPose(v * v * a.X + 2 * v * t * cx + t * t * b.X, v * v * a.Y + 2 * v * t * cy + t * t * b.Y, v * v * a.Z + 2 * v * t * cz + t * t * b.Z,
                a.Ry + (b.Ry - a.Ry) * r, a.Rx + (b.Rx - a.Rx) * r, a.S + (b.S - a.S) * t);
        }, extra);
    }

    void Clunk()
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(250) };
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(2, KeyTime.FromPercent(0.4), new SineEase()));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new SineEase()));
        clunkT.BeginAnimation(TranslateTransform.YProperty, a);
    }

    static Task Delay(double ms) => Task.Delay(TimeSpan.FromMilliseconds(ms));
    Task NextFrame()
    {
        var tcs = new TaskCompletionSource();
        Dispatcher.BeginInvoke(() => { UpdateLayout(); tcs.TrySetResult(); }, DispatcherPriority.Loaded);
        return tcs.Task;
    }

    // =====================================================================
    //  insert / eject
    // =====================================================================
    sealed record From(RackItem? Cell = null, Rect? LayerRect = null);

    async Task Insert(GameInfo i, From? from, byte[]? rom = null)
    {
        if (busy) return;
        rom ??= Games.Rom(i.Name);
        if (rom == null)
        {
            MessageBox.Show($"{i.Title} could not be loaded (see the Dev tab log).", "MICO");
            if (held != null) { Detach(held); held = null; RenderShelf(); }
            return;
        }
        busy = true;
        try
        {
            if (AppState.Cart != null) await Eject(true);
            // the shelf may have been redrawn while the old cartridge went back: find this one's spot again
            if (from?.Cell is { } oldCell && !items.Contains(oldCell))
            {
                var c = items.FirstOrDefault(x => x.Name == i.Name && x.Cart != null);
                from = c != null ? new From(c) : null;
            }
            var node = NodeOf(i);
            node.Stop();
            Layout();
            if (HomeOnScreen && from != null)
            {
                CartPose start;
                if (from.Cell != null) start = ShelfPoseInLayer(from.Cell);
                else
                {
                    var r = from.LayerRect!.Value;
                    start = new CartPose(r.Left + r.Width / 2, r.Top + r.Height / 2, 0, 0, 0, r.Width / CW);
                }
                flying = true;
                Detach(node);
                node.Pose = start;
                layer.Children.Add(node);                // the cartridge itself leaves the shelf (or the box)
                held = null;
                slotNode = node; slotInfo = i;
                if (from.Cell != null) RenderShelf();
                var s0 = SlotPose(0);
                var front = s0 with { Y = s0.Y - 6 * K };
                await Arc(node, start, front, Math.Max(90, stage.ActualHeight * 0.3), 1150);
                _ = Delay(40).ContinueWith(_ => Dispatcher.Invoke(Sfx.SlideIn));
                var s1 = SlotPose(1);
                await node.Animate(420, Ease.Bezier(.5, 0, .75, .3), p => p < 0.25 ? CartPose.Lerp(front, s0, p / 0.25) : CartPose.Lerp(s0, s1, (p - 0.25) / 0.75));
                Clunk(); Sfx.Seat();
                flying = false;
            }
            else
            {
                Detach(node);
                layer.Children.Add(node); slotNode = node; slotInfo = i; held = null;
                node.Pose = SlotPose(1);
                if (OnHome) Sfx.Seat();
            }
            Clickable(node);
            AppState.SetCart(new SlotCart(i.Name, i.Title, rom, Games.Builtin.TryGetValue(i.Name, out var ci) ? ci : i.File ? fileArt : null, i.Dev, i.File));
            AppState.Power(true);
            if (!i.Dev && !i.File) Games.AddRecent(i.Name);
            if (OnHome) { RenderShelf(); screen.Focus(); }
        }
        finally { busy = false; flying = false; }
    }

    /// <summary>Eject: the cartridge slides out and flies back to its shelf spot (or up and away if it has none).</summary>
    public async Task Eject(bool inner = false)
    {
        if (AppState.Cart == null || (busy && !inner)) return;
        if (!inner) busy = true;
        var node = slotNode; var i = slotInfo;
        try
        {
            AppState.SetCart(null);
            if (node != null && OnHome) Sfx.Eject();
            if (node != null && HomeOnScreen)
            {
                flying = true;
                Layout();
                await node.Animate(380, Ease.Bezier(.2, .9, .3, 1.15), p => CartPose.Lerp(SlotPose(1), SlotPose(-0.05), p));
                slotNode = null; slotInfo = null;
                bool ShelfShown() => !Flag("shelfOff") && !Flag("rackMin") && rackScroll.IsVisible;
                RackItem? CellOf() => i == null ? null : items.FirstOrDefault(x => x.Name == i.Name);
                RenderShelf(node);                         // its shelf spot comes back, still empty
                if (!inner && CellOf() == null && i != null && Games.Recent.Contains(i.Name) && ShelfShown()) { shelfMode = "recent"; tabRecent.IsChecked = true; RenderShelf(node); }
                var cell = ShelfShown() ? CellOf() : null;
                if (cell != null) { cell.Cell.BringIntoView(); await NextFrame(); }
                var o = SlotPose(-0.05);
                if (cell != null)
                {
                    await Arc(node, o, ShelfPoseInLayer(cell), Math.Max(90, stage.ActualHeight * 0.3), 950);
                    Detach(node);
                    RenderShelf();
                    Flash(i!.Name);
                }
                else
                {
                    var to = o with { Y = o.Y - stage.ActualHeight * 0.4, Z = o.Z + 200, Rx = 30 };
                    await node.Animate(600, Ease.EaseIn, p => { node.Opacity = 1 - p; return CartPose.Lerp(o, to, p); });
                    Detach(node); node.Opacity = 1;
                }
            }
            else if (node != null) Detach(node);
            slotNode = null; slotInfo = null;
            if (OnHome) RenderShelf();
        }
        finally { flying = false; if (!inner) busy = false; }
    }

    /// <summary>.rackItem.flash: the cartridge that came back lights up (brightness 1.6 at 30%, .9s).</summary>
    void Flash(string name)
    {
        var it = items.FirstOrDefault(x => x.Name == name);
        if (it?.Cart == null) return;
        it.Cart.Flash();
    }

    // ---------- the hooks other views use ----------
    Rect WindowRectToLayer(Rect r)
    {
        if (Win?.Content is not Visual root) return r;
        var t = root.TransformToVisual(layer);
        return new Rect(t.Transform(r.TopLeft), t.Transform(r.BottomRight));
    }

    async Task PlayFromRect(GameInfo i, Rect r)
    {
        Win?.ShowTab("home");
        await NextFrame();
        Layout();
        await Insert(i, new From(LayerRect: WindowRectToLayer(r)));
    }

    async Task ShelveFromRect(GameInfo i, Rect r)
    {
        if (busy || flying) return;
        shelfMode = "fav"; tabFav.IsChecked = true;
        if (slotInfo?.Name == i.Name) { Win?.ShowTab("home"); return; }
        busy = true;
        try
        {
            foreach (var k in new[] { "shelfOff", "rackMin" }) if (Flag(k)) Flag(k, false);
            SyncPanels();
            Win?.ShowTab("home");
            await NextFrame();
            var node = NodeOf(i);
            held = node;
            RenderShelf();
            await NextFrame();
            var item = items.FirstOrDefault(x => x.Name == i.Name);
            if (item == null) { held = null; RenderShelf(); return; }
            item.Cell.BringIntoView(); await NextFrame();
            var lr = WindowRectToLayer(r);
            var start = new CartPose(lr.Left + lr.Width / 2, lr.Top + lr.Height / 2, 0, 0, 0, lr.Width / CW);
            Detach(node);
            node.Pose = start;
            layer.Children.Add(node);
            await Arc(node, start, ShelfPoseInLayer(item), 150, 950);
            Detach(node);
            held = null;
            RenderShelf();
            Flash(i.Name);
        }
        finally { busy = false; }
    }

    // the box art of the .mico file being inserted (played once, not in the Library)
    CartInfo? fileArt;

    Task InsertSlotCart(SlotCart c)
    {
        var i = c.Dev ? Games.DevInfo(c.Rom) : c.File ? Games.FileInfo(c.Name, c.Title, c.Rom, c.Info) : Games.MakeInfo(c.Name, c.Title, c.Rom);
        if (c.File) fileArt = c.Info;
        From? from = null;
        if (c.File && HomeOnScreen)
        {
            var w = Math.Max(80, stage.ActualWidth * 0.2);   // a cartridge file drops in from above the MICO
            from = new From(LayerRect: new Rect(stage.ActualWidth / 2 - w / 2, -w * 1.4, w, w * CH / CW));
        }
        return Insert(i, from, c.Rom);
    }

    // =====================================================================
    //  the shelf
    // =====================================================================
    void RenderShelf(CartVisual? away = null)
    {
        if (tabFav == null) return;
        (shelfMode == "fav" ? tabFav : tabRecent).IsChecked = true;
        var list = (shelfMode == "fav" ? Games.Favs : Games.Recent).Where(Games.Has).ToList();
        foreach (var it in items) if (it.Cart != null && VisualTreeHelper.GetParent(it.Cart) == it.Host) it.Host.Children.Remove(it.Cart);
        items.Clear();
        rack.Children.Clear();
        if (list.Count == 0) { ShowEmpty(); return; }
        FitShelf(list.Count);
        foreach (var n in list)
        {
            var i = Games.Info(n);
            var host = new Canvas { ClipToBounds = false };
            var capT = new TextBlock
            {
                Text = i.Title, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Dim, TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, 6),
            };
            var g = new Grid();
            g.Children.Add(host);
            var cell = new Border { CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Child = g, Cursor = Cursors.Hand };
            var it = new RackItem { Name = n, Cell = cell, Host = host, Cap = capT };
            var inside = slotInfo?.Name == n && !(slotInfo?.Dev ?? false);
            cartNodes.TryGetValue(n, out var node);
            if (inside || (away != null && node == away) || (held != null && node == held))
            {
                var hole = new Grid { Width = CW * shelfS, Height = CH * shelfS, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0) };
                hole.Children.Add(new Rectangle { Stroke = B("#40FFFFFF"), StrokeThickness = 2, StrokeDashArray = [3, 2], RadiusX = 10, RadiusY = 10 });
                if (inside && shelfS > 0.3)
                    hole.Children.Add(new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        Children = { new SpacedText { Text = "IN THE", Spacing = 2, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center }, new SpacedText { Text = "CONSOLE", Spacing = 2, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center } },
                    });
                g.Children.Add(hole);
            }
            else
            {
                var c = NodeOf(i);
                c.Stop();
                Detach(c);
                c.Opacity = 1; c.ToolTip = null; c.Cursor = null;
                host.Children.Add(c);
                it.Cart = c;
                cell.MouseMove += (_, e) =>
                {
                    if (VisualTreeHelper.GetParent(c) != host || flying) return;
                    var p = ShelfPose(it);
                    var pos = e.GetPosition(cell);
                    double mx = Math.Clamp((pos.X - p.X) / (CW * p.S * 0.9), -1, 1), my = Math.Clamp((pos.Y - p.Y) / (CH * p.S * 0.9), -1, 1);
                    _ = c.GlideTo(p with { Y = p.Y - 6, Z = 30, Ry = mx * 30, Rx = -my * 22, S = p.S * 1.04 }, 160, Ease.EaseOut);
                };
                cell.MouseLeave += (_, _) => { if (VisualTreeHelper.GetParent(c) == host && !flying) _ = c.GlideTo(ShelfPose(it), 160, Ease.EaseOut); };
            }
            g.Children.Add(capT);
            cell.ToolTip = inside ? "In the console: click to eject" : $"Play {i.Title}";
            cell.MouseEnter += (_, _) => { cell.Background = B("#0FFFFFFF"); capT.Foreground = Fg; };
            cell.MouseLeave += (_, _) => { cell.Background = Brushes.Transparent; capT.Foreground = Dim; };
            cell.MouseLeftButtonUp += (_, _) => { if (slotInfo?.Name == n) _ = Eject(); else _ = Insert(i, new From(it)); };
            items.Add(it);
            rack.Children.Add(cell);
        }
        PlaceCells();
    }

    void ShowEmpty()
    {
        var fav = shelfMode == "fav";
        var tb = new TextBlock { TextAlignment = TextAlignment.Center, Foreground = Dim, FontSize = 14, LineHeight = 22.4, TextWrapping = TextWrapping.Wrap };
        if (fav)
        {
            tb.Inlines.Add("No favorites yet."); tb.Inlines.Add(new LineBreak());
            tb.Inlines.Add("Find a game in the Library and press "); tb.Inlines.Add(new Bold(new Run("★ Add to favorites")) { Foreground = Fg }); tb.Inlines.Add(".");
        }
        else { tb.Inlines.Add("Nothing played yet."); tb.Inlines.Add(new LineBreak()); tb.Inlines.Add("The last five games you play show up here."); }
        var b = new Button { Content = "Open the Library", Style = (Style)FindResource("BtnHot"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 32, 0, 0) };
        b.Click += (_, _) => Win?.ShowTab("library");
        var sp = new StackPanel { Width = Math.Max(0, rackScroll.ActualWidth - 24 - 20) };
        sp.Children.Add(tb); sp.Children.Add(b);
        Canvas.SetLeft(sp, 22); Canvas.SetTop(sp, 14 + 30);
        rack.Children.Add(sp);
        rack.Height = 14 + 30 + 130 + 30 + 20;
    }

    /// <summary>fitShelf(): as many columns as it takes to show every cartridge without scrolling.</summary>
    void FitShelf(int n)
    {
        double W = rackScroll.ActualWidth - 24, H = rackScroll.ActualHeight - 34;
        if (W <= 0) return;
        const double gx = 8, gy = 6;
        double CellH(double s) => CH * s + 12 + 30;
        (int cols, double s)? best = null;
        for (var c = 2; c <= 5; c++)
        {
            var s = Math.Min(0.5, ((W - gx * (c - 1)) / c) * 0.82 / CW);
            if (s < 0.17) break;
            int rows = (n + c - 1) / c;
            var fits = rows * CellH(s) + (rows - 1) * gy <= H;
            if (best == null || fits) best = (c, s);
            if (fits) break;
        }
        if (best == null) return;
        cols = best.Value.cols; shelfS = best.Value.s;
    }

    void PlaceCells()
    {
        var W = rackScroll.ActualWidth - 24;
        if (items.Count == 0 || W <= 0) return;
        const double gx = 8, gy = 6;
        double cw = (W - gx * (cols - 1)) / cols, ch = CH * shelfS + 12 + 30;
        for (var k = 0; k < items.Count; k++)
        {
            var it = items[k];
            int r = k / cols, c = k % cols;
            Place(it.Cell, 12 + c * (cw + gx), 14 + r * (ch + gy), cw, ch);
            if (it.Cart != null && VisualTreeHelper.GetParent(it.Cart) == it.Host) it.Cart.Pose = ShelfPose(it);
        }
        int rows = (items.Count + cols - 1) / cols;
        rack.Height = 14 + rows * ch + (rows - 1) * gy + 20;
    }

    string lastRack = "";
    void ReposeShelf()
    {
        var key = rackScroll.ActualWidth + "x" + rackScroll.ActualHeight;
        if (key != lastRack && !flying && rackScroll.ActualWidth > 0)
        {
            lastRack = key;
            if (items.Count > 0) { FitShelf(items.Count); PlaceCells(); }
            else if (rack.Children.Count > 0) RenderShelf();
        }
    }

    // ---------- panels: minimize / hide / details ----------
    void SyncPanels()
    {
        bool rmin = Flag("rackMin"), pmin = Flag("perfMin"), off = Flag("shelfOff"), det = Flag("perfDetail");
        rackMin.Content = rmin ? "+" : "–"; rackMin.ToolTip = rmin ? "Show the cartridges" : "Minimize";
        perfMinB.Content = pmin ? "+" : "–"; perfMinB.ToolTip = pmin ? "Show the performance meters" : "Minimize";
        perfMore.IsChecked = det;
        shelfGrid.Visibility = off ? Visibility.Collapsed : Visibility.Visible;
        rail.Visibility = off ? Visibility.Visible : Visibility.Collapsed;
        shelfSplit.Visibility = off ? Visibility.Collapsed : Visibility.Visible;
        if (off) { shelf.Width = 42; }
        else
        {
            var saved = Store.Get<double?>("mico.size.shelf", null);
            shelf.Width = saved is > 0 ? saved.Value : 350;
        }
        tabFav.Visibility = Visibility.Visible;
        ((FrameworkElement)tabFav.Parent).Visibility = Visibility.Visible;
        var segBorder = (FrameworkElement)((FrameworkElement)tabFav.Parent).Parent;
        segBorder.Visibility = rmin ? Visibility.Collapsed : Visibility.Visible;
        shelfTop.Margin = new Thickness(16, 12, 16, rmin ? 12 : 0);
        rackScroll.Visibility = rmin ? Visibility.Collapsed : Visibility.Visible;
        perfSplit.Visibility = rmin || pmin ? Visibility.Collapsed : Visibility.Visible;
        perfBody.Visibility = pmin ? Visibility.Collapsed : Visibility.Visible;
        shelfGrid.RowDefinitions[1].Height = rmin ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        if (rmin && !pmin)
        {
            shelfGrid.RowDefinitions[4].Height = new GridLength(1, GridUnitType.Star);
            perf.Height = double.NaN; perf.MaxHeight = double.PositiveInfinity;
        }
        else
        {
            shelfGrid.RowDefinitions[4].Height = GridLength.Auto;
            if (pmin) perf.Height = double.NaN;
            else { var v = Store.Get<double?>("mico.size.perf", null); perf.Height = v is > 0 ? v.Value : double.NaN; }
            perf.MaxHeight = rmin ? double.PositiveInfinity : Math.Max(0, shelf.ActualHeight - 400);
        }
        PlaceRes();
        Dispatcher.BeginInvoke(() => { ReposeShelf(); Layout(); }, DispatcherPriority.Loaded);
    }

    void PlaceRes()
    {
        var det = Flag("perfDetail");
        perfDetail.Visibility = det ? Visibility.Visible : Visibility.Collapsed;
        if (det && perfDetail.Child == null)
        {
            AppState.DevInit();
            res ??= new ResourcesPanel();
            perfDetail.Child = res;
        }
    }

    // ---------- performance (every 250 ms) ----------
    readonly List<double> hist = [];
    int perfF;
    DateTime perfT = DateTime.UtcNow;
    static readonly Brush GoodBr = B("#A7F070"), WarnBr = B("#FFCD75"), BadBr = B("#EF7D57");

    void PerfTick()
    {
        var m = AppState.Machine;
        var now = DateTime.UtcNow;
        var live = AppState.Powered && AppState.Loaded && AppState.Running;
        var fps = live ? Math.Max(0, (m.Frame - perfF) * 1000 / Math.Max(1, (now - perfT).TotalMilliseconds)) : 0;
        perfF = m.Frame; perfT = now;
        var cpu = live && !m.Booting ? (m.Overrun ? 1 : m.LastCycles / (double)Hw.CYCLES_PER_FRAME) : 0;
        hist.Add(cpu); if (hist.Count > 60) hist.RemoveAt(0);
        if (!OnHome) return;
        var peak = Math.Max(0, hist.TakeLast(8).DefaultIfEmpty(0).Max());
        perfState.Text = !AppState.Powered ? "off" : AppState.Cart == null ? "no cartridge" : m.Halted ? (m.Pirate ? "pirate copy" : "no license")
            : m.Booting ? "booting" : AppState.Running ? (m.DevBoot ? "running (dev mode)" : "running") : "paused";
        perfFps.Text = live ? $"{Math.Round(Math.Min(Hw.FPS, fps))} / {Hw.FPS}" : "–";
        perfCpu.Text = live ? (m.Overrun ? "SLOWDOWN" : $"{Math.Round(cpu * 100)}% · peak {Math.Round(peak * 100)}%") : "–";
        perfCpuBar.Set(cpu, cpu > 0.9 ? BadBr : cpu > 0.7 ? WarnBr : GoodBr);
        Stats? st = null;
        try { st = live ? m.GetStats() : null; } catch { st = null; }
        perfSpr.Text = st != null ? $"{st.Sprites} / {Hw.SPR_COUNT} · peak {st.PeakSprites}" : "–";
        perfCol.Text = live && !m.Booting ? $"{new HashSet<uint>(m.Screen).Count} / 64" : "–";
        perfRom.Text = AppState.Cart != null ? $"{AppState.Cart.Rom.Length} / {Hw.ROM_SIZE} B" : "–";
        spark.Set(hist);
    }

    /// <summary>#perfSpark: the CPU history as a filled curve (300 x 38 canvas, stretched to the panel width).</summary>
    sealed class Spark : FrameworkElement
    {
        double[] h = [];
        public Spark() { Height = 38; SnapsToDevicePixels = true; }
        public void Set(IEnumerable<double> v) { h = v.ToArray(); InvalidateVisual(); }
        static readonly Brush Fill = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(217, 255, 95, 109), 0), new(Color.FromArgb(191, 255, 205, 117), 0.35), new(Color.FromArgb(140, 167, 240, 112), 1),
        }, 90);
        static readonly Brush Track = B("#40000000");
        static readonly Pen Mid = new(B("#1FFFFFFF"), 1 * 300 / 300.0);
        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, W, H), 6, 6);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), 6, 6));
            // drawn in the canvas's 300 x 38 pixels, then stretched like the page's canvas
            dc.PushTransform(new ScaleTransform(W / 300, H / 38));
            dc.DrawLine(Mid, new Point(0, 38 * 0.3 + 0.5), new Point(300, 38 * 0.3 + 0.5));
            if (h.Length > 0)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(0, 38), true, true);
                    for (var k = 0; k < h.Length; k++) c.LineTo(new Point(300 - (h.Length - 1 - k) * (300 / 59.0), 38 - 2 - h[k] * (38 - 4)), true, false);
                    c.LineTo(new Point(300, 38), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(Fill, null, g);
            }
            dc.Pop(); dc.Pop();
        }
    }
}

/// <summary>CSS cubic-bezier() as a WPF easing function.</summary>
public sealed class BezierEase : EasingFunctionBase
{
    readonly double x1, y1, x2, y2;
    readonly Func<double, double> f;
    public BezierEase(double x1, double y1, double x2, double y2)
    {
        (this.x1, this.y1, this.x2, this.y2) = (x1, y1, x2, y2);
        f = Library.Ease.Bezier(x1, y1, x2, y2);
        EasingMode = EasingMode.EaseIn;      // EaseInCore is the whole curve
    }
    protected override double EaseInCore(double t) => f(t);
    protected override Freezable CreateInstanceCore() => new BezierEase(x1, y1, x2, y2);
}
