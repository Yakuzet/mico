using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.Core;

namespace Mico.App.Library;

/// <summary>Everything the front-end shows about one game (ui.js makeInfo()).</summary>
public sealed class GameInfo
{
    public required string Name { get; init; }
    public int Hue { get; init; }
    public required string Title { get; init; }
    public string Developer { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string Year { get; init; } = "";
    public string Genre { get; init; } = "";
    public string Players { get; init; } = "";
    public string Tagline { get; init; } = "";
    public string Description { get; init; } = "";
    public Color Shell { get; init; }
    public Color Accent { get; init; }
    public required BitmapSource Front { get; init; }
    public required BitmapSource Back { get; init; }
    public required BitmapSource Spine { get; init; }
    public required BitmapSource Label { get; init; }
    /// <summary>cart.json art.side: the picture on both sides of the cartridge (null: plain shell plastic).</summary>
    public BitmapSource? Side { get; init; }
    public IReadOnlyList<BitmapSource> Screenshots { get; init; } = [];
    /// <summary>Markdown, pages split by "---"; ![alt](absolute path) pictures.</summary>
    public string? Manual { get; init; }
    /// <summary>Some box art was made by MICO (no cart.json art).</summary>
    public bool Generated { get; init; }
    /// <summary>The screenshots were taken by running the cart.</summary>
    public bool AutoShots { get; init; }
    public bool Dev { get; init; }
    public bool File { get; init; }
}

/// <summary>
/// The game catalogue shared by Home and Library (ui.js "Cartridges: metadata, ROMs, favourites, recent"):
/// built-in carts (carts/*.asm via CartCatalog), added games (one .mico file each in the games/ folder
/// next to MICO.cmd: "Add game" copies the file there, and a .mico put there by hand shows up as well;
/// a file's box art is unpacked into %APPDATA%\MICO\games\&lt;name&gt;\ to show it), built-in games removed from the Library (mico.hidden),
/// genres picked in the box viewer (mico.genres), favourites (mico.favs) and the last five played (mico.recent).
/// </summary>
public static class Games
{
    public static readonly string[] GENRES = ["Action", "Adventure", "Demo", "Platformer", "Puzzle", "Racing", "Rhythm", "RPG", "Shooter", "Sports", "Strategy", "Other"];

    /// <summary>Raised when the list, favourites, recent or a game's details change.</summary>
    public static event Action? Changed;
    /// <summary>Messages for the Dev tab log (a cart failed to assemble, ...).</summary>
    public static event Action<string>? Log;

    static Dictionary<string, CartInfo>? src;
    static readonly Dictionary<string, GameInfo> infoCache = [];
    static readonly Dictionary<string, byte[]?> romCache = [];
    static Dictionary<string, string>? files;   // added games: name -> games/<name>.mico
    static List<string> hidden = Store.Get("mico.hidden", new List<string>());
    static readonly Dictionary<string, string> genreOf = Store.Get("mico.genres", new Dictionary<string, string>());
    static List<string>? favs, recent;

    /// <summary>The built-in carts (MICO_EXAMPLES + MICO_CARTS), by name.</summary>
    public static IReadOnlyDictionary<string, CartInfo> Builtin => src ??= CartCatalog.Load().ToDictionary(c => c.Name);

    /// <summary>The games/ folder next to MICO.cmd: every game added to the Library is one .mico file there.</summary>
    public static string GamesDir => Path.Combine(Paths.Root, "games");

    static string Slug(string s)
    {
        var t = Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return t.Length > 0 ? t : "game";
    }

    // games/*.mico by name (the file name; "-2" ... when a built-in cart has the same name)
    static Dictionary<string, string> Files
    {
        get
        {
            if (files != null) return files;
            files = [];
            MoveOldGames();
            if (!Directory.Exists(GamesDir)) return files;
            foreach (var f in Directory.GetFiles(GamesDir, "*.mico").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var stem = Slug(Path.GetFileNameWithoutExtension(f));
                var n = stem;
                for (var k = 2; Builtin.ContainsKey(n) || files.ContainsKey(n); k++) n = stem + "-" + k;
                files[n] = f;
            }
            return files;
        }
    }

