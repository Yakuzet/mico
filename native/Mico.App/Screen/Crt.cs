namespace Mico.App.Screen;

/// <summary>
/// The simulated picture tube of crt.js (Settings › CRT effect), drawn on the CPU so it works the same everywhere
/// WPF runs (no pixel shader model needed, and --shot sees it). The 192 x 160 frame is the video signal; for every
/// pixel of the display: composite video (sharp luma, soft chroma), each line one Gaussian beam pass whose width
/// grows with brightness, a slot mask at the display's own pixel scale, halation, corner falloff, a curved face,
/// the raster opening from a bright line when switched on (with degauss) and collapsing to a dot when switched off.
/// To be fast enough for 30 fps at full screen, everything that depends only on the pixel's place is cached
/// (redone only while the raster changes size), the composite lines are filtered once per new frame, and the beam
/// spot is a table over (brightness, distance).
/// Where pixel shader 3.0 runs in hardware, ScreenView draws the same tube with CrtEffect (Crt.hlsl) instead and this
/// class only feeds it: the frame atlas (BuildAtlas), the power state and the beam (Uniforms).
/// The refresh (crt.js uSub / uBeam): on a 120 Hz or faster display each refresh lights a band that rolls down the
/// screen and the phosphor fades behind it; Tick measures the display from the WPF frame times as crt.js does.
/// </summary>
public static class Crt
{
    const int SW = AppState.W, SH = AppState.H;
    const int SUB = 8, PAD = 3, SXN = (SW + 2 * PAD) * SUB;   // composite line samples per source pixel; margin either side
    const int VQ = 64, DQ = 64, DN = 4 * DQ + 1;               // beam table: sqrt(brightness) steps, distance steps per line

    // ---------- power on / off (crt.js powerState) ----------
    static bool pwOn = true;
    static double pwT0 = -1e9;
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    public static double Now => clock.Elapsed.TotalMilliseconds;

    /// <summary>The console was switched on or off (instant: no animation, e.g. when the effect is turned on).</summary>
    public static void Power(bool on, bool instant = false) { pwOn = on; pwT0 = instant || !CrtSettings.S.PowerAnim ? -1e9 : Now; }

    /// <summary>The on / off animation (or degauss) is still running: redraw every refresh.</summary>
    public static bool Animating => Now - pwT0 < 1500;

    record struct PState(double Sx, double Sy, double Gain, double Deg, bool Visible);
    static PState State(double t)
    {
        if (pwOn)
        {
            double a = Math.Min(1, t / 520), ease = 1 - Math.Pow(1 - a, 3);
            double sy = t < 90 ? 0.006 : 0.006 + (1 - 0.006) * Math.Pow(Math.Min(1, (t - 90) / 430), 0.7);
            double sx = Math.Min(1, 0.6 + ease * 0.4);
            return new(sx, sy, Math.Min(4, 1 / Math.Pow(sx * sy, 0.6)) * (1 + 0.6 * (1 - ease)), Math.Max(0, 1 - t / 1400) * (t > 120 ? 1 : 0), true);
        }
        if (t < 160) { var k = t / 160; var sy = Math.Max(0.006, 1 - k * k); return new(1, sy, Math.Min(5, 1 / Math.Pow(sy, 0.6)), 0, true); }
        if (t < 330) { var k = (t - 160) / 170; return new(Math.Max(0.012, 1 - Math.Pow(k, 0.6)), 0.006, 6, 0, true); }
        if (t < 1500) { var k = (t - 330) / 1170; return new(0.012, 0.009, 7 * (1 - k) * (1 - k), 0, true); }   // the afterglow dot
        return new(1, 1, 0, 0, false);
    }

    // ---------- the refresh: measured like crt.js frame() ----------
    static readonly List<double> dts = [];
    static double lastT = -1, lastTick = double.NaN;
    static int drops;
    /// <summary>Display refreshes per tube refresh (1 = no beam simulation), the measured rate, the beam 0..1.</summary>
    public static int Sub => !CrtSettings.S.Beam || MonitorHz > 0 && Math.Abs(Hz / MonitorHz - 1) > 0.08 ? 1 : sub;
    static int sub = 1;
    /// <summary>The refresh rate Windows reports for the monitor the tube is on (0: unknown); ScreenView sets it.</summary>
    public static double MonitorHz { get; set; }
    public static double Hz { get; private set; }
    public static double Beam { get; private set; }
    public static double LastDt { get; private set; }
    public static int Drops => drops;
    public static long Ticks { get; private set; }

