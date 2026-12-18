using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mico.Core;

/// <summary>Box art of a cartridge: absolute paths of image files (null when the cart has none).
/// Side: the picture on both narrow sides of the cartridge itself, and turned on the end in the slot (optional).</summary>
public sealed record CartArt(string? Front, string? Back, string? Spine, string? Label, string? Side = null);

/// <summary>
/// One cartridge of carts/: its source (carts/&lt;name&gt;.asm) and, when carts/&lt;name&gt;/cart.json exists,
/// its box details, art and manual (README "Cartridge art and manual"). The native counterpart of
/// MICO_EXAMPLES[name] + MICO_CARTS[name] that tools/build.js writes into examples.js.
/// Image paths are absolute; in the manual, ![alt](file) points at absolute paths as well.
/// </summary>
public sealed record CartInfo(
    string Name, string Source, bool HasMeta,
    string Title, string? Developer, string? Publisher, string? Year, string? Genre, string? Players,
    string? Tagline, string? Description, string? Shell, string? Accent, string? LabelText,
    CartArt Art, IReadOnlyList<string> Screenshots, string? Manual);

public static class CartCatalog
{
    static readonly string[] ImageExt = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    /// <summary>Reads every carts/*.asm (sorted by name, like tools/build.js). Problems go to warnings.</summary>
    public static List<CartInfo> Load(List<string>? warnings = null, string? cartsDir = null)
    {
        var dir = cartsDir ?? Paths.Carts;
        var list = new List<CartInfo>();
        if (!Directory.Exists(dir)) return list;
        foreach (var file in Directory.GetFiles(dir, "*.asm").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
        {
            try { list.Add(LoadOne(dir, file, warnings)); }
            catch (Exception e) { warnings?.Add($"{Path.GetFileName(file)}: {e.Message}"); }
        }
        return list;
    }

    public static CartInfo LoadOne(string dir, string asmFile, List<string>? warnings = null)
    {
        var name = Path.GetFileNameWithoutExtension(asmFile);
        var src = File.ReadAllText(asmFile).Replace("\r\n", "\n");
        return LoadDir(name, Path.Combine(dir, name), src, warnings);
    }

    /// <summary>A cart's details from a folder with cart.json (carts/&lt;name&gt;/, or the box art of a .mico).</summary>
    public static CartInfo LoadDir(string name, string cdir, string src, List<string>? warnings = null)
    {
        cdir = Path.GetFullPath(cdir).TrimEnd(Path.DirectorySeparatorChar);
        var cj = Path.Combine(cdir, "cart.json");
        var none = new CartInfo(name, src, false, name, null, null, null, null, null, null, null, null, null, null,
            new CartArt(null, null, null, null), [], null);
        if (!File.Exists(cj)) return none;
        JsonElement m;
        try { m = JsonDocument.Parse(File.ReadAllText(cj)).RootElement; }
        catch (Exception e) { warnings?.Add($"{name}/cart.json: {e.Message}"); return none; }

        string? Str(string k) => m.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString() : null;
        string? Img(string? rel)
        {
            if (rel == null) return null;
            var p = Path.GetFullPath(Path.Combine(cdir, rel));
            if (!p.StartsWith(cdir + Path.DirectorySeparatorChar)) { warnings?.Add($"{name}: {rel} is outside carts/{name}/"); return null; }
            if (!ImageExt.Contains(Path.GetExtension(p).ToLowerInvariant())) { warnings?.Add($"{name}: {rel} is not an image (png, jpg, gif, webp)"); return null; }
            if (!File.Exists(p)) { warnings?.Add($"{name}: {rel} not found"); return null; }
            if (new FileInfo(p).Length > 300 * 1024) warnings?.Add($"{name}: {rel} is {new FileInfo(p).Length / 1024} KB, keep images under 300 KB");
            return p;
        }
        string? ArtOf(string k) => m.TryGetProperty("art", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Img(v.GetString()) : null;

        var shots = new List<string>();
        if (m.TryGetProperty("screenshots", out var ss) && ss.ValueKind == JsonValueKind.Array)
            foreach (var s in ss.EnumerateArray()) if (s.ValueKind == JsonValueKind.String && Img(s.GetString()) is { } p) shots.Add(p);

        string? manual = null;
        if (Str("manual") is { } mrel)
        {
            var mp = Path.GetFullPath(Path.Combine(cdir, mrel));
            if (!mp.StartsWith(cdir + Path.DirectorySeparatorChar) || !File.Exists(mp)) warnings?.Add($"{name}: manual {mrel} not found");
            else manual = Regex.Replace(File.ReadAllText(mp).Replace("\r\n", "\n"), @"!\[([^\]]*)\]\(([^)\s]+)\)",
                mm => Img(mm.Groups[2].Value) is { } p ? $"![{mm.Groups[1].Value}]({p})" : $"*(missing picture: {(mm.Groups[1].Value.Length > 0 ? mm.Groups[1].Value : mm.Groups[2].Value)})*");
        }

        return new CartInfo(name, src, true, Str("title") ?? name, Str("developer"), Str("publisher"), Str("year"), Str("genre"), Str("players"),
            Str("tagline"), Str("description"), Str("shell"), Str("accent"), Str("label_text"),
            new CartArt(ArtOf("front"), ArtOf("back"), ArtOf("spine"), ArtOf("label"), ArtOf("side")), shots, manual);
    }
}
