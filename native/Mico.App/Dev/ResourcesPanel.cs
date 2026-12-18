using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Mico.App.Dev;

/// <summary>
/// The RESOURCES meters of the Dev tab (#resWrap in index.html: CART (ROM), CPU and the RES list).
/// Self-contained: put one anywhere (Dev tab info panel; Home > Performance > Details may host another one).
/// It redraws from AppState.DevHud while it is visible, like hud() in index.html.
/// </summary>
public sealed class ResourcesPanel : StackPanel
{
    // [id, label, tooltip, kind]: kind "feat" = how much of a hardware feature the cart uses (blue, more is better);
    // the others are limits (green, yellow at 70%, red at 90%). "#" = group heading.
    static readonly string[][] RES =
    [
        ["#", "MEMORY"],
        ["ram", "RAM (written)", "RAM bytes written at least once, excluding the stack"],
        ["stack", "STACK (deepest)", "deepest point the stack has reached"],
        ["#", "SPRITES"],
        ["spr", "SPRITES", "enabled sprites (S_ON) out of 32, peak since power-on"],
        ["line", "UNITS / LINE", "sprite units on the busiest line: 8x8 = 1, 16x16 = 2, at most 8 per line; rows past the limit are dropped (red while it happens; the count of frames with drops stays shown)"],
        ["sfx", "FLIP / BEHIND", "drawn sprites using hardware flip (S_FLIPX / S_FLIPY) and sprites behind the background (S_BEHIND)", "feat"],
        ["#", "BACKGROUND"],
        ["tile", "TILES", "distinct tiles in the visible cells of the scrolling region, out of 256 per bank (HUD bank counted separately)"],
        ["mir", "MIRRORED CELLS", "visible cells drawn mirrored by the name table: H, V and both", "feat"],
        ["attr", "ATTRIBUTES", "visible cells using tile pages 1-3 and the extra palettes BPAL1-3", "feat"],
        ["rows", "NT ROWS", "rows shown this frame (peak) and rows holding any non-zero byte, out of 24", "feat"],
        ["#", "COLOUR"],
        ["col", "COLOURS", "distinct colours in the picture, out of 64"],
        ["ras", "RASTER", "lines that change a palette slot"],
        ["#", "SOUND"],
        ["snd", "SOUND CH.", "channels playing"],
    ];

    sealed record Meter(TextBlock Text, MeterBar Bar, bool Feat);
    readonly Dictionary<string, Meter> meters = [];
    readonly TextBlock romText, cpuText;
    readonly MeterBar romBar = new(), cpuBar = new();
    int colorCount, lastColorFrame = -1;

