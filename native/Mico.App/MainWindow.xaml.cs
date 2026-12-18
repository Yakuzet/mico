using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Mico.App.Library;
using Mico.App.Screen;
using Mico.App.Shell;
using Mico.Core;

namespace Mico.App;

/// <summary>
/// The shell (index.html body): background, header with logo / tabs / Settings, footer, the three views,
/// the update bar, dialogs and the fullscreen picture.
/// </summary>
public partial class MainWindow : Window
{
    WindowState stateBeforeFullscreen;
    WindowStyle styleBeforeFullscreen;
    ResizeMode resizeBeforeFullscreen;
    public string Tab { get; private set; } = "home";
    readonly ScreenView fsScreen = new();

    public MainWindow()
    {
        InitializeComponent();
        FootVer.Text = "v" + Hw.Version;
        AppState.FxLayer = Fx;
        AppState.FullscreenHook = TogglePictureFullscreen;
        AppState.SettingsChanged += ApplySettings;
        AppState.Changed += () => Title = AppState.WindowTitle;
        Root.SizeChanged += (_, _) => ApplyBackground();
        ApplySettings();

        TabHome.Checked += (_, _) => ShowTab("home");
        TabLibrary.Checked += (_, _) => ShowTab("library");
        TabDev.Checked += (_, _) => ShowTab("dev");
        Logo.MouseLeftButtonDown += (_, _) => ShowTab("home");
        SettingsButton.Click += (_, _) => OpenSettings();

        FsHost.Children.Add(fsScreen);
        FsHost.SizeChanged += (_, _) => FitFullscreen();
        FsHost.MouseDown += (_, _) => fsScreen.Focus();
        fsScreen.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { TogglePictureFullscreen(); e.Handled = true; } };

