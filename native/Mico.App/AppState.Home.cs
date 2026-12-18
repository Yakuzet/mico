using System.Globalization;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.App.Audio;
using Mico.App.Input;
using Mico.App.Library;
using Mico.Core;

namespace Mico.App;

/// <summary>Settings saved in Store "mico.settings" (ui.js S / DEF), same JSON shape as the page's localStorage.</summary>
public sealed class UiSettings
{
    [JsonPropertyName("bg")] public string[] Bg { get; set; } = ["#3b1c71", "#d9577a", "#ffb36b"];
    [JsonPropertyName("pattern")] public string Pattern { get; set; } = "dots";
    [JsonPropertyName("crt")] public bool Crt { get; set; }
    [JsonPropertyName("vol")] public double Vol { get; set; } = 0.8;
    [JsonPropertyName("sfx")] public bool Sfx { get; set; } = true;
}

/// <summary>
/// The emulation loop (index.html: machine, loop(), draw(), audio, input, startRom/screenMsg) and the
/// Home-side hooks other views use. Everything here runs on the UI thread except the sound callback.
/// </summary>
public static partial class AppState
{
    public const int W = Hw.W, H = Hw.H;
    const double STEP = 1000.0 / Hw.FPS;

    /// <summary>The one machine (index.html machine).</summary>
    public static Machine Machine { get; } = new();
    /// <summary>The picture: 192 x 160, redrawn after each frame batch (or by ScreenMsg).</summary>
    public static WriteableBitmap Screen { get; } = new(W, H, 96, 96, PixelFormats.Bgra32, null);

    /// <summary>A cartridge is loaded and the loop may run it (index.html loaded).</summary>
    public static bool Loaded { get; private set; }
    static bool running;
    /// <summary>The loop runs frames; false = paused, sound silenced.</summary>
    public static bool Running
    {
        get => running;
        set
        {
            var v = value && Loaded;
            if (v == running) return;
            running = v;
            if (!v) synth.Silence();
            RunningChanged?.Invoke();
        }
    }
    public static event Action? RunningChanged;
    /// <summary>After each loop tick that ran at least one frame (where index.html calls hud()).</summary>
    public static event Action? FramesRan;
    /// <summary>After a start of the cartridge (startRom): power, reset, a new cartridge.</summary>
    public static event Action? Started;
    public static void TogglePause() { if (Loaded) Running = !Running; }

    /// <summary>Frames actually run during the last second (the Performance panel's FPS).</summary>
    public static int Fps { get; private set; }

    // ---------- settings ----------
    public static UiSettings S { get; private set; } = LoadSettings();
    public static event Action? SettingsChanged;
    static UiSettings LoadSettings()
    {
        try { return Store.Get<UiSettings?>("mico.settings", null) ?? new(); } catch { return new(); }
    }
    public static void SaveSettings(bool store = true)
    {
        if (store) Store.Set("mico.settings", S);
        synth.Volume = S.Vol;
        SettingsChanged?.Invoke();
    }
    public static void ResetSettings()
    {
        S = new();
        foreach (var k in Store.Keys.Where(k => k.StartsWith("mico.size.") || k is "mico.scale" or "mico.view" or "mico.homeZoom" or "mico.rackMin" or "mico.perfMin" or "mico.shelfOff" or "mico.perfDetail" or "mico.crt").ToList()) Store.Remove(k);
        Keys.ResetDefaults();
        SaveSettings();
        ScaleChanged?.Invoke();
    }

    /// <summary>Screen scale (Store mico.scale): auto, fit, 1..4.</summary>
    public static string ScaleMode
    {
        get => Store.Get("mico.scale", "auto");
        set { Store.Set("mico.scale", value); ScaleChanged?.Invoke(); }
    }
    public static event Action? ScaleChanged;

    // ---------- the Home side (the shell fills these in) ----------
    /// <summary>A window-wide layer above the pages for flying cartridges (MainWindow sets it).</summary>
    public static Canvas? FxLayer { get; set; }
    /// <summary>The cartridge in the slot, as the Library describes it (art, colours), or null.</summary>
    public static GameInfo? SlotInfo => Cart == null ? null : Cart.Dev ? Games.DevInfo(Cart.Rom)
        : Cart.File ? Games.MakeInfo(Cart.Name, Cart.Title, Cart.Rom, file: true) : Games.Info(Cart.Name);
    /// <summary>Fullscreen of the picture (index.html toggleFullscreen); MainWindow sets it.</summary>
    public static Action? FullscreenHook;
    public static void ToggleFullscreen() => FullscreenHook?.Invoke();
    /// <summary>Gives the keyboard to the picture of the view on screen (canvas.focus()); HomeView sets it.</summary>
    public static Action? FocusScreenHook;
    /// <summary>Animated insert of a dev build / opened file when Home is on screen (ui.js wraps APP.insertDev / insertFile).</summary>
    public static Func<SlotCart, Task>? InsertAnimated;

