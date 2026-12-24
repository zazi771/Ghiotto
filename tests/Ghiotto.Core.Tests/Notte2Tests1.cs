using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

/// <summary>Un elenco tolto dallo schermo (la ricerca dopo non ha trovato niente) non si deve piu' poter "aprire".</summary>
public class Notte2_mailfile_ElencoTolto
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore(); var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        return (s, pc);
    }

    [Theory]
    [InlineData("Ehi Ghiotto, cerca pippo", "la seconda", false)]
    [InlineData("Ehi Ghiotto, cerca le mail di ebay", "la seconda", false)]
    [InlineData("Ehi Ghiotto, apri pippo", "la seconda", false)]
    [InlineData("Ehi Ghiotto, cerca pippo", "Ghiotto, aprila", true)]
    public void File_DopoUnaRicercaVuotaLElencoVecchioNonSiApre(string ricercaVuota, string scelta, bool nome)
    {
        var (s, pc) = Casa();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);      // l'elenco delle due bollette
            s.Dice(ricercaVuota, wake: true);
            Assert.True(s.RisultatiNascosti >= 1, s.ToString());       // l'elenco delle bollette non e' piu' sullo schermo
            s.Dice(scelta, wake: nome);
            Assert.True(pc.Aperti.Count == 0, "ha aperto " + string.Join(", ", pc.Aperti) + "\n" + s);
        }
    }

    [Fact]
    public void Scritto_DopoUnaRicercaVuotaLElencoVecchioNonSiApre()
    {
        var (s, pc) = Casa();
        using (s)
        {
            s.Scrive("bolletta");
            s.Scrive("pippo");
            Assert.True(s.RisultatiNascosti >= 1, s.ToString());
            s.Scrive("la seconda");
            Assert.True(pc.Aperti.Count == 0, "ha aperto " + string.Join(", ", pc.Aperti) + "\n" + s);
        }
    }

    [Fact]
    public void Mail_DopoUnaRicercaVuotaNelComputerLElencoVecchioNonSiApre()
    {
        var (s, _) = Casa();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            s.Dice("Ehi Ghiotto, apri pippo", wake: true);
            Assert.True(s.RisultatiNascosti >= 1, s.ToString());       // l'elenco delle mail non e' piu' sullo schermo
            s.Dice("la seconda", wake: false);
            Assert.True(!s.Azioni.Any(a => a.Azione == Azione.ApriMail), s.ToString());
        }
    }

}

/// <summary>Con la domanda "Se vuoi che restringa il campo..." aperta, una richiesta chiara detta COL NOME non e' una parola da cercare.</summary>
public class Notte2_mailfile_RestringiMangiaLaRichiesta
{
    [Theory]
    [InlineData("Ghiotto, domani ho il dentista alle 10")]
    [InlineData("Ghiotto, domani alle 10 vado dal dentista")]
    [InlineData("Ghiotto, giovedì ho la visita dal cardiologo alle 9")]
    public void UnAppuntamentoDettoColNome_SiSegna(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        Assert.Contains("restringa il campo", s.UltimaRisposta);
        s.Segna(frase, wake: true);
        Assert.True(s.Posta.Cercate.Count == 1, "ha cercato nella posta: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s);
        Assert.DoesNotContain("non trovo niente", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("Ghiotto, mi senti?", "Sì! Dimmi pure.")]
    [InlineData("Ghiotto, ci sei?", "Dimmi pure.")]
    [InlineData("Ghiotto, come ti chiami?", "Mi chiamo Ghiotto")]
    public void UnaDomandaAGhiottoColNome_NonSiCercaNellaPosta(string frase, string attesa)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(frase, wake: true);
        Assert.True(s.Posta.Cercate.Count == 1, "ha cercato nella posta: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s);
        Assert.Contains(attesa, s.UltimaRisposta);
    }
}

/// <summary>"data indicativa": gli intervalli ("fino a", "dopo", "dal ... al", "verso") detti per restringere sono un periodo, non parole.</summary>
public class Notte2_mailfile_RestringiConIntervallo
{
    [Theory]
    [InlineData("fino a novembre 2026")]
    [InlineData("dopo novembre 2026")]
    [InlineData("prima di dicembre 2026")]
    [InlineData("da novembre 2026 in poi")]
    [InlineData("dal 1 al 20 novembre 2026")]
    [InlineData("verso novembre 2026")]
    [InlineData("intorno a novembre 2026")]
    [InlineData("più o meno novembre 2026")]
    public void IlPeriodoNonDiventaUnaParolaDaCercare(string periodo)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        Assert.Contains("data indicativa", s.UltimaRisposta);
        s.Dice(periodo, wake: false);
        Assert.True(s.Posta.Cercate[^1] == "paypal", "ha cercato: " + s.Posta.Cercate[^1] + "\n" + s);
        Assert.DoesNotContain("non trovo niente", s.UltimaRisposta);
        Assert.True(s.Azioni[^1].Mail is { Count: > 0 }, s.ToString());
    }
}

/// <summary>"leggimi l'ultima mail" apre la mail e non chiede niente: quello che si sente dopo, senza nome, non e' una ricerca.</summary>
public class Notte2_mailfile_UltimaMailDomandaAperta
{
    [Theory]
    [InlineData("enel")]
    [InlineData("mario")]
    [InlineData("la casa di carta")]
    public void DopoAverApertoLUltimaMail_UnaParolaSenzaNomeNonCercaNellaPosta(string rumore)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, leggimi l'ultima mail", wake: true);
        Assert.StartsWith("Ecco l'ultima mail", s.UltimaRisposta);
        Assert.DoesNotContain("restringa", s.UltimaRisposta);       // non ha fatto nessuna domanda
        int cercate = s.Posta.Cercate.Count, dette = s.Detto.Count;
        s.Dice(rumore, wake: false);
        Assert.True(s.Posta.Cercate.Count == cercate, "ha cercato: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s);
        Assert.Equal(dette, s.Detto.Count);
    }

