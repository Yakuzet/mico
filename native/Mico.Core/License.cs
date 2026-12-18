using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Mico.Core;

/// <summary>Result of looking for a license block: Offset of the block; Copied = a block that does not verify.</summary>
public sealed record LicenseInfo(int Id, int Offset, bool Bound, bool Copied);

/// <summary>
/// Cartridge license check (= the license part of mico.js): a 51-byte block "MC" $FF e(16) s(32), a Schnorr
/// signature over Ed25519 with a 128-bit challenge, bound to SHA-256 of the ROM with the block zeroed.
/// The console holds only the public key: it can check a license, never make one.
/// </summary>
public static class License
{
    public const string LICENSE_PUB = "042da3dcc9adfd9d5d9d2373d16f2649ed1d54b9d0180de90a578cbf9c17588d";
    public const int LICENSE_LEN = 51, LICENSE_CART = 0xFF;
    const string LICENSE_TAG = "MICO license v1", CART_TAG = "MICO cart v1";

    static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
    static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");
    static readonly BigInteger D, D2, I;
    static readonly BigInteger[] ZERO = [0, 1, 1, 0], BASE;
    static BigInteger[]? pubPt;

    static License()
    {
        D = Md(-121665 * Inv(121666)); D2 = D * 2 % P; I = Pw(2, (P - 1) / 4);
        var by = 4 * Inv(5) % P;
        var bx = XFor(by, 0)!.Value;
        BASE = [bx, by, 1, bx * by % P];
    }

    static BigInteger Md(BigInteger a) => Md(a, P);
    static BigInteger Md(BigInteger a, BigInteger m) { a %= m; return a < 0 ? a + m : a; }
    static BigInteger Pw(BigInteger b, BigInteger e) => BigInteger.ModPow(Md(b), e, P);
    static BigInteger Inv(BigInteger a) => Pw(a, P - 2);

    static BigInteger? SqrtRatio(BigInteger u)
    {
        var x = Pw(u, (P + 3) / 8);
        if (Md(x * x - u) != 0) x = x * I % P;
        return Md(x * x - u) == 0 ? x : null;
    }

    static BigInteger? XFor(BigInteger y, int odd)
    {
        var yy = y * y % P;
        var x = SqrtRatio(Md((yy - 1) * Inv(yy * D + 1)));
        if (x == null || (x.Value.IsZero && odd != 0)) return null;
        return (int)(x.Value & 1) == odd ? x : P - x.Value;
    }

    static BigInteger[] Add(BigInteger[] p, BigInteger[] q)
    {
        var a = Md((p[1] - p[0]) * (q[1] - q[0])); var b = Md((p[1] + p[0]) * (q[1] + q[0]));
        var c = Md(p[3] * D2 % P * q[3]); var dd = Md(p[2] * 2 * q[2]);
        BigInteger e = Md(b - a), f = Md(dd - c), g = Md(dd + c), h = Md(b + a);
        return [e * f % P, g * h % P, f * g % P, e * h % P];
    }

    static BigInteger[] Mul(BigInteger n, BigInteger[] p)
    {
        var r = ZERO;
        for (; n > 0; n >>= 1, p = Add(p, p)) if (!n.IsEven) r = Add(r, p);
        return r;
    }

    static byte[] Encode(BigInteger[] p)
    {
        var zi = Inv(p[2]); var x = p[0] * zi % P; var v = p[1] * zi % P;
        var o = new byte[32];
        for (var i = 0; i < 32; i++) { o[i] = (byte)(v & 255); v >>= 8; }
        if (!x.IsEven) o[31] |= 0x80;
        return o;
    }

    static BigInteger[]? Decode(byte[] b)
    {
        BigInteger y = 0;
        for (var i = 31; i >= 0; i--) y = (y << 8) | (i == 31 ? b[i] & 0x7F : b[i]);
        if (y >= P) return null;
        var x = XFor(y, b[31] >> 7);
        return x == null ? null : [x.Value, y, 1, x.Value * y % P];
    }

    static BigInteger Le(ReadOnlySpan<byte> b) { BigInteger v = 0; for (var i = b.Length - 1; i >= 0; i--) v = (v << 8) | b[i]; return v; }

    static byte[] Challenge(BigInteger[] r, byte[] pub, int id, byte[] extra)
    {
        var msg = new List<byte>(); msg.AddRange(Encode(r)); msg.AddRange(pub); msg.Add((byte)id);
        msg.AddRange(Encoding.ASCII.GetBytes(LICENSE_TAG)); msg.AddRange(extra);
        return SHA256.HashData(msg.ToArray())[..16];
    }

    static byte[] CartExtra(byte[] rom, int i)
    {
        var r = (byte[])rom.Clone(); Array.Clear(r, i, LICENSE_LEN);
        return [.. Encoding.ASCII.GetBytes(CART_TAG), .. SHA256.HashData(r)];
    }

    static bool Verify(byte[] rom, int i)
    {
        var pub = Convert.FromHexString(LICENSE_PUB);
        pubPt ??= Decode(pub);
        int id = rom[i + 2];
        var e = rom.AsSpan(i + 3, 16).ToArray();
        var s = Le(rom.AsSpan(i + 19, 32));
        if (s >= L || pubPt == null) return false;
        var R = Add(Mul(s, BASE), Mul(Md(-Le(e), L), pubPt));   // R = s*B - e*P
        var e2 = Challenge(R, pub, id, id == LICENSE_CART ? CartExtra(rom, i) : []);
        var diff = 0; for (var k = 0; k < 16; k++) diff |= e2[k] ^ e[k];
        return diff == 0;
    }

    /// <summary>A valid block (Bound), else the first block that fails (Copied), else null.</summary>
    public static LicenseInfo? Info(byte[] rom)
    {
        LicenseInfo? copied = null;
        for (var i = 0; i + LICENSE_LEN <= rom.Length; i++)
        {
            if (rom[i] != 0x4D || rom[i + 1] != 0x43 || rom[i + 2] != LICENSE_CART || rom[i + 50] > 0x10) continue;   // "MC" $FF, s < 2^253 quick test
            if (Verify(rom, i)) return new LicenseInfo(LICENSE_CART, i, true, false);
            copied ??= new LicenseInfo(LICENSE_CART, i, false, true);
        }
        return copied;
    }

    public static bool HasLicense(byte[] rom) { var l = Info(rom); return l != null && !l.Copied; }

    /// <summary>"ok", "none" (NO LICENSE screen) or "pirate" (a license that is not this cartridge's).</summary>
    public static string State(byte[] rom) { var l = Info(rom); return l == null ? "none" : l.Copied ? "pirate" : "ok"; }
}
