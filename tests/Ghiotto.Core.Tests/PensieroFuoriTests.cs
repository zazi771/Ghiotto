using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

// Decisione 18: la ricerca nel computer (e nella posta) non deve bloccare la finestra.
// Nell'app il cervello pensa su un altro filo e la conversazione riprende sul filo della finestra; qui il filo della finestra
// e' un filo finto con la sua coda (FiloFinto), il motore di ricerca e la posta si possono fermare a meta' (un cancello),
// e la voce puo' durare finche' non la si interrompe: si prova che il filo della finestra resta libero, che le frasi
// rispondono nell'ordine in cui sono arrivate, che il cervello non lavora mai da due parti e che niente resta bloccato.

/// <summary>Un filo solo con la sua coda, come quello della finestra dell'app: tutto quello che gli si manda gira li', una cosa alla volta.</summary>
sealed class FiloFinto : SynchronizationContext, IDisposable
{
    /// <summary>Quanto si aspetta al massimo una cosa che DEVE succedere (la macchina delle prove puo' essere molto carica).</summary>
    public static readonly TimeSpan Limite = TimeSpan.FromSeconds(90);
    readonly BlockingCollection<(SendOrPostCallback fai, object? con)> coda = new();
    readonly Thread filo;
    public readonly ConcurrentQueue<Exception> Errori = new();
    public bool Qui => Thread.CurrentThread == filo;

    public FiloFinto()
    {
        filo = new Thread(Gira) { IsBackground = true, Name = "filo finto della finestra" };
        filo.Start();
    }

    void Gira()
    {
        SetSynchronizationContext(this);
        foreach (var (fai, con) in coda.GetConsumingEnumerable())
            try { fai(con); } catch (Exception e) { Errori.Enqueue(e); }
    }

    public override void Post(SendOrPostCallback d, object? state) => coda.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Qui) { d(state); return; }
        var fatto = new ManualResetEventSlim();
        ExceptionDispatchInfo? errore = null;
        coda.Add((_ => { try { d(state); } catch (Exception e) { errore = ExceptionDispatchInfo.Capture(e); } finally { fatto.Set(); } }, null));
        if (!fatto.Wait(Limite)) throw new TimeoutException("il filo finto della finestra e' bloccato: non ha fatto in tempo quello che gli e' stato chiesto");
        errore?.Throw();
    }

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Fa una cosa sul filo della finestra e torna quando e' fatta (non quando sono finite le attese che ha cominciato).</summary>
    public void Fai(Action a) => Send(_ => a(), null);
    public T Fai<T>(Func<T> f) { T r = default!; Send(_ => r = f(), null); return r; }
    public void Dispose() => coda.CompleteAdding();
}

/// <summary>Conta chi sta lavorando "dentro" il cervello (nel motore, nella posta): se due fili ci sono insieme, o se qualcuno tocca
/// il cervello mentre un altro filo e' fermo dentro una ricerca, lo segna.</summary>
sealed class Sonda
{
    int dentro; int filoDentro;
    public int MassimoInsieme, Violazioni;

    public IDisposable Entra()
    {
        int n = Interlocked.Increment(ref dentro);
        int visto; do { visto = Volatile.Read(ref MassimoInsieme); } while (n > visto && Interlocked.CompareExchange(ref MassimoInsieme, n, visto) != visto);
        if (n > 1) Interlocked.Increment(ref Violazioni);
        Volatile.Write(ref filoDentro, Environment.CurrentManagedThreadId);
        return new Uscita(this);
    }

    /// <summary>Il cervello sta facendo una cosa veloce (sceglie una frase): non deve succedere mentre un ALTRO filo e' fermo in una ricerca.</summary>
    public void Tocca()
    {
        if (Volatile.Read(ref dentro) > 0 && Volatile.Read(ref filoDentro) != Environment.CurrentManagedThreadId) Interlocked.Increment(ref Violazioni);
    }

    sealed class Uscita : IDisposable
    {
        readonly Sonda s; int fatto;
        public Uscita(Sonda s) => this.s = s;
        public void Dispose() { if (Interlocked.Exchange(ref fatto, 1) == 0) Interlocked.Decrement(ref s.dentro); }
    }
}

/// <summary>Il motore di ricerca finto che si puo' fermare: a cancello chiuso chi cerca resta li' finche' non lo si riapre.</summary>
sealed class ComputerLento : ICercaFile
{
    readonly ComputerFinto vero = new();
    readonly Sonda sonda;
    public readonly ManualResetEventSlim Cancello = new(true);
    /// <summary>Un gettone per ogni ricerca arrivata al motore.</summary>
    public readonly SemaphoreSlim Arrivate = new(0);
    public readonly ConcurrentQueue<(string testo, string filtro, int filo)> Chieste = new();
    public string Filtro { get; set; } = "";
    public ComputerLento(Sonda sonda) => this.sonda = sonda;

    public RisultatoFile? Cerca(string testo, int max = 20)
    {
        using var _ = sonda.Entra();
        Chieste.Enqueue((testo, Filtro, Environment.CurrentManagedThreadId));
        Arrivate.Release();
        if (!Cancello.Wait(FiloFinto.Limite)) throw new TimeoutException("il cancello del motore finto non si e' mai aperto");
        vero.Filtro = Filtro;
        return vero.Cerca(testo, max);
    }
}

/// <summary>La posta finta che si puo' fermare, come il motore.</summary>
sealed class PostaLenta : ICercaMail
{
    readonly PostaFinta vera = new();
    readonly Sonda sonda;
    public readonly ManualResetEventSlim Cancello = new(true);
    public readonly SemaphoreSlim Arrivate = new(0);
    public readonly ConcurrentQueue<int> Fili = new();
    public PostaLenta(Sonda sonda) => this.sonda = sonda;

