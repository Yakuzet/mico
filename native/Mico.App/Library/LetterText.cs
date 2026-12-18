using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Mico.App.Library;

/// <summary>One line of text with CSS letter-spacing (WPF's TextBlock has none). Optional text-shadow.</summary>
public sealed class LetterText : FrameworkElement
{
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(LetterText), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(LetterText), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(LetterText), new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(LetterText), new FrameworkPropertyMetadata(FontWeights.Normal, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public FontStyle FontStyle { get => (FontStyle)GetValue(FontStyleProperty); set => SetValue(FontStyleProperty, value); }
    public static readonly DependencyProperty FontStyleProperty = TextElement.FontStyleProperty.AddOwner(typeof(LetterText), new FrameworkPropertyMetadata(FontStyles.Normal, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(LetterText), new FrameworkPropertyMetadata(CartModel.Ui, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(LetterText), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    /// <summary>text-shadow: offset and colour (no blur).</summary>
    public Brush? Shadow { get; set; }
    public Vector ShadowOffset { get; set; } = new(2, 2);
    public TextAlignment TextAlignment { get; set; } = TextAlignment.Left;
    /// <summary>CSS line-height in pixels (0 = the font's own).</summary>
    public double LineHeight { get; set; }

    FormattedText F(string s, Brush b) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily, FontStyle, FontWeight, FontStretches.Normal), FontSize, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    double TextWidth()
    {
        double w = 0;
        foreach (var ch in Text) w += F(ch.ToString(), Foreground).WidthIncludingTrailingWhitespace + Spacing;
        return Math.Max(0, w);   // CSS letter-spacing also follows the last letter
    }

    double LineH => LineHeight > 0 ? LineHeight : F("Ag", Foreground).Height;

    protected override Size MeasureOverride(Size available) => new(TextWidth(), LineH);

    protected override void OnRender(DrawingContext dc)
    {
        var w = TextWidth();
        var x = TextAlignment == TextAlignment.Center ? (ActualWidth - w) / 2 : TextAlignment == TextAlignment.Right ? ActualWidth - w : 0;
        var fh = F("Ag", Foreground).Height;
        var y = (LineH - fh) / 2;
        foreach (var ch in Text)
        {
            var t = F(ch.ToString(), Foreground);
            if (Shadow != null) dc.DrawText(F(ch.ToString(), Shadow), new Point(x + ShadowOffset.X, y + ShadowOffset.Y));
            dc.DrawText(t, new Point(x, y));
            x += t.WidthIncludingTrailingWhitespace + Spacing;
        }
    }
}