    // Until 5.0.3 added games were kept in the settings (mico.userCarts): write each as a file in games/
    static void MoveOldGames()
    {
        JsonObject? old;
        try { old = Store.Get<JsonObject?>("mico.userCarts", null); } catch { return; }
        if (old == null || old.Count == 0) return;
        var left = new JsonObject();
        foreach (var (name, v) in old.ToList())
        {
            try
            {
                byte[]? rom = null;
                if (v?["rom"]?.GetValue<string>() is { } b64) rom = Convert.FromBase64String(b64);
                else if (v?["src"]?.GetValue<string>() is { } src) rom = CoreBridge.Assemble(src)?.Rom;
                if (rom == null) { left[name] = v?.DeepClone(); continue; }
                Directory.CreateDirectory(GamesDir);
                var stem = Slug(Regex.Replace(name, "^my-", ""));
                var dest = Path.Combine(GamesDir, stem + ".mico");
                for (var k = 2; System.IO.File.Exists(dest); k++) dest = Path.Combine(GamesDir, $"{stem}-{k}.mico");
                var art = v?["art"]?.GetValue<bool>() == true && System.IO.File.Exists(Path.Combine(ArtDir(name), "cart.json")) ? ArtDir(name) : null;
                MicoPack.Write(dest, rom, art);
            }
            catch (Exception e) { Log?.Invoke($"{name}: could not move it to games/: {e.Message}"); left[name] = v?.DeepClone(); }
        }
        if (left.Count > 0) Store.Set("mico.userCarts", left); else Store.Remove("mico.userCarts");
    }

