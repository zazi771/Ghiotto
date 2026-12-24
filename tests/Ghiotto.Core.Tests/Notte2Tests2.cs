using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

public class Notte2_scritto_AnnoDopoRicercaMail
{
    [Fact]
    public void RestringereConLAnnoDaSolo_EUnaData_NonUnaParola()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("paypal");
        Assert.Contains("data indicativa", s.UltimaRisposta);
        s.Scrive("2025");                                   // "nel 2025" e "del 2025" funzionano
        Assert.DoesNotContain("Con anche", s.UltimaRisposta);
        Assert.Contains("20 novembre 2025", s.UltimaRisposta);
    }
}

public class Notte2_scritto_AprileTutte
{
    [Theory]
    [InlineData("aprile tutte")] [InlineData("aprile")]
    public void DopoUnElencoDiFile_Aprile_NonEIlMeseDiAprile(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        var pc = (ComputerFinto)s.Cervello.Computer!;
        s.Scrive("natale");
        Assert.Contains("Ho trovato 3 cose", s.UltimaRisposta);         // l'elenco e' li' accanto (senza domanda)
        s.Scrive(frase);
        Assert.DoesNotContain("aprile", s.UltimaRisposta.ToLowerInvariant());
        Assert.DoesNotContain("impegni", s.UltimaRisposta);
        Assert.DoesNotContain("appuntament", s.UltimaRisposta);
        // "aprile" = "aprile" (le foto): con tre davanti chiede quale; "aprile tutte" lo dice gia': una alla volta, la prima
        if (frase == "aprile") { Assert.Equal("Quale? Dimmi il numero.", s.UltimaRisposta); Assert.Empty(pc.Aperti); }
        else { Assert.StartsWith("Ne apro una alla volta: ecco la prima.", s.UltimaRisposta); Assert.Single(pc.Aperti); }
        Assert.Single(pc.Chiesti);                                       // e non e' un'altra ricerca
    }

    [Fact]
    public void SenzaUnElencoAperto_AprileRestaIlMese()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Dice("Ghiotto, aprile", wake: true);
        Assert.Contains("aprile", s.UltimaRisposta.ToLowerInvariant());
    }
}

public class Notte2_scritto_ParolaEsattaConVerbi
{
    [Theory]
    [InlineData("dov'e la bolletta")] [InlineData("leggi la bolletta")] [InlineData("ho perso la bolletta")]
    [InlineData("mi serve la bolletta")] [InlineData("stampa la bolletta")] [InlineData("dove ho messo la bolletta")]
    public void LaBollettaCEProprio_NonDiceSoloRisultatiSimili(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        Assert.Contains("Bolletta Enel", s.UltimaRisposta);
        Assert.DoesNotContain("Non ho trovato la parola esatta", s.UltimaRisposta);
    }
}

