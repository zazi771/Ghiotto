using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

static class Notte2Casa
{
    /// <summary>Casa con tre impegni: dentista domani alle 12, farmacia domani alle 16, pranzo fra tre giorni.</summary>
    public static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Arch.Salva(new Appuntamento { Titolo = "pranzo con Luigi", Inizio = s.Adesso.Date.AddDays(3).AddHours(13) });
        return (s, pc);
    }
}

// Una parola scritta ("password", "sms", "messaggio") non accende i messaggi e non apre le impostazioni
public class Notte2_scritto_ParolaAccendeWhatsApp
{
    [Theory]
    [InlineData("password")] [InlineData("sms")] [InlineData("messaggio")] [InlineData("messaggi")] [InlineData("whatsapp")]
    public void UnaParolaScritta_NonAccendeIMessaggi_ENonApreLeImpostazioni(string parola)
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive(parola);
        Assert.False(s.Imp.WhatsAppAttivo, s.ToString());
        Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.ApriImpostazioni);
        Assert.DoesNotContain("mi serve il tuo numero", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("attiva whatsapp")]
    [InlineData("accendi i messaggi")]
    public void ColVerbo_LiAccendeAncora(string frase)
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive(frase);
        Assert.True(s.Imp.WhatsAppAttivo, s.ToString());
    }
}

// Scrivere il nome intero di un appuntamento che c'e' dice quando e', non segna una nota
public class Notte2_scritto_TitoloScrittoDiventaNota
{
    [Fact]
    public void ScrivereIlNomeDiUnAppuntamentoCheCE_NonSegnaUnaNotaFalsa()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        int note = s.Arch.Tutti().Count;
        s.Scrive("visita al dentista");
        Assert.DoesNotContain("me lo segno", s.UltimaRisposta);
        Assert.Contains("mezzogiorno", s.UltimaRisposta);            // come fa scrivendo solo "dentista"
        Assert.Equal(note, s.Arch.Tutti().Count);
    }
}

// "dimentica" non e' "domenica"; "sabato e domenica" non e' un appuntamento che si chiama "e domenica"
public class Notte2_scritto_DimenticaESabatoEDomenica
{
    [Theory]
    [InlineData("dimentica le chiavi")]
    [InlineData("sabato e domenica")]
    public void NonChiedeLOraDiUnAppuntamentoCheNessunoHaChiesto(string frase)
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        int prima = s.Arch.Tutti().Count;
        s.Scrive(frase);
        Assert.DoesNotContain("A che ora è", s.UltimaRisposta);
        s.Scrive("alle 10");
        Assert.Equal(prima, s.Arch.Tutti().Count);
    }

    [Fact]
    public void DimenticaTutto_NonParlaDiDomenica()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive("dimentica tutto");
        Assert.DoesNotContain("domenica", s.UltimaRisposta);
    }

    [Fact]
    public void SabatoEDomenica_DiceGliImpegniDelFineSettimana()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 19, 11, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "messa", Inizio = new DateTime(2026, 12, 20, 10, 0, 0) });
        s.Scrive("sabato e domenica");
        Assert.Contains("barbiere", s.UltimaRisposta);
        Assert.Contains("messa", s.UltimaRisposta);
    }
}

// Dopo l'elenco degli impegni "il secondo alle 17" non e' un appuntamento nuovo che si chiama "il secondo"
public class Notte2_scritto_IlSecondoAlle17
{
    [Fact]
    public void DopoLElencoDiDomani_IlSecondoAlle17_NonCreaUnAppuntamentoCheSiChiamaIlSecondo()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive("che impegni ho domani");
        s.Scrive("il secondo alle 17");
        Assert.DoesNotContain(s.Arch.Tutti(), a => a.Titolo.Contains("secondo"));
        Assert.Equal(3, s.Arch.Tutti().Count);
    }

    [Fact]
    public void DopoLElencoDiDomani_IlSecondoAlle17_ProponeDiSpostareLaFarmacia()
    {
        var (s, _) = Notte2Casa.Casa(); using var __ = s;
        s.Scrive("che impegni ho domani");
        s.Scrive("il secondo alle 17");
        Assert.Contains("farmacia", s.UltimaRisposta);
        if (s.UltimaRisposta.TrimEnd().EndsWith("?") && !s.UltimaRisposta.Contains("Ti serve altro")) s.Scrive("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "farmacia" && a.Inizio == new DateTime(2026, 12, 16, 17, 0, 0));
    }
}

// "la settimana prossima" detta nella prima frase vale per il giorno detto dopo
public class Notte2_calendario_SettimanaProssimaNellaPrimaFrase
{
    [Theory]
    [InlineData("la settimana prossima ho il dentista", "mercoledì", "alle 10", "2026-12-23 10:00")]
    [InlineData("la settimana prossima devo andare dal notaio", "venerdì alle 9", null, "2026-12-25 09:00")]
    public void IlGiornoDettoDopoEDellaSettimanaDopo(string frase, string r1, string? r2, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        s.Dice(r1, wake: false);
        if (r2 != null) s.Dice(r2, wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        Assert.Equal(DateTime.Parse(atteso), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

// Due appuntamenti con lo stesso nome: si propone il piu' vicino e "no, quello di domani" sceglie
public class Notte2_calendario_DueConLoStessoNome
{
    [Fact]
    public void CancellaIlDentista_NoQuelloDiDomani_Si_CancellaQuelloDiDomani()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(8).AddHours(16) });
        s.Dice("Ghiotto, cancella il dentista", wake: true);
        s.Dice("no, quello di domani", wake: false);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 23, 16, 0, 0), a.Inizio);
    }

    [Fact]
    public void CancellaIlDentista_NonProponeIlPiuLontanoSenzaDireDellAltro()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(8).AddHours(16) });
        s.Dice("Ghiotto, cancella il dentista", wake: true);
        // o propone il piu' vicino, o li nomina tutti e due e chiede quale
        Assert.Contains("domani", s.UltimaRisposta);
    }
}

