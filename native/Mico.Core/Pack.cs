using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Mico.Core;

/// <summary>
/// The .mico file, the one file a game is shared as (README "Sharing a game: the .mico file").
/// A packed .mico is a zip with the cartridge and its box art:
/// <code>
///   game.rom     the cartridge: the game itself, the only part the console runs
///   cart.json    box details, as carts/&lt;name&gt;/cart.json (paths inside the file)
///   art/...      its pictures (png, jpg, gif, webp) and the manual cart.json names
/// </code>
/// The game's size is game.rom alone, shown apart from the box art (the box art is not part of the game).
/// The console's own cartridge size (Hw.ROM_SIZE) applies to game.rom as to any cartridge. A .mico that
/// is not a zip is a bare cartridge (the Dev tab's download, older files), without box art.
/// </summary>
public static class MicoPack
{
    public const string RomEntry = "game.rom";
    /// <summary>Limits for the box art in a .mico, so a file cannot fill the disk.</summary>
    public const int MaxFiles = 64, MaxFileBytes = 1 << 20, MaxArtBytes = 8 << 20;
    static readonly Regex Seg = new(@"^[A-Za-z0-9_][A-Za-z0-9._ -]*$");
    static readonly string[] ArtExt = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".md", ".json"];

    /// <summary>What a .mico holds: the cartridge, and where its box art was unpacked (null: none).</summary>
    public sealed record Contents(byte[] Rom, string? ArtDir, long ArtBytes);

    /// <summary>True when the file is a packed .mico (a zip), false for a bare cartridge.</summary>
    public static bool IsPacked(string file)
    {
        using var f = File.OpenRead(file);
        Span<byte> h = stackalloc byte[4];
        return f.Read(h) == 4 && h[0] == 'P' && h[1] == 'K' && h[2] == 3 && h[3] == 4;
    }

    static string GameTooBig(long n) =>
        $"the game is {n} bytes ({n / 1024.0:0.#} KB): the console's cartridge holds {Hw.ROM_SIZE} bytes";

    /// <summary>
    /// Reads a .mico. A packed one has its box art unpacked into artDir (emptied first). Throws with a
    /// message for the person when the file is not a MICO game or breaks a limit.
    /// </summary>
    public static Contents Read(string file, string artDir)
    {
        if (!IsPacked(file))
        {
            var raw = File.ReadAllBytes(file);
            if (raw.Length == 0) throw new InvalidDataException("the file is empty");
            if (raw.Length > Hw.ROM_SIZE) throw new InvalidDataException(GameTooBig(raw.Length));
            return new Contents(raw, null, 0);
        }
        using var zip = ZipFile.OpenRead(file);
        var romE = zip.GetEntry(RomEntry) ?? throw new InvalidDataException($"no {RomEntry} in it: not a MICO game");
        if (romE.Length > Hw.ROM_SIZE) throw new InvalidDataException(GameTooBig(romE.Length));
        var rom = ReadAll(romE, Hw.ROM_SIZE, () => GameTooBig(romE.Length));
        if (rom.Length == 0) throw new InvalidDataException($"{RomEntry} is empty");

        if (Directory.Exists(artDir)) Directory.Delete(artDir, true);
        Directory.CreateDirectory(artDir);
        var full = Path.GetFullPath(artDir) + Path.DirectorySeparatorChar;
        long total = 0; var count = 0;
        foreach (var e in zip.Entries)
        {
            if (e.FullName == RomEntry || e.FullName.EndsWith('/')) continue;
            var parts = e.FullName.Split('/');
            // only box art: plain names, at most two folders deep, picture / text types; anything else stays in the zip
            if (parts.Length > 3 || !parts.All(Seg.IsMatch) || !ArtExt.Contains(Path.GetExtension(e.FullName).ToLowerInvariant())) continue;
            if (++count > MaxFiles) throw new InvalidDataException($"more than {MaxFiles} box art files");
            if (e.Length > MaxFileBytes) throw new InvalidDataException($"{e.FullName} is {e.Length / 1024} KB: box art files are at most {MaxFileBytes / 1024} KB");
            var data = ReadAll(e, MaxFileBytes, () => $"{e.FullName} is over {MaxFileBytes / 1024} KB");
            total += data.Length;
            if (total > MaxArtBytes) throw new InvalidDataException($"the box art is over {MaxArtBytes >> 20} MB");
            var dest = Path.GetFullPath(Path.Combine(artDir, Path.Combine(parts)));
            if (!dest.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, data);
        }
        return new Contents(rom, File.Exists(Path.Combine(artDir, "cart.json")) ? artDir : null, total);
    }

    // an entry's bytes, refusing more than max whatever the zip claims
    static byte[] ReadAll(ZipArchiveEntry e, int max, Func<string> tooBig)
    {
        using var s = e.Open();
        var ms = new MemoryStream();
        var buf = new byte[16384];
        int n;
        while ((n = s.Read(buf)) > 0)
        {
            ms.Write(buf, 0, n);
            if (ms.Length > max) throw new InvalidDataException(tooBig());
        }
        return ms.ToArray();
    }

    /// <summary>
    /// Writes a packed .mico: the cartridge and, from cartDir (a carts/&lt;name&gt;/ folder with cart.json),
    /// its box art. Returns the box art's size in bytes.
    /// </summary>
    public static long Write(string file, byte[] rom, string? cartDir)
    {
        if (rom.Length > Hw.ROM_SIZE) throw new InvalidDataException(GameTooBig(rom.Length));
        var tmp = file + ".tmp";
        long art = 0;
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            using (var s = zip.CreateEntry(RomEntry, CompressionLevel.Optimal).Open()) s.Write(rom);
            if (cartDir != null && File.Exists(Path.Combine(cartDir, "cart.json")))
            {
                var count = 0;
                // text files: cart.json and the manual it names (not the developer's own notes)
                string? manual = null;
                try
                {
                    using var cj = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(cartDir, "cart.json")));
                    if (cj.RootElement.TryGetProperty("manual", out var mv) && mv.ValueKind == System.Text.Json.JsonValueKind.String) manual = mv.GetString()?.Replace('\\', '/').TrimStart('.', '/');
                }
                catch (System.Text.Json.JsonException e) { throw new InvalidDataException("cart.json: " + e.Message); }
                foreach (var f in Directory.EnumerateFiles(cartDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                {
                    var rel = Path.GetRelativePath(cartDir, f).Replace('\\', '/');
                    var parts = rel.Split('/');
                    if (parts.Length > 3 || !parts.All(Seg.IsMatch) || !ArtExt.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if ((ext == ".json" && rel != "cart.json") || (ext == ".md" && rel != manual)) continue;
                    var len = new FileInfo(f).Length;
                    if (len > MaxFileBytes) throw new InvalidDataException($"{rel} is {len / 1024} KB: box art files are at most {MaxFileBytes / 1024} KB");
                    if (++count > MaxFiles) throw new InvalidDataException($"more than {MaxFiles} box art files");
                    art += len;
                    if (art > MaxArtBytes) throw new InvalidDataException($"the box art is over {MaxArtBytes >> 20} MB");
                    zip.CreateEntryFromFile(f, rel, CompressionLevel.Optimal);
                }
            }
        }
        File.Move(tmp, file, true);
        return art;
    }
}
