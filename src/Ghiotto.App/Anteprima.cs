using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>L'anteprima "vera" di un file, come nel riquadro di anteprima di Esplora file: il documento si vede dentro
/// e si sfoglia (PDF, Word, Excel, testi, video...). Usa i visualizzatori che Windows ha gia' per quel tipo di file;
/// se per quel tipo non ce n'e' nessuno, o non ce la fa, chi chiama mostra la figura grande (mai "non succede niente").
/// Nel registro: ogni passo che non riesce, con il tipo di file (mai il nome) e l'errore di Windows.</summary>
static class Anteprima
{
    /// <summary>Apre la finestra di anteprima al centro dello schermo. null = per questo file niente visualizzatore di Windows
    /// (non c'e', non si crea, non accetta il file: il motivo e' nel registro). Se si rompe DOPO che la finestra e' comparsa,
    /// la finestra si chiude e viene chiamata <paramref name="nonRiuscita"/>: chi chiama mette la figura grande al suo posto.</summary>
    public static Window? Apri(string file, string nome, Action<Window>? nonRiuscita = null)
    {
        object? visore = null; Window? finestra = null;
        string cosa = Anteprime.Etichetta("file", file), passo = "controllo del file";
        try
        {
            if (!File.Exists(file)) { Percorsi.Scrivi($"anteprima: {cosa}: il file non c'e' piu'"); return null; }
            passo = "ricerca del visualizzatore";
            if (Visualizzatore(Path.GetExtension(file)) is not Guid clsid) { Percorsi.Scrivi($"anteprima: {cosa}: Windows non ha un visualizzatore per questo tipo di file"); return null; }
            // uno acceso per volta, come fa Esplora file: le frecce aprono l'anteprima nuova prima di chiudere la vecchia, e il
            // visualizzatore della vecchia si spegne adesso (due insieme nello stesso processo di Windows si aspettano a vicenda)
            try { spegniQuelloAcceso?.Invoke(); } catch { }
            // nel registro, ogni passo che fa aspettare: cosi' se un visualizzatore di Windows blocca tutto si vede quale e dove
            var orologio = Stopwatch.StartNew();
            void Lento(string cheCosa)
            {
                long ms = orologio.ElapsedMilliseconds; orologio.Restart();
                if (ms >= Lentezza) Percorsi.Scrivi($"anteprima: {cosa}: {cheCosa} ha impiegato {ms} ms");
            }
            passo = "creazione del visualizzatore (CoCreateInstance)";
            visore = Crea(clsid, out var dove);
            Lento("la creazione del visualizzatore");
            if (visore is not IPreviewHandler ph) { Percorsi.Scrivi($"anteprima: {cosa}: il visualizzatore {clsid:B} non e' un visualizzatore di anteprime"); Rilascia(visore); return null; }
            passo = "consegna del file al visualizzatore (Initialize)";
            Inizia(visore, file);
            Lento("la consegna del file al visualizzatore");
            passo = "finestra dell'anteprima";

            var (w, posto, _) = Cornice(nome);
            finestra = w;

            bool partita = false, scaricata = false;
            RECT Dove()
            {
                var dpi = VisualTreeHelper.GetDpi(w);
                var p = posto.TransformToAncestor(w).Transform(new Point(0, 0));
                return new RECT
                {
                    left = (int)Math.Round(p.X * dpi.DpiScaleX), top = (int)Math.Round(p.Y * dpi.DpiScaleY),
                    right = (int)Math.Round((p.X + posto.ActualWidth) * dpi.DpiScaleX), bottom = (int)Math.Round((p.Y + posto.ActualHeight) * dpi.DpiScaleY),
                };
            }
            w.ContentRendered += (_, _) =>
            {
                // (chiusa prima ancora di comparire, con le frecce premute in fretta: il visualizzatore e' gia' stato lasciato andare,
                // non c'e' piu' niente da avviare)
                if (partita || scaricata) return;
                partita = true;
                string fase = "SetWindow";
                try
                {
                    var r = Dove();
                    orologio.Restart();
                    ph.SetWindow(new WindowInteropHelper(w).Handle, ref r);
                    fase = "SetRect"; ph.SetRect(ref r);
                    Lento("la sistemazione nella finestra (SetWindow)");
                    fase = "DoPreview"; ph.DoPreview();
                    Lento("la comparsa del documento (DoPreview)");
                }
                catch (Exception e)
                {   // il visualizzatore non ce l'ha fatta: via questa finestra, e chi ha chiamato mette la figura grande
                    // (se intanto l'hanno chiusa - una freccia, la barra - non c'e' niente da rimpiazzare)
                    if (scaricata) { Percorsi.Scrivi($"anteprima: {cosa}: chiusa mentre partiva ({fase})"); return; }
                    Percorsi.Scrivi($"anteprima: {cosa}: {fase}: " + Registro.Errore(e));
                    try { w.Close(); } catch { }
                    try { nonRiuscita?.Invoke(w); } catch (Exception e2) { Percorsi.Scrivi("anteprima: ripiego sulla figura: " + Registro.Errore(e2)); }
                }
            };
            w.SizeChanged += (_, _) => { if (partita && !scaricata) try { var r = Dove(); ph.SetRect(ref r); } catch { } };
            // PRIMA si dice al visualizzatore di smettere (toglie lui il suo riquadro da dentro la finestra), POI la finestra si
            // chiude: chiudendola con lui ancora dentro, Windows deve aspettare il suo processo
            Action spegni = null!;
            spegni = () =>
            {
                if (scaricata) return;
                scaricata = true;
                if (ReferenceEquals(spegniQuelloAcceso, spegni)) spegniQuelloAcceso = null;
                var t = Stopwatch.StartNew();
                try { ph.Unload(); } catch { }
                long smesso = t.ElapsedMilliseconds;
                Rilascia(visore);
                if (t.ElapsedMilliseconds >= Lentezza) Percorsi.Scrivi($"anteprima: {cosa}: lo spegnimento del visualizzatore ha impiegato {t.ElapsedMilliseconds} ms (Unload {smesso} ms)");
            };
            spegniQuelloAcceso = spegni;
            Stopwatch? chiusura = null;
            w.Closing += (_, _) => { spegni(); chiusura = Stopwatch.StartNew(); };
            w.Closed += (_, _) =>
            {
                spegni();
                if (chiusura is { ElapsedMilliseconds: >= Lentezza } c) Percorsi.Scrivi($"anteprima: {cosa}: la chiusura della finestra ha impiegato {c.ElapsedMilliseconds} ms");
            };
            w.Show();
            Percorsi.Scrivi($"anteprima: {cosa} nel visualizzatore di Windows {clsid:B} ({dove})");
            return w;
        }
        catch (Exception e)
        {
            Percorsi.Scrivi($"anteprima: {cosa}: {passo}: " + Registro.Errore(e));
            try { finestra?.Close(); } catch { }
            Rilascia(visore);
            return null;
        }
    }

