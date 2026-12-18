using System.Windows;
using Mico.App.Library;

namespace Mico.App;

/// <summary>
/// Library side of the console state. The cartridge flights to the console and to the shelf happen on Home:
/// the shell assigns these hooks (in AppState.Home.cs or HomeView); while they are null the Library just
/// puts the cartridge in the slot and switches tabs, without animation.
/// </summary>
public static partial class AppState
{
    /// <summary>Switch to Home, fly the cartridge from this rectangle (window coordinates: the label side of the
    /// cartridge just lifted out of its box) into the slot, insert it and power on (ui.js insert(i, { rect })).</summary>
    public static Func<GameInfo, Rect, Task>? PlayFromRect;

    /// <summary>Switch to Home, show the favourites and fly the cartridge from this rectangle to its shelf spot
    /// (the second half of ui.js favFromLibrary). It is already a favourite when this is called.</summary>
    public static Func<GameInfo, Rect, Task>? ShelveFromRect;

    /// <summary>Eject with the animation (ui.js eject()); null: AppState.Eject().</summary>
    public static Func<Task>? EjectCart;

    /// <summary>Puts a Library game in the console: with the Home flight when there is one.</summary>
    public static async Task PlayGame(GameInfo i, Rect? from)
    {
        if (Cart?.Name == i.Name && !(Cart?.Dev ?? false)) { ShowTabHook?.Invoke("home"); return; }
        var rom = Games.Rom(i.Name);
        if (rom == null)
        {
            MessageBox.Show($"{i.Title} could not be loaded (see the Dev tab log).", "MICO");
            return;
        }
        if (PlayFromRect != null && from is { } r) { await PlayFromRect(i, r); return; }
        if (Cart != null) { if (EjectCart != null) await EjectCart(); else Eject(); }
        SetCart(new SlotCart(i.Name, i.Title, rom, Games.Builtin.TryGetValue(i.Name, out var ci) ? ci : null));
        Power(true);
        Games.AddRecent(i.Name);
        ShowTabHook?.Invoke("home");
    }

    /// <summary>MainWindow.ShowTab, found at run time.</summary>
    public static Action<string>? ShowTabHook = tab =>
    {
        if (Application.Current?.MainWindow is MainWindow w) w.ShowTab(tab);
    };
}