    T Lenta<T>(Func<T> cerca)
    {
        using var _ = sonda.Entra();
        Fili.Enqueue(Environment.CurrentManagedThreadId);
        Arrivate.Release();
        if (!Cancello.Wait(FiloFinto.Limite)) throw new TimeoutException("il cancello della posta finta non si e' mai aperto");
        return cerca();
    }
    public IReadOnlyList<MailTrovata> Cerca(string d, int max = 5, DateTime? da = null, DateTime? a = null) => Lenta(() => vera.Cerca(d, max, da, a));
    public IReadOnlyList<MailTrovata> CercaOvunque(string d, int max = 40, DateTime? da = null, DateTime? a = null) => Lenta(() => vera.CercaOvunque(d, max, da, a));
    public IReadOnlyList<MailTrovata> CercaTutte(string d, int max = 40, DateTime? da = null, DateTime? a = null) => Lenta(() => vera.CercaTutte(d, max, da, a));
    public string Correggi(string d) => d;
}

/// <summary>Una casa di prova fatta come l'app: la conversazione gira sul filo finto della finestra, il cervello pensa fuori,
/// motore e posta si possono fermare, la voce puo' durare finche' non la interrompono. Segna tutto quello che succede.</summary>
sealed class CasaLenta : IScena, IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_lenta_" + Guid.NewGuid().ToString("N"));
    public readonly FiloFinto Filo = new();
    public readonly Sonda Sonda = new();
    public readonly Archivio Arch;
    public readonly Impostazioni Imp;
    public readonly Cervello Cervello;
    public readonly Conversazione Conv;
    public readonly ComputerLento Computer;
    public readonly PostaLenta Posta;
    public DateTime Adesso = new(2026, 12, 15, 10, 0, 0);

    // quello che succede, in ordine (lo scrive solo il filo della finestra)
    public readonly List<string> Fatti = new(), Detto = new(), Parlato = new(), Log = new();
    /// <summary>Le volte che la conversazione ha toccato la scena da un filo che non e' quello della finestra: deve restare vuoto.</summary>
    public readonly ConcurrentQueue<string> FuoriFilo = new();
    /// <summary>La voce dura finche' non la interrompono (o finche' non si chiama <see cref="FinisciDiParlare"/>): come nell'app.</summary>
    public bool VoceLenta;
    public ModoAscolto Modo = ModoAscolto.ParolaMagica;
    TaskCompletionSource? voce;

    public CasaLenta(bool fuori = true, bool rientroDetto = false)
    {
        Directory.CreateDirectory(dir);
        Computer = new ComputerLento(Sonda); Posta = new PostaLenta(Sonda);
        Arch = new Archivio(Path.Combine(dir, "a.db"));
        Imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
        Cervello = new Cervello(Arch, Imp, Posta, () => Adesso) { Caso = _ => { Sonda.Tocca(); return 0; }, Computer = Computer };
        Conv = new Conversazione(Cervello, Arch, Imp, this, () => Adesso, _ => Task.CompletedTask);
        // come nell'app: il cervello pensa fuori e si torna sul filo della finestra (detto a mano, o quello di chi chiama)
        if (fuori && rientroDetto) Conv.PensaFuori(a => Filo.Post(_ => a(), null));
        else if (fuori) Conv.PensaFuori();
    }

    public void Dispose()
    {
        Computer.Cancello.Set(); Posta.Cancello.Set();
        try { Quiete(); } catch { }
        Filo.Dispose(); Arch.Dispose();
        try { Directory.Delete(dir, true); } catch { }
    }

    // ------------------------------------------------------------ il papa' (tutto passa dal filo della finestra, come nell'app)
    /// <summary>Scrive nella barra e torna SUBITO (appena il filo della finestra ha preso la frase): il compito finisce quando ha risposto.</summary>
    public Task Scrive(string frase) => Filo.Fai(() => { Fatti.Add("Papa' (scritto): " + frase); return Conv.Scritto(frase); });
    public void Sente(string frase, bool eco = false) => Filo.Fai(() => { Fatti.Add("Papa': " + frase); Conv.Sentito(frase, Interprete.HaAttivazione(frase), eco); });
    public T Leggi<T>(Func<T> f) => Filo.Fai(f);
    public List<string> DettoFinora() => Filo.Fai(() => Detto.ToList());
    public List<string> FattiFinora() => Filo.Fai(() => Fatti.ToList());
    public List<string> LogFinora() => Filo.Fai(() => Log.ToList());
    public void FinisciDiParlare() => Filo.Fai(() => { voce?.TrySetResult(); });

    /// <summary>Aspetta che sia tutto finito: pensieri, risposte partite, frasi in fila.</summary>
    public void Quiete()
    {
        var t = Filo.Fai(() => Conv.Finito());
        if (!t.Wait(FiloFinto.Limite)) throw new TimeoutException("la conversazione non finisce mai:\n" + string.Join("\n", Fatti));
    }

    public static void Finisce(Task t, string cosa)
    {
        if (!t.Wait(FiloFinto.Limite)) throw new TimeoutException(cosa + ": non e' mai finito");
    }

    /// <summary>Il filo della finestra gira ancora? Gli si mandano tante cose e devono girare tutte, subito.</summary>
    public void IlFiloGira()
    {
        int giri = 0;
        for (int i = 0; i < 200; i++) Filo.Post(_ => giri++, null);
        Assert.Equal(200, Filo.Fai(() => giri));
    }

    public override string ToString() => string.Join("\n", Fatti);

    // ------------------------------------------------------------ la scena
    void Tocco(string cosa) { if (!Filo.Qui) FuoriFilo.Enqueue(cosa + " dal filo " + Environment.CurrentManagedThreadId); }

    Task IScena.Dire(string testo, bool confuso, string? parlato, CancellationToken stop)
    {
        Tocco("Dire"); Detto.Add(testo); Parlato.Add(parlato ?? testo); Fatti.Add("Ghiotto: " + testo);
        if (!VoceLenta) return Task.CompletedTask;
        var t = voce = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stop.Register(() => { Fatti.Add("[interrotto]"); t.TrySetResult(); });
        return t.Task;
    }
    void IScena.FermaVoce() => Tocco("FermaVoce");
    void IScena.Dettato(string testo) => Tocco("Dettato");
    void IScena.RigaDelPapa(string testo) => Tocco("RigaDelPapa");
    void IScena.PrimaDiParlare(Risposta r)
    {
        Tocco("PrimaDiParlare");
        if (r.Azione == Azione.Ricompari) Imp.GattoVisibile = true;
        if (r.File is { Count: > 0 }) Fatti.Add($"[elenco: {r.File.Count}]");
        if (r.Mail is { Count: > 0 }) Fatti.Add($"[mail: {r.Mail.Count}]");
    }
    void IScena.DopoAverParlato(Risposta r) { Tocco("DopoAverParlato"); if (r.Azione != Azione.Nessuna) Fatti.Add($"[{r.Azione}]"); }
    void IScena.Ascolta(ModoAscolto modo) { Tocco("Ascolta"); Modo = modo; }
    Task IScena.Bussa() { Tocco("Bussa"); Fatti.Add("[toc toc]"); return Task.CompletedTask; }
    Task IScena.Addormenta() { Tocco("Addormenta"); Fatti.Add("[dorme]"); return Task.CompletedTask; }
    bool IScena.PuoDormire => true;
    bool IScena.CalendarioAperto => false;
    void IScena.Attivo(bool si) => Tocco("Attivo");
    void IScena.Mostrati() { Tocco("Mostrati"); Fatti.Add("[ricompare]"); }
    void IScena.NascondiDormendo() { Tocco("NascondiDormendo"); Fatti.Add("[si nasconde]"); }
    void IScena.NascondiRisultati() { Tocco("NascondiRisultati"); Fatti.Add("[toglie l'elenco]"); }
    void IScena.Log(string testo) { Tocco("Log"); Log.Add(testo); }
}

