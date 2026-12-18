using System.Text.RegularExpressions;

namespace Mico.Core;

public sealed record AsmError(int Line, string Msg);

/// <summary>Result of Assemble: Rom (Size bytes), Errors (line numbers from 1), user Symbols in definition order.</summary>
public sealed record AsmResult(byte[] Rom, int Size, IReadOnlyList<AsmError> Errors, IReadOnlyList<KeyValuePair<string, long>> Symbols);

/// <summary>
/// MICO two-pass assembler: a line-by-line port of asm.js, which stays the reference (same ROM bytes,
/// same error messages). Values follow JavaScript number rules: bit operators work on 32-bit integers.
/// </summary>
public static class Assembler
{
    const int ROM = 0x2000, ROM_SIZE = 0x2000, ROM_END = ROM + ROM_SIZE;

    static readonly Dictionary<string, int> IMPLIED = new()
    {
        ["NOP"] = 0x00, ["HLT"] = 0x01, ["RTS"] = 0x02, ["CLC"] = 0x03, ["SEC"] = 0x04, ["PHA"] = 0x05, ["PLA"] = 0x06, ["BRK"] = 0x07,
        ["TAX"] = 0x08, ["TXA"] = 0x09, ["TAY"] = 0x0A, ["TYA"] = 0x0B, ["INX"] = 0x0C, ["DEX"] = 0x0D, ["INY"] = 0x0E, ["DEY"] = 0x0F,
        ["PHX"] = 0xC8, ["PLX"] = 0xC9, ["PHY"] = 0xCA, ["PLY"] = 0xCB, ["TSX"] = 0xCC, ["TXS"] = 0xCD,
    };
    static readonly Dictionary<string, int> BRANCH = new() { ["BRA"] = 0, ["BEQ"] = 1, ["BNE"] = 2, ["BCS"] = 3, ["BCC"] = 4, ["BMI"] = 5, ["BPL"] = 6 };
    const int ALL = 0b11111110, STORE = 0b11111100, RMW = 0b11111101;
    static readonly Dictionary<string, (int Grp, int Allowed)> MEMOPS = new()
    {
        ["LDA"] = (3, ALL), ["LDX"] = (4, ALL), ["LDY"] = (5, ALL),
        ["STA"] = (6, STORE), ["STX"] = (7, STORE), ["STY"] = (8, STORE),
        ["ADC"] = (9, ALL), ["SBC"] = (10, ALL), ["AND"] = (11, ALL), ["ORA"] = (12, ALL), ["EOR"] = (13, ALL),
        ["CMP"] = (14, ALL), ["CPX"] = (15, ALL), ["CPY"] = (16, ALL),
        ["INC"] = (17, RMW), ["DEC"] = (18, RMW), ["ASL"] = (19, RMW), ["LSR"] = (20, RMW), ["ROL"] = (21, RMW), ["ROR"] = (22, RMW),
        ["JMP"] = (23, 0b00010100), ["JSR"] = (24, 0b00010000), ["BIT"] = (26, ALL),
    };
    static readonly string[] MODE_NAME = ["A/implied", "#immediate", "zp", "zp,X", "absolute", "absolute,X", "absolute,Y", "(zp),Y"];
    static readonly int[] MODE_LEN = [1, 2, 2, 2, 3, 3, 3, 2];

    /// <summary>Built-in symbols (hardware registers), = BUILTIN in asm.js.</summary>
    public static readonly IReadOnlyDictionary<string, long> BUILTIN = BuildBuiltin();

