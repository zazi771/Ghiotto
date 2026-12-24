using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Conversazioni a piu' turni (strumenti/dialoghi.py, classificatore vero) su posta e calendario, giocate nella
/// conversazione vera. Gira solo con GHIOTTO_DIALOGHI=file.jsonl; scrive file.esito.txt.
/// </summary>
public class DialoghiTests
{
    sealed record Dialogo(string tipo, List<string> turni, List<JsonElement[]> intenti, int? indice = null, int? anno = null, string? parola = null, int? minuti = null);

    static string Chiave(string t) => Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(t)), @"[^a-z0-9 ]", "").Trim();
    static readonly string[] File_ = { "pagamento.eml", "enel.eml", "estratto.eml" };

    static string? Problema(Simulatore s, Dialogo d)
    {
        var domani = s.Adesso.Date.AddDays(1);
        var tutti = s.Arch.Tutti();
        var ultima = s.Azioni.LastOrDefault();
        var r = s.UltimaRisposta;
        Appuntamento? Con(string w) => tutti.FirstOrDefault(a => Testo.Normalizza(a.Titolo).Contains(w));
        switch (d.tipo)
        {
            case "mail_apri":
                return ultima?.Azione == Azione.ApriMail && ultima.Dato == File_[d.indice ?? 0] ? null : $"non apre la mail giusta ({ultima?.Azione} {ultima?.Dato})";
            case "mail_periodo":
                return ultima?.Mail is { Count: 1 } m && m[0].Data.Year == d.anno && m[0].Data.Month == 11 ? null : $"periodo sbagliato ({ultima?.Mail?.Count} mail)";
            case "mail_restringi":
                return ultima?.Mail is { Count: 1 } mr && mr[0].SalvaMail!() == File_[d.indice ?? 0] ? null : $"non restringe ({ultima?.Mail?.Count} mail)";
            case "mail_altre":
                return r.Contains("solo quell") ? null : "non cerca le altre";
            case "mail_correggi":
                return ultima?.Mail is { Count: 3 } ? null : "non corregge la ricerca";
            case "mail_ultime":
                return ultima?.Mail is { Count: > 0 } ? null : "non mostra le ultime";
            case "cal_nuovo_fine":
            {
                var a = Con(d.parola!);
                if (a == null) return "non ha creato l'appuntamento";
                if (a.Inizio != domani.AddHours(10)) return $"ora sbagliata ({a.Inizio:dd/MM HH:mm})";
                return s.Dorme && s.Nascosto ? null : "non va a dormire (e non si nasconde)";
            }
            case "cal_senza_ora":
            {
                var a = Con("luigi");
                return a == null ? "non ha creato" : a.Inizio == new DateTime(2026, 12, 17, 17, 0, 0) ? null : $"ora sbagliata ({a.Inizio:dd/MM HH:mm})";
            }
            case "cal_senza_giorno":
            {
                var a = Con("luigi");
                return a == null ? "non ha creato" : a.Inizio == domani.AddHours(9) ? null : $"ora sbagliata ({a.Inizio:dd/MM HH:mm})";
            }
            case "cal_cancella":
                return Con("dentista") == null && Con("farmacia") != null && tutti.Count == 1 ? null : "non cancella il dentista (solo lui)";
            case "cal_cancella_no":
                return tutti.Count == 2 ? null : "ha cancellato";
            case "cal_cancella_tutti":
                return tutti.Count == 0 ? null : $"ne restano {tutti.Count}";
            case "cal_sposta":
            {
                var a = Con("dentista");
                return tutti.Count == 2 && a?.Inizio == new DateTime(2026, 12, 18, 11, 0, 0) ? null : $"non sposta ({a?.Inizio:dd/MM HH:mm}, {tutti.Count})";
            }
            case "cal_preavviso":
            {
                var a = Con(d.parola!);
                if (a == null) return "non ha creato l'appuntamento";
                return a.PreavvisoMin == d.minuti ? null : $"preavviso sbagliato ({a.PreavvisoMin} invece di {d.minuti})";
            }
            case "nota_domanda":
                return r.Contains("oggi", StringComparison.OrdinalIgnoreCase) && r.Contains("pastiglia") ? null : "non risponde con la nota";
            case "cal_sposta_ora":
            {
                var a = Con("dentista");
                return tutti.Count == 2 && a?.Inizio == domani.AddHours(15) ? null : $"non sposta ({a?.Inizio:dd/MM HH:mm}, {tutti.Count})";
            }
            case "cal_dopo_elenco":
                return tutti.Count == 1 && Con(d.parola!) == null ? null : $"non cancella {d.parola} ({tutti.Count} rimasti)";
            case "cal_chiedi":
            {
                var detto = string.Join(" ", s.Detto);
                if (!detto.Contains("dentista") || !detto.Contains("farmacia")) return "non elenca gli impegni";
                return s.Dorme && s.Nascosto ? null : "non va a dormire";
            }
        }
        return null;
    }

    [Fact]
    public void Valuta()
    {
        var file = Environment.GetEnvironmentVariable("GHIOTTO_DIALOGHI");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
        var lista = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<Dialogo>(l)!).ToList();
        var ok = new SortedDictionary<string, int>(); var tot = new SortedDictionary<string, int>();
        var errori = new StringBuilder();
        foreach (var d in lista)
        {
            using var s = new Simulatore();
            s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
            s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
            var mappa = new Dictionary<string, (string, float)>();
            for (int i = 0; i < d.turni.Count; i++)
                mappa[Chiave(d.turni[i])] = (d.intenti[i][0].GetString()!, (float)d.intenti[i][1].GetDouble());
            s.Cervello.Classificatore = t => mappa.TryGetValue(Chiave(t), out var k) ? k : null;
            string? problema;
            if (d.tipo == "tv_nascosto")
            {   // il gatto ha appena fatto il pisolino e si e' nascosto: la TV parla senza il nome
                s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
                s.Dice("no grazie");
                s.Passano(30);
                int n = s.Detto.Count, app = s.Arch.Tutti().Count;
                s.Dice(d.turni[0], wake: false);
                problema = s.Detto.Count != n ? "ha risposto alla TV" : s.Arch.Tutti().Count != app ? "ha cambiato il calendario"
                         : s.Posta.Cercate.Count > 0 ? "ha cercato nella posta" : !s.Nascosto ? "e' ricomparso" : null;
                tot[d.tipo] = tot.GetValueOrDefault(d.tipo) + 1;
                if (problema == null) ok[d.tipo] = ok.GetValueOrDefault(d.tipo) + 1;
                else errori.AppendLine($"[{d.tipo}] \"{d.turni[0]}\": {problema}\n     {string.Join("\n     ", s.Registro)}");
                continue;
            }
            try
            {
                for (int i = 0; i < d.turni.Count; i++)
                {
                    if (i == 0) s.Dice("Ehi Ghiotto, " + d.turni[i], wake: true);
                    else { s.Passano(2); s.Dice(d.turni[i], wake: false); }
                }
                problema = Problema(s, d);
            }
            catch (Exception e) { problema = "eccezione: " + e.Message; }
            tot[d.tipo] = tot.GetValueOrDefault(d.tipo) + 1;
            if (problema == null) ok[d.tipo] = ok.GetValueOrDefault(d.tipo) + 1;
            else errori.AppendLine($"[{d.tipo}] {string.Join(" -> ", d.turni.Select((t, i) => $"\"{t}\" ({d.intenti[i][0]} {d.intenti[i][1].GetDouble():0.00})"))}: {problema}\n     {string.Join("\n     ", s.Registro)}");
        }
        var sb = new StringBuilder();
        sb.AppendLine($"dialoghi: {tot.Values.Sum()}, giusti: {ok.Values.Sum()}");
        foreach (var k in tot.Keys) sb.AppendLine($"{k,-20} {ok.GetValueOrDefault(k)}/{tot[k]}");
        sb.AppendLine().Append(errori);
        File.WriteAllText(file + ".esito.txt", sb.ToString());
    }
}
