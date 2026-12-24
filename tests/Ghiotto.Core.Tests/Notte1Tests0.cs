using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

// "modifica dentista" / "cambia il dentista" scritto: non deve proporre di CANCELLARE
public class Notte1_scritto_Modifica
{
    [Theory]
    [InlineData("modifica dentista")]
    [InlineData("modifica l'appuntamento del dentista")]
    [InlineData("cambia il dentista")]
    public void Modifica_NonProponeDiCancellare_ENonCancella(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Scrive(frase);
        Assert.DoesNotContain("Cancello", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Equal(2, s.Arch.Tutti().Count(a => !a.Cancellato));
    }
}

// Tasto filtro acceso: dopo un elenco trovato il testo scritto dopo resta una ricerca nel filtro
public class Notte1_scritto_FiltroDopoElenco
{
    [Theory]
    [InlineData("xyzqwk")]
    [InlineData("leggi")]
    [InlineData("natale")]
    public void FiltroFotoAcceso_DopoUnElencoTrovato_LaRicercaDopoRestaTraLeFoto(string seconda)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.FiltroCerca = "foto";
        s.Conv.FiltroCambiato().Wait(); s.Conv.Finito().Wait();
        s.Scrive("natale");
        Assert.Contains("Ho trovato 3 cose", s.UltimaRisposta);         // l'elenco, senza domanda
        Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
        s.Scrive(seconda);
        Assert.Equal("foto", pc.Filtri[^1]);
        if (seconda != "natale") Assert.StartsWith("Non ho trovato niente tra le foto.", s.UltimaRisposta);
    }
}

// "stasera" / "domani mattina" restano validi quando Ghiotto chiede "A che ora?"
public class Notte1_calendario_SeraPersaNellaDomandaOra
{
    [Theory]
    [InlineData("segna la pizza stasera", "alle 9", "2026-12-15 21:00")]
    [InlineData("segna la pizza domani sera", "alle 9", "2026-12-16 21:00")]
    [InlineData("segna la pizza sabato sera", "alle 8 e mezza", "2026-12-19 20:30")]
    [InlineData("segna il prelievo domani mattina", "alle 7", "2026-12-16 07:00")]
    [InlineData("ricordami la pastiglia stasera", "alle 10", "2026-12-15 22:00")]
    public void LaParteDelGiornoRestaValida(string frase, string ora, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice(ora, wake: false).Conferma();
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(atteso), a.Inizio);
    }

    [Fact]
    public void StaseraRispostaAllaDomandaQuando_PoiOra()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista", wake: true);
        s.Dice("stasera", wake: false);
        s.Dice("alle 8", wake: false).Conferma();
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 15, 20, 0, 0), a.Inizio);   // oggi: le 8 del mattino sono gia' passate
    }
}

// Conferma "si' domani alle dieci" a "...: giusto?": e' un si', non un appuntamento chiamato "si"
public class Notte1_calendario_SiConOraAllaConferma
{
    [Theory]
    [InlineData("sì domani alle dieci")]
    [InlineData("sì alle dieci")]
    public void ConfermaRipetendoLOra_SalvaIlDentista(string conferma)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna un appuntamento domani alle 10", wake: true);
        s.Dice("il dentista", wake: false);
        Assert.Contains("giusto?", s.UltimaRisposta);
        s.Dice(conferma, wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("dentista", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), a.Inizio);
    }
}

// Risposta "giovedi' prossimo" a "Quando devi andare dal dentista?"
public class Notte1_calendario_RispostaQuandoConProssimo
{
    [Theory]
    [InlineData("giovedì prossimo", "2026-12-17 15:00")]
    [InlineData("lunedì prossimo", "2026-12-21 15:00")]
    [InlineData("martedì prossimo", "2026-12-22 15:00")]
    public void GiornoProssimo_ContinuaAChiedereLOra(string giorno, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista", wake: true);
        Assert.Contains("Quando", s.UltimaRisposta);
        s.Dice(giorno, wake: false);
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice("alle 15", wake: false).Conferma();
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(atteso), a.Inizio);
    }
}

