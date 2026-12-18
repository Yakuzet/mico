using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Mico.App.Controls;

/// <summary>
/// Text with CSS letter-spacing (WPF TextBlock has none): every character is drawn on its own,
/// followed by Spacing pixels (also after the last one, as in CSS). Optional upper case.
/// Usable by any view.
/// </summary>
public class SpacedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = Reg(nameof(Text), typeof(string), "");
    public static readonly DependencyProperty SpacingProperty = Reg(nameof(Spacing), typeof(double), 0.0);
    public static readonly DependencyProperty FontSizeProperty = Reg(nameof(FontSize), typeof(double), 11.0);
    public static readonly DependencyProperty FontWeightProperty = Reg(nameof(FontWeight), typeof(FontWeight), FontWeights.Bold);
    public static readonly DependencyProperty FontFamilyProperty = Reg(nameof(FontFamily), typeof(FontFamily), new FontFamily("Trebuchet MS, Segoe UI"));
    public static readonly DependencyProperty ForegroundProperty = Reg(nameof(Foreground), typeof(Brush), Brushes.White);
    public static readonly DependencyProperty UpperProperty = Reg(nameof(Upper), typeof(bool), false);
    public static readonly DependencyProperty ShadowProperty = Reg(nameof(Shadow), typeof(Brush), null);

    static DependencyProperty Reg(string n, Type t, object? d) =>
        DependencyProperty.Register(n, t, typeof(SpacedText), new FrameworkPropertyMetadata(d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public bool Upper { get => (bool)GetValue(UpperProperty); set => SetValue(UpperProperty, value); }
    /// <summary>A 1 px drop shadow under the text (text-shadow:0 1px 0).</summary>
    public Brush? Shadow { get => (Brush?)GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }

    string Shown => Upper ? (Text ?? "").ToUpperInvariant() : Text ?? "";

    FormattedText Fmt(string s, Brush b) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal), FontSize, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override Size MeasureOverride(Size available)
    {
        double w = 0;
        foreach (var ch in Shown) w += Fmt(ch.ToString(), Foreground).WidthIncludingTrailingWhitespace + Spacing;
        return new Size(w, Math.Ceiling(FontSize * 1.2));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double x = 0, y = (ActualHeight - FontSize * 1.2) / 2;
        foreach (var ch in Shown)
        {
            var s = ch.ToString();
            var f = Fmt(s, Foreground);
            var top = y + (FontSize * 1.2 - f.Height) / 2;
            if (Shadow != null) dc.DrawText(Fmt(s, Shadow), new Point(x, top + 1));
            dc.DrawText(f, new Point(x, top));
            x += f.WidthIncludingTrailingWhitespace + Spacing;
        }
    }
}