    /// <summary>Once per WPF frame (CompositionTarget.Rendering; several views may call it with the same time).</summary>
    public static void Tick(TimeSpan renderingTime)
    {
        var now = renderingTime.TotalMilliseconds;
        if (now == lastTick) return;
        lastTick = now;
        Ticks++;
        if (lastT >= 0)
        {
            var dt = LastDt = now - lastT;
            CrtStats.OnTick(dt);
            if (dt > 1000) { dts.Clear(); drops = 0; }               // the app was hidden or stalled: measure again
            else if (dts.Count < 120)
            {
                dts.Add(dt);
                if (dts.Count == 120)
                {
                    var s = dts.ToArray(); Array.Sort(s);
                    Hz = 1000 / Math.Max(0.1, s[60]);
                    sub = Hz >= 110 ? (int)Math.Floor(Hz / 60 + 0.15) : 1;
                }
            }
            else if (Sub > 1 && dt > 1.6 * 1000 / (60 * sub)) { if (++drops > 30) sub = 1; }   // dropped frames make it flicker: give up
        }
        lastT = now;
        Beam = (Beam + 1.0 / Sub) % 1;
    }

    /// <summary>Start measuring again (crt.js start / visibilitychange).</summary>
    public static void ResetRefresh() { dts.Clear(); drops = 0; lastT = -1; sub = 1; }

    /// <summary>The shader's power uniforms now: raster size, brightness, degauss (crt.js uScale, uGain, uDegauss).</summary>
    public static (double sx, double sy, double gain, double deg) Uniforms()
    {
        var st = State(Now - pwT0);
        return st.Visible ? (st.Sx, st.Sy, st.Gain, st.Deg) : (1, 1, 0, 0);
    }

    /// <summary>Settings › CRT as the shader's numbers: curvature factor, raster zoom, mask, scanlines, glow, vignette,
    /// brightness, chroma sigma (1, 1, 1, 1, 1, 1, 1, 1.05 is crt.js).</summary>
    public static (double curv, double zoom, double mask, double scan, double glow, double vig, double bright, double chroma) Look()
    {
        var c = CrtSettings.S;
        return (Math.Clamp(c.Curvature, 0, 2), c.Fit ? FitZoom : 1, Math.Clamp(c.Mask, 0, 2), Math.Clamp(c.Scanlines, 0, 1), Math.Clamp(c.Glow, 0, 2),
            Math.Clamp(c.Vignette, 0, 2), Math.Clamp(c.Brightness, 0.5, 1.5), 0.36 + (1.05 - 0.36) * Math.Clamp(c.Bleed, 0, 2));
    }
    /// <summary>Fit: the raster is drawn this much smaller than the glass, so its corners clear the rounded glass corners
    /// (radius .06) and the half line of beam past the edge still shows.</summary>
    const double FitZoom = 1.03;

    // ---------- tables ----------
    static readonly float[] linLut = Table(4097, k => Math.Pow(k / 4096.0, 2.2));
    static readonly byte[] gamLut = Bytes(8193, k => 255 * Math.Pow(k / 8192.0, 1 / 2.2));
    static float[] Table(int n, Func<int, double> f) { var t = new float[n]; for (var k = 0; k < n; k++) t[k] = (float)f(k); return t; }
    static byte[] Bytes(int n, Func<int, double> f) { var t = new byte[n]; for (var k = 0; k < n; k++) t[k] = (byte)Math.Round(f(k)); return t; }
    static float ToLin(float v) { if (v <= 0) return 0; if (v >= 1) return 1; var f = v * 4096; var i = (int)f; return linLut[i] + (linLut[Math.Min(4096, i + 1)] - linLut[i]) * (f - i); }
    static byte Gam(float v) => v <= 0 ? (byte)0 : v >= 1 ? (byte)255 : gamLut[(int)(v * 8192)];

