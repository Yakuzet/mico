using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Mico.Core;

namespace Mico.App.Audio;

/// <summary>
/// Console sounds (ui.js SFX): the CC0 recordings in assets/sfx (48 kHz mono MP3, decoded once at start; credits in
/// assets/sfx/CREDITS.md), mixed on their own waveOut stream (separate from the game's sound channels),
/// so a sound starts within one 20 ms buffer of the event: WPF MediaPlayer started them 1.5-2 s late,
/// after the cartridge had already seated. The buttons, the tube switching on and off, the cartridge
/// sliding in, seating and popping out, the Library box, the cartridge coming out of it and the manual's
/// pages. When assets/sfx (or one of its clips) is missing, a small synthesized stand-in is used instead.
/// Like the page, nothing plays before the first click or key press (the power-on at start is silent).
/// Loudness is each sound's own volume (as in ui.js) x Settings > Volume (S.vol) x <see cref="Volume"/>;
/// Settings > Console sounds off (S.sfx) is silence.
/// Set MICO_SFX_LOG to a file path to log every sound request (for checks without a person), and
/// MICO_SFX_AWAKE=1 to let sounds play before the first input.
/// </summary>
public static class Sfx
{
    /// <summary>The clips assets/sfx holds (ui.js SFX).</summary>
    public static readonly string[] Names = ["power", "button", "tick", "tvOn", "tvOff", "slide", "seat", "eject", "boxOpen", "cartOut", "page", "page2"];
    const int RATE = 48000, MaxVoices = 16;

    static readonly Dictionary<string, float[]> clips = [];
    static readonly Random rnd = new();
    static readonly string? logFile = Environment.GetEnvironmentVariable("MICO_SFX_LOG");
    static bool loaded;
    // MICO_SFX_AWAKE=1 (checks only): sounds play from the start, without waiting for a click or key press
    static bool awake = Environment.GetEnvironmentVariable("MICO_SFX_AWAKE") == "1";

    // one playing sound: its samples, read position (fractional, for the pitch variation), step and gain;
    // Wait counts output samples still to go before it starts (the per-sound delays of ui.js)
    sealed class Voice { public required float[] Data; public double Pos, Step; public float Gain; public int Wait; }
    static readonly List<Voice> voices = [];
    static readonly object mix = new();
    static WaveOut? output;

