using static Mico.Core.Hw;

namespace Mico.Core;

/// <summary>Sound channel registers as the video/audio side sees them (= MICO.sound(i) in mico.js).</summary>
public readonly record struct SoundChannel(int Note, int Vol, int Wave);

/// <summary>Resource usage for the developer panel (= MICO.stats() in mico.js); costs the cartridge nothing.</summary>
public sealed record Stats(
    int Cycles, int PeakCycles, bool Overrun, int RamUsed, int Stack, int Rom,
    int Sprites, int PeakSprites, int Sprites16, int SpritesBehind, int SpritesFlipped, int SpritesFx,
    int LineUnits, int PeakLineUnits, int OverflowLines, int OverflowFrames, int Sound, int Raster,
    int Tiles, int TilesMain, int TilesHud, int PeakTiles,
    int Cells, int FlipH, int FlipV, int FlipHV, int PageCells, int PalCells, int AttrCells, int Palettes,
    int Rows, int PeakRows, int RowsUsed);

/// <summary>
/// The MICO machine: CPU + memory + video + sound registers. A line-by-line port of class MICO in mico.js,
/// which stays the reference: any behaviour difference is a bug here (Mico.Verify checks frame by frame).
/// Screen pixels are 0xAARRGGBB (Hw.PALETTE_ARGB).
/// </summary>
public sealed class Machine
{
    // ---- Boot ROM: the console's own logo (costs no cartridge bytes) ----
    static readonly int[][] BOOT_GLYPHS =
    [
        [0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11],   // M
        [0x1C, 0x08, 0x08, 0x08, 0x08, 0x08, 0x1C],   // I (3 wide)
        [0x0F, 0x10, 0x10, 0x10, 0x10, 0x10, 0x0F],   // C
        [0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],   // O
    ];
    static readonly int[] BOOT_WIDTHS = [5, 3, 5, 5];
    static readonly int[] MODE_CYC = [2, 2, 3, 4, 4, 5, 5, 6];   // 0 imp, 1 imm, 2 zp, 3 zp,X, 4 abs, 5 abs,X, 6 abs,Y, 7 (zp),Y
    static readonly Dictionary<char, int> LOCK_FONT = new()
    {
        ['D'] = 0x6B6E, ['M'] = 0x5F6D, ['V'] = 0x5B6A, ['A'] = 0x7BED, ['C'] = 0x7927, ['E'] = 0x79E7, ['I'] = 0x7497,
        ['L'] = 0x4927, ['N'] = 0x6B6D, ['O'] = 0x7B6F, ['P'] = 0x7BE4, ['R'] = 0x7BF5, ['S'] = 0x79CF, ['T'] = 0x7492,
    };
    const int BOOT_SLIDE = 40, BOOT_HOLD = 86, BOOT_END = 96, BOOT_Y = 60;
    static readonly int[] BOOT_RAMP = [7 * 5 + 4 + 4, 7 * 5 + 3 + 4, 8 * 5 + 3 + 4, 9 * 5 + 3 + 4, 9 * 5 + 2 + 4, 10 * 5 + 2 + 4, 10 * 5 + 1 + 4];

    public readonly byte[] Mem = new byte[MEM_SIZE];
    public byte[] Rom { get; private set; } = [];
    public readonly uint[] Screen = new uint[W * H];

    // renderer scratch (not part of the hardware)
    readonly uint[] cols = new uint[16];
    readonly byte[] bgv = new byte[W];
    readonly byte[] claim = new byte[W];
    readonly int[] sprList = new int[SPR_COUNT];

    /// <summary>Pad bits: 1 left, 2 right, 4 up, 8 down, 16 A, 32 B.</summary>
    public int Buttons;

    // CPU
    public int A, X, Y, SP, PC, FZ, FN, FC;
    public int Frame;
    int debt;
    bool waiting;
    public string? Error { get; private set; }
    public int LastCycles { get; private set; }
    public bool Overrun { get; private set; }
    int rng;
    byte[] decayCnt = new byte[SND_COUNT];
    int bootT;
    bool bootSkip;
    public bool Licensed { get; private set; }
    public bool Halted { get; private set; }
    public bool Pirate { get; private set; }
    public bool DevBoot { get; private set; }
    int lockT, glitch;

