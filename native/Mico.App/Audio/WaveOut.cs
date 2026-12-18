using System.Runtime.InteropServices;

namespace Mico.App.Audio;

/// <summary>
/// Game sound output: a waveOut stream (winmm.dll, 16-bit mono) fed by a render callback on its own
/// thread. Four 20 ms buffers (about 60-80 ms latency, like a browser AudioContext on Windows).
/// </summary>
public sealed class WaveOut : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);
    const int WAVE_MAPPER = -1, CALLBACK_EVENT = 0x50000, WHDR_DONE = 1;

    readonly IntPtr handle;
    readonly IntPtr[] headers, data;
    readonly int samples;
    readonly AutoResetEvent ev = new(false);
    readonly Thread thread;
    readonly Action<short[]> render;
    volatile bool stop;

    public int SampleRate { get; }
    public bool Ok => handle != IntPtr.Zero;

    public WaveOut(int sampleRate, Action<short[]> render, int buffers = 4, int ms = 20)
    {
        SampleRate = sampleRate;
        this.render = render;
        samples = sampleRate * ms / 1000;
        headers = new IntPtr[buffers];
        data = new IntPtr[buffers];
        var fmt = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = (uint)sampleRate, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = (uint)sampleRate * 2 };
        if (waveOutOpen(out handle, WAVE_MAPPER, ref fmt, ev.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT) != 0) { handle = IntPtr.Zero; thread = new Thread(() => { }); return; }
        var hs = Marshal.SizeOf<WAVEHDR>();
        for (var i = 0; i < buffers; i++)
        {
            data[i] = Marshal.AllocHGlobal(samples * 2);
            headers[i] = Marshal.AllocHGlobal(hs);
            Marshal.StructureToPtr(new WAVEHDR { lpData = data[i], dwBufferLength = (uint)samples * 2, dwFlags = WHDR_DONE }, headers[i], false);
        }
        thread = new Thread(Run) { IsBackground = true, Name = "MICO sound", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    void Run()
    {
        var buf = new short[samples];
        var hs = Marshal.SizeOf<WAVEHDR>();
        while (!stop)
        {
            for (var i = 0; i < headers.Length && !stop; i++)
            {
                var h = Marshal.PtrToStructure<WAVEHDR>(headers[i]);
                if ((h.dwFlags & WHDR_DONE) == 0) continue;
                if ((h.dwFlags & 2) != 0) waveOutUnprepareHeader(handle, headers[i], hs);   // WHDR_PREPARED
                try { render(buf); } catch { Array.Clear(buf); }
                Marshal.Copy(buf, 0, data[i], samples);
                Marshal.StructureToPtr(new WAVEHDR { lpData = data[i], dwBufferLength = (uint)samples * 2 }, headers[i], false);
                waveOutPrepareHeader(handle, headers[i], hs);
                waveOutWrite(handle, headers[i], hs);
            }
            ev.WaitOne(50);
        }
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        stop = true;
        thread.Join(500);
        waveOutReset(handle);
        var hs = Marshal.SizeOf<WAVEHDR>();
        foreach (var h in headers) waveOutUnprepareHeader(handle, h, hs);
        waveOutClose(handle);
        foreach (var p in headers) Marshal.FreeHGlobal(p);
        foreach (var p in data) Marshal.FreeHGlobal(p);
    }
}