    [Fact]
    public void DopoAverApertoLUltimaMail_ChiedeSeServeAltro()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, leggimi l'ultima mail", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
    }
}

static class Notte2Eco
{
    public static Simulatore Casa(bool dentista = true)
    {
        var s = new Simulatore(); s.Cervello.Computer = new ComputerFinto();
        if (dentista) s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 10, 0, 0) });
        return s;
    }
    public static string Tutto(Simulatore s) => "\n" + s + "\n--- log:\n" + string.Join("\n", s.Log);
}

/// <summary>Dopo "Cancello il dentista di domani alle 10?" le risposte che riusano le sue parole valgono.</summary>
public class Notte2_nomeecoCancelloTests
{
    [Theory]
    [InlineData("sì cancella il dentista")]
    [InlineData("sì cancella il dentista di domani")]
    [InlineData("cancella")]
    public void SiCheRipeteLeSueParole_Cancella(string risposta)
    {
        using var s = Notte2Eco.Casa();
        s.Dice("Ghiotto, cancella il dentista", wake: true);
        Assert.Equal("Cancello il dentista di domani alle 10?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(risposta, wake: false);
        Assert.True(s.Arch.Tutti().Count == 0, $"'{risposta}' non ha cancellato" + Notte2Eco.Tutto(s));
    }

    [Fact]
    public void NoNonCancellare_EUnNo()
    {
        using var s = Notte2Eco.Casa();
        s.Dice("Ghiotto, cancella il dentista", wake: true);
        s.Passano(3);
        s.Dice("no non cancellare", wake: false);
        Assert.Single(s.Arch.Tutti());
        Assert.True(!s.UltimaRisposta.Contains("Non trovo") && !s.UltimaRisposta.Contains("Me lo ripeti"), Notte2Eco.Tutto(s));
    }
}

/// <summary>Con "Ti serve altro?" aperto, le frasi da annunciatore della TV non creano appuntamenti.</summary>
public class Notte2_nomeecoTvDopoAltroTests
{
    [Theory]
    [InlineData("l'appuntamento è per domani alle 21 su rai uno")]
    [InlineData("vi ricordo l'appuntamento di sabato alle 21")]
    [InlineData("ricordiamo che domani alle 15 c'è la replica")]
    public void FraseDellaTv_NonCreaAppuntamenti(string tv)
    {
        using var s = Notte2Eco.Casa();
        s.Dice("Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(30);
        s.Dice(tv, wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, "creato: " + string.Join(" | ", s.Arch.Tutti().Select(a => a.Titolo)) + Notte2Eco.Tutto(s));
    }
}

/// <summary>La coda storpiata della sua domanda "...giusto?" risentita dal microfono non conferma.</summary>
public class Notte2_nomeecoEcoGiustoTests
{
    [Theory]
    [InlineData("Ghiotto, aggiungi appuntamento domani alle sette|il notaio|di sera", "deviandare dalnotaio giusto")]
    [InlineData("Ghiotto, aggiungi appuntamento domani alle sette|il notaio|di sera", "devi andari dal notaio giusto")]
    [InlineData("Ghiotto, segna il notaio il 3 alle 11", "riferiscaal 3gennaio giusto")]
    [InlineData("Ghiotto, segna il notaio il 3 alle 11", "alle 11 deviandare dalnotaio giusto")]
    [InlineData("Ghiotto, domani alle 10 ho il dentista", "deviandare daldentista giusto")]
    public void CodaStorpiataDellaSuaDomanda_NonConfermaDaSola(string frasi, string eco)
    {
        using var s = Notte2Eco.Casa(dentista: false);
        foreach (var f in frasi.Split('|')) s.Dice(f, f.Contains("Ghiotto"));
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Passano(3);
        s.Eco(eco);
        Assert.True(s.Arch.Tutti().Count == 0, "la sua voce ha confermato l'appuntamento" + Notte2Eco.Tutto(s));
    }
}

public class Notte2_scritto_RicordamiDiChiamare
{
    [Fact]
    public void RicordamiDiChiamareLuigi_ConUnPranzoConLuigiInCalendario_EUnPromemoriaNuovo()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive("ricordami di chiamare luigi");
        Assert.DoesNotContain("pranzo", s.UltimaRisposta);
        Assert.Contains("Quando", s.UltimaRisposta);
    }
}

public class Notte2_scritto_ComandoDopoDomandaMail
{
    [Theory]
    [InlineData("paypal")]      // resta aperta "Se vuoi che restringa il campo..."
    [InlineData("mail")]        // resta aperta "Che mail cerchi?"
    public void DopoUnaDomandaSulleMail_UnAppuntamentoScrittoRestaUnAppuntamento(string prima)
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive(prima);
        int ricerche = s.Posta.Cercate.Count;
        s.SegnaScritto("domani alle 10 dentista");
        Assert.Equal(ricerche, s.Posta.Cercate.Count);
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "dentista" && a.Inizio == new DateTime(2026, 12, 16, 10, 0, 0));
    }
}

