using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.App.Dev;
using Mico.Core;
using Microsoft.Win32;

namespace Mico.App.Views;

/// <summary>
/// The Dev tab (#dev in index.html + its glue script): source editor, Assemble &amp; run, the screen, the log,
/// the RESOURCES meters and the pane splitters. The emulation itself runs in the shell's loop (AppState.Home.cs).
/// </summary>
public partial class DevView : UserControl
{
    readonly SourceEditor editor = new();
    readonly ResourcesPanel resources = new();
    readonly FrameworkElement screen = CoreBridge.NewScreen();
    readonly SplitHandle splitEd, splitInfo, splitLog;
    readonly List<CartInfo> examples;
    bool editorShown = true, sideSaved;
    Window? window;

    public DevView()
    {
        InitializeComponent();
        AppState.DevInit();

        // ---------- editor ----------
        EditorWrap.Content = editor;
        EditorWrap.SizeChanged += (_, _) => ClipRound(editor, EditorWrap, 20);

        // ---------- RESOURCES panel: heading, meters, help ----------
        InfoStack.Children.Add(new Mico.App.Controls.SpacedText { Text = "RESOURCES", FontSize = 11, FontWeight = FontWeights.Bold, FontFamily = DevTheme.Mono, Spacing = 3, Foreground = DevTheme.Lime, Height = 15.4, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) });
        InfoStack.Children.Add(resources);
        InfoStack.Children.Add(Help());

        // ---------- splitters (splitter() in ui.js) ----------
        splitEd = new SplitHandle { Vertical = true, Target = DevSide, Key = "devSide", Min = () => 320, Max = () => DevMain.ActualWidth - 300, After = FitScreen };
        splitInfo = new SplitHandle { Vertical = true, Target = Info, Key = "info", Min = () => 200, Max = () => 620, After = FitScreen };
        splitLog = new SplitHandle { Target = DevLogPanel, Key = "log", Min = () => 34, Max = () => StageWrap.ActualHeight - 150, After = FitScreen };
        SplitEdHost.Content = splitEd; SplitInfoHost.Content = splitInfo; SplitLogHost.Content = splitLog;
        splitEd.Restore(); splitInfo.Restore(); splitLog.Restore();
        sideSaved = !double.IsNaN(DevSide.Width);

        // ---------- bar ----------
        RunBtn.Click += (_, _) => Build();
        PauseBtn.Click += (_, _) => TogglePause();
        ResetBtn.Click += (_, _) => AppState.Reset();
        EjectBtn.Click += (_, _) => { AppState.Eject(); AppState.SetRomMeter(0); AppState.ShowLog("Cartridge ejected.", true); };
        SaveBtn.Click += (_, _) => SaveCart();
        OpenBtn.Click += (_, _) => OpenCart();
        ShotBtn.Click += (_, _) => SaveShot();
        EditorBtn.Click += (_, _) => SetEditor(!editorShown);
        FsBtn.Click += (_, _) => CoreBridge.ToggleFullscreen();

        // ---------- examples (MICO_EXAMPLES: every carts/*.asm, sorted) ----------
        examples = CartCatalog.Load();
        foreach (var c in examples)
        {
            var item = new Button { Content = c.Name, Style = ExampleItemStyle() };
            System.Windows.Automation.AutomationProperties.SetAutomationId(item, "Example");
            item.Click += (_, _) => { ExamplesBtn.IsChecked = false; editor.Text = c.Source; editor.Flush(); Build(); };
            ExamplesList.Children.Add(item);
        }

        // ---------- console state ----------
        AppState.DevLog += ShowLogNow;
        AppState.DevHud += ShowRegs;
        CoreBridge.RunningChanged += SyncPause;
        CoreBridge.Started += () => { if (IsVisible) Dispatcher.BeginInvoke(FocusScreen); };   // startRom: canvas.focus() when shown
        CoreBridge.ScaleChanged += FitScreen;
        ScreenSlot.Children.Add(screen);
        ShowLogNow();

        // ---------- startup ----------
        var saved = Store.Get<string?>("mico.src", null);
        editor.Load(saved ?? examples.FirstOrDefault(e => e.Name == "hello")?.Source ?? "");
        SetEditor(ReadFlag("mico.editor") != "0");

