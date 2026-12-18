using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Mico.App.Library;

/// <summary>
/// index.html .modal windows over the whole app (box viewer, manual, zoomed screenshot): a dimmed, blurred
/// backdrop; a click on the backdrop or Esc closes the top one. The layers go into MainWindow's "ModalHost"
/// grid (with the shell's Settings / What's new), so Esc (IClosable) and --shot see them; the page under
/// them ("Shell" and the flying cartridges in "Fx") is blurred like backdrop-filter: blur(6px).
/// </summary>
public static class ModalHost
{
    sealed class Layer(Action<Layer> close) : Grid, IClosable
    {
        public Action? OnClose;
        public void Close() => close(this);
    }

    static readonly List<Layer> stack = [];

    static Grid Host(out UIElement[] page)
    {
        var w = Application.Current.MainWindow!;
        if (w.FindName("ModalHost") is Grid g)
        {
            page = new[] { w.FindName("Shell"), w.FindName("Fx") }.OfType<UIElement>().ToArray();
            return g;
        }
        // no shell host: wrap the window's content once
        if (w.Content is Grid h && h.Name == "LibModalHost") { page = [h.Children[0]]; return h; }
        var old = (UIElement)w.Content;
        w.Content = null;
        var host = new Grid { Name = "LibModalHost" };
        host.Children.Add(old);
        w.Content = host;
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && stack.Count > 0) { e.Handled = true; Close(stack[^1]); }
        };
        page = [old];
        return host;
    }

    static BlurEffect Blur() => new() { Radius = 12, KernelType = KernelType.Gaussian };

    /// <summary>Shows content centred over a backdrop (default rgba(8,4,20,.6), with the page blurred).</summary>
    public static Grid Show(FrameworkElement content, Action? onClose = null, Brush? backdrop = null, bool blur = true, double padding = 20)
    {
        var h = Host(out var page);
        var layer = new Layer(l => Close(l)) { Background = backdrop ?? new SolidColorBrush(Color.FromArgb(153, 8, 4, 20)), OnClose = onClose };
        var inner = new Grid { Margin = new Thickness(padding) };
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        inner.Children.Add(content);
        layer.Children.Add(inner);
        layer.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == layer || e.OriginalSource == inner) { e.Handled = true; Close(layer); } };
        if (blur)
        {
            foreach (var p in page) p.Effect = Blur();
            foreach (var x in stack) x.Effect = Blur();
        }
        h.Children.Add(layer);
        stack.Add(layer);
        layer.Opacity = 0;
        layer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(250)));
        return layer;
    }

    public static bool IsOpen(Grid? layer) => layer is Layer l && stack.Contains(l);

    public static void Close(Grid? layer)
    {
        if (layer is not Layer l || !stack.Remove(l)) return;
        (l.Parent as Panel)?.Children.Remove(l);
        Host(out var page);
        if (stack.Count == 0) foreach (var p in page) p.Effect = null;
        else stack[^1].Effect = null;
        l.OnClose?.Invoke();
    }

    /// <summary>Whether this layer is the top one (it gets the keyboard).</summary>
    public static bool IsTop(Grid? layer)
    {
        if (layer == null || stack.Count == 0 || stack[^1] != layer) return false;
        return layer.Parent is not Panel p || p.Children[^1] == layer;
    }
}
