using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Il simulatore: una casa finta con Ghiotto vero dentro (Cervello + Conversazione veri, archivio vero su disco),
/// un orologio finto e una "scena" che registra tutto quello che Ghiotto fa (dice, mostra, apre, quando dorme).
/// Si giocano conversazioni intere: frasi dette (col nome o senza), scritte, sentite MENTRE Ghiotto parla
/// (la sua eco mescolata alla voce del papa'), silenzi, minuti che passano.
/// </summary>
public sealed class Simulatore : IScena, IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_sim_" + Guid.NewGuid().ToString("N"));
    public readonly Archivio Arch;
    public readonly Impostazioni Imp;
    public readonly Cervello Cervello;
    public readonly Conversazione Conv;
    public readonly PostaFinta Posta = new();
    public DateTime Adesso;

    /// <summary>Tutto quello che e' successo, in ordine: "Papa': ...", "Ghiotto: ...", "[dorme]", "[apre mail]"...</summary>
    /// <summary>Le attese della conversazione (es. gli 8 secondi tra un "toc toc" e l'altro del promemoria): di solito subito.</summary>
    public Func<TimeSpan, Task> Attesa = _ => Task.CompletedTask;
    public readonly List<string> Registro = new();
    public readonly List<string> Log = new();
    public readonly List<string> Detto = new();
    public ModoAscolto Modo = ModoAscolto.ParolaMagica;
    public bool Dorme = true;
    public bool Nascosto => !Imp.GattoVisibile;
    public List<Risposta> Azioni = new();
    public bool CalendarioAperto { get; set; }

    // cosa "succede" mentre Ghiotto parla: il microfono sente la sua voce e magari anche il papa'
    readonly Queue<Action<string>> durante = new();
    // il filo della prova fa da "filo della finestra" finche' c'e' il simulatore (vedi FiloDellaProva): null dove non serve
    FiloDellaProva? filo = FiloDellaProva.Entra();

    public Simulatore(DateTime? adesso = null)
    {
        Directory.CreateDirectory(dir);
        Adesso = adesso ?? new DateTime(2026, 12, 15, 10, 0, 0);
        Arch = new Archivio(Path.Combine(dir, "a.db"));
        Imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
        Cervello = new Cervello(Arch, Imp, Posta, () => Adesso) { Caso = _ => 0 };
        Conv = new Conversazione(Cervello, Arch, Imp, this, () => Adesso, t => Attesa(t));
        // il classificatore vero dell'app (se c'e'): i test che ne vogliono uno finto lo sostituiscono dopo
        if (ClassificatoreVero.Disponibile) Cervello.Classificatore = ClassificatoreVero.Classifica;
    }

    // (ClearAllPools: la libreria di SQLite tiene aperti per qualche minuto gli archivi gia' chiusi, per riusarli. Ogni prova
    // ha il suo archivio, che non si riusa: da quando la serie intera gira in quattro minuti invece di venti nessuno veniva
    // piu' chiuso prima della fine, e i file aperti - tre per archivio - superavano il massimo del sistema:
    // "unable to open database file" in prove prese a caso.)
    public void Dispose()
    {
        filo?.Esci(); filo = null; Arch.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch { }
    }

    // ------------------------------------------------------------ il papa'
    /// <summary>Il papa' dice una frase (come la consegna il motore voce: wake = c'era il nome).</summary>
    public Simulatore Dice(string frase, bool? wake = null)
    {
        Registro.Add("Papa': " + frase);
        // una persona non riesce a rispondere (e il microfono a consegnare la frase) prima di un secondo e mezzo da quando lui ha finito
        if (!(wake ?? Interprete.HaAttivazione(frase)) && Adesso - haParlato < TimeSpan.FromSeconds(1.5)) Adesso = haParlato.AddSeconds(1.5);
        Conv.Sentito(frase, wake ?? Interprete.HaAttivazione(frase), eco: false);
        Conv.Finito().Wait();
        return this;
    }

    /// <summary>Il microfono risente la voce di Ghiotto (senza nome, non marcata come eco), subito: senza il secondo di attesa del papa'.</summary>
    public Simulatore Eco(string frase)
    {
        Registro.Add("(microfono) " + frase);
        Conv.Sentito(frase, false, eco: false);
        Conv.Finito().Wait();
        return this;
    }
    DateTime haParlato;

    /// <summary>Il papa' scrive nella barra.</summary>
    public Simulatore Scrive(string frase)
    {
        Registro.Add("Papa' (scritto): " + frase);
        Conv.Scritto(frase).Wait();
        Conv.Finito().Wait();
        return this;
    }

    /// <summary>La prossima volta che Ghiotto parla, il microfono sente questo (eco + papa') mentre lui parla.
    /// `sentito` riceve la frase che Ghiotto sta dicendo e ritorna la trascrizione (es. pezzo della sua frase + "fammi vedere le mail").</summary>
    public Simulatore MentreParla(Func<string, string> sentito)
    {
        durante.Enqueue(dice =>
        {
            var t = sentito(dice);
            Registro.Add("(mentre Ghiotto parla) microfono: " + t);
            Conv.Sentito(t, Interprete.HaAttivazione(t), eco: true);
        });
        return this;
    }

    /// <summary>La prossima volta che Ghiotto parla, mentre parla succede questo (un clic sul gatto, per esempio).</summary>
    public Simulatore MentreParlaFa(Action cosa) { durante.Enqueue(_ => { Registro.Add("(mentre Ghiotto parla) azione"); cosa(); }); return this; }

    /// <summary>Passa del tempo (secondi): il timer del sonno gira.</summary>
    public Simulatore Passano(double secondi)
    {
        for (double s = 0; s < secondi; s += 1) { Adesso = Adesso.AddSeconds(1); Conv.Tick(); Conv.Finito().Wait(); }
        return this;
    }

    /// <summary>Il motore voce: dopo una domanda nessuno ha risposto.</summary>
    public Simulatore Silenzio() { Conv.SilenzioDopoDomanda(); return this; }

    public string UltimaRisposta => Detto.Count > 0 ? Detto[^1] : "";
    public string? Promemoria(Appuntamento a) => Cervello.TestoPromemoria(a, a.OraPromemoria);

    // ------------------------------------------------------------ la scena (finta)
    Task IScena.Dire(string testo, bool confuso, string? parlato, CancellationToken stop)
    {
        Dorme = false; haParlato = Adesso;
        Detto.Add(testo);
        Registro.Add("Ghiotto: " + testo + (confuso ? " [faccia confusa]" : ""));
        while (durante.Count > 0 && !stop.IsCancellationRequested) durante.Dequeue()(parlato ?? testo);
        if (stop.IsCancellationRequested) Registro.Add("[interrotto]");
        return Task.CompletedTask;
    }
    void IScena.FermaVoce() { }
    void IScena.Dettato(string testo) { }
    void IScena.RigaDelPapa(string testo) { }
    void IScena.PrimaDiParlare(Risposta r)
    {
        if (r.Azione == Azione.Ricompari) { Imp.GattoVisibile = true; Registro.Add("[ricompare]"); }
        if (r.Mail is { Count: > 0 }) Registro.Add($"[lista mail: {r.Mail.Count}]");
        if (r.Appuntamenti is { Count: > 0 }) Registro.Add($"[lista appuntamenti: {r.Appuntamenti.Count}]");
        // l'elenco dei risultati compare accanto al gatto: nell'app resta 3 minuti, poi la finestra si chiude da sola
        if (r.File is { Count: > 0 } || r.Mail is { Count: > 0 } || r.Appuntamenti is { Count: > 0 }) { ElencoFinoA = Adesso.AddMinutes(3); ProvvisorioFinoA = null; }
    }
    /// <summary>Fino a quando l'elenco dei risultati resta sullo schermo (null = non c'e').</summary>
    public DateTime? ElencoFinoA;
    /// <summary>Fino a quando resta sullo schermo l'elenco PROVVISORIO (quello di mentre il papa' scrive nella barra, senza Invio).</summary>
    public DateTime? ProvvisorioFinoA;
    /// <summary>L'app mette sullo schermo l'elenco provvisorio con queste cose del computer (prende il posto dell'elenco vero, se c'era).</summary>
    public Simulatore DalVivo(params FileTrovato[] cose) { Provvisorio(); Conv.ElencoDalVivo(cose); return this; }
    /// <summary>Lo stesso col tasto Calendario acceso: gli impegni trovati mentre scrive.</summary>
    public Simulatore DalVivo(IReadOnlyList<Appuntamento> impegni) { Provvisorio(); Conv.ElencoDalVivo(null, impegni); return this; }
    /// <summary>Lo stesso col tasto Email acceso: le mail trovate mentre scrive quelle parole.</summary>
    public Simulatore DalVivo(IReadOnlyList<MailTrovata> mail, string parole) { Provvisorio(); Conv.ElencoDalVivo(null, null, mail, parole); return this; }
    /// <summary>Con un tasto acceso non ha trovato niente: l'elenco provvisorio c'e' ma dice solo "Niente tra i video".</summary>
    public Simulatore DalVivoNiente() { Provvisorio(); Conv.ElencoDalVivo(null); return this; }
    /// <summary>L'elenco provvisorio se ne va (la barra e' stata svuotata, o l'hanno chiuso).</summary>
    public Simulatore DalVivoTolto() { ProvvisorioFinoA = null; return this; }
    void Provvisorio() { ProvvisorioFinoA = Adesso.AddMinutes(3); ElencoFinoA = null; }
    bool IScena.ElencoProvvisorioAperto => ProvvisorioFinoA is DateTime finoA && Adesso < finoA;
    bool IScena.RisultatiAperti => ElencoFinoA is DateTime fino && Adesso < fino;
    void IScena.DopoAverParlato(Risposta r)
    {
        Azioni.Add(r);
        if (r.Azione != Azione.Nessuna) Registro.Add($"[{r.Azione}]");
    }
    void IScena.Ascolta(ModoAscolto modo) => Modo = modo;
    Task IScena.Bussa() { Registro.Add("[toc toc]"); return Task.CompletedTask; }
    Task IScena.Addormenta() { Dorme = true; Registro.Add("[dorme]"); return Task.CompletedTask; }
    /// <summary>Il papa' sta scrivendo nella barra (o guarda un'anteprima aperta da li'): finche' e' cosi' il gatto non se ne va.</summary>
    public bool StaScrivendo;
    bool IScena.PuoDormire => !Dorme && !StaScrivendo;
    void IScena.Attivo(bool si) { }
    void IScena.Mostrati() { Registro.Add("[ricompare]"); }
    void IScena.NascondiDormendo() { Registro.Add("[si nasconde]"); }
    public int RisultatiNascosti;
    void IScena.NascondiRisultati() { RisultatiNascosti++; ElencoFinoA = null; ProvvisorioFinoA = null; Registro.Add("[toglie l'elenco dei risultati]"); }
    void IScena.Log(string testo) => Log.Add(testo);

    public override string ToString() => string.Join("\n", Registro);

    /// <summary>
    /// Il "filo della finestra" delle prove. Nell'app una risposta rimasta in fila dietro alla frase che Ghiotto sta dicendo (una
    /// richiesta nuova che lo interrompe) riparte sul filo della finestra, appena questo e' libero. Nelle prove ripartiva sui fili
    /// di xunit: sono pochi (uno per processore) e ci arrivava solo in coda a tutte le classi di prove non ancora cominciate. La
    /// prova intanto aspettava ferma (Finito().Wait()) tenendosi il suo filo fino alla fine di tutte le altre: con quattro classi
    /// ferme cosi' insieme non restava un filo per far ripartire niente e la suite intera non finiva piu' (successo davvero).
    /// Qui quello che resta in fila riparte sul filo della prova stessa, in ordine, quando la prova si ferma ad aspettare:
    /// come nell'app dopo che il giro in corso e' arrivato in fondo, e mai con due fili insieme dentro la conversazione.
    /// Vale solo dove c'e' il contesto che xunit da' a ogni prova: senza contesto (Task.Run, lo strumento "esplora") o con un
    /// contesto messo dalla prova (FiloFinto) resta tutto com'era.
    /// </summary>
    sealed class FiloDellaProva : SynchronizationContext
    {
        readonly SynchronizationContext prima;       // quello di xunit: torna al suo posto quando l'ultimo simulatore e' chiuso
        readonly Thread filo = Thread.CurrentThread;
        readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback fai, object? con)> fila = new();
        int simulatori = 1;                          // quanti simulatori lo usano (una prova ne puo' aprire piu' d'uno)
        volatile bool chiuso;

        FiloDellaProva(SynchronizationContext prima) { this.prima = prima; SetWaitNotificationRequired(); }

        /// <summary>Lo mette sul filo di chi chiama, se li' c'e' il contesto di una prova di xunit (se no torna null e non cambia niente).</summary>
        public static FiloDellaProva? Entra()
        {
            var qui = Current;
            while (qui is FiloDellaProva { chiuso: true } vecchio) qui = vecchio.prima;
            if (qui is FiloDellaProva aperto) { Interlocked.Increment(ref aperto.simulatori); return aperto; }
            if (qui?.GetType().Name != "AsyncTestSyncContext") return null;
            var nuovo = new FiloDellaProva(qui);
            SetSynchronizationContext(nuovo);
            return nuovo;
        }

        /// <summary>Un simulatore e' stato chiuso. Dopo l'ultimo il filo torna com'era, e quello che era ancora in fila non riparte piu'
        /// (la casa finta non c'e' piu').</summary>
        public void Esci()
        {
            if (Interlocked.Decrement(ref simulatori) > 0) return;
            chiuso = true;
            if (Current == this) SetSynchronizationContext(prima);
        }

        public override void Post(SendOrPostCallback d, object? state) { if (!chiuso) fila.Enqueue((d, state)); }
        public override SynchronizationContext CreateCopy() => this;

        /// <summary>Il filo della prova si ferma ad aspettare (Task.Wait e simili passano di qui): prima riparte quello che e' in fila.</summary>
        public override int Wait(IntPtr[] waitHandles, bool waitAll, int millisecondsTimeout)
        {
            if (millisecondsTimeout == 0 || Thread.CurrentThread != filo) return WaitHelper(waitHandles, waitAll, millisecondsTimeout);
            long fine = millisecondsTimeout < 0 ? long.MaxValue : Environment.TickCount64 + millisecondsTimeout;
            while (true)
            {
                while (!chiuso && fila.TryDequeue(out var c)) c.fai(c.con);
                // (a fette corte: una cosa puo' arrivare in fila anche da un altro filo mentre questo aspetta)
                long resta = fine - Environment.TickCount64;
                int esito = WaitHelper(waitHandles, waitAll, (int)Math.Clamp(resta, 0, 2));
                if (esito != WaitHandle.WaitTimeout || resta <= 2) return esito;
            }
        }
    }
}

