using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mico.App.Input;

namespace Mico.App.Screen;

/// <summary>
/// The emulator picture (index.html canvas#screen): 192 x 160, nearest-neighbour, focusable.
/// While it has the keyboard focus the bound keys go to the game; P pauses, F toggles fullscreen.
/// Every instance shows the same AppState.Screen, so Home, Dev and fullscreen can each have one.
/// </summary>
public sealed class ScreenView : Image
{
    public ScreenView()
    {
        Source = AppState.Screen;
        Stretch = Stretch.Fill;
        Focusable = true;
        FocusVisualStyle = null;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        SnapsToDevicePixels = true;
        MouseDown += (_, _) => Focus();
        LostKeyboardFocus += (_, _) => AppState.ReleaseKeys();
        Loaded += (_, _) => { AppState.SettingsChanged += SyncCrt; SyncCrt(); CrtStats.FullscreenOnce(this); };
        Unloaded += (_, _) => { AppState.SettingsChanged -= SyncCrt; StopCrt(); };
    }

    // ---------- the simulated tube (Settings › CRT effect) ----------
    // On the GPU (CrtEffect, pixel shader 3.0) where it runs in hardware; otherwise, and for --shot
    // (RenderTargetBitmap renders in software), Crt draws it on the CPU into this view's own bitmap.
    /// <summary>False over the TV art (Home, TV view), which has its own glass; true elsewhere (crt.js uGlass).</summary>
    public bool DrawGlass { get => drawGlass; set { drawGlass = value; dirty = true; } }
    bool drawGlass = true, crtOn, dirty, wasAnim;
    WriteableBitmap? crtBmp;
    int[] crtPx = [];
    int lastVersion = -1;
    CrtEffect? fx;
    int rateCheck;
    static readonly bool shotMode = Environment.GetCommandLineArgs().Contains("--shot");
    static readonly bool forceCpu = Environment.GetEnvironmentVariable("MICO_CRT") == "cpu";

    void SyncCrt()
    {
        if (AppState.S.Crt == crtOn) return;
        crtOn = AppState.S.Crt;
        if (crtOn)
        {
            CompositionTarget.Rendering += OnFrame; dirty = true;
            Crt.ResetRefresh();
            if (!shotMode && !forceCpu && CrtEffect.Available) { fx = new CrtEffect(Crt.Atlas()); Source = AppState.Screen; Effect = fx; }
            else RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        }
        else StopCrt();
    }

    void StopCrt()
    {
        CompositionTarget.Rendering -= OnFrame;
        crtOn = false;
        fx = null; Effect = null;
        Source = AppState.Screen;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    void OnFrame(object? s, EventArgs e)
    {
        if (e is RenderingEventArgs re) Crt.Tick(re.RenderingTime);
        if (!IsVisible || ActualWidth < 2 || ActualHeight < 2) return;
        var t0 = CrtStats.On ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX), h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        if (++rateCheck % 60 == 1) Crt.MonitorHz = DisplayRate.Of(this);   // the window may move to another monitor
        var sub = Crt.Sub;
        if (fx != null)
        {
            if (!CrtEffect.Available) { var g = drawGlass; StopCrt(); SyncCrtCpu(); drawGlass = g; return; }
            var atlas = Crt.Atlas();
            var (sx, sy, gain, deg) = Crt.Uniforms();
            // only what changes reaches the effect, so a still picture costs nothing
            fx.Set(new(w, h, sub, sub > 1 ? Crt.Beam : 0), new(sx, sy, gain, deg), new(deg > 0 ? Crt.Now / 1000 : 0, drawGlass ? 1 : 0, 0, 0));
            CrtStats.Frame(this, t0, w, h, "gpu");
            return;
        }
        var cap = Math.Sqrt(3840.0 * 2400 / Math.Max(1, w * h));
        if (cap < 1) { w = (int)(w * cap); h = (int)(h * cap); }
        if (crtBmp == null || crtBmp.PixelWidth != w || crtBmp.PixelHeight != h)
        {
            crtBmp = new WriteableBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32, null);
            crtPx = new int[w * h];
            dirty = true;
        }
        var anim = Crt.Animating || sub > 1;                         // the rolling beam redraws every refresh
        if (!dirty && lastVersion == AppState.ScreenVersion && !anim && !wasAnim) return;
        wasAnim = anim;
        dirty = false; lastVersion = AppState.ScreenVersion;
        Crt.Render(crtPx, w, h, drawGlass);
        crtBmp.WritePixels(new Int32Rect(0, 0, w, h), crtPx, w * 4, 0);
        if (Source != crtBmp) Source = crtBmp;
        CrtStats.Frame(this, t0, w, h, "cpu");
    }

    // the GPU went away (e.g. a remote desktop session): carry on with the CPU tube
    void SyncCrtCpu()
    {
        crtOn = true; dirty = true;
        CompositionTarget.Rendering += OnFrame;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
    }

    /// <summary>Redraw on the next refresh (power changed, view changed).</summary>
    public void Invalidate() => dirty = true;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var code = Keys.Code(e);
        var bit = Keys.BitOf(code);
        if (bit != 0) { AppState.KeyDown(code); e.Handled = true; return; }
        if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.P) { AppState.TogglePause(); e.Handled = true; }
        else if (e.Key == Key.F) { AppState.ToggleFullscreen(); e.Handled = true; }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        var code = Keys.Code(e);
        if (Keys.BitOf(code) != 0) { AppState.KeyUp(code); e.Handled = true; }
    }
}
