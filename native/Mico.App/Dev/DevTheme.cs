using System.Windows;
using System.Windows.Media;

namespace Mico.App.Dev;

/// <summary>The CSS variables of index.html that the Dev tab uses (:root in its &lt;style&gt;).</summary>
public static class DevTheme
{
    static SolidColorBrush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    static SolidColorBrush B(uint rgb) => B(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static readonly FontFamily Mono = new("Consolas, Cascadia Mono, Courier New");
    public static readonly FontFamily Ui = new("Trebuchet MS, Segoe UI");

    public static readonly SolidColorBrush Fg = B(0xF6F1FF);        // --fg
    public static readonly SolidColorBrush Dim = B(0xB7AED6);       // --dim
    public static readonly SolidColorBrush Acc = B(0x41A6F6);       // --acc
    public static readonly SolidColorBrush Bad = B(0xEF7D57);       // --bad
    public static readonly SolidColorBrush Good = B(0xA7F070);      // --good
    public static readonly SolidColorBrush Warn = B(0xFFCD75);      // --warn (#ffcd75)
    public static readonly SolidColorBrush Lime = B(0xA7F070);      // --lime
    public static readonly SolidColorBrush Line = B(31, 255, 255, 255);      // --line rgba(255,255,255,.12)
    public static readonly SolidColorBrush MeterTrack = B(89, 0, 0, 0);      // rgba(0,0,0,.35)
    public static readonly SolidColorBrush KbdBg = B(64, 0, 0, 0);           // rgba(0,0,0,.25)

    /// <summary>A brush from a CSS-like "#rrggbb" or "#aarrggbb".</summary>
    public static SolidColorBrush Hex(string s) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

    public static readonly Thickness Zero = new(0);
}
