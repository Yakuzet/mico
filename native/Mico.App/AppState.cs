using Mico.Core;

namespace Mico.App;

/// <summary>A cartridge in the slot: the native counterpart of APP.cart in index.html.</summary>
public sealed record SlotCart(string Name, string Title, byte[] Rom, CartInfo? Info = null, bool Dev = false, bool File = false);

/// <summary>
/// Console state shared by all views (the native counterpart of window.MICOAPP in index.html):
/// power, the cartridge in the slot, reset. Views listen to Changed.
/// It is a partial class: each view may add its own members in its own file (AppState.Home.cs, AppState.Dev.cs, ...).
/// The emulation loop (machine, screen, sound, input) lives in AppState.Home.cs.
/// </summary>
public static partial class AppState
{
    public static SlotCart? Cart { get; private set; }
    public static bool Powered { get; private set; }

    /// <summary>Raised after power or the cartridge changed (always on the UI thread).</summary>
    public static event Action? Changed;
    public static void Emit() => Changed?.Invoke();

    public static void SetCart(SlotCart? cart)
    {
        Cart = cart;
        OnCartChanged();
        Emit();
    }

    public static void Power(bool? on = null)
    {
        var want = on ?? !Powered;
        if (want == Powered) return;
        Powered = want;
        OnPowerChanged();
        Emit();
    }

    public static void Reset() { if (Powered && Cart != null) { OnReset(); Emit(); } }
    public static void Eject() => SetCart(null);
    public static void InsertDev(byte[] rom) => Insert(new SlotCart("dev", "Dev build", rom, Dev: true));
    public static void InsertFile(byte[] rom, string name, CartInfo? art = null) => Insert(new SlotCart(name, art?.Title ?? name, rom, art, File: true));
    static void Insert(SlotCart c)
    {
        if (InsertAnimated != null) { _ = InsertAnimated(c); return; }   // Home on screen: the cartridge flies in
        SetCart(c); Power(true);
    }

    // filled in by the emulation loop (AppState.Home.cs)
    static partial void OnCartChanged();
    static partial void OnPowerChanged();
    static partial void OnReset();
}