// Correzione "no il 20" / "no venerdi'" a una domanda del gatto
public class Notte1_calendario_NoConDataNuova
{
    [Theory]
    [InlineData("no il 20")]
    [InlineData("no volevo dire il 20")]
    public void GiornoPassato_NoIl20(string correzione)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista il 10 alle 9", wake: true);
        Assert.Contains("giusto?", s.UltimaRisposta);
        s.Dice(correzione, wake: false);
        Assert.DoesNotContain("Vuoi sapere gli impegni", s.UltimaRisposta);
        Assert.DoesNotContain("il no", s.UltimaRisposta);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 20, 9, 0, 0), a.Inizio);
        Assert.Contains("dentista", a.Titolo);
    }

    [Fact]
    public void GiornoPassato_NoIl10Febbraio()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista il 10 alle 9", wake: true);
        s.Dice("no il 10 febbraio", wake: false);
        Assert.DoesNotContain("il no", s.UltimaRisposta);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 2, 10, 9, 0, 0), a.Inizio);
    }

    [Fact]
    public void Sposta_NoVenerdi()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, sposta il dentista a giovedì", wake: true);
        Assert.Contains("Sposto", s.UltimaRisposta);
        s.Dice("no venerdì", wake: false);
        Assert.DoesNotContain("Vuoi sapere gli impegni", s.UltimaRisposta);
        if (s.UltimaRisposta.Contains("?")) s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void DomandaOra_NoDopodomani_NonDiventaElencoImpegni()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista domani", wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice("no dopodomani", wake: false);
        Assert.DoesNotContain("Vuoi sapere gli impegni", s.UltimaRisposta);
    }
}

// "l'ultimo dell'anno" = il 31 dicembre
public class Notte1_calendario_UltimoDellAnno
{
    [Theory]
    [InlineData("segna l'ultimo dell'anno alle 21 il cenone")]
    [InlineData("segna il cenone l'ultimo dell'anno alle 21")]
    public void Nuovo_Il31Dicembre(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 31, 21, 0, 0), a.Inizio);
        Assert.DoesNotContain("anno", a.Titolo);
    }

    [Fact]
    public void Elenco_UltimoDellAnno()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "cenone", Inizio = new DateTime(2026, 12, 31, 21, 0, 0) });
        s.Dice("Ghiotto, che impegni ho l'ultimo dell'anno", wake: true);
        Assert.Contains("cenone", s.UltimaRisposta);
    }

    [Fact]
    public void RispostaAllaDomandaQuando()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista", wake: true);
        s.Dice("l'ultimo dell'anno", wake: false);
        s.Dice("alle 9", wake: false).Conferma();
        Assert.Equal(new DateTime(2026, 12, 31, 9, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

// "la settimana prossima martedi' alle 11": il martedi' della settimana dopo
public class Notte1_calendario_SettimanaProssimaPrimaDelGiorno
{
    [Theory]
    [InlineData("la settimana prossima martedì alle 11 ho il commercialista", "2026-12-22 11:00")]
    [InlineData("la prossima settimana giovedì alle 10 controllo", "2026-12-24 10:00")]
    public void GiornoDellaSettimanaDopo(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        Assert.Equal(DateTime.Parse(atteso), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

// "il 20 del mese prossimo": il 20 del mese dopo
public class Notte1_calendario_GiornoDelMeseProssimo
{
    [Fact]
    public void Il20DelMeseProssimo()
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, il 20 del mese prossimo alle 10 controllo", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 20, 10, 0, 0), a.Inizio);
        Assert.DoesNotContain("mese", a.Titolo);
    }
}

// "cancella/sposta l'appuntamento di venerdi'": l'appuntamento indicato solo col giorno
public class Notte1_calendario_AppuntamentoIndicatoColGiorno
{
    static Simulatore Casa()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 18, 9, 0, 0) });
        return s;
    }

    [Fact]
    public void CancellaLAppuntamentoDiVenerdi_UnoSolo()
    {
        using var s = Casa();
        s.Dice("Ghiotto, cancella l'appuntamento di venerdì", wake: true);
        Assert.Contains("barbiere", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.DoesNotContain(s.Arch.Tutti(), a => a.Titolo == "barbiere");
        Assert.Equal(2, s.Arch.Tutti().Count);
    }

    [Fact]
    public void CancellaLAppuntamentoDiDomani_Due_ChiedeQuale()
    {
        using var s = Casa();
        s.Dice("Ghiotto, cancella l'appuntamento di domani", wake: true);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("farmacia", s.UltimaRisposta);
    }

    [Fact]
    public void SpostaLAppuntamentoDiVenerdiASabato()
    {
        using var s = Casa();
        s.Dice("Ghiotto, sposta l'appuntamento di venerdì a sabato", wake: true);
        Assert.Contains("barbiere", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 19, 9, 0, 0), s.Arch.Tutti().Single(a => a.Titolo == "barbiere").Inizio);
    }
}

