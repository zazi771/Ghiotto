using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>
/// Il motore voce in Python, in DUE processi indipendenti:
///  - "parla": Piper, pronto in un attimo. Se l'ascolto si blocca o sta caricando, la voce c'e' lo stesso.
///  - "ascolta": microfono + riconoscimento (Parakeet) + classificatore delle frasi.
/// La voce di Windows non si usa MAI.
/// </summary>
sealed class Voce : IDisposable
{
    readonly Motore parla, ascolta;
    readonly ConcurrentDictionary<string, Channel<(string wav, float[] env)>> pezzi = new();
    readonly ConcurrentDictionary<string, TaskCompletionSource<(string, float)?>> classifiche = new();
    readonly ConcurrentDictionary<string, (string tipo, float p)> intentiSentiti = new();
    readonly ConcurrentDictionary<string, TaskCompletionSource<JsonArray?>> sensi = new();

    public bool Pronta => parla.Pronto;
    public bool SttOk => ascolta.Pronto && ascolta.Stt;

    public event Action<string, bool, bool>? Sentito;     // testo, contiene "Ghiotto", sentito mentre Ghiotto parlava
    public event Action<string, bool>? Parziale;    // testo provvisorio mentre si parla, contiene "Ghiotto"
    public event Action? InizioVoce;               // qualcuno sta parlando
    public event Action? ForseNome;                // il rilevatore ha forse sentito "Ghiotto" (poco sicuro)
    public event Action? FineAttesa;               // 8 s di silenzio dopo una domanda
    /// <summary>Lettura dei documenti per il senso: fatti, da fare. (-1, 0) = finita.</summary>
    public event Action<long, long>? SensoProgresso;
    public event Action<string>? Stato;            // "Mi sto preparando... 40%"

    public Voce()
    {
        parla = new Motore("parla", Evento);
        ascolta = new Motore("ascolta", Evento);
    }

    public void Avvia() { Figli.ChiudiRimasti(); parla.Avvia(); ascolta.Avvia(); }

    void Evento(Motore m, JsonObject j)
    {
        switch ((string?)j["ev"])
        {
            case "ready":
                if (m == ascolta) { Stato?.Invoke(""); if (elencoSenso is { } el) ascolta.Invia(new { cmd = "senso_elenco", file = el }); }
                Percorsi.Scrivi($"voce {m.Ruolo} pronta: tts={(bool?)j["tts"]} stt={(bool?)j["stt"]} intenti={(bool?)j["intent"]}");
                break;
            case "loading":   // a 100% (o se il motore e' gia' pronto) il messaggio sparisce
                var pct = (double?)j["pct"] ?? 0;
                Stato?.Invoke(pct >= 100 || (m == ascolta && SttOk) ? "" : $"Mi sto preparando... {pct:0}%"); break;
            case "speech_start": InizioVoce?.Invoke(); break;
            case "partial": Parziale?.Invoke((string?)j["text"] ?? "", (bool?)j["wake"] ?? false); break;
            case "forse_nome": ForseNome?.Invoke(); break;
            case "mode": if ((string?)j["reason"] == "timeout") FineAttesa?.Invoke(); break;
            case "heard":
                var testo = (string?)j["text"] ?? "";
                if ((string?)j["intent"] is string k) intentiSentiti[Chiave(testo)] = (k, (float?)j["p"] ?? 0);
                Sentito?.Invoke(testo, (bool?)j["wake"] ?? false, (bool?)j["eco"] ?? false);
                break;
            case "say_part":
                if (pezzi.TryGetValue((string)j["id"]!, out var ch))
                {
                    ch.Writer.TryWrite(((string)j["wav"]!, j["env"]!.AsArray().Select(x => (float)x!).ToArray()));
                    if ((bool?)j["last"] == true) { ch.Writer.TryComplete(); pezzi.TryRemove((string)j["id"]!, out _); }
                }
                break;
            case "say_error":
                if (pezzi.TryRemove((string)j["id"]!, out var c2)) c2.Writer.TryComplete();
                Percorsi.Scrivi("voce: " + (string?)j["msg"]); break;
            case "intent":
                if (classifiche.TryRemove((string?)j["id"] ?? "", out var t))
                    t.TrySetResult((string?)j["intent"] is string ki ? (ki, (float?)j["p"] ?? 0) : null);
                break;
            case "senso":
                if (sensi.TryRemove((string?)j["id"] ?? "", out var ts)) ts.TrySetResult(j["voci"] as JsonArray);
                break;
            case "senso_lettura":
                Percorsi.Scrivi($"senso: leggo {(long?)j["da_leggere"]} documenti nuovi ({(long?)j["gia"]} gia' letti)");
                SensoProgresso?.Invoke(0, (long?)j["da_leggere"] ?? 0); break;
            case "senso_progresso": SensoProgresso?.Invoke((long?)j["fatti"] ?? 0, (long?)j["da_leggere"] ?? 0); break;
            case "senso_pronto":
                Percorsi.Scrivi($"senso: pronto, {(long?)j["documenti"]} documenti");
                SensoProgresso?.Invoke(-1, 0); break;
            case "log": case "error": Percorsi.Scrivi($"[voce {m.Ruolo}] " + (string?)j["msg"]); break;
        }
    }

