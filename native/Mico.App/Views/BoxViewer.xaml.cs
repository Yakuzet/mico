using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Mico.App.Library;
using Mico.Core;

namespace Mico.App.Views;

/// <summary>
/// The box viewer (ui.js "Box viewer"): the game's box in 3D (drag to turn it; Front / Spine / Back),
/// details, screenshots (click to zoom), Play, favourite, Manual, genre and Remove.
/// </summary>
public partial class BoxViewer : UserControl
{
    static BoxViewer? current;
    static Grid? layer;
    GameInfo info = null!;
    BoxTile? from;
    LibraryView? library;
    readonly Tween rotX = new(4), rotY = new(-22);
    readonly MatrixTransform3D boxTf = new();
    bool dragging;
    Point dragAt;
    (double x, double y) dragRot;

    BoxViewer()
    {
        InitializeComponent();
        Stage.MouseLeftButtonDown += (_, e) =>
        {
            dragging = true; dragAt = e.GetPosition(this); dragRot = (rotX.Target, rotY.Target);
            Stage.CaptureMouse(); e.Handled = true;
        };
        Stage.MouseMove += (_, e) =>
        {
            if (!dragging) return;
            var p = e.GetPosition(this);
            rotX.Jump(Math.Clamp(dragRot.x - (p.Y - dragAt.Y) * 0.3, -35, 35));
            rotY.Jump(dragRot.y + (p.X - dragAt.X) * 0.5);
            Apply();
        };
        Stage.MouseLeftButtonUp += (_, _) => EndDrag();
        Stage.LostMouseCapture += (_, _) => EndDrag();
        Loaded += (_, _) => CompositionTarget.Rendering += Frame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= Frame;
        SizeChanged += (_, _) => Fit();
    }

    void EndDrag()
    {
        if (!dragging) return;
        dragging = false; Stage.ReleaseMouseCapture();
        NavFront.IsChecked = NavSpine.IsChecked = NavBack.IsChecked = false;
    }

    void Frame(object? s, EventArgs e) { if (!rotX.Done || !rotY.Done) Apply(); }

    void Apply()
    {
        // .box3d at (15, 10) in the 330 x 470 stage: rotateX() rotateY() around its centre
        boxTf.Matrix = Css3D.Group(Css3D.Element(15, 10, 150, 225, Css3D.RotateX(rotX.Value), Css3D.RotateY(rotY.Value)));
    }

    public static void Open(GameInfo i, BoxTile? fromTile, LibraryView? lib)
    {
        if (current == null || !ModalHost.IsOpen(layer))
        {
            current = new BoxViewer();
            layer = ModalHost.Show(current, () => { current = null; layer = null; });
        }
        current.Show(i, fromTile, lib);
    }

    public static void CloseIfOpen() { if (layer != null) ModalHost.Close(layer); }

    void Close_Click(object sender, RoutedEventArgs e) => CloseIfOpen();

    // the window keeps min(1060px, 100%): the details go under the box when there is no room beside it
    void Fit()
    {
        var host = Parent as FrameworkElement;
        var avail = (host?.ActualWidth ?? 1100);
        var w = Math.Min(1060, avail);
        Win.Width = w;
        var inner = w - 56 - 2;
        if (inner >= 330 + 30 + 300)
        {
            Info.Width = inner - 360; Left.Margin = new Thickness(0, 0, 30, 0);
            Info.MinHeight = 470 + 10 + Nav.ActualHeight;
        }
        else
        {
            Info.Width = inner; Left.Margin = new Thickness((inner - 330) / 2, 0, 0, 30);
            Info.MinHeight = 0;
        }
    }

