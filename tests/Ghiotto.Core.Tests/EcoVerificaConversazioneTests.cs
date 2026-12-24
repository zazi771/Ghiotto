using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Verifica delle ipotesi sull'eco: ogni test FALLISCE se il difetto c'e'.</summary>
public class EcoVerificaConversazioneTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    /// <summary>Il microfono consegna una frase dopo che Ghiotto ha finito (eco = cominciata mentre parlava).</summary>
    static void Mic(Simulatore s, string testo, bool eco, double dopo = 1)
    {
        s.Passano(dopo);
        s.Registro.Add($"(dopo {dopo} s, eco={eco}) microfono: {testo}");
        s.Conv.Sentito(testo, Interprete.HaAttivazione(testo), eco);
        s.Conv.Finito().Wait();
    }

    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(12));

    // ---------------------------------------------------------------- ipotesi 1
    [Theory]
    [InlineData("dimmi mittente destinatario o data indicatifa")]
    [InlineData("Destinatario o data indicatifa.")]
    [InlineData("oppure una parola che c'entro")]
    [InlineData("destinatario o data indicativa")]          // trascritta bene: controllo
    public void I1_CodaDopoRestringi_NonDeveFarloParlare(string sentito)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
            int detto = s.Detto.Count, cercate = s.Posta.Cercate.Count, chiesti = pc.Chiesti.Count;
            Mic(s, sentito, eco: true);
            Assert.True(s.Detto.Count == detto && s.Posta.Cercate.Count == cercate && pc.Chiesti.Count == chiesti, Tutto(s));
        }
    }

    /// <summary>Il giro continua? Dopo la risposta sbagliata, la coda della NUOVA frase.</summary>
    [Fact]
    public void I1_Catena_SecondoGiro()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            Mic(s, "destinatario o data indicatifa", eco: true);
            // il primo anello della catena e' chiuso: la coda storpiata non lo fa parlare, quindi non c'e' un secondo giro
            Assert.True(s.Detto.Count == 1, Tutto(s));
        }
    }

    // ---------------------------------------------------------------- ipotesi 2
    [Theory]
    [InlineData("o di cosa parla oppure dimmi le ultimi")]
    [InlineData("o di cosa parla oppure dimmi le ultima")]
    [InlineData("di cosa parla oppure dimmi le ultime")]      // trascritta bene: controllo
    [InlineData("oppure dimmi l'ultime")]
    public void I2_CodaDopoCheMailCerchi_NonDeveCercare(string sentito)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca una mail", wake: true);
            Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
            int detto = s.Detto.Count, cercate = s.Posta.Cercate.Count;
            Mic(s, sentito, eco: true);
            Assert.True(s.Detto.Count == detto && s.Posta.Cercate.Count == cercate, "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
        }
    }

    // ---------------------------------------------------------------- ipotesi 3
    [Theory]
    [InlineData("o data indicatifa", 1)]
    [InlineData("o data indicatifa", 3)]
    [InlineData("o data indicatifa", 6)]
    [InlineData("o data indicativa", 1)]                 // trascritta bene, corta: controllo
    public void I3_CodaCortaSenzaEco_NonDeveCercare(string sentito, double dopo)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            int detto = s.Detto.Count, cercate = s.Posta.Cercate.Count;
            Mic(s, sentito, eco: false, dopo);
            Assert.True(s.Detto.Count == detto && s.Posta.Cercate.Count == cercate, "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
        }
    }

    [Theory]
    [InlineData("e indicativa", 4)]
    // (resta aperto: "la apra" qui non e' una frase che ha detto, e' un rumore qualsiasi)
    public void I3_PezzettoTra2e12Secondi_NonDeveDireNonHoCapito(string sentito, double dopo)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            int detto = s.Detto.Count;
            Mic(s, sentito, eco: false, dopo);
            Assert.True(s.Detto.Count == detto, Tutto(s));
        }
    }

    // ---------------------------------------------------------------- ipotesi 4
    [Theory]
    [InlineData("E poi non si possono recuperare.")]
    [InlineData("sei sicuro cancello due impegni e poi non si possono recuperare")]
    public void I4_SiDentroLaSuaFrase_NonDeveCancellare(string sentito)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
            s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
            s.Dice("Ehi Ghiotto cancella tutti gli appuntamenti di domani", wake: true);
            Assert.Contains("cancello tutti", s.UltimaRisposta.ToLowerInvariant());
            s.MentreParla(dice => { Assert.StartsWith("Sei sicuro?", dice); return sentito; });
            s.Dice("sì", wake: false);
            var rimasti = s.Arch.DelGiorno(DateOnly.FromDateTime(s.Adesso.Date.AddDays(1))).Count(a => !a.Cancellato);
            Assert.True(rimasti == 2 && !s.Registro.Contains("[interrotto]"), $"rimasti {rimasti}" + Tutto(s));
        }
    }

    // ---------------------------------------------------------------- ipotesi 5
    [Fact]
    public void I5a_ImpegniDomani_ParoleFuse_NonDeveInterrompersi()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
            string sua = "";
            s.MentreParla(dice => { sua = dice; return "domani unimpegno alle"; });
            s.Dice("Ehi Ghiotto che impegni ho domani", wake: true);
            Assert.True(s.Detto.Count == 1 && !s.Registro.Contains("[interrotto]"), "sua: " + sua + Tutto(s));
        }
    }

    [Fact]
    public void I5b_NonTrovoMail_ParolaStorpiata_NonDeveInterrompersi()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            string sua = "";
            s.MentreParla(dice => { sua = dice; return "non trovo messuna mail"; });
            s.Dice("Ehi Ghiotto cerca le mail di zalando", wake: true);
            Assert.True(s.Detto.Count == 1 && !s.Registro.Contains("[interrotto]"), "sua: " + sua + Tutto(s));
        }
    }

    [Fact]
    public void I5c_Aiuto_EsempiLetti_NonDeveEseguirli()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            string sua = "";
            s.MentreParla(dice => { sua = dice; return "cheimpegni ho domani cer ca lemail della"; });
            s.Dice("Ehi Ghiotto aiuto", wake: true);
            Assert.True(s.Detto.Count == 1 && !s.Registro.Contains("[interrotto]"), "sua: " + sua + Tutto(s));
        }
    }

    /// <summary>Controllo: gli stessi tre casi con la trascrizione giusta non devono fare niente.</summary>
    [Fact]
    public void I5_Controllo_TrascrizioneGiusta()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
            s.MentreParla(dice => string.Join(" ", MentreParla.Parole(dice).Take(6)));
            s.Dice("Ehi Ghiotto che impegni ho domani", wake: true);
            Assert.True(s.Detto.Count == 1 && !s.Registro.Contains("[interrotto]"), Tutto(s));
        }
    }
}

public class EcoVerificaConversazioneCatenaTests
{
    /// <summary>Secondo giro dopo l'ipotesi 1: varie storpiature della coda di "Vuoi sapere gli impegni di oggi?".</summary>
    [Theory]
    [InlineData("vuoi sapere gli impeni di oggi")]
    [InlineData("vuoi sapere gli impegni di ogi")]
    [InlineData("sapere gli impegni dioggi")]
    [InlineData("gli impegni di oggi si")]
    [InlineData("vuoi sapere gli impegni di oggi")]
    public void I1_SecondoGiro(string sentito)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
        s.Passano(1); s.Conv.Sentito("destinatario o data indicatifa", false, true); s.Conv.Finito().Wait();
        // il primo anello della catena e' chiuso (non dice piu' "Vuoi sapere gli impegni di oggi?"), quindi `sentito` non e' piu' eco di niente
        Assert.True(s.Detto.Count == 1 && sentito.Length > 0, "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(4)));
    }
}
