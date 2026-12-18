using System.Windows;
using System.Windows.Controls;

namespace Mico.App.Library;

/// <summary>
/// #libGrid: grid-template-columns: repeat(auto-fill, minmax(178px, 1fr)); gap: 34px 30px; group headers
/// (.libGroup) span a whole row with margin 6px 0 -14px. Collapsed children take no cell.
/// </summary>
public sealed class LibraryGrid : Panel
{
    public const double MinCol = 178, GapX = 30, GapY = 34;

    public static bool GetIsHeader(DependencyObject o) => (bool)o.GetValue(IsHeaderProperty);
    public static void SetIsHeader(DependencyObject o, bool v) => o.SetValue(IsHeaderProperty, v);
    public static readonly DependencyProperty IsHeaderProperty = DependencyProperty.RegisterAttached("IsHeader", typeof(bool), typeof(LibraryGrid), new PropertyMetadata(false));

    readonly List<Rect> rects = [];

    Size Layout(double width, bool arrange)
    {
        var cols = Math.Max(1, (int)Math.Floor((width + GapX) / (MinCol + GapX)));
        var colW = Math.Max(MinCol, (width - GapX * (cols - 1)) / cols);
        if (cols == 1) colW = Math.Max(MinCol, width);
        double y = 0, rowH = 0;
        var col = 0;
        var first = true;
        rects.Clear();
        void EndRow() { if (col > 0) { y += rowH + GapY; col = 0; rowH = 0; } }
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) { rects.Add(Rect.Empty); continue; }
            if (GetIsHeader(c))
            {
                EndRow();
                c.Measure(new Size(width, double.PositiveInfinity));
                var h = c.DesiredSize.Height;
                rects.Add(new Rect(0, y + 6, width, h));
                y += 6 + h - 14 + GapY;
                first = false;
                continue;
            }
            if (c is BoxTile t) t.SetWidth(colW);
            c.Measure(new Size(colW, double.PositiveInfinity));
            rects.Add(new Rect(col * (colW + GapX), y, colW, c.DesiredSize.Height));
            rowH = Math.Max(rowH, c.DesiredSize.Height);
            col++;
            first = false;
            if (col == cols) EndRow();
        }
        if (col > 0) y += rowH; else if (!first) y -= GapY;
        if (arrange)
            for (var k = 0; k < InternalChildren.Count; k++)
                if (rects[k] != Rect.Empty) InternalChildren[k].Arrange(rects[k]);
                else InternalChildren[k].Arrange(new Rect(0, 0, 0, 0));
        return new Size(width, Math.Max(0, y));
    }

    protected override Size MeasureOverride(Size available)
    {
        var w = double.IsInfinity(available.Width) ? 1200 : available.Width;
        return Layout(w, false);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Layout(final.Width, true);
        return final;
    }
}
