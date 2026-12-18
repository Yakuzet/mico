using System.Windows;
using System.Windows.Media;

namespace Mico.App.Dev;

/// <summary>.meter in index.html: an 8 px rounded track with a coloured fill (0..1).</summary>
public sealed class MeterBar : FrameworkElement
{
    double value;
    Brush fill = DevTheme.Good;

    public MeterBar() { Height = 8; SnapsToDevicePixels = true; }

    public void Set(double p, Brush color)
    {
        p = double.IsFinite(p) ? Math.Clamp(p, 0, 1) : 0;
        if (p == value && ReferenceEquals(color, fill)) return;
        value = p; fill = color;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRoundedRectangle(DevTheme.MeterTrack, null, new Rect(0, 0, w, h), 4, 4);
        var fw = w * value;
        if (fw <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 4, 4));
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, fw, h), Math.Min(4, fw / 2), 4);
        dc.Pop();
    }
}