    public ResourcesPanel()
    {
        AppState.DevInit();   // guarded: the panel works even if the Dev tab was never opened
        TextElement_SetFont(this);
        // gap:10px between ROM, CPU and the list
        Children.Add(Block("CART (ROM)", null, out romText, romBar, null, 0));
        Children.Add(Block("CPU", "includes the 2-second peak", out cpuText, cpuBar, null, 10));
        var res = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var first = true;
        foreach (var r in RES)
        {
            if (r[0] == "#")
            {
                // #res h3: 10px dim, letter-spacing 2px, a line above; margin 4px 0 -3px (+ the 7px gap)
                var h3 = new Border
                {
                    BorderBrush = DevTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 0),
                    Margin = new Thickness(0, first ? 4 : 11, 0, -3),
                    Child = new Mico.App.Controls.SpacedText { Text = r[1], FontSize = 10, Spacing = 2, FontWeight = FontWeights.Normal, FontFamily = DevTheme.Mono, Foreground = DevTheme.Dim, Height = 14, SnapsToDevicePixels = true },
                };
                res.Children.Add(h3);
                first = false;
                continue;
            }
            var bar = new MeterBar();
            res.Children.Add(Block(r[1], r[2], out var text, bar, r, 7));
            meters[r[0]] = new Meter(text, bar, r.Length > 3 && r[3] == "feat");
        }
        Children.Add(res);
        SetRom(AppState.DevRomSize);
        cpuText.Text = $"0 / {DevHw.CYCLES_PER_FRAME} cycles";
        AppState.DevHud += Refresh;
        AppState.DevRomChanged += () => SetRom(AppState.DevRomSize);
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };
    }

    static void TextElement_SetFont(FrameworkElement e)
    {
        TextElement.SetFontFamily(e, DevTheme.Mono);
        TextElement.SetFontSize(e, 12);
        TextElement.SetForeground(e, DevTheme.Fg);
    }

    // <div><div class="row"><span>LABEL</span><b>value</b></div><div class="meter">..</div></div>
    static FrameworkElement Block(string label, string? tip, out TextBlock value, MeterBar bar, string[]? res, double top)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock { Text = label, Foreground = DevTheme.Dim, LineHeight = 16.8, Margin = new Thickness(0, 0, 10, 0) };
        value = new TextBlock { Text = res != null ? "–" : "", TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, LineHeight = 16.8 };
        Grid.SetColumn(value, 1);
        row.Children.Add(l);
        row.Children.Add(value);
        var sp = new StackPanel { Margin = new Thickness(0, top, 0, 0) };
        sp.Children.Add(row);
        sp.Children.Add(bar);
        if (tip != null) sp.ToolTip = tip;
        return sp;
    }

    /// <summary>setRomMeter(size) in index.html.</summary>
    void SetRom(int size)
    {
        romText.Text = $"{size} / {DevHw.ROM_SIZE} B";
        var p = Math.Min(1.0, size / (double)DevHw.ROM_SIZE);
        romBar.Set(p, p > 0.9 ? DevTheme.Bad : DevTheme.Good);
    }

    void SetMeter(string id, double used, double max, string text, bool alarm = false)
    {
        var m = meters[id];
        var p = Math.Min(1, max != 0 ? used / max : 0);
        m.Text.Text = text;
        m.Bar.Set(p, m.Feat ? DevTheme.Acc : alarm || p > 0.9 ? DevTheme.Bad : p > 0.7 ? DevTheme.Warn : DevTheme.Good);
    }

    /// <summary>The drawing half of hud() in index.html (only while shown).</summary>
    void Refresh()
    {
        if (!IsVisible) return;
        var m = AppState.DevLast;
        if (m == null) return;
        const int CPF = DevHw.CYCLES_PER_FRAME;
        int c = m.LastCycles, peak = AppState.DevCpuPeak;
        int Pct(int v) => (int)Math.Round(v / (double)CPF * 100, MidpointRounding.AwayFromZero);
        cpuText.Text = m.Overrun ? $"{CPF} / {CPF} — SLOWDOWN!" : $"{Pct(c)}% · peak {Pct(peak)}%";
        var st = m.Stats;
        SetMeter("ram", st.RamUsed, DevHw.RAM_END, $"{st.RamUsed} / {DevHw.RAM_END} B");
        SetMeter("stack", st.Stack, 256, $"{st.Stack} / 256 B");
        SetMeter("spr", st.Sprites, DevHw.SPR_COUNT, $"{st.Sprites} / {DevHw.SPR_COUNT} · peak {st.PeakSprites}" + (st.Sprites16 != 0 ? $" · 16×16: {st.Sprites16}" : ""));
        SetMeter("line", st.LineUnits, DevHw.LINE_UNITS, $"{st.LineUnits} / {DevHw.LINE_UNITS} · peak {st.PeakLineUnits}" +
            (st.OverflowLines != 0 ? $" · {st.OverflowLines} lines DROP" : st.OverflowFrames != 0 ? $" · drops: {st.OverflowFrames} fr." : ""), st.OverflowLines > 0);
        SetMeter("sfx", st.SpritesFx, Math.Max(1, st.Sprites), $"flip {st.SpritesFlipped} · behind {st.SpritesBehind}");
        SetMeter("tile", st.TilesMain, 256, $"{st.TilesMain} / 256 · peak {st.PeakTiles}" + (st.TilesHud != 0 && st.Tiles != st.TilesMain ? $" · HUD {st.TilesHud}" : ""));
        SetMeter("mir", st.FlipH + st.FlipV + st.FlipHV, Math.Max(1, st.Cells), $"H {st.FlipH} · V {st.FlipV} · both {st.FlipHV}");
        SetMeter("attr", st.AttrCells, Math.Max(1, st.Cells), $"page 1-3: {st.PageCells} · pal: {st.PalCells} ({st.Palettes}/3)");
        SetMeter("rows", Math.Max(st.PeakRows, st.RowsUsed), DevHw.NT_ROWS, $"{st.Rows} shown · peak {st.PeakRows} · used {st.RowsUsed}/{DevHw.NT_ROWS}");
        if (m.Booting) AppState.DevColorPeak = 0;
        else if (m.Frame % 10 == 0 && m.Frame != lastColorFrame)
        {
            lastColorFrame = m.Frame;
            colorCount = new HashSet<uint>(m.Screen).Count;
            AppState.DevColorPeak = Math.Max(AppState.DevColorPeak, colorCount);
        }
        SetMeter("col", colorCount, 64, $"{colorCount} / 64 · peak {AppState.DevColorPeak}");
        SetMeter("ras", st.Raster, DevHw.H, $"{st.Raster} / {DevHw.H} lines");
        SetMeter("snd", st.Sound, DevHw.SND_COUNT, $"{st.Sound} / {DevHw.SND_COUNT}");
        cpuBar.Set(c / (double)CPF, m.Overrun || c > CPF * 0.8 ? DevTheme.Bad : DevTheme.Good);
    }
}
