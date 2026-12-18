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
/// built-in carts (carts/*.asm via CartCatalog), games added with "Add game" (Store mico.userCarts:
/// { name: { title, src } | { title, rom: base64, art?: true } }; a packed .mico's box art is unpacked
/// into %APPDATA%\MICO\games\&lt;name&gt;\), built-in games removed from the Library (mico.hidden),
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
    static JsonObject user = LoadUser();
    static List<string> hidden = Store.Get("mico.hidden", new List<string>());
    static readonly Dictionary<string, string> genreOf = Store.Get("mico.genres", new Dictionary<string, string>());
    static List<string>? favs, recent;

    /// <summary>The built-in carts (MICO_EXAMPLES + MICO_CARTS), by name.</summary>
    public static IReadOnlyDictionary<string, CartInfo> Builtin => src ??= CartCatalog.Load().ToDictionary(c => c.Name);

    static JsonObject LoadUser()
    {
        try { return Store.Get<JsonObject?>("mico.userCarts", null) ?? new JsonObject(); } catch { return new JsonObject(); }
    }

    public static bool IsUser(string n) => user.ContainsKey(n);
    public static bool Has(string n) => user.ContainsKey(n) || (Builtin.ContainsKey(n) && !hidden.Contains(n));
    /// <summary>The games in the Library: built-in ones (by name) that were not removed, then added files.</summary>
    public static List<string> Names() => [.. Builtin.Keys.Where(n => !hidden.Contains(n)), .. user.Select(p => p.Key)];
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
        if (user[name] is JsonObject u && u["rom"]?.GetValue<string>() is { } b64)
        {
            try { return romCache[name] = Convert.FromBase64String(b64); } catch { return romCache[name] = null; }
        }
        var text = user[name] is JsonObject u2 ? u2["src"]?.GetValue<string>() : Builtin.TryGetValue(name, out var ci) ? ci.Source : null;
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
        user[n] is JsonObject u ? (u["art"]?.GetValue<bool>() == true && System.IO.File.Exists(Path.Combine(ArtDir(n), "cart.json")) ? ArtDir(n) : null)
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
        if (user[n] is JsonObject ua && ua["art"]?.GetValue<bool>() == true && System.IO.File.Exists(Path.Combine(ArtDir(n), "cart.json")))
            m = FromCart(CartCatalog.LoadDir(n, ArtDir(n), ""));
        else if (user[n] is JsonObject u) m = new Meta(u["title"]?.GetValue<string>(), u["developer"]?.GetValue<string>() ?? "", null, null, null, null, null, null, null, null, null, null, null);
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

    /// <summary>Remove a game: a built-in one is only hidden ("Show removed" brings it back), an added file is deleted.</summary>
    public static void Remove(string n)
    {
        if (user.ContainsKey(n))
        {
            user.Remove(n); SaveUser(); romCache.Remove(n); infoCache.Remove(n);
            try { if (Directory.Exists(ArtDir(n))) Directory.Delete(ArtDir(n), true); } catch { }
        }
        else { hidden = hidden.Append(n).Distinct().ToList(); Store.Set("mico.hidden", hidden); }
        favs = Favs.Where(Has).ToList(); Store.Set("mico.favs", favs);
        recent = Recent.Where(Has).ToList(); Store.Set("mico.recent", recent);
        Changed?.Invoke();
    }

    public static void RestoreRemoved() { hidden = []; Store.Set("mico.hidden", hidden); favs = null; recent = null; Changed?.Invoke(); }

    static void SaveUser() => Store.Set("mico.userCarts", user);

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

    /// <summary>Add .mico/.asm files to the Library. Returns the new names; problems go to bad.</summary>
    public static List<string> AddFiles(IEnumerable<string> paths, List<string> bad)
    {
        var added = new List<string>();
        foreach (var p in paths)
        {
            var stem = Regex.Replace(Path.GetFileName(p), @"\.(mico|asm)$", "", RegexOptions.IgnoreCase).ToLowerInvariant();
            stem = Regex.Replace(stem, "[^a-z0-9]+", "-").Trim('-');
            var b = "my-" + (stem.Length > 0 ? stem : "game");
            var name = b;
            for (var k = 2; user.ContainsKey(name) || Builtin.ContainsKey(name) || added.Contains(name); k++) name = b + "-" + k;
            CartFile c;
            try { c = ReadCart(p, ArtDir(name)); }
            catch (Exception e) { bad.Add(e.Message); try { if (Directory.Exists(ArtDir(name))) Directory.Delete(ArtDir(name), true); } catch { } continue; }
            var o = new JsonObject { ["title"] = c.Art?.Title is { Length: > 0 } t && c.Art.HasMeta ? t : TitleOf(p) };
            if (c.Src != null) o["src"] = c.Src; else o["rom"] = Convert.ToBase64String(c.Rom);
            if (c.Art != null) o["art"] = true;
            else try { if (Directory.Exists(ArtDir(name))) Directory.Delete(ArtDir(name), true); } catch { }
            o["added"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            user[name] = o;
            romCache[name] = c.Rom;
            added.Add(name);
        }
        if (added.Count > 0) { SaveUser(); Changed?.Invoke(); }
        return added;
    }

    /// <summary>Forget cached ROMs and art (e.g. after the assembler became available).</summary>
    public static void Refresh() { romCache.Clear(); infoCache.Clear(); src = null; Changed?.Invoke(); }
}
