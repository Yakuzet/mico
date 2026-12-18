using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Mico.Core;

namespace Mico.App.Shell;

/// <summary>
/// The all-in-one MICO render (assets/rig.json, written by tools/art/rig.py): the picture and the pixel
/// rectangles of its screen, slot, buttons and LED.
/// </summary>
public sealed class Rig
{
    public double W, H;
    public Rect Screen, Slot;
    public (double X, double Y, double R) Power, Reset, Eject, Led;
    public BitmapSource? Img;

    static Rig? loaded;
    public static Rig? Get() => loaded ??= Load();

    static Rig? Load()
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Paths.Root, "assets", "rig.json")));
            var o = doc.RootElement;
            double N(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) ? v.GetDouble() : 0;
            Rect R(string k) { var e = o.GetProperty(k); return new Rect(N(e, "x"), N(e, "y"), N(e, "w"), N(e, "h")); }
            (double, double, double) C(string k) { var e = o.GetProperty(k); return (N(e, "x"), N(e, "y"), N(e, "r")); }
            var r = new Rig
            {
                W = N(o, "w"), H = N(o, "h"), Screen = R("screen"), Slot = R("slot"),
                Power = C("power"), Reset = C("reset"), Eject = C("eject"), Led = C("led"),
            };
            var img = o.GetProperty("img").GetString() ?? "";
            if (img.IndexOf(',') is var c and > 0)
            {
                using var ms = new MemoryStream(Convert.FromBase64String(img[(c + 1)..]));
                var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var f = dec.Frames[0];
                f.Freeze();
                r.Img = f;
            }
            return r;
        }
        catch { return null; }
    }
}