    // ---------- sound ----------
    static readonly Synth synth = new(48000) { Volume = S.Vol };
    static WaveOut? wave;
    static void AudioStart()
    {
        if (wave != null) return;
        try
        {
            wave = new WaveOut(synth.SampleRate, buf => synth.Render(buf.AsSpan()));
            if (!wave.Ok) { wave.Dispose(); wave = null; }
        }
        catch { wave = null; }
    }
    public static void AudioStop() { wave?.Dispose(); wave = null; }

    // ---------- input ----------
    static int held, latched;
    static bool padStart;
    public static void KeyDown(string code) { var b = Keys.BitOf(code); held |= b; latched |= b; }
    public static void KeyUp(string code) { held &= ~Keys.BitOf(code); }
    public static void ReleaseKeys() { held = 0; latched = 0; }

    // ---------- loop ----------
    static bool started;
    static double acc;
    static TimeSpan prev;
    static int fpsCount;
    static DateTime fpsT = DateTime.UtcNow;

    /// <summary>Starts the loop once (MainWindow calls it). The console is on at startup, like the page.</summary>
    public static void HomeInit()
    {
        if (started) return;
        started = true;
        Sfx.Enabled = () => S.Sfx;
        Sfx.Volume = () => 1;
        ScreenMsg("", Colors.Black);
        CompositionTarget.Rendering += Tick;
        Application.Current.Exit += (_, _) => AudioStop();
        Power(true);
    }

    static void Tick(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == prev) return;
        var dt = prev == default ? 0 : (now - prev).TotalMilliseconds;
        prev = now;
        acc += Math.Min(250, dt);
        var pad = Pad.Bits(out var start);
        if (start && !padStart) TogglePause();
        padStart = start;
        if (running && Loaded)
        {
            var n = 0;
            while (acc >= STEP && n < 4)
            {
                Machine.Buttons = held | latched | pad;
                latched = 0;
                Machine.RunFrame(); acc -= STEP; n++;
            }
            if (n > 0)
            {
                fpsCount += n;
                Draw();
                synth.Update(Machine);
                FramesRan?.Invoke();
                if (Machine.Error != null && running) Running = false;
            }
        }
        else acc = 0;
        if ((DateTime.UtcNow - fpsT).TotalSeconds >= 1) { Fps = fpsCount; fpsCount = 0; fpsT = DateTime.UtcNow; }
    }

    static void Draw() { Screen.WritePixels(new Int32Rect(0, 0, W, H), Machine.Screen, W * 4, 0); Shown(Machine.Screen); }

    /// <summary>The picture on the screen now (0xAARRGGBB, 192 x 160) and a counter that changes with it (the CRT redraws then).</summary>
    public static uint[] ScreenPixels { get; } = new uint[W * H];
    public static int ScreenVersion { get; private set; }
    static void Shown(uint[] px) { Array.Copy(px, ScreenPixels, ScreenPixels.Length); ScreenVersion++; }

    /// <summary>screenMsg(): the picture without a cartridge (black when off, a message when on and empty).</summary>
    public static void ScreenMsg(string text, Color bg)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, W, H));
            if (text.Length > 0)
            {
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Courier New"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 9,
                    new SolidColorBrush(Color.FromRgb(0xcf, 0xd6, 0xff)), 1.0);
                dc.DrawText(ft, new Point(W / 2.0 - ft.Width / 2, H / 2.0 + 3 - ft.Baseline));
            }
        }
        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var px = new uint[W * H];
        rtb.CopyPixels(px, W * 4, 0);
        Screen.WritePixels(new Int32Rect(0, 0, W, H), px, W * 4, 0);
        Shown(px);
    }

    static readonly Color NoCartBg = Color.FromRgb(0x1d, 0x2b, 0x53);

    static void StartRom(byte[] rom, bool dev)
    {
        Machine.Load(rom);
        Machine.StartBoot(dev);
        Loaded = true;
        running = true;
        AudioStart();
        RunningChanged?.Invoke();
        Started?.Invoke();
    }

    static partial void OnCartChanged()
    {
        var c = Cart;
        if (c != null && Powered) StartRom(c.Rom, c.Dev);
        if (c == null)
        {
            running = false; Loaded = false; synth.Silence();
            Machine.Load([]);
            if (Powered) ScreenMsg("INSERT CARTRIDGE", NoCartBg);
            RunningChanged?.Invoke();
        }
    }

    static partial void OnPowerChanged()
    {
        if (Powered)
        {
            AudioStart();
            if (Cart != null) StartRom(Cart.Rom, Cart.Dev); else ScreenMsg("INSERT CARTRIDGE", NoCartBg);
        }
        else
        {
            running = false; Loaded = false; synth.Silence();
            ScreenMsg("", Colors.Black);
            RunningChanged?.Invoke();
        }
    }

    static partial void OnReset() { if (Cart != null) StartRom(Cart.Rom, Cart.Dev); }

    /// <summary>The window title (ui.js: "&lt;title&gt; — MICO" while a cartridge is in).</summary>
    public static string WindowTitle => Cart != null ? $"{Cart.Title} — MICO" : "MICO: Mini Entertainment Computer";
}