    // resource metrics (developer panel; not part of the hardware)
    byte[] ramTouched = new byte[RAM_END];
    public int RamUsed { get; private set; }
    public int MinSp { get; private set; }
    public int PeakCycles { get; private set; }
    int peakSprites, peakLineUnits, overflowFrames, peakTiles, peakRows;
    readonly byte[] seenMain = new byte[NT_COLS * NT_ROWS];
    readonly byte[] seenHud = new byte[NT_COLS * NT_ROWS];
    int lineUnits, overflowLines;
    uint sprDrawn;

    public Machine() => Reset();

    public bool Booting => bootT >= 0;

    public void Load(byte[] rom)
    {
        if (rom.Length > ROM_SIZE) throw new ArgumentException($"Cartridge too large: {rom.Length} > {ROM_SIZE} bytes");
        Rom = (byte[])rom.Clone();
        Reset();
    }

    public void Reset()
    {
        var m = Mem;
        Array.Clear(m);
        Rom.CopyTo(m, ROM);
        m[IO + R_PAL + 0] = 0; m[IO + R_PAL + 1] = 1; m[IO + R_PAL + 2] = 2; m[IO + R_PAL + 3] = 3;
        m[IO + R_SPAL + 0] = 0; m[IO + R_SPAL + 1] = 2; m[IO + R_SPAL + 2] = 3;
        m[IO + R_CHR] = m[IO + R_CHRHUD] = 0x18;   // $0600: empty region (always reads 0)
        m[IO + R_SPAL + 3] = 0; m[IO + R_SPAL + 4] = 2; m[IO + R_SPAL + 5] = 3;
        A = 0; X = 0; Y = 0; SP = 0xFF; PC = ROM;
        FZ = 0; FN = 0; FC = 0;
        Frame = 0; debt = 0; waiting = false; Error = null;
        LastCycles = 0; Overrun = false; rng = 0xACE1;
        decayCnt = new byte[SND_COUNT];
        bootT = -1; bootSkip = false;
        Licensed = true; Halted = false; Pirate = false; DevBoot = false;
        ramTouched = new byte[RAM_END];
        RamUsed = 0; MinSp = 0xFF; PeakCycles = 0;
        peakSprites = 0; peakLineUnits = 0; overflowFrames = 0; peakTiles = 0; peakRows = 0;
        Array.Clear(seenMain); Array.Clear(seenHud);
        lineUnits = 0; overflowLines = 0; sprDrawn = 0;
    }

    // ---------------------------------------------------------------- stats