    void Show(GameInfo i, BoxTile? fromTile, LibraryView? lib)
    {
        info = i; from = fromTile; library = lib;
        BuildBox();
        rotX.Jump(4); rotY.Jump(-22); Apply();
        NavFront.IsChecked = true;
        BuildInfo();
        Dispatcher.BeginInvoke(Fit, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    static Brush R(string k) => (Brush)BoxTile.Res[k];

    void BuildBox()
    {
        var g = Css3D.Lit();
        var box = new Model3DGroup { Transform = boxTf };
        g.Children.Add(box);
        Material Img(BitmapSource b) => Css3D.Mat(Css3D.Pixelated(b, 450));
        var dark = new LinearGradientBrush(Color.FromRgb(0x2a, 0x2a, 0x2a), Color.FromRgb(0x16, 0x16, 0x16), 90);
        box.Children.Add(Css3D.Rect(300, 450, Img(info.Back), Css3D.Element(0, 0, 150, 225, Css3D.RotateY(180), Css3D.TranslateZ(24))));
        box.Children.Add(Css3D.Rect(48, 450, Img(info.Spine), Css3D.Element(126, 0, 24, 225, Css3D.RotateY(-90), Css3D.TranslateZ(150))));
        box.Children.Add(Css3D.Rect(48, 450, Css3D.Mat(ShadedSpine(info.Spine)), Css3D.Element(126, 0, 24, 225, Css3D.RotateY(90), Css3D.TranslateZ(150))));
        box.Children.Add(Css3D.Rect(300, 48, Css3D.Mat(dark), Css3D.Element(0, 201, 150, 24, Css3D.RotateX(90), Css3D.TranslateZ(225))));
        box.Children.Add(Css3D.Rect(300, 48, Css3D.Mat(dark), Css3D.Element(0, 201, 150, 24, Css3D.RotateX(-90), Css3D.TranslateZ(225))));
        box.Children.Add(Css3D.Rect(300, 450, Img(info.Front), Css3D.Element(0, 0, 150, 225, Css3D.TranslateZ(24))));
        Vp.Children.Clear();
        Vp.Children.Add(new ModelVisual3D { Content = g });
        // perspective 1400 from the stage centre; the viewport is 120 px bigger on every side
        Vp.Camera = Css3D.Camera(165, 235, 1400, 330 + 240);
    }

    // .box3d .r: linear-gradient(90deg, rgba(0,0,0,.5), rgba(0,0,0,.2)) over the spine
    static BitmapSource ShadedSpine(BitmapSource spine)
    {
        var big = Css3D.Pixelated(spine, 450);
        return Css3D.Draw(big.PixelWidth, big.PixelHeight, dc =>
        {
            var r = new Rect(0, 0, big.PixelWidth, big.PixelHeight);
            dc.DrawImage(big, r);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(128, 0, 0, 0), Color.FromArgb(51, 0, 0, 0), 0), null, r);
        }, 1);
    }

    void Nav_Click(object sender, RoutedEventArgs e)
    {
        var v = (string)((FrameworkElement)sender).Tag;
        var e8 = Ease.Bezier(.2, .9, .25, 1);
        rotX.Set(4, 800, e8);
        rotY.Set(v switch { "spine" => 72, "back" => 158, _ => -22 }, 800, e8);
    }

