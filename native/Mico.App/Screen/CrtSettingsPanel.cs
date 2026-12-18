using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Mico.App.Screen;

/// <summary>
/// Settings › Screen: the tube's detailed settings (CrtSettings), laid out like the Settings grid (label 150 px,
/// gap 16, control). SettingsView puts it under the CRT effect switch; it applies at once, also with the effect off
/// (it is used when the effect is switched on). Double-click a slider: back to its default.
/// </summary>
public sealed class CrtSettingsPanel : Grid
{
    static Brush R(string k) => (Brush)Application.Current.FindResource(k);
    static Style St(string k) => (Style)Application.Current.FindResource(k);

    readonly List<Action> loaders = [];
    bool loading;
    int row;

    public CrtSettingsPanel()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        ColumnDefinitions.Add(new ColumnDefinition());

        Slider("Curvature", "The curved face of the tube (0%: flat glass)", 0, 2, 1, c => c.Curvature, (c, v) => c.Curvature = v);
        Toggle("Whole picture", "Keep all of the picture inside the curved glass, with a thin dark border (off: the corners of the top and bottom lines touch the glass edge)",
            c => c.Fit, (c, v) => c.Fit = v);
        Slider("Scanlines", "The dark gaps between the lines the beam draws (seen when the picture is big enough)", 0, 1, 1, c => c.Scanlines, (c, v) => c.Scanlines = v);
        Slider("Phosphor mask", "The red, green and blue stripes of the phosphor, at your display's own pixels (stronger on big pictures)", 0, 2, 1, c => c.Mask, (c, v) => c.Mask = v);
        Slider("Glow", "Light scattered in the thick glass round bright parts", 0, 2, 1, c => c.Glow, (c, v) => c.Glow = v);
        Slider("Colour bleed", "Composite video: colour is softer than brightness (0%: sharp colour)", 0, 2, 1, c => c.Bleed, (c, v) => c.Bleed = v);
        Slider("Dark corners", "The tube is darker towards the corners", 0, 2, 1, c => c.Vignette, (c, v) => c.Vignette = v);
        Slider("Brightness", "Brightness of the tube", 0.5, 1.5, 1, c => c.Brightness, (c, v) => c.Brightness = v);
        Toggle("Rolling beam", "On 120 Hz or faster displays each refresh lights a band that rolls down the screen, so motion is as sharp as on a tube (off by itself when frames are dropped)",
            c => c.Beam, (c, v) => c.Beam = v);
        Toggle("Switching on / off", "The picture opens from a bright line when switched on and collapses to a dot when switched off",
            c => c.PowerAnim, (c, v) => c.PowerAnim = v);
        var def = new Button { Content = "Tube defaults", ToolTip = "The tube as the browser draws it", Style = St("Btn"), HorizontalAlignment = HorizontalAlignment.Left };
        def.Click += (_, _) => CrtSettings.Reset();
        Add("", def);

        Load();
        CrtSettings.Changed += Load;
        Unloaded += (_, _) => CrtSettings.Changed -= Load;
        Loaded += (_, _) => { CrtSettings.Changed -= Load; CrtSettings.Changed += Load; Load(); };
    }

    void Load()
    {
        loading = true;
        foreach (var l in loaders) l();
        loading = false;
    }

    void Slider(string label, string tip, double min, double max, double def, Func<CrtSettingsData, double> get, Action<CrtSettingsData, double> set)
    {
        var s = new Slider { Minimum = min, Maximum = max, SmallChange = 0.05, LargeChange = 0.1, TickFrequency = 0.05, IsSnapToTickEnabled = true, Style = St("Range"), ToolTip = tip + " (double-click: default)" };
        var v = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, Foreground = R("Dim"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        s.ValueChanged += (_, _) =>
        {
            v.Text = $"{Math.Round(s.Value * 100)}%";
            if (!loading) CrtSettings.Set(c => set(c, s.Value));
        };
        s.MouseDoubleClick += (_, e) => { CrtSettings.Set(c => set(c, def)); e.Handled = true; };
        loaders.Add(() => { s.Value = get(CrtSettings.S); v.Text = $"{Math.Round(s.Value * 100)}%"; });
        var d = new DockPanel();
        DockPanel.SetDock(v, Dock.Right);
        d.Children.Add(v); d.Children.Add(s);
        Add(label, d);
    }

    void Toggle(string label, string text, Func<CrtSettingsData, bool> get, Action<CrtSettingsData, bool> set)
    {
        var t = new CheckBox { Style = St("Toggle"), Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } };
        t.Click += (_, _) => CrtSettings.Set(c => set(c, t.IsChecked == true));
        loaders.Add(() => t.IsChecked = get(CrtSettings.S));
        Add(label, t);
    }

    // the same row as SettingsView.Row: dim bold label, 14 px above
    void Add(string label, FrameworkElement e)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var l = new TextBlock { Text = label, Foreground = R("Dim"), FontWeight = FontWeights.Bold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, row == 0 ? 0 : 14, 0, 0) };
        e.Margin = new Thickness(0, row == 0 ? 0 : 14, 0, 0);
        e.VerticalAlignment = VerticalAlignment.Center;
        SetRow(l, row); SetRow(e, row++); SetColumn(e, 2);
        Children.Add(l); Children.Add(e);
    }
}
