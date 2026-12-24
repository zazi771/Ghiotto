using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Ghiotto.App;

/// <summary>Un tasto che funziona da qualunque programma (Alt+Spazio: Ghiotto appare/sparisce).
/// Arriva sul thread dell'interfaccia con WM_HOTKEY: nessun ritardo.</summary>
sealed class TastoGlobale : IDisposable
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    const int WM_HOTKEY = 0x0312;
    static int prossimo = 0x4748;
    readonly int ID = prossimo++;
    readonly HwndSource finestra;
    public event Action? Premuto;
    public bool Attivo { get; }

    /// <summary>"Alt+Space", "Ctrl+Alt+F", "Win+S"...</summary>
    public TastoGlobale(string tasto)
    {
        finestra = new HwndSource(new HwndSourceParameters("ghiotto-tasto-" + tasto) { Width = 0, Height = 0, WindowStyle = 0 });
        finestra.AddHook(Hook);
        uint mod = 0x4000; // MOD_NOREPEAT
        Key k = Key.None;
        foreach (var p in tasto.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (p.ToLowerInvariant())
            {
                case "alt": mod |= 1; break;
                case "ctrl": case "control": mod |= 2; break;
                case "shift": case "maiusc": mod |= 4; break;
                case "win": mod |= 8; break;
                case "spazio": k = Key.Space; break;
                default: Enum.TryParse(p, true, out k); break;
            }
        }
        if (k == Key.None) { Percorsi.Scrivi($"tasto ricerca non valido: {tasto}"); return; }
        Attivo = RegisterHotKey(finestra.Handle, ID, mod, (uint)KeyInterop.VirtualKeyFromKey(k));
        Percorsi.Scrivi(Attivo ? $"tasto: {tasto}" : $"tasto {tasto} gia' usato da un altro programma");
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool fatto)
    {
        if (msg == WM_HOTKEY && w.ToInt32() == ID) { Premuto?.Invoke(); fatto = true; }
        return IntPtr.Zero;
    }

    public void Dispose() { UnregisterHotKey(finestra.Handle, ID); finestra.Dispose(); }
}
