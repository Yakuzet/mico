using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Mico.Core;

namespace Mico.App.Shell;

/// <summary>A release in the notes (update-banner.js parseLog).</summary>
public sealed record Release(string Version, string? Date, bool Breaking, string Text);

/// <summary>
/// update-banner.js: compares this engine's version with the published one, the release notes
/// (CHANGELOG.md or sdk/CHANGELOG.md, else the published manifest) and the update itself, which is
/// tools/update.js run with Node.js when Node is installed (the native app has no server).
/// </summary>
public static class Updates
{
    public const string MANIFEST_URL = "https://raw.githubusercontent.com/Yakuzet/mico/main/mico-version.json";
    const string DISMISS_KEY = "mico.update.dismissed", DONE_KEY = "mico.update.done", SEEN_KEY = "mico.update.seen";
    public static string Local => Hw.Version;

    public static int Cmp(string a, string b)
    {
        int[] P(string s) => s.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).Concat([0, 0, 0]).Take(3).ToArray();
        var (x, y) = (P(a), P(b));
        for (var i = 0; i < 3; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
        return 0;
    }

    /// <summary>Update levels: X.0.0 is a major update, X.Y.0 a normal update, X.Y.Z a patch.</summary>
    public static string LevelOf(string v)
    {
        var p = v.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).Concat([0, 0, 0]).ToArray();
        return p[2] != 0 ? "Patch" : p[1] != 0 ? "Normal update" : "Major update";
    }
    /// <summary>The level of going from one version to another: the biggest part that changes.</summary>
    public static string Level(string from, string to)
    {
        int[] P(string s) => s.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).Concat([0, 0, 0]).Take(3).ToArray();
        var (a, b) = (P(from), P(to));
        return a[0] != b[0] ? "Major update" : a[1] != b[1] ? "Normal update" : "Patch";
    }
    /// <summary>A small rounded tag with the level, gold for a major update.</summary>
    public static Border LevelTag(string level) => new()
    {
        Background = (Brush)Application.Current.FindResource(level.StartsWith("Major") ? "Gold" : "Acc"),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = level, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x14, 0x10, 0x1c)) },
    };

    public static List<Release> ParseLog(string log)
    {
        var o = new List<Release>();
        var parts = Regex.Split(log.Replace("\r\n", "\n"), "^## ", RegexOptions.Multiline).Skip(1);
        foreach (var part in parts)
        {
            var m = Regex.Match(part, @"^(\d+\.\d+\.\d+)(?:\s*[-\u2013\u2014]\s*(\d{4}-\d{2}-\d{2}))?[^\n]*\n([\s\S]*)$");
            if (!m.Success) continue;
            var body = Regex.Replace(m.Groups[3].Value, @"^### Migration[^\n]*\n[\s\S]*?(?=^### |(?![\s\S]))", "", RegexOptions.Multiline);
            var breaking = Regex.IsMatch(m.Groups[3].Value, "^### Breaking", RegexOptions.Multiline);
            body = new Regex(@"^### Breaking[^\n]*\n+", RegexOptions.Multiline).Replace(body, "Breaking:\n", 1).Trim();
            o.Add(new Release(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null, breaking, body));
        }
        return o;
    }

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    static Task<List<Release>>? notes;

    public static Task<List<Release>> LoadNotes() => notes ??= Task.Run(async () =>
    {
        foreach (var f in new[] { "CHANGELOG.md", "sdk/CHANGELOG.md" })
        {
            try
            {
                var p = Path.Combine(Paths.Root, f);
                if (File.Exists(p)) { var n = ParseLog(await File.ReadAllTextAsync(p)); if (n.Count > 0) return n; }
            }
            catch { }
        }
        try
        {
            var m = await Manifest();
            if (m is { } j && j.TryGetProperty("notes", out var arr)) return Notes(arr).OrderByDescending(n => n.Version, Comparer<string>.Create(Cmp)).ToList();
        }
        catch { }
        return [];
    });

    static async Task<JsonElement?> Manifest()
    {
        var s = await http.GetStringAsync(MANIFEST_URL + "?t=" + DateTime.UtcNow.Ticks);
        return JsonDocument.Parse(s).RootElement.Clone();
    }

    static IEnumerable<Release> Notes(JsonElement arr)
    {
        foreach (var n in arr.EnumerateArray())
            yield return new Release(n.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "", n.TryGetProperty("date", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null,
                n.TryGetProperty("breaking", out var b) && b.ValueKind == JsonValueKind.True, n.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "");
    }

    public sealed record Info(string Latest, List<Release> Notes, List<(string To, string Text)> Migrations, bool Breaking);

    /// <summary>check(): the published version and the notes since this one; null when GitHub cannot be reached.</summary>
    public static async Task<(string? latest, Info? info)> Check()
    {
        try
        {
            var m = await Manifest();
            if (m is not { } j || !j.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.String) return (null, null);
            var latest = ver.GetString()!;
            if (Cmp(latest, Local) <= 0) return (latest, null);
            var ns = j.TryGetProperty("notes", out var arr) ? Notes(arr).Where(n => Cmp(n.Version, Local) > 0 && Cmp(n.Version, latest) <= 0).OrderByDescending(n => n.Version, Comparer<string>.Create(Cmp)).ToList() : [];
            var migs = new List<(string, string)>();
            if (j.TryGetProperty("migrations", out var ma))
                foreach (var x in ma.EnumerateArray())
                {
                    var to = x.TryGetProperty("to", out var t) ? t.GetString() ?? "" : "";
                    if (Cmp(to, Local) > 0 && Cmp(to, latest) <= 0) migs.Add((to, x.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : ""));
                }
            return (latest, new Info(latest, ns, migs, ns.Any(n => n.Breaking) || migs.Count > 0));
        }
        catch { return (null, null); }
    }

    // ---------- the update: tools/update.js with Node.js ----------
    public static string? NodePath()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try { var p = Path.Combine(dir.Trim(), "node.exe"); if (File.Exists(p)) return p; } catch { }
        }
        var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
        return File.Exists(pf) ? pf : null;
    }
    public static bool CanUpdate => NodePath() != null && File.Exists(Path.Combine(Paths.Root, "tools", "update.js"));

    public static async Task<(bool ok, string log)> Run()
    {
        var node = NodePath();
        if (node == null) return (false, "Node.js was not found.");
        var psi = new ProcessStartInfo(node, "tools/update.js --yes")
        {
            WorkingDirectory = Paths.Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        try
        {
            using var p = Process.Start(psi)!;
            var outT = p.StandardOutput.ReadToEndAsync();
            var errT = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            var log = (await outT + "\n" + await errT).Trim();
            return (p.ExitCode == 0, log);
        }
        catch (Exception e) { return (false, e.Message); }
    }

    public static string? Dismissed { get => Store.Get<string?>(DISMISS_KEY, null); set { if (value == null) Store.Remove(DISMISS_KEY); else Store.Set(DISMISS_KEY, value); } }
    public sealed record Done(string? From, string? To, bool Breaking);
    public static Done? TakeDone()
    {
        Done? d = null;
        try { d = Store.Get<Done?>(DONE_KEY, null); } catch { }
        Store.Remove(DONE_KEY);
        return d;
    }
    public static void SetDone(Done d) => Store.Set(DONE_KEY, d);

    /// <summary>afterUpdate(): the version this app last ran; returns the version to show notes from (or "" for this version's notes), null for none.</summary>
    public static string? AfterUpdate(Done? done)
    {
        var seen = Store.Get<string?>(SEEN_KEY, null);
        var knew = seen != null || Store.Keys.Any(k => k.StartsWith("mico.") && k != SEEN_KEY);
        Store.Set(SEEN_KEY, Local);
        var from = seen ?? done?.From;
        if (from != null ? Cmp(Local, from) > 0 : knew) return from ?? "";
        return null;
    }

    // ---------- notes as WPF text (renderNotes) ----------
    static readonly Brush Fg = Frz("#F6F1FF"), Cyan = Frz("#41A6F6"), Good = Frz("#A7F070"), Bad = Frz("#EF7D57"), Dim = Frz("#B7AED6");
    static Brush Frz(string h) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(h)!; b.Freeze(); return b; }

    public static FrameworkElement RenderNotes(string text)
    {
        var sp = new StackPanel();
        string? para = null;
        List<string>? list = null;
        void Flush()
        {
            if (para != null) { sp.Children.Add(Para(para, new Thickness(0, 6, 0, 6))); para = null; }
            if (list != null)
            {
                var ul = new StackPanel { Margin = new Thickness(20, 4, 0, 8) };
                foreach (var li in list)
                {
                    var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    g.Children.Add(new TextBlock { Text = "•", Foreground = Fg, Margin = new Thickness(-14, 0, 6, 0), FontSize = 13.5 });
                    g.Children.Add(Para(li, new Thickness(0)));
                    ul.Children.Add(g);
                }
                sp.Children.Add(ul);
                list = null;
            }
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) { Flush(); continue; }
            Match m;
            if ((m = Regex.Match(line, @"^#{3,6}\s+(.*)$")).Success)
            {
                Flush();
                var h = Para(m.Groups[1].Value.ToUpperInvariant(), new Thickness(0, 12, 0, 4));
                h.Foreground = Cyan; h.FontSize = 13; h.FontWeight = FontWeights.Bold;
                sp.Children.Add(h);
                continue;
            }
            if (line == "Breaking:") { Flush(); sp.Children.Add(new TextBlock { Text = "Breaking changes", Foreground = Bad, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 6) }); continue; }
            if ((m = Regex.Match(line, @"^\s{0,3}[-*]\s+(.*)$")).Success) { if (para != null) Flush(); (list ??= []).Add(m.Groups[1].Value); continue; }
            if (Regex.IsMatch(line, @"^\s{2,}") && list != null) { list[^1] += " " + line.Trim(); continue; }
            if (list != null) Flush();
            para = para != null ? para + " " + line.Trim() : line.Trim();
        }
        Flush();
        if (sp.Children.Count == 0) sp.Children.Add(Para("No release notes.", new Thickness(0, 6, 0, 6)));
        return sp;
    }

    static TextBlock Para(string s, Thickness margin)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Fg, FontSize = 13.5, LineHeight = 20, Margin = margin };
        foreach (Match m in Regex.Matches(s, @"`([^`]+)`|\*\*([^*]+)\*\*|\*([^*\s][^*]*)\*|[^`*]+|\*"))
        {
            if (m.Groups[1].Success) tb.Inlines.Add(new Run(m.Groups[1].Value) { FontFamily = new FontFamily("Consolas"), FontSize = 12, Foreground = Good, Background = Frz("#40000000") });
            else if (m.Groups[2].Success) tb.Inlines.Add(new Bold(new Run(m.Groups[2].Value)) { Foreground = Brushes.White });
            else if (m.Groups[3].Success) tb.Inlines.Add(new Italic(new Run(m.Groups[3].Value)));
            else tb.Inlines.Add(new Run(m.Value));
        }
        return tb;
    }
}

