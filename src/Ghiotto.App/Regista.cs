using System.Diagnostics;
using System.Windows.Media;

namespace Ghiotto.App;

/// <summary>Cosa mostrare in un istante: un fotogramma di un clip + la bolla dal naso.</summary>
readonly record struct Quadro(string Clip, int Indice, double Bolla = 0, int Scoppio = -1);

/// <summary>
/// Il regista delle animazioni. Tutti i passaggi sono "attacchi esatti" tra clip che partono/finiscono
/// sullo stesso fotogramma: mai dissolvenze.
///   dorme   (pagnotta che respira, bolla dal naso)
///   pisolino al contrario = risveglio (pagnotta -> seduto); pisolino in avanti = si riaddormenta
///   parla/mN (seduto, bocca al livello N), confuso/..., zampa (bussa sul vetro)
/// </summary>
sealed class Regista
{
    public enum Stato { Dorme, Sveglio }
    readonly Fotogrammi f;
    readonly Action<Quadro> mostra;
    readonly Audio audio;
    public Stato Adesso { get; private set; } = Stato.Sveglio;   // la posa che dorme non si usa piu': quando non serve sparisce
    public event Action<int>? Tocco;          // la zampa tocca il vetro (numero del tocco)

    // sequenza in corso (null = riposo: dorme o seduto tranquillo)
    IEnumerator<Quadro>? seq; TaskCompletionSource? fineSeq;
    readonly Queue<(Func<IEnumerable<Quadro>> gen, TaskCompletionSource tcs)> coda = new();
    IEnumerator<Quadro>? riposo;
    readonly Stopwatch orologio = Stopwatch.StartNew();
    double accumulo, ultimo;
    int iSeduto, dirSeduto = 1, iDorme, dirDorme = 1;
    double tBolla;
    const int SedutoMax = 14;                 // a riposo da seduto si muove poco: tornare allo 0 e' rapido

    public Regista(Fotogrammi fotogrammi, Audio a, Action<Quadro> mostra)
    {
        f = fotogrammi; audio = a; this.mostra = mostra;
        CompositionTarget.Rendering += (_, _) => Passo();
    }

    // ------------------------------------------------------------ motore
    void Passo()
    {
        var t = orologio.Elapsed.TotalSeconds; var dt = Math.Min(0.25, t - ultimo); ultimo = t;
        accumulo += dt * f.Info.fps;
        if (accumulo < 1) return;
        int n = (int)accumulo; accumulo -= n;
        Quadro q = default;
        for (int k = 0; k < n; k++) q = Prossimo(1.0 / f.Info.fps);
        try { mostra(q); } catch (Exception e) { Percorsi.Scrivi("mostra: " + e.Message); }
    }

    Quadro Prossimo(double dt)
    {
        tBolla += dt;
        while (true)
        {
            if (seq == null && coda.Count > 0)
            {
                var (gen, tcs) = coda.Dequeue();
                seq = gen().GetEnumerator(); fineSeq = tcs; riposo = null;
            }
            if (seq != null)
            {
                bool ok;
                try { ok = seq.MoveNext(); } catch (Exception e) { Percorsi.Scrivi("animazione: " + e); ok = false; }
                if (ok) return seq.Current;
                seq = null; fineSeq?.TrySetResult(); fineSeq = null;
                continue;
            }
            riposo ??= (Adesso == Stato.Dorme ? Dormi() : Seduto()).GetEnumerator();
            riposo.MoveNext(); return riposo.Current;
        }
    }