        Loaded += (_, _) =>
        {
            window = Window.GetWindow(this);
            if (window == null) return;
            window.PreviewKeyDown -= WindowKey;
            window.PreviewKeyDown += WindowKey;
            window.SizeChanged -= WindowSized;
            window.SizeChanged += WindowSized;
            WindowSized(null, null);
        };
        IsVisibleChanged += (_, _) => { if (IsVisible) { ShowRegs(); FitScreen(); } };
        DevStage.SizeChanged += (_, _) => FitScreen();
    }

    // ---------- editor show / hide (setEditor in index.html, Store "mico.editor" = "1" / "0") ----------
    void SetEditor(bool show)
    {
        editorShown = show;
        EditorWrap.Visibility = SplitEdHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        EdCol.Width = show ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        SideCol.Width = show ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        if (show) WindowSized(null, null); else DevSide.Width = double.NaN;
        if (show && sideSaved) splitEd.Restore();
        EditorBtn.Content = show ? "⇔ Hide editor" : "⇔ Show editor";
        Store.Set("mico.editor", show ? "1" : "0");
        FitScreen();
    }

    static string? ReadFlag(string key)
    {
        try { return Store.Get<string?>(key, null); } catch { return null; }
    }

    // #devSide { width:min(46vw, 820px) } until a size is dragged
    void WindowSized(object? s, SizeChangedEventArgs? e)
    {
        if (!editorShown || window == null) return;
        sideSaved = Store.Get<double?>("mico.size.devSide", null) is > 0;
        if (!sideSaved) DevSide.Width = Math.Max(320, Math.Min(window.ActualWidth * 0.46, 820));
    }

    void WindowKey(object sender, KeyEventArgs e)
    {
        // Ctrl+Enter: assemble & run (anywhere, like the page's window listener)
        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; Build(); }
    }

    // ---------- assembly (build() in index.html) ----------
    bool Build(bool run = true)
    {
        var r = CoreBridge.Assemble(editor.Text);
        AppState.SetRomMeter(r.Size);
        if (r.Errors.Count > 0) { AppState.ShowErrors(r.Errors); return false; }
        AppState.DevLastRom = r.Rom;
        AppState.ShowLog($"Assembled: {r.Size} bytes, {DevHw.ROM_SIZE - r.Size} bytes free", true);
        if (run) AppState.InsertDev(r.Rom);
        return true;
    }

    void TogglePause()
    {
        if (!CoreBridge.Loaded) return;
        CoreBridge.Running = !CoreBridge.Running;
        SyncPause();
        FocusScreen();
    }

    // "⏸ Pause" while it runs (startRom resets it), "▶ Resume" while paused
    void SyncPause() => PauseBtn.Content = CoreBridge.Running || !CoreBridge.Loaded ? "⏸ Pause" : "▶ Resume";

    void ShowLogNow()
    {
        var l = AppState.DevLogNow;
        LogBox.Children.Clear();
        static TextBlock Id(TextBlock t) { System.Windows.Automation.AutomationProperties.SetAutomationId(t, "LogLine"); return t; }
        if (l.Errors is { } errs)
        {
            foreach (var er in errs.Take(12))
            {
                var t = new TextBlock { Style = (Style)Resources["ErrLine"], Text = $"line {er.Line}: {er.Msg}", TextWrapping = TextWrapping.Wrap, LineHeight = 17.4 };
                t.TextDecorations = DottedUnderline;
                var line = er.Line;
                t.MouseLeftButtonUp += (_, _) => editor.GotoLine(line);
                LogBox.Children.Add(Id(t));
            }
            if (errs.Count > 12) LogBox.Children.Add(Id(new TextBlock { Text = $"… {errs.Count - 12} more errors", Foreground = DevTheme.Bad, LineHeight = 17.4 }));
            return;
        }
        LogBox.Children.Add(Id(new TextBlock { Text = l.Text, Foreground = l.Good ? DevTheme.Good : DevTheme.Bad, TextWrapping = TextWrapping.Wrap, LineHeight = 17.4 }));
    }

    static readonly TextDecorationCollection DottedUnderline = MakeDotted();
    static TextDecorationCollection MakeDotted()
    {
        var pen = new Pen(DevTheme.Bad, 1) { DashStyle = new DashStyle([1, 2], 0) };
        pen.Freeze();
        var c = new TextDecorationCollection { new TextDecoration(TextDecorationLocation.Underline, pen, 1, TextDecorationUnit.FontRecommended, TextDecorationUnit.Pixel) };
        c.Freeze();
        return c;
    }

    // #regs: PC=2000 A=00 X=00 Y=00 SP=FF ---  frame 0
    void ShowRegs()
    {
        if (!IsVisible || AppState.DevLast is not { } m) return;
        static string H(int v, int n = 2) => v.ToString("X" + n);
        Regs.Text = $"PC={H(m.PC, 4)} A={H(m.A)} X={H(m.X)} Y={H(m.Y)} SP={H(m.SP)} {(m.FN ? 'N' : '-')}{(m.FZ ? 'Z' : '-')}{(m.FC ? 'C' : '-')}  frame {m.Frame}";
    }

    // ---------- files ----------
    void SaveCart()
    {
        if (AppState.DevLastRom == null && !Build(false)) return;
        var d = new SaveFileDialog { FileName = "cart.mico", Filter = "MICO cartridge (*.mico)|*.mico", DefaultExt = ".mico" };
        if (d.ShowDialog(window) == true) File.WriteAllBytes(d.FileName, AppState.DevLastRom!);
    }

    void OpenCart()
    {
        var d = new OpenFileDialog { Filter = "MICO cartridge or source (*.mico;*.asm)|*.mico;*.asm" };
        if (d.ShowDialog(window) != true) return;
        var name = Path.GetFileName(d.FileName);
        if (name.EndsWith(".asm", StringComparison.OrdinalIgnoreCase))
        {
            editor.Text = File.ReadAllText(d.FileName).Replace("\r\n", "\n");
            editor.Flush();
            Build();
            return;
        }
        Library.Games.CartFile c;
        try { c = Library.Games.ReadCart(d.FileName); } catch (Exception err) { AppState.ShowLog(err.Message); return; }
        AppState.InsertFile(c.Rom, System.Text.RegularExpressions.Regex.Replace(name, @"\.mico$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase), c.Art);
        AppState.ShowLog($"{name} loaded ({c.Rom.Length} bytes, no source)", true);
    }

    // Screenshot: the raw 192x160 picture, ready to list in a cart's cart.json "screenshots"
    void SaveShot()
    {
        var m = CoreBridge.Snap();
        var px = m?.Screen ?? new uint[DevHw.W * DevHw.H];
        var bmp = BitmapSource.Create(DevHw.W, DevHw.H, 96, 96, PixelFormats.Bgr32, null, px, DevHw.W * 4);
        var d = new SaveFileDialog { FileName = $"{AppState.Cart?.Name ?? "mico"}-shot.png", Filter = "PNG image (*.png)|*.png", DefaultExt = ".png" };
        if (d.ShowDialog(window) != true) return;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(d.FileName);
        enc.Save(f);
    }

    // ---------- screen ----------
    void FocusScreen() { if (screen.IsVisible) screen.Focus(); }

    /// <summary>fitScreen() in index.html, for the Dev screen: whole pixels (auto), fill (fit) or 1x..4x.</summary>
    public void FitScreen()
    {
        if (!IsLoaded) return;
        var mode = CoreBridge.ScaleMode;
        var dpr = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double aw = DevStage.ActualWidth - 2 - 40, ah = DevStage.ActualHeight - 2 - 40;     // clientWidth - 40
        double w, h;
        if (mode is "auto" or "fit")
        {
            var k = Math.Min(aw * dpr / DevHw.W, ah * dpr / DevHw.H);
            k = mode == "auto" ? Math.Max(1, Math.Floor(k)) : Math.Max(1, k);
            w = k * DevHw.W / dpr; h = k * DevHw.H / dpr;
        }
        else
        {
            var k = double.TryParse(mode, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 1;
            w = k * DevHw.W; h = k * DevHw.H;
        }
        var fixedSize = mode is not ("auto" or "fit");
        StageScroll.HorizontalScrollBarVisibility = StageScroll.VerticalScrollBarVisibility = fixedSize ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ScreenSlot.Width = w; ScreenSlot.Height = h;
    }

    // ---------- small pieces ----------
    static void ClipRound(FrameworkElement child, FrameworkElement box, double r)
    {
        // overflow:hidden on a rounded panel: clip the editor to the panel's inner rounded rectangle (border 1px)
        child.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, box.ActualWidth - 2), Math.Max(0, box.ActualHeight - 2)), r - 1, r - 1);
    }

    Style ExampleItemStyle()
    {
        if (Resources["ExampleItem"] is Style st) return st;
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border), "b");
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        b.SetValue(Border.PaddingProperty, new Thickness(10, 4, 10, 4));
        b.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        b.AppendChild(cp);
        t.VisualTree = b;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, DevTheme.Hex("#3D6FD6"), "b"));
        t.Triggers.Add(hover);
        st = new Style(typeof(Button));
        st.Setters.Add(new Setter(TemplateProperty, t));
        st.Setters.Add(new Setter(ForegroundProperty, DevTheme.Fg));
        st.Setters.Add(new Setter(FontSizeProperty, 13.0));
        st.Setters.Add(new Setter(FocusableProperty, false));
        st.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
        Resources["ExampleItem"] = st;
        return st;
    }

    // .help: keys and the hardware in one paragraph
    static FrameworkElement Help()
    {
        var tb = new TextBlock { Foreground = DevTheme.Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 15.4 };
        void T(string s) => tb.Inlines.Add(new Run(s));
        void K(string s) => tb.Inlines.Add(new InlineUIContainer(new Border
        {
            BorderBrush = DevTheme.Line, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 0),
            Background = DevTheme.KbdBg, Child = new TextBlock { Text = s, FontSize = 12, FontFamily = DevTheme.Mono, Foreground = DevTheme.Dim },
        }) { BaselineAlignment = BaselineAlignment.Center });
        T("Click the screen so keys go to the game. "); K("Ctrl"); T("+"); K("Enter"); T(" assemble & run, "); K("P"); T(" pause, ");
        K("F"); T(" fullscreen. Keys: Settings.");
        tb.Inlines.Add(new LineBreak()); tb.Inlines.Add(new LineBreak());
        T("MICO v4 · 192×160 · 64 colours · 32 sprites · 16 KB address space · 1.5 KB RAM · 8 KB cartridge · 12288 cycles/frame · 30 FPS · 3 sound channels. Details: README.md");
        return new Border { BorderBrush = DevTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 0), Margin = new Thickness(0, 10, 0, 0), Child = tb };
    }
}
