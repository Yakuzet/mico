using System.IO;
using System.Runtime.InteropServices;

namespace Mico.App.Audio;

/// <summary>
/// Decodes an MP3 file (MPEG-1/2/2.5 layer III, constant or variable bit rate) to 16-bit PCM with the
/// MP3 decoder that comes with Windows (the Audio Compression Manager, msacm32), one frame at a time.
/// The console sounds ship as MP3 (assets/sfx); <see cref="Sfx"/> decodes them once at start.
/// </summary>
static class Mp3
{
    static readonly int[] Rate1 = [44100, 48000, 32000], Rate2 = [22050, 24000, 16000], Rate25 = [11025, 12000, 8000];
    static readonly int[] Kbps1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
    static readonly int[] Kbps2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];

    // one frame header: its length in bytes, sample rate, channels and bit rate (0 length: not a frame)
    static (int Len, int Rate, int Ch, int Kbps) Header(byte[] b, int p)
    {
        if (p + 4 > b.Length || b[p] != 0xFF || (b[p + 1] & 0xE0) != 0xE0) return default;
        int ver = (b[p + 1] >> 3) & 3, layer = (b[p + 1] >> 1) & 3, bi = b[p + 2] >> 4, si = (b[p + 2] >> 2) & 3;
        if (ver == 1 || layer != 1 || si == 3) return default;                          // layer III only
        var mpeg1 = ver == 3;
        var kbps = (mpeg1 ? Kbps1 : Kbps2)[bi];
        if (kbps == 0) return default;
        var rate = (ver == 3 ? Rate1 : ver == 2 ? Rate2 : Rate25)[si];
        var len = (mpeg1 ? 144000 : 72000) * kbps / rate + ((b[p + 2] >> 1) & 1);
        return (len, rate, (b[p + 3] >> 6) == 3 ? 1 : 2, kbps);
    }

    /// <summary>The file's samples (interleaved), sample rate and channel count.</summary>
    public static (short[] Pcm, int Rate, int Ch) Decode(string file)
    {
        var b = File.ReadAllBytes(file);
        var p = 0;
        if (b.Length > 10 && b[0] == 'I' && b[1] == 'D' && b[2] == '3')                // skip an ID3v2 tag
            p = 10 + ((b[6] & 127) << 21 | (b[7] & 127) << 14 | (b[8] & 127) << 7 | (b[9] & 127));
        while (p < b.Length && Header(b, p).Len == 0) p++;
        var first = Header(b, p);
        if (first.Len == 0) throw new InvalidDataException("no MP3 frame");
        // a Xing / Info first frame holds no sound, only the encoder's notes: with a LAME tag those say how
        // many samples the encoder put in front (delay) and after (padding); the decoder adds 529 more
        int skip = 0, pad = -1;
        var info = Find(b, p, first.Len, "Xing");
        if (info < 0) info = Find(b, p, first.Len, "Info");
        if (info >= 0)
        {
            var fl = b[info + 7];
            var lame = info + 8 + ((fl & 1) != 0 ? 4 : 0) + ((fl & 2) != 0 ? 4 : 0) + ((fl & 4) != 0 ? 100 : 0) + ((fl & 8) != 0 ? 4 : 0);
            if (lame + 24 <= p + first.Len)
            {
                skip = (b[lame + 21] << 4 | b[lame + 22] >> 4) + 529;
                pad = (b[lame + 22] & 15) << 8 | b[lame + 23];
            }
            p += first.Len;
            first = Header(b, p);
            if (first.Len == 0) throw new InvalidDataException("no MP3 frame after the Info frame");
        }

        var src = new MpegLayer3Format
        {
            Tag = 0x55, Channels = (short)first.Ch, Rate = first.Rate, AvgBytes = first.Kbps * 125, BlockAlign = 1,
            Bits = 0, Size = 12, Id = 1, Flags = 0, BlockSize = (short)first.Len, FramesPerBlock = 1, CodecDelay = 0,
        };
        var dst = new PcmFormat
        {
            Tag = 1, Channels = (short)first.Ch, Rate = first.Rate, AvgBytes = first.Rate * first.Ch * 2,
            BlockAlign = (short)(first.Ch * 2), Bits = 16, Size = 0,
        };
        Check(acmStreamOpen(out var acm, 0, ref src, ref dst, 0, 0, 0, 0), "acmStreamOpen");
        const int SrcMax = 4096, DstMax = 1152 * 2 * 2 * 4;
        var hdr = Marshal.AllocHGlobal(Marshal.SizeOf<StreamHeader>());
        var sbuf = Marshal.AllocHGlobal(SrcMax);
        var dbuf = Marshal.AllocHGlobal(DstMax);
        var pcm = new List<short>(b.Length * 12);
        try
        {
            var h = new StreamHeader { Struct = Marshal.SizeOf<StreamHeader>(), Src = sbuf, SrcLength = SrcMax, Dst = dbuf, DstLength = DstMax };
            Marshal.StructureToPtr(h, hdr, false);
            Check(acmStreamPrepareHeader(acm, hdr, 0), "acmStreamPrepareHeader");
            var flags = ConvertStart | ConvertBlockAlign;
            var tmp = new short[DstMax / 2];
            while (p < b.Length)
            {
                var f = Header(b, p);
                if (f.Len == 0 || p + f.Len > b.Length || f.Len > SrcMax) break;
                Marshal.Copy(b, p, sbuf, f.Len);
                h = Marshal.PtrToStructure<StreamHeader>(hdr);
                h.SrcLength = f.Len; h.SrcLengthUsed = 0; h.DstLengthUsed = 0;
                Marshal.StructureToPtr(h, hdr, false);
                Check(acmStreamConvert(acm, hdr, flags), "acmStreamConvert");
                flags = ConvertBlockAlign;
                h = Marshal.PtrToStructure<StreamHeader>(hdr);
                var n = h.DstLengthUsed / 2;
                Marshal.Copy(dbuf, tmp, 0, n);
                for (var i = 0; i < n; i++) pcm.Add(tmp[i]);
                p += f.Len;
            }
            h = Marshal.PtrToStructure<StreamHeader>(hdr);
            h.SrcLength = SrcMax;                                                       // unprepare wants the prepared sizes
            Marshal.StructureToPtr(h, hdr, false);
            acmStreamUnprepareHeader(acm, hdr, 0);
        }
        finally
        {
            acmStreamClose(acm, 0);
            Marshal.FreeHGlobal(hdr); Marshal.FreeHGlobal(sbuf); Marshal.FreeHGlobal(dbuf);
        }
        // cut the encoder and decoder delay at the start and the encoder's padding at the end
        var keep = pcm.Count / first.Ch - skip - Math.Max(0, pad - 529);
        if (pad < 0 || keep <= 0) return ([.. pcm], first.Rate, first.Ch);
        return (pcm.GetRange(skip * first.Ch, keep * first.Ch).ToArray(), first.Rate, first.Ch);
    }

    static int Find(byte[] b, int from, int len, string tag)
    {
        for (var i = from + 4; i + 4 <= from + len && i + 4 <= b.Length; i++)
            if (b[i] == tag[0] && b[i + 1] == tag[1] && b[i + 2] == tag[2] && b[i + 3] == tag[3]) return i;
        return -1;
    }

    static void Check(int r, string what) { if (r != 0) throw new InvalidDataException($"{what} failed ({r})"); }

    const int ConvertBlockAlign = 0x4, ConvertStart = 0x10;

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct MpegLayer3Format
    {
        public short Tag, Channels; public int Rate, AvgBytes; public short BlockAlign, Bits, Size;
        public short Id; public int Flags; public short BlockSize, FramesPerBlock, CodecDelay;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct PcmFormat { public short Tag, Channels; public int Rate, AvgBytes; public short BlockAlign, Bits, Size; }

    // ACMSTREAMHEADER; dwReservedDriver is 10 DWORDs in a 32-bit process and 15 in a 64-bit one
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct StreamHeader
    {
        public int Struct, Status; public nint User;
        public nint Src; public int SrcLength, SrcLengthUsed; public nint SrcUser;
        public nint Dst; public int DstLength, DstLengthUsed; public nint DstUser;
        public fixed int Reserved[15];
    }

    [DllImport("msacm32.dll")] static extern int acmStreamOpen(out nint has, nint had, ref MpegLayer3Format src, ref PcmFormat dst, nint filter, nint callback, nint instance, int flags);
    [DllImport("msacm32.dll")] static extern int acmStreamPrepareHeader(nint has, nint hdr, int flags);
    [DllImport("msacm32.dll")] static extern int acmStreamConvert(nint has, nint hdr, int flags);
    [DllImport("msacm32.dll")] static extern int acmStreamUnprepareHeader(nint has, nint hdr, int flags);
    [DllImport("msacm32.dll")] static extern int acmStreamClose(nint has, int flags);
}