/// <summary>#micoUpd: the bar at the top of the window ("MICO vX available"), and #micoUpdMore under it.</summary>
public sealed class UpdateBar : StackPanel
{
    static readonly Brush Fg = B("#F6F1FF"), Acc = B("#41A6F6"), Good = B("#A7F070"), Bad = B("#EF7D57"), Dim = B("#B7AED6");
    static Brush B(string h) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(h)!; b.Freeze(); return b; }
    readonly MainWindow win;
    readonly Border barB = new() { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(12, 4, 12, 4) };
    readonly WrapPanel row = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Border moreB = new() { Background = B("#9E120C28"), BorderBrush = B("#1FFFFFFF"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(12, 8, 12, 8), Visibility = Visibility.Collapsed };
    readonly ScrollViewer moreS = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly StackPanel more = new();
    public static UpdateBar? Current { get; private set; }

    public UpdateBar(MainWindow w)
    {
        win = w;
        Current = this;
        Visibility = Visibility.Collapsed;
        barB.Child = row;
        moreS.Content = more;
        moreB.Child = moreS;
        Children.Add(barB);
        Children.Add(moreB);
        TextElement.SetFontSize(this, 12);
        TextElement.SetForeground(this, Fg);
        SizeChanged += (_, _) => moreS.MaxHeight = Math.Max(80, win.ActualHeight * 0.4);
    }

    /// <summary>start(): the "updated" bar after an update, else a check; then the What's new window.</summary>
    public static void AfterStart(MainWindow w)
    {
        if (Environment.GetCommandLineArgs().Contains("--shot")) { Updates.AfterUpdate(null); return; }
        var done = Updates.TakeDone();
        if (done != null) Current?.ShowDone(done); else _ = Current?.CheckAndShow();
        var from = Updates.AfterUpdate(done);
        if (from != null) _ = WhatsNew.Open(w, from == "" ? null : from);
    }

    public async Task<string?> CheckAndShow()
    {
        var (latest, info) = await Updates.Check();
        if (info != null) Show(info);
        return latest;
    }

    void Reset(bool done)
    {
        row.Children.Clear(); more.Children.Clear();
        moreB.Visibility = Visibility.Collapsed;
        barB.Background = done ? B("#1A2E1F") : B("#1D2B53");
        barB.BorderBrush = done ? Good : Acc;
        Visibility = Visibility.Visible;
    }

    static TextBlock T(string s, Brush? fg = null) => new() { Text = s, Foreground = fg ?? Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };

    Button Btn(string s, string? tip = null, bool primary = false)
    {
        var b = new Button { Content = s, ToolTip = tip, Style = (Style)Application.Current.FindResource(primary ? "BtnHot" : "Btn"), Padding = new Thickness(10, 1, 10, 1), FontSize = 12, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        return b;
    }

    void Show(Updates.Info info)
    {
        if (Updates.Dismissed == info.Latest) return;
        Reset(false);
        var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        t.Inlines.Add("MICO "); t.Inlines.Add(new Run("v" + info.Latest) { Foreground = Acc }); t.Inlines.Add($" available (you have v{Updates.Local})");
        row.Children.Add(t);
        row.Children.Add(Updates.LevelTag(Updates.Level(Updates.Local, info.Latest)));
        if (info.Breaking) row.Children.Add(T("breaking changes", Bad));
        var what = new TextBlock { Text = "What's new", Cursor = Cursors.Hand, TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        what.MouseLeftButtonUp += (_, _) => { NotesInto(info); moreB.Visibility = moreB.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; };
        row.Children.Add(what);
        var btn = Btn("Update", "Runs node tools/update.js --yes in the MICO folder", true);
        var msg = T("", Dim);
        btn.Click += async (_, _) => { if (Updates.CanUpdate) await DoUpdate(btn, msg, info); else OneTimeStep(); };
        row.Children.Add(btn);
        row.Children.Add(msg);
        var x = Btn("×", "Hide until the next version");
        x.Click += (_, _) => { Updates.Dismissed = info.Latest; Visibility = Visibility.Collapsed; };
        row.Children.Add(x);
    }

    void NotesInto(Updates.Info info)
    {
        more.Children.Clear();
        foreach (var n in info.Notes)
        {
            more.Children.Add(H4("v" + n.Version + (n.Date != null ? "  " + n.Date : "") + "  ·  " + Updates.LevelOf(n.Version)));
            if (n.Breaking) more.Children.Add(T("Breaking changes: carts may need a fix (Claude does it after the update).", Bad));
            more.Children.Add(Updates.RenderNotes(n.Text));
        }
        foreach (var (to, text) in info.Migrations)
        {
            more.Children.Add(H4("Moving to v" + to));
            more.Children.Add(new TextBlock { Text = text.Trim(), TextWrapping = TextWrapping.Wrap });
        }
        if (more.Children.Count == 0) more.Children.Add(T("No release notes."));
    }

    static TextBlock H4(string s) => new() { Text = s, Foreground = Acc, Margin = new Thickness(0, 6, 0, 2) };

    void OneTimeStep()
    {
        more.Children.Clear();
        more.Children.Add(H4("One-time step"));
        more.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Updating from the app needs Node.js (it runs tools/update.js). Install Node.js and press Update again, or use one of these:" });
        more.Children.Add(Code("• Ask Claude: ", "update MICO"));
        more.Children.Add(Code("• In a terminal in the MICO folder: ", "node tools/update.js --yes"));
        more.Children.Add(new TextBlock { Text = "Your carts are not touched; replaced engine files are backed up in .mico-backup/.", Foreground = Dim });
        moreB.Visibility = Visibility.Visible;
    }

    static TextBlock Code(string a, string code)
    {
        var t = new TextBlock();
        t.Inlines.Add(a);
        t.Inlines.Add(new Run(code) { Foreground = Good, FontFamily = new FontFamily("Consolas") });
        return t;
    }

    async Task DoUpdate(Button btn, TextBlock msg, Updates.Info info)
    {
        btn.IsEnabled = false; btn.Content = "Updating…"; msg.Text = "";
        var (ok, log) = await Updates.Run();
        if (!ok)
        {
            btn.IsEnabled = true; btn.Content = "Retry";
            msg.Text = "Update failed (nothing was changed). Details below.";
            more.Children.Clear();
            more.Children.Add(new TextBlock { Text = log.Length > 0 ? log : "unknown error", TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas") });
            moreB.Visibility = Visibility.Visible;
            return;
        }
        Updates.SetDone(new Updates.Done(Updates.Local, info.Latest, info.Breaking));
        msg.Text = $"Updated to v{info.Latest}. Restart MICO to use it.";
        btn.IsEnabled = true; btn.Content = "Restart";
        btn.Click += (_, _) =>
        {
            // the update changed the app's source: MICO.cmd rebuilds it before starting it again
            var cmd = Path.Combine(Paths.Root, "MICO.cmd");
            try
            {
                // (after a short wait, so this program has closed and its files can be replaced; a build error stays on screen)
                if (File.Exists(cmd)) Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"ping -n 3 127.0.0.1 >nul & \"{cmd}\"\"") { WorkingDirectory = Paths.Root, UseShellExecute = false });
                else if (Environment.ProcessPath is { } p) Process.Start(p);
            }
            catch { }
            Application.Current.Shutdown();
        };
    }

    void ShowDone(Updates.Done d)
    {
        Reset(true);
        var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        t.Inlines.Add("Updated to MICO "); t.Inlines.Add(new Run("v" + Updates.Local) { Foreground = Good }); t.Inlines.Add(d.From != null ? $" (from v{d.From})." : ".");
        row.Children.Add(t);
        row.Children.Add(T(d.Breaking ? "This version has breaking changes: ask Claude to re-check your carts (or run node tools/check.js on each)." : "Your carts were not touched.", Dim));
        var x = Btn("×", "Close");
        x.Click += (_, _) => Visibility = Visibility.Collapsed;
        row.Children.Add(x);
    }
}

/// <summary>#micoNew: "What's new in MICO vX" after an update.</summary>
public static class WhatsNew
{
    public static async Task Open(MainWindow w, string? from)
    {
        var all = await Updates.LoadNotes();
        var list = all.Where(n => Updates.Cmp(n.Version, Updates.Local) <= 0 && (from != null ? Updates.Cmp(n.Version, from) > 0 : n.Version == Updates.Local)).ToList();
        if (list.Count == 0) list = all.Where(n => n.Version == Updates.Local).ToList();
        if (list.Count == 0) return;
        var body = new StackPanel();
        foreach (var n in list)
        {
            if (list.Count > 1) body.Children.Add(new TextBlock { Text = ("v" + n.Version + (n.Date != null ? " · " + n.Date : "") + " · " + Updates.LevelOf(n.Version)).ToUpperInvariant(), Foreground = (Brush)Application.Current.FindResource("Acc"), FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 12, 0, 4) });
            body.Children.Add(Updates.RenderNotes(n.Text));
        }
        var head = new TextBlock { FontSize = 22, FontWeight = FontWeights.Black };
        head.Inlines.Add("What's new in MICO "); head.Inlines.Add(new Run("v" + Updates.Local) { Foreground = (Brush)Application.Current.FindResource("Gold") });
        var sub = new TextBlock { Text = (from != null ? $"{Updates.Level(from, Updates.Local)}: updated from v{from}. " : Updates.LevelOf(Updates.Local) + ". ") + "Your carts were not touched.", Foreground = (Brush)Application.Current.FindResource("Dim"), FontSize = 13, Margin = new Thickness(0, 2, 0, 0) };
        var foot = new DockPanel { Margin = new Thickness(26, 12, 26, 20), LastChildFill = false };
        var ok = new Button { Content = "Got it", Style = (Style)Application.Current.FindResource("BtnHot"), Padding = new Thickness(18, 9, 18, 9) };
        DockPanel.SetDock(ok, Dock.Right);
        foot.Children.Add(new TextBlock { Text = "Every release: Settings › Updates", Foreground = (Brush)Application.Current.FindResource("Dim"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        foot.Children.Add(ok);
        var content = new DockPanel();
        var hp = new StackPanel { Margin = new Thickness(26, 22, 26, 10) };
        hp.Children.Add(head); hp.Children.Add(sub);
        DockPanel.SetDock(hp, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        content.Children.Add(hp); content.Children.Add(foot);
        content.Children.Add(new ScrollViewer { Content = body, Padding = new Thickness(26, 4, 26, 4), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var m = new Modal(w, content, 620);
        ok.Click += (_, _) => m.Close();
        w.OpenModal(m);
    }
}

/// <summary>.modal + .win: a dimmed backdrop and a rounded window with a round × button (click outside or Esc closes).</summary>
public class Modal : Grid, IClosable
{
    readonly MainWindow win;
    readonly Grid inner = new();
    public event Action? Closed;
    /// <summary>The window's content (under the × button).</summary>
    public FrameworkElement Body { set { inner.Children.Clear(); inner.Children.Add(value); } }
    public Modal(MainWindow w, FrameworkElement? content, double width, Thickness? padding = null)
    {
        win = w;
        Background = new SolidColorBrush(Color.FromArgb(153, 8, 4, 20));
        var box = new Border
        {
            Width = width, MaxWidth = double.PositiveInfinity, Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = (Brush)Application.Current.FindResource("ModalWin"), BorderBrush = (Brush)Application.Current.FindResource("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = padding ?? new Thickness(0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 30, Direction = 270, BlurRadius = 80, Opacity = 0.6, Color = Colors.Black },
        };
        var g = new Grid();
        g.Children.Add(inner);
        if (content != null) Body = content;
        var x = new Button { Style = (Style)Application.Current.FindResource("ModalX"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12 - (padding?.Top ?? 0), 12 - (padding?.Right ?? 0), 0), ToolTip = "Close" };
        x.Click += (_, _) => Close();
        g.Children.Add(x);
        box.Child = g;
        Children.Add(box);
        SizeChanged += (_, _) => box.MaxHeight = Math.Max(100, ActualHeight - 40);
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == this) Close(); };
    }
    public virtual void Close() { win.CloseModal(this); Closed?.Invoke(); }
}
