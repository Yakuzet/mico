using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Input;
using Mico.Core;

namespace Mico.App.Input;

/// <summary>
/// Key bindings (index.html "Input"): each console button has two keys, saved as the browser's
/// physical key codes (KeyboardEvent.code: "ArrowLeft", "KeyA", ...) in Store mico.keys, so the same
/// settings file works for both. Codes come from the scan code, independent of the keyboard layout.
/// </summary>
public static class Keys
{
    public static readonly (string Label, int Bit)[] ACTIONS = [("Left", 1), ("Right", 2), ("Up", 4), ("Down", 8), ("A · jump", 16), ("B · run / fire", 32)];
    public static Dictionary<int, string[]> Default() => new()
    {
        [1] = ["ArrowLeft", "KeyA"], [2] = ["ArrowRight", "KeyD"], [4] = ["ArrowUp", "KeyW"], [8] = ["ArrowDown", "KeyS"], [16] = ["KeyZ", "KeyK"], [32] = ["KeyX", "KeyO"],
    };

    public static Dictionary<int, string[]> Map { get; private set; } = LoadMap();
    static Dictionary<string, int> codeToBit = [];
    public static event Action? Changed;

    static Dictionary<int, string[]> LoadMap()
    {
        Dictionary<int, string[]>? m = null;
        try
        {
            var d = Store.Get<Dictionary<string, string[]>?>("mico.keys", null);
            if (d != null) m = d.ToDictionary(p => int.Parse(p.Key), p => p.Value.Length >= 2 ? p.Value[..2] : [.. p.Value, ""]);
        }
        catch { }
        m ??= Default();
        foreach (var (_, bit) in ACTIONS) if (!m.ContainsKey(bit)) m[bit] = ["", ""];
        return m;
    }

    static Keys() => Apply();

    public static void Apply()
    {
        codeToBit = [];
        foreach (var (_, bit) in ACTIONS) foreach (var c in Map[bit]) if (!string.IsNullOrEmpty(c)) codeToBit[c] = bit;
        Store.Set("mico.keys", Map.ToDictionary(p => p.Key.ToString(), p => p.Value));
        Changed?.Invoke();
    }

    /// <summary>Bind a code to a button slot; the code is taken off any other button first.</summary>
    public static void Bind(int bit, int slot, string code)
    {
        foreach (var k in Map.Keys.ToList()) Map[k] = Map[k].Select(c => c == code ? "" : c).ToArray();
        Map[bit][slot] = code;
        Apply();
    }

    public static void ResetDefaults() { Map = Default(); Apply(); }

    public static int BitOf(string code) => codeToBit.TryGetValue(code, out var b) ? b : 0;

    /// <summary>keyName() in index.html: the text shown on a binding box.</summary>
    public static string Name(string? c) => string.IsNullOrEmpty(c) ? "—" : c.StartsWith("Key") ? c[3..] : c.StartsWith("Digit") ? c[5..] : c switch
    {
        "ArrowLeft" => "←", "ArrowRight" => "→", "ArrowUp" => "↑", "ArrowDown" => "↓", "Space" => "Space", "ShiftLeft" => "Shift", "ShiftRight" => "Shift",
        "ControlLeft" => "Ctrl", "Enter" => "Enter", _ => c,
    };

    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    // set 1 scan codes -> KeyboardEvent.code (US positions)
    static readonly Dictionary<uint, string> SC = new()
    {
        [0x01] = "Escape", [0x02] = "Digit1", [0x03] = "Digit2", [0x04] = "Digit3", [0x05] = "Digit4", [0x06] = "Digit5", [0x07] = "Digit6", [0x08] = "Digit7",
        [0x09] = "Digit8", [0x0A] = "Digit9", [0x0B] = "Digit0", [0x0C] = "Minus", [0x0D] = "Equal", [0x0E] = "Backspace", [0x0F] = "Tab",
        [0x10] = "KeyQ", [0x11] = "KeyW", [0x12] = "KeyE", [0x13] = "KeyR", [0x14] = "KeyT", [0x15] = "KeyY", [0x16] = "KeyU", [0x17] = "KeyI", [0x18] = "KeyO", [0x19] = "KeyP",
        [0x1A] = "BracketLeft", [0x1B] = "BracketRight", [0x1C] = "Enter", [0x1D] = "ControlLeft",
        [0x1E] = "KeyA", [0x1F] = "KeyS", [0x20] = "KeyD", [0x21] = "KeyF", [0x22] = "KeyG", [0x23] = "KeyH", [0x24] = "KeyJ", [0x25] = "KeyK", [0x26] = "KeyL",
        [0x27] = "Semicolon", [0x28] = "Quote", [0x29] = "Backquote", [0x2A] = "ShiftLeft", [0x2B] = "Backslash",
        [0x2C] = "KeyZ", [0x2D] = "KeyX", [0x2E] = "KeyC", [0x2F] = "KeyV", [0x30] = "KeyB", [0x31] = "KeyN", [0x32] = "KeyM", [0x33] = "Comma", [0x34] = "Period", [0x35] = "Slash",
        [0x36] = "ShiftRight", [0x37] = "NumpadMultiply", [0x38] = "AltLeft", [0x39] = "Space", [0x3A] = "CapsLock",
        [0x3B] = "F1", [0x3C] = "F2", [0x3D] = "F3", [0x3E] = "F4", [0x3F] = "F5", [0x40] = "F6", [0x41] = "F7", [0x42] = "F8", [0x43] = "F9", [0x44] = "F10",
        [0x47] = "Numpad7", [0x48] = "Numpad8", [0x49] = "Numpad9", [0x4A] = "NumpadSubtract", [0x4B] = "Numpad4", [0x4C] = "Numpad5", [0x4D] = "Numpad6",
        [0x4E] = "NumpadAdd", [0x4F] = "Numpad1", [0x50] = "Numpad2", [0x51] = "Numpad3", [0x52] = "Numpad0", [0x53] = "NumpadDecimal", [0x56] = "IntlBackslash",
        [0x57] = "F11", [0x58] = "F12",
    };