    static Dictionary<string, long> BuildBuiltin()
    {
        var b = new Dictionary<string, long>
        {
            ["BTN"] = 0x0800, ["FRAME"] = 0x0801, ["RND"] = 0x0802,
            ["PAL0"] = 0x0804, ["PAL1"] = 0x0805, ["PAL2"] = 0x0806, ["PAL3"] = 0x0807,
            ["SCX"] = 0x0808, ["SCY"] = 0x0809, ["SPLIT"] = 0x080A, ["CTRL"] = 0x080B,
            ["SPAL0"] = 0x080C, ["SPAL1"] = 0x080F, ["CHR"] = 0x0812, ["CHRHUD"] = 0x0813,
            ["BPAL1"] = 0x0814, ["BPAL2"] = 0x0817, ["BPAL3"] = 0x081A, ["STAT"] = 0x081D,
            ["RASTER"] = 0x0900, ["NT"] = 0x1000, ["NTATTR"] = 0x1300, ["ROM"] = 0x2000,
            ["B_LEFT"] = 1, ["B_RIGHT"] = 2, ["B_UP"] = 4, ["B_DOWN"] = 8, ["B_A"] = 16, ["B_B"] = 32,
            ["S_ON"] = 0x80, ["S_FLIPX"] = 0x40, ["S_FLIPY"] = 0x20, ["S_16"] = 0x10, ["S_BEHIND"] = 0x02, ["S_PAL1"] = 0x01,
            ["C_MASKL"] = 0x01, ["ST_OVER"] = 0x01, ["ST_HIT0"] = 0x02,
            ["W_SQUARE"] = 0, ["W_TRI"] = 1, ["W_NOISE"] = 2, ["W_SAW"] = 3,
        };
        for (var s = 0; s < 32; s++)
        {
            var a = 0x0820 + s * 5;
            b[$"SPR{s}X"] = a; b[$"SPR{s}Y"] = a + 1; b[$"SPR{s}A"] = a + 2; b[$"SPR{s}L"] = a + 3; b[$"SPR{s}H"] = a + 4;
        }
        for (var c = 0; c < 3; c++)
        {
            var a = 0x08C0 + c * 4;
            b[$"SND{c}NOTE"] = a; b[$"SND{c}VOL"] = a + 1; b[$"SND{c}WAVE"] = a + 2; b[$"SND{c}DEC"] = a + 3;
        }
        return b;
    }

    sealed class AsmException(string msg) : Exception(msg);

    // JavaScript helpers: ToInt32, String.prototype.trim, Number#toString(16)
    static long I32(long v) => unchecked((int)v);
    static string JsTrim(string s) => s.Trim().Trim('\uFEFF').Trim();
    static string Hex(long v) => (v < 0 ? "-" : "") + Convert.ToString(Math.Abs(v), 16);

    // ---- Expression evaluator ----
    enum Tk { N, Id, Op }
    readonly record struct Token(Tk T, long N, string S);

    const string W = "[A-Za-z0-9_]";
    static readonly Regex ReHex = new(@"^\$[0-9a-fA-F]+"), ReBin = new("^%[01]+"), ReDec = new("^[0-9]+"),
        ReChr = new(@"^'(\\?.)'"), ReId = new($@"^\.?[A-Za-z_](?:{W}|\.)*"), ReOp = new(@"^(<<|>>|[-+*/&|^~()<>])");

    static long ParseRadix(string digits, int radix)
    {
        double v = 0;
        foreach (var ch in digits) v = v * radix + Convert.ToInt32(ch.ToString(), 16);
        return (long)v;
    }

    static List<Token> Tokenize(string s)
    {
        var toks = new List<Token>();
        var i = 0;
        while (i < s.Length)
        {
            var ch = s[i];
            if (char.IsWhiteSpace(ch) || ch == '\uFEFF') { i++; continue; }
            var rest = s[i..];
            Match mm;
            if ((mm = ReHex.Match(rest)).Success) { toks.Add(new(Tk.N, ParseRadix(mm.Value[1..], 16), mm.Value)); i += mm.Length; continue; }
            if ((mm = ReBin.Match(rest)).Success) { toks.Add(new(Tk.N, ParseRadix(mm.Value[1..], 2), mm.Value)); i += mm.Length; continue; }
            if ((mm = ReDec.Match(rest)).Success) { toks.Add(new(Tk.N, ParseRadix(mm.Value, 10), mm.Value)); i += mm.Length; continue; }
            if ((mm = ReChr.Match(rest)).Success) { toks.Add(new(Tk.N, mm.Groups[1].Value[^1], mm.Value)); i += mm.Length; continue; }
            if ((mm = ReId.Match(rest)).Success) { toks.Add(new(Tk.Id, 0, mm.Value)); i += mm.Length; continue; }
            if ((mm = ReOp.Match(rest)).Success) { toks.Add(new(Tk.Op, 0, mm.Value)); i += mm.Length; continue; }
            throw new AsmException($"Unrecognized character: '{ch}'");
        }
        return toks;
    }

    static readonly string[][] Levels = [["|"], ["^"], ["&"], ["<<", ">>"], ["+", "-"], ["*", "/"]];