public class Notte2_scritto_ElencoVecchioDopoRicercaVuota
{
    [Theory]
    [InlineData("la seconda")] [InlineData("apri")] [InlineData("aprila")]
    public void DopoUnaRicercaCheNonTrovaNiente_NonApreUnFileDellElencoDiPrima(string frase)
    {
        var (s, pc) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive("bolletta");
        s.Scrive("xyzxyz");
        Assert.True(s.RisultatiNascosti > 0);     // l'elenco delle bollette non si vede piu'
        s.Scrive(frase);
        Assert.Empty(pc.Aperti);
        Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
    }
}

public class Notte2_scritto_AppuntamentoIncompleto
{
    [Theory]
    [InlineData("domenica messa", "A che ora")]
    // ("appuntamento dentista": dal 23 dicembre chiede prima se aggiungerlo o cercarlo, l'ha chiesto l'utente; con "nuovo" davanti parte come prima)
    [InlineData("appuntamento dentista", "Vuoi che aggiunga un appuntamento o che lo cerchi?")]
    [InlineData("nuovo appuntamento dentista", "Quando")]
    public void AppuntamentoScrittoAMeta_ChiedeQuelloCheManca(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        Assert.DoesNotContain("ho sentito", s.UltimaRisposta);
        Assert.Contains(atteso, s.UltimaRisposta);
    }
}

public class Notte2_scritto_NuovoAppuntamentoPoiIlGiorno
{
    [Fact]
    public void CheAppuntamentoE_RispondoPrimaColGiorno_LaDomandaNonSiPerde()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("nuovo appuntamento");
        Assert.Contains("Che appuntamento", s.UltimaRisposta);
        s.Scrive("domani");
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        s.Scrive("oculista");
        s.Scrive("alle 10");
        if (s.UltimaRisposta.Contains("giusto?")) s.Scrive("si");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo.Contains("oculista") && a.Inizio == new DateTime(2026, 12, 16, 10, 0, 0));
    }
}