    public Stats GetStats()
    {
        var m = Mem;
        int spr = 0, snd = 0, ras = 0, flipped = 0, behind = 0, big = 0, fx = 0;
        for (var s = 0; s < SPR_COUNT; s++)
        {
            var a = m[IO + R_SPR + s * SPR_STRIDE + 2];
            if ((a & SA_ON) == 0) continue;
            spr++;
            if ((a & SA_16) != 0) big++;
            if ((a & SA_BEHIND) != 0) behind++;
            var drawn = ((sprDrawn >> s) & 1) != 0;
            if ((a & (SA_FLIPX | SA_FLIPY)) != 0 && drawn) flipped++;
            if ((a & (SA_FLIPX | SA_FLIPY | SA_BEHIND)) != 0 && drawn) fx++;
        }
        for (var i = 0; i < SND_COUNT; i++) { var b = IO + R_SND + i * SND_STRIDE; if ((m[b] & 63) != 0 && (m[b + 1] & 15) != 0) snd++; }
        for (var y = 0; y < H; y++) if (m[RASTER + y] != 0) ras++;
        var tm = new byte[256]; var th = new byte[256]; var rowShown = new byte[NT_ROWS]; var pals = new int[4];
        int tilesMain = 0, tilesHud = 0, cells = 0, flipH = 0, flipV = 0, flipHV = 0, pageCells = 0, palCells = 0, attrCells = 0;
        for (var i = 0; i < NT_COLS * NT_ROWS; i++)
        {
            var sm = seenMain[i]; var sh = seenHud[i];
            if (sm == 0 && sh == 0) continue;
            int e = m[NT + i], at = m[ATTR + i], t = ((at & 3) << 6) | (e & 63);
            if (sm != 0 && tm[t] == 0) { tm[t] = 1; tilesMain++; }
            if (sh != 0 && th[t] == 0) { th[t] = 1; tilesHud++; }
            cells++;
            rowShown[i >> 5] = 1;
            var f = e & 0xC0;
            if (f == 0x40) flipH++; else if (f == 0x80) flipV++; else if (f == 0xC0) flipHV++;
            if ((at & 3) != 0) pageCells++;
            if ((at & 0x0C) != 0) palCells++;
            if ((at & 0x0F) != 0) attrCells++;
            pals[(at >> 2) & 3] = 1;
        }
        int rows = 0, rowsUsed = 0;
        for (var r = 0; r < NT_ROWS; r++)
        {
            if (rowShown[r] != 0) rows++;
            for (var c = 0; c < NT_COLS; c++) if (m[NT + r * NT_COLS + c] != 0 || m[ATTR + r * NT_COLS + c] != 0) { rowsUsed++; break; }
        }
        var tiles = tilesMain + tilesHud;
        if (m[IO + R_CHR] == m[IO + R_CHRHUD]) { tiles = 0; for (var t = 0; t < 256; t++) if (tm[t] != 0 || th[t] != 0) tiles++; }
        if (spr > peakSprites) peakSprites = spr;
        if (tilesMain > peakTiles) peakTiles = tilesMain;
        if (rows > peakRows) peakRows = rows;
        return new Stats(LastCycles, PeakCycles, Overrun, RamUsed, 0xFF - MinSp, Rom.Length,
            spr, peakSprites, big, behind, flipped, fx, lineUnits, peakLineUnits, overflowLines, overflowFrames, snd, ras,
            tiles, tilesMain, tilesHud, peakTiles, cells, flipH, flipV, flipHV, pageCells, palCells, attrCells, pals[1] + pals[2] + pals[3],
            rows, peakRows, rowsUsed);
    }

    // ---------------------------------------------------------------- boot

    /// <summary>
    /// Starts the boot screen. Dev mode (a build from the editor) runs any cartridge, licensed or not,
    /// and marks the boot with DEV MODE. On the console itself (Home / Library) a cartridge needs a license.
    /// </summary>
    public void StartBoot(bool dev = false)
    {
        Reset(); bootT = 0;
        var st = License.State(Rom);
        DevBoot = dev && st != "ok";
        Licensed = st == "ok" || DevBoot; Pirate = !DevBoot && st == "pirate";
        lockT = 0; glitch = 0x5EED;
    }

    void Put(int x, int y, uint c) { if (x >= 0 && x < W && y >= 0 && y < H) Screen[y * W + x] = c; }