    // composite filter taps for each sub-position: luma Gaussian .36 px, chroma 1.05 px, normalised
    static readonly float[] tapY = new float[SUB * 5], tapC = new float[SUB * 5];
    static double tapSigma = -1;
    static void BuildTaps(double chroma)
    {
        if (chroma == tapSigma) return;
        tapSigma = chroma;
        for (var s = 0; s < SUB; s++)
        {
            double sx = (s + 0.5) / SUB, wy = 0, wc = 0;
            for (var k = -2; k <= 2; k++) { double d = k + 0.5 - sx; wy += Math.Exp(-0.5 * d * d / (0.36 * 0.36)); wc += Math.Exp(-0.5 * d * d / (chroma * chroma)); }
            for (var k = -2; k <= 2; k++)
            {
                double d = k + 0.5 - sx;
                tapY[s * 5 + k + 2] = (float)(Math.Exp(-0.5 * d * d / (0.36 * 0.36)) / wy);
                tapC[s * 5 + k + 2] = (float)(Math.Exp(-0.5 * d * d / (chroma * chroma)) / wc);
            }
        }
    }

    // the beam spot of one line, blended with the plain line when there are too few pixels per line (beamK)
    static readonly float[] beamLut = new float[(VQ + 1) * DN];
    static double beamLutK = -1;
    static void BuildBeam(double beamK)
    {
        if (Math.Abs(beamK - beamLutK) < 1e-4) return;
        beamLutK = beamK;
        for (var q = 0; q <= VQ; q++)
        {
            double s = 0.27 + 0.19 * (q / (double)VQ);              // brighter beam = wider spot (sigma by sqrt of brightness)
            for (var di = 0; di < DN; di++)
            {
                double d = di / (double)DQ - 2;
                double beam = Math.Exp(-0.5 * d * d / (s * s)) / (s * 2.5066), flat = Math.Max(0, 1 - Math.Abs(d));
                beamLut[q * DN + di] = (float)(flat + (beam - flat) * beamK);
            }
        }
    }

    // ---------- the signal, prepared once per new frame ----------
    static int mipsVersion = int.MinValue, linesVersion = int.MinValue, atlasVersion = int.MinValue;
    static readonly float[] lines = new float[SH * SXN * 3];          // toLin(line(j, sx)), x from -PAD to SW + PAD
    static readonly byte[] lineQ = new byte[SH * SXN * 3];            // the beam table row for each (sqrt of brightness)
    static readonly float[] halo = new float[SW * SH * 3];            // halation: the frame blurred twice, linear, weighted
    static readonly List<(int w, int h, float[] px)> mips = [];       // the frame and its halvings (sRGB, like a GL mip chain)
    static readonly float[] Y = new float[SW * SH], I = new float[SW * SH], Q = new float[SW * SH];