// "Li cancello tutti? Se vuoi cancellarne solo uno, dimmi l'ora o il nome." -> il nome o l'ora cancellano quello
public class Notte2_calendario_LiCancelloTutti_RispostaColNomeOConLOra
{
    static Simulatore Casa()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(9) });
        return s;
    }

    [Theory]
    [InlineData("la farmacia", "farmacia")]
    [InlineData("il dentista", "dentista")]
    [InlineData("alle 9", "farmacia")]
    public void DettoIlNomeOLOra_CancellaSoloQuello(string risposta, string cancellato)
    {
        using var s = Casa();
        s.Dice("Ghiotto, cancella gli appuntamenti di domani", wake: true);
        Assert.Contains("dimmi l'ora o il nome", s.UltimaRisposta);
        s.Dice(risposta, wake: false);
        Assert.Contains("Cancello", s.UltimaRisposta);
        Assert.Contains(cancellato, s.UltimaRisposta);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.NotEqual(cancellato, a.Titolo);
    }
}

// Correggere la COSA subito dopo averla segnata: cambia il titolo, tiene giorno e ora, non cancella
public class Notte2_calendario_CorreggeLaCosaDopoAverSegnato
{
    [Fact]
    public void NonEIlFisioterapistaELOculista_NonLoCancella()
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, venerdì alle 15 ho il fisioterapista", wake: true);
        s.Dice("non è il fisioterapista, è l'oculista", wake: false);
        Assert.DoesNotContain("Cancello", s.UltimaRisposta);
        if (s.UltimaRisposta.EndsWith("?") && !s.UltimaRisposta.Contains("Ti serve altro")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("oculista", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 18, 15, 0, 0), a.Inizio);
    }

    [Theory]
    [InlineData("no, il barbiere")]
    [InlineData("volevo dire il barbiere")]
    public void NoIlBarbiere_CambiaLaCosa(string correzione)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice(correzione, wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("barbiere", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), a.Inizio);
    }
}

// "domani l'altro" e "posdomani" sono dopodomani
public class Notte2_calendario_DomaniLAltro
{
    [Theory]
    [InlineData("domani l'altro alle 10 ho il dentista")]
    [InlineData("ho il dentista domani l'altro alle 10")]
    [InlineData("posdomani alle 10 ho il dentista")]
    public void EDopodomani(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0), a.Inizio);
        Assert.DoesNotContain("altro", a.Titolo);
        Assert.DoesNotContain("posdomani", a.Titolo);
    }
}

// "il primo" senza mese e' il giorno 1
public class Notte2_calendario_IlPrimoSenzaMese
{
    [Theory]
    [InlineData("il primo ho il dentista alle 9")]
    [InlineData("ho il dentista il primo alle 9")]
    [InlineData("il primo alle 9 ho il dentista")]
    public void EIlPrimoDelMeseDopo(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 1, 9, 0, 0), a.Inizio);
        Assert.DoesNotContain("primo", a.Titolo);
    }
}

// "tra un'ora e mezza", "fra un'ora e un quarto": la mezza e il quarto contano e non finiscono nel titolo
public class Notte2_calendario_TraUnOraEMezza
{
    [Theory]
    [InlineData("tra un'ora e mezza devo prendere la pastiglia", "2026-12-15 11:30", "pastiglia")]
    [InlineData("tra due ore e mezza devo uscire", "2026-12-15 12:30", "uscire")]
    [InlineData("fra un'ora e un quarto devo uscire", "2026-12-15 11:15", "uscire")]
    public void ContaAncheLaMezzaEIlQuarto(string frase, string atteso, string cosa)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(atteso), a.Inizio);
        Assert.Contains(cosa, a.Titolo);
        Assert.DoesNotContain("mezza", a.Titolo);
        Assert.DoesNotContain("quarto", a.Titolo);
    }
}

// Solo il mese nella prima frase: non finisce nel titolo e vale per il giorno detto dopo
public class Notte2_calendario_SoloIlMeseNellaPrimaFrase
{
    [Fact]
    public void AMarzo_PoiIl5_EIl5Marzo()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, a marzo ho il notaio", wake: true);
        Assert.DoesNotContain("marzo ho", s.UltimaRisposta);
        s.Dice("il 5", wake: false);
        s.Dice("alle 10", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 3, 5, 10, 0, 0), a.Inizio);
        Assert.DoesNotContain("marzo", a.Titolo);
    }

    [Fact]
    public void IlMeseProssimo_NonFinisceNelTitolo()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, il mese prossimo ho il dentista", wake: true);
        Assert.DoesNotContain("mese prossimo", s.UltimaRisposta);
        s.Dice("il 12", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        s.Dice("alle 10", wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 12, 10, 0, 0), a.Inizio);
        Assert.DoesNotContain("mese", a.Titolo);
    }
}