    void BootFrame()
    {
        // skipped by pressing and releasing a button (waits for the release so the game doesn't see that press)
        if (!Licensed)
        {
            // unlicensed cartridge: the logo slides in and stops silently in the middle
            if (bootT < BOOT_SLIDE) bootT++;
            else Halted = true;
        }
        else if (Buttons != 0) bootSkip = true;
        else if (bootSkip && bootT > 4) bootT = BOOT_END;
        var t = Licensed ? bootT++ : bootT;
        var m = Mem;
        if (t >= BOOT_END) { var dev = DevBoot; Reset(); DevBoot = dev; Render(); return; }
        void Snd(int ch, int note, int vol, int wave, int dec)
        {
            var b = IO + R_SND + ch * SND_STRIDE;
            m[b] = (byte)note; m[b + 1] = (byte)vol; m[b + 2] = (byte)wave; m[b + 3] = (byte)dec; decayCnt[ch] = 0;
        }
        if (t == BOOT_SLIDE && Licensed) Snd(0, 44, 11, 0, 0);
        if (t == BOOT_SLIDE + 2) { Snd(0, 49, 15, 0, 3); Snd(1, 37, 12, 1, 3); }
        TickSound();
        var P = PALETTE_ARGB;
        Array.Fill(Screen, P[0]);
        var ly = t < BOOT_SLIDE ? (int)JsRound(-24 + (BOOT_Y + 24) * (double)t / BOOT_SLIDE) : BOOT_Y;
        var fade = t > BOOT_HOLD ? (t - BOOT_HOLD) >> 1 : 0;
        var shine = t >= BOOT_SLIDE && Licensed ? (t - BOOT_SLIDE) * 6 - 10 : -99;
        var lw = 0;
        for (var i = 0; i < 4; i++) lw += BOOT_WIDTHS[i] * 3 + (i != 0 ? 3 : 0);
        var lx = (W - lw) >> 1;
        uint Shade(int idx)
        {
            if (idx < 4) return fade != 0 ? (idx - fade > 0 ? P[idx - fade] : P[0]) : P[idx];
            var l = ((idx - 4) % 5) - fade;
            return l < 0 ? P[0] : P[idx - fade];
        }
        for (var pass = 0; pass < 2; pass++)
        {
            var gx = lx;
            for (var g = 0; g < 4; g++)
            {
                var rows = BOOT_GLYPHS[g]; var w = BOOT_WIDTHS[g];
                for (var r = 0; r < 7; r++)
                    for (var c = 0; c < w; c++)
                    {
                        if (((rows[r] >> (4 - c)) & 1) == 0) continue;
                        for (var dy = 0; dy < 3; dy++)
                            for (var dx = 0; dx < 3; dx++)
                            {
                                int x = gx + c * 3 + dx, y = ly + r * 3 + dy;
                                if (pass == 0) { Put(x + 1, y + 1, Shade(1)); continue; }
                                var d = (x - lx) - (y - ly);
                                var lit = d >= shine && d < shine + 5 && fade == 0;
                                Put(x, y, lit ? P[3] : Shade(BOOT_RAMP[r]));
                            }
                    }
                gx += w * 3 + 3;
            }
        }
        if (t >= BOOT_SLIDE && Licensed)
        {
            var half = Math.Min(lw >> 1, (t - BOOT_SLIDE) * 4);
            for (var x = -half; x < half; x++) Put((W >> 1) + x, BOOT_Y + 25, Shade(2));
        }
        if (Halted) LockScreen(P);
        else if (DevBoot && t >= BOOT_SLIDE && fade == 0) LockText("DEV MODE", BOOT_Y + 32, 2, P[4 + 2 * 5 + 3]);
        LastCycles = 0;
        Overrun = false;
    }

    void LockText(string str, int y, int sc, uint col)
    {
        var x0 = (W - (str.Length * 4 - 1) * sc) >> 1;
        for (var k = 0; k < str.Length; k++)
        {
            if (!LOCK_FONT.TryGetValue(str[k], out var g)) continue;
            for (var r = 0; r < 5; r++)
                for (var c = 0; c < 3; c++)
                    if (((g >> (14 - r * 3 - c)) & 1) != 0)
                        for (var dy = 0; dy < sc; dy++)
                            for (var dx = 0; dx < sc; dx++) Put(x0 + (k * 4 + c) * sc + dx, y + r * sc + dy, col);
        }
    }

    int GlitchRnd()
    {
        var s = glitch; s ^= s << 7; s &= 0xFFFF; s ^= s >> 9; s ^= s << 8; s &= 0xFFFF;
        glitch = s != 0 ? s : 1;
        return s;
    }

    // Lockout screens over the frozen logo. NO LICENSE blinks in; PIRATE tears the picture with a noise buzz.
    void LockScreen(uint[] P)
    {
        var t = lockT++; var scr = Screen;
        if (!Pirate)
        {
            if (t > 20 && (t < 60 || ((t >> 4) & 1) != 0)) LockText("NO LICENSE", BOOT_Y + 40, 2, P[3]);
            return;
        }
        var m = Mem; var b = IO + R_SND;
        if (t % 6 == 0) { m[b] = (byte)(2 + (GlitchRnd() & 7)); m[b + 1] = 9; m[b + 2] = 2; m[b + 3] = 2; decayCnt[0] = 0; }
        if (((t >> 2) % 5) != 0)
        {
            uint red = P[4 + 0 * 5 + 3], dark = P[4 + 0 * 5 + 0];
            LockText("PIRATE", BOOT_Y + 37, 4, dark);
            LockText("PIRATE", BOOT_Y + 36, 4, red);
        }
        var row = new uint[W];
        for (var y = 0; y < H;)
        {
            int h = 2 + (GlitchRnd() & 7), kind = GlitchRnd() & 7;
            var calm = ((t >> 4) & 3) == 1;
            int sh = calm ? (kind == 0 ? (GlitchRnd() % 5) - 2 : 0) : kind < 3 ? (GlitchRnd() % 49) - 24 : kind < 5 ? (GlitchRnd() % 7) - 3 : 0;
            uint bar = !calm && kind == 7 && (GlitchRnd() & 1) != 0 ? P[4 + (GlitchRnd() % 12) * 5 + 2] : 0;
            for (var yy = y; yy < y + h && yy < H; yy++)
            {
                if (bar != 0 && yy == y) { Array.Fill(scr, bar, yy * W, W); continue; }
                if (sh == 0) continue;
                for (var x = 0; x < W; x++) row[x] = scr[yy * W + ((x - sh + W) % W)];
                row.CopyTo(scr, yy * W);
            }
            y += h;
        }
        for (var k = 0; k < 60; k++) { var v = GlitchRnd(); Put(v % W, (v >> 8) % H, P[GlitchRnd() & 3]); }
    }