    /// <summary>Set on the first pointer or key input (the page's AudioContext wakes the same way); opens the output.</summary>
    public static bool Awake
    {
        get => awake;
        set { if (value && !awake) { awake = true; Preload(); } else awake = value; }
    }
    /// <summary>Console sounds on/off (Settings > Console sounds, S.sfx).</summary>
    public static Func<bool> Enabled = () => AppState.S.Sfx;
    /// <summary>An extra master gain on top of Settings > Volume (S.vol), which is always applied.</summary>
    public static Func<double> Volume = () => 1;
    /// <summary>True when the recordings in assets/sfx are in use (false: synthesized stand-ins).</summary>
    public static bool Recorded { get; private set; }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        var src = Path.Combine(Paths.Root, "assets", "sfx");
        foreach (var k in Names)
        {
            try
            {
                var f = Path.Combine(src, k + ".mp3");
                if (File.Exists(f)) { clips[k] = ReadMp3(f); Recorded = true; continue; }
                f = Path.Combine(src, k + ".wav");
                if (File.Exists(f)) { clips[k] = ReadWav(f); Recorded = true; continue; }
            }
            catch (Exception e) { Log($"{k} failed: {e.Message}"); }
            clips[k] = SynthClip(k);
            Log("synth " + k);
        }
        Log($"loaded {clips.Count} clips from {src}");
    }

    // MP3 (decoded by Windows, without the codec's delay, see Mp3) -> mono floats at RATE
    static float[] ReadMp3(string file)
    {
        var (pcm, rate, ch) = Mp3.Decode(file);
        var raw = new float[pcm.Length / ch];
        for (var i = 0; i < raw.Length; i++)
        {
            float v = 0;
            for (var c = 0; c < ch; c++) v += pcm[i * ch + c];
            raw[i] = v / ch / 32768f;
        }
        return Resample(raw, rate);
    }

    // mono floats at any rate -> RATE (linear)
    static float[] Resample(float[] raw, int rate)
    {
        if (rate == RATE) return raw;
        var n = raw.Length;
        var outN = (int)((long)n * RATE / rate);
        var res = new float[outN];
        for (var i = 0; i < outN; i++)
        {
            var x = (double)i * rate / RATE; var j = (int)x; var t = (float)(x - j);
            res[i] = j + 1 < n ? raw[j] + (raw[j + 1] - raw[j]) * t : raw[Math.Min(j, n - 1)];
        }
        return res;
    }

    // 16-bit PCM WAV (mono or stereo, any rate) -> mono floats at RATE
    static float[] ReadWav(string file)
    {
        var b = File.ReadAllBytes(file);
        int ch = 1, rate = RATE, bits = 16, pos = 12;
        while (pos + 8 <= b.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
            var len = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
            else if (id == "data")
            {
                if (bits != 16) throw new InvalidDataException("not 16-bit PCM");
                len = Math.Min(len, b.Length - pos - 8);
                var n = len / 2 / ch;
                var raw = new float[n];
                for (var i = 0; i < n; i++)
                {
                    float v = 0;
                    for (var c = 0; c < ch; c++) v += BitConverter.ToInt16(b, pos + 8 + (i * ch + c) * 2);
                    raw[i] = v / ch / 32768f;
                }
                return Resample(raw, rate);
            }
            pos += 8 + len + (len & 1);
        }
        throw new InvalidDataException("no data chunk");
    }

    /// <summary>Loads the clips and opens the sound output, so the first sound has no delay.</summary>
    public static void Preload()
    {
        Load();
        if (output != null) return;
        try
        {
            output = new WaveOut(RATE, Render);
            if (!output.Ok) { output.Dispose(); output = null; Log("no sound output"); }
            else if (Application.Current is { } app) app.Exit += (_, _) => { output?.Dispose(); output = null; };
        }
        catch (Exception e) { output = null; Log("sound output failed: " + e.Message); }
    }

    // the sound thread: mix every playing voice into the next buffer
    static void Render(short[] buf)
    {
        lock (mix)
        {
            for (var i = 0; i < buf.Length; i++)
            {
                float s = 0;
                for (var v = voices.Count - 1; v >= 0; v--)
                {
                    var o = voices[v];
                    if (o.Wait > 0) { o.Wait--; continue; }
                    var j = (int)o.Pos;
                    if (j + 1 >= o.Data.Length) { voices.RemoveAt(v); continue; }
                    var t = (float)(o.Pos - j);
                    s += (o.Data[j] + (o.Data[j + 1] - o.Data[j]) * t) * o.Gain;
                    o.Pos += o.Step;
                }
                s = s > 1 ? 1 : s < -1 ? -1 : s;
                buf[i] = (short)(s * 32000);
            }
        }
    }

    // play one clip; a touch of pitch (speed) variation so repeated clicks don't sound like a loop
    static void Play(string k, double vol = 1, double delay = 0, double vary = 0.04)
    {
        var gain = vol * AppState.S.Vol * Volume();
        if (!Awake || !Enabled() || gain <= 0)
        {
            Log($"skip {k} (awake={Awake} enabled={Enabled()} gain={gain:0.###})");
            return;
        }
        Preload();
        if (output == null || !clips.TryGetValue(k, out var data)) { Log($"skip {k} (no output)"); return; }
        lock (mix)
        {
            if (voices.Count >= MaxVoices) voices.RemoveAt(0);
            voices.Add(new Voice { Data = data, Step = 1 + (rnd.NextDouble() * 2 - 1) * vary, Gain = (float)Math.Clamp(gain, 0, 1), Wait = (int)(delay * RATE) });
        }
        Log($"play {k} vol={gain:0.###}");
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
}