    static long Apply(string op, long a, long b) => op switch
    {
        "|" => I32(a) | I32(b),
        "^" => I32(a) ^ I32(b),
        "&" => I32(a) & I32(b),
        "<<" => unchecked((int)I32(a) << (int)(I32(b) & 31)),
        ">>" => (int)I32(a) >> (int)(I32(b) & 31),
        "+" => a + b,
        "-" => a - b,
        "*" => a * b,
        "/" => b == 0 ? throw new AsmException("Division by zero") : a / b,
        _ => throw new InvalidOperationException(op),
    };

    /// <summary>Returns null if the value is unknown (forward references in the first pass).</summary>
    static long? Evaluate(string expr, Func<string, long?> lookup)
    {
        var toks = Tokenize(expr);
        var p = 0;
        bool IsOp(string v) => p < toks.Count && toks[p].T == Tk.Op && toks[p].S == v;
        long? Level(int n)
        {
            if (n == Levels.Length) return Unary();
            var v = Level(n + 1);
            while (p < toks.Count && toks[p].T == Tk.Op && Levels[n].Contains(toks[p].S))
            {
                var op = toks[p++].S;
                var r = Level(n + 1);
                v = v == null || r == null ? null : Apply(op, v.Value, r.Value);
            }
            return v;
        }
        long? Unary()
        {
            if (IsOp("-")) { p++; var v = Unary(); return v == null ? null : -v; }
            if (IsOp("~")) { p++; var v = Unary(); return v == null ? null : ~I32(v.Value) & 0xFFFF; }
            if (IsOp("<")) { p++; var v = Unary(); return v == null ? null : I32(v.Value) & 0xFF; }
            if (IsOp(">")) { p++; var v = Unary(); return v == null ? null : ((int)I32(v.Value) >> 8) & 0xFF; }
            return Atom();
        }
        long? Atom()
        {
            if (p >= toks.Count) { p++; throw new AsmException("Missing expression"); }
            var t = toks[p++];
            if (t.T == Tk.N) return t.N;
            if (t.T == Tk.Id) return lookup(t.S);
            if (t.T == Tk.Op && t.S == "(")
            {
                var v = Level(0);
                if (!IsOp(")")) throw new AsmException("Missing ')'");
                p++;
                return v;
            }
            throw new AsmException($"Unexpected '{t.S}'");
        }
        var result = Level(0);
        if (p < toks.Count) throw new AsmException($"Extra: '{toks[p].S}'");
        return result;
    }