    // the frame (sRGB) and its mip chain, and its YIQ
    static void PrepareMips()
    {
        // a switched-off console keeps its last frame for the collapse
        if (!pwOn || mipsVersion == AppState.ScreenVersion) return;
        mipsVersion = AppState.ScreenVersion;
        var src = AppState.ScreenPixels;
        if (mips.Count == 0)
        {
            int w = SW, h = SH;
            mips.Add((w, h, new float[w * h * 3]));
            while (w > 1 || h > 1) { w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); mips.Add((w, h, new float[w * h * 3])); }
        }
        var m0 = mips[0].px;
        for (var k = 0; k < SW * SH; k++)
        {
            var c = src[k];
            float r = ((c >> 16) & 255) / 255f, g = ((c >> 8) & 255) / 255f, b = (c & 255) / 255f;
            m0[k * 3] = r; m0[k * 3 + 1] = g; m0[k * 3 + 2] = b;
            Y[k] = 0.299f * r + 0.587f * g + 0.114f * b;
            I[k] = 0.596f * r - 0.274f * g - 0.322f * b;
            Q[k] = 0.211f * r - 0.523f * g + 0.312f * b;
        }
        for (var l = 1; l < mips.Count; l++)
        {
            var (pw, ph, p) = mips[l - 1];
            var (w, h, o) = mips[l];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    int x0 = Math.Min(pw - 1, 2 * x), x1 = Math.Min(pw - 1, 2 * x + 1), y0 = Math.Min(ph - 1, 2 * y), y1 = Math.Min(ph - 1, 2 * y + 1);
                    for (var c = 0; c < 3; c++)
                        o[(y * w + x) * 3 + c] = (p[(y0 * pw + x0) * 3 + c] + p[(y0 * pw + x1) * 3 + c] + p[(y1 * pw + x0) * 3 + c] + p[(y1 * pw + x1) * 3 + c]) * 0.25f;
                }
        }
    }

    // the CPU tube's signal: composite lines and halation, once per new frame
    static void Prepare()
    {
        PrepareMips();
        var chroma = Look().chroma;
        if (mips.Count == 0 || linesVersion == mipsVersion && chroma == tapSigma) return;
        linesVersion = mipsVersion;
        BuildTaps(chroma);
        Parallel.For(0, SH, j =>
        {
            // composite video along the line: luma sharp, chroma soft
            var row = j * SW;
            for (var n = 0; n < SXN; n++)
            {
                int i = n / SUB - PAD, s = n % SUB;
                float ay = 0, ai = 0, aq = 0;
                for (var k = -2; k <= 2; k++)
                {
                    int x = i + k;
                    if (x < 0 || x >= SW) continue;                    // the signal outside the picture is black
                    float a = tapY[s * 5 + k + 2], b = tapC[s * 5 + k + 2];
                    ay += Y[row + x] * a; ai += I[row + x] * b; aq += Q[row + x] * b;
                }
                var o = (j * SXN + n) * 3;
                Put(o, ToLin(ay + 0.956f * ai + 0.621f * aq));
                Put(o + 1, ToLin(ay - 0.272f * ai - 0.647f * aq));
                Put(o + 2, ToLin(ay - 1.106f * ai + 1.703f * aq));
            }
            // halation at this line's texel centres: textureLod 2.5 and 4.5 of the frame
            for (var x = 0; x < SW; x++)
            {
                double u = (x + 0.5) / SW, v = (j + 0.5) / SH;
                Tex(u, v, 2.5, out var r1, out var g1, out var b1);
                Tex(u, v, 4.5, out var r2, out var g2, out var b2);
                var o = (j * SW + x) * 3;
                halo[o] = ToLin(r1) * 0.06f + ToLin(r2) * 0.05f;
                halo[o + 1] = ToLin(g1) * 0.06f + ToLin(g2) * 0.05f;
                halo[o + 2] = ToLin(b1) * 0.06f + ToLin(b2) * 0.05f;
            }
        });
    }
    // ---------- the GPU tube's input: the frame and its mips in one 288 x 160 atlas (see Crt.hlsl) ----------
    const int AW = SW + SW / 2;
    static System.Windows.Media.Imaging.WriteableBitmap? atlas;
    static System.Windows.Media.ImageBrush? atlasBrush;
    static int[] atlasPx = [];

    /// <summary>The atlas for CrtEffect, brought up to date with the screen (call once per frame; cheap when unchanged).</summary>
    public static System.Windows.Media.ImageBrush Atlas()
    {
        if (atlas == null)
        {
            atlas = new(AW, SH, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
            atlasBrush = new(atlas) { Stretch = System.Windows.Media.Stretch.Fill };
            atlasPx = new int[AW * SH];
            Array.Fill(atlasPx, unchecked((int)0xFF000000));
        }
        PrepareMips();
        if (mips.Count > 0 && atlasVersion != mipsVersion)
        {
            atlasVersion = mipsVersion;
            for (var l = 0; l < mips.Count; l++)
            {
                var (w, h, m) = mips[l];
                int ox = l == 0 ? 0 : SW, oy = l == 0 ? 0 : SH - (SH >> (l - 1));
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                    {
                        var i = (y * w + x) * 3;
                        atlasPx[(oy + y) * AW + ox + x] = unchecked((int)0xFF000000) | (B8(m[i]) << 16) | (B8(m[i + 1]) << 8) | B8(m[i + 2]);
                    }
            }
            atlas.WritePixels(new System.Windows.Int32Rect(0, 0, AW, SH), atlasPx, AW * 4, 0);
        }
        return atlasBrush!;
    }
    static int B8(float v) => (int)Math.Clamp(v * 255 + 0.5f, 0, 255);

    static void Put(int o, float v) { lines[o] = v; lineQ[o] = (byte)(MathF.Sqrt(v) * VQ + 0.5f); }

    // textureLod with LINEAR_MIPMAP_LINEAR and CLAMP_TO_EDGE (sRGB values)
    static void Tex(double u, double v, double lod, out float r, out float g, out float b)
    {
        lod = Math.Clamp(lod, 0, mips.Count - 1);
        int l0 = (int)lod, l1 = Math.Min(mips.Count - 1, l0 + 1);
        float t = (float)(lod - l0);
        Bil(mips[l0], u, v, out r, out g, out b);
        if (t > 0 && l1 != l0) { Bil(mips[l1], u, v, out var r1, out var g1, out var b1); r += (r1 - r) * t; g += (g1 - g) * t; b += (b1 - b) * t; }
    }
    static void Bil((int w, int h, float[] px) m, double u, double v, out float r, out float g, out float b)
    {
        double x = u * m.w - 0.5, y = v * m.h - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        float fx = (float)(x - x0), fy = (float)(y - y0);
        int xa = Math.Clamp(x0, 0, m.w - 1), xb = Math.Clamp(x0 + 1, 0, m.w - 1), ya = Math.Clamp(y0, 0, m.h - 1), yb = Math.Clamp(y0 + 1, 0, m.h - 1);
        var p = m.px;
        int i00 = (ya * m.w + xa) * 3, i10 = (ya * m.w + xb) * 3, i01 = (yb * m.w + xa) * 3, i11 = (yb * m.w + xb) * 3;
        float L(int c) { var top = p[i00 + c] + (p[i10 + c] - p[i00 + c]) * fx; var bot = p[i01 + c] + (p[i11 + c] - p[i01 + c]) * fx; return top + (bot - top) * fy; }
        r = L(0); g = L(1); b = L(2);
    }

    // ---------- what depends only on the pixel's place: redone when the size or the raster changes ----------
    static int gw, gh;
    static PState gst;
    static bool gGlass;
    static int gSettings = -1;
    static float[] gU = [], gV = [], gK = [], gH = [], gR = [];   // source x / y (px), picture gain, halo gain, glass

    static void Geometry(int w, int h, PState st, bool glass)
    {
        if (w == gw && h == gh && st.Sx == gst.Sx && st.Sy == gst.Sy && st.Gain == gst.Gain && glass == gGlass && gSettings == CrtSettings.Version) return;
        gSettings = CrtSettings.Version;
        var (curv, zoom, _, _, glow, vigAmt, bright, _) = Look();
        double kx = 0.030 * curv, ky = 0.042 * curv;
        if (gU.Length != w * h) { gU = new float[w * h]; gV = new float[w * h]; gK = new float[w * h]; gH = new float[w * h]; gR = new float[w * h]; }
        gw = w; gh = h; gst = st; gGlass = glass;
        double aa = 2.0 / Math.Min(w * st.Sx, h * st.Sy);            // rounded picture corners, antialiased
        Parallel.For(0, h, y =>
        {
            double py0 = (y + 0.5) / h, cy0 = py0 * 2 - 1;
            for (var x = 0; x < w; x++)
            {
                double px0 = (x + 0.5) / w, cx0 = px0 * 2 - 1;
                double cx = cx0 * (1 + kx * cy0 * cy0), cy = cy0 * (1 + ky * cx0 * cx0);   // the curved face of the tube
                double cgx = cx / st.Sx, cgy = cy / st.Sy;                // the glass
                double csx = cgx * zoom, csy = cgy * zoom;                // the raster (Fit: inside the glass edge)
                var p = y * w + x;
                gU[p] = (float)((csx * 0.5 + 0.5) * SW);
                gV[p] = (float)((csy * 0.5 + 0.5) * SH);
                const double r = 0.06;
                double qx = Math.Max(Math.Abs(cgx) - (1 - r), 0), qy = Math.Max(Math.Abs(cgy) - (1 - r), 0);   // the glass corners
                double corner = 1 - Smooth(-aa, aa, Math.Sqrt(qx * qx + qy * qy) - r);
                double vx = csx * 0.9, vd = (vx * vx + csy * csy) * 0.5;
                double vig = (1 - 0.22 * vigAmt * Math.Pow(vd, 1.6)) * st.Gain * bright;
                double ex = Math.Max(Math.Abs(csx) - 1, 0), ey = Math.Max(Math.Abs(csy) - 1, 0);
                gK[p] = (float)(corner * vig);
                gH[p] = (float)(Math.Exp(-Math.Sqrt(ex * ex + ey * ey) * 9) * vig * glow);
                if (glass)
                {                                                     // a soft window reflection on the glass
                    double rx = px0 - 0.28, ry = (py0 - 0.12) * 1.7;
                    gR[p] = (float)Math.Exp(-(rx * rx + ry * ry) * 9);
                }
            }
        });
    }

    /// <summary>Slot mask strength: crt.js 0.30 from 2.2 to 4 display pixels per line; on big pictures (5 to 9 pixels
    /// per line, e.g. fullscreen) it grows to 0.55 and the slot gaps darken from 0.55 to 0.25, so the phosphor triads
    /// show up close as on a real tube.
    /// Keep in step with Crt.hlsl.</summary>
    static double MaskK(double linePx) => 0.30 * Smooth(2.2, 4.0, linePx) + 0.25 * Smooth(5.0, 9.0, linePx);

    static double Smooth(double e0, double e1, double x) { var t = Math.Clamp((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Draws the tube into px (premultiplied BGRA, w x h device pixels). glass: draw the black glass
    /// and its reflection (screen only, Dev, fullscreen); false over the TV art, which has its own.</summary>
    public static void Render(int[] px, int w, int h, bool glass)
    {
        Prepare();
        var st = State(Now - pwT0);
        if (!st.Visible || mips.Count == 0)
        {
            if (!glass) { Array.Fill(px, 0); return; }
            Geometry(w, h, new PState(1, 1, 0, 0, true), true);
            Parallel.For(0, h, y => { for (var x = 0; x < w; x++) px[y * w + x] = Glass(0, 0, 0, gR[y * w + x]); });
            return;
        }
        Geometry(w, h, st, glass);
        double linePx = h / (double)SH * st.Sy;
        bool squeezed = linePx < 1.5;
        var look = Look();
        BuildBeam(Smooth(1.6, 3.2, linePx) * look.scan);
        float maskK = (float)Math.Min(0.9, MaskK(linePx) * look.mask), slotV = (float)(0.55 + (0.25 - 0.55) * Smooth(5.0, 9.0, linePx));
        float maskNorm = 1 - maskK + maskK * (3 + slotV) / 12;
        float mOff = (1 - maskK) / maskNorm, mOn = (1 - maskK + maskK) / maskNorm, mSlot = (1 - maskK + maskK * slotV) / maskNorm;
        double lod = Math.Log2(Math.Max(1, 1.5 / linePx)), time = Now / 1000;
        int sub = Sub;
        double beamPos = Beam;
        Parallel.For(0, h, y =>
        {
            int yb = h - 1 - y;                                       // gl_FragCoord.y counts from the bottom
            var age = beamPos - (y + 0.5) / h; age -= Math.Floor(age);  // refreshes since the beam passed this line
            float bandK = (float)Math.Floor(age * sub);
            for (var x = 0; x < w; x++)
            {
                var p = y * w + x;
                float k = gK[p], hk = gH[p];
                if (k <= 0 && hk < 1e-4f) { px[p] = glass ? Glass(0, 0, 0, gR[p]) : 0; continue; }
                float su = gU[p], sv = gV[p], r = 0, g = 0, b = 0;
                if (k > 0)
                {
                    if (squeezed)
                    {                                                 // squeezed raster: the lines merge
                        Tex(su / SW, sv / SH, lod, out var tr, out var tg, out var tb);
                        r = ToLin(tr); g = ToLin(tg); b = ToLin(tb);
                    }
                    else
                    {                                                 // the beam: spots of the lines above and below
                        int n = (int)MathF.Floor((su + PAD) * SUB);
                        if (n >= 0 && n < SXN)
                        {
                            float t = sv - 0.5f;
                            int j0 = (int)MathF.Floor(t);
                            float d0 = t - j0;
                            for (var kk = -1; kk <= 2; kk++)
                            {
                                int j = j0 + kk;
                                if ((uint)j >= SH) continue;
                                int di = (int)((d0 - kk + 2) * DQ + 0.5f), o = (j * SXN + n) * 3;
                                r += lines[o] * beamLut[lineQ[o] * DN + di];
                                g += lines[o + 1] * beamLut[lineQ[o + 1] * DN + di];
                                b += lines[o + 2] * beamLut[lineQ[o + 2] * DN + di];
                            }
                        }
                    }
                    if (maskK > 0)
                    {                                                 // the phosphor: slot mask, alternate triads staggered
                        int ch = x % 3;
                        float on = ((yb + (x / 3 % 2) * 2) & 3) == 0 ? mSlot : mOn;
                        r *= ch == 0 ? on : mOff; g *= ch == 1 ? on : mOff; b *= ch == 2 ? on : mOff;
                    }
                    r *= k; g *= k; b *= k;
                }
                if (hk >= 1e-4f)
                {                                                     // halation: light scattered in the glass
                    float hx = Math.Clamp(su - 0.5f, 0, SW - 1), hy = Math.Clamp(sv - 0.5f, 0, SH - 1);
                    int x0 = Math.Min((int)hx, SW - 2), y0 = Math.Min((int)hy, SH - 2);
                    float fx = hx - x0, fy = hy - y0;
                    int i00 = (y0 * SW + x0) * 3, i01 = i00 + SW * 3;
                    for (var c = 0; c < 3; c++)
                    {
                        float top = halo[i00 + c] + (halo[i00 + 3 + c] - halo[i00 + c]) * fx, bot = halo[i01 + c] + (halo[i01 + 3 + c] - halo[i01 + c]) * fx;
                        var v = (top + (bot - top) * fy) * hk;
                        if (c == 0) r += v; else if (c == 1) g += v; else b += v;
                    }
                }
                if (st.Deg > 0)
                {                                                     // degauss: the colour purity swims after switching on
                    double cx0 = (x + 0.5) / w * 2 - 1, cy0 = (y + 0.5) / h * 2 - 1;
                    double cx = cx0 * (1 + 0.030 * look.curv * cy0 * cy0), cy = cy0 * (1 + 0.042 * look.curv * cx0 * cx0);
                    double wx = Math.Sin(cx * 3.1 + time * 17) * st.Deg, wy = Math.Sin(cy * 2.3 + time * 23) * st.Deg;
                    r *= (float)(1 + 0.35 * wx); g *= (float)(1 - 0.25 * wy); b *= (float)(1 + 0.3 * (wy - wx));
                }
                if (sub > 1)
                {                                                     // refresh: the band the beam lit, fading behind it
                    r = Math.Clamp(r * sub - bandK, 0, 1); g = Math.Clamp(g * sub - bandK, 0, 1); b = Math.Clamp(b * sub - bandK, 0, 1);
                }
                px[p] = glass ? Glass(Gam(r), Gam(g), Gam(b), gR[p]) : Light(Gam(r), Gam(g), Gam(b));
            }
        });
    }

    // premultiplied: light over the tube (alpha = the brightest channel)
    static int Light(int r, int g, int b) => (Math.Max(r, Math.Max(g, b)) << 24) | (r << 16) | (g << 8) | b;
    // on the glass: phosphor is grey, not black, plus the window reflection, under the light
    static int Glass(int r, int g, int b, float refl)
    {
        var inv = 255 - Math.Max(r, Math.Max(g, b));
        r += (int)((0.010f + 0.030f * refl) * inv); g += (int)((0.011f + 0.032f * refl) * inv); b += (int)((0.014f + 0.038f * refl) * inv);
        return unchecked((int)0xFF000000) | (Math.Min(255, r) << 16) | (Math.Min(255, g) << 8) | Math.Min(255, b);
    }
}