    static string Chiave(string t) => Testo.Normalizza(Interprete.SenzaAttivazione(t));

    bool motoreAtteso;      // il motore voce e' gia' stato aspettato una volta (all'accensione)
    /// <summary>
    /// Fa parlare Ghiotto: ritorna i pezzi (una frase alla volta) man mano che sono pronti.
    /// Se il motore e' appena partito lo aspetta qualche secondo; se proprio non c'e', ritorna null.
    /// </summary>
    public async Task<ChannelReader<(string wav, float[] env)>?> Parla(string testo)
    {
        // il motore si aspetta solo la prima volta (appena acceso): se poi non c'e' (caduto, in riavvio) ogni frase
        // tornerebbe ad aspettare 8 secondi tenendo ferme le azioni e le risposte dopo; il testo e' gia' sullo schermo
        if (!parla.Pronto && !motoreAtteso) { motoreAtteso = true; for (int i = 0; i < 80 && !parla.Pronto; i++) await Task.Delay(100); }
        if (!parla.Pronto) return null;
        var id = Guid.NewGuid().ToString("N")[..10];
        var ch = Channel.CreateUnbounded<(string, float[])>();
        pezzi[id] = ch;
        parla.Invia(new { cmd = "say", id, text = PerVoce.Converti(testo) });
        _ = Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ => { if (pezzi.TryRemove(id, out var c)) c.Writer.TryComplete(); });
        return ch.Reader;
    }

    /// <summary>Classificatore delle frasi (per il cervello). Per le frasi dette a voce il risultato e' gia' arrivato
    /// insieme al testo; per quelle scritte si chiede al motore (pochi millisecondi).</summary>
    public (string tipo, float sicurezza)? Classifica(string testo)
    {
        if (intentiSentiti.TryRemove(Chiave(testo), out var gia)) return gia;
        if (!ascolta.Pronto) return null;
        var id = Guid.NewGuid().ToString("N")[..8];
        var tcs = new TaskCompletionSource<(string, float)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        classifiche[id] = tcs;
        ascolta.Invia(new { cmd = "classify", id, text = testo });
        if (tcs.Task.Wait(400)) return tcs.Task.Result;
        classifiche.TryRemove(id, out _);
        return null;
    }

    /// <summary>I documenti piu' simili per senso alla frase: [[percorso, somiglianza], ...]. Null se il modello non c'e' o tarda.</summary>
    public Task<JsonArray?> Senso(string testo)
    {
        if (!ascolta.Pronto) return Task.FromResult<JsonArray?>(null);
        var id = Guid.NewGuid().ToString("N")[..8];
        var tcs = new TaskCompletionSource<JsonArray?>(TaskCreationOptions.RunContinuationsAsynchronously);
        sensi[id] = tcs;
        ascolta.Invia(new { cmd = "senso", id, text = testo });
        _ = Task.Delay(2000).ContinueWith(_ => { if (sensi.TryRemove(id, out var t)) t.TrySetResult(null); });
        return tcs.Task;
    }

    /// <summary>L'elenco dei documenti e' pronto: il modello legge in sottofondo quelli nuovi.</summary>
    public void SensoElenco(string file) { elencoSenso = file; if (ascolta.Pronto) ascolta.Invia(new { cmd = "senso_elenco", file }); }
    string? elencoSenso;   // se il motore non e' ancora pronto (o riparte), l'elenco gli arriva appena lo e'

    public void Prepara(IEnumerable<string> frasi) => parla.Invia(new { cmd = "prepare", texts = frasi.Select(PerVoce.Converti).ToArray() });
    // --- eco: il suono che esce dalle casse va al modulo che ascolta, che lo toglie dal microfono ---------------
    readonly System.Threading.Channels.Channel<object> eco = System.Threading.Channels.Channel.CreateUnbounded<object>(
        new System.Threading.Channels.UnboundedChannelOptions { SingleReader = true });
    Task? ecoInvio;
    public void EcoInizio()
    {
        ecoInvio ??= Task.Run(async () =>
        {   // un solo invio alla volta e nell'ordine giusto, mai dal thread dell'audio (non deve aspettare)
            await foreach (var m in eco.Reader.ReadAllAsync()) ascolta.Invia(m);
        });
        eco.Writer.TryWrite(new { cmd = "eco_inizio" });
    }
    public void EcoSuonato(float[] buf, int off, int n)
    {
        var b = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            int v = (int)Math.Round(Math.Clamp(buf[off + i], -1f, 1f) * 32767f);
            b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8);
        }
        eco.Writer.TryWrite(new { cmd = "eco", pcm = Convert.ToBase64String(b), sr = 24000 });
    }
    public void EcoFine() => eco.Writer.TryWrite(new { cmd = "eco_fine" });

    public void Muto(bool si) => ascolta.Invia(new { cmd = "mute", on = si });
    public void AscoltaComando() => ascolta.Invia(new { cmd = "listen", mode = "command" });
    /// <summary>Ascolta tutto senza bisogno di "Ghiotto" (mentre e' aperto il calendario grande).</summary>
    public void AscoltaConversa() => ascolta.Invia(new { cmd = "listen", mode = "conversa" });
    public void AscoltaParolaMagica() => ascolta.Invia(new { cmd = "listen", mode = "wake" });

    public void Dispose() { parla.Dispose(); ascolta.Dispose(); }

    /// <summary>Un processo Python del motore voce, riavviato da solo se si chiude.</summary>
    sealed class Motore : IDisposable
    {
        public readonly string Ruolo;
        readonly Action<Motore, JsonObject> evento;
        readonly object scrivi = new();
        Process? p; int riavvii; bool chiuso;
        public bool Pronto { get; private set; }
        public bool Stt { get; private set; }

        public Motore(string ruolo, Action<Motore, JsonObject> evento) { Ruolo = ruolo; this.evento = evento; }

        public void Avvia()
        {
            var script = Path.Combine(Percorsi.Voce, "ghiotto_voce.py");
            var py = new[] { Path.Combine(Percorsi.Voce, "python", "python.exe"), Path.Combine(Percorsi.Voce, "venv", "Scripts", "python.exe") }
                     .FirstOrDefault(File.Exists);
            if (py == null || !File.Exists(script)) { Percorsi.Scrivi("motore voce non installato: " + Percorsi.Voce); return; }
            var psi = new ProcessStartInfo(py)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Percorsi.Voce,
            };
            psi.ArgumentList.Add("-u"); psi.ArgumentList.Add(script);
            psi.ArgumentList.Add("--base"); psi.ArgumentList.Add(Percorsi.Base);
            psi.ArgumentList.Add("--ruolo"); psi.ArgumentList.Add(Ruolo);
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";
            try { p = Process.Start(psi)!; }
            catch (Exception e) { Percorsi.Scrivi($"avvio voce {Ruolo}: {e.Message}"); Riavvia(); return; }
            Figli.Aggiungi(p);
            Percorsi.Scrivi($"motore voce {Ruolo} avviato (pid {p.Id})");
            try { p.PriorityClass = Ruolo == "parla" ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal; } catch { }
            p.StandardInput.AutoFlush = true;
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => { Pronto = false; Percorsi.Scrivi($"motore voce {Ruolo} terminato"); Riavvia(); };
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            new Thread(Leggi) { IsBackground = true, Name = "voce-" + Ruolo }.Start();
        }

        int riavvioInCorso;
        void Riavvia()
        {
            if (chiuso || Interlocked.Exchange(ref riavvioInCorso, 1) == 1) return;
            var attesa = Math.Min(30, 2 * ++riavvii);
            Task.Delay(TimeSpan.FromSeconds(attesa)).ContinueWith(_ => { riavvioInCorso = 0; if (!chiuso) Avvia(); });
        }

        void Leggi()
        {
            var r = p!.StandardOutput;
            string? riga;
            while ((riga = r.ReadLine()) != null)
            {
                try
                {
                    var j = JsonNode.Parse(riga)!.AsObject();
                    if ((string?)j["ev"] == "ready")
                    {
                        Pronto = Ruolo == "parla" ? (bool?)j["tts"] ?? false : true;
                        Stt = (bool?)j["stt"] ?? false;
                        riavvii = 0;
                    }
                    evento(this, j);
                }
                catch (Exception e) { Percorsi.Scrivi("voce riga non valida: " + riga + " " + e.Message); }
            }
        }

        public void Invia(object o)
        {
            try { lock (scrivi) p?.StandardInput.WriteLine(JsonSerializer.Serialize(o)); }
            catch (Exception e) { Percorsi.Scrivi($"voce {Ruolo} invio: " + e.Message); }
        }

        public void Dispose()
        {
            chiuso = true;
            try { Invia(new { cmd = "quit" }); if (p != null && !p.WaitForExit(2000)) p.Kill(true); } catch { }
        }
    }
}