public class PensatoioTests
{
    /// <summary>Su un filo senza contesto (le prove a volte ne hanno uno loro): cosi' "in linea" e' proprio in linea.</summary>
    static void SenzaContesto(Action prova)
    {
        ExceptionDispatchInfo? errore = null;
        var t = new Thread(() => { try { prova(); } catch (Exception e) { errore = ExceptionDispatchInfo.Capture(e); } }) { IsBackground = true };
        t.Start();
        Assert.True(t.Join(FiloFinto.Limite), "la prova non finisce");
        errore?.Throw();
    }

    [Fact]
    public void InLinea_IlPensieroGiraSubitoSulFiloDiChiChiama()
    {
        var p = new Pensatoio();
        int filo = -1;
        var pensiero = p.Pensa(() => { filo = Environment.CurrentManagedThreadId; return 7; });
        Assert.True(pensiero.IsCompleted);
        Assert.Equal(7, pensiero.GetResult());
        Assert.Equal(Environment.CurrentManagedThreadId, filo);
        Assert.False(p.Occupato);
        Assert.True(p.Libero().IsCompleted);
        bool fatto = false;
        Assert.False(p.Rimanda(() => fatto = true));       // libero: non mette da parte niente, chi chiama va avanti da se'
        Assert.False(fatto);
        Assert.True(p.Fermo().IsCompleted);
    }

    [Fact]
    public void InLinea_UnErroreDelPensieroArrivaAChiLoAspetta()
    {
        var p = new Pensatoio();
        var pensiero = p.Pensa<int>(() => throw new InvalidOperationException("rotto"));
        Assert.True(pensiero.IsCompleted);                  // non scoppia quando lo si chiede...
        var e = Assert.Throws<InvalidOperationException>(() => pensiero.GetResult());   // ...ma quando lo si aspetta
        Assert.Equal("rotto", e.Message);
        Assert.False(p.Occupato);
    }