    // ---------------------------------------------------------------- memory

    public int Read(int addr)
    {
        addr &= ADDR_MASK;
        if ((addr & 0xFF00) == IO)
        {
            var r = addr & 0xFF;
            if (r == R_BTN) return Buttons & 0xFF;
            if (r == R_FRAME) return Frame & 0xFF;
            if (r == R_RND)
            {
                var s = rng;
                s ^= s << 7; s &= 0xFFFF;
                s ^= s >> 9;
                s ^= s << 8; s &= 0xFFFF;
                rng = s != 0 ? s : 1;
                return s & 0xFF;
            }
        }
        return Mem[addr];
    }

    public void Write(int addr, int v)
    {
        addr &= ADDR_MASK;
        // writable: RAM, I/O, raster table, name table + attributes. Everything else (gaps, ROM) is ignored.
        if (addr < RAM_END && ramTouched[addr] == 0 && (addr & 0xFF00) != 0x0100) { ramTouched[addr] = 1; RamUsed++; }
        if (addr < RAM_END || (addr >= IO && addr < RASTER + 0x100) || (addr >= NT && addr < SCREEN_END))
            Mem[addr] = (byte)v;
    }

    int Fetch() { var v = Mem[PC]; PC = (PC + 1) & ADDR_MASK; return v; }
    int Fetch16() { var lo = Fetch(); return lo | (Fetch() << 8); }
    void Push(int v) { Mem[0x100 | SP] = (byte)v; SP = (SP - 1) & 0xFF; if (SP < MinSp) MinSp = SP; }
    int Pull() { SP = (SP + 1) & 0xFF; return Mem[0x100 | SP]; }
    int Zn(int v) { FZ = v == 0 ? 1 : 0; FN = v >> 7; return v; }

    int Ea(int m)
    {
        switch (m)
        {
            case 2: return Fetch();
            case 3: return (Fetch() + X) & 0xFF;
            case 4: return Fetch16();
            case 5: return (Fetch16() + X) & ADDR_MASK;
            case 6: return (Fetch16() + Y) & ADDR_MASK;
            case 7:
                {
                    var z = Fetch();
                    var p = Mem[z] | (Mem[(z + 1) & 0xFF] << 8);
                    return (p + Y) & ADDR_MASK;
                }
        }
        return -1;
    }

    int Operand(int m) => m == 1 ? Fetch() : Read(Ea(m));

    int Fault(string msg, int at) { Error = $"{msg} @ ${at:X4}"; return 0; }