/// <summary>Posta finta con qualche mail di PayPal.</summary>
public sealed class PostaFinta : ICercaMail
{
    public readonly List<string> Cercate = new();
    static readonly MailTrovata[] PayPal =
    {
        new(new DateTime(2026, 12, 3, 9, 0, 0), "PayPal", "Hai inviato un pagamento", Array.Empty<string>(), null, SalvaMail: () => "pagamento.eml"),
        new(new DateTime(2026, 11, 15, 9, 0, 0), "PayPal", "Ricevuta Enel", Array.Empty<string>(), null, SalvaMail: () => "enel.eml"),
        new(new DateTime(2025, 11, 20, 9, 0, 0), "PayPal", "Estratto conto", Array.Empty<string>(), null, SalvaMail: () => "estratto.eml"),
    };
    // a chi era indirizzata (la posta vera lo cerca nell'indice; qui basta saperlo)
    static readonly Dictionary<string, string> A = new() { ["pagamento.eml"] = "mario rossi", ["enel.eml"] = "luigi bianchi", ["estratto.eml"] = "mario rossi" };
    /// <summary>Altre mail messe dalla prova (oltre a quelle di PayPal): si trovano con le parole del mittente e dell'oggetto.</summary>
    public readonly List<MailTrovata> Altre = new();
    /// <summary>Una mail in piu' nella posta finta ("Auguri di Natale" di Luigi, arrivata il 10 dicembre).</summary>
    public MailTrovata Aggiungi(DateTime data, string mittente, string oggetto, string destinatario = "")
    {
        var m = new MailTrovata(data, mittente, oggetto, Array.Empty<string>(), null, SalvaMail: () => $"{Testo.Normalizza(oggetto).Replace(' ', '_')}.eml");
        Altre.Add(m);
        if (destinatario.Length > 0) aChi[m] = destinatario;
        return m;
    }
    readonly Dictionary<MailTrovata, string> aChi = new(ReferenceEqualityComparer.Instance);
    string Destinatario(MailTrovata m) => aChi.TryGetValue(m, out var d) ? d : A.GetValueOrDefault(m.SalvaMail!(), "");
    bool HaLeParole(MailTrovata m, string[] parole) =>
        parole.All(w => Testo.Normalizza($"{m.Mittente} {m.Oggetto} {Destinatario(m)}").Contains(w));
    /// <summary>Come la posta vera: sa chi manda e a chi (una prova puo' spegnerlo, per la posta che non lo sa).</summary>
    public bool DistingueLePersone { get; set; } = true;
    public IReadOnlyList<MailTrovata> CercaPersone(string parole, string? mittente, string? destinatario, int max = 40, DateTime? da = null, DateTime? a = null)
    {
        static bool HaIlNome(string campo, string? nome) => nome == null
            || Testo.Normalizza(nome).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(x => System.Text.RegularExpressions.Regex.Split(Testo.Normalizza(campo), "[^a-z0-9]+").Any(t => t.StartsWith(x)));
        var w = Testo.Normalizza(parole).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return PayPal.Concat(Altre).Where(m => (da == null || m.Data >= da) && (a == null || m.Data < a))
            .Where(m => HaLeParole(m, w) && HaIlNome(m.Mittente, mittente) && HaIlNome(Destinatario(m), destinatario))
            .OrderByDescending(m => m.Data).Take(max).ToArray();
    }
    public IReadOnlyList<MailTrovata> CercaTutte(string d, int max = 40, DateTime? da = null, DateTime? a = null)
    {
        Cercate.Add(d);
        var parole = Testo.Normalizza(d).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return PayPal.Concat(Altre).Where(m => (da == null || m.Data >= da) && (a == null || m.Data < a))
            .Where(m => HaLeParole(m, parole)).OrderByDescending(m => m.Data).Take(max).ToArray();
    }
    public IReadOnlyList<MailTrovata> Cerca(string d, int max = 5, DateTime? da = null, DateTime? a = null)
    {
        Cercate.Add(d);
        var n = Testo.Normalizza(d);
        var l = n.Length == 0 || n.Contains("paypal") ? PayPal : Array.Empty<MailTrovata>();
        var parole = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return l.Concat(Altre.Where(m => HaLeParole(m, parole))).Where(m => (da == null || m.Data >= da) && (a == null || m.Data < a))
                .OrderByDescending(m => m.Data).Take(max).ToArray();      // (come la posta vera: non piu' di quante ne sono state chieste)
    }
    public IReadOnlyList<MailTrovata> CercaOvunque(string d, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(d, max, da, a);
    public string Correggi(string d) => d;
}
