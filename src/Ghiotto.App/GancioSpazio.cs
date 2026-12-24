using System.Runtime.InteropServices;
using System.Windows.Threading;
using Ghiotto.Core;
using Mossa = Ghiotto.Core.TastoAnteprima.Mossa;
using Perche = Ghiotto.Core.TastoAnteprima.Perche;
using Stato = Ghiotto.Core.TastoAnteprima.Stato;
using Tasto = Ghiotto.Core.TastoAnteprima.Tasto;

namespace Ghiotto.App;

/// <summary>
/// La barra spaziatrice dell'anteprima, vista con un "gancio" di tastiera di Windows (WH_KEYBOARD_LL): la lista dei risultati
/// non ha mai la tastiera, quindi il tasto va guardato mentre e' di un altro programma.
/// Il gancio vede ogni tasto di ogni programma (anche quelli premuti da un altro programma al posto delle dita), quindi:
///  - c'e' SOLO mentre serve (il puntatore su una riga, o un'anteprima aperta) e se ne va mezzo secondo dopo;
///  - sta su un filo suo che non fa nient'altro: se la finestra di Ghiotto e' occupata, la tastiera degli altri programmi
///    non rallenta (e Windows non ci toglie il gancio di nascosto perche' rispondiamo tardi);
///  - che cosa e' "nostro" lo decide <see cref="TastoAnteprima"/> (Ghiotto.Core, con le sue prove): qui c'e' solo Windows;
///  - nel registro: quando viene messo e tolto (con l'errore di Windows se non riesce) e perche' una barra e' stata lasciata passare.
/// IL RIPIEGO: se Windows il gancio non lo lascia mettere, la barra si PRENOTA (RegisterHotKey, senza ripetizione) come faceva
/// la versione di prima, solo finche' il puntatore e' su una riga o un'anteprima e' aperta (Esc solo ad anteprima aperta), dallo
/// stesso filo; e nel registro c'e' scritto quale dei due modi e' in uso e con quale errore di Windows.
/// </summary>
sealed class GancioSpazio : IDisposable
{
    const int WH_KEYBOARD_LL = 13, HC_ACTION = 0;
    const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    const uint WM_QUIT = 0x0012, WM_TIMER = 0x0113, WM_HOTKEY = 0x0312, WM_SVEGLIA = 0x8000 + 0x147;      // WM_APP + un numero nostro
    const uint MOD_NOREPEAT = 0x4000;
    const int PrenotaSpazio = 0x5347, PrenotaEsc = 0x5348;      // i numeri dei due tasti prenotati (del filo del gancio)
    const int VK_SPACE = 0x20, VK_ESCAPE = 0x1B, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;      // le frecce: ad anteprima aperta cambiano file
    const uint LLKHF_ALTDOWN = 0x20;

