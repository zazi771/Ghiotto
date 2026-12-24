using System.IO;
using NAudio.Wave;

namespace Ghiotto.App;

/// <summary>Riproduce la voce (con posizione precisa per muovere la bocca) e gli effetti (toc sul vetro, pop della bolla).</summary>
sealed class Audio : IDisposable
{
    WaveOutEvent? voce; FlussoVoce? flusso;
    public float Volume { get; set; } = 1f;
    public bool StaParlando => voce?.PlaybackState == PlaybackState.Playing;
    public double Posizione => flusso?.Secondi ?? 0;
    public event Action? Finito;

    // ---------------------------------------------------------------- l'uscita audio tenuta sveglia
    // Su tanti portatili l'uscita audio "si addormenta" quando nessuno suona, e a risvegliarla ci mette qualche decimo di
    // secondo: l'inizio della frase si perdeva ("...mmi!" invece di "Dimmi!"; segnalato dall'utente il 23 dicembre, e nel
    // registro la sua voce risentita dal microfono cominciava spesso dalla seconda sillaba). Due rimedi insieme:
    // 1) finche' il gatto e' sullo schermo, e da quando comincia a preparare una frase, un suono che non si sente (25 Hz,
    //    80 dB sotto il massimo) tiene sveglia l'uscita;
    // 2) davanti a ogni frase c'e' un attimo dello stesso suono: lungo se l'uscita e' appena stata svegliata, cortissimo se e' gia' sveglia.
    WaveOutEvent? caldo; QuasiSilenzio? suonoCaldo; DateTime caldoDa; bool caldoRotto;
    readonly object chiaveCaldo = new();
    /// <summary>Quanto deve suonare l'uscita, da ferma, prima che una frase si senta dall'inizio.</summary>
    const double SecondiPerSvegliarsi = 0.45;
    /// <summary>Davanti a ogni frase, anche con l'uscita gia' sveglia (il primo pezzetto di un suono nuovo puo' perdersi lo stesso).</summary>
    const double PreamboloMinimo = 0.1;

    /// <summary>Tiene sveglia l'uscita audio per questi secondi (da adesso). Chiamarla spesso non costa niente: se sta gia'
    /// suonando allunga soltanto. Non si sente e non tocca il microfono.</summary>
    public void Scalda(int secondi = 20)
    {
        lock (chiaveCaldo)
        {
            var fino = DateTime.UtcNow.AddSeconds(secondi);
            if (caldo != null && suonoCaldo is { Finito: false } s) { if (fino > s.FinoA) s.FinoA = fino; return; }
            if (caldoRotto) return;
            try
            {
                var suono = new QuasiSilenzio { FinoA = fino };
                var o = new WaveOutEvent { DesiredLatency = 200 };
                o.Init(suono);
                o.PlaybackStopped += (_, _) =>
                {
                    lock (chiaveCaldo) { if (ReferenceEquals(caldo, o)) { caldo = null; suonoCaldo = null; } }
                    try { o.Dispose(); } catch { }
                };
                o.Play();
                caldo = o; suonoCaldo = suono; caldoDa = DateTime.UtcNow;
            }
            catch (Exception e) { caldoRotto = true; Percorsi.Scrivi("audio, uscita tenuta sveglia: " + e.Message); }
        }
    }

    /// <summary>Il quasi-silenzio da mettere davanti alla frase che parte adesso: quello che manca all'uscita per essere sveglia.</summary>
    double Preambolo()
    {
        lock (chiaveCaldo)
        {
            double sveglia = caldo != null && suonoCaldo is { Finito: false } ? (DateTime.UtcNow - caldoDa).TotalSeconds : 0;
            return Math.Clamp(SecondiPerSvegliarsi - sveglia, PreamboloMinimo, SecondiPerSvegliarsi);
        }
    }

