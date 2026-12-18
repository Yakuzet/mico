using Mico.App.Dev;
using Mico.Core;

namespace Mico.App;

/// <summary>What the Dev tab shows in its log: a message (green when good) or assembler errors.</summary>
public sealed record DevLogEntry(string Text, bool Good, IReadOnlyList<AsmError>? Errors = null);

// The Dev tab's share of the console state (index.html: showLog, lastRom, setRomMeter, the first half of hud()).
public static partial class AppState
{
    /// <summary>The last log message (the Dev tab shows it; APP.showLog in index.html).</summary>
    public static DevLogEntry DevLogNow { get; private set; } = new("Press Assemble & run (Ctrl+Enter).", true);
    public static event Action? DevLog;

    /// <summary>showLog(msg, good) in index.html: any view may write to the Dev tab log.</summary>
    public static void ShowLog(string msg, bool good = false) { DevLogNow = new(msg, good); DevLog?.Invoke(); }
    public static void ShowErrors(IReadOnlyList<AsmError> errors) { DevLogNow = new("", false, errors); DevLog?.Invoke(); }

    /// <summary>The last cartridge built or inserted (index.html lastRom): Download cartridge saves it.</summary>
    public static byte[]? DevLastRom { get; set; }

    /// <summary>CART (ROM) meter (setRomMeter in index.html).</summary>
    public static int DevRomSize { get; private set; }
    public static event Action? DevRomChanged;
    public static void SetRomMeter(int size) { DevRomSize = size; DevRomChanged?.Invoke(); }

    /// <summary>The machine after the last frame batch, the 2-second CPU peak and the colour peak (for the meters).</summary>
    public static MachineSnap? DevLast { get; private set; }
    public static int DevCpuPeak { get; private set; }
    public static int DevColorPeak { get; set; }
    /// <summary>Raised after each frame batch, after DevLast is updated (the drawing half of hud()).</summary>
    public static event Action? DevHud;

    static bool devInit, haltShown;
    static SlotCart? devSeenCart;
    static readonly Queue<int> cpuHist = new();      // last 60 frames (2 s): for the peak

    /// <summary>Hooks the Dev bookkeeping to the loop once (DevView calls it).</summary>
    public static void DevInit()
    {
        if (devInit) return;
        devInit = true;
        Changed += () =>
        {
            // setCart(cart): the ROM meter and lastRom follow the cartridge in the slot
            if (Cart != null && !ReferenceEquals(Cart, devSeenCart)) { SetRomMeter(Cart.Rom.Length); DevLastRom = Cart.Rom; }
            devSeenCart = Cart;
        };
        CoreBridge.FramesRan += DevFrame;
        // startRom: colorPeak = 0, haltShown = false (and the CPU history starts again)
        CoreBridge.Started += () => { haltShown = false; DevColorPeak = 0; cpuHist.Clear(); };
    }

    static void DevFrame()
    {
        var m = CoreBridge.Snap();
        if (m == null) return;
        cpuHist.Enqueue(m.Overrun ? DevHw.CYCLES_PER_FRAME : m.LastCycles);
        while (cpuHist.Count > 60) cpuHist.Dequeue();
        if (m.Halted && !haltShown)
        {
            haltShown = true;
            ShowLog(m.Pirate
                ? "Pirate copy: this cartridge carries a license made for another cartridge, or the game was changed after it was licensed, so the console refused to start it. Each game needs its own license from the publisher."
                : "No license: the console only starts licensed cartridges. Your game runs without one from the Dev tab (Assemble & run, DEV MODE); to play it on the console, ask the publisher for its license and paste the line anywhere in the cartridge.");
        }
        if (m.Error != null && CoreBridge.Running) { CoreBridge.Running = false; ShowLog("Machine stopped: " + m.Error); }
        DevLast = m;
        DevCpuPeak = cpuHist.Max();
        DevHud?.Invoke();
    }
}
