using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Parla con ghiotto_cerca.exe (il motore di ricerca in Rust): file, cartelle, programmi e impostazioni di tutti i dischi.
/// L'indice sta in dati\cerca (sul disco di Ghiotto). Se il motore si chiude, si riavvia da solo.</summary>
public sealed class CercaComputer : ICercaFile, IDisposable
{
    readonly string exe = Path.Combine(Percorsi.App, "ghiotto_cerca.exe");
    readonly string dati = Path.Combine(Percorsi.Dati, "cerca");
    readonly object blocco = new();
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonObject>> attese = new();
    Process? proc;
    long prossimoId;
    int riavvii;
    DateTime primoRiavvio = DateTime.MinValue;
    bool chiuso;
    readonly System.Threading.Timer orologio;

    /// <summary>I documenti piu' simili "per senso" alla frase (dal modello che gira nel motore della voce): [[percorso, somiglianza], ...].</summary>
    public Func<string, Task<JsonArray?>>? Senso
    {
        get => senso;
        set { senso = value; sensoDeciso = value == null ? null : new DecisoUnaVolta<string?>(DecidiSenso, TimeSpan.FromMinutes(2)); }
    }
    Func<string, Task<JsonArray?>>? senso;
    /// <summary>Il senso deciso una volta per ogni frase cercata (scritto in JSON, o null = questa frase va con le sole parole): la
    /// stessa frase cercata di nuovo poco dopo (mentre si scrive, poi con Invio, poi con un tasto sotto la barra) manda al motore
    /// le stesse identiche cose e l'elenco esce nello stesso ordine. Prima dipendeva da quanto ci metteva il senso ad arrivare.</summary>
    DecisoUnaVolta<string?>? sensoDeciso;
    /// <summary>Quanto si aspetta il senso la prima volta che si cerca una frase; se non arriva, quella frase va con le sole parole.</summary>
    const int AttesaSensoMs = 300;

    async Task<string?> DecidiSenso(string testo)
    {
        try
        {
            if (senso is not { } chiedi) return null;
            var s = chiedi(testo);
            if (await Task.WhenAny(s, Task.Delay(AttesaSensoMs)) != s)
            {
                Percorsi.Scrivi($"cerca: il senso non e' arrivato in {AttesaSensoMs} ms: questa ricerca va con le sole parole");
                return null;
            }
            return s.Result is { Count: > 0 } voci ? voci.ToJsonString() : null;
        }
        catch (Exception e) { Percorsi.Scrivi("cerca: senso: " + Registro.Errore(e)); return null; }
    }
    /// <summary>Il motore ha scritto l'elenco dei documenti (percorso del file): chi calcola il senso lo legge.</summary>
    public event Action<string>? ElencoPronto;
    /// <summary>Lettura dei dischi in corso: cose lette, cose attese, ed e' la prima volta (non c'era un indice salvato).</summary>
    public event Action<long, long, bool>? Lettura;
    /// <summary>La lettura dei dischi e' finita.</summary>
    public event Action? LetturaFinita;

    public bool Disponibile => File.Exists(exe);
    /// <summary>Il tasto acceso sotto la barra ("app", "cartelle", "file", "video", "musica", "foto"): si cerca solo li'.</summary>
    public string Filtro { get; set; } = "";
    /// <summary>Quante cose conosce (file + cartelle + programmi): per il pannello.</summary>
    public long Voci { get; private set; }
    public bool Completo { get; private set; }