    void BuildInfo()
    {
        var i = info;
        Top.Children.Clear(); Acts.Children.Clear();
        var head = new StackPanel();
        head.Children.Add(new TextBlock { Text = i.Title, FontSize = 22, FontWeight = FontWeights.Black, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        if (i.Tagline.Length > 0) head.Children.Add(new LetterText { Text = i.Tagline, Foreground = R("Gold"), FontWeight = FontWeights.Bold, Spacing = .5, FontSize = 14 });
        Top.Children.Add(head);
        var rom = Games.Rom(i.Name);
        var facts = new List<(string k, string v)>
        {
            ("Developer", i.Developer), ("Year", i.Year), ("Genre", i.Genre), ("Players", i.Players),
            ("Game", rom != null ? $"{rom.Length} bytes of {Hw.ROM_SIZE}" : ""),
            ("Box art", Games.ArtBytes(i.Name) is > 0 and var ab ? Games.SizeText((int)Math.Min(ab, int.MaxValue)) + " (not part of the game)" : ""),
            ("License", rom != null ? License.State(rom) switch { "ok" => "yes", "pirate" => "PIRATE", _ => "none" } : ""),
        }.Where(f => !string.IsNullOrEmpty(f.v)).ToList();
        var fw = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (k, v) in facts)
        {
            var t = new TextBlock { FontSize = 12, Foreground = R("Dim") };
            t.Inlines.Add(k + " ");
            t.Inlines.Add(new System.Windows.Documents.Run(v) { Foreground = R("Fg"), FontWeight = FontWeights.Bold });
            fw.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6), Child = t });
        }
        Top.Children.Add(fw);
        if (i.Description.Length > 0)
            Top.Children.Add(new TextBlock { Text = i.Description, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xe4, 0xdc, 0xff)), Margin = new Thickness(0, 6, 0, 0), LineHeight = 20.3, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
        if (i.Screenshots.Count > 0) Top.Children.Add(Shots(i.Screenshots));
        if (i.Generated)
            Top.Children.Add(new TextBlock
            {
                Text = $"This cartridge has no box art yet, so MICO made one{(i.AutoShots ? " and took the screenshots itself" : "")}. Developers: see \"Cartridge art\" in the README.",
                TextWrapping = TextWrapping.Wrap, FontSize = 11.7, Foreground = R("Dim"), Margin = new Thickness(0, 12, 0, 0),
            });

        var bp = new Button { Style = (Style)BoxTile.Res["BtnHot"], Content = "\u25B6 Play" };
        var fav = Games.IsFav(i.Name);
        var bf = new Button { Style = (Style)BoxTile.Res["Btn"], Content = fav ? "\u2605 Favorite" : "\u2606 Add to favorites", Foreground = fav ? R("Gold") : R("Fg") };
        var bm = new Button { Style = (Style)BoxTile.Res["BtnPink"], Content = Emoji("\U0001F4D6", "Manual") };
        var gl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        gl.Children.Add(new TextBlock { Text = "Genre ", FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        var gs = new ComboBox { Style = (Style)BoxTile.Res["Sel"], MinWidth = 118 };
        if (i.Genre.Length == 0) gs.Items.Add(new ComboBoxItem { Content = "No genre", Tag = "" });
        foreach (var g in Games.GENRES.Concat(i.Genre.Length > 0 ? [i.Genre] : []).Distinct()) gs.Items.Add(new ComboBoxItem { Content = g, Tag = g });
        gs.SelectedItem = gs.Items.Cast<ComboBoxItem>().First(x => (string)x.Tag == i.Genre);
        gs.SelectionChanged += (_, _) =>
        {
            var v = (gs.SelectedItem as ComboBoxItem)?.Tag as string;
            Games.SetGenre(i.Name, v);
            Show(Games.Info(i.Name), from, library);
        };
        gl.Children.Add(gs);
        var brm = new Button { Style = (Style)BoxTile.Res["Btn"], Content = Emoji("\U0001F5D1", "Remove"), ToolTip = "Remove from the Library" };
        brm.Click += (_, _) => { if (library != null) _ = library.RemoveGame(i); };
        // Save .mico: the one file to send someone: the cartridge with its box art (README "Sharing a game")
        var bs = new Button { Style = (Style)BoxTile.Res["Btn"], Content = Emoji("\U0001F4BE", "Save .mico"), ToolTip = "Save the game with its box art as one .mico file, to send to someone" };
        bs.Click += (_, _) => SaveMico(i);
        if (i.Manual == null) { bm.IsEnabled = false; bm.ToolTip = "This game has no manual"; ToolTipService.SetShowOnDisabled(bm, true); }
        bp.Click += (_, _) =>
        {
            var r = FrontRect();
            CloseIfOpen();
            if (from != null && library != null && library.IsVisible) _ = library.PlayFromLibrary(i, from);
            else _ = AppState.PlayGame(i, r);
        };
        bf.Click += (_, _) =>
        {
            if (Games.IsFav(i.Name)) { Games.SetFav(i.Name, false); Show(i, from, library); return; }
            CloseIfOpen();
            if (from != null && library != null && library.IsVisible) _ = library.FavFromLibrary(i, from);
            else Games.SetFav(i.Name, true);
        };
        bm.Click += (_, _) => ManualView.Open(i);
        foreach (var b in new FrameworkElement[] { bp, bf, bm, gl, bs, brm }) { b.Margin = new Thickness(0, 10, 10, 0); Acts.Children.Add(b); }
    }

    void SaveMico(GameInfo i)
    {
        var rom = Games.Rom(i.Name);
        if (rom == null) { MessageBox.Show(Window.GetWindow(this)!, "This game does not assemble, so there is nothing to save.", "MICO"); return; }
        var stem = System.Text.RegularExpressions.Regex.Replace(i.Title.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        var d = new Microsoft.Win32.SaveFileDialog { FileName = (stem.Length > 0 ? stem : i.Name) + ".mico", Filter = "MICO game (*.mico)|*.mico", DefaultExt = ".mico", Title = "Save .mico" };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var art = MicoPack.Write(d.FileName, rom, Games.CartDir(i.Name));
            MessageBox.Show(Window.GetWindow(this)!, $"Saved {System.IO.Path.GetFileName(d.FileName)}\n\nGame: {rom.Length} bytes (a cartridge holds {Hw.ROM_SIZE})\nBox art: {(art > 0 ? Games.SizeText((int)art) : "none")}" +
                (License.State(rom) == "ok" ? "" : "\n\nThis game has no valid license: the console will not start it (the Dev tab runs it in DEV MODE)."), "MICO");
        }
        catch (Exception e) { MessageBox.Show(Window.GetWindow(this)!, "Could not save: " + e.Message, "MICO"); }
    }

    static StackPanel Emoji(string e, string text)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(new TextBlock { Text = e, FontFamily = new FontFamily("Segoe UI Emoji"), FontWeight = FontWeights.Normal, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        p.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return p;
    }

    // .shots: grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap 10; aspect 6/5
    FrameworkElement Shots(IReadOnlyList<BitmapSource> shots)
    {
        var g = new UniformGrid2 { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var s in shots)
        {
            var img = new Image { Source = s, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            var b = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Brushes.Black, Cursor = Cursors.Hand, ClipToBounds = true,
                BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)), BorderThickness = new Thickness(2),
                Child = img, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 6, Direction = 270, Opacity = .4 },
            };
            b.Clip = null;
            b.MouseEnter += (_, _) => { var t = (ScaleTransform)b.RenderTransform; t.ScaleX = t.ScaleY = 1.04; };
            b.MouseLeave += (_, _) => { var t = (ScaleTransform)b.RenderTransform; t.ScaleX = t.ScaleY = 1; };
            b.MouseLeftButtonUp += (_, _) => Zoom(s);
            g.Children.Add(b);
        }
        return g;
    }

    static void Zoom(BitmapSource s)
    {
        var w = Application.Current.MainWindow!;
        var width = Math.Min(w.ActualWidth * .9, w.ActualHeight * 1.2);
        var img = new Image { Source = s, Width = width, Height = width * s.PixelHeight / s.PixelWidth, Stretch = Stretch.Fill, Cursor = Cursors.Hand };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        img.Clip = new RectangleGeometry(new Rect(0, 0, img.Width, img.Height), 10, 10);
        Grid? l = null;
        img.MouseLeftButtonDown += (_, e) => { e.Handled = true; ModalHost.Close(l); };
        l = ModalHost.Show(img, null, new SolidColorBrush(Color.FromArgb(217, 0, 0, 0)), blur: false, padding: 0);
        l.Cursor = Cursors.Hand;
    }

    /// <summary>The front of the box on the window, fitted to a cartridge's shape (ui.js fitRect).</summary>
    Rect FrontRect()
    {
        var root = (UIElement?)Application.Current.MainWindow?.Content;
        var tl = Stage.TranslatePoint(new Point(15, 10), root ?? Stage);
        var r = new Rect(tl.X, tl.Y, 300, 450);
        var s = Math.Min(r.Width / CartModel.CW, r.Height / CartModel.CH);
        return new Rect(r.Left + (r.Width - CartModel.CW * s) / 2, r.Top + (r.Height - CartModel.CH * s) / 2, CartModel.CW * s, CartModel.CH * s);
    }
}

/// <summary>auto-fill columns of at least 140 px, gap 10, cells 6:5.</summary>
public sealed class UniformGrid2 : Panel
{
    const double Min = 140, Gap = 10;
    (int cols, double w) Cols(double width)
    {
        var cols = Math.Max(1, (int)Math.Floor((width + Gap) / (Min + Gap)));
        return (cols, (width - Gap * (cols - 1)) / cols);
    }
    protected override Size MeasureOverride(Size a)
    {
        var width = double.IsInfinity(a.Width) ? 600 : a.Width;
        var (cols, w) = Cols(width);
        var h = w * 5 / 6;
        foreach (UIElement c in InternalChildren) c.Measure(new Size(w, h));
        var rows = (InternalChildren.Count + cols - 1) / cols;
        return new Size(width, rows == 0 ? 0 : rows * h + (rows - 1) * Gap);
    }
    protected override Size ArrangeOverride(Size f)
    {
        var (cols, w) = Cols(f.Width);
        var h = w * 5 / 6;
        for (var k = 0; k < InternalChildren.Count; k++)
            InternalChildren[k].Arrange(new Rect(k % cols * (w + Gap), k / cols * (h + Gap), w, h));
        return f;
    }
}
