using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Mico.Core;

namespace Mico.App.Audio;

/// <summary>
/// Console sounds (ui.js SFX): the CC0 recordings in assets/sfx (MP3 files, credits in assets/sfx/CREDITS.md),
/// played with WPF MediaPlayer, a few players per sound so they
/// can overlap. The buttons, the tube switching on and off, the cartridge sliding in, seating and popping out,
/// the Library box, the cartridge coming out of it and the manual's pages. When assets/sfx (or one of its
/// clips) is missing, a small synthesized stand-in is used instead.
/// Like the page, nothing plays before the first click or key press (the power-on at start is silent).
/// Loudness is each sound's own volume (as in ui.js) x Settings › Volume (S.vol) x <see cref="Volume"/>;
/// Settings › Console sounds off (S.sfx) is silence.
/// Set MICO_SFX_LOG to a file path to log every sound request (for checks without a person), and
/// MICO_SFX_AWAKE=1 to let sounds play before the first input.
/// </summary>
public static class Sfx
{
    /// <summary>The clips assets/sfx holds (ui.js SFX).</summary>
    public static readonly string[] Names = ["power", "button", "tick", "tvOn", "tvOff", "slide", "seat", "eject", "boxOpen", "cartOut", "page", "page2"];
    const int MaxPlayers = 4;

    static readonly Dictionary<string, string> files = [];
    static readonly Dictionary<string, List<MediaPlayer>> pool = [];
    static readonly Dictionary<MediaPlayer, DateTime> busy = [];
    static readonly Random rnd = new();
    static readonly string? logFile = Environment.GetEnvironmentVariable("MICO_SFX_LOG");
    static bool loaded;
    // MICO_SFX_AWAKE=1 (checks only): sounds play from the start, without waiting for a click or key press
    static bool awake = Environment.GetEnvironmentVariable("MICO_SFX_AWAKE") == "1";

    /// <summary>Set on the first pointer or key input (the page's AudioContext wakes the same way); opens the players.</summary>
    public static bool Awake
    {
        get => awake;
        set { if (value && !awake) { awake = true; Preload(); } else awake = value; }
    }
    /// <summary>Console sounds on/off (Settings › Console sounds, S.sfx).</summary>
    public static Func<bool> Enabled = () => AppState.S.Sfx;
    /// <summary>An extra master gain on top of Settings › Volume (S.vol), which is always applied.</summary>
    public static Func<double> Volume = () => 1;
    /// <summary>True when the recordings in assets/sfx are in use (false: synthesized stand-ins).</summary>
    public static bool Recorded { get; private set; }

