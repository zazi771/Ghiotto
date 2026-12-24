using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Il papa' simulato (strumenti/papa_simulato.py): dice un comando, anche incompleto, e poi risponde da solo a quello che
/// Ghiotto chiede (cosa, quando, a che ora, conferma; a volte "no" e la ripete). Alla fine ci deve essere UN appuntamento
/// con la cosa, il giorno e l'ora giusti. Gira solo con GHIOTTO_PAPA=file.jsonl; scrive file.esito.txt.
/// </summary>
public class PapaSimulatoTests
{
    sealed record Scenario(string tipo, string frase, string cosa, string parola, string giorno, string data, string ora_frase, string ora,
                           string si, string no, string? sbagliata, bool con_nome_prima, Dictionary<string, JsonElement[]> intenti);

    static string Chiave(string t) => Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(t)), @"[^a-z0-9 ]", "").Trim();

    /// <summary>Cosa risponde il papa' a quello che ha appena detto Ghiotto (null = la conversazione e' finita).</summary>
    static string? Risponde(Scenario sc, string r, ref bool sbagliataDetta, ref bool noDetto, ref bool oraDetta, ref bool quandoDetto)
    {
        if (Regex.IsMatch(r, @"Che appuntamento è\?|ripetimelo"))
        {
            if (sc.sbagliata != null && !sbagliataDetta) { sbagliataDetta = true; return sc.sbagliata; }
            return sc.cosa;
        }
        if (r.EndsWith("giusto?"))
        {
            if (sc.sbagliata != null && !noDetto && Testo.Normalizza(r).Contains(Testo.Normalizza(sc.sbagliata).Split(' ').Last())) { noDetto = true; return sc.no; }
            return sc.si;
        }
        if (r.StartsWith("Quando") && !quandoDetto) { quandoDetto = true; return sc.giorno + " " + sc.ora_frase; }
        if (Regex.IsMatch(r, @"\b(che ora|A che ora|a che ora|l'ora)\b") && !oraDetta) { oraDetta = true; return sc.ora_frase; }
        if (r.StartsWith("Dimmi")) return null;      // gestito fuori (dopo "Ehi Ghiotto")
        return null;
    }

    static string? Problema(Simulatore s, Scenario sc)
    {
        var l = s.Arch.Tutti();
        if (l.Count != 1) return l.Count == 0 ? "non ha creato l'appuntamento" : $"ne ha creati {l.Count}";
        var a = l[0];
        var atteso = DateTime.Parse(sc.data + "T" + sc.ora + ":00");
        if (!Testo.Normalizza(a.Titolo).Contains(sc.parola)) return $"titolo sbagliato ({a.Titolo})";
        if (a.Inizio.Date != atteso.Date) return $"giorno sbagliato ({a.Inizio:dd/MM})";
        if (a.Inizio != atteso && !(FrasiVarieTests.Serale(a.Titolo) && a.Inizio == atteso.AddHours(12))) return $"ora sbagliata ({a.Inizio:HH:mm} invece di {atteso:HH:mm})";
        return null;
    }

    [Fact]
    public void Valuta()
    {
        var file = Environment.GetEnvironmentVariable("GHIOTTO_PAPA");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
        var lista = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<Scenario>(l)!).ToList();
        var ok = new SortedDictionary<string, int>(); var tot = new SortedDictionary<string, int>();
        var errori = new StringBuilder();
        foreach (var sc in lista)
        {
            using var s = new Simulatore();
            var mappa = sc.intenti.ToDictionary(kv => Chiave(kv.Key), kv => (kv.Value[0].GetString()!, (float)kv.Value[1].GetDouble()));
            s.Cervello.Classificatore = t => mappa.TryGetValue(Chiave(t), out var k) ? k : null;
            string? problema;
            try
            {
                if (sc.con_nome_prima) { s.Dice("Ehi Ghiotto", wake: true); s.Passano(1); s.Dice(sc.frase, wake: false); }
                else s.Dice("Ehi Ghiotto, " + sc.frase, wake: true);
                bool sb = false, no = false, or = false, qu = false;
                for (int giro = 0; giro < 8; giro++)
                {
                    var r = Risponde(sc, s.UltimaRisposta, ref sb, ref no, ref or, ref qu);
                    if (r == null) break;
                    s.Passano(2);
                    s.Dice(r, wake: false);
                }
                problema = Problema(s, sc);
            }
            catch (Exception e) { problema = "eccezione: " + e.Message; }
            var k = sc.tipo + (sc.sbagliata != null ? "+no" : "") + (sc.con_nome_prima ? "+nome" : "");
            tot[k] = tot.GetValueOrDefault(k) + 1;
            if (problema == null) ok[k] = ok.GetValueOrDefault(k) + 1;
            else errori.AppendLine($"[{k}] \"{sc.frase}\" ({string.Join(", ", sc.intenti.Select(kv => $"{kv.Key}={kv.Value[0]} {kv.Value[1].GetDouble():0.00}"))}): {problema}\n     {string.Join("\n     ", s.Registro)}");
        }
        var sbt = new StringBuilder();
        sbt.AppendLine($"scenari: {tot.Values.Sum()}, giusti: {ok.Values.Sum()}");
        foreach (var k in tot.Keys) sbt.AppendLine($"{k,-24} {ok.GetValueOrDefault(k)}/{tot[k]}");
        sbt.AppendLine().Append(errori);
        File.WriteAllText(file + ".esito.txt", sbt.ToString());
    }
}