    /// <summary>Oltre questi millesimi di secondo un passo del visualizzatore di Windows finisce nel registro.</summary>
    const long Lentezza = 300;
    /// <summary>Spegne il visualizzatore di Windows acceso adesso (ce n'e' al piu' uno).</summary>
    static Action? spegniQuelloAcceso;

    /// <summary>Il visualizzatore dei testi di Windows. Quei file li mostra Ghiotto da se' (<see cref="AnteprimaTesto"/>): lui,
    /// ospitato qui dentro, bloccava Ghiotto per 8-14 secondi quando con le frecce si passava a un altro file, anche con file
    /// di poche righe (il perche' non si e' trovato).</summary>
    static readonly Guid TestiDiWindows = new("1531d583-8375-4d3f-b5fb-d23bbd169f22");
    internal static bool EDeiTestiDiWindows(string estensione) { try { return Visualizzatore(estensione) == TestiDiWindows; } catch { return false; } }

    /// <summary>La finestra delle anteprime dei documenti: in alto il nome, l'aiuto e la X (si sposta trascinando la testata;
    /// Esc e barra spaziatrice la chiudono); sotto, il posto dove va il documento. La usano il visualizzatore di Windows
    /// (qui sotto) e quello col testo che si evidenzia (<see cref="AnteprimaWeb"/>).</summary>
    internal static (Window Finestra, Border Posto, TextBlock Aiuto) Cornice(string nome)
    {
        var wa = SystemParameters.WorkArea;
        var titolo = new TextBlock { Text = nome, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)),
                                     TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
        var aiuto = new TextBlock { Text = AiutoSolito, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73)),
                                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var chiudi = new Button { Content = "✕", Width = 40, FontSize = 18, Focusable = false, Cursor = Cursors.Hand, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        var testata = new DockPanel { Height = 40, Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF7)) };
        DockPanel.SetDock(chiudi, Dock.Right); testata.Children.Add(chiudi);
        DockPanel.SetDock(aiuto, Dock.Right); testata.Children.Add(aiuto);
        testata.Children.Add(titolo);
        var posto = new Border { Background = Brushes.White };
        var tutto = new DockPanel();
        DockPanel.SetDock(testata, Dock.Top); tutto.Children.Add(testata); tutto.Children.Add(posto);
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = true,
            Width = Math.Round(wa.Width * 0.62), Height = Math.Round(wa.Height * 0.86), Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xC7, 0xC7, 0xCC)), BorderThickness = new Thickness(1), Content = tutto, Title = "Anteprima",
        };
        w.Left = wa.Left + (wa.Width - w.Width) / 2; w.Top = wa.Top + (wa.Height - w.Height) / 2;
        testata.MouseLeftButtonDown += (_, _) => { try { w.DragMove(); } catch { } };
        chiudi.Click += (_, _) => w.Close();
        w.PreviewKeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Space) { e.Handled = true; w.Close(); } };
        return (w, posto, aiuto);
    }

    internal const string AiutoSolito = "Frecce: file prima e dopo · barra spaziatrice per chiudere";

    /// <summary>Windows ha un suo visualizzatore di anteprime per questa estensione?</summary>
    internal static bool HaVisualizzatore(string estensione) { try { return Visualizzatore(estensione) != null; } catch { return false; } }

    static void Rilascia(object? o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o); } catch { } }

    /// <summary>Il visualizzatore che Windows ha registrato per questa estensione (lo stesso del riquadro di anteprima di Esplora file).</summary>
    static Guid? Visualizzatore(string estensione)
    {
        if (string.IsNullOrEmpty(estensione)) return null;
        uint n = 128; var sb = new StringBuilder((int)n);
        const uint ASSOCF_INIT_DEFAULTTOSTAR = 0x4; const int ASSOCSTR_SHELLEXTENSION = 16;
        if (AssocQueryString(ASSOCF_INIT_DEFAULTTOSTAR, ASSOCSTR_SHELLEXTENSION, estensione, "{8895b1c6-b41f-4c1c-a562-0d564250836f}", sb, ref n) != 0) return null;
        return Guid.TryParse(sb.ToString(), out var g) ? g : null;
    }

    static object Crea(Guid clsid, out string dove)
    {
        var iunknown = new Guid("00000000-0000-0000-C000-000000000046");
        // prima in un processo a parte (come fa Esplora file: se il visualizzatore si pianta, Ghiotto resta in piedi), poi dentro
        const uint CLSCTX_INPROC_SERVER = 0x1, CLSCTX_LOCAL_SERVER = 0x4;
        dove = "in un processo a parte";
        int fuori = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_LOCAL_SERVER, ref iunknown, out var o);
        if (fuori == 0 && o != null) return o;
        dove = $"dentro Ghiotto; in un processo a parte: 0x{fuori:X8}";
        int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iunknown, out o);
        if (hr != 0 || o == null) Marshal.ThrowExceptionForHR(hr != 0 ? hr : unchecked((int)0x80004005));
        return o!;
    }

    static void Inizia(object visore, string file)
    {
        const uint STGM_READ = 0, STGM_SHARE_DENY_NONE = 0x40;
        if (visore is IInitializeWithStream conFlusso && SHCreateStreamOnFileEx(file, STGM_READ | STGM_SHARE_DENY_NONE, 0, false, null, out var flusso) == 0 && flusso != null)
        {
            conFlusso.Initialize(flusso, STGM_READ);
            return;
        }
        if (visore is IInitializeWithFile conFile) { conFile.Initialize(file, STGM_READ); return; }
        if (visore is IInitializeWithItem conCosa)
        {
            var iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");      // IShellItem
            if (SHCreateItemFromParsingName(file, IntPtr.Zero, ref iid, out var cosa) == 0 && cosa != null) { conCosa.Initialize(cosa, STGM_READ); return; }
        }
        throw new InvalidOperationException("il visualizzatore non accetta il file");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int left, top, right, bottom; }

    [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPreviewHandler
    {
        void SetWindow(IntPtr hwnd, ref RECT prc);
        void SetRect(ref RECT prc);
        void DoPreview();
        void Unload();
        void SetFocus();
        void QueryFocus(out IntPtr phwnd);
        [PreserveSig] int TranslateAccelerator(IntPtr pmsg);
    }

    [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithFile { void Initialize([MarshalAs(UnmanagedType.LPWStr)] string pszFilePath, uint grfMode); }

    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithStream { void Initialize(IStream pstream, uint grfMode); }

    [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithItem { void Initialize([MarshalAs(UnmanagedType.IUnknown)] object psi, uint grfMode); }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(uint flags, int str, string pszAssoc, string pszExtra, StringBuilder pszOut, ref uint pcchOut);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateStreamOnFileEx(string pszFile, uint grfMode, uint dwAttributes, bool fCreate, IStream? pstmTemplate, out IStream? ppstm);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);
}