    /// <summary>Fa partire una voce che arriva a pezzi (una frase alla volta): i pezzi si accodano senza buchi.</summary>
    public void Avvia(FlussoVoce f)
    {
        Ferma();
        flusso = f;
        f.Volume = Volume;
        f.Preambolo = Preambolo();
        Scalda();
        voce = new WaveOutEvent { DesiredLatency = 120 };
        voce.Init(f);
        voce.PlaybackStopped += (_, _) => Finito?.Invoke();
        voce.Play();
    }

    /// <summary>Un solo file (es. una frase gia' pronta).</summary>
    public void Parla(string wav)
    {
        var f = new FlussoVoce();
        f.Aggiungi(wav, null); f.Completa();
        Avvia(f);
    }

    public void Ferma()
    {
        if (voce != null) { var v = voce; voce = null; try { v.Stop(); } catch { } v.Dispose(); }
        flusso?.Dispose(); flusso = null;
    }

    /// <summary>Effetto breve, non interrompe la voce.</summary>
    public void Effetto(string nome, float vol = 1f)
    {
        var f = Path.Combine(Percorsi.Suoni, nome);
        if (!File.Exists(f)) return;
        Scalda();
        try
        {
            var r = new AudioFileReader(f) { Volume = vol * Volume };
            var o = new WaveOutEvent { DesiredLatency = 80 };
            o.Init(r);
            o.PlaybackStopped += (_, _) => { o.Dispose(); r.Dispose(); };
            o.Play();
        }
        catch (Exception e) { Percorsi.Scrivi("effetto " + nome + ": " + e.Message); }
    }

    /// <summary>Apertura della bocca (0..1) ogni 40 ms, calcolata dal file (se il motore voce non l'ha gia' data).</summary>
    public static float[] CalcolaInviluppo(string wav)
    {
        using var r = new AudioFileReader(wav);
        var sr = r.WaveFormat.SampleRate; var ch = r.WaveFormat.Channels;
        int hop = sr * 40 / 1000 * ch;
        var buf = new float[hop]; var rms = new List<double>();
        int n;
        while ((n = r.Read(buf, 0, hop)) > 0)
        {
            double s = 0; for (int i = 0; i < n; i++) s += buf[i] * buf[i];
            rms.Add(Math.Sqrt(s / Math.Max(1, n)));
        }
        if (rms.Count == 0) return Array.Empty<float>();
        var max = rms.Max() + 1e-9;
        var env = rms.Select(v => (float)Math.Clamp((20 * Math.Log10(v / max + 1e-9) + 30) / 24, 0, 1)).ToArray();
        var lis = new float[env.Length];
        for (int i = 0; i < env.Length; i++)
            lis[i] = 0.25f * env[Math.Max(0, i - 1)] + 0.5f * env[i] + 0.25f * env[Math.Min(env.Length - 1, i + 1)];
        return lis;
    }

    public void Dispose()
    {
        Ferma();
        lock (chiaveCaldo) { if (suonoCaldo != null) suonoCaldo.FinoA = DateTime.MinValue; }
    }
}

/// <summary>Un suono che non si sente (25 Hz, 80 dB sotto il massimo: le casse di un portatile non lo riproducono nemmeno), ma
/// che non e' silenzio "di numeri tutti a zero": certe schede audio sul silenzio vero spengono l'uscita. Finisce da solo a <see cref="FinoA"/>.</summary>
sealed class QuasiSilenzio : ISampleProvider
{
    public const int SR = 24000;
    const double Ampiezza = 0.0001, Hz = 25;
    long n;
    DateTime finoA;
    public DateTime FinoA { get { lock (this) return finoA; } set { lock (this) finoA = value; } }
    public volatile bool Finito;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SR, 1);
    public static float Campione(long i) => (float)(Ampiezza * Math.Sin(2 * Math.PI * Hz * i / SR));
    public int Read(float[] buf, int off, int count)
    {
        if (Finito || DateTime.UtcNow >= FinoA) { Finito = true; return 0; }
        for (int i = 0; i < count; i++) buf[off + i] = Campione(n++);
        return count;
    }
}