    [Fact]
    public void Fuori_SenzaUnFiloSuCuiTornare_RestaInLinea() => SenzaContesto(() =>
    {
        var p = new Pensatoio { Fuori = true };
        int filo = -1;
        var pensiero = p.Pensa(() => { filo = Environment.CurrentManagedThreadId; return "ok"; });
        Assert.True(pensiero.IsCompleted);
        Assert.Equal(Environment.CurrentManagedThreadId, filo);
        Assert.Equal("ok", pensiero.GetResult());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fuori_IlPensieroGiraSuUnAltroFilo_EChiAspettaRiparteSulSuo_PrimaDiQuelliInFila(bool rientroDetto)
    {
        using var filo = new FiloFinto();
        var p = new Pensatoio { Fuori = true };
        if (rientroDetto) p.Rientro = a => filo.Post(_ => a(), null);
        var ordine = new List<string>();
        using var cancello = new ManualResetEventSlim(false);
        int filoDelPensiero = -1;

        async Task ChiPensa()
        {
            ordine.Add("comincia");
            int r = await p.Pensa(() => { filoDelPensiero = Environment.CurrentManagedThreadId; cancello.Wait(FiloFinto.Limite); return 42; });
            ordine.Add($"pensato {r}, sul filo della finestra: {filo.Qui}");
        }
        async Task InFila(string nome) { await p.Libero(); ordine.Add($"{nome}, sul filo della finestra: {filo.Qui}, libero: {!p.Occupato}"); }

        var pensa = filo.Fai(() => ChiPensa());
        Task a = Task.CompletedTask, c = Task.CompletedTask;
        filo.Fai(() =>
        {
            Assert.True(p.Occupato);
            Assert.False(p.Libero().IsCompleted);
            a = InFila("a");
            Assert.True(p.Rimanda(() => ordine.Add("b")));
            c = InFila("c");
        });
        // finche' il pensiero e' fermo non riparte nessuno, e il filo della finestra resta libero
        Assert.Equal(new[] { "comincia" }, filo.Fai(() => ordine.ToList()));
        Assert.False(pensa.IsCompleted);
        Assert.False(p.Fermo().IsCompleted);
        cancello.Set();
        CasaLenta.Finisce(Task.WhenAll(pensa, a, c, p.Fermo()), "il pensiero");
        Assert.Equal(new[]
        {
            "comincia", "pensato 42, sul filo della finestra: True",
            "a, sul filo della finestra: True, libero: True", "b", "c, sul filo della finestra: True, libero: True",
        }, filo.Fai(() => ordine.ToList()));
        Assert.NotEqual(-1, filoDelPensiero);
        Assert.False(filo.Fai(() => Environment.CurrentManagedThreadId) == filoDelPensiero, "il pensiero ha girato sul filo della finestra");
        Assert.False(p.Occupato);
        Assert.Empty(filo.Errori);
    }

    [Fact]
    public void Fuori_UnoInFilaCheSiMetteAPensare_FaAspettareQuelliDietro()
    {
        using var filo = new FiloFinto();
        var p = new Pensatoio { Fuori = true };
        var ordine = new List<string>();
        using var primo = new ManualResetEventSlim(false);
        using var secondo = new ManualResetEventSlim(false);
        using var secondoPartito = new ManualResetEventSlim(false);
        int insieme = 0, massimo = 0;
        int Lavora(ManualResetEventSlim cancello, int r, ManualResetEventSlim? partito = null)
        {
            int n = Interlocked.Increment(ref insieme); massimo = Math.Max(massimo, n);
            partito?.Set();
            cancello.Wait(FiloFinto.Limite);
            Interlocked.Decrement(ref insieme);
            return r;
        }
        async Task Uno() { ordine.Add("uno comincia"); ordine.Add("uno ha pensato " + await p.Pensa(() => Lavora(primo, 1))); }
        async Task Due() { await p.Libero(); ordine.Add("due comincia"); ordine.Add("due ha pensato " + await p.Pensa(() => Lavora(secondo, 2, secondoPartito))); }
        async Task Tre() { await p.Libero(); ordine.Add("tre"); }

        var compiti = filo.Fai(() => new[] { Uno(), Due(), Tre() });
        Assert.Equal(new[] { "uno comincia" }, filo.Fai(() => ordine.ToList()));
        primo.Set();
        Assert.True(secondoPartito.Wait(FiloFinto.Limite), "il secondo pensiero non parte");
        // il secondo pensa: il terzo, che era dietro, aspetta ancora
        Assert.Equal(new[] { "uno comincia", "uno ha pensato 1", "due comincia" }, filo.Fai(() => ordine.ToList()));
        Assert.True(filo.Fai(() => p.Occupato));
        secondo.Set();
        CasaLenta.Finisce(Task.WhenAll(compiti), "i tre compiti");
        Assert.Equal(new[] { "uno comincia", "uno ha pensato 1", "due comincia", "due ha pensato 2", "tre" }, filo.Fai(() => ordine.ToList()));
        Assert.Equal(1, massimo);
        Assert.Empty(filo.Errori);
    }

    [Fact]
    public void Fuori_UnErroreDelPensieroArrivaSulFiloDellaFinestra_EPoiSiPensaAncora()
    {
        using var filo = new FiloFinto();
        var p = new Pensatoio { Fuori = true };
        var ordine = new List<string>();
        async Task Rotto()
        {
            try { await p.Pensa<int>(() => throw new InvalidOperationException("rotto")); ordine.Add("non doveva arrivare qui"); }
            catch (InvalidOperationException e) { ordine.Add($"errore '{e.Message}' sul filo della finestra: {filo.Qui}"); }
        }
        async Task Sano() { await p.Libero(); ordine.Add("poi " + await p.Pensa(() => 5)); }
        var compiti = filo.Fai(() => new[] { Rotto(), Sano() });
        CasaLenta.Finisce(Task.WhenAll(compiti), "i due compiti");
        CasaLenta.Finisce(p.Fermo(), "il pensatoio");
        Assert.Equal(new[] { "errore 'rotto' sul filo della finestra: True", "poi 5" }, filo.Fai(() => ordine.ToList()));
        Assert.False(p.Occupato);
    }

    [Fact]
    public void Fuori_UnaCosaInFilaCheSiRompe_NonLasciaFermiQuelliDietro()
    {
        using var filo = new FiloFinto();
        var p = new Pensatoio { Fuori = true };
        var ordine = new List<string>();
        using var cancello = new ManualResetEventSlim(false);
        async Task ChiPensa() { await p.Pensa(() => { cancello.Wait(FiloFinto.Limite); return 0; }); ordine.Add("pensato"); }
        async Task Dietro() { await p.Libero(); ordine.Add("dietro"); }
        Task pensa = Task.CompletedTask, dietro = Task.CompletedTask;
        filo.Fai(() =>
        {
            pensa = ChiPensa();
            Assert.True(p.Rimanda(() => throw new InvalidOperationException("si rompe")));
            dietro = Dietro();
            Assert.True(p.Rimanda(() => ordine.Add("ultimo")));
        });
        cancello.Set();
        CasaLenta.Finisce(Task.WhenAll(pensa, dietro, p.Fermo()), "la fila");
        Assert.Equal(new[] { "pensato", "dietro", "ultimo" }, filo.Fai(() => ordine.ToList()));
        Assert.Single(filo.Errori);                        // l'errore arriva al filo della finestra (nell'app finisce nel registro)
        Assert.False(p.Occupato);
    }

    [Fact]
    public void Fuori_CentoPensieriChiestiInsieme_UnoAllaVolta_ENellOrdine()
    {
        using var filo = new FiloFinto();
        var p = new Pensatoio { Fuori = true };
        var ordine = new List<int>();
        int insieme = 0, massimo = 0;
        async Task Uno(int i)
        {
            await p.Libero();
            int r = await p.Pensa(() =>
            {
                int n = Interlocked.Increment(ref insieme); if (n > massimo) massimo = n;
                if (i % 7 == 0) Thread.Sleep(2);
                Interlocked.Decrement(ref insieme);
                return i * 10;
            });
            Assert.True(filo.Qui);
            ordine.Add(r);
        }
        var compiti = filo.Fai(() => Enumerable.Range(0, 100).Select(Uno).ToArray());
        CasaLenta.Finisce(Task.WhenAll(compiti), "i cento pensieri");
        CasaLenta.Finisce(p.Fermo(), "il pensatoio");
        Assert.Equal(Enumerable.Range(0, 100).Select(i => i * 10), filo.Fai(() => ordine.ToList()));
        Assert.Equal(1, massimo);
        Assert.Empty(filo.Errori);
    }
}

public class PensieroFuoriTests
{
    static void Sano(CasaLenta casa)
    {
        casa.Quiete();
        Assert.True(casa.FuoriFilo.IsEmpty, "la conversazione ha toccato la scena fuori dal filo della finestra: " + string.Join(", ", casa.FuoriFilo));
        Assert.True(casa.Filo.Errori.IsEmpty, "errori sul filo della finestra: " + string.Join("\n", casa.Filo.Errori));
        Assert.Equal(0, casa.Sonda.Violazioni);
        Assert.True(casa.Sonda.MassimoInsieme <= 1, "il cervello ha lavorato da due parti insieme");
        Assert.False(casa.Leggi(() => casa.Conv.Pensando));
        Assert.False(casa.Leggi(() => casa.Conv.Parlando));
    }

    // ------------------------------------------------------------ la finestra non si blocca
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RicercaNelComputerLenta_IlFiloDellaFinestraNonAspetta(bool rientroDetto)
    {
        using var casa = new CasaLenta(rientroDetto: rientroDetto);
        casa.Computer.Cancello.Reset();
        var risposta = casa.Scrive("cerca bolletta");                       // torna subito: il motore e' ancora fermo
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite), "la ricerca non e' mai arrivata al motore");
        Assert.True(casa.Computer.Chieste.TryPeek(out var chiesta));
        Assert.False(casa.Leggi(() => Environment.CurrentManagedThreadId) == chiesta.filo, "la ricerca gira sul filo della finestra");
        // il motore e' fermo: la finestra intanto lavora, Ghiotto sta pensando e non ha ancora detto niente
        casa.IlFiloGira();
        Assert.True(casa.Leggi(() => casa.Conv.Pensando));
        Assert.False(risposta.IsCompleted);
        Assert.Empty(casa.DettoFinora());
        Thread.Sleep(300);                                                  // (il motore vero ci mette fino a 2 secondi)
        casa.IlFiloGira();
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(risposta, "la risposta alla ricerca");
        Sano(casa);
        Assert.Single(casa.Detto);
        Assert.Contains("[elenco: 2]", casa.Fatti);
    }