    /// <summary>Executes one instruction, returns the cycles spent.</summary>
    public int Step()
    {
        var at = PC;
        var op = Fetch();
        int g = op >> 3, m = op & 7, v, t;
        switch (g)
        {
            case 0: // MISC1
                switch (m)
                {
                    case 0: return 2;                                         // NOP
                    case 1: waiting = true; return 2;                         // HLT
                    case 2: { var lo = Pull(); PC = (lo | (Pull() << 8)) & ADDR_MASK; return 6; } // RTS
                    case 3: FC = 0; return 2;                                 // CLC
                    case 4: FC = 1; return 2;                                 // SEC
                    case 5: Push(A); return 3;                                // PHA
                    case 6: A = Zn(Pull()); return 4;                         // PLA
                    case 7: return Fault("BRK", at);                          // BRK
                }
                break;
            case 1: // MISC2
                switch (m)
                {
                    case 0: X = Zn(A); return 2;                              // TAX
                    case 1: A = Zn(X); return 2;                              // TXA
                    case 2: Y = Zn(A); return 2;                              // TAY
                    case 3: A = Zn(Y); return 2;                              // TYA
                    case 4: X = Zn((X + 1) & 0xFF); return 2;                 // INX
                    case 5: X = Zn((X - 1) & 0xFF); return 2;                 // DEX
                    case 6: Y = Zn((Y + 1) & 0xFF); return 2;                 // INY
                    case 7: Y = Zn((Y - 1) & 0xFF); return 2;                 // DEY
                }
                break;
            case 2: // Branch
                {
                    var rel = Fetch();
                    bool take;
                    switch (m)
                    {
                        case 0: take = true; break;           // BRA
                        case 1: take = FZ == 1; break;        // BEQ
                        case 2: take = FZ == 0; break;        // BNE
                        case 3: take = FC == 1; break;        // BCS
                        case 4: take = FC == 0; break;        // BCC
                        case 5: take = FN == 1; break;        // BMI
                        case 6: take = FN == 0; break;        // BPL
                        default: return Fault("Invalid instruction", at);
                    }
                    if (take) { PC = (PC + ((rel ^ 0x80) - 0x80)) & ADDR_MASK; return 3; }
                    return 2;
                }
            case 3: if (m == 0) break; A = Zn(Operand(m)); return MODE_CYC[m];   // LDA
            case 4: if (m == 0) break; X = Zn(Operand(m)); return MODE_CYC[m];   // LDX
            case 5: if (m == 0) break; Y = Zn(Operand(m)); return MODE_CYC[m];   // LDY
            case 6: if (m < 2) break; Write(Ea(m), A); return MODE_CYC[m];       // STA
            case 7: if (m < 2) break; Write(Ea(m), X); return MODE_CYC[m];       // STX
            case 8: if (m < 2) break; Write(Ea(m), Y); return MODE_CYC[m];       // STY
            case 9: // ADC
                if (m == 0) break;
                t = A + Operand(m) + FC;
                FC = t > 0xFF ? 1 : 0; A = Zn(t & 0xFF); return MODE_CYC[m];
            case 10: // SBC
                if (m == 0) break;
                t = A - Operand(m) - (1 - FC);
                FC = t >= 0 ? 1 : 0; A = Zn(t & 0xFF); return MODE_CYC[m];
            case 11: if (m == 0) break; A = Zn(A & Operand(m)); return MODE_CYC[m];   // AND
            case 12: if (m == 0) break; A = Zn(A | Operand(m)); return MODE_CYC[m];   // ORA
            case 13: if (m == 0) break; A = Zn(A ^ Operand(m)); return MODE_CYC[m];   // EOR
            case 14: case 15: case 16: // CMP CPX CPY
                {
                    if (m == 0) break;
                    var r = g == 14 ? A : g == 15 ? X : Y;
                    v = Operand(m);
                    FC = r >= v ? 1 : 0; Zn((r - v) & 0xFF); return MODE_CYC[m];
                }
            case 17: case 18: case 19: case 20: case 21: case 22: // INC DEC ASL LSR ROL ROR
                {
                    if (m == 1) break;
                    var addr = -1;
                    if (m == 0) v = A; else { addr = Ea(m); v = Read(addr); }
                    switch (g)
                    {
                        case 17: v = (v + 1) & 0xFF; break;
                        case 18: v = (v - 1) & 0xFF; break;
                        case 19: FC = v >> 7; v = (v << 1) & 0xFF; break;
                        case 20: FC = v & 1; v >>= 1; break;
                        case 21: t = v >> 7; v = ((v << 1) | FC) & 0xFF; FC = t; break;
                        case 22: t = v & 1; v = (v >> 1) | (FC << 7); FC = t; break;
                    }
                    Zn(v);
                    if (m == 0) { A = v; return 2; }
                    Write(addr, v); return MODE_CYC[m] + 2;
                }
            case 23: // JMP
                if (m == 4) { PC = Fetch16() & ADDR_MASK; return 3; }
                if (m == 2) { var z = Fetch(); PC = (Mem[z] | (Mem[(z + 1) & 0xFF] << 8)) & ADDR_MASK; return 5; }
                break;
            case 24: // JSR
                if (m != 4) break;
                v = Fetch16();
                Push(PC >> 8); Push(PC & 0xFF);
                PC = v & ADDR_MASK; return 6;
            case 25: // MISC3
                switch (m)
                {
                    case 0: Push(X); return 3;                 // PHX
                    case 1: X = Zn(Pull()); return 4;          // PLX
                    case 2: Push(Y); return 3;                 // PHY
                    case 3: Y = Zn(Pull()); return 4;          // PLY
                    case 4: X = Zn(SP); return 2;              // TSX
                    case 5: SP = X; return 2;                  // TXS
                }
                break;
            case 26: // BIT
                if (m == 0) break;
                v = Operand(m);
                FZ = (A & v) == 0 ? 1 : 0; FN = v >> 7; return MODE_CYC[m];
        }
        return Fault("Invalid instruction", at);
    }