/// <summary>Apertura della bocca ogni 40 ms; cresce mentre arrivano i pezzi della voce (letta dal thread dell'animazione).</summary>
sealed class Inviluppo
{
    readonly List<float> v = new();
    public int Count { get { lock (v) return v.Count; } }
    public float this[int i] { get { lock (v) return i >= 0 && i < v.Count ? v[i] : 0f; } }
    public void Aggiungi(double inizioSecondi, IEnumerable<float> e)
    {
        lock (v)
        {
            var at = (int)Math.Round(inizioSecondi / 0.04);
            if (v.Count > at) v.RemoveRange(at, v.Count - at);
            while (v.Count < at) v.Add(0f);
            v.AddRange(e);
        }
    }
}

/// <summary>
/// Voce continua fatta di piu' file: finche' non e' "completa", se il pezzo dopo non e' ancora pronto suona silenzio
/// (senza far avanzare la posizione della bocca). Tutto convertito a 24 kHz mono.
/// </summary>
sealed class FlussoVoce : ISampleProvider, IDisposable
{
    const int SR = 24000;
    readonly Queue<ISampleProvider> coda = new();
    readonly List<IDisposable> file = new();
    ISampleProvider? cur;
    volatile bool completo;
    long letti; double durata;
    int preambolo; long faseP;
    /// <summary>Secondi di quasi-silenzio davanti alla voce (vedi <see cref="Audio.Scalda"/>): l'uscita audio ha il tempo di
    /// svegliarsi e la prima sillaba non si perde. Non fa avanzare la posizione della bocca. Da dare prima di suonare.</summary>
    public double Preambolo { set => preambolo = (int)(Math.Clamp(value, 0, 2) * SR); }
    public float Volume { get; set; } = 1f;
    public readonly Inviluppo Bocca = new();
    /// <summary>Il suono esatto che va alle casse (anche i silenzi d'attesa): serve a togliere l'eco dal microfono.</summary>
    public Action<float[], int, int>? Suonato;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SR, 1);
    public double Secondi => Interlocked.Read(ref letti) / (double)SR;

    public void Aggiungi(string wav, float[]? env)
    {
        var r = new AudioFileReader(wav);
        ISampleProvider s = r;
        if (s.WaveFormat.Channels == 2) s = new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(s);
        if (s.WaveFormat.SampleRate != SR) s = new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(s, SR);
        env ??= Audio.CalcolaInviluppo(wav);
        lock (coda)
        {
            Bocca.Aggiungi(durata, env);
            durata += r.TotalTime.TotalSeconds;
            coda.Enqueue(s); file.Add(r);
        }
    }

    public void Completa() => completo = true;

    public int Read(float[] buf, int off, int count)
    {
        int n = 0;
        // prima della voce: il quasi-silenzio che sveglia l'uscita (poi, nello stesso giro, la voce)
        if (preambolo > 0)
        {
            n = Math.Min(count, preambolo);
            preambolo -= n;
            // (diviso per il volume: sotto viene moltiplicato, e deve restare quello che e')
            float v = Volume > 0.01f ? Volume : 1f;
            for (int i = 0; i < n; i++) buf[off + i] = QuasiSilenzio.Campione(faseP++) / v;
        }
        while (n < count)
        {
            if (cur == null) lock (coda) if (coda.Count > 0) cur = coda.Dequeue();
            if (cur == null)
            {
                if (completo) break;
                Array.Clear(buf, off + n, count - n);          // aspetta il pezzo dopo
                for (int i = 0; i < n; i++) buf[off + i] *= Volume;
                Suonato?.Invoke(buf, off, count);
                return count;
            }
            int r = cur.Read(buf, off + n, count - n);
            if (r == 0) { cur = null; continue; }
            Interlocked.Add(ref letti, r);
            n += r;
        }
        for (int i = 0; i < n; i++) buf[off + i] *= Volume;
        if (n > 0) Suonato?.Invoke(buf, off, n);
        return n;
    }

    public void Dispose() { lock (coda) { foreach (var f in file) f.Dispose(); file.Clear(); coda.Clear(); } }
}
