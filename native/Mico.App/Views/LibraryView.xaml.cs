using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.App.Library;
using Microsoft.Win32;

namespace Mico.App.Views;

/// <summary>
/// The Library tab (ui.js "Library: boxed cartridges"): a grid of real 3D boxes, filter (All / Favorites),
/// genre, search, sorting with group headers, Open .mico file (play once), Add .mico file (kept),
/// remove / Show removed. Clicking a box opens the box viewer.
/// </summary>
public partial class LibraryView : UserControl
{
    readonly Dictionary<string, BoxTile> tiles = [];
    bool built, busy, syncing;
    string filter = "all";

    public LibraryView()
    {
        InitializeComponent();
        Games.Changed += () => Dispatcher.BeginInvoke(() => { if (built && !busy) Rebuild(); });
        IsVisibleChanged += (_, _) => { if (IsVisible && !built) Build(); };
        Loaded += (_, _) =>
        {
            if (IsVisible && !built) Build();
            StartupOptions();
        };
    }

    // --viewer <name> / --manual <name> open them at start (for checks with --shot)
    bool startupDone;
    void StartupOptions()
    {
        if (startupDone) return;
        startupDone = true;
        var a = Environment.GetCommandLineArgs();
        string? Arg(string k) { var i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        var v = Arg("--viewer");
        var m = Arg("--manual");
        Dispatcher.BeginInvoke(() =>
        {
            if (v != null && Games.Has(v)) OpenViewer(Games.Info(v), tiles.GetValueOrDefault(v));
            if (m != null && Games.Has(m) && Games.Info(m).Manual != null)
            {
                ManualView.Open(Games.Info(m));
                if (Arg("--manual-turn") is { } mt && double.TryParse(mt, System.Globalization.CultureInfo.InvariantCulture, out var f))
                {
                    ManualView.DebugFreeze = f;
                    _ = Task.Delay(500).ContinueWith(_ => Dispatcher.Invoke(ManualView.DebugTurn));
                }
            }
            if (Arg("--hover") is { } h && tiles.TryGetValue(h, out var t)) t.DebugHover();
            if (Arg("--openbox") is { } ob && tiles.TryGetValue(ob, out var t2)) _ = t2.OpenBox();
            if (Arg("--playbox") is { } pb && tiles.TryGetValue(pb, out var t3)) _ = PlayFromLibrary(t3.Info, t3);
            if (Arg("--dump-layout") is { } dump) _ = DumpLayout(dump);
            if (Arg("--hash-art") is { } ha) DebugHashArt(Games.Info(ha));
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // element rects in window-content pixels, to compare with getBoundingClientRect() in the browser
    // --hash-art <name>: writes "w h hash" for front, spine and back to art-hash.txt in the profile
    // (the same hash a browser can take from the canvases ui.js makes: h = h*31 + byte, over RGBA)
    static void DebugHashArt(GameInfo gi)
    {
        var lines = new List<string>();
        foreach (var b in new[] { gi.Front, gi.Spine, gi.Back })
        {
            var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight;
            var px = new byte[w * h * 4];
            c.CopyPixels(px, w * 4, 0);
            uint hash = 0;
            for (var i = 0; i < px.Length; i += 4)
                foreach (var v in new[] { px[i + 2], px[i + 1], px[i], px[i + 3] }) hash = unchecked(hash * 31 + v);
            lines.Add($"{w} {h} {hash}");
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(c));
            using (var f = File.Create(Path.Combine(Mico.Core.Paths.Profile, $"art-{lines.Count}.png"))) enc.Save(f);
        }
        File.WriteAllLines(Path.Combine(Mico.Core.Paths.Profile, "art-hash.txt"), lines);
    }

    async Task DumpLayout(string file)
    {
        await Task.Delay(1200);
        var root = (UIElement)Application.Current.MainWindow!.Content;
        string R(FrameworkElement e) { var p = e.TranslatePoint(new Point(), root); return $"[{p.X:0.#},{p.Y:0.#},{e.ActualWidth:0.#},{e.ActualHeight:0.#}]"; }
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("grid " + R(Grid));
        sb.AppendLine("count " + R(Count));
        foreach (var t in tiles.Values.Where(t => t.Visibility == Visibility.Visible))
        {
            var (w, ti, su) = t.DebugParts();
            sb.AppendLine($"{t.Info.Name} wrap {R(w)} b {R(ti)} small {R(su)}");
        }
        System.IO.File.WriteAllText(file, sb.ToString());
    }

    public void Build()
    {
        built = true;
        Rebuild();
    }

    /// <summary>buildLibrary(): one box per game, the genre list, "Show removed".</summary>
    public void Rebuild()
    {
        var names = Games.Names();
        foreach (var k in tiles.Keys.Where(k => !names.Contains(k)).ToList()) tiles.Remove(k);
        Grid.Children.Clear();
        foreach (var n in names)
        {
            var i = Games.Info(n);
            if (!tiles.TryGetValue(n, out var t) || t.Info != i)
            {
                t = new BoxTile(i);
                t.OpenViewer += x => OpenViewer(x.Info, x);
                t.Play += x => _ = PlayFromLibrary(x.Info, x);
                t.Fav += x => { if (Games.IsFav(x.Info.Name)) Games.SetFav(x.Info.Name, false); else _ = FavFromLibrary(x.Info, x); };
                t.RemoveMe += x => _ = RemoveGame(x.Info);
                tiles[n] = t;
            }
            t.UpdateSub();
            t.SyncFav();
            Grid.Children.Add(t);
        }
        // genre filter: the genres of the games in the Library
        syncing = true;
        var keep = (Genre.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var gs = names.Select(n => GenreName(Games.Info(n))).Distinct()
            .OrderBy(g => g == "No genre" ? 1 : 0).ThenBy(g => g, StringComparer.CurrentCulture).ToList();
        Genre.Items.Clear();
        Genre.Items.Add(new ComboBoxItem { Content = "All genres", Tag = "" });
        foreach (var g in gs) Genre.Items.Add(new ComboBoxItem { Content = g, Tag = g });
        Genre.SelectedIndex = Math.Max(0, gs.IndexOf(keep) + 1);
        syncing = false;
        var hid = Games.RemovedCount;
        Restore.Visibility = hid > 0 ? Visibility.Visible : Visibility.Collapsed;
        Restore.Content = $"Show removed ({hid})";
        SortLibrary();
    }

    static string GenreName(GameInfo i) => string.IsNullOrEmpty(i.Genre) ? "No genre" : i.Genre;
    static string DevName(GameInfo i) => string.IsNullOrEmpty(i.Developer) ? "Unknown developer" : i.Developer;

    /// <summary>sortLibrary(): order, filter and group headers.</summary>
    void SortLibrary()
    {
        if (!built) return;
        var k = (Sort.SelectedItem as ComboBoxItem)?.Tag as string ?? "az";
        var q = Search.Text.Trim().ToLowerInvariant();
        var gf = (Genre.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var cmp = StringComparer.CurrentCulture;
        var items = Games.Names().Where(tiles.ContainsKey).Select(n => tiles[n]).ToList();
        int ByTitle(BoxTile a, BoxTile b) => cmp.Compare(a.Info.Title, b.Info.Title);
        items.Sort((a, b) =>
        {
            GameInfo A = a.Info, B = b.Info;
            int r = k switch
            {
                "dev" => cmp.Compare(DevName(A), DevName(B)),
                "genre" => (GenreName(A) == "No genre" ? 1 : 0) - (GenreName(B) == "No genre" ? 1 : 0) is var x && x != 0 ? x : cmp.Compare(GenreName(A), GenreName(B)),
                "size" => Games.SizeOf(B.Name) - Games.SizeOf(A.Name),
                _ => 0,
            };
            return r != 0 ? r : ByTitle(a, b);
        });
        bool Hit(BoxTile t)
        {
            var i = t.Info;
            return (q.Length == 0 || (i.Title + " " + i.Developer + " " + i.Genre).ToLowerInvariant().Contains(q))
                && (filter == "all" || Games.IsFav(i.Name)) && (gf.Length == 0 || GenreName(i) == gf);
        }
        string? GroupOf(BoxTile t) => k == "genre" ? GenreName(t.Info) : k == "dev" ? DevName(t.Info) : null;
        var hits = items.Where(Hit).ToList();
        Grid.Children.Clear();
        string? last = null;
        foreach (var t in items)
        {
            var hit = hits.Contains(t);
            t.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
            var key = hit ? GroupOf(t) : null;
            if (key != null && key != last)
            {
                last = key;
                Grid.Children.Add(GroupHeader(key, hits.Count(x => GroupOf(x) == key)));
            }
            Grid.Children.Add(t);
        }
        Count.Text = $"{hits.Count} of {items.Count} game{(items.Count == 1 ? "" : "s")}";
    }

    // .libGroup: "GENRE  n" and a line to the end of the row
    static FrameworkElement GroupHeader(string key, int n)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var t = new LetterText { Text = key.ToUpperInvariant(), FontSize = 13, FontWeight = FontWeights.Black, Spacing = 3, Foreground = (Brush)BoxTile.Res["Fg"], VerticalAlignment = VerticalAlignment.Center };
        var s = new LetterText { Text = n.ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Spacing = 1, Foreground = (Brush)BoxTile.Res["Dim"], Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = new Border { Height = 1, Background = (Brush)BoxTile.Res["Line"], Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Controls.Grid.SetColumn(s, 1); System.Windows.Controls.Grid.SetColumn(line, 2);
        g.Children.Add(t); g.Children.Add(s); g.Children.Add(line);
        LibraryGrid.SetIsHeader(g, true);
        return g;
    }

    void Filter_Checked(object sender, RoutedEventArgs e) { filter = sender == FilterFav ? "fav" : "all"; SortLibrary(); }
    void Genre_Changed(object sender, SelectionChangedEventArgs e) { if (!syncing) SortLibrary(); }
    void Sort_Changed(object sender, SelectionChangedEventArgs e) => SortLibrary();
    void Search_Changed(object sender, TextChangedEventArgs e) => SortLibrary();
    void Restore_Click(object sender, RoutedEventArgs e) => Games.RestoreRemoved();

    /// <summary>Remove a game: a built-in one is only hidden ("Show removed" brings it back), an added file is deleted.</summary>
    public async Task RemoveGame(GameInfo i)
    {
        var own = Games.IsUser(i.Name);
        var msg = own ? $"Remove {i.Title} from the Library?\nIt was added from a file, so it is deleted from this computer."
                      : $"Remove {i.Title} from the Library?\n\"Show removed\" brings it back.";
        if (MessageBox.Show(Window.GetWindow(this)!, msg, "MICO", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (AppState.Cart?.Name == i.Name && !AppState.Cart.Dev && !AppState.Cart.File)
        {
            if (AppState.EjectCart != null) await AppState.EjectCart(); else AppState.Eject();
        }
        BoxViewer.CloseIfOpen();
        Games.Remove(i.Name);
    }

    // Open .mico file: play it once. Add .mico file: keep it in the Library (this computer).
    void Open_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "MICO cartridges (*.mico;*.asm)|*.mico;*.asm", Title = "Open .mico file" };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        Games.CartFile c;
        try { c = Games.ReadCart(d.FileName); } catch (Exception err) { MessageBox.Show(Window.GetWindow(this)!, err.Message, "MICO"); return; }
        AppState.InsertFile(c.Rom, Games.TitleOf(d.FileName));
        AppState.ShowTabHook?.Invoke("home");
    }

    void Add_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "MICO cartridges (*.mico;*.asm)|*.mico;*.asm", Title = "Add .mico file", Multiselect = true };
        if (d.ShowDialog(Window.GetWindow(this)) != true) return;
        var bad = new List<string>();
        var added = Games.AddFiles(d.FileNames, bad);
        if (bad.Count > 0) MessageBox.Show(Window.GetWindow(this)!, "Not added:\n" + string.Join("\n", bad), "MICO");
        if (added.Count == 0) return;
        Rebuild();
        Dispatcher.BeginInvoke(() =>
        {
            if (tiles.TryGetValue(added[0], out var t)) t.BringIntoView();
            foreach (var n in added) if (tiles.TryGetValue(n, out var x)) x.Flash();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void OpenViewer(GameInfo i, BoxTile? from) => BoxViewer.Open(i, from, this);

    /// <summary>The box opens, the cartridge rises out and flies to the console (ui.js playFromLibrary).</summary>
    public async Task PlayFromLibrary(GameInfo i, BoxTile? w)
    {
        if (busy) return;
        if (AppState.Cart?.Name == i.Name && !AppState.Cart.Dev && !AppState.Cart.File) { AppState.ShowTabHook?.Invoke("home"); return; }
        if (w == null || !w.IsVisible) { await AppState.PlayGame(i, null); return; }
        busy = true;
        Rect r;
        try { r = await w.OpenBox(); } finally { busy = false; }
        await AppState.PlayGame(i, r);
    }

    /// <summary>The cartridge rises out of its box and flies to the favourites shelf (ui.js favFromLibrary).</summary>
    public async Task FavFromLibrary(GameInfo i, BoxTile? w)
    {
        if (busy) return;
        if (w == null || !w.IsVisible || AppState.Cart?.Name == i.Name)
        {
            Games.SetFav(i.Name, true);
            if (AppState.Cart?.Name == i.Name) AppState.ShowTabHook?.Invoke("home");
            return;
        }
        busy = true;
        try
        {
            var r = await w.OpenBox();
            Games.SetFav(i.Name, true);
            w.SyncFav();
            if (AppState.ShelveFromRect != null) await AppState.ShelveFromRect(i, r);
            else AppState.ShowTabHook?.Invoke("home");
        }
        finally { busy = false; }
    }
}
