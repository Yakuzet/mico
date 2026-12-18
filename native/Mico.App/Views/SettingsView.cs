using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Mico.App.Audio;
using Mico.App.Controls;
using Mico.App.Input;
using Mico.App.Library;
using Mico.App.Shell;

namespace Mico.App.Views;

/// <summary>
/// The Settings dialog (index.html #settings + update-banner.js Settings › Updates): background theme,
/// colours and pattern, CRT, scale, volume, console sounds, key bindings, updates, reset.
/// </summary>
public sealed class SettingsView : Modal
{
    public static readonly (string Name, string A, string B, string C)[] PRESETS =
    [
        ("Sunset", "#3b1c71", "#d9577a", "#ffb36b"), ("Ocean", "#0d2357", "#1f7fbf", "#5ee7d8"), ("Grape", "#22093d", "#7b2ff7", "#f107a3"),
        ("Mint", "#0b3d3a", "#1fae8b", "#c6f56b"), ("Candy", "#ff5fa2", "#ff9f5a", "#ffe36b"), ("Arcade", "#0d0221", "#2a1456", "#ff3864"),
        ("Midnight", "#06051a", "#1d1b4f", "#3c2a74"), ("Forest", "#10240f", "#2f6b2a", "#d8c24a"),
    ];
    static Brush R(string k) => (Brush)Application.Current.FindResource(k);
    static Style St(string k) => (Style)Application.Current.FindResource(k);

    readonly MainWindow win;
    readonly Grid set = new();
    readonly WrapPanel swatches = new();
    readonly Button[] colorBtns = new Button[3];
    readonly ComboBox pattern = new(), scale = new();
    readonly CheckBox crt = new(), sfx = new();
    readonly Slider vol = new() { Minimum = 0, Maximum = 1, SmallChange = 0.05, LargeChange = 0.1, TickFrequency = 0.05, IsSnapToTickEnabled = true };
    readonly StackPanel keys = new();
    readonly TextBlock padText = new();
    (int bit, int slot)? rebinding;
    bool loading;

