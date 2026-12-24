using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

/// <summary>Con un tasto filtro acceso un comando vero resta comando: "basta", "calendario", "cerca la mail di ...".</summary>
public class Notte1_scritto_FiltroEComandi
{
    static (Simulatore s, ComputerFinto pc) ConFiltroFoto()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.FiltroCerca = "foto";
        s.Conv.FiltroCambiato().Wait(); s.Conv.Finito().Wait();
        return (s, pc);
    }

    [Fact]
    public void FiltroAcceso_Basta_LoMandaVia()
    {
        var (s, pc) = ConFiltroFoto();
        using (s)
        {
            s.Scrive("che ore sono");
            s.Scrive("basta");
            Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Theory]
    [InlineData("calendario", Azione.ApriCalendario)]
    [InlineData("impostazioni", Azione.ApriImpostazioni)]
    public void FiltroAcceso_ParolaComando_ApreQuello(string frase, Azione attesa)
    {
        var (s, pc) = ConFiltroFoto();
        using (s)
        {
            s.Scrive(frase);
            Assert.Contains(s.Azioni, a => a.Azione == attesa);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Theory]
    [InlineData("cerca la mail di paypal")]
    [InlineData("mail paypal")]
    public void FiltroFotoAcceso_CercaLaMailDi_CercaNellaPosta(string frase)
    {
        var (s, pc) = ConFiltroFoto();
        using (s)
        {
            s.Scrive(frase);
            Assert.Contains("paypal", s.Posta.Cercate);
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>Controllo: una parola qualunque col filtro acceso resta una ricerca li'.</summary>
    [Fact]
    public void Controllo_ParolaQualunque_RestaRicercaTraLeFoto()
    {
        var (s, pc) = ConFiltroFoto();
        using (s)
        {
            s.Scrive("zzzqqq");
            Assert.Equal("Non ho trovato niente tra le foto.", s.UltimaRisposta);
            Assert.NotEmpty(pc.Chiesti);
        }
    }
}

public class Notte1_calendario_AnziAltroGiornoNellaDomandaOra
{
    [Fact]
    public void AnziDopodomaniAlle10()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista domani", wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice("anzi dopodomani alle 10", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Controllo: la sola ora resta nel giorno gia' detto.</summary>
    [Fact]
    public void Controllo_SoloLOra_RestaDomani()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista domani", wake: true);
        s.Dice("alle 10", wake: false).Conferma();
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

public class Notte1_calendario_HoUnImpegnoConOra
{
    [Fact]
    public void ChiedeCheImpegnoE()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, ho un impegno giovedì alle 16", wake: true);
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        s.Dice("devo andare dal notaio", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 17, 16, 0, 0), a.Inizio);
    }

    /// <summary>Controllo: la domanda resta una domanda.</summary>
    [Theory]
    [InlineData("ho un impegno giovedì?")]
    [InlineData("ho impegni giovedì")]
    [InlineData("che impegni ho giovedì")]
    public void Controllo_LaDomandaRestaDomanda(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Contains("non hai impegni", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class Notte1_calendario_RicordamiUnaCosa
{
    [Fact]
    public void ChiedeCosa_NonQuandoHaiDomani()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, ricordami una cosa domani alle 9", wake: true);
        Assert.DoesNotContain("Quando hai domani", s.UltimaRisposta);
        s.Dice("chiamare l'idraulico", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 9, 0, 0), a.Inizio);
        Assert.Contains("idraulico", a.Titolo);
    }
}

public class Notte1_calendario_SpostaIndicatoConLOra
{
    [Fact]
    public void SpostaQuelloDelle12Alle13()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, sposta l'appuntamento delle 12 alle 13", wake: true);
        Assert.DoesNotContain("delle 12 in calendario", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("visita al dentista", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 16, 13, 0, 0), a.Inizio);
    }

    /// <summary>Se a quell'ora non c'e' niente non nasce un appuntamento che si chiama come un'ora.</summary>
    [Fact]
    public void NessunoAQuellOra_NonNeCreaUnoFinto()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, sposta l'appuntamento delle 9 alle 13", wake: true);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("visita al dentista", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 16, 12, 0, 0), a.Inizio);
    }
}

public class Notte1_calendario_SpostaNelPassato
{
    [Fact]
    public void NonSpostaAIeri()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, sposta il dentista a ieri", wake: true);
        s.Dice("sì", wake: false);
        Assert.True(Assert.Single(s.Arch.Tutti()).Inizio >= s.Adesso, s.ToString());
    }
}

