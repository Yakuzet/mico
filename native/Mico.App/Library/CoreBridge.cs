using Mico.Core;

namespace Mico.App.Library;

/// <summary>
/// The Library's door to Mico.Core's Machine and Assembler (window.MICOHW.MICO and MICOASM in ui.js):
/// assembling .asm carts, and a private machine for the screenshots of carts without art.
/// </summary>
public static class CoreBridge
{
    public static bool HasMachine => true;
    public static bool HasAssembler => true;

    public sealed class Result
    {
        public byte[]? Rom;
        public int Line;
        public string? Error;
    }

    /// <summary>Assembles a source: the ROM (its assembled size), or the first error.</summary>
    public static Result? Assemble(string src)
    {
        var r = Assembler.Assemble(src);
        if (r.Errors.Count > 0) return new Result { Error = r.Errors[0].Msg, Line = r.Errors[0].Line };
        var rom = r.Size > 0 && r.Size < r.Rom.Length ? r.Rom[..r.Size] : r.Rom;
        return new Result { Rom = rom };
    }

    /// <summary>A private machine with this ROM loaded (no boot logo).</summary>
    public static Runner? NewMachine(byte[] rom)
    {
        var m = new Machine();
        m.Load(rom);
        return new Runner(m);
    }

    public sealed class Runner(Machine m)
    {
        public int Buttons { set => m.Buttons = value; }
        public void RunFrame() => m.RunFrame();
        public bool Error => m.Error != null;
        /// <summary>0xAARRGGBB, Hw.W x Hw.H.</summary>
        public uint[] Screen() => m.Screen;
    }
}
