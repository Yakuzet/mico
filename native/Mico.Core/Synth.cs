namespace Mico.Core;

/// <summary>
/// Turns the machine's sound channel registers into PCM, the same way index.html's Web Audio code does
/// (const audio): per channel an oscillator (square / triangle / square / sawtooth) and a looped 1-second
/// LFSR noise buffer played at rate f/262, each through a gain; both gains and the frequency glide with
/// setTargetAtTime time constants (5 ms gains and noise rate, 2 ms frequency); master gain 0.15 x Volume.
/// Frequency: 65.41 Hz x 2^((note-1)/12); note 0 = silent; triangle gain x1.6.
///
/// Call Update(machine) once per emulated frame (UI thread) and Render(...) from the audio thread.
/// </summary>
public sealed class Synth
{
    sealed class Channel
    {
        public double Phase, NoisePos;
        public double Og, Ng, Freq = 65.41, Rate = 1;                 // current values
        public double TOg, TNg, TFreq = 65.41, TRate = 1;             // targets
        public int Wave;
    }

    readonly object gate = new();
    readonly Channel[] ch = new Channel[Hw.SND_COUNT];
    readonly float[] noise;
    readonly double kGain, kFreq;
    public int SampleRate { get; }

    /// <summary>0..1 (the page's volume setting); the master gain is 0.15 x Volume.</summary>
    public double Volume { get; set; } = 1;

    public Synth(int sampleRate = 48000)
    {
        SampleRate = sampleRate;
        for (var i = 0; i < ch.Length; i++) ch[i] = new Channel();
        noise = new float[sampleRate];
        var lfsr = 1;
        for (var i = 0; i < noise.Length; i++) { var b = (lfsr ^ (lfsr >> 1)) & 1; lfsr = (lfsr >> 1) | (b << 14); noise[i] = (lfsr & 1) * 2 - 1; }
        kGain = 1 - Math.Exp(-1.0 / (0.005 * sampleRate));
        kFreq = 1 - Math.Exp(-1.0 / (0.002 * sampleRate));
    }

    /// <summary>Reads the sound registers (= audio.update() in index.html).</summary>
    public void Update(Machine m)
    {
        lock (gate)
            for (var i = 0; i < ch.Length; i++)
            {
                var s = m.Sound(i); var k = ch[i];
                double v = s.Note != 0 ? s.Vol / 15.0 : 0;
                var f = 65.41 * Math.Pow(2, (s.Note - 1) / 12.0);
                if (s.Wave == 2) { k.TOg = 0; k.TNg = v; k.TRate = f / 262; }
                else { k.TNg = 0; k.TOg = s.Wave == 1 ? v * 1.6 : v; k.TFreq = f; }
                k.Wave = s.Wave;
            }
    }

    /// <summary>All channels silent at once (= audio.silence(): the gains jump to 0).</summary>
    public void Silence()
    {
        lock (gate) foreach (var k in ch) { k.Og = k.Ng = k.TOg = k.TNg = 0; }
    }

    static double PolyBlep(double t, double dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }

    /// <summary>Mono float samples in -1..1.</summary>
    public void Render(Span<float> output)
    {
        lock (gate)
        {
            var master = 0.15 * Volume; var n = noise.Length;
            for (var j = 0; j < output.Length; j++)
            {
                double sum = 0;
                foreach (var k in ch)
                {
                    k.Og += (k.TOg - k.Og) * kGain;
                    k.Ng += (k.TNg - k.Ng) * kGain;
                    k.Rate += (k.TRate - k.Rate) * kGain;
                    k.Freq += (k.TFreq - k.Freq) * kFreq;
                    if (k.Og > 1e-5)
                    {
                        var dt = Math.Min(k.Freq / SampleRate, 0.5); var p = k.Phase;
                        double o = k.Wave switch
                        {
                            1 => p < 0.5 ? 4 * p - 1 : 3 - 4 * p,                                   // triangle
                            3 => 2 * p - 1 - PolyBlep(p, dt),                                     // sawtooth
                            _ => (p < 0.5 ? 1 : -1) + PolyBlep(p, dt) - PolyBlep((p + 0.5) % 1, dt), // square
                        };
                        sum += o * k.Og;
                        k.Phase = (p + dt) % 1;
                    }
                    else k.Phase = (k.Phase + k.Freq / SampleRate) % 1;
                    if (k.Ng > 1e-5)
                    {
                        var i0 = (int)k.NoisePos; var fr = k.NoisePos - i0;
                        sum += (noise[i0 % n] * (1 - fr) + noise[(i0 + 1) % n] * fr) * k.Ng;
                    }
                    k.NoisePos = (k.NoisePos + k.Rate) % n;
                }
                output[j] = (float)Math.Clamp(sum * master, -1, 1);
            }
        }
    }

    /// <summary>16-bit mono samples (for waveOut).</summary>
    public void Render(Span<short> output)
    {
        Span<float> tmp = output.Length <= 4096 ? stackalloc float[output.Length] : new float[output.Length];
        Render(tmp);
        for (var i = 0; i < output.Length; i++) output[i] = (short)(tmp[i] * 32767);
    }
}