public class Notte1_calendario_Preavviso
{
    [Fact]
    public void CambiaIlPreavvisoA15Minuti()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, cambia il preavviso a 15 minuti", wake: true);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
        Assert.Equal(15, s.Imp.PreavvisoMin);
    }

    [Theory]
    [InlineData("avvisami due ore prima del dentista")]
    [InlineData("per il dentista avvisami due ore prima")]
    public void PreavvisoDiUnSoloAppuntamento(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Equal(120, s.Arch.Tutti().Single(a => a.Titolo == "visita al dentista").PreavvisoMin);
        Assert.Equal(30, s.Arch.Tutti().Single(a => a.Titolo == "farmacia").PreavvisoMin);
        Assert.Equal(30, s.Imp.PreavvisoMin);       // il predefinito resta 30 minuti
    }

    /// <summary>Un appuntamento nominato che in calendario non c'e': lo dice, e il predefinito non cambia.</summary>
    [Fact]
    public void NomeCheNonCe_NonCambiaIlPredefinito()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Dice("Ghiotto, avvisami due ore prima del notaio", wake: true);
        Assert.Contains("Non trovo", s.UltimaRisposta);
        Assert.Equal(30, s.Imp.PreavvisoMin);
        Assert.Equal(30, Assert.Single(s.Arch.Tutti()).PreavvisoMin);
    }

    /// <summary>Controllo: senza nominare un appuntamento cambia il predefinito, come prima.</summary>
    [Fact]
    public void Controllo_SenzaNome_CambiaIlPredefinito()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, avvisami due ore prima", wake: true);
        Assert.Equal(120, s.Imp.PreavvisoMin);
    }
}

public class Notte1_calendario_Doppione
{
    [Theory]
    [InlineData("segna il dentista domani alle 10")]
    [InlineData("domani alle 10 ho il dentista")]
    public void RipetutoUguale_NeRestaUno(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Controllo: la stessa cosa a un'altra ora e' un altro appuntamento.</summary>
    [Fact]
    public void Controllo_AltraOra_SonoDue()
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, segna la pastiglia domani alle 10", wake: true);
        s.Segna("Ghiotto, segna la pastiglia domani alle 18", wake: true);
        Assert.Equal(2, s.Arch.Tutti().Count);
    }
}

public class Notte1_calendario_ElencoPeriodi
{
    static Simulatore Casa()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "pizza", Inizio = new DateTime(2026, 12, 19, 20, 0, 0) });      // sabato
        s.Arch.Salva(new Appuntamento { Titolo = "pranzo da Anna", Inizio = new DateTime(2026, 12, 20, 13, 0, 0) });   // domenica
        return s;
    }

    [Theory]
    [InlineData("che impegni ho nel weekend", "pizza")]
    [InlineData("che impegni ho nel weekend", "pranzo")]
    [InlineData("che impegni ho nel fine settimana", "pranzo")]
    [InlineData("che impegni ho sabato e domenica", "pizza")]
    [InlineData("che impegni ho sabato e domenica", "pranzo")]
    [InlineData("che impegni ho nei prossimi giorni", "dentista")]
    [InlineData("elenca tutti gli impegni", "dentista")]
    public void RispondeConGliImpegni(string frase, string atteso)
    {
        using var s = Casa();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("Non sono sicuro", s.UltimaRisposta);
        Assert.Contains(atteso, s.UltimaRisposta);
    }

    /// <summary>Il weekend non comprende il mercoledi'.</summary>
    [Fact]
    public void Weekend_SoloSabatoEDomenica()
    {
        using var s = Casa();
        s.Dice("Ghiotto, che impegni ho nel weekend", wake: true);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
    }
}