    static FileSystemWatcher? watcher;
    /// <summary>Creates games/ and watches it: a .mico put there or deleted by hand updates the Library.</summary>
    public static void WatchGames()
    {
        if (watcher != null) return;
        try
        {
            Directory.CreateDirectory(GamesDir);
            watcher = new FileSystemWatcher(GamesDir, "*.mico") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            System.Windows.Threading.DispatcherTimer? t = null;
            void Later()
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    t ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    t.Stop();
                    t.Tick -= Fire; t.Tick += Fire;
                    t.Start();
                });
            }
            void Fire(object? o, EventArgs e) { t!.Stop(); Refresh(); }
            watcher.Created += (_, _) => Later(); watcher.Deleted += (_, _) => Later();
            watcher.Renamed += (_, _) => Later(); watcher.Changed += (_, _) => Later();
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) { Log?.Invoke("games/ folder: " + e.Message); }
    }

    public static bool IsUser(string n) => Files.ContainsKey(n);
    /// <summary>The games/ file of an added game (null for a built-in one).</summary>
    public static string? FileOf(string n) => Files.TryGetValue(n, out var f) ? f : null;
    public static bool Has(string n) => Files.ContainsKey(n) || (Builtin.ContainsKey(n) && !hidden.Contains(n));
    /// <summary>The games in the Library: built-in ones (by name) that were not removed, then the files in games/.</summary>
    public static List<string> Names() => [.. Builtin.Keys.Where(n => !hidden.Contains(n)), .. Files.Keys];
    public static int RemovedCount => hidden.Count(Builtin.ContainsKey);

    public static int HashHue(string s)
    {
        uint x = 7;
        unchecked { foreach (var ch in s) x = x * 31 + ch; }
        return (int)(x % 12);
    }

    /// <summary>The cartridge image (assembled from source and kept), or null when it does not assemble.</summary>
    public static byte[]? Rom(string name)
    {
        if (romCache.TryGetValue(name, out var c)) return c;
        if (Files.TryGetValue(name, out var file))
        {
            try { return romCache[name] = MicoPack.Read(file, ArtDir(name)).Rom; }
            catch (Exception e) { Log?.Invoke($"games/{Path.GetFileName(file)}: {e.Message}"); return romCache[name] = null; }
        }
        var text = Builtin.TryGetValue(name, out var ci) ? ci.Source : null;
        if (text == null) return romCache[name] = null;
        var r = CoreBridge.Assemble(text);
        if (r == null) return null;                     // no assembler yet: try again later
        if (r.Rom == null) { Log?.Invoke($"{name} failed to assemble: line {r.Line}: {r.Error}"); return romCache[name] = null; }
        return romCache[name] = r.Rom;
    }

    public static int SizeOf(string n) => Rom(n)?.Length ?? 0;
    public static string SizeText(int b) => b >= 1024 ? (b / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " KB" : b + " B";

    sealed record Meta(string? Title, string? Developer, string? Publisher, string? Year, string? Genre, string? Players, string? Tagline,
        string? Description, string? Shell, string? Accent, CartArt? Art, IReadOnlyList<string>? Shots, string? Manual, int? Hue = null);

    static Meta FromCart(CartInfo c) =>
        new(c.Title, c.Developer, c.Publisher, c.Year, c.Genre, c.Players, c.Tagline, c.Description, c.Shell, c.Accent, c.Art, c.Screenshots, c.Manual);

    /// <summary>Where an added game's box art (from its .mico) is kept.</summary>
    public static string ArtDir(string n) => Path.Combine(Paths.Profile, "games", n);

    /// <summary>The folder with an installed game's cart.json and pictures (null: none), for Save .mico.</summary>
    public static string? CartDir(string n) =>
        Files.ContainsKey(n) ? (Rom(n) != null && System.IO.File.Exists(Path.Combine(ArtDir(n), "cart.json")) ? ArtDir(n) : null)
        : Builtin.TryGetValue(n, out var c) && c.HasMeta ? Path.Combine(Paths.Carts, n) : null;

    /// <summary>The size of a game's box art in bytes (0: none); not part of the game.</summary>
    public static long ArtBytes(string n)
    {
        var d = CartDir(n);
        if (d == null) return 0;
        try { return new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { return 0; }
    }

    static Meta MetaOf(string n)
    {
        Meta m;
        if (Files.TryGetValue(n, out var file))
            m = CartDir(n) is { } d ? FromCart(CartCatalog.LoadDir(n, d, ""))
                : new Meta(TitleOf(file), "", null, null, null, null, null, null, null, null, null, null, null);
        else if (Builtin.TryGetValue(n, out var c) && c.HasMeta)
            m = new Meta(c.Title, c.Developer, c.Publisher, c.Year, c.Genre, c.Players, c.Tagline, c.Description, c.Shell, c.Accent, c.Art, c.Screenshots, c.Manual);
        else m = new Meta(null, null, null, null, null, null, null, null, null, null, null, null, null);
        if (genreOf.TryGetValue(n, out var g)) m = m with { Genre = g };
        return m;
    }

    static BitmapSource? LoadImage(string? path)
    {
        if (path == null) return null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(path); b.EndInit();
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    static string Cap(string n) => n.Length == 0 ? n : char.ToUpperInvariant(n[0]) + n[1..];

    static GameInfo Make(string name, Meta m, byte[]? rom, bool dev = false, bool file = false)
    {
        var hue = m.Hue ?? HashHue(name);
        BitmapSource? front = LoadImage(m.Art?.Front), back = LoadImage(m.Art?.Back), spine = LoadImage(m.Art?.Spine), label = LoadImage(m.Art?.Label);
        var side = LoadImage(m.Art?.Side);
        var shots = (m.Shots ?? []).Select(LoadImage).OfType<BitmapSource>().ToList();
        bool generated = false, auto = false;
        if (front == null || back == null || spine == null || label == null || shots.Count == 0)
        {
            var r = rom ?? Rom(name);
            var raw = r != null ? PixelArt.AutoShots(r) : [];
            if (shots.Count == 0) { shots = raw.Select(s => s.ToBitmap()).ToList(); auto = true; }
            var g = PixelArt.Generate(hue, m.Title ?? Cap(name), m.Developer, m.Description, m.Tagline, raw);
            if (front == null) { front = g.Front; generated = true; }
            if (back == null) { back = g.Back; generated = true; }
            if (spine == null) { spine = g.Spine; generated = true; }
            if (label == null) { label = g.Label; generated = true; }
        }
        return new GameInfo
        {
            Name = name, Hue = hue, Title = string.IsNullOrEmpty(m.Title) ? Cap(name) : m.Title!, Developer = m.Developer ?? "", Publisher = m.Publisher ?? "",
            Year = m.Year ?? "", Genre = m.Genre ?? "", Players = m.Players ?? "", Tagline = m.Tagline ?? "", Description = m.Description ?? "",
            Shell = Css3D.Hex(m.Shell, PixelArt.HueColor(hue, 3)), Accent = Css3D.Hex(m.Accent, PixelArt.HueColor(hue, 2)),
            Front = front, Back = back, Spine = spine, Label = label, Side = side, Screenshots = shots, Manual = m.Manual,
            Generated = generated, AutoShots = auto, Dev = dev, File = file,
        };
    }

    public static GameInfo Info(string name)
    {
        if (infoCache.TryGetValue(name, out var i)) return i;
        return infoCache[name] = Make(name, MetaOf(name), null);
    }

    /// <summary>A cart that is not in the Library: the Dev build (dev: true) or a file played once (file: true).</summary>
    public static GameInfo MakeInfo(string name, string title, byte[] rom, string developer = "", int? hue = null, string? shell = null, string? accent = null, bool dev = false, bool file = false)
        => Make(name, new Meta(title, developer, null, null, null, null, null, null, shell, accent, null, null, null, hue), rom, dev, file);

    /// <summary>A .mico played once, with its box art (cart.json from the file).</summary>
    public static GameInfo FileInfo(string name, string title, byte[] rom, CartInfo? art)
        => art == null ? MakeInfo(name, title, rom, file: true) : Make(name, FromCart(art), rom, file: true);

    /// <summary>The Dev tab's cartridge (APP.insertDev's info).</summary>
    public static GameInfo DevInfo(byte[] rom) => MakeInfo("dev", "Dev build", rom, "you", 1, "#9aa0b4", "#5a6078", dev: true);

    // ---------- favourites and recent ----------
    public static List<string> Favs
    {
        get
        {
            if (favs == null)
            {
                favs = Store.Get<List<string>?>("mico.favs", null)!;
                if (favs == null) { favs = Names().Where(n => Builtin.TryGetValue(n, out var c) && c.HasMeta).ToList(); Store.Set("mico.favs", favs); }   // first run: carts with box art
                favs = favs.Where(Has).ToList();
            }
            return favs;
        }
    }
    public static List<string> Recent => recent ??= Store.Get("mico.recent", new List<string>()).Where(Has).ToList();
    public static bool IsFav(string n) => Favs.Contains(n);
    public static void SetFav(string n, bool on)
    {
        var f = Favs.Where(x => x != n).ToList();
        if (on) f.Insert(0, n);
        favs = f; Store.Set("mico.favs", favs); Changed?.Invoke();
    }
    public static void AddRecent(string n)
    {
        recent = new[] { n }.Concat(Recent.Where(x => x != n)).Take(5).ToList();
        Store.Set("mico.recent", recent); Changed?.Invoke();
    }

    // ---------- Library edits ----------
    public static void SetGenre(string n, string? genre)
    {
        if (!string.IsNullOrEmpty(genre)) genreOf[n] = genre; else genreOf.Remove(n);
        Store.Set("mico.genres", genreOf);
        infoCache.Remove(n);
        Changed?.Invoke();
    }

    /// <summary>Remove a game: a built-in one is only hidden ("Show removed" brings it back), an added one's file goes to the Recycle Bin.</summary>
    public static void Remove(string n)
    {
        if (Files.TryGetValue(n, out var file))
        {
            // the file goes to the Recycle Bin, so a game removed by mistake can be brought back
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception e) { Log?.Invoke($"games/{Path.GetFileName(file)}: {e.Message}"); }
            files = null; romCache.Remove(n); infoCache.Remove(n);
            try { if (Directory.Exists(ArtDir(n))) Directory.Delete(ArtDir(n), true); } catch { }
        }
        else { hidden = hidden.Append(n).Distinct().ToList(); Store.Set("mico.hidden", hidden); }
        favs = Favs.Where(Has).ToList(); Store.Set("mico.favs", favs);
        recent = Recent.Where(Has).ToList(); Store.Set("mico.recent", recent);
        Changed?.Invoke();
    }

    public static void RestoreRemoved() { hidden = []; Store.Set("mico.hidden", hidden); favs = null; recent = null; Changed?.Invoke(); }

    /// <summary>A game read from a file: its source (.asm), cartridge, and box art from a packed .mico (null: none).</summary>
    public sealed record CartFile(string? Src, byte[] Rom, CartInfo? Art = null);

    /// <summary>
    /// Reads a .mico (packed with box art, or a bare cartridge) or .asm (assembled here) file; a packed
    /// .mico's box art is unpacked into artDir (default: a folder for files played once). Throws with a
    /// message for the person; the game's size is its cartridge alone, whatever the size of its box art.
    /// </summary>
    public static CartFile ReadCart(string path, string? artDir = null)
    {
        var fn = Path.GetFileName(path);
        if (Path.GetExtension(path).Equals(".asm", StringComparison.OrdinalIgnoreCase))
        {
            var text = System.IO.File.ReadAllText(path).Replace("\r\n", "\n");
            var r = CoreBridge.Assemble(text) ?? throw new Exception($"{fn}: the assembler is not available in this build");
            if (r.Rom == null) throw new Exception($"{fn}: line {r.Line}: {r.Error}");
            return new CartFile(text, r.Rom);
        }
        MicoPack.Contents c;
        try { c = MicoPack.Read(path, artDir ?? Path.Combine(Paths.Profile, "games", "_played-once")); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { throw new Exception($"{fn}: {e.Message}"); }
        var stem = Regex.Replace(Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return new CartFile(null, c.Rom, c.ArtDir != null ? CartCatalog.LoadDir(stem.Length > 0 ? stem : "game", c.ArtDir, "") : null);
    }

    public static string TitleOf(string path)
    {
        var t = Regex.Replace(Path.GetFileName(path), @"\.(mico|asm)$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, "[-_]+", " ").Trim();
        t = Regex.Replace(t, @"\b\w", m => m.Value.ToUpperInvariant());
        return t.Length > 0 ? t : "Cartridge";
    }

    /// <summary>
    /// Add .mico/.asm files to the Library: each becomes one .mico file in games/ (a .mico is copied as it
    /// is; an .asm is assembled and packed with its carts/&lt;name&gt;/ box art when it has one). Returns the
    /// new names; problems go to bad.
    /// </summary>
    public static List<string> AddFiles(IEnumerable<string> paths, List<string> bad)
    {
        var added = new List<string>();
        Directory.CreateDirectory(GamesDir);
        foreach (var p in paths)
        {
            var tmp = Path.Combine(Paths.Profile, "games", "_adding");
            CartFile c;
            try { c = ReadCart(p, tmp); } catch (Exception e) { bad.Add(e.Message); continue; }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
            // already in games/: nothing to copy
            var inGames = Files.FirstOrDefault(f => string.Equals(Path.GetFullPath(f.Value), Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase));
            if (inGames.Key != null) { added.Add(inGames.Key); continue; }
            var stem = Slug(Regex.Replace(Path.GetFileNameWithoutExtension(p), "-source$", "", RegexOptions.IgnoreCase));
            var name = stem;
            for (var k = 2; Builtin.ContainsKey(name) || System.IO.File.Exists(Path.Combine(GamesDir, name + ".mico")); k++) name = stem + "-" + k;
            var dest = Path.Combine(GamesDir, name + ".mico");
            try
            {
                if (c.Src != null)
                {
                    var cd = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(p))!, Path.GetFileNameWithoutExtension(p));
                    MicoPack.Write(dest, c.Rom, System.IO.File.Exists(Path.Combine(cd, "cart.json")) ? cd : null);
                }
                else System.IO.File.Copy(p, dest);
            }
            catch (Exception e) { bad.Add($"{Path.GetFileName(p)}: {e.Message}"); continue; }
            files = null;
            if (Files.ContainsKey(name)) added.Add(name);
        }
        if (added.Count > 0) { infoCache.Clear(); Changed?.Invoke(); }
        return added;
    }

    /// <summary>Forget cached ROMs and art (e.g. after the assembler became available).</summary>
    public static void Refresh() { romCache.Clear(); infoCache.Clear(); src = null; files = null; Changed?.Invoke(); }
}