// Spostare con "da ... a ...": la destinazione e' la seconda data/ora
public class Notte1_calendario_SpostaDaA
{
    [Theory]
    [InlineData("cambia il dentista da domani a venerdì", "2026-12-18 12:00")]
    [InlineData("sposta il dentista dalle 12 alle 14", "2026-12-16 14:00")]
    [InlineData("sposta il dentista di domani a dopodomani stessa ora", "2026-12-17 12:00")]
    public void VaAllaDestinazione(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, " + frase, wake: true);
        s.Dice("sì", wake: false);
        Assert.Equal(DateTime.Parse(atteso), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

// Note sul passato: la data va letta all'indietro
public class Notte1_calendario_NotePassatoData
{
    [Theory]
    [InlineData("ricordati che il 3 dicembre ho fatto il vaccino", "2026-12-03")]
    [InlineData("ricordati che lunedì scorso ho portato la macchina dal meccanico", "2026-12-14")]
    [InlineData("segna che sabato scorso ho prenotato il ristorante", "2026-12-12")]
    [InlineData("ricordati che due giorni fa ho cambiato le gomme", "2026-12-13")]
    public void LaDataEPassata(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        var n = Assert.Single(s.Arch.Note());
        Assert.Equal(DateTime.Parse(atteso), n.Data.Date);
        Assert.DoesNotContain("giorni fa", n.Testo);
    }

    // deciso dall'utente: un giorno della settimana senza "scorso" e' sempre il PROSSIMO, anche raccontando una cosa fatta
    [Theory]
    [InlineData("segna che sabato ho prenotato il ristorante", "2026-12-19")]
    [InlineData("ricordati che lunedì ho portato la macchina dal meccanico", "2026-12-21")]
    public void IlGiornoSenzaScorso_NonEMaiQuelloPassato(string frase, string prossimo)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain(s.Arch.Note(), n => n.Data.Date < new DateTime(2026, 12, 15));
        Assert.All(s.Arch.Tutti(), a => Assert.Equal(DateTime.Parse(prossimo), a.Inizio.Date));
    }

    [Fact]
    public void ANovembre_NonEOggi()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, ricordati che a novembre ho rinnovato la patente", wake: true);
        Assert.DoesNotContain("oggi hai a novembre", s.UltimaRisposta);
    }
}

// Controlli in piu' sulle stesse correzioni (i casi vicini che non devono rompersi)
public class Notte1_controlli_Vicini
{
    [Fact]
    public void SiConOraDiversa_AllaConferma_ECorrezione_NonConferma()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna un appuntamento domani alle 10", wake: true);
        s.Dice("il dentista", wake: false);
        s.Dice("sì alle undici", wake: false);
        Assert.Empty(s.Arch.Tutti());                       // l'ora e' un'altra: prima si richiede
        Assert.Contains("alle 11", s.UltimaRisposta);
        Assert.Contains("giusto?", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 11, 0, 0), a.Inizio);
        Assert.Contains("dentista", a.Titolo);
    }

    [Fact]
    public void OraDiOggiGiaPassata_NonSiSegna_SiRichiede()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista oggi", wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice("alle 9", wake: false);                      // sono le 10: le 9 di oggi sono passate
        Assert.Empty(s.Arch.Tutti());
        Assert.Contains("già passata", s.UltimaRisposta);
        s.Dice("alle 9 di sera", wake: false).Conferma();
        Assert.Equal(new DateTime(2026, 12, 15, 21, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Theory]
    [InlineData("sposta il dentista a venerdì alle 11", "2026-12-18 11:00")]          // "a venerdi'" non e' l'origine
    [InlineData("sposta il dentista di domani alle 12 a venerdì alle 3", "2026-12-18 15:00", "di pomeriggio")]
    [InlineData("sposta il dentista di un'ora", "2026-12-16 13:00")]
    public void Sposta_LeFormeDiPrima_FunzionanoAncora(string frase, string atteso, string? parte = null)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, " + frase, wake: true);
        // "alle 3" senza dire se di mattina o di sera: prima lo chiede
        if (parte != null) { Assert.Equal("Di mattina o di sera?", s.UltimaRisposta); s.Dice(parte, wake: false); }
        Assert.Contains("Sposto", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.Equal(DateTime.Parse(atteso), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void SpostaDoveStaGia_NonDiceFatto_ChiedeAQuando()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Dice("Ghiotto, sposta il dentista a domani", wake: true);
        Assert.DoesNotContain("Sposto", s.UltimaRisposta);
        Assert.Contains("A quando sposto", s.UltimaRisposta);
        s.Dice("venerdì", wake: false);
        s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void CancellaLAppuntamentoDiDomani_Due_PoiDiceQuale()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Dice("Ghiotto, cancella l'appuntamento di domani", wake: true);
        s.Dice("quello delle 16", wake: false);
        Assert.Contains("farmacia", s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count);              // prima chiede
        s.Dice("sì", wake: false);
        Assert.Equal("visita al dentista", Assert.Single(s.Arch.Tutti()).Titolo);
    }

    [Fact]
    public void FiltroAcceso_LaSecondaDopoLElenco_ApreAncoraDallElenco()
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.FiltroCerca = "foto";
        s.Conv.FiltroCambiato().Wait(); s.Conv.Finito().Wait();
        s.Scrive("natale");
        Assert.Contains("Ho trovato 3 cose", s.UltimaRisposta);         // l'elenco, senza domanda
        Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
        int ricerche = pc.Filtri.Count;
        s.Scrive("la seconda");
        Assert.Equal(ricerche, pc.Filtri.Count);            // e' una risposta all'elenco, non un'altra ricerca
        Assert.StartsWith("Ecco qua.", s.UltimaRisposta);
    }

    [Fact]
    public void NotaConSoloIlMese_RipeteIlMese()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, ricordati che a novembre ho rinnovato la patente", wake: true);
        Assert.Contains("a novembre hai rinnovato la patente", s.UltimaRisposta);
        var n = Assert.Single(s.Arch.Note());
        Assert.Equal(new DateTime(2026, 11, 1), n.Data.Date);
        Assert.DoesNotContain("novembre", n.Testo);
    }

    [Fact]
    public void ModificaSenzaClassificatore_ESpostamento()
    {
        var c = Interprete.Capisci("modifica l'appuntamento del dentista", new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.Equal(Tipo.SpostaAppuntamento, c.Tipo);
    }

    [Theory]
    [InlineData("il 20 del mese prossimo", "2027-01-20")]
    [InlineData("il mese prossimo il 5", "2027-01-05")]
    [InlineData("la settimana prossima di venerdì", "2026-12-25")]
    [InlineData("lunedì scorso", "2026-12-14")]
    [InlineData("tre giorni fa", "2026-12-12")]
    public void DataOra_FormeNuove(string frase, string atteso)
    {
        var t = DataOra.Trova(frase, new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.NotNull(t);
        Assert.True(t!.HaData);
        Assert.Equal(DateTime.Parse(atteso), t.Quando.Date);
        Assert.Null(t.GiornoPassato);
    }
}

// Altri casi vicini provati a mano durante le correzioni
public class Notte1_controlli_Altri
{
    static Simulatore Casa()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 18, 9, 0, 0) });
        return s;
    }

    [Fact]
    public void SpostaLAppuntamentoDiDomani_Due_ChiedeQuale_PoiSposta()
    {
        using var s = Casa();
        s.Dice("Ghiotto, sposta l'appuntamento di domani a sabato", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("farmacia", s.UltimaRisposta);
        Assert.Contains("Quale sposto?", s.UltimaRisposta);
        s.Dice("quello delle 16", wake: false);
        Assert.Contains("Sposto la farmacia", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.Equal(new DateTime(2026, 12, 19, 16, 0, 0), s.Arch.Tutti().Single(a => a.Titolo == "farmacia").Inizio);
        Assert.Equal(new DateTime(2026, 12, 16, 12, 0, 0), s.Arch.Tutti().Single(a => a.Titolo == "visita al dentista").Inizio);
    }

    [Fact]
    public void CancellaLAppuntamentoDiDomani_Due_No_NonCancellaNiente()
    {
        using var s = Casa();
        s.Dice("Ghiotto, cancella l'appuntamento di domani", wake: true);
        s.Dice("no", wake: false);
        Assert.Equal(3, s.Arch.Tutti().Count);
    }

    [Fact]
    public void CancellaLAppuntamentoDiUnGiornoVuoto_LoDice()
    {
        using var s = Casa();
        s.Dice("Ghiotto, cancella l'appuntamento di giovedì", wake: true);
        Assert.Contains("non hai impegni da cancellare", s.UltimaRisposta);
        Assert.Equal(3, s.Arch.Tutti().Count);
    }

    [Fact]
    public void RispostaQuando_LaSettimanaProssima_ChiedeIlGiorno()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista", wake: true);
        s.Dice("la settimana prossima", wake: false);
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        Assert.Contains("Che giorno", s.UltimaRisposta);
        s.Dice("martedì", wake: false);
        s.Dice("alle 15", wake: false).Conferma();
        Assert.Equal(new DateTime(2026, 12, 22, 15, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void GiornoPassato_SiRipetendoLaData_EUnSi()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, segna il dentista il 10 alle 9", wake: true);
        s.Dice("sì il 10 gennaio", wake: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 10, 9, 0, 0), a.Inizio);
        Assert.Contains("dentista", a.Titolo);
    }

    [Fact]
    public void ModificaScritto_PoiIlGiorno_Sposta()
    {
        using var s = Casa();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("modifica dentista");
        Assert.Contains("A quando sposto", s.UltimaRisposta);
        s.Scrive("venerdì");
        s.Scrive("si");
        Assert.Equal(new DateTime(2026, 12, 18, 12, 0, 0), s.Arch.Tutti().Single(a => a.Titolo == "visita al dentista").Inizio);
        Assert.Equal(3, s.Arch.Tutti().Count);
    }

    [Fact]
    public void VisitaConGiornoEOra_RestaUnAppuntamento_NonUnaNota()
    {
        var c = Interprete.Capisci("visita dal cardiologo venerdì alle 10", new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.Equal(Tipo.NuovoAppuntamento, c.Tipo);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), c.Data!.Quando);
    }
}
