using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Mico.Core;

namespace Mico.App.Dev;

/// <summary>
/// The source editor of the Dev tab (#editorWrap: #gutter + #src textarea): line numbers beside a plain
/// monospace text box, Tab inserts a tab, the text is saved in Store "mico.src" on every change.
/// </summary>
public sealed class SourceEditor : Grid
{
    public const double FontPx = 13, LineH = 18.2;        // font:13px/1.4 var(--mono)
    public readonly TextBox Src;
    readonly TextBlock gutterText;
    readonly ScrollViewer gutter;
    int lines = -1;
    readonly System.Windows.Threading.DispatcherTimer save;
    bool dirty, loading;

    /// <summary>Writes the source to Store now if it changed.</summary>
    public void Flush() { save.Stop(); if (dirty) { dirty = false; Store.Set("mico.src", Text); } }

    public SourceEditor()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        gutterText = new TextBlock
        {
            FontFamily = DevTheme.Mono, FontSize = FontPx, Foreground = DevTheme.Hex("#6D6690"), TextAlignment = TextAlignment.Right,
            LineHeight = LineH, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Padding = new Thickness(8, 10, 8, 10), MinWidth = 44,
        };
        gutter = new ScrollViewer
        {
            Content = gutterText, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = new SolidColorBrush(Color.FromArgb(64, 0, 0, 0)), Focusable = false, IsHitTestVisible = false,
        };
        Src = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Background = Brushes.Transparent,
            Foreground = DevTheme.Hex("#EAE6FF"), CaretBrush = DevTheme.Hex("#EAE6FF"), SelectionBrush = DevTheme.Hex("#4D78A0"),
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 10, 10, 10), FontFamily = DevTheme.Mono, FontSize = FontPx,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsUndoEnabled = true, UndoLimit = 500,
        };
        // textarea line height 1.4
        TextBlock.SetLineHeight(Src, LineH);
        TextBlock.SetLineStackingStrategy(Src, LineStackingStrategy.BlockLineHeight);
        SpellCheck.SetIsEnabled(Src, false);
        Grid.SetColumn(Src, 1);
        Children.Add(gutter);
        Children.Add(Src);
        // saved like localStorage 'mico.src' on input; batched a little so a big source is not rewritten on every key
        save = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        save.Tick += (_, _) => Flush();
        Src.TextChanged += (_, _) => { UpdateGutter(); if (!loading) { dirty = true; save.Stop(); save.Start(); } };
        if (Application.Current != null) Application.Current.Exit += (_, _) => Flush();
        Src.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => gutter.ScrollToVerticalOffset(e.VerticalOffset)));
    }

    public string Text
    {
        get => Src.Text.Replace("\r\n", "\n");      // the page's textarea uses \n; Enter in a TextBox writes \r\n
        set { Src.Text = value; UpdateGutter(); }
    }

    /// <summary>Shows a source without counting it as an edit (startup).</summary>
    public void Load(string text)
    {
        loading = true;
        try { Text = text; } finally { loading = false; }
    }

    void UpdateGutter()
    {
        var n = 1;
        foreach (var ch in Src.Text) if (ch == '\n') n++;
        if (n == lines) return;
        lines = n;
        var sb = new StringBuilder(n * 5);
        for (var i = 1; i <= n; i++) { if (i > 1) sb.Append('\n'); sb.Append(i); }
        gutterText.Text = sb.ToString();
    }

    /// <summary>gotoLine(n): select line n and scroll it near the top.</summary>
    public void GotoLine(int n)
    {
        var text = Src.Text;
        var ls = text.Split('\n');
        var pos = 0;
        for (var i = 0; i < n - 1 && i < ls.Length; i++) pos += ls[i].Length + 1;
        pos = Math.Min(pos, text.Length);
        var len = n - 1 < ls.Length ? ls[n - 1].TrimEnd('\r').Length : 0;
        Src.Focus();
        Src.Select(pos, len);
        Src.ScrollToVerticalOffset(Math.Max(0, (n - 5) * LineH));
    }
}