    static string CacheDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "MICO", "sfx");
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        string dir;
        try { dir = CacheDir(); } catch (Exception e) { Log("no cache folder: " + e.Message); return; }
        try
        {
            var src = Path.Combine(Paths.Root, "assets", "sfx");
            if (Directory.Exists(src))
            {
                foreach (var f in Directory.GetFiles(src, "*.mp3"))
                    files[Path.GetFileNameWithoutExtension(f)] = f;
                Recorded = files.Count > 0;
            }
            Log($"loaded {files.Count} recordings from {src}");
        }
        catch (Exception e) { Log("assets/sfx failed: " + e.Message); }
        foreach (var k in Names)
            if (!files.ContainsKey(k)) UseSynth(k, dir);
    }

    static void UseSynth(string k, string? dir = null)
    {
        try
        {
            var f = Path.Combine(dir ?? CacheDir(), "synth-" + k + ".wav");
            if (!File.Exists(f)) WriteWav(f, SynthClip(k));
            files[k] = f;
            Log("synth " + k);
        }
        catch (Exception e) { Log($"synth {k} failed: {e.Message}"); }
    }

    /// <summary>Loads the clips and opens one player each, so the first sound has no delay.</summary>
    public static void Preload()
    {
        if (!OnUi(Preload)) return;
        Load();
        foreach (var k in files.Keys.ToList()) Get(k);
    }

    // runs a on the UI thread later and returns false when called from another thread
    static bool OnUi(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d == null || d.CheckAccess()) return true;
        d.BeginInvoke(a);
        return false;
    }

    static MediaPlayer? Get(string k)
    {
        if (!files.TryGetValue(k, out var f)) return null;
        if (!pool.TryGetValue(k, out var list)) pool[k] = list = [];
        var now = DateTime.UtcNow;
        foreach (var p in list)
            if (!busy.TryGetValue(p, out var until) || now > until) { busy.Remove(p); return p; }
        if (list.Count >= MaxPlayers) return null;
        var mp = new MediaPlayer();
        mp.MediaEnded += (_, _) => { mp.Stop(); busy.Remove(mp); };
        mp.MediaOpened += (_, _) => Log($"opened {k} ({(mp.NaturalDuration.HasTimeSpan ? mp.NaturalDuration.TimeSpan.TotalMilliseconds : 0):0} ms)");
        mp.MediaFailed += (_, e) =>
        {
            busy.Remove(mp);
            Log($"{k} failed: {e.ErrorException?.Message}");
            // a recording that will not play: use the stand-in from now on
            if (!files[k].EndsWith(".wav"))
            {
                foreach (var p in pool[k]) p.Close();
                pool.Remove(k);
                UseSynth(k);
            }
        };
        mp.Open(new Uri(f));
        list.Add(mp);
        return mp;
    }

    // play one clip; a touch of pitch (speed) variation so repeated clicks don't sound like a loop
    static void Play(string k, double vol = 1, double delay = 0, double vary = 0.04)
    {
        if (!OnUi(() => Play(k, vol, delay, vary))) return;
        var gain = vol * AppState.S.Vol * Volume();
        if (!Awake || !Enabled() || gain <= 0)
        {
            Log($"skip {k} (awake={Awake} enabled={Enabled()} gain={gain:0.###})");
            return;
        }
        Load();
        void Go()
        {
            var p = Get(k);
            if (p == null) { Log($"skip {k} (no free player)"); return; }
            busy[p] = DateTime.UtcNow.AddSeconds(4);
            p.Volume = Math.Clamp(gain, 0, 1);
            p.SpeedRatio = 1 + (rnd.NextDouble() * 2 - 1) * vary;
            p.Position = TimeSpan.Zero;
            p.Play();
            Log($"play {k} vol={p.Volume:0.###} {Path.GetFileName(files[k])}");
        }
        if (delay <= 0) { Go(); return; }
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(delay) };
        t.Tick += (_, _) => { t.Stop(); Go(); };
        t.Start();
    }

    static void Log(string s)
    {
        if (string.IsNullOrEmpty(logFile)) return;
        try { File.AppendAllText(logFile, $"{DateTime.Now:HH:mm:ss.fff} {s}{Environment.NewLine}"); } catch { }
    }

    // ---------- the sounds (ui.js SFX, same per-sound volumes, delays and pitch variation) ----------
    public static void Button() { Play("button", 0.8); Play("tick", 0.5, 0.01); }   // reset / eject: a small push button
    public static void Tick() => Play("tick", 0.5);
    public static void Power() => Play("power", 0.9);                               // the power switch
    public static void TvOn() => Play("tvOn", 0.75, 0.08, 0);
    public static void TvOff() => Play("tvOff", 0.8, 0.02, 0);
    public static void SlideIn() => Play("slide", 0.7);                             // cartridge sliding into the slot
    public static void Seat() => Play("seat", 0.9);                                 // and locking home
    public static void Eject() => Play("eject", 0.9);
    public static void BoxOpen() => Play("boxOpen", 0.8);                           // Library box: the cover opens
    public static void CartOut() => Play("cartOut", 0.7);                           // the cartridge lifted out of the box
    public static void Page() => Play(rnd.NextDouble() < 0.5 ? "page" : "page2", 0.7, 0, 0.08);   // manual page turn

    // ---------- synthesized stand-ins (only when assets/sfx is missing) ----------
    const int RATE = 44100;

    static float[] SynthClip(string k)
    {
        var r = new Random(k.GetHashCode() & 0xffff);
        float N() => (float)(r.NextDouble() * 2 - 1);
        float[] Make(double sec, Func<double, float> f)
        {
            var a = new float[(int)(RATE * sec)];
            for (int i = 0; i < a.Length; i++) a[i] = f((double)i / RATE);
            return a;
        }
        // one-pole low-pass over noise, for thuds and swishes
        Func<double, float> Lp(double cut)
        {
            double y = 0, c = 1 - Math.Exp(-2 * Math.PI * cut / RATE);
            return _ => (float)(y += c * (N() - y));
        }
        double S(double t, double hz) => Math.Sin(2 * Math.PI * hz * t);
        switch (k)
        {
            case "button":
            {
                var lp = Lp(3000);
                return Make(0.05, t => (float)((lp(t) * 0.8 + S(t, 1800) * 0.4) * Math.Exp(-t * 180)));
            }
            case "tick":
                return Make(0.02, t => (float)((S(t, 4200) * 0.6 + N() * 0.3) * Math.Exp(-t * 400)));
            case "power":
            {
                var lp = Lp(1200);
                return Make(0.09, t => (float)((lp(t) * 1.2 + S(t, 140) * 0.5) * Math.Exp(-t * 70)));
            }
            case "tvOn":
            {
                var lp = Lp(2500);
                return Make(0.7, t => (float)(S(t, 60) * 0.6 * Math.Exp(-t * 14)
                    + lp(t) * 0.5 * Math.Exp(-t * 9)
                    + S(t, 7800 + 400 * t) * 0.05 * Math.Min(1, t * 6) * Math.Exp(-t * 2)));
            }
            case "tvOff":
            {
                double ph = 0;
                return Make(0.35, t =>
                {
                    ph += 2 * Math.PI * (1400 * Math.Exp(-t * 14) + 60) / RATE;
                    return (float)((Math.Sin(ph) * 0.5 + N() * 0.15) * Math.Exp(-t * 9));
                });
            }
            case "slide":
            {
                var lp = Lp(1800);
                return Make(0.2, t => (float)(lp(t) * 1.4 * Math.Sin(Math.PI * t / 0.2)));
            }
            case "seat":
            {
                var lp = Lp(900);
                return Make(0.1, t => (float)((S(t, 95) * 0.7 + lp(t) * 0.9) * Math.Exp(-t * 45) + N() * 0.4 * Math.Exp(-t * 600)));
            }
            case "eject":
            {
                double ph = 0;
                return Make(0.14, t =>
                {
                    ph += 2 * Math.PI * (150 + 350 * Math.Exp(-t * 40)) / RATE;
                    return (float)(Math.Sin(ph) * 0.7 * Math.Exp(-t * 30) + N() * 0.4 * Math.Exp(-t * 500));
                });
            }
            case "boxOpen":
            {
                var lp = Lp(700);
                return Make(0.3, t => (float)(lp(t) * 1.6 * Math.Min(1, t * 80) * Math.Exp(-t * 14)));
            }
            case "cartOut":
            {
                var lp = Lp(2200);
                return Make(0.22, t => (float)(N() * 0.5 * Math.Exp(-t * 500) + lp(t) * 0.7 * Math.Sin(Math.PI * Math.Min(1, t / 0.22))));
            }
            default:   // page, page2: a paper swish
            {
                var lp = Lp(k == "page2" ? 3500 : 2600);
                double len = k == "page2" ? 0.28 : 0.34;
                return Make(len, t => (float)(lp(t) * 1.1 * Math.Pow(Math.Sin(Math.PI * t / len), 2)));
            }
        }
    }

    static void WriteWav(string file, float[] s)
    {
        using var w = new BinaryWriter(File.Create(file));
        int bytes = s.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(RATE); w.Write(RATE * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var v in s) w.Write((short)(Math.Clamp(v, -1f, 1f) * 32000));
    }
}