    /// <summary>Strips the comment (;) while respecting quotes.</summary>
    static string StripComment(string line)
    {
        char q = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (q != '\0') { if (c == '\\') i++; else if (c == q) q = '\0'; }
            else if (c == '"' || c == '\'') q = c;
            else if (c == ';') return line[..i];
        }
        return line;
    }

    /// <summary>Split on commas (without breaking quotes/parentheses).</summary>
    static List<string> SplitArgs(string s)
    {
        var o = new List<string>(); var cur = new System.Text.StringBuilder(); char q = '\0'; var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (q != '\0') { cur.Append(c); if (c == '\\') { if (++i < s.Length) cur.Append(s[i]); } else if (c == q) q = '\0'; continue; }
            if (c == '"' || c == '\'') { q = c; cur.Append(c); continue; }
            if (c == '(') depth++;
            if (c == ')') depth--;
            if (c == ',' && depth == 0) { o.Add(JsTrim(cur.ToString())); cur.Clear(); continue; }
            cur.Append(c);
        }
        if (JsTrim(cur.ToString()).Length > 0) o.Add(JsTrim(cur.ToString()));
        return o;
    }

    static readonly Regex ReLabel = new($@"^(\.?[A-Za-z_]{W}*)\s*:"), ReConst = new($@"^([A-Za-z_]{W}*)\s*=\s*([^\n\r\u2028\u2029]+)$"),
        ReWord = new(@"^(\S+)\s*([^\n\r\u2028\u2029]*)$"), ReA = new("^A$", RegexOptions.IgnoreCase),
        ReIndY = new(@"^\(([^\n\r\u2028\u2029]+)\)\s*,\s*[Yy]$"), ReInd = new(@"^\(([^\n\r\u2028\u2029]+)\)$"),
        ReIdx = new(@"^([^\n\r\u2028\u2029]+?)\s*,\s*([XxYy])$"), ReStr = new(@"^""((?:\\[^\n\r\u2028\u2029]|[^""])*)""$"),
        ReUnesc = new(@"\\([^\n\r\u2028\u2029])"), ReWs = new(@"\s+"), ReFull = new("Cartridge full");

    public static AsmResult Assemble(string src)
    {
        var lines = Regex.Split(src, "\r?\n");
        var symbols = new Dictionary<string, long>(BUILTIN);
        var userSyms = new List<string>(); var userSet = new HashSet<string>();
        var modeMemo = new Dictionary<int, int>();
        var errors = new List<AsmError>();
        byte[] rom = [];
        long pc = 0;
        string? scope = null;
        var pass = 0;

        string Qualify(string name)
        {
            if (name.Length > 0 && name[0] == '.')
            {
                if (scope == null) throw new AsmException($"Local label '{name}' cannot be used before a global label");
                return scope + name;
            }
            return name;
        }
        long? Lookup(string name)
        {
            var q = name[0] == '.' ? Qualify(name) : name;
            var up = q.ToUpperInvariant();
            var key = symbols.ContainsKey(q) ? q : symbols.ContainsKey(up) && BUILTIN.ContainsKey(up) ? up : null;
            if (key != null) return symbols[key];
            if (pass == 2) throw new AsmException($"Undefined symbol: {name}");
            return null;
        }
        void Define(string name, long value)
        {
            var q = Qualify(name);
            if (pass == 1)
            {
                if (userSet.Contains(q)) throw new AsmException($"Symbol defined twice: {name}");
                if (BUILTIN.ContainsKey(q.ToUpperInvariant())) throw new AsmException($"'{name}' is a reserved name");
                userSet.Add(q); userSyms.Add(q);
            }
            symbols[q] = value;
        }
        void Emit(long b)
        {
            if (pc >= ROM_END) throw new AsmException("Cartridge full! 8192 byte limit exceeded");
            if (pass == 2) rom[pc - ROM] = (byte)I32(b);
            pc++;
        }
        long Val(string expr, int bytes)
        {
            var v = Evaluate(expr, Lookup);
            if (v == null) return 0;
            if (pass == 2)
            {
                var max = bytes == 1 ? 0xFF : 0xFFFF;
                if (v < -(max + 1) / 2 || v > max) throw new AsmException($"Value does not fit ({bytes} bytes): {v}");
            }
            return I32(v.Value) & (bytes == 1 ? 0xFF : 0xFFFF);
        }

        void Directive(string word, string rest)
        {
            switch (word)
            {
                case ".DB": case ".BYTE":
                    foreach (var a in SplitArgs(rest))
                    {
                        var s = ReStr.Match(a);
                        if (s.Success)
                        {
                            var str = ReUnesc.Replace(s.Groups[1].Value, "$1");
                            for (var i = 0; i < str.Length; i++)          // per code point, its first UTF-16 unit
                            {
                                Emit(str[i]);
                                if (char.IsHighSurrogate(str[i]) && i + 1 < str.Length && char.IsLowSurrogate(str[i + 1])) i++;
                            }
                        }
                        else Emit(Val(a, 1));
                    }
                    return;
                case ".DW": case ".WORD":
                    foreach (var a in SplitArgs(rest)) { var v = Val(a, 2); Emit(v & 0xFF); Emit(v >> 8); }
                    return;
                case ".DS": case ".FILL":
                    {
                        var args = SplitArgs(rest);
                        var count = Evaluate(args.Count > 0 ? args[0] : "", Lookup);
                        if (count == null) throw new AsmException(".ds size must be known in advance");
                        var fill = args.Count > 1 && args[1].Length > 0 ? Val(args[1], 1) : 0;
                        for (long i = 0; i < count; i++) Emit(fill);
                        return;
                    }
                case ".ORG":
                    {
                        var a = Evaluate(rest, Lookup);
                        if (a == null) throw new AsmException(".org address must be known in advance");
                        if (a < pc) throw new AsmException($".org cannot go backwards (${Hex(a.Value)} < ${Hex(pc)})");
                        while (pc < a) Emit(0);
                        return;
                    }
                case ".ALIGN":
                    {
                        var n = Evaluate(rest, Lookup);
                        if (n == null || n == 0) throw new AsmException(".align value required");
                        while (pc % n.Value != 0) Emit(0);
                        return;
                    }
                case ".EQU":
                    {
                        var n = ReWs.Split(rest, 2)[0];
                        var v = Evaluate(rest[n.Length..], Lookup);
                        Define(n, v ?? 0);
                        return;
                    }
            }
            throw new AsmException($"Unknown directive: {word}");
        }

        void DoLine(string raw, int li)
        {
            var line = JsTrim(StripComment(raw));
            if (line.Length == 0) return;
            var mm = ReLabel.Match(line);
            if (mm.Success)
            {
                var name = mm.Groups[1].Value;
                if (name[0] != '.') scope = name;
                Define(name, pc);
                line = JsTrim(line[mm.Length..]);
                if (line.Length == 0) return;
            }
            mm = ReConst.Match(line);
            if (mm.Success)
            {
                var v = Evaluate(mm.Groups[2].Value, Lookup);
                if (v == null && pass == 2) throw new AsmException($"Could not resolve constant: {mm.Groups[1].Value}");
                Define(mm.Groups[1].Value, v ?? 0);
                return;
            }
            mm = ReWord.Match(line);
            var word = mm.Groups[1].Value.ToUpperInvariant(); var rest = JsTrim(mm.Groups[2].Value);

            if (word[0] == '.') { Directive(word, rest); return; }
            if (IMPLIED.TryGetValue(word, out var imp))
            {
                if (rest.Length > 0) throw new AsmException($"{word} takes no operand");
                Emit(imp); return;
            }
            if (BRANCH.TryGetValue(word, out var br))
            {
                var target = Evaluate(rest, Lookup);
                Emit((2 << 3) | br);
                long off = 0;
                if (pass == 2)
                {
                    off = target!.Value - (pc + 1);
                    if (off < -128 || off > 127) throw new AsmException($"Branch too far ({off}). Use JMP.");
                }
                Emit(off & 0xFF);
                return;
            }
            if (!MEMOPS.TryGetValue(word, out var info)) throw new AsmException($"Unknown instruction: {word}");
            var (grp, allowed) = info;
            int mode; string expr = "";
            Match ix;
            if (rest.Length == 0 || ReA.IsMatch(rest)) mode = 0;
            else if (rest[0] == '#') { mode = 1; expr = rest[1..]; }
            else if ((ix = ReIndY.Match(rest)).Success) { mode = 7; expr = ix.Groups[1].Value; }
            else if (grp == 23 && (ix = ReInd.Match(rest)).Success) { mode = 2; expr = ix.Groups[1].Value; }
            else
            {
                string? idx = null;
                if ((ix = ReIdx.Match(rest)).Success) { expr = ix.Groups[1].Value; idx = ix.Groups[2].Value.ToUpperInvariant(); }
                else expr = rest;
                if (grp == 23 || grp == 24) mode = 4;
                else if (idx == "Y") mode = 6;
                else if (pass == 1)
                {
                    var v = Evaluate(expr, Lookup);
                    var zp = v != null && v >= 0 && v < 0x100;
                    mode = idx == "X" ? (zp ? 3 : 5) : (zp ? 2 : 4);
                    modeMemo[li] = mode;
                }
                else mode = modeMemo[li];
            }
            if (((allowed >> mode) & 1) == 0) throw new AsmException($"{word} has no '{MODE_NAME[mode]}' addressing mode");
            Emit((grp << 3) | mode);
            var len = MODE_LEN[mode];
            if (len == 2) Emit(Val(expr, 1));
            else if (len == 3) { var v = Val(expr, 2); Emit(v & 0xFF); Emit(v >> 8); }
        }

        for (pass = 1; pass <= 2; pass++)
        {
            pc = ROM; scope = null;
            rom = new byte[ROM_SIZE];
            for (var i = 0; i < lines.Length; i++)
            {
                try { DoLine(lines[i], i); }
                catch (AsmException e)
                {
                    errors.Add(new AsmError(i + 1, e.Message));
                    if (ReFull.IsMatch(e.Message)) break;
                }
            }
            if (pass == 1 && errors.Count > 0) break;
        }
        var size = (int)(pc - ROM);
        return new AsmResult(rom[..size], size, errors, userSyms.Select(k => new KeyValuePair<string, long>(k, symbols[k])).ToList());
    }
}
