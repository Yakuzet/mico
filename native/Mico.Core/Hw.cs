namespace Mico.Core;

/// <summary>MICO hardware constants and the 64-colour palette (= window.MICOHW in mico.js).</summary>
public static class Hw
{
    /// <summary>Engine version, read from mico.js so it is never bumped here (the updater compares it).</summary>
    public static string Version => version ??= ReadVersion();
    static string? version;

    public const int MEM_SIZE = 0x4000, ADDR_MASK = 0x3FFF, RAM_END = 0x0600, IO = 0x0800, RASTER = 0x0900;
    public const int NT = 0x1000, NT_COLS = 32, NT_ROWS = 24, ATTR = 0x1300, SCREEN_END = 0x1600;
    public const int ROM = 0x2000, ROM_SIZE = 0x2000;
    public const int W = 192, H = 160, NT_W = 256, NT_H = NT_ROWS * 8;
    public const int FPS = 30, CYCLES_PER_FRAME = 12288;

    public const int R_BTN = 0x00, R_FRAME = 0x01, R_RND = 0x02, R_PAL = 0x04;
    public const int R_SCX = 0x08, R_SCY = 0x09, R_SPLIT = 0x0A, R_CTRL = 0x0B, R_SPAL = 0x0C;
    public const int R_CHR = 0x12, R_CHRHUD = 0x13, R_BPAL = 0x14, R_STAT = 0x1D;
    public const int R_SPR = 0x20, SPR_STRIDE = 5, SPR_COUNT = 32;
    public const int R_SND = 0xC0, SND_STRIDE = 4, SND_COUNT = 3;
    public const int CTRL_MASKL = 0x01;
    public const int SA_ON = 0x80, SA_FLIPX = 0x40, SA_FLIPY = 0x20, SA_16 = 0x10, SA_BEHIND = 0x02, SA_PAL1 = 0x01;
    public const int STAT_OVERFLOW = 0x01, STAT_HIT0 = 0x02, LINE_UNITS = 8;

    public static readonly string[] HUE_NAMES = ["red", "orange", "amber", "yellow", "lime", "green", "sea", "cyan", "sky", "blue", "purple", "pink"];

    /// <summary>64 colours as (r, g, b): 4 greys, then 12 hues x 5 brightness levels (index 4 + hue*5 + level).</summary>
    public static readonly (byte R, byte G, byte B)[] PALETTE_RGB = BuildPalette();

    /// <summary>The palette as 0xAARRGGBB (WPF Bgra32 pixel order in memory).</summary>
    public static readonly uint[] PALETTE_ARGB = PALETTE_RGB.Select(c => 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B).ToArray();

    static (byte, byte, byte)[] BuildPalette()
    {
        int[] hues = [0, 20, 38, 54, 85, 130, 165, 190, 208, 228, 262, 310];
        double[] light = [0.17, 0.31, 0.47, 0.63, 0.80], sat = [0.50, 0.60, 0.72, 0.80, 0.85];
        var list = new List<(byte, byte, byte)> { (12, 10, 20), (60, 58, 76), (138, 136, 152), (244, 242, 234) };
        foreach (var h in hues)
            for (var l = 0; l < 5; l++)
            {
                // hue shift: darks drift slightly toward blue, lights toward yellow (more natural ramps)
                var shift = h < 200 ? (2 - l) * -4 : (l - 2) * -4;
                list.Add(Hsl((h + shift + 360) % 360, sat[l], light[l]));
            }
        return list.ToArray();
    }

    static (byte, byte, byte) Hsl(double h, double s, double l)
    {
        double K(double n) => (n + h / 30) % 12;
        var a = s * Math.Min(l, 1 - l);
        double F(double n) => l - a * Math.Max(-1, Math.Min(Math.Min(K(n) - 3, 9 - K(n)), 1));
        static byte R(double v) => (byte)JsRound(v * 255);
        return (R(F(0)), R(F(8)), R(F(4)));
    }

    /// <summary>JavaScript Math.round (halves go up, also for negatives).</summary>
    public static double JsRound(double v) => Math.Floor(v + 0.5);

    static string ReadVersion()
    {
        try
        {
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(Paths.Root, "mico.js")), @"\bVERSION\s*=\s*['""](\d+\.\d+\.\d+)['""]");
            if (m.Success) return m.Groups[1].Value;
        }
        catch { }
        return "0.0.0";
    }
}