    // ---------------------------------------------------------------- frame

    /// <summary>Runs one frame: CPU budget, sound decay, video.</summary>
    public void RunFrame()
    {
        if (bootT >= 0) { BootFrame(); return; }
        if (Error != null) { Render(); return; }
        var c = debt;
        waiting = false;
        while (c < CYCLES_PER_FRAME && !waiting && Error == null) c += Step();
        if (waiting) { LastCycles = c; debt = 0; Overrun = false; }
        else
        {
            LastCycles = CYCLES_PER_FRAME;
            debt = Math.Max(0, c - CYCLES_PER_FRAME);
            Overrun = true;            // didn't reach HLT in time: the game slows down
        }
        if (LastCycles > PeakCycles) PeakCycles = LastCycles;
        Frame++;
        TickSound();
        Render();
    }

    void TickSound()
    {
        for (var i = 0; i < SND_COUNT; i++)
        {
            var b = IO + R_SND + i * SND_STRIDE;
            var dec = Mem[b + 3];
            if (dec == 0 || Mem[b + 1] == 0) { decayCnt[i] = 0; continue; }
            if (++decayCnt[i] >= dec) { decayCnt[i] = 0; Mem[b + 1]--; }
        }
    }

    public SoundChannel Sound(int i)
    {
        var b = IO + R_SND + i * SND_STRIDE;
        return new SoundChannel(Mem[b] & 63, Mem[b + 1] & 15, Mem[b + 2] & 3);
    }

