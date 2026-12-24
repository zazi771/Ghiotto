using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Frasi varie (strumenti/frasi_varie.py: tanti modi di dire la stessa cosa, con il classificatore vero) giocate nella
/// conversazione vera: per ognuna si controlla che Ghiotto faccia la cosa giusta. Gira solo con GHIOTTO_FRASI=file.jsonl.
/// </summary>
public class FrasiVarieTests
{
    sealed record Frase(string tipo, string frase, string intent, double p, int? giorno = null, string? giorno_nome = null,
                        int? ora = null, int? minuti = null, string? parola = null, string? modello = null);

    static string Chiave(string t) => Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(t)), @"[^a-z0-9 ]", "").Trim();

    /// <summary>"la cena alle 10" e' alle 22: di sera (Ghiotto lo capisce da solo).</summary>
    internal static bool Serale(string titolo) => System.Text.RegularExpressions.Regex.IsMatch(Testo.Normalizza(titolo), @"\b(cena|cene|cenone|cenetta|aperitivo|cinema|teatro|concerto)\b");

    static DateOnly? GiornoAtteso(Frase f, DateTime adesso)
    {
        if (f.giorno is int g) return DateOnly.FromDateTime(adesso.AddDays(g));
        if (f.giorno_nome == null) return null;
        var nomi = new[] { "domenica", "lunedì", "martedì", "mercoledì", "giovedì", "venerdì", "sabato" };
        int w = Array.IndexOf(nomi, f.giorno_nome);
        if (w < 0) return null;
        int d = (w - (int)adesso.DayOfWeek + 7) % 7;
        return DateOnly.FromDateTime(adesso.AddDays(d == 0 ? 7 : d));
    }

    [Fact]
    public void Valuta()
    {
        var file = Environment.GetEnvironmentVariable("GHIOTTO_FRASI");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
        var frasi = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<Frase>(l)!).ToList();
        var ok = new SortedDictionary<string, int>(); var tot = new SortedDictionary<string, int>();
        var errori = new StringBuilder();
        // GHIOTTO_PARALLELO=4: una frase per processore (per i blocchi grandi, es. il milione)
        int par = int.TryParse(Environment.GetEnvironmentVariable("GHIOTTO_PARALLELO"), out var pp) ? Math.Max(1, pp) : 1;
        var blocco = new object();
        Parallel.ForEach(frasi, new ParallelOptions { MaxDegreeOfParallelism = par }, f =>
        {
            using var s = new Simulatore();
            s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
            s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
            var chiave = Chiave(f.frase);
            s.Cervello.Classificatore = t => Chiave(t) == chiave ? (f.intent, (float)f.p) : null;
            var vecchi = s.Arch.Tutti().Select(a => a.Id).ToHashSet();
            s.Dice("Ehi Ghiotto, " + f.frase, wake: true);
            var r = s.UltimaRisposta;
            var ultima = s.Azioni.LastOrDefault();
            var nuovi = s.Arch.Tutti().Where(a => !vecchi.Contains(a.Id)).ToList();
            var atteso = GiornoAtteso(f, s.Adesso);
            string? problema = f.tipo switch
            {
                "impegni" => nuovi.Count > 0 ? "ha creato un appuntamento"
                           : atteso != null && ultima?.Calendario != atteso && !(f.giorno_nome is "martedì" && ultima?.Calendario == DateOnly.FromDateTime(s.Adesso))
                               ? $"giorno sbagliato ({ultima?.Calendario})" : null,
                "nuovo" => nuovi.Count != 1 ? "non ha creato l'appuntamento"
                         : (nuovi[0].Inizio.Hour != f.ora && !(Serale(nuovi[0].Titolo) && nuovi[0].Inizio.Hour == f.ora + 12)) || nuovi[0].Inizio.Minute != f.minuti ? $"ora sbagliata ({nuovi[0].Inizio:HH:mm})"
                         : atteso != null && DateOnly.FromDateTime(nuovi[0].Inizio) != atteso && !(f.giorno_nome is "martedì") ? $"giorno sbagliato ({nuovi[0].Inizio:dd/MM})"
                         : !Testo.Normalizza(nuovi[0].Titolo).Contains(f.parola!) ? $"titolo strano ({nuovi[0].Titolo})" : null,
                "ora" => r.StartsWith("Sono le") || r.StartsWith("Oggi è") ? null : "non dice l'ora",
                "mail" => s.Posta.Cercate.Count > 0 ? null : "non cerca nelle mail",
                "nascondi" => s.Nascosto ? null : "non si nasconde",
                "dormi" => s.Dorme ? null : "non va a dormire",
                "insulto" => r.Contains("Come osi") ? null : "non risponde all'insulto",
                "saluto" => r.Contains("non ho capito") || r.StartsWith("Questo non lo so") ? "non capisce il saluto" : null,
                "cancella" => nuovi.Count > 0 ? "ha creato un appuntamento"
                            : r.Contains("cancell", StringComparison.OrdinalIgnoreCase) || r.Contains("tolgo", StringComparison.OrdinalIgnoreCase)
                              || s.Arch.Tutti().Count < 2 ? null : "non cancella",
                "sposta" => nuovi.Count > 0 ? "ha creato un appuntamento invece di spostare"
                          : s.Arch.Tutti().Any(a => a.Titolo.Contains("dentista") && a.Inizio == new DateTime(2026, 12, 18, 11, 0, 0))
                            || r.Contains("Sposto", StringComparison.OrdinalIgnoreCase) ? null : "non sposta",
                "nota" => nuovi.Any(a => a.Inizio > s.Adesso) ? "ha creato un appuntamento futuro"
                        : r.Contains("non ho capito") || r.StartsWith("Questo non lo so") ? "non capisce la nota" : null,
                "settimana" => nuovi.Count > 0 ? "ha creato un appuntamento"
                             : r.Contains("settimana") ? null : "non elenca la settimana",
                "preavviso" => nuovi.Count > 0 ? "ha creato un appuntamento"
                             : r.Contains("ti avviso") || r.Contains("Quanto tempo prima") ? null : "non cambia il preavviso",
                _ => null,
            };
            lock (blocco)
            {
                tot[f.tipo] = tot.GetValueOrDefault(f.tipo) + 1;
                if (problema == null) ok[f.tipo] = ok.GetValueOrDefault(f.tipo) + 1;
                else errori.AppendLine($"[{f.tipo}{(f.modello?.StartsWith('*') == true ? " NUOVA" : "")}] \"{f.frase}\" ({f.intent} {f.p:0.00}) -> {problema}\n     Ghiotto: {string.Join(" / ", s.Detto)}\n     modello: {f.modello}");
            }
        });
        var sb = new StringBuilder($"frasi: {frasi.Count}, giuste: {ok.Values.Sum()}\n");
        foreach (var (k, v) in tot) sb.AppendLine($"{k,-10} {ok.GetValueOrDefault(k)}/{v}");
        sb.AppendLine().Append(errori);
        File.WriteAllText(file + ".esito.txt", sb.ToString());
    }
}
