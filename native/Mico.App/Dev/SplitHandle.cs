using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Mico.Core;

namespace Mico.App.Dev;

/// <summary>
/// A drag handle between panes (.vsplit / .hsplit + splitter() in ui.js): it sets the width (Axis X) or
/// height (Axis Y) of Target, which sits to its right / below it; the size is kept in Store "mico.size.&lt;Key&gt;".
/// Double-click puts the default back (the size becomes NaN and the layout decides).
/// </summary>
public sealed class SplitHandle : FrameworkElement
{
    public bool Vertical { get; init; }          // true: a .vsplit (14 px wide, drags along X)
    public required FrameworkElement Target { get; init; }
    public required string Key { get; init; }
    public required Func<double> Min { get; init; }
    public required Func<double> Max { get; init; }
    public Action? After { get; init; }

    bool hot, drag;
    double at, s0;
    static readonly Brush Idle = new SolidColorBrush(Color.FromArgb(41, 255, 255, 255));
    static readonly Brush Cyan = new SolidColorBrush(Color.FromRgb(0x38, 0xE1, 0xFF));

    public SplitHandle()
    {
        Focusable = false;
        Loaded += (_, _) =>
        {
            Width = Vertical ? 14 : double.NaN;
            Height = Vertical ? double.NaN : 12;
            Cursor = Vertical ? Cursors.SizeWE : Cursors.SizeNS;
            ToolTip = "Drag to resize (double-click: default)";
        };
    }

    /// <summary>Puts the saved size on the target (call once after building the layout).</summary>
    public void Restore()
    {
        var v = Store.Get<double?>("mico.size." + Key, null);
        if (v is > 0) SetSize(v.Value);
    }

    void SetSize(double v) { if (Vertical) Target.Width = v; else Target.Height = v; }
    double Pos(MouseEventArgs e) { var p = e.GetPosition(Window.GetWindow(this)); return Vertical ? p.X : p.Y; }

    protected override void OnMouseEnter(MouseEventArgs e) { hot = true; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { hot = false; InvalidateVisual(); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            if (Vertical) Target.Width = double.NaN; else Target.Height = double.NaN;
            Store.Set<double?>("mico.size." + Key, null);
            After?.Invoke();
            return;
        }
        at = Pos(e);
        s0 = Vertical ? Target.ActualWidth : Target.ActualHeight;
        drag = true;
        CaptureMouse();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!drag) return;
        var v = Math.Round(Math.Max(Min(), Math.Min(Max(), s0 - (Pos(e) - at))));
        SetSize(v);
        Store.Set<double?>("mico.size." + Key, v);
        After?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!drag) return;
        drag = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        After?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { drag = false; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // hit area
        var on = hot || drag;
        Rect r = Vertical
            ? (on ? new Rect(6, h * .08, 2, h * .84) : new Rect(6, h * .42, 2, h * .16))
            : (on ? new Rect(w * .08, 5, w * .84, 2) : new Rect(w * .42, 5, w * .16, 2));
        if (r.Width <= 0 || r.Height <= 0) return;
        if (on)
        {
            var glow = new SolidColorBrush(Color.FromArgb(70, 0x38, 0xE1, 0xFF));
            var g = r; g.Inflate(3, 3);
            dc.DrawRoundedRectangle(glow, null, g, 4, 4);
        }
        dc.DrawRoundedRectangle(on ? Cyan : Idle, null, r, 1, 1);
    }
}
