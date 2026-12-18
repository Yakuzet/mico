using Mico.Core;

namespace Mico.App.Dev;

// Everything the Dev tab needs from Mico.Core (assembler, machine, hardware constants) goes through
// this one file, so the rest of the Dev code does not depend on the exact names of the core port.

/// <summary>Hardware constants used by the Dev tab (= MICOHW in mico.js, Mico.Core.Hw).</summary>
public static class DevHw
{
    public const int W = Hw.W, H = Hw.H, FPS = Hw.FPS, CYCLES_PER_FRAME = Hw.CYCLES_PER_FRAME, ROM_SIZE = Hw.ROM_SIZE, RAM_END = Hw.RAM_END;
    public const int SND_COUNT = Hw.SND_COUNT, SPR_COUNT = Hw.SPR_COUNT, LINE_UNITS = Hw.LINE_UNITS, NT_ROWS = Hw.NT_ROWS;
}

/// <summary>What the Dev tab reads from the running machine after each frame batch.</summary>
public sealed record MachineSnap(
    int LastCycles, bool Overrun, bool Halted, bool Pirate, string? Error, bool Booting, int Frame,
    int PC, int A, int X, int Y, int SP, bool FN, bool FZ, bool FC,
    uint[] Screen, Stats Stats);

public static class CoreBridge
{
    // The machine and the loop belong to native-shell (AppState.Home.cs): the members below are stubs
    // until its hooks exist (AppState.Machine, Running, Loaded, a per-frame event, the screen element).

    /// <summary>MICOASM.assemble(src).</summary>
    public static AsmResult Assemble(string src) => Assembler.Assemble(src);

    /// <summary>The machine's state now (AppState.Machine, the shell's one machine).</summary>
    public static MachineSnap? Snap()
    {
        var m = AppState.Machine;
        return new MachineSnap(m.LastCycles, m.Overrun, m.Halted, m.Pirate, m.Error, m.Booting, m.Frame,
            m.PC, m.A, m.X, m.Y, m.SP, m.FN != 0, m.FZ != 0, m.FC != 0, m.Screen, m.GetStats());
    }

    // ---------- the shell's loop (AppState.Home.cs) ----------

    /// <summary>A cartridge is loaded and the loop may run it (index.html `loaded`).</summary>
    public static bool Loaded => AppState.Loaded;

    /// <summary>The loop runs frames (index.html `running`); false = paused (sound silenced).</summary>
    public static bool Running { get => AppState.Running; set => AppState.Running = value; }
    public static event Action? RunningChanged { add => AppState.RunningChanged += value; remove => AppState.RunningChanged -= value; }

    /// <summary>After each loop tick that ran at least one frame (where index.html calls hud()).</summary>
    public static event Action? FramesRan { add => AppState.FramesRan += value; remove => AppState.FramesRan -= value; }

    /// <summary>After a start of the cartridge (startRom: power, reset, a new cartridge).</summary>
    public static event Action? Started { add => AppState.Started += value; remove => AppState.Started -= value; }

    /// <summary>Fullscreen for the screen (index.html toggleFullscreen).</summary>
    public static void ToggleFullscreen() => AppState.ToggleFullscreen();

    /// <summary>Screen scale (Store mico.scale: auto, fit, 1..4) and its change event.</summary>
    public static string ScaleMode => AppState.ScaleMode;
    public static event Action? ScaleChanged { add => AppState.ScaleChanged += value; remove => AppState.ScaleChanged -= value; }

    /// <summary>A new emulator picture for the Dev screen glass (every ScreenView shows the same picture).</summary>
    public static System.Windows.FrameworkElement NewScreen() => new Mico.App.Screen.ScreenView();
}