    Task Accoda(Func<IEnumerable<Quadro>> gen)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coda.Enqueue((gen, tcs)); return tcs.Task;
    }

    public bool Occupato => seq != null || coda.Count > 0;

    // ------------------------------------------------------------ riposo
    double RaggioBolla() => 5 + 22 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * tBolla / 3.2 - Math.PI / 2));

    IEnumerable<Quadro> Dormi()
    {
        var n = f.Quanti("dorme");
        while (true)
        {
            yield return new Quadro("dorme", iDorme, RaggioBolla());
            iDorme += dirDorme;
            if (iDorme >= n - 1 || iDorme <= 0) dirDorme = -dirDorme;
        }
    }
    IEnumerable<Quadro> Seduto()
    {
        while (true)
        {
            yield return new Quadro("parla/m0", iSeduto);
            iSeduto += dirSeduto;
            if (iSeduto >= SedutoMax || iSeduto <= 0) dirSeduto = -dirSeduto;
        }
    }
    /// <summary>Riporta il clip "seduto" al fotogramma 0 (punto d'attacco di tutti gli altri clip).</summary>
    IEnumerable<Quadro> SedutoAZero()
    {
        while (iSeduto > 0) { iSeduto--; yield return new Quadro("parla/m0", iSeduto); }
        dirSeduto = 1;
    }

    // ------------------------------------------------------------ azioni
    /// <summary>Si sveglia: si alza con il filmato del pisolino al contrario, poi resta seduto.</summary>
    public Task Sveglia()
    {
        if (Adesso == Stato.Sveglio && !coda.Any()) return Task.CompletedTask;
        return Accoda(SvegliaSeq);
    }
    IEnumerable<Quadro> SvegliaSeq()
    {
        if (Adesso == Stato.Sveglio) yield break;
        // si alza: il filmato del pisolino al contrario (da sdraiato a seduto), a passo doppio per non far aspettare chi lo chiama
        for (int k = iDorme - 2; k > 0; k -= 2) yield return new Quadro("dorme", k);     // prima torna al punto d'attacco del sonno
        for (int k = f.Quanti("pisolino") - 1; k >= 0; k -= 2) yield return new Quadro("pisolino", k);
        Adesso = Stato.Sveglio; iSeduto = 0; dirSeduto = 1; iDorme = 0; dirDorme = 1;
        yield return new Quadro("parla/m0", 0);
    }

    /// <summary>Compare gia' addormentato (all'accensione, finche' la voce non e' pronta): dorme con la bolla finche' non si alza per
    /// salutare, o non lo svegliano ("Ehi Ghiotto", un clic, una frase scritta, il richiamo con Alt+Spazio o dall'icona).</summary>
    public void DormiSubito()
    {
        if (Occupato) return;
        Adesso = Stato.Dorme; riposo = null; iDorme = 0; dirDorme = 1;
    }

    /// <summary>Non dorme piu' sullo schermo: resta seduto finche' non viene nascosto.</summary>
    public Task Addormenta() => Task.CompletedTask;

    /// <summary>Parla (o parla confuso) seguendo l'audio in riproduzione; finisce quando finisce la voce.</summary>
    public Task Parla(Inviluppo inviluppo, bool confuso, Action avviaAudio)
    {
        return Accoda(() => confuso ? ConfusoSeq(inviluppo, avviaAudio) : ParlaSeq(inviluppo, avviaAudio));
    }

    int Livello(Inviluppo env)
    {
        if (!audio.StaParlando || env.Count == 0) return 0;
        var i = (int)(audio.Posizione / 0.04);
        if (i < 0 || i >= env.Count) return 0;
        var m = env[i] * 0.75; var liv = f.Info.livelli_bocca;
        int best = 0; double d = 9;
        for (int k = 0; k < liv.Length; k++) if (Math.Abs(liv[k] - m) < d) { d = Math.Abs(liv[k] - m); best = k; }
        return m < 0.05 ? 0 : best;
    }

    IEnumerable<Quadro> ParlaSeq(Inviluppo env, Action avvia)
    {
        if (Adesso == Stato.Dorme) foreach (var q in SvegliaSeq()) yield return q;
        var n = f.Quanti("parla/m0"); int dir = dirSeduto, i = iSeduto;
        avvia();
        var inizio = Stopwatch.StartNew();
        // finche' parla: avanti/indietro su tutto il clip, bocca dal volume
        while (audio.StaParlando || inizio.Elapsed.TotalSeconds < 0.3)
        {
            yield return new Quadro($"parla/m{Livello(env)}", i);
            i += dir; if (i >= n - 1 || i <= 0) dir = -dir;
        }
        // poi torna tranquillo verso il riposo (bocca chiusa)
        while (i > SedutoMax) { i--; yield return new Quadro("parla/m0", i); }
        iSeduto = i; dirSeduto = -1;
    }

    IEnumerable<Quadro> ConfusoSeq(Inviluppo env, Action avvia)
    {
        if (Adesso == Stato.Dorme) foreach (var q in SvegliaSeq()) yield return q;
        foreach (var q in SedutoAZero()) yield return q;
        var e = f.Quanti("confuso/entra");
        for (int k = 0; k < e; k++) yield return new Quadro("confuso/entra", k);     // occhi che si strizzano, goccioline
        var n = f.Quanti("confuso/m0"); int i = e, dir = 1;
        avvia();
        var inizio = Stopwatch.StartNew();
        while (true)   // scuote la testa avanti/indietro tra "e" e la fine, bocca dal volume
        {
            yield return new Quadro($"confuso/m{Livello(env)}", i);
            bool parla = audio.StaParlando || inizio.Elapsed.TotalSeconds < 0.3;
            if (!parla && dir < 0 && i <= e) break;
            if (i >= n - 1) dir = -1; else if (i <= e) dir = 1;
            i += dir;
        }
        for (int k = e - 1; k >= 0; k--) yield return new Quadro("confuso/entra", k);   // l'espressione se ne va
        iSeduto = 0; dirSeduto = 1;
    }

    /// <summary>Bussa sul vetro: un "toc" sordo per ogni tocco.</summary>
    public Task Bussa(int volte = 1) => Accoda(() => BussaSeq(volte));
    int tocchi;
    IEnumerable<Quadro> BussaSeq(int volte)
    {
        if (Adesso == Stato.Dorme) foreach (var q in SvegliaSeq()) yield return q;
        foreach (var q in SedutoAZero()) yield return q;
        var n = f.Quanti("zampa"); var t = f.Info.tocco_zampa;
        for (int v = 0; v < volte; v++)
            for (int i = 0; i < n; i++)
            {
                if (i == t) { tocchi++; audio.Effetto($"tap_vetro_{(tocchi - 1) % 4 + 1}.wav"); Tocco?.Invoke(tocchi); }
                yield return new Quadro("zampa", i);
            }
        iSeduto = 0; dirSeduto = 1;
    }
}
