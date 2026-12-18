using System.Diagnostics;

namespace Mico.App.Screen;

/// <summary>
/// For measuring the tube: with the environment variable MICO_CRT_STATS=1 every two seconds a line goes to
/// %TEMP%\mico-crt-stats.txt: WPF frames per second, the UI-thread cost of the CRT per frame, the measured
/// display rate and beam, the mode (gpu / cpu) and the size in device pixels.
/// </summary>
static class CrtStats
{
    public static readonly bool On = Environment.GetEnvironmentVariable("MICO_CRT_STATS") == "1";
    static readonly string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mico-crt-stats.txt");
    static long t0 = Stopwatch.GetTimestamp(), ticks, maxTicks;
    static int draws, bigW, bigH;
    static string bigMode = "";
    static long ticks0;
    /// <summary>Every WPF frame (from Crt.Tick).</summary>
    public static void OnTick(double dt) { if (On && dts.Count < 10000) dts.Add(dt); }
    static readonly List<double> dts = [];

    static double P(double q) { if (dts.Count == 0) return 0; var a = dts.ToArray(); Array.Sort(a); return a[(int)(q * (a.Length - 1))]; }

    // MICO_CRT_FS=1: the picture fullscreen a moment after start (to measure the tube at full size)
    static bool fsDone;
    public static void FullscreenOnce(System.Windows.Threading.DispatcherObject d)
    {
        if (fsDone || Environment.GetEnvironmentVariable("MICO_CRT_FS") != "1") return;
        fsDone = true;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        t.Tick += (_, _) => { t.Stop(); AppState.ToggleFullscreen(); };
        t.Start();
    }

    public static void Frame(object view, long start, int w, int h, string mode)
    {
        if (!On) return;
        if (w * h >= bigW * bigH) { bigW = w; bigH = h; bigMode = mode; }
        var now = Stopwatch.GetTimestamp();
        var d = now - start;
        ticks += d; maxTicks = Math.Max(maxTicks, d); draws++;
        var el = (now - t0) / (double)Stopwatch.Frequency;
        if (el < 2) return;
        var ms = 1000.0 / Stopwatch.Frequency;
        System.IO.File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} {bigMode} {bigW}x{bigH} frames/s {(Crt.Ticks - ticks0) / el:F1} draws/s {draws / el:F1} " +
            $"avg {ticks * ms / Math.Max(1, draws):F2} ms max {maxTicks * ms:F2} ms hz {Crt.Hz:F1} monitor {Crt.MonitorHz:F0} sub {Crt.Sub} drops {Crt.Drops} dt p10/50/90 {P(.1):F2}/{P(.5):F2}/{P(.9):F2}\n");
        dts.Clear();
        bigW = bigH = 0;
        t0 = now; ticks = maxTicks = 0; draws = 0; ticks0 = Crt.Ticks;
    }
}