        PreviewKeyDown += OnKey;
        PreviewMouseDown += (_, _) => Audio.Sfx.Awake = true;
        Loaded += (_, _) => Start();
        Closed += (_, _) => AppState.AudioStop();
        UpdateHost.Content = new UpdateBar(this);
    }

    void Start()
    {
        var a = Environment.GetCommandLineArgs();
        Games.WatchGames();
        // --play <cart>: that cartridge is in the console when the app opens (?play= in the page)
        var pi = Array.IndexOf(a, "--play");
        string? play = pi >= 0 && pi + 1 < a.Length ? a[pi + 1] : null;
        var tab = StartTab() ?? (play != null ? "home" : Store.Get("mico.tab", "home"));
        ShowTab(tab);
        // --add <file.mico|.asm>: add a game to the Library; --play <file.mico|.asm>: play a file once
        var ai = Array.IndexOf(a, "--add");
        if (ai >= 0 && ai + 1 < a.Length)
        {
            var bad = new List<string>();
            var added = Games.AddFiles([a[ai + 1]], bad);
            foreach (var b in bad) AppState.ShowLog(b);
        }
        if (play != null && System.IO.File.Exists(play) && System.Text.RegularExpressions.Regex.IsMatch(play, @"\.(mico|asm)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            try
            {
                var c = Games.ReadCart(play);
                var title = c.Art?.Title ?? Games.TitleOf(play);
                AppState.SetCart(new SlotCart(System.IO.Path.GetFileNameWithoutExtension(play), title, c.Rom, c.Art, File: true));
                AppState.Power(true);
            }
            catch (Exception e) { AppState.ShowLog(e.Message); }
        }
        else if (play != null && Games.Has(play) && Games.Rom(play) is { } rom)
        {
            var i = Games.Info(play);
            AppState.SetCart(new SlotCart(play, i.Title, rom, Games.Builtin.TryGetValue(play, out var ci) ? ci : null));
            Games.AddRecent(play);
        }
        if (a.Contains("--crt")) { AppState.S.Crt = true; AppState.SaveSettings(store: false); }   // for checks: the tube on, not saved
        AppState.HomeInit();
        AppState.Emit();
        Title = AppState.WindowTitle;
        UpdateBar.AfterStart(this);
        if (a.Contains("--settings")) OpenSettings();          // for checks: the Settings window open
        var si = Array.IndexOf(a, "--shot");
        if (si >= 0 && si + 1 < a.Length) ShotAndExit(a[si + 1]);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var a = Environment.GetCommandLineArgs();
        var si = Array.IndexOf(a, "--size");
        if (si >= 0 && si + 1 < a.Length && a[si + 1].Split('x') is [var w, var h])
        {
            // the size of the inside of the window (like a browser viewport): the frame is added once it is known
            double cw = double.Parse(w), ch = double.Parse(h);
            Width = cw; Height = ch;
            void Fit(object? s, EventArgs e)
            {
                ContentRendered -= Fit;
                if (Content is FrameworkElement r && r.ActualWidth > 0) { Width += cw - r.ActualWidth; Height += ch - r.ActualHeight; }
            }
            ContentRendered += Fit;
        }
    }

    // --shot <file.png> [--size WxH] [--wait ms]: renders the window to a PNG and exits (checks without a person)
    void ShotAndExit(string file)
    {
        var a = Environment.GetCommandLineArgs();
        var wi = Array.IndexOf(a, "--wait");
        var ms = wi >= 0 && wi + 1 < a.Length ? int.Parse(a[wi + 1]) : 2000;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var root = (FrameworkElement)Content;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var f = System.IO.File.Create(file)) enc.Save(f);
            Application.Current.Shutdown();
        };
        t.Start();
    }

    // command line: --home / --library / --dev pick the tab
    static string? StartTab()
    {
        var args = Environment.GetCommandLineArgs();
        return new[] { "home", "library", "dev" }.FirstOrDefault(t => args.Contains("--" + t));
    }

    public event Action<string>? TabChanged;

    public void ShowTab(string tab)
    {
        if (tab is not ("home" or "library" or "dev")) tab = "home";
        var changed = tab != Tab || !IsLoaded;
        Tab = tab;
        (tab switch { "library" => TabLibrary, "dev" => TabDev, _ => TabHome }).IsChecked = true;
        foreach (var (page, name) in new (FrameworkElement, string)[] { (HomePage, "home"), (LibraryPage, "library"), (DevPage, "dev") })
        {
            var on = name == tab;
            if (on && page.Visibility != Visibility.Visible) ViewIn(page);
            page.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        Store.Set("mico.tab", tab);
        if (changed) TabChanged?.Invoke(tab);
    }

    /// <summary>.view.on: fade in and rise 8 px (.35s ease).</summary>
    static void ViewIn(FrameworkElement page)
    {
        var tt = new TranslateTransform(0, 8);
        page.RenderTransform = tt;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)) { EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(350)) { EasingFunction = ease });
    }

    // ---------- background (Settings: colours and pattern) ----------
    void ApplySettings()
    {
        ApplyBackground();
        Pattern.Fill = PatternBrush(AppState.S.Pattern);
    }

    void ApplyBackground()
    {
        var bg = AppState.S.Bg;
        Color C(int k) => Css3D.Hex(k < bg.Length ? bg[k] : "#000", Colors.Black);
        // linear-gradient(160deg, ...): the gradient line through the centre, long enough to reach the corners
        double w = Math.Max(1, Root.ActualWidth), h = Math.Max(1, Root.ActualHeight), a = 160 * Math.PI / 180;
        double dx = Math.Sin(a), dy = -Math.Cos(a), len = Math.Abs(w * dx) + Math.Abs(h * dy);
        var c = new Point(w / 2, h / 2);
        Bg.Fill = new LinearGradientBrush(new GradientStopCollection { new(C(0), 0), new(C(1), 0.62), new(C(2), 1) })
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(c.X - dx * len / 2, c.Y - dy * len / 2),
            EndPoint = new Point(c.X + dx * len / 2, c.Y + dy * len / 2),
        };
        Background = new SolidColorBrush(C(1));
    }

    public static Brush? PatternBrush(string pattern)
    {
        switch (pattern)
        {
            case "none": return null;
            case "grid":
            {
                var line = new SolidColorBrush(Color.FromArgb(15, 255, 255, 255));
                var g = new DrawingGroup();
                g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 28, 28))));
                g.Children.Add(new GeometryDrawing(line, null, new RectangleGeometry(new Rect(0, 0, 28, 1))));
                g.Children.Add(new GeometryDrawing(line, null, new RectangleGeometry(new Rect(0, 0, 1, 28))));
                return new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 28, 28), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            }
            case "stripes":
            {
                var col = Color.FromArgb(13, 255, 255, 255);
                double k = 28 / Math.Sqrt(2);
                return new LinearGradientBrush(new GradientStopCollection { new(col, 0), new(col, 0.5), new(Colors.Transparent, 0.5), new(Colors.Transparent, 1) })
                { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(k, -k), SpreadMethod = GradientSpreadMethod.Repeat };
            }
            default:
            {
                var g = new DrawingGroup();
                g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 18, 18))));
                var dot = new RadialGradientBrush(new GradientStopCollection
                    { new(Color.FromArgb(23, 255, 255, 255), 0), new(Color.FromArgb(23, 255, 255, 255), 0.75), new(Colors.Transparent, 1) });
                g.Children.Add(new GeometryDrawing(dot, null, new EllipseGeometry(new Point(9, 9), 1.6, 1.6)));
                return new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 18, 18), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            }
        }
    }

    // ---------- dialogs ----------
    public void OpenModal(FrameworkElement m)
    {
        ModalHost.Children.Add(m);
        m.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
        Shell.Effect ??= new System.Windows.Media.Effects.BlurEffect { Radius = 12, KernelType = System.Windows.Media.Effects.KernelType.Gaussian };   // .modal backdrop-filter: blur(6px), as ModalHost
    }
    public void CloseModal(FrameworkElement m)
    {
        ModalHost.Children.Remove(m);
        if (ModalHost.Children.Count == 0) Shell.Effect = null;
    }
    public bool ModalOpen => ModalHost.Children.Count > 0;

    public void OpenSettings()
    {
        if (ModalHost.Children.OfType<Views.SettingsView>().Any()) return;
        OpenModal(new Views.SettingsView(this));
    }

    // ---------- fullscreen ----------
    public bool IsFullscreen => WindowStyle == WindowStyle.None && WindowState == WindowState.Maximized;
    bool pictureFs;

    public void SetFullscreen(bool on)
    {
        if (on == IsFullscreen) return;
        if (on)
        {
            stateBeforeFullscreen = WindowState; styleBeforeFullscreen = WindowStyle; resizeBeforeFullscreen = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;      // re-maximize so the taskbar is covered
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = styleBeforeFullscreen == WindowStyle.None ? WindowStyle.SingleBorderWindow : styleBeforeFullscreen;
            ResizeMode = resizeBeforeFullscreen;
            WindowState = stateBeforeFullscreen;
        }
    }

    /// <summary>index.html toggleFullscreen: only the picture, on black, sharp whole-pixel scale.</summary>
    public void TogglePictureFullscreen()
    {
        pictureFs = !pictureFs;
        FsHost.Visibility = pictureFs ? Visibility.Visible : Visibility.Collapsed;
        SetFullscreen(pictureFs);
        if (pictureFs) { FitFullscreen(); fsScreen.Focus(); }
        else AppState.FocusScreenHook?.Invoke();
    }

    void FitFullscreen()
    {
        double aw = FsHost.ActualWidth, ah = FsHost.ActualHeight;
        if (aw <= 0 || ah <= 0) return;
        var dpr = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var k = Math.Max(1, Math.Floor(Math.Min(aw * dpr / AppState.W, ah * dpr / AppState.H)));
        fsScreen.Width = k * AppState.W / dpr; fsScreen.Height = k * AppState.H / dpr;
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        Audio.Sfx.Awake = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F11 || (key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)))
        {
            if (pictureFs) TogglePictureFullscreen(); else SetFullscreen(!IsFullscreen);
            e.Handled = true;
        }
        else if (key == Key.Escape)
        {
            if (pictureFs) { TogglePictureFullscreen(); e.Handled = true; }
            else if (ModalHost.Children.Count > 0 && ModalHost.Children[^1] is IClosable c) { c.Close(); e.Handled = true; }
        }
    }
}

/// <summary>A dialog that Esc closes.</summary>
public interface IClosable { void Close(); }
