using System.Text.Json;
using Ghiotto.Core;
using Xunit;
using Xunit.Abstractions;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Quello che il motore voce VERO ha sentito nel simulatore audio (strumenti/simula_audio.py: ventola, registrazioni
/// del papa', eco della voce di Ghiotto dalle casse) rigiocato nella conversazione vera.
/// Il file si rigenera col simulatore; qui si controlla che la conversazione reagisca giusto a quello che arriva.
/// </summary>
public class ScenariAudioTests
{
    readonly ITestOutputHelper scrivi;
    public ScenariAudioTests(ITestOutputHelper o) => scrivi = o;

    sealed record Evento(string text, bool wake, bool eco);
    sealed record Scenario(string nome, string modo, string? dice, string atteso, List<Evento> eventi);

    static List<Scenario> Carica()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "dati", "scenari_audio.jsonl"))) dir = Path.GetDirectoryName(dir);
        if (dir == null) return new();
        return File.ReadAllLines(Path.Combine(dir, "dati", "scenari_audio.jsonl"))
            .Where(l => l.Trim().Length > 0)
            .Select(l => JsonSerializer.Deserialize<Scenario>(l)!)
            .ToList();
    }

    static Simulatore DopoUnaDomanda()
    {
        var s = new Simulatore();
        s.Scrive("che ore sono");             // risponde e chiede "Ti serve altro?": ascolta senza il nome
        return s;
    }

    [Fact]
    public void Ventola_NonFaParlareGhiotto()
    {
        foreach (var sc in Carica().Where(x => x.atteso == "niente" && x.dice == null))
        {
            using var s = sc.modo == "command" ? DopoUnaDomanda() : new Simulatore();
            int prima = s.Detto.Count;
            foreach (var e in sc.eventi.Where(e => !e.eco)) s.Dice(e.text, e.wake);
            Assert.True(s.Detto.Count == prima, $"{sc.nome}/{sc.modo}: il rumore lo ha fatto parlare:\n{s}");
        }
    }

    [Fact]
    public void RisposteBrevi_SopraLaVentola()
    {
        foreach (var sc in Carica().Where(x => x.nome.StartsWith("risposta_")))
        {
            using var s = DopoUnaDomanda();
            Assert.True(sc.eventi.Any(e => !e.eco), $"{sc.nome}: \"{sc.atteso}\" detto dal papa' non e' stato sentito");
            foreach (var e in sc.eventi.Where(e => !e.eco)) s.Dice(e.text, e.wake);
            scrivi.WriteLine($"{sc.nome}: {string.Join(" | ", sc.eventi.Select(e => e.text))} -> {s.UltimaRisposta}");
            switch (sc.atteso)
            {
                case "grazie": Assert.Contains("Prego", s.UltimaRisposta); break;
                // ("ok" da solo non chiude piu' la conversazione - la chiudono solo no / basta / a posto / grazie: e' un si')
                case "ok": Assert.True(!s.Dorme && s.UltimaRisposta == "Dimmi!", $"{sc.nome}: \"ok\" e' un si', non una chiusura\n{s}"); break;
                case "va bene grazie": case "no": Assert.True(s.Dorme, $"{sc.nome}: doveva chiudere\n{s}"); break;
            }
        }
    }

    [Fact]
    public void MentreGhiottoParla()
    {
        foreach (var sc in Carica().Where(x => x.dice != null))
        {
            using var s = new Simulatore();
            s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
            s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
            foreach (var e in sc.eventi.Where(e => e.eco)) { var t = e.text; s.MentreParla(_ => t); }
            if (sc.nome.StartsWith("mentre_legge")) s.Scrive("che impegni ho domani");
            else s.Conv.Rispondi(new Risposta(sc.dice!)).Wait();      // dice esattamente la frase del simulatore
            foreach (var e in sc.eventi.Where(e => !e.eco)) s.Dice(e.text, e.wake);
            s.Conv.Finito().Wait();

            bool interrotto = s.Registro.Contains("[interrotto]");
            string sentito = string.Join(" | ", sc.eventi.Select(e => e.text));
            string parola = sc.atteso switch { "si cancella" => "cancell", "nasconditi" => "nascond", "sparisci" => "sparisc", _ => "" };
            bool capito = parola != "" && sentito.Contains(parola, StringComparison.OrdinalIgnoreCase);
            scrivi.WriteLine($"{sc.nome}: sentito [{sentito}] -> {(interrotto ? "si ferma" : "continua")}" +
                             (parola != "" && !capito ? "  (la parola del papa' non e' arrivata: problema dell'audio)" : ""));

            if (sc.atteso is "basta" or "niente")
                Assert.False(interrotto, $"{sc.nome}: non doveva fermarsi\n{s}\n" + string.Join("\n", s.Log));
            if (capito)
            {
                Assert.True(interrotto, $"{sc.nome}: ha sentito il comando ma non si e' fermato\n{s}");
                if (sc.atteso is "nasconditi" or "sparisci") Assert.True(s.Nascosto, $"{sc.nome}: non si e' nascosto\n{s}");
            }
        }
    }
}