    public void Render()
    {
        var m = Mem; var scr = Screen; var P = PALETTE_ARGB;
        Span<int> pal = [m[IO + R_PAL] & 63, m[IO + R_PAL + 1] & 63, m[IO + R_PAL + 2] & 63, m[IO + R_PAL + 3] & 63];
        for (var p = 1; p < 4; p++) for (var v = 1; v < 4; v++) cols[p * 4 + v] = P[m[IO + R_BPAL + (p - 1) * 3 + v - 1] & 63];
        int scx = m[IO + R_SCX], scy = m[IO + R_SCY] % NT_H, split = m[IO + R_SPLIT];
        var maskL = (m[IO + R_CTRL] & CTRL_MASKL) != 0;
        int chrMain = m[IO + R_CHR] << 6, chrHud = m[IO + R_CHRHUD] << 6;
        Array.Clear(seenMain); Array.Clear(seenHud);
        var nspr = 0;
        for (var s = 0; s < SPR_COUNT; s++) if ((m[IO + R_SPR + s * SPR_STRIDE + 2] & SA_ON) != 0) sprList[nspr++] = s;
        uint[] sp0 = [0, P[m[IO + R_SPAL] & 63], P[m[IO + R_SPAL + 1] & 63], P[m[IO + R_SPAL + 2] & 63]];
        uint[] sp1 = [0, P[m[IO + R_SPAL + 3] & 63], P[m[IO + R_SPAL + 4] & 63], P[m[IO + R_SPAL + 5] & 63]];
        int hit0 = 0, maxUnits = 0, overLines = 0;
        uint drawn = 0;
        for (var y = 0; y < H; y++)
        {
            int e = m[RASTER + y];
            if (e != 0) pal[e >> 6] = e & 63;      // per-line palette change ($00 = no change)
            var c0 = P[pal[0]];
            cols[0] = cols[4] = cols[8] = cols[12] = c0;
            cols[1] = P[pal[1]]; cols[2] = P[pal[2]]; cols[3] = P[pal[3]];
            var scrolled = y >= split;
            var fy = scrolled ? (y + scy) % NT_H : y;
            var chr = scrolled ? chrMain : chrHud;
            var seen = scrolled ? seenMain : seenHud;
            int rowBase = (fy >> 3) * NT_COLS, ty = fy & 7, o = y * W;
            // background, one tile cell at a time
            int x = 0, fx = scrolled ? scx : 0;
            while (x < W)
            {
                var cell = rowBase + ((fx >> 3) & 31);
                int t = m[NT + cell], at = m[ATTR + cell];
                seen[cell] = 1;
                var ta = chr + (((((at & 3) << 6) | (t & 63)) << 4) + ((t & 0x80) != 0 ? 7 - ty : ty) * 2);
                var word = (m[ta & ADDR_MASK] << 8) | m[(ta + 1) & ADDR_MASK];
                int pb = at & 0x0C, hf = t & 0x40;
                var c = fx & 7;
                var n = Math.Min(8 - c, W - x);
                for (var k = 0; k < n; k++, c++, x++)
                {
                    var v = (word >> (hf != 0 ? c << 1 : 14 - (c << 1))) & 3;
                    bgv[x] = (byte)v;
                    scr[o + x] = cols[pb + v];
                }
                fx += n;
            }
            if (scrolled && maskL) for (var k = 0; k < 8; k++) { bgv[k] = 0; scr[o + k] = c0; }
            // sprites: at most LINE_UNITS units per line (8x8 = 1, 16x16 = 2), lower slot first
            int units = 0; bool dropped = false, claimed = false;
            for (var i = 0; i < nspr; i++)
            {
                int s = sprList[i], b = IO + R_SPR + s * SPR_STRIDE;
                int a = m[b + 2], size = (a & SA_16) != 0 ? 16 : 8;
                var row = (y - m[b + 1]) & 0xFF;
                if (row >= size) continue;
                var need = size >> 3;
                if (units + need > LINE_UNITS) { dropped = true; continue; }
                units += need;
                drawn |= 1u << s;
                if (!claimed) { Array.Clear(claim); claimed = true; }
                int sx = m[b], rb = size >> 2, fxp = a & SA_FLIPX, behind = a & SA_BEHIND;
                var rowAddr = (m[b + 3] | (m[b + 4] << 8)) + ((a & SA_FLIPY) != 0 ? size - 1 - row : row) * rb;
                var pc = (a & SA_PAL1) != 0 ? sp1 : sp0; var s0 = s == 0;
                for (var k = 0; k < size; k++)
                {
                    var px = (sx + k) & 0xFF;
                    if (px >= W) continue;
                    var kk = fxp != 0 ? size - 1 - k : k;
                    var v = (m[(rowAddr + (kk >> 2)) & ADDR_MASK] >> (6 - ((kk & 3) << 1))) & 3;
                    if (v == 0) continue;
                    // sprite 0 hit (NES rule): opaque slot-0 pixel over a non-zero background pixel, also with S_BEHIND
                    if (s0 && bgv[px] != 0) hit0 = STAT_HIT0;
                    if (claim[px] != 0) continue;          // a higher-priority sprite already owns this pixel
                    claim[px] = 1;
                    if (behind != 0 && bgv[px] != 0) continue;  // S_BEHIND: hidden behind non-zero background pixels
                    scr[o + px] = pc[v];
                }
            }
            if (units > maxUnits) maxUnits = units;
            if (dropped) overLines++;
        }
        m[IO + R_STAT] = (byte)((overLines != 0 ? STAT_OVERFLOW : 0) | hit0);
        lineUnits = maxUnits;
        overflowLines = overLines;
        sprDrawn = drawn;
        if (maxUnits > peakLineUnits) peakLineUnits = maxUnits;
        if (overLines != 0) overflowFrames++;
    }
}