    /// <summary>The browser's KeyboardEvent.code for a WPF key event.</summary>
    public static string Code(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)   // keys whose scan code is shared with the number pad
        {
            case Key.Left: return "ArrowLeft";
            case Key.Right: return "ArrowRight";
            case Key.Up: return "ArrowUp";
            case Key.Down: return "ArrowDown";
            case Key.Home: return "Home";
            case Key.End: return "End";
            case Key.PageUp: return "PageUp";
            case Key.PageDown: return "PageDown";
            case Key.Insert: return "Insert";
            case Key.Delete: return "Delete";
            case Key.RightCtrl: return "ControlRight";
            case Key.RightAlt: return "AltRight";
            case Key.Divide: return "NumpadDivide";
            case Key.LWin: return "MetaLeft";
            case Key.RWin: return "MetaRight";
            case Key.Apps: return "ContextMenu";
        }
        if (key == Key.Enter && e.KeyboardDevice != null && IsExtended(e)) return "NumpadEnter";
        var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        var sc = MapVirtualKey(vk, 0);   // MAPVK_VK_TO_VSC
        return SC.TryGetValue(sc, out var c) ? c : key.ToString();
    }

    static bool IsExtended(KeyEventArgs e)
    {
        try { return (bool)(typeof(KeyEventArgs).GetProperty("IsExtendedKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(e) ?? false); }
        catch { return false; }
    }
}

/// <summary>
/// Gamepads through XInput (the "standard mapping" of the page): d-pad / left stick = direction,
/// A or Y = A (jump), B or X = B (run / fire), Start = pause.
/// </summary>
public static class Pad
{
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_STATE { public uint dwPacketNumber; public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int GetState14(int i, out XINPUT_STATE s);
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")] static extern int GetState91(int i, out XINPUT_STATE s);
    static bool use91, none;
    static int connected = -1;
    public static event Action? ConnectionChanged;

    static bool Get(int i, out XINPUT_STATE s)
    {
        s = default;
        if (none) return false;
        try { return (use91 ? GetState91(i, out s) : GetState14(i, out s)) == 0; }
        catch (DllNotFoundException) { if (!use91) { use91 = true; return Get(i, out s); } none = true; return false; }
        catch { none = true; return false; }
    }

    /// <summary>Console button bits of all pads, and whether Start is held.</summary>
    public static int Bits(out bool start)
    {
        int b = 0, count = 0;
        start = false;
        for (var i = 0; i < 4; i++)
        {
            if (!Get(i, out var s)) continue;
            count++;
            var w = s.wButtons;
            double ax = s.sThumbLX / 32768.0, ay = -s.sThumbLY / 32768.0;
            if ((w & 0x0004) != 0 || ax < -0.5) b |= 1;
            if ((w & 0x0008) != 0 || ax > 0.5) b |= 2;
            if ((w & 0x0001) != 0 || ay < -0.5) b |= 4;
            if ((w & 0x0002) != 0 || ay > 0.5) b |= 8;
            if ((w & 0x1000) != 0 || (w & 0x8000) != 0) b |= 16;   // A, Y
            if ((w & 0x2000) != 0 || (w & 0x4000) != 0) b |= 32;   // B, X
            if ((w & 0x0010) != 0) start = true;
        }
        if (count != connected) { connected = count; ConnectionChanged?.Invoke(); }
        return b;
    }

    /// <summary>padStatus() in index.html.</summary>
    public static string Status()
    {
        Bits(out _);
        return connected > 0 ? "Gamepad: XInput controller" : "Gamepad: none (connect one and press a button)";
    }
}