public class Notte2_calendario_GiornoPassato_SiAGennaio
{
    [Theory]
    [InlineData("sì a gennaio")]
    [InlineData("a gennaio")]
    public void LaConfermaColMese_EUnSi(string conferma)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, il 14 ho il notaio alle 11", wake: true);
        Assert.Contains("immagino tu ti riferisca al 14 gennaio: giovedì 14 gennaio 2027 alle 11 devi andare dal notaio, giusto?", s.UltimaRisposta);
        s.Dice(conferma, wake: false);
        Assert.DoesNotContain("Non sono sicuro", s.UltimaRisposta);
        Assert.Equal(new DateTime(2027, 1, 14, 11, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

public class Notte2_calendario_NoDiMattinaDiSera
{
    [Fact]
    public void AllaDomandaGiusto_NoDiMattina_NonDiventaIlTitolo()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna un appuntamento", wake: true);
        s.Dice("il dentista", wake: false);
        s.Dice("giovedì", wake: false);
        s.Dice("alle 5 e mezza", wake: false);
        // prima chiede se di mattina o di sera: il papà dice "di sera", poi ci ripensa alla domanda "giusto?"
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera", wake: false);
        Assert.Contains("17 e mezza", s.UltimaRisposta);
        s.Dice("no, di mattina", wake: false);
        Assert.DoesNotContain("hai la mattina", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("dentista", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 17, 5, 30, 0), a.Inizio);
    }

    [Theory]
    [InlineData("no di sera")]
    [InlineData("no, di sera")]
    public void DopoAverSegnatoAlle8_NoDiSera_DiventaLe20(string correzione)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 18, 18, 0, 0));
        s.Segna("Ghiotto, domani ho la visita alle 8", wake: true);
        Assert.Contains("Domani alle 8", s.UltimaRisposta);
        s.Dice(correzione, wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 19, 20, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

public class Notte2_calendario_CorreggeConNonXMaY
{
    [Theory]
    [InlineData("non domani, giovedì", "2026-12-17 10:00")]
    [InlineData("non alle 10, alle 11", "2026-12-16 11:00")]
    [InlineData("non domani ma giovedì", "2026-12-17 10:00")]
    public void DopoAverSegnato_LaCorrezioneVale(string correzione, string atteso)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice(correzione, wake: false);
        if (s.UltimaRisposta.EndsWith("?") && !s.UltimaRisposta.Contains("Ti serve altro")) s.Dice("sì", wake: false);
        Assert.Equal(DateTime.Parse(atteso), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

public class Notte2_calendario_CambiaIlPreavvisoInOre
{
    [Theory]
    [InlineData("cambia il preavviso a due ore", 120)]
    [InlineData("cambia il preavviso a 2 ore", 120)]
    [InlineData("cambia il preavviso a un'ora", 60)]
    public void CambiaIlPredefinito(string frase, int minuti)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
        Assert.Equal(minuti, s.Imp.PreavvisoMin);
    }
}

public class Notte2_calendario_PreavvisoDiUnAppuntamentoNominato
{
    [Theory]
    [InlineData("ricordami il dentista due ore prima")]
    [InlineData("ricordamelo due ore prima il dentista")]
    public void CambiaSoloQuello_NonIlPredefinito(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Equal(30, s.Imp.PreavvisoMin);
        Assert.Equal(120, Assert.Single(s.Arch.Tutti()).PreavvisoMin);
    }
}

public class Notte2_calendario_SpostaAlNumero
{
    [Fact]
    public void SpostaIlDentistaAl20()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Dice("Ghiotto, sposta il dentista al 20", wake: true);
        Assert.Contains("20 dicembre", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 20, 16, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

public class Notte2_calendario_NotaPassato_ScambiataPerAppuntamento
{
    [Theory]
    [InlineData("oggi ho telefonato a Maria", "2026-12-15")]
    [InlineData("due settimane fa ho visto il dottore", "2026-12-01")]
    public void EUnaCosaGiaFatta_SiSegnaComeNota(string frase, string giorno)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("A che ora", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(giorno), Assert.Single(s.Arch.Note()).Data.Date);
    }
}

public class Notte2_calendario_NotaPassato_SettimanaScorsaMeseScorso
{
    [Theory]
    [InlineData("la settimana scorsa ho cambiato le gomme", "settimana scorsa", "2026-12-07", "2026-12-13")]
    [InlineData("la settimana scorsa sono andato dal dottore", "settimana scorsa", "2026-12-07", "2026-12-13")]
    [InlineData("il mese scorso ho fatto la revisione", "mese scorso", "2026-11-01", "2026-11-30")]
    public void NonEOggi_ENonRestaNelTesto(string frase, string parole, string da, string a)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("oggi hai", s.UltimaRisposta);
        var n = Assert.Single(s.Arch.Note());
        Assert.DoesNotContain(parole, n.Testo);
        Assert.InRange(n.Data.Date, DateTime.Parse(da), DateTime.Parse(a));
    }
}

public class Notte2_calendario_DalleAlle
{
    [Theory]
    [InlineData("domani dalle 10 alle 12 ho la riunione", 10, null)]
    [InlineData("domani ho la riunione dalle 10 alle 12", 10, null)]
    [InlineData("dalle 3 alle 5 ho la riunione domani", 15, "di pomeriggio")]
    public void LOraDiFineNonFinisceNelTitolo(string frase, int ora, string? parte)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        // "dalle 3 alle 5" senza dire se di mattina o di sera: prima lo chiede; poi ripete tutto e aspetta il sì
        if (parte != null) { Assert.Equal("Di mattina o di sera?", s.UltimaRisposta); s.Dice(parte, wake: false); }
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.DoesNotContain("devi andare alle", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, ora, 0, 0), a.Inizio);
        Assert.Contains("riunione", a.Titolo);
        Assert.DoesNotMatch(@"\d|alle", a.Titolo);
        Assert.DoesNotContain("devi andare alle", s.UltimaRisposta);
    }
}

public class Notte2_calendario_DalleAlle_Confini
{
    [Fact]
    public void LaFineSiSegna()
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, domani dalle 3 alle 5 ho la riunione", wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 15, 0, 0), a.Inizio);
        Assert.Equal(new DateTime(2026, 12, 16, 17, 0, 0), a.Fine);
    }

    [Fact]
    public void DalleNonSeguitoDaUnOra_RestaComEra()
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, domani passo dalle poste alle 10", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), a.Inizio);
        Assert.Contains("poste", a.Titolo);
        Assert.Null(a.Fine);
    }
}
