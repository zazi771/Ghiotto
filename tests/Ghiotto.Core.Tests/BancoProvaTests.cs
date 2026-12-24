using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Banco di prova lungo (strumenti/banco_prova.py): scenari audio a caso (registrazioni vere del papa', ventola,
/// eco della voce di Ghiotto) passati dal motore voce vero. Qui ogni scenario si gioca due volte nella conversazione vera:
///  - "giusto": con la frase che il papa' ha detto davvero (scritta bene);
///  - "reale":  con quello che il motore voce ha sentito.
/// Se il risultato e' diverso, c'e' un problema (audio o logica). Gira solo con GHIOTTO_BANCO=file.jsonl.
/// </summary>
public class BancoProvaTests
{
    sealed record Evento(double t, string text, bool wake, bool eco, bool forse_nome = false, string? intent = null, double? p = null);
    sealed record Scenario(int n, string tipo, string stato, string? verita, double fine_ghiotto, List<Evento> eventi,
                           Dictionary<string, List<JsonElement>>? classi = null, int snr = 99);

    static string Chiave(string t) => Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(t)), @"[^a-z0-9 ]", "").Trim();

    /// <summary>Il classificatore vero (le risposte registrate dal banco), come nell'app.</summary>
    static Func<string, (string, float)?> Classi(Scenario sc)
    {
        var d = new Dictionary<string, (string, float)>();
        foreach (var e in sc.eventi) if (e.intent != null) d[Chiave(e.text)] = (e.intent, (float)(e.p ?? 0));
        if (sc.classi != null)
            foreach (var (k, v) in sc.classi)
                if (v.Count == 2 && v[0].ValueKind == JsonValueKind.String) d[Chiave(k)] = (v[0].GetString()!, (float)v[1].GetDouble());
        return f => d.TryGetValue(Chiave(f), out var r) ? r : null;
    }

    static readonly string[] Stati = { "dorme", "dimmi", "altro", "ora", "mese", "impegni", "nonso" };

    /// <summary>Prepara Ghiotto nello stato voluto; ritorna la frase che ha appena detto (null se dorme).</summary>
    static string? Prepara(Simulatore s, string stato)
    {
        s.Cervello.Classificatore = f => f.Contains("volo") ? ("ALTRO", 0.9f) : ("NONCAPITO", 0.1f);
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        switch (stato)
        {
            case "dorme": return null;
            case "dimmi": s.Dice("Ehi Ghiotto", wake: true); break;
            case "altro": s.Scrive("che ore sono"); break;
            case "ora": s.Scrive("fissa appuntamento domani bollo auto"); break;
            case "mese": s.Scrive("gennaio"); break;
            case "impegni": s.Scrive("che impegni ho domani"); break;
            case "nonso": s.Scrive("prenotami un volo per Parigi"); break;
        }
        s.Cervello.Classificatore = null;
        return s.UltimaRisposta;
    }

    /// <summary>Scrive le frasi che Ghiotto dice in ogni stato (il banco le sintetizza con la sua voce).</summary>
    [Fact]
    public void Frasi()
    {
        var uscita = Environment.GetEnvironmentVariable("GHIOTTO_BANCO_FRASI");
        if (string.IsNullOrEmpty(uscita)) return;
        var d = new Dictionary<string, string?>();
        foreach (var st in Stati) { using var s = new Simulatore(); d[st] = Prepara(s, st); }
        File.WriteAllText(uscita, JsonSerializer.Serialize(d));
    }

    sealed record Esito(string Detto, bool Dorme, bool Nascosto, int Appuntamenti, string Nuovi, int Mail);

    static Esito Gioca(string stato, Action<Simulatore> fai, string? durante = null, Func<string, (string, float)?>? classi = null)
    {
        using var s = new Simulatore();
        if (durante != null) s.MentreParla(_ => durante);
        Prepara(s, stato);
        s.Cervello.Classificatore = classi;
        int prima = s.Detto.Count, primaMail = s.Posta.Cercate.Count;
        var vecchi = s.Arch.Tutti().Select(a => a.Id).ToHashSet();
        fai(s);
        s.Conv.Finito().Wait();
        var nuovi = s.Arch.Tutti().Where(a => !vecchi.Contains(a.Id)).Select(a => $"{a.Titolo}@{a.Inizio:dd HH:mm}");
        return new(string.Join(" / ", s.Detto.Skip(prima)), s.Dorme, s.Nascosto, s.Arch.Tutti().Count, string.Join(",", nuovi),
                   s.Posta.Cercate.Count - primaMail);
    }

    [Fact]
    public void Valuta()
    {
        var file = Environment.GetEnvironmentVariable("GHIOTTO_BANCO");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
        var scen = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<Scenario>(l)!).ToList();
        var conta = new SortedDictionary<string, int>();
        var righe = new StringBuilder();
        foreach (var sc in scen)
        {
            bool durante = sc.tipo == "durante";
            var giusto = Gioca(sc.stato, s =>
            {
                // il nome detto davvero (anche "Senti Ghiotto") e i comandi che valgono senza nome ("sparisci") li sente come il motore
                bool conNome = sc.tipo is "con_nome" or "nome_comando" || Regex.IsMatch(Testo.Normalizza(sc.verita ?? ""), @"^(sparisci|nasconditi|ricompari)\W*$");
                if (sc.verita != null && !durante) { s.Adesso = s.Adesso.AddSeconds(1); s.Dice(sc.verita, conNome || Interprete.HaAttivazione(sc.verita)); }
            }, durante ? sc.verita : null, Classi(sc));
            var reale = GiocaReale(sc);
            string esito;
            if (giusto == reale) esito = "uguale";
            else if (giusto.Detto.Length == 0 && reale.Detto.Length > 0) esito = "INVENTATO";
            else if (giusto.Detto.Length > 0 && reale.Detto.Length == 0) esito = sc.snr < 5 ? "perso (voce sotto il rumore)" : "PERSO";
            else if (Categoria(giusto) == Categoria(reale)) esito = "simile";
            else esito = "DIVERSO";
            var chiave = $"{sc.tipo}/{sc.stato}: {esito}";
            conta[chiave] = conta.GetValueOrDefault(chiave) + 1;
            conta[$"* {esito}"] = conta.GetValueOrDefault($"* {esito}") + 1;
            if (esito != "uguale")
                righe.AppendLine($"#{sc.n} [{sc.tipo}/{sc.stato}] {esito} (voce/rumore {sc.snr} dB)\n   detto:   {sc.verita ?? "(niente)"}\n   sentito: " +
                    string.Join(" | ", sc.eventi.Select(e => $"{e.t:0.0}s{(e.eco ? " eco" : "")}{(e.wake ? " nome" : "")}{(e.forse_nome ? " forse-nome" : "")} \"{e.text}\"")) +
                    $"\n   giusto:  {giusto}\n   reale:   {reale}");
        }
        var sb = new StringBuilder();
        sb.AppendLine($"scenari: {scen.Count}");
        foreach (var (k, v) in conta) sb.AppendLine($"{k,-40} {v}");
        sb.AppendLine().Append(righe);
        File.WriteAllText(file + ".esito.txt", sb.ToString());
    }

    static Esito GiocaReale(Scenario sc)
    {
        using var s = new Simulatore();
        // l'eco sentita mentre Ghiotto parla arriva durante la frase della preparazione
        foreach (var e in sc.eventi.Where(e => e.eco && e.t <= sc.fine_ghiotto)) { var t = e.text; s.MentreParla(_ => t); }
        Prepara(s, sc.stato);
        s.Cervello.Classificatore = Classi(sc);
        int prima = s.Detto.Count, primaMail = s.Posta.Cercate.Count;
        var vecchi = s.Arch.Tutti().Select(a => a.Id).ToHashSet();
        var t0 = s.Adesso;
        foreach (var e in sc.eventi.Where(e => !e.eco || e.t > sc.fine_ghiotto))
        {
            var dopo = Math.Max(0, e.t - sc.fine_ghiotto);
            if (t0.AddSeconds(dopo) > s.Adesso) s.Adesso = t0.AddSeconds(dopo);
            if (e.forse_nome) { s.Registro.Add("[forse il nome]"); s.Conv.ForseNome(); s.Conv.Finito().Wait(); }
            else if (e.eco) { s.Registro.Add("(eco arrivata dopo) " + e.text); s.Conv.Sentito(e.text, e.wake, eco: true); s.Conv.Finito().Wait(); }
            else s.Dice(e.text, e.wake);
        }
        s.Conv.Finito().Wait();
        var nuovi = s.Arch.Tutti().Where(a => !vecchi.Contains(a.Id)).Select(a => $"{a.Titolo}@{a.Inizio:dd HH:mm}");
        return new(string.Join(" / ", s.Detto.Skip(prima)), s.Dorme, s.Nascosto, s.Arch.Tutti().Count, string.Join(",", nuovi),
                   s.Posta.Cercate.Count - primaMail);
    }

    /// <summary>Cosa ha fatto, a grandi linee: dorme, nascosto, appuntamenti creati, mail cercate, inizio dell'ultima frase.</summary>
    static string Categoria(Esito e)
    {
        var ultima = e.Detto.Split(" / ").Last();
        var inizio = string.Join(" ", ultima.Split(' ').Take(2));
        return $"{e.Dorme}|{e.Nascosto}|{e.Appuntamenti}|{e.Mail > 0}|{inizio}";
    }
}