    public CercaComputer()
    {
        if (Disponibile) Avvia();
        // ogni 6 ore l'elenco dei documenti si rifa' (solo i nuovi e i cambiati vengono riletti dal modello)
        orologio = new System.Threading.Timer(_ => { if (Completo) ChiediElenco(); }, null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
    }

    /// <summary>Chiede al motore l'elenco dei documenti (nomi e date) per il modello del senso.</summary>
    public void ChiediElenco() => Manda(new JsonObject { ["cmd"] = "elenco", ["id"] = 0, ["file"] = Path.Combine(dati, "elenco.txt") });

    void Avvia()
    {
        lock (blocco)
        {
            if (chiuso || proc is { HasExited: false }) return;
            if (DateTime.Now - primoRiavvio > TimeSpan.FromHours(1)) { primoRiavvio = DateTime.Now; riavvii = 0; }
            if (++riavvii > 5) { Percorsi.Scrivi("cerca: troppi riavvii, mi fermo per un'ora"); return; }
            try
            {
                Directory.CreateDirectory(dati);
                var psi = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false),
                };
                psi.ArgumentList.Add("--dati"); psi.ArgumentList.Add(dati);
                var p = Process.Start(psi)!;
                proc = p;
                new Thread(() => Leggi(p)) { IsBackground = true, Name = "cerca-leggi" }.Start();
                // (quando il motore si pianta la lamentela puo' riportare tra virgolette la frase cercata: quella non si scrive)
                p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Percorsi.Scrivi("cerca (errore): " + Registro.SenzaCitazioni(e.Data)); };
                p.BeginErrorReadLine();
                Percorsi.Scrivi("cerca: motore avviato");
            }
            catch (Exception e) { Percorsi.Scrivi("cerca: non parte: " + e.Message); }
        }
    }

    void Leggi(Process p)
    {
        try
        {
            string? riga;
            while ((riga = p.StandardOutput.ReadLine()) != null)
            {
                JsonObject? j;
                try { j = JsonNode.Parse(riga) as JsonObject; } catch { continue; }
                if (j == null) continue;
                var ev = (string?)j["ev"];
                if (ev is "pronto" or "indice" or "stato")
                {
                    if (j["voci"] is JsonNode v) Voci = (long)v;
                    // (l'indice e' stato rifatto: i documenti possono essere cambiati, il senso si decide da capo)
                    if (ev == "indice") { Completo = true; sensoDeciso?.Dimentica(); Percorsi.Scrivi($"cerca: indice completo, {Voci} voci in {(double?)j["secondi"]:0.0} s"); ChiediElenco(); }
                    if (ev == "pronto" && (bool?)j["completo"] == true) { Completo = true; ChiediElenco(); }
                }
                if (ev == "lettura") { try { Lettura?.Invoke((long?)j["voci"] ?? 0, (long?)j["attese"] ?? 0, !Completo); } catch { } continue; }
                if (ev == "indice") try { LetturaFinita?.Invoke(); } catch { }
                if (ev == "elenco")
                {
                    Percorsi.Scrivi($"cerca: elenco dei documenti per il senso, {(long?)j["voci"]} voci");
                    if ((string?)j["file"] is string f) try { ElencoPronto?.Invoke(f); } catch (Exception e) { Percorsi.Scrivi("cerca: elenco: " + e.Message); }
                    continue;
                }
                if (j["id"] is JsonNode idn && idn.GetValueKind() == JsonValueKind.Number && attese.TryRemove((long)idn, out var t)) t.TrySetResult(j);
            }
        }
        catch (Exception e) { Percorsi.Scrivi("cerca: lettura: " + e.Message); }
        foreach (var k in attese.Keys) if (attese.TryRemove(k, out var t)) t.TrySetCanceled();
        if (!chiuso) { Percorsi.Scrivi("cerca: il motore si e' chiuso, lo riavvio"); Thread.Sleep(1000); Avvia(); }
    }

    bool Manda(JsonObject cmd)
    {
        if (!Disponibile) return false;
        if (proc is not { HasExited: false }) Avvia();
        var p = proc;
        if (p is not { HasExited: false }) return false;
        try { lock (blocco) { p.StandardInput.WriteLine(cmd.ToJsonString()); p.StandardInput.Flush(); } return true; }
        catch (Exception e) { Percorsi.Scrivi("cerca: scrittura: " + e.Message); return false; }
    }

    /// <summary>L'ora di casa in secondi (per "ieri", "di dicembre").</summary>
    static long AdessoLocale() { var n = DateTimeOffset.Now; return n.ToUnixTimeSeconds() + (long)n.Offset.TotalSeconds; }

    /// <param name="filtro">Dove cercare, solo per questa ricerca; null = il tasto acceso (<see cref="Filtro"/>).</param>
    /// <param name="scritto">La frase viene dalla barra (scritta, anche a meta'): nel registro non se ne scrive una parola.
    /// Solo per una frase DETTA (lo sa il cervello) le righe restano com'erano.</param>
    public async Task<RisultatoFile?> CercaAsync(string testo, int max = 20, int attesaMs = 2000, string? filtro = null, bool scritto = true)
    {
        filtro ??= Filtro;
        var id = Interlocked.Increment(ref prossimoId);
        var t = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        attese[id] = t;
        var cmd = new JsonObject { ["cmd"] = "cerca", ["id"] = id, ["testo"] = testo, ["limite"] = max, ["adesso"] = AdessoLocale() };
        if (filtro.Length > 0) cmd["filtro"] = filtro;
        // il senso: deciso una volta per frase (si aspetta poco, 300 ms; se non arriva si cerca lo stesso, con le sole parole) e poi
        // tenuto fermo, cosi' la stessa frase da' sempre lo stesso elenco nello stesso ordine
        // (una o due lettere, "jk", non hanno un senso da chiedere al modello: proporrebbe documenti a caso. Li' valgono solo i nomi)
        if (sensoDeciso is { } deciso && testo.Trim().Length >= 3)
            try { if (await deciso.Per(testo) is { } voci) cmd["senso"] = JsonNode.Parse(voci); }
            catch (Exception e) { Percorsi.Scrivi("cerca: senso: " + Registro.Errore(e)); }
        if (!Manda(cmd))
        { attese.TryRemove(id, out _); return null; }
        var fatto = await Task.WhenAny(t.Task, Task.Delay(attesaMs));
        attese.TryRemove(id, out _);
        if (fatto != t.Task || t.Task.IsCanceled)
        {
            Percorsi.Scrivi(scritto ? $"cerca: nessuna risposta in {attesaMs} ms a una ricerca scritta" : $"cerca: nessuna risposta per \"{testo}\"");
            return null;
        }
        return Converti(t.Task.Result);
    }

    /// <summary>Aspetta la risposta del motore (fino a 2 secondi): la chiama il cervello, che nell'app pensa fuori dal filo della finestra
    /// (<see cref="Conversazione.PensaFuori"/>). Dal filo della finestra si usa <see cref="CercaAsync"/>.</summary>
    public RisultatoFile? Cerca(string testo, int max = 20)
    {
        var filtro = Filtro;
        bool scritto = Registro.InFraseScritta;      // (si guarda qui: vale per il filo del cervello, la ricerca gira su un altro)
        return Task.Run(() => CercaAsync(testo, max, 2000, filtro, scritto)).GetAwaiter().GetResult();
    }

    public void Aperto(string percorso) => Manda(new JsonObject { ["cmd"] = "aperto", ["percorso"] = percorso, ["adesso"] = AdessoLocale() });

    static RisultatoFile Converti(JsonObject j)
    {
        var voci = new List<FileTrovato>();
        if (j["voci"] is JsonArray a)
            foreach (var x in a.OfType<JsonObject>())
            {
                var data = (long?)x["data"] ?? 0;
                voci.Add(new FileTrovato((string?)x["tipo"] ?? "file", (string?)x["nome"] ?? "", (string?)x["percorso"] ?? "", (string?)x["cartella"] ?? "",
                    data > 0 ? DateTimeOffset.FromUnixTimeSeconds(data).UtcDateTime : null, (string?)x["apri"] ?? "",
                    (string?)x["perche"] ?? "nome", (string?)x["estratto"], (int?)x["punti"] ?? 0, (long?)x["dim"] ?? 0));
            }
        return new RisultatoFile(voci, (string?)j["capito"] ?? "", (bool?)j["completo"] ?? true);
    }

    /// <summary>Apre una cosa trovata: un file, una cartella, un programma (shell:AppsFolder\...), un'impostazione (ms-settings:...).</summary>
    public static void Apri(string cosa)
    {
        try
        {
            if (cosa.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { cosa }, UseShellExecute = false });
            else
                Process.Start(new ProcessStartInfo(cosa) { UseShellExecute = true });
        }
        catch (Exception e) { Percorsi.Scrivi("apri: " + e.Message); }
    }

    /// <summary>Apre la cartella con il file gia' selezionato.</summary>
    public static void MostraNellaCartella(string percorso)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", percorso }, UseShellExecute = false }); }
        catch (Exception e) { Percorsi.Scrivi("mostra: " + e.Message); }
    }

    public void Dispose()
    {
        chiuso = true;
        try { orologio.Dispose(); } catch { }
        try { Manda(new JsonObject { ["cmd"] = "esci" }); proc?.WaitForExit(3000); } catch { }
        try { if (proc is { HasExited: false }) proc.Kill(); } catch { }
    }
}
