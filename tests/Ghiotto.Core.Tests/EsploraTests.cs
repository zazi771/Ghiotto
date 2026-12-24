using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Gioca le frasi di strumenti/esplora.py (GHIOTTO_ESPLORA=file.jsonl) e scrive cosa ha fatto Ghiotto (da leggere a occhio).</summary>
public class EsploraTests
{
    sealed record Riga(List<string> turni, List<List<JsonElement>> intenti);

    static string Chiave(string t) => Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(t)), @"[^a-z0-9 ]", "").Trim();

    [Fact]
    public void Esplora()
    {
        var file = Environment.GetEnvironmentVariable("GHIOTTO_ESPLORA");
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
        var sb = new StringBuilder();
        foreach (var l in File.ReadAllLines(file).Where(x => x.Trim().Length > 0))
        {
            var r = JsonSerializer.Deserialize<Riga>(l)!;
            using var s = new Simulatore();
            s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
            s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
            var mappa = r.turni.Select((t, i) => (Chiave(t), r.intenti[i][0].GetString()!, (float)r.intenti[i][1].GetDouble())).ToList();
            s.Cervello.Classificatore = t => mappa.FirstOrDefault(m => m.Item1 == Chiave(t)) is var m && m.Item1 != null ? (m.Item2, m.Item3) : null;
            var vecchi = s.Arch.Tutti().Select(a => a.Id).ToHashSet();
            for (int i = 0; i < r.turni.Count; i++)
            {
                var t = r.turni[i];
                // "@promemoria": arriva l'ora del promemoria del dentista (domani 11:30); "@minuti N": passano N minuti
                if (t.Trim() == "@promemoria")
                {
                    s.Adesso = s.Adesso.Date.AddDays(1).AddHours(11).AddMinutes(30);
                    s.Attesa = w => w >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
                    var dent = s.Arch.Tutti().First(a => a.Titolo == "visita al dentista");
                    dent.Avvisato = true; s.Arch.Salva(dent);
                    _ = s.Conv.Promemoria(new EventoPromemoria(dent, s.Cervello.TestoPromemoria(dent, s.Adesso), false));
                    sb.AppendLine($"  [toc toc] -> {s.UltimaRisposta}");
                    continue;
                }
                if (Regex.Match(t.Trim(), @"^@minuti (\d+)$") is { Success: true } pm)
                {
                    s.Passano(int.Parse(pm.Groups[1].Value) * 60);
                    sb.AppendLine($"  [passano {pm.Groups[1].Value} minuti] -> {s.UltimaRisposta}");
                    continue;
                }
                if (i == 0) s.Dice("Ehi Ghiotto, " + t, wake: true); else s.Dice(t);
                sb.AppendLine($"{(i == 0 ? "*" : " ")} {t}  [{mappa[i].Item2} {mappa[i].Item3:0.00}]");
                sb.AppendLine($"    -> {s.UltimaRisposta}");
            }
            var extra = new List<string>();
            var nuovi = s.Arch.Tutti().Where(a => !vecchi.Contains(a.Id)).Select(a => $"+{a.Titolo}@{a.Inizio:dd/MM HH:mm}");
            extra.AddRange(nuovi);
            if (s.Arch.Tutti().Count(a => vecchi.Contains(a.Id)) < 2) extra.Add("CANCELLATO");
            if (s.Posta.Cercate.Count > 0) extra.Add("mail:" + string.Join("|", s.Posta.Cercate));
            if (s.Arch.Tutti().FirstOrDefault(a => a.Titolo == "visita al dentista") is { Confermato: true }) extra.Add("confermato");
            if (s.Conv.PromemoriaInCorso) extra.Add("promemoria aperto");
            if (s.Dorme) extra.Add("dorme"); if (s.Nascosto) extra.Add("nascosto");
            if (extra.Count > 0) sb.AppendLine("    [" + string.Join(", ", extra) + "]");
        }
        File.WriteAllText(file + ".esito.txt", sb.ToString());
    }
}
