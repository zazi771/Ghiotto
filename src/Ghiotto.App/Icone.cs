using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ghiotto.App;

/// <summary>
/// La figurina di una cosa trovata, come la mostra Windows: l'icona del programma, la piccola anteprima di una foto,
/// l'icona del tipo di file (il foglio con il programma che lo apre), la cartella. Tutto dal computer, niente rete.
/// </summary>
static class Icone
{
    // (una figura che Windows non ha dato non si ricorda per sempre: vedi FigureChieste)
    static readonly Ghiotto.Core.FigureChieste<ImageSource> gia = new();

    /// <summary>Chiede la figurina senza fermare la finestra: quando e' pronta chiama <paramref name="pronta"/> (sul filo della finestra).</summary>
    /// <param name="subito">la si vuole proprio adesso (l'anteprima con la barra spaziatrice): si richiede anche se poco fa Windows non l'ha data</param>
    /// <param name="mancata">chiamata (sul filo della finestra) se Windows la figura non la da'</param>
    public static void Chiedi(string cosa, int lato, Action<ImageSource> pronta, bool subito = false, Action? mancata = null)
    {
        if (string.IsNullOrWhiteSpace(cosa) || cosa.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) { mancata?.Invoke(); return; }
        var chiave = cosa + "|" + lato;      // la figurina piccola e l'anteprima grande sono due immagini diverse
        switch (gia.Guarda(chiave, Environment.TickCount64, out var c, subito))
        {
            case Ghiotto.Core.FigureChieste<ImageSource>.Stato.Pronta: pronta(c!); return;
            case Ghiotto.Core.FigureChieste<ImageSource>.Stato.MancataDaPoco: mancata?.Invoke(); return;
        }
        var ui = Application.Current?.Dispatcher;
        Task.Run(() =>
        {
            ImageSource? img = null;
            try { img = Prendi(cosa, lato); } catch (Exception e) { Percorsi.Scrivi("icona: " + Ghiotto.Core.Registro.Errore(e)); }
            gia.Arrivata(chiave, img, Environment.TickCount64);
            if (img != null) ui?.BeginInvoke(() => { try { pronta(img); } catch { } });
            else if (mancata != null) ui?.BeginInvoke(() => { try { mancata(); } catch { } });
        });
    }

    static ImageSource? Prendi(string cosa, int lato)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(cosa, IntPtr.Zero, ref iid, out var f) != 0 || f == null)
        {
            // i programmi: "shell:AppsFolder\..." a volte va scritto con il numero della cartella dei programmi
            const string app = "shell:AppsFolder\\";
            if (!cosa.StartsWith(app, StringComparison.OrdinalIgnoreCase)) return null;
            if (SHCreateItemFromParsingName("shell:::{4234d49b-0245-4df3-b780-3893943456e1}\\" + cosa[app.Length..], IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
        }
        IntPtr hbm = IntPtr.Zero;
        try
        {
            // 0 = anteprima se c'e', altrimenti l'icona
            if (f.GetImage(new SIZE { cx = lato, cy = lato }, 0, out hbm) != 0 || hbm == IntPtr.Zero) return null;
            var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // le icone hanno la trasparenza nel quarto byte: la tengo (se e' tutta a zero e' una foto senza trasparenza)
            int w = src.PixelWidth, h = src.PixelHeight, passo = w * 4;
            if (src.Format == PixelFormats.Bgr32 || src.Format == PixelFormats.Bgra32 || src.Format == PixelFormats.Pbgra32)
            {
                var px = new byte[passo * h];
                src.CopyPixels(px, passo, 0);
                bool trasparenza = false;
                for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { trasparenza = true; break; }
                var fatta = BitmapSource.Create(w, h, 96, 96, trasparenza ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, px, passo);
                fatta.Freeze();
                return fatta;
            }
            src.Freeze();
            return src;
        }
        finally
        {
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
            Marshal.ReleaseComObject(f);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr h);
}