    /// <summary>Per quanto il gancio resta dopo che non serve piu': passando da una riga all'altra non si toglie e rimette.</summary>
    const int Grazia = 500;
    /// <summary>Ogni quanto il filo del gancio si guarda intorno (solo mentre il gancio c'e').</summary>
    const uint Giro = 250;
    /// <summary>Se la finestra non da' segni di vita da cosi' tanto non si inghiotte niente: non aprirebbe nulla.</summary>
    const int Ferma = 2500;
    /// <summary>Ogni quanto il gancio si rimette da capo: Windows lo toglie di nascosto a chi una volta risponde tardi.</summary>
    const int Rinnovo = 10_000;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr Procedura(int codice, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; public uint altro; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Procedura p, IntPtr modulo, uint filo);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int codice, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint min, uint max, uint togli);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostThreadMessage(uint filo, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr proc);
    [DllImport("user32.dll")] static extern bool KillTimer(IntPtr h, UIntPtr id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint cosa);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cosa);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? nome);

    // Windows chiama questa procedura da fuori: resta in un campo per tutta la vita dell'oggetto,
    // altrimenti il garbage collector la porta via e Windows chiama nel vuoto.
    readonly Procedura procedura;
    readonly Dispatcher ui;
    readonly Action<Mossa> fai;                              // sul filo della finestra (apri/chiudi, chiudi, riga prima, riga dopo)
    readonly TastoAnteprima.Ricordi ricordi = new();         // sotto lock: la toccano il gancio e la finestra
    readonly object chiave = new();
    Thread? filo; uint idFilo;                               // sotto lock (chiave)
    volatile int stato;                                      // TastoAnteprima.Stato: lo decide la finestra
    volatile bool chiuso;
    IntPtr lista;                                            // la finestra della lista (Volatile)
    long vivoAlle, mossaDa;                                  // millisecondi (Interlocked): ultimo segno di vita; mossa mandata e non ancora fatta
    // ---- solo il filo del gancio
    IntPtr gancio; UIntPtr sveglia;
    long inutileDa, messoAlle, riprovaAlle;
    int raccontati; bool erroreDetto;
    bool spazioPrenotato, escPrenotato;                      // il ripiego: i tasti prenotati adesso (RegisterHotKey)
    bool gancioRotto, ripiegoDetto, prenotaRotto;            // gia' scritto nel registro (una volta sola finche' il gancio non torna)

    /// <param name="ui">il filo della finestra</param>
    /// <param name="fai">che cosa fare quando la barra (o Esc) e' nostra: viene chiamata sul filo della finestra</param>
    public GancioSpazio(Dispatcher ui, Action<Mossa> fai)
    {
        this.ui = ui; this.fai = fai;
        procedura = Colpo;
        Vivo();
    }

    // ================================================================ dal filo della finestra

    /// <summary>Lo stato della lista: niente da prendere, puntatore su una riga, anteprima aperta. Il gancio c'e' solo negli ultimi due.</summary>
    public void Imposta(Stato s, IntPtr finestraLista)
    {
        Vivo();
        uint id;
        lock (chiave)
        {
            if (chiuso) return;
            Volatile.Write(ref lista, finestraLista);
            bool serve = s != Stato.Spento;
            if (stato == (int)s && (!serve || filo != null)) return;
            stato = (int)s;
            if (serve && filo == null)
            {
                filo = new Thread(Gira) { IsBackground = true, Name = "Ghiotto: barra spaziatrice", Priority = ThreadPriority.AboveNormal };
                filo.Start();
            }
            id = idFilo;
        }
        if (id != 0) PostThreadMessage(id, WM_SVEGLIA, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>La finestra e' viva (lo dice a intervalli mentre il gancio serve): solo allora ha senso inghiottire la barra.</summary>
    public void Vivo() => Interlocked.Exchange(ref vivoAlle, Environment.TickCount64);

    /// <summary>Dov'e' il puntatore sullo schermo (punti veri dello schermo).</summary>
    public static bool Puntatore(out POINT p) => GetCursorPos(out p);

    /// <summary>Questo punto dello schermo e' sopra questa finestra (e non sopra un'altra che la copre)? Vale anche un suo
    /// fumetto: il nome intero del file che compare accanto al puntatore e' una finestrella a parte, figlia della lista.</summary>
    public static bool Sopra(POINT p, IntPtr finestra)
    {
        if (finestra == IntPtr.Zero) return false;
        var h = WindowFromPoint(p);
        if (h == IntPtr.Zero) return false;
        var radice = GetAncestor(h, 2 /* GA_ROOT */);
        if (radice == IntPtr.Zero) radice = h;
        return radice == finestra || GetWindow(radice, 4 /* GW_OWNER */) == finestra;
    }

    public void Dispose()
    {
        uint id; Thread? f;
        lock (chiave)
        {
            if (chiuso) return;
            chiuso = true; stato = (int)Stato.Spento;
            id = idFilo; f = filo;
        }
        if (id != 0) PostThreadMessage(id, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        // il filo toglie il gancio e finisce da solo (non chiama mai la finestra aspettandola: niente stallo)
        try { if (id != 0) f?.Join(500); } catch { }
    }

    // ================================================================ il filo del gancio

    void Gira()
    {
        try
        {
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);          // fa nascere la coda dei messaggi di questo filo
            lock (chiave) idFilo = GetCurrentThreadId();
            Sistema();
            while (!chiuso && GetMessage(out var m, IntPtr.Zero, 0, 0) > 0)
            {
                if (m.message == WM_HOTKEY) Prenotato(unchecked((int)(long)m.wParam));
                else if (m.message == WM_SVEGLIA || m.message == WM_TIMER) Sistema();
            }
        }
        catch (Exception e) { Scrivi("anteprima: filo del gancio: " + Registro.Errore(e)); }
        finally
        {
            // niente resta appeso: ne' il gancio, ne' i tasti prenotati, ne' la sveglia (sono di questo filo: li toglie lui,
            // e solo dopo lascia il posto a un filo nuovo, che riparte alla prossima Imposta)
            try { Togli(); } catch { }
            try { Prenota(default); } catch { }
            try { Sveglia(false); } catch { }
            lock (chiave) { idFilo = 0; filo = null; }
        }
    }

    /// <summary>Mette il gancio se serve e non c'e', lo toglie se c'e' e non serve piu' (dopo la grazia). Se il gancio non si
    /// riesce a mettere, al suo posto prenota i tasti (il ripiego). La sveglia batte finche' c'e' qualcosa da tenere d'occhio.</summary>
    void Sistema()
    {
        long ora = Environment.TickCount64;
        var st = chiuso ? Stato.Spento : (Stato)stato;
        if (chiuso) Togli();
        else if (st != Stato.Spento)
        {
            inutileDa = 0;
            if (gancio == IntPtr.Zero) { if (ora >= riprovaAlle) Metti(ora, nuovo: true); }
            else if (ora - messoAlle >= Rinnovo && !Tenuto(ora)) Rinnova(ora);
        }
        else if (gancio != IntPtr.Zero)
        {
            if (Tenuto(ora)) inutileDa = 0;                   // la barra presa e' ancora giu': il rilascio deve trovarci ancora qui
            else
            {
                if (inutileDa == 0) inutileDa = ora;
                if (sveglia == UIntPtr.Zero || ora - inutileDa >= Grazia) Togli();
            }
        }
        // il ripiego: solo se il gancio non c'e' (non si e' riuscito a mettere) e solo quello che serve in questo momento
        Prenota(gancio != IntPtr.Zero || chiuso ? default
                : TastoAnteprima.DaPrenotare(st, st == Stato.SuUnaRiga && GetCursorPos(out var p) && Sopra(p, Volatile.Read(ref lista)), Viva(ora)));
        Sveglia(!chiuso && (st != Stato.Spento || gancio != IntPtr.Zero));
    }

    /// <summary>La finestra di Ghiotto da' segni di vita (e non ha una mossa mandata da troppo e non ancora fatta)?</summary>
    bool Viva(long ora)
    {
        long attesa = Interlocked.Read(ref mossaDa);
        return ora - Interlocked.Read(ref vivoAlle) < Ferma && (attesa == 0 || ora - attesa < Ferma);
    }

    void Sveglia(bool serve)
    {
        if (serve && sveglia == UIntPtr.Zero) sveglia = SetTimer(IntPtr.Zero, UIntPtr.Zero, Giro, IntPtr.Zero);
        else if (!serve && sveglia != UIntPtr.Zero) { KillTimer(IntPtr.Zero, sveglia); sveglia = UIntPtr.Zero; }
    }

    // ---------------------------------------------------------------- il ripiego: i tasti prenotati (come nella versione di prima)

    /// <summary>Prenota a Windows i tasti che servono adesso e lascia liberi gli altri. Un tasto prenotato Windows lo toglie a
    /// tutti i programmi: per questo resta prenotato solo finche' il puntatore e' su una riga o un'anteprima e' aperta.</summary>
    void Prenota(TastoAnteprima.Prenotati vuole)
    {
        Prenota(ref spazioPrenotato, vuole.Spazio, PrenotaSpazio, VK_SPACE, "la barra spaziatrice");
        Prenota(ref escPrenotato, vuole.Esc, PrenotaEsc, VK_ESCAPE, "Esc");
    }

    void Prenota(ref bool prenotato, bool serve, int numero, int vk, string nome)
    {
        if (serve == prenotato) return;
        if (!serve)
        {
            prenotato = false;
            if (!UnregisterHotKey(IntPtr.Zero, numero)) Scrivi($"anteprima: {nome} prenotata non si lascia liberare: errore di Windows {Marshal.GetLastWin32Error()}");
            return;
        }
        if (RegisterHotKey(IntPtr.Zero, numero, MOD_NOREPEAT, (uint)vk))
        {
            prenotato = true;
            if (!ripiegoDetto) { ripiegoDetto = true; Scrivi($"anteprima: in uso il tasto prenotato (RegisterHotKey) al posto del gancio: {nome} e' prenotata finche' il puntatore e' su una riga"); }
            return;
        }
        int errore = Marshal.GetLastWin32Error();
        if (!prenotaRotto) { prenotaRotto = true; Scrivi($"anteprima: nemmeno il tasto prenotato riesce ({nome}): errore di Windows {errore}. La barra spaziatrice non aprira' l'anteprima"); }
    }

    /// <summary>E' arrivato un tasto prenotato (Windows l'ha gia' tolto al programma che aveva la tastiera).</summary>
    void Prenotato(int numero)
    {
        var tasto = numero == PrenotaSpazio ? Tasto.Spazio : numero == PrenotaEsc ? Tasto.Esc : Tasto.Altro;
        var mossa = TastoAnteprima.DaPrenotato(tasto, (Stato)stato);
        if (mossa != Mossa.Niente) Manda(mossa, Environment.TickCount64);
    }

    /// <summary>La mossa va fatta sul filo della finestra; finche' non l'ha fatta si sa da quando aspetta.</summary>
    void Manda(Mossa mossa, long ora)
    {
        Interlocked.CompareExchange(ref mossaDa, ora, 0);
        ui.BeginInvoke(DispatcherPriority.Normal, () => { Interlocked.Exchange(ref mossaDa, 0); fai(mossa); });
    }

    bool Tenuto(long ora) { lock (ricordi) return ricordi.Tenuto(ora); }

    void Metti(long ora, bool nuovo)
    {
        if (nuovo) lock (ricordi) ricordi.Ricomincia(Giu(VK_SPACE), Giu(VK_ESCAPE), ora, Giu(VK_UP), Giu(VK_DOWN), Giu(VK_LEFT), Giu(VK_RIGHT));
        var h = SetWindowsHookEx(WH_KEYBOARD_LL, procedura, GetModuleHandle(null), 0);
        int errore = h == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
        if (h == IntPtr.Zero)
        {   // (a seconda del Windows il modulo lo vuole o non lo vuole)
            h = SetWindowsHookEx(WH_KEYBOARD_LL, procedura, IntPtr.Zero, 0);
            if (h == IntPtr.Zero)
            {
                int errore2 = Marshal.GetLastWin32Error();
                riprovaAlle = ora + 5000;
                // (una riga sola finche' dura: si riprova ogni 5 secondi, e intanto vale il ripiego)
                if (!gancioRotto)
                {
                    gancioRotto = true;
                    Scrivi($"anteprima: gancio della tastiera NON messo: errore di Windows {errore} (senza modulo: {errore2}). Ripiego sul tasto prenotato (RegisterHotKey), come nella versione di prima");
                }
                return;
            }
        }
        gancio = h; messoAlle = ora; inutileDa = 0;
        Sveglia(true);
        bool dopoIlRipiego = gancioRotto;
        gancioRotto = false; ripiegoDetto = false; prenotaRotto = false;
        if (!nuovo && !dopoIlRipiego) return;
        raccontati = 0;
        Scrivi("anteprima: in uso il gancio della tastiera" + (errore != 0 ? $" (messo al secondo tentativo; il primo: errore di Windows {errore})" : "")
               + (dopoIlRipiego ? " (adesso si lascia mettere: niente piu' tasto prenotato)" : "")
               + (sveglia == UIntPtr.Zero ? " (senza sveglia: si togliera' subito quando non serve)" : ""));
    }

    /// <summary>Toglie e rimette: se Windows l'aveva tolto di nascosto (lo si capisce perche' non lo trova piu') torna a funzionare.</summary>
    void Rinnova(long ora)
    {
        bool cera = UnhookWindowsHookEx(gancio);
        int errore = cera ? 0 : Marshal.GetLastWin32Error();
        gancio = IntPtr.Zero;
        if (!cera) Scrivi($"anteprima: il gancio della tastiera non c'era piu' (errore di Windows {errore}): rimesso");
        Metti(ora, nuovo: false);
    }

    void Togli()
    {
        if (gancio == IntPtr.Zero) return;
        bool ok = UnhookWindowsHookEx(gancio);
        int errore = ok ? 0 : Marshal.GetLastWin32Error();
        gancio = IntPtr.Zero; inutileDa = 0;
        Scrivi(ok ? "anteprima: gancio della tastiera tolto" : $"anteprima: gancio della tastiera tolto, ma Windows non lo trovava piu' (errore {errore})");
    }

    static bool Giu(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    // ---------------------------------------------------------------- ogni tasto di ogni programma passa di qui: deve essere svelto

    IntPtr Colpo(int codice, IntPtr w, IntPtr l)
    {
        try
        {
            if (codice == HC_ACTION && Inghiotte(unchecked((int)(long)w), l)) return (IntPtr)1;
        }
        catch (Exception e)
        {
            if (!erroreDetto) { erroreDetto = true; Scrivi("anteprima: gancio: " + Registro.Errore(e)); }
        }
        return CallNextHookEx(IntPtr.Zero, codice, w, l);
    }

    bool Inghiotte(int msg, IntPtr l)
    {
        bool giu = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        if (!giu && msg is not (WM_KEYUP or WM_SYSKEYUP)) return false;
        int vk = Marshal.ReadInt32(l);                        // KBDLLHOOKSTRUCT.vkCode
        uint segni = unchecked((uint)Marshal.ReadInt32(l, 8)); // KBDLLHOOKSTRUCT.flags
        var tasto = vk switch
        {
            VK_SPACE => Tasto.Spazio, VK_ESCAPE => Tasto.Esc,
            VK_UP => Tasto.FrecciaSu, VK_DOWN => Tasto.FrecciaGiu, VK_LEFT => Tasto.FrecciaSinistra, VK_RIGHT => Tasto.FrecciaDestra,
            _ => Tasto.Altro,
        };
        var st = (Stato)stato;
        long ora = Environment.TickCount64;
        bool mod = false, sullaLista = false, vivo = true;
        if (giu && tasto != Tasto.Altro && st != Stato.Spento)
        {
            // (i tasti premuti da un altro programma al posto delle dita valgono come gli altri: non si guarda da dove vengono)
            mod = (segni & LLKHF_ALTDOWN) != 0 || Giu(VK_CONTROL) || Giu(VK_MENU) || Giu(VK_LWIN) || Giu(VK_RWIN);
            vivo = Viva(ora);
            if (st == Stato.SuUnaRiga) sullaLista = GetCursorPos(out var p) && Sopra(p, Volatile.Read(ref lista));
        }
        TastoAnteprima.Esito e;
        lock (ricordi) e = TastoAnteprima.Decidi(ricordi, tasto, giu, mod, st, sullaLista, vivo, ora);
        if (e.Mossa != Mossa.Niente) Manda(e.Mossa, ora);
        else if (e.Perche is not (Perche.NonConta or Perche.Spento or Perche.Preso)) Racconta(e.Perche);
        return e.Inghiotti;
    }

    /// <summary>Perche' la barra e' stata lasciata passare: una riga per motivo ogni volta che il gancio viene messo
    /// (chi scrive con il puntatore su una riga non riempie il registro).</summary>
    void Racconta(Perche p)
    {
        int bit = 1 << (int)p;
        if ((raccontati & bit) != 0) return;
        raccontati |= bit;
        Scrivi("anteprima: barra spaziatrice (o Esc, o una freccia) lasciata passare: " + p switch
        {
            Perche.Modificatori => "Ctrl, Alt o il tasto Windows e' premuto",
            Perche.FinestraFerma => "la finestra di Ghiotto e' occupata",
            Perche.FuoriDallaLista => "il puntatore non e' piu' sopra la lista",
            _ => p.ToString(),
        });
    }

    /// <summary>Nel registro, ma da un altro filo: scrivere su disco puo' essere lento e questo filo deve restare svelto.</summary>
    static void Scrivi(string riga) => ThreadPool.UnsafeQueueUserWorkItem(static r => Percorsi.Scrivi(r), riga, preferLocal: false);
}