/// <summary>Con l'elenco delle mail davanti, cancellare / rispondere / inoltrare / stampare va RIFIUTATO con la frase solita.</summary>
public class Notte1_mailfile_04_CancellareRispondereNonRifiutato
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();                 // classificatore vero, posta finta (3 mail di PayPal)
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Theory]
    [InlineData("Ghiotto, cancella tutte le mail di paypal")]
    [InlineData("Ghiotto, rispondi a paypal")]
    [InlineData("Ghiotto, inoltra la prima a mio figlio")]
    [InlineData("rispondi alla prima")]
    [InlineData("inoltrala a Luca")]
    [InlineData("stampa la prima")]
    [InlineData("cancellale tutte")]
    [InlineData("cancella la prima")]
    [InlineData("Ghiotto, elimina la seconda")]
    public void ElencoMail_SiRifiuta(string frase)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        int prima = s.Posta.Cercate.Count;
        s.Dice(frase);
        Assert.True(prima == s.Posta.Cercate.Count && s.UltimaRisposta.StartsWith("Le mail posso solo cercarle"), Tutto(s, pc));
        Assert.Contains(s.Arch.Tutti(), a => !a.Cancellato && a.Titolo == "visita al dentista");
    }

    /// <summary>Controllo: senza l'elenco aperto la stessa frase e' rifiutata bene.</summary>
    [Fact]
    public void Controllo_SenzaElencoERifiutato()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cancella tutte le mail di paypal");
        Assert.StartsWith("Le mail posso solo cercarle", s.UltimaRisposta);
    }

    /// <summary>Controllo: con l'elenco delle mail aperto un appuntamento nominato col nome si cancella ancora.</summary>
    [Fact]
    public void Controllo_ConElenco_CancellaIlDentistaRestaCalendario()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("Ghiotto, cancella il dentista");
        Assert.True(s.UltimaRisposta.Contains("dentista") && !s.UltimaRisposta.StartsWith("Le mail"), Tutto(s, pc));
    }
}

/// <summary>"Vuoi che la apra?" (una foto) -> "cancellala": nessuno ha parlato di appuntamenti.</summary>
public class Notte1_mailfile_05_CancellalaSuUnFile
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonProponeDiCancellareUnAppuntamento(bool scritto)
    {
        var (s, pc) = Casa(); using var _ = s;
        if (scritto) { s.Scrive("natale"); s.Scrive("cancellala"); }
        else { s.Dice("Ehi Ghiotto, trova le foto di natale"); s.Dice("cancellala", wake: false); }
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
        if (scritto) s.Scrive("sì"); else s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Any(a => !a.Cancellato && a.Titolo == "visita al dentista"), Tutto(s, pc));
    }

    /// <summary>Controllo: "cancellalo" subito dopo aver parlato di un appuntamento vale ancora per lui.</summary>
    [Fact]
    public void Controllo_DopoAverParlatoDelDentista_CancellaloValeAncora()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, quando ho il dentista");
        s.Dice("Ghiotto, cancellalo");
        Assert.True(s.UltimaRisposta.Contains("dentista"), Tutto(s, pc));
    }
}

/// <summary>Domanda sull'elenco aperta, il papa' dice solo "Ehi Ghiotto": risponde "Dimmi!" e l'elenco resta dov'e'.</summary>
public class Notte1_mailfile_06_EhiGhiottoToglieLElenco
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Theory]
    [InlineData("Ehi Ghiotto, cerca le mail di paypal")]
    [InlineData("Ehi Ghiotto, cerca la bolletta")]
    public void LElencoResta(string ricerca)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice(ricerca);
        s.Dice("Ehi Ghiotto");
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        Assert.True(s.RisultatiNascosti == 0, Tutto(s, pc));
    }
}
