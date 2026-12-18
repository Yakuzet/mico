using Mico.Core;

namespace Mico.App.Screen;

/// <summary>
/// The tube's detailed settings (Settings › Screen › CRT), saved as "mico.crt". Each amount is a factor of the crt.js
/// look (1 = as crt.js draws it), so the defaults are the browser's tube, except Fit, which keeps the whole picture
/// inside the curved glass (crt.js lets the corners of the top and bottom lines touch the glass edge).
/// </summary>
public sealed class CrtSettingsData
{
    public double Curvature { get; set; } = 1;     // the curved face: 0 flat .. 2
    public bool Fit { get; set; } = true;          // the whole picture inside the glass, with a thin dark border
    public double Scanlines { get; set; } = 1;     // dark gaps between the beam's lines: 0 none .. 1
    public double Mask { get; set; } = 1;          // phosphor slot mask: 0 none .. 2
    public double Glow { get; set; } = 1;          // halation in the glass: 0 .. 2
    public double Bleed { get; set; } = 1;         // composite colour bleed: 0 sharp colour .. 2
    public double Vignette { get; set; } = 1;      // darker corners: 0 .. 2
    public double Brightness { get; set; } = 1;    // 0.5 .. 1.5
    public bool Beam { get; set; } = true;         // the rolling beam on 120 Hz+ displays
    public bool PowerAnim { get; set; } = true;    // the raster opening / collapsing when switched on / off
}

public static class CrtSettings
{
    const string Key = "mico.crt";
    static CrtSettingsData s = Load();
    /// <summary>The settings now; changes go through Set.</summary>
    public static CrtSettingsData S => s;
    /// <summary>Counts changes, so the tube's caches know when to rebuild.</summary>
    public static int Version { get; private set; }
    public static event Action? Changed;

    static CrtSettings()
    {
        // Settings › Reset all settings removes the key; any settings change re-reads it
        AppState.SettingsChanged += () => { var n = Load(); if (!Same(n, s)) { s = n; Bump(); } };
    }

    static CrtSettingsData Load() => Store.Get<CrtSettingsData?>(Key, null) ?? new();
    static bool Same(CrtSettingsData a, CrtSettingsData b) => System.Text.Json.JsonSerializer.Serialize(a) == System.Text.Json.JsonSerializer.Serialize(b);
    static void Bump() { Version++; Changed?.Invoke(); }

    /// <summary>Changes a setting and saves it.</summary>
    public static void Set(Action<CrtSettingsData> change) { change(s); Store.Set(Key, s); Bump(); }

    /// <summary>Back to the browser's tube.</summary>
    public static void Reset() { s = new(); Store.Remove(Key); Bump(); }
}