    public SettingsView(MainWindow w) : base(w, null, 640, new Thickness(26, 24, 26, 24))
    {
        win = w;
        var root = new StackPanel();
        root.Children.Add(new TextBlock { Text = "Settings", FontSize = 22, FontWeight = FontWeights.Black, Margin = new Thickness(0, 0, 0, 4) });
        root.Children.Add(new TextBlock { Text = "Saved on this computer.", Foreground = R("Dim") });
        set.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        set.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        set.ColumnDefinitions.Add(new ColumnDefinition());
        set.Margin = new Thickness(0, 16, 0, 0);
        root.Children.Add(set);
        var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0) };
        Body = sv;
        // for checks: --settings-end opens Settings scrolled to the bottom (Updates)
        if (Environment.GetCommandLineArgs().Contains("--settings-end")) sv.Loaded += (_, _) => Dispatcher.BeginInvoke(() => sv.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        H4("Background");
        foreach (var p in PRESETS)
        {
            var b = new Button
            {
                Width = 42, Height = 42, Margin = new Thickness(0, 0, 8, 8), ToolTip = p.Name, Cursor = Cursors.Hand, Tag = string.Join(",", p.A, p.B, p.C),
                Background = new LinearGradientBrush(new GradientStopCollection { new(Css3D.Hex(p.A, Colors.Black), 0), new(Css3D.Hex(p.B, Colors.Black), 0.6), new(Css3D.Hex(p.C, Colors.Black), 1) }, new Point(0.33, 0), new Point(0.67, 1)),
                Template = SwatchTemplate(), RenderTransformOrigin = new Point(0.5, 0.5),
            };
            b.Click += (_, _) => { AppState.S.Bg = [p.A, p.B, p.C]; Save(); };
            swatches.Children.Add(b);
        }
        swatches.Margin = new Thickness(0, 0, 0, -8);
        Row("Theme", swatches);
        var colors = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        string[] tips = ["Top", "Middle", "Bottom"];
        for (var k = 0; k < 3; k++)
        {
            var idx = k;
            var b = colorBtns[k] = new Button { Width = 46, Height = 32, Margin = new Thickness(0, 0, 12, 0), ToolTip = tips[k], Cursor = Cursors.Hand, Template = ColorTemplate() };
            b.Click += (_, _) =>
            {
                var cur = AppState.S.Bg[idx];
                if (PickColor(win, cur) is { } hex) { var bg = AppState.S.Bg.ToArray(); bg[idx] = hex; AppState.S.Bg = bg; Save(); }
            };
            colors.Children.Add(b);
        }
        pattern.Style = St("Select");
        pattern.ToolTip = "Pattern";
        foreach (var (v, t) in new[] { ("dots", "Dots"), ("grid", "Grid"), ("stripes", "Stripes"), ("none", "Plain") }) pattern.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        pattern.SelectionChanged += (_, _) => { if (!loading && pattern.SelectedItem is ComboBoxItem i) { AppState.S.Pattern = (string)i.Tag; Save(); } };
        colors.Children.Add(pattern);
        Row("Colours", colors);

        H4("Screen");
        crt.Style = St("Toggle");
        crt.Content = new TextBlock { Text = "A simulated picture tube: the electron beam draws each line, phosphor mask, glow and curved glass; on 120 Hz or faster displays the beam really scans (off by default)", TextWrapping = TextWrapping.Wrap };
        crt.Click += (_, _) => { AppState.S.Crt = crt.IsChecked == true; Save(); };
        Row("CRT effect", crt);
        Full(new Screen.CrtSettingsPanel());
        scale.Style = St("Select");
        scale.ToolTip = "Screen scale";
        foreach (var (v, t) in new[] { ("auto", "Auto (sharp, whole pixels)"), ("fit", "Fit (fill the space)"), ("1", "1x"), ("2", "2x"), ("3", "3x"), ("4", "4x") }) scale.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        scale.SelectionChanged += (_, _) => { if (!loading && scale.SelectedItem is ComboBoxItem i) AppState.ScaleMode = (string)i.Tag; };
        Row("Scale", scale);
        vol.Style = St("Range");
        vol.ValueChanged += (_, _) => { if (!loading) { AppState.S.Vol = vol.Value; Save(); } };
        Row("Volume", vol);
        sfx.Style = St("Toggle");
        sfx.Content = new TextBlock { Text = "Buttons, cartridge slot, the tube, Library boxes and manual pages (on by default)", TextWrapping = TextWrapping.Wrap };
        sfx.Click += (_, _) => { AppState.S.Sfx = sfx.IsChecked == true; Save(); if (AppState.S.Sfx) Sfx.Button(); };
        Row("Console sounds", sfx);

        H4("Controls");
        var ctl = new StackPanel();
        ctl.Children.Add(keys);
        var padRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var def = new Button { Content = "defaults", ToolTip = "Default keys", Style = St("KeyBtn") };
        def.Click += (_, _) => { rebinding = null; Keys.ResetDefaults(); RenderKeys(); };
        DockPanel.SetDock(def, Dock.Right);
        padRow.Children.Add(def);
        padText.FontSize = 11; padText.Foreground = R("Fg"); padText.VerticalAlignment = VerticalAlignment.Center;
        padRow.Children.Add(padText);
        ctl.Children.Add(padRow);
        ctl.Children.Add(new TextBlock { Text = "To rebind, click a box, then press the new key (Esc: cancel).", Foreground = R("Dim"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
        Full(ctl);

        UpdatesSection();

        var reset = new Button { Content = "Reset all settings", Style = St("Btn"), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) => { AppState.ResetSettings(); Load(); };
        Row("", reset);

        Load();
        RenderKeys();
        padText.Text = Pad.Status();
        Pad.ConnectionChanged += PadChanged;
        Closed += () => Pad.ConnectionChanged -= PadChanged;
        PreviewKeyDown += OnKey;
    }

    void PadChanged() => Dispatcher.BeginInvoke(() => padText.Text = Pad.Status());

    void Load()
    {
        loading = true;
        var S = AppState.S;
        foreach (Button b in swatches.Children)
        {
            var on = (string)b.Tag == string.Join(",", S.Bg);
            b.BorderBrush = on ? Brushes.White : Brushes.Transparent;
            b.RenderTransform = on ? new ScaleTransform(1.08, 1.08) : null;
        }
        for (var k = 0; k < 3; k++) colorBtns[k].Background = new SolidColorBrush(Css3D.Hex(S.Bg[k], Colors.Black));
        pattern.SelectedItem = pattern.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == S.Pattern) ?? pattern.Items[0];
        crt.IsChecked = S.Crt;
        vol.Value = S.Vol;
        sfx.IsChecked = S.Sfx;
        scale.SelectedItem = scale.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == AppState.ScaleMode) ?? scale.Items[0];
        loading = false;
    }

    void Save() { AppState.SaveSettings(); Load(); }

    // ---------- the grid (.set: 150px | 1fr, gap 14px 16px) ----------
    int row;
    void H4(string t)
    {
        set.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var h = new SpacedText { Text = t, Upper = true, Spacing = 3, FontSize = 12, Foreground = R("Cyan"), Margin = new Thickness(0, row == 0 ? 10 : 24, 0, -4) };
        Grid.SetRow(h, row++); Grid.SetColumnSpan(h, 3);
        set.Children.Add(h);
    }
    void Row(string label, FrameworkElement e)
    {
        set.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var l = new TextBlock { Text = label, Foreground = R("Dim"), FontWeight = FontWeights.Bold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        e.Margin = new Thickness(e.Margin.Left, e.Margin.Top + 14, e.Margin.Right, e.Margin.Bottom);
        e.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(l, row); Grid.SetRow(e, row++); Grid.SetColumn(e, 2);
        set.Children.Add(l); set.Children.Add(e);
    }
    void Full(FrameworkElement e)
    {
        set.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        e.Margin = new Thickness(0, 14, 0, 0);
        Grid.SetRow(e, row++); Grid.SetColumnSpan(e, 3);
        set.Children.Add(e);
    }

    static ControlTemplate SwatchTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var g = new FrameworkElementFactory(typeof(Grid));
        var sh = new FrameworkElementFactory(typeof(Border));
        sh.SetValue(Border.CornerRadiusProperty, new CornerRadius(12)); sh.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(102, 0, 0, 0)));
        sh.SetValue(MarginProperty, new Thickness(0, 2, 0, -2));
        var b = new FrameworkElementFactory(typeof(Border));
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        b.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        b.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        g.AppendChild(sh); g.AppendChild(b);
        t.VisualTree = g;
        return t;
    }

    static ControlTemplate ColorTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border));
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        b.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)));
        b.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        t.VisualTree = b;
        return t;
    }

    // ---------- keys ----------
    void RenderKeys()
    {
        keys.Children.Clear();
        foreach (var (label, bit) in Keys.ACTIONS)
        {
            var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            for (var slot = 0; slot < 2; slot++)
            {
                var wait = rebinding == (bit, slot);
                var b = new Button { Content = wait ? "press a key…" : Keys.Name(Keys.Map[bit][slot]), Style = St("KeyBtn"), Margin = new Thickness(slot == 0 ? 0 : 4, 0, 0, 0) };
                if (wait) b.BorderBrush = R("Pink");
                var (bb, ss) = (bit, slot);
                b.Click += (_, _) => { rebinding = (bb, ss); RenderKeys(); };
                if (wait) Dispatcher.BeginInvoke(() => b.Focus());
                sp.Children.Add(b);
            }
            DockPanel.SetDock(sp, Dock.Right);
            d.Children.Add(sp);
            d.Children.Add(new TextBlock { Text = label, Foreground = R("Dim"), VerticalAlignment = VerticalAlignment.Center });
            keys.Children.Add(d);
        }
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (rebinding is not { } r) return;
        e.Handled = true;
        rebinding = null;
        var code = Keys.Code(e);
        if (code != "Escape") Keys.Bind(r.bit, r.slot, code);
        RenderKeys();
    }

    public override void Close()
    {
        if (rebinding != null) { rebinding = null; RenderKeys(); return; }     // Esc while rebinding: cancel only
        base.Close();
    }

    // ---------- Updates (update-banner.js settingsSection) ----------
    void UpdatesSection()
    {
        H4("Updates");
        var msg = new TextBlock { Foreground = R("Dim"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var btn = new Button { Content = "Check for updates", Style = St("BtnSm"), Margin = new Thickness(10, 0, 10, 0) };
        btn.Click += async (_, _) =>
        {
            btn.IsEnabled = false; msg.Text = "Checking…";
            Updates.Dismissed = null;
            var latest = UpdateBar.Current != null ? await UpdateBar.Current.CheckAndShow() : (await Updates.Check()).latest;
            btn.IsEnabled = true;
            msg.Text = latest == null ? "Could not reach GitHub." : Updates.Cmp(latest, Updates.Local) > 0 ? $"v{latest} is available: see the bar at the top of the window." : "You have the latest version.";
        };
        var vr = new WrapPanel();
        vr.Children.Add(new TextBlock { Text = "MICO v" + Updates.Local, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        vr.Children.Add(btn); vr.Children.Add(msg);
        Row("Version", vr);
        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = "Loading release notes…", Foreground = R("Dim"), FontSize = 13 });
        Row("Release notes", list);
        _ = FillNotes(list);
    }

    static async Task FillNotes(StackPanel list)
    {
        var all = await Updates.LoadNotes();
        list.Children.Clear();
        if (all.Count == 0) { list.Children.Add(new TextBlock { Text = "No release notes found.", Foreground = R("Dim"), FontSize = 13 }); return; }
        for (var k = 0; k < all.Count; k++)
        {
            var n = all[k];
            var body = Updates.RenderNotes(n.Text);
            body.Margin = new Thickness(14, 0, 14, 10);
            body.Visibility = k == 0 ? Visibility.Visible : Visibility.Collapsed;
            var arrow = new TextBlock { Text = "▸", Foreground = R("Dim"), Margin = new Thickness(0, 0, 10, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(k == 0 ? 90 : 0) };
            var head = new WrapPanel { Margin = new Thickness(12, 8, 12, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            head.Children.Add(arrow);
            head.Children.Add(new TextBlock { Text = "v" + n.Version, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 10, 0) });
            if (n.Date != null) head.Children.Add(new TextBlock { Text = n.Date, Foreground = R("Dim"), FontSize = 12, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Bottom });
            head.Children.Add(Updates.LevelTag(Updates.LevelOf(n.Version)));
            if (n.Version == Updates.Local) head.Children.Add(new Border { Background = R("Pink"), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 10, 0), Child = new TextBlock { Text = "installed", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x2a, 0, 0x16)) } });
            if (n.Breaking) head.Children.Add(new TextBlock { Text = "breaking", FontSize = 12, Foreground = R("Bad"), VerticalAlignment = VerticalAlignment.Bottom });
            head.MouseLeftButtonUp += (_, _) =>
            {
                var open = body.Visibility != Visibility.Visible;
                body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                arrow.RenderTransform = new RotateTransform(open ? 90 : 0);
            };
            var sp = new StackPanel();
            sp.Children.Add(head); sp.Children.Add(body);
            list.Children.Add(new Border { BorderBrush = R("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 6, 0, 6), Background = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0)), Child = sp });
        }
    }

    // ---------- the system colour dialog (input type=color) ----------
    [StructLayout(LayoutKind.Sequential)]
    struct CHOOSECOLOR { public int lStructSize; public IntPtr hwndOwner, hInstance; public int rgbResult; public IntPtr lpCustColors; public int Flags; public IntPtr lCustData, lpfnHook, lpTemplateName; }
    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")] static extern bool ChooseColor(ref CHOOSECOLOR cc);
    static readonly IntPtr custom = Marshal.AllocHGlobal(16 * 4);

    static string? PickColor(Window owner, string hex)
    {
        var c = Css3D.Hex(hex, Colors.Black);
        var cc = new CHOOSECOLOR
        {
            lStructSize = Marshal.SizeOf<CHOOSECOLOR>(), hwndOwner = new WindowInteropHelper(owner).Handle,
            rgbResult = c.R | (c.G << 8) | (c.B << 16), lpCustColors = custom, Flags = 0x1 | 0x2,   // CC_RGBINIT | CC_FULLOPEN
        };
        if (!ChooseColor(ref cc)) return null;
        int v = cc.rgbResult;
        return $"#{v & 0xff:x2}{(v >> 8) & 0xff:x2}{(v >> 16) & 0xff:x2}";
    }
}