    [Fact]
    public void RicercaNellaPostaLenta_IlFiloDellaFinestraNonAspetta()
    {
        using var casa = new CasaLenta();
        casa.Posta.Cancello.Reset();
        var risposta = casa.Scrive("cerca le mail di paypal");
        Assert.True(casa.Posta.Arrivate.Wait(FiloFinto.Limite), "la ricerca non e' mai arrivata alla posta");
        Assert.True(casa.Posta.Fili.TryPeek(out var filoPosta));
        Assert.False(casa.Leggi(() => Environment.CurrentManagedThreadId) == filoPosta, "la ricerca nella posta gira sul filo della finestra");
        casa.IlFiloGira();
        Assert.True(casa.Leggi(() => casa.Conv.Pensando));
        Assert.Empty(casa.DettoFinora());
        casa.Posta.Cancello.Set();
        CasaLenta.Finisce(risposta, "la risposta alla ricerca nella posta");
        Sano(casa);
        Assert.Single(casa.Detto);
        Assert.Contains(casa.Fatti, f => f.StartsWith("[mail: "));
    }

    [Fact]
    public void FraseDettaAVoce_ConRicercaLenta_IlFiloDellaFinestraNonAspetta()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        casa.Sente("Ehi Ghiotto, cerca la bolletta");                       // torna subito
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite), "la ricerca non e' mai arrivata al motore");
        casa.IlFiloGira();
        Assert.Empty(casa.DettoFinora());
        casa.Computer.Cancello.Set();
        Sano(casa);
        Assert.Single(casa.Detto);
        Assert.Equal(Cervello.FraseTrovati(), casa.Parlato[0]);             // a voce dice solo questo: l'elenco e' sullo schermo
        Assert.Contains("[elenco: 2]", casa.Fatti);
    }

    [Fact]
    public void TastoFiltro_PremutoMentreCerca_CambiaAlSuoTurno_ENonRifaNessunaRicerca()
    {
        using var casa = new CasaLenta();
        CasaLenta.Finisce(casa.Scrive("cerca bolletta"), "la prima ricerca");
        casa.Quiete();
        while (casa.Computer.Arrivate.Wait(0)) { }                          // (i gettoni della prima ricerca)
        casa.Computer.Cancello.Reset();
        var cerca = casa.Scrive("cerca natale");                            // una ricerca ferma nel motore: la finestra lavora
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite), "la ricerca non e' arrivata al motore");
        casa.IlFiloGira();
        int chieste = casa.Leggi(() => casa.Computer.Chieste.Count);
        // il tasto "file" premuto mentre cerca (barra vuota): si cambia al suo turno, non sotto i piedi della ricerca in corso
        var tasto = casa.Leggi(() => casa.Conv.FiltroCambiato("file"));
        Assert.Equal("", casa.Cervello.FiltroCerca);
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(Task.WhenAll(cerca, tasto), "la ricerca e il tasto");
        Sano(casa);
        Assert.Equal("file", casa.Cervello.FiltroCerca);
        Assert.Equal("", casa.Computer.Chieste.Last().filtro);             // la ricerca in corso e' finita com'era partita...
        Assert.Equal(chieste, casa.Computer.Chieste.Count);                 // ...e il tasto non ne ha rifatta nessuna
        Assert.DoesNotContain(casa.DettoFinora(), d => d.Contains("Non hai ancora scritto"));   // (l'avviso a barra vuota e' stato tolto)
    }

    // ------------------------------------------------------------ l'ordine
    [Fact]
    public void DueFrasiScritteDiFila_RispondonoNellOrdine()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var prima = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        var seconda = casa.Scrive("che ore sono");                          // scritta mentre la prima ricerca e' ancora ferma
        var terza = casa.Scrive("cerca natale");
        casa.IlFiloGira();
        Assert.Empty(casa.DettoFinora());
        Assert.Single(casa.Computer.Chieste);                               // la terza non e' partita: aspetta il suo turno
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(Task.WhenAll(prima, seconda, terza), "le tre risposte");
        Sano(casa);
        Assert.Equal(3, casa.Detto.Count);
        var fatti = casa.Fatti.Where(f => f.StartsWith("Ghiotto: ") || f.StartsWith("[elenco")).ToList();
        Assert.Equal("[elenco: 2]", fatti[0]);                              // bolletta: due file
        Assert.StartsWith("Ghiotto: ", fatti[1]);
        Assert.Contains("10", fatti[2]);                                    // "Sono le 10..."
        Assert.Equal("[elenco: 3]", fatti[3]);                              // natale: tre foto
        // nel registro le frasi arrivano al cervello una dopo l'altra, ciascuna seguita dalla sua risposta
        var log = casa.Log.Where(l => l.StartsWith("UTENTE") || l.StartsWith("GHIOTTO")).Select(l => l[..6]).ToList();
        Assert.Equal(new[] { "UTENTE", "GHIOTT", "UTENTE", "GHIOTT", "UTENTE", "GHIOTT" }, log);
    }

    [Fact]
    public void FraseDettaMentrePensa_AspettaIlSuoTurno_ERispondeDopo()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var prima = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        int righe = casa.LogFinora().Count;
        casa.Sente("Ehi Ghiotto, che ore sono?");
        // finche' il cervello pensa non succede niente: ne' registro, ne' voce, ne' cervello toccato
        Assert.Equal(righe, casa.LogFinora().Count);
        Assert.Empty(casa.DettoFinora());
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(prima, "la risposta alla ricerca");
        Sano(casa);
        Assert.Equal(2, casa.Detto.Count);
        Assert.Contains("10", casa.Detto[1]);
        var log = casa.Log.Where(l => l.StartsWith("UTENTE") || l.StartsWith("GHIOTTO")).ToList();
        Assert.StartsWith("UTENTE (scritto)", log[0]);
        Assert.StartsWith("GHIOTTO", log[1]);
        Assert.StartsWith("UTENTE (voce): Ehi Ghiotto, che ore sono?", log[2]);
        Assert.StartsWith("GHIOTTO", log[3]);
    }

    [Fact]
    public void TuttoQuelloCheArrivaMentrePensa_NonToccaIlCervello_ERiparteInOrdine()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var prima = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        int righe = casa.LogFinora().Count;
        Task saluto = Task.CompletedTask, promemoria = Task.CompletedTask;
        casa.Filo.Fai(() =>
        {
            // il motore voce, il timer, i clic: tutto quello che nell'app puo' arrivare mentre il cervello cerca
            casa.Conv.ForseNome();
            casa.Conv.SilenzioDopoDomanda();
            casa.Conv.Tick();
            casa.Conv.CalendarioChiuso();
            casa.Conv.InizioVoce();
            casa.Conv.Ricomparso();
            casa.Conv.Interrompi();
            Assert.True(casa.Conv.Richiamato().IsCompleted);                // sta per rispondere: ricompare e basta, niente saluto
            Assert.False(casa.Conv.AscoltaTutto(false));
            Assert.True(casa.Conv.AscoltaTutto(true));
            _ = casa.Conv.InAttesaDiRisposta;
            saluto = casa.Conv.Saluta();
            casa.Conv.Sentito("Ehi Ghiotto, che ore sono?", true, false);
        });
        Assert.Equal(righe, casa.LogFinora().Count);                        // niente e' successo: tutto in fila
        Assert.Empty(casa.DettoFinora());
        casa.IlFiloGira();
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(Task.WhenAll(prima, saluto), "la risposta e il saluto");
        Sano(casa);
        // prima la risposta alla ricerca, poi il resto nell'ordine in cui era arrivato: come quando la finestra restava
        // bloccata e quelle cose le trovava in coda appena la risposta era partita
        var log = casa.Log.Skip(righe).ToList();
        int risposta = log.FindIndex(l => l.StartsWith("GHIOTTO"));
        int clic = log.FindIndex(l => l.StartsWith("UTENTE: clic sul gatto"));
        int voce = log.FindIndex(l => l.StartsWith("UTENTE (voce): Ehi Ghiotto, che ore sono?"));
        // il "forse ha detto Ghiotto" e il silenzio del motore voce (i primi due arrivati) trovano la risposta GIA' data e
        // restano in ordine. Dopo la risposta Ghiotto e' in piedi e sta gia' ascoltando (ASCOLTO-30: dopo ogni sua frase, domanda
        // o no), quindi il "forse il nome" non conta, come sempre mentre ascolta, e il silenzio del motore voce non chiude
        // niente: resta in piedi ad ascoltare. (Prima dipendeva da come finiva la risposta: con una domanda "resto sveglio in
        // attesa", dopo un elenco il "forse il nome" valeva e il silenzio chiudeva quell'ascolto.)
        int silenzio = log.FindIndex(l => l.StartsWith("nessuna frase dopo il nome: resto in piedi ad ascoltare"));
        Assert.True(risposta == 0 && silenzio > risposta && clic > silenzio && voce > clic, string.Join("\n", log));
        Assert.DoesNotContain(log, l => l.StartsWith("forse ha detto Ghiotto"));
        Assert.Single(log, l => l.StartsWith("UTENTE: clic sul gatto"));                                    // ognuna una volta sola
        Assert.Single(log, l => l.StartsWith("UTENTE (voce): Ehi Ghiotto, che ore sono?"));
        Assert.Equal(3, casa.Detto.Count);                                  // la ricerca, "Dimmi!", l'ora
        Assert.Equal("Dimmi!", casa.Detto[1]);
        Assert.Contains("10", casa.Detto[2]);
    }

    // ------------------------------------------------------------ le interruzioni
    [Fact]
    public void ScrivereMentreParla_LoInterrompe_AncheSeLaRicercaNuovaELenta()
    {
        using var casa = new CasaLenta { VoceLenta = true };
        var prima = casa.Scrive("che ore sono");                            // comincia a rispondere e continua a parlare
        SpinWait.SpinUntil(() => casa.DettoFinora().Count == 1, FiloFinto.Limite);
        Assert.True(casa.Leggi(() => casa.Conv.Parlando));
        casa.Computer.Cancello.Reset();
        var seconda = casa.Scrive("cerca bolletta");                        // lo zittisce subito, poi cerca (lento)
        Assert.Contains("[interrotto]", casa.FattiFinora());
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        casa.IlFiloGira();
        Assert.Single(casa.DettoFinora());
        casa.Computer.Cancello.Set();
        SpinWait.SpinUntil(() => casa.DettoFinora().Count == 2, FiloFinto.Limite);
        Assert.Equal(2, casa.DettoFinora().Count);
        casa.FinisciDiParlare();
        CasaLenta.Finisce(Task.WhenAll(prima, seconda), "le due risposte");
        Sano(casa);
        Assert.Contains("[elenco: 2]", casa.Fatti);
    }

    [Fact]
    public void InterruzioniDuranteLaRicercaLenta_NonRompono_IlTurnoDopo()
    {
        using var casa = new CasaLenta { VoceLenta = true };
        var prima = casa.Scrive("che ore sono");
        SpinWait.SpinUntil(() => casa.DettoFinora().Count == 1, FiloFinto.Limite);
        casa.Computer.Cancello.Reset();
        var ricerca = casa.Scrive("cerca bolletta");                        // interrompe la voce; il motore e' fermo
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        // mentre cerca: un clic sull'elenco (interrompe), una frase scritta nuova, un'altra ancora, un clic sul gatto
        Task altra = Task.CompletedTask, ultima = Task.CompletedTask, clic = Task.CompletedTask;
        casa.Filo.Fai(() => casa.Conv.Interrompi());
        altra = casa.Scrive("cerca natale");
        casa.Filo.Fai(() => casa.Conv.Interrompi());
        clic = casa.Leggi(() => casa.Conv.Saluta());
        ultima = casa.Scrive("che giorno è oggi");
        casa.IlFiloGira();
        casa.Computer.Cancello.Set();
        // ogni risposta parla finche' non la interrompe la frase dopo; l'ultima la si lascia finire
        for (int i = 0; i < 200 && !Task.WhenAll(prima, ricerca, altra, clic, ultima).IsCompleted; i++) { Thread.Sleep(20); casa.FinisciDiParlare(); }
        CasaLenta.Finisce(Task.WhenAll(prima, ricerca, altra, clic, ultima), "tutte le risposte");
        Sano(casa);
        // le ricerche sono state fatte tutte e due, nell'ordine, e l'ultima frase ha avuto la sua risposta
        Assert.Equal(2, casa.Computer.Chieste.Count);
        Assert.Contains("[elenco: 2]", casa.Fatti);
        Assert.Contains("[elenco: 3]", casa.Fatti);
        Assert.True(casa.Fatti.IndexOf("[elenco: 2]") < casa.Fatti.IndexOf("[elenco: 3]"));
        Assert.Contains("15", casa.Detto[^1]);                              // "Oggi e' martedi' 15 dicembre"
        // e dopo tutto questo un turno normale funziona ancora
        var poi = casa.Scrive("che ore sono");
        for (int i = 0; i < 200 && !poi.IsCompleted; i++) { Thread.Sleep(20); casa.FinisciDiParlare(); }
        CasaLenta.Finisce(poi, "il turno dopo");
        Sano(casa);
        Assert.Contains("10", casa.Detto[^1]);
    }

    [Fact]
    public void NascostoAManoMentrePensa_NonRicomparePerRispondere()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var risposta = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        // Alt+Spazio mentre cerca: l'app lo segna nascosto e lo dice alla conversazione
        casa.Filo.Fai(() => { casa.Imp.GattoVisibile = false; casa.Conv.Nascosto(); });
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(risposta, "la ricerca");
        Sano(casa);
        Assert.Empty(casa.Detto);                                           // non dice niente
        Assert.DoesNotContain("[ricompare]", casa.Fatti);                   // e non ricompare
        Assert.DoesNotContain(casa.Fatti, f => f.StartsWith("[elenco"));
        Assert.False(casa.Imp.GattoVisibile);
        Assert.Equal(ModoAscolto.ParolaMagica, casa.Modo);
        Assert.False(casa.Leggi(() => casa.Conv.InAttesaDiRisposta));
        // richiamato col nome, risponde come sempre
        casa.Sente("Ehi Ghiotto, che ore sono?");
        Sano(casa);
        Assert.Contains("[ricompare]", casa.Fatti);
        Assert.Contains("10", casa.Detto[^1]);
    }

    [Fact]
    public void NascostoAManoMentrePensa_QuelloCheCeraDaAprireSiApreLoStesso()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var risposta = casa.Scrive("apri word");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        casa.Filo.Fai(() => { casa.Imp.GattoVisibile = false; casa.Conv.Nascosto(); });
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(risposta, "la risposta");
        Sano(casa);
        Assert.Empty(casa.Detto);
        Assert.Contains("[Apri]", casa.Fatti);
        Assert.False(casa.Imp.GattoVisibile);
    }

    [Fact]
    public void NascostoERichiamatoMentrePensa_RispondeNormalmente()
    {
        using var casa = new CasaLenta();
        casa.Computer.Cancello.Reset();
        var risposta = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        casa.Filo.Fai(() =>
        {
            casa.Imp.GattoVisibile = false; casa.Conv.Nascosto();           // Alt+Spazio...
            casa.Imp.GattoVisibile = true; Assert.True(casa.Conv.Richiamato().IsCompleted);   // ...e di nuovo Alt+Spazio: ricompare e basta (sta per rispondere), niente saluto
        });
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(risposta, "la ricerca");
        Sano(casa);
        Assert.Single(casa.Detto);
        Assert.Contains("[elenco: 2]", casa.Fatti);
        Assert.True(casa.Imp.GattoVisibile);
    }

    [Fact]
    public void IlTimerDelSonno_MentrePensa_NonFaNiente()
    {
        using var casa = new CasaLenta();
        CasaLenta.Finisce(casa.Scrive("che ore sono"), "la prima risposta");
        casa.Quiete();
        casa.Sente("no");                                                   // "Va bene, a dopo!": puo' dormire
        casa.Quiete();
        casa.Computer.Cancello.Reset();
        var risposta = casa.Scrive("cerca bolletta");
        Assert.True(casa.Computer.Arrivate.Wait(FiloFinto.Limite));
        int fatti = casa.FattiFinora().Count;
        casa.Filo.Fai(() => { casa.Adesso = casa.Adesso.AddMinutes(5); for (int i = 0; i < 50; i++) casa.Conv.Tick(); });
        Assert.Equal(fatti, casa.FattiFinora().Count);                      // non si addormenta mentre sta cercando
        casa.Computer.Cancello.Set();
        CasaLenta.Finisce(risposta, "la ricerca");
        Sano(casa);
        Assert.Contains("[elenco: 2]", casa.Fatti);
    }

    // ------------------------------------------------------------ in linea e fuori: le stesse cose
    public static IEnumerable<object[]> Copioni() => new[]
    {
        new[] { "V:Ehi Ghiotto|v:segna il dentista domani alle cinque|v:di sera|v:sì|v:no" },      // ("Di mattina o di sera?", poi "...: giusto?")
        new[] { "S:cerca bolletta|S:apri la prima|v:no grazie" },
        new[] { "V:Ehi Ghiotto, cerca le mail di paypal|v:la seconda|v:grazie|v:no" },
        new[] { "V:Ehi Ghiotto, che impegni ho domani?|T:40|V:Ehi Ghiotto, nasconditi|T:5|V:Ehi Ghiotto" },
        new[] { "S:ricordami la pastiglia|S:domani alle otto|S:sì|T:5|V:Ghiotto vai a dormire|T:20" },
        new[] { "S:segna dentista|v:domani alle cinque|v:di sera|E:|v:sì|E:|V:Ehi Ghiotto, che ore sono?|v:basta" },
        new[] { "S:xyzzy qwerty|V:Ghiotto|v:cerca la bolletta|v:apri la seconda|T:3|v:no" },
        new[] { "V:Ehi Ghiotto, cancella il dentista|S:segna dentista giovedì alle 10|S:sì|V:Ehi Ghiotto, cancella il dentista|v:sì|v:a posto" },
        new[] { "S:apri word|S:alza il volume|S:che giorno è oggi|S:grazie|S:no" },
        new[] { "V:Ehi Ghiotto, cerca le foto di natale|E:|v:la terza|v:ripeti|T:35|T:20" },
    };

    static string Gioca(string copione, bool fuori)
    {
        // Fuori, il simulatore aspetta fermo (Finito().Wait()) cose che finiscono su un altro filo. Quelle attese NON devono
        // riprendere sui fili delle prove di xunit: sono pochi (uno per processore), chi aspetta fermo ne tiene gia' uno, e se
        // altre classi di prove stanno aspettando allo stesso modo restano tutte ferme per sempre (successo: la suite intera
        // si piantava). Senza contesto le attese riprendono sul filo che le sblocca, come le altre di questa prova.
        var contesto = SynchronizationContext.Current;
        if (fuori) SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            using var filo = new FiloFinto();
            using var s = new Simulatore();
            s.Cervello.Classificatore = null;                               // uguale nelle due prove, con o senza il modello vero
            s.Cervello.Computer = new ComputerFinto();
            // fuori: il cervello pensa su un altro filo e la conversazione riprende sul filo finto della finestra
            if (fuori) s.Conv.PensaFuori(a => filo.Post(_ => a(), null));
            foreach (var passo in copione.Split('|'))
            {
                var cosa = passo[2..];
                switch (passo[0])
                {
                    case 'V': s.Dice(cosa, wake: true); break;
                    case 'v': s.Dice(cosa, wake: false); break;
                    case 'S': s.Scrive(cosa); break;
                    case 'T': s.Passano(double.Parse(cosa)); break;
                    case 'E': s.MentreParla(detto => detto); break;        // la prossima volta che parla il microfono lo risente
                }
            }
            Assert.True(s.Conv.Finito().Wait(FiloFinto.Limite), "la conversazione non finisce mai:\n" + s);
            Assert.True(filo.Errori.IsEmpty, string.Join("\n", filo.Errori));
            return s + "\n--- registro ---\n" + string.Join("\n", s.Log);
        }
        finally { SynchronizationContext.SetSynchronizationContext(contesto); }
    }

    [Theory]
    [MemberData(nameof(Copioni))]
    public void InLineaEFuori_LeStesseConversazioni(string copione)
    {
        var inLinea = Gioca(copione, fuori: false);
        var fuori = Gioca(copione, fuori: true);
        Assert.Equal(inLinea, fuori);
        Assert.Contains("Ghiotto: ", inLinea);
    }
}
