using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Ghiotto.App;

/// <summary>Chiamate a Windows: primo piano SENZA rubare la tastiera, finestra "non attivabile", invio tasto Invio.</summary>
static class Win32
{
    const int GWL_EXSTYLE = -20;
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080;
    static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    const uint SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    public static IntPtr Handle(Window w) => new WindowInteropHelper(w).EnsureHandle();

    /// <summary>La finestra non prende mai il fuoco da sola (cliccare il gatto non toglie la tastiera al papa').</summary>
    public static void NonAttivabile(Window w, bool si)
    {
        var h = Handle(w); var s = GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW;
        SetWindowLong(h, GWL_EXSTYLE, si ? s | WS_EX_NOACTIVATE : s & ~WS_EX_NOACTIVATE);
    }

    /// <summary>Porta in primo piano sopra tutto senza attivare (niente furto del fuoco).</summary>
    public static void PrimoPiano(Window w, bool sempre)
    {
        var h = Handle(w);
        SetWindowPos(h, sempre ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        if (!sempre) SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);   // sopra una volta...
        if (!sempre) SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); // ...poi torna normale
    }

    public static void Ripristina(IntPtr h) { if (IsIconic(h)) ShowWindow(h, 9); }

    // ---- tastiera ----
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    /// <summary>Ctrl+V nel programma che e' davanti.</summary>
    public static void PremiIncolla()
    {
        var i = new INPUT[4];
        i[0].type = 1; i[0].u.ki.wVk = 0x11;
        i[1].type = 1; i[1].u.ki.wVk = 0x56;
        i[2].type = 1; i[2].u.ki.wVk = 0x56; i[2].u.ki.dwFlags = 2;
        i[3].type = 1; i[3].u.ki.wVk = 0x11; i[3].u.ki.dwFlags = 2;
        SendInput(4, i, Marshal.SizeOf<INPUT>());
    }
    public static void PremiInvio()
    {
        var i = new INPUT[2];
        i[0].type = 1; i[0].u.ki.wVk = 0x0D;
        i[1].type = 1; i[1].u.ki.wVk = 0x0D; i[1].u.ki.dwFlags = 2;
        SendInput(2, i, Marshal.SizeOf<INPUT>());
    }
}
