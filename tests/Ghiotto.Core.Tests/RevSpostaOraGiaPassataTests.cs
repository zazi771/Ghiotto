using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, RD-1: cambiare l'ORA di un impegno che si ripete quando l'ora nuova, nel giorno della prossima volta, e' gia'
/// passata ("sposta la pastiglia alle 8" detto alle tre del pomeriggio, con la pastiglia alle 20). Si parla della prima volta
/// in cui l'ora nuova deve ancora venire (domani), non "Mi sembra una data già passata"; e "tutte le volte ... a cominciare
/// da domani" non toglie mai la volta di oggi, che non e' ancora passata.
/// </summary>
public class RevSpostaOraGiaPassataTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();

    const string Domanda8 = "Sposto la pastiglia a domani alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?";
    const string Conferma8 = "Sposto la pastiglia tutte le volte, ogni giorno alle 8 a cominciare da domani?";
    const string Fatto8 = "Fatto! Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani. Ti serve altro?";
    const string GiaPassata = "Mi sembra una data già passata. A quando sposto la pastiglia?";

    /// <summary>Martedi' 15 dicembre a una certa ora, con la pastiglia di ogni giorno (dal primo dicembre) a quell'ora.</summary>
    static Simulatore Casa(int adesso = 15, int pastigliaAlle = 20)
    {
        var s = new Simulatore(new DateTime(2026, 12, 15, adesso, 0, 0));
        s.Serie("la pastiglia", Rip.OgniGiorno, new DateTime(2026, 12, 1, pastigliaAlle, 0, 0));
        return s;
    }

    /// <summary>Da oggi: quella di oggi all'ora vecchia, poi tutte all'ora nuova; quelle dei giorni scorsi come erano.</summary>
    static void OggiRestaPoiTutteAlle(Simulatore s, int vecchia, int nuova)
    {
        var volte = s.Volte("la pastiglia", 10);
        Assert.True(volte.Count == 10, s.ToString());
        Assert.Equal(Rip.Il(15, 12, vecchia), volte[0]);
        Assert.All(volte.Skip(1), v => Assert.Equal(nuova, v.Hour));
        Assert.Equal(Enumerable.Range(16, 9).ToList(), volte.Skip(1).Select(v => v.Day).ToList());
        var ieri = s.Arch.Tra(new DateTime(2026, 12, 1), new DateTime(2026, 12, 15)).Select(a => a.Inizio).ToList();
        Assert.Equal(Enumerable.Range(1, 14).Select(g => Rip.Il(g, 12, vecchia)).ToList(), ieri);
        Assert.Equal("la pastiglia: FREQ=DAILY", s.Regole());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void SoloLOra_GiaPassataOggi_SiParlaDiDomani_ETutteLeVolteLasciaQuellaDiOggi(string modo)
    {
        using var s = Casa();
        s.Battuta(modo, "sposta la pastiglia alle 8", prima: true);
        Assert.True(s.UltimaRisposta == Domanda8, s.ToString());
        s.Battuta(modo, "tutte le volte");
        Assert.True(s.UltimaRisposta == Conferma8, s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == Fatto8, s.ToString());
        OggiRestaPoiTutteAlle(s, 20, 8);
        // la pastiglia di stasera bussa ancora
        var stasera = Assert.Single(s.Arch.DelGiorno(new DateOnly(2026, 12, 15)));
        Assert.False(stasera.Avvisato);
        s.Voce("che impegni ho oggi");
        Assert.Equal("Oggi hai un impegno: alle 20 la pastiglia. Ti serve altro?", s.UltimaRisposta);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void SoloLOra_GiaPassataOggi_SoloQuesto_SiSpostaQuellaDiDomani(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "sposta la pastiglia alle 8", "solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Domani alle 8 devi prendere la pastiglia. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(15, 12, 20), Rip.Il(16, 12, 8), Rip.Il(17, 12, 20), Rip.Il(18, 12, 20) }, s.Volte("la pastiglia", 4));
    }

    /// <summary>Le stesse parole dette in altri modi: la volta di oggi resta sempre.</summary>
    [Theory]
    [InlineData("sposta la pastiglia alle 8")]
    [InlineData("sposta la pastiglia alle otto")]
    [InlineData("sposta la pastiglia alle 8 di mattina")]
    [InlineData("anticipa la pastiglia alle 8")]
    [InlineData("cambia l'ora della pastiglia alle 8")]
    [InlineData("la pastiglia spostala alle 8")]
    [InlineData("sposta la pastiglia a domani alle 8")]
    [InlineData("sposta la pastiglia a domani mattina alle 8")]
    public void DettoInAltriModi_TutteLeVolte_QuellaDiOggiResta(string frase)
    {
        using var s = Casa();
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == Domanda8, s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == Conferma8, s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == Fatto8, s.ToString());
        OggiRestaPoiTutteAlle(s, 20, 8);
    }

    /// <summary>"Da domani" nella frase, o il giorno detto alla domanda "A quando?": la domanda nomina la volta di oggi, ma
    /// "tutte le volte ... a cominciare da domani" cambia da domani e quella di oggi resta alle 20.</summary>
    [Theory]
    [InlineData("sposta la pastiglia alle 8 da domani", null)]
    [InlineData("sposta la pastiglia", "domani alle 8")]
    [InlineData("sposta la pastiglia", "da domani alle 8")]
    public void DaDomani_TutteLeVolte_QuellaDiOggiResta(string frase, string? poi)
    {
        using var s = Casa();
        s.Voce(frase);
        if (poi != null)
        {
            Assert.True(s.UltimaRisposta == "A quando sposto la pastiglia?", s.ToString());
            s.Risponde(poi);
        }
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia di oggi a domani alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == Conferma8, s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == Fatto8, s.ToString());
        OggiRestaPoiTutteAlle(s, 20, 8);
    }

    /// <summary>"Solo questo" resta alla lettera: la domanda diceva "la pastiglia di oggi a domani alle 8".</summary>
    [Fact]
    public void DaDomani_SoloQuesto_SiSpostaQuellaDiOggiComeDetto()
    {
        using var s = Casa();
        s.Voce("sposta la pastiglia alle 8 da domani");
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Domani alle 8 devi prendere la pastiglia. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(16, 12, 8), Rip.Il(16, 12, 20), Rip.Il(17, 12, 20) }, s.Volte("la pastiglia", 3));
    }

    /// <summary>Con "tutte le volte" gia' nel comando non si finiva piu' da nessuna parte ("Mi sembra una data già passata").</summary>
    [Theory]
    [InlineData("sposta la pastiglia alle 9 tutte le volte")]
    [InlineData("sposta tutte le volte la pastiglia alle 9")]
    [InlineData("sposta sempre la pastiglia alle 9")]
    public void PortataNelComando_OraGiaPassataOggi_DaDomani(string frase)
    {
        using var s = Casa(adesso: 10, pastigliaAlle: 11);
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 9 a cominciare da domani?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto! Ogni giorno alle 9 devi prendere la pastiglia, a cominciare da domani. Ti serve altro?", s.ToString());
        OggiRestaPoiTutteAlle(s, 11, 9);
    }

    /// <summary>La volta di oggi e' passata da un'ora (e' ancora "la prossima" per chi la cerca): l'ora nuova e' per domani.</summary>
    [Fact]
    public void VoltaDiOggiAppenaPassata_SiParlaDiDomani()
    {
        using var s = Casa(adesso: 12, pastigliaAlle: 11);
        s.Voce("sposta la pastiglia alle 9");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a domani alle 9? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 9 a cominciare da domani?", s.ToString());
        s.Risponde("sì");
        OggiRestaPoiTutteAlle(s, 11, 9);
    }

    /// <summary>L'ora nuova oggi deve ancora venire: come prima, si parla della volta di oggi.</summary>
    [Fact]
    public void OraNuovaAncoraDaVenireOggi_SiParlaDiOggi()
    {
        using var s = Casa();
        s.Voce("sposta la pastiglia alle 19");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a oggi alle 19? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 19 a cominciare da oggi?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(15, 12, 19), Rip.Il(16, 12, 19), Rip.Il(17, 12, 19) }, s.Volte("la pastiglia", 3));
    }

    /// <summary>Corretta l'ora alla domanda: se nel giorno di quella volta e' gia' passata, si passa alla volta dopo.</summary>
    [Theory]
    [InlineData("no, alle 8")]
    [InlineData("anzi alle 8")]
    [InlineData("alle 8")]
    public void CorrettaLOraAllaDomanda_GiaPassataOggi_DaDomani(string correzione)
    {
        using var s = Casa();
        s.Voce("sposta la pastiglia alle 19");
        s.Risponde(correzione);
        Assert.True(s.UltimaRisposta == Domanda8, s.ToString());
        s.Risponde("tutte le volte");
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == Fatto8, s.ToString());
        OggiRestaPoiTutteAlle(s, 20, 8);
    }

    /// <summary>Un'ora dall'una alle sette: prima "Di mattina o di sera?", poi la volta giusta.</summary>
    [Fact]
    public void OraDaChiarire_DiMattina_GiaPassataOggi_DaDomani()
    {
        using var s = Casa(adesso: 18);
        s.Voce("sposta la pastiglia alle 5");
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Risponde("di mattina");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a domani alle 5? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 5 a cominciare da domani?", s.ToString());
        s.Risponde("sì");
        OggiRestaPoiTutteAlle(s, 20, 5);
    }

    /// <summary>Alle dieci di mattina "alle 5" e' oggi alle 17 (la mattina e' gia' passata: non si chiede, come sempre);
    /// corretto con "di mattina" e' per domani, non "Mi sembra una data già passata".</summary>
    [Theory]
    [InlineData("di mattina")]
    [InlineData("no, di mattina")]
    [InlineData("no, alle 5 di mattina")]
    public void OraSenzaMattinaNeSera_CorrettaDiMattina_GiaPassataOggi_Domani(string correzione)
    {
        using var s = Casa(adesso: 10);
        s.Voce("sposta la pastiglia alle 5");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a oggi alle 17? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde(correzione);
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a domani alle 5? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 5 a cominciare da domani?", s.ToString());
        s.Risponde("sì");
        OggiRestaPoiTutteAlle(s, 20, 5);
    }

    /// <summary>Un appuntamento da solo, chiarita l'ora: resta nel suo giorno, come prima.</summary>
    [Fact]
    public void AppuntamentoDaSolo_OraDaChiarire_RestaNelSuoGiorno()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 15, 0, 0));
        s.Metti("il dentista", 1, 10);
        s.Voce("sposta il dentista alle 5");
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Risponde("di sera");
        Assert.True(s.UltimaRisposta == "Sposto il dentista a domani alle 17?", s.ToString());
    }

    /// <summary>Il giorno della volta e' stato detto ("di oggi", "di stasera"): l'ora nuova e' per quel giorno, e se e' gia'
    /// passata lo dice, come per un appuntamento da solo.</summary>
    [Theory]
    [InlineData("sposta la pastiglia di oggi alle 8")]
    [InlineData("la pastiglia di oggi spostala alle 8")]
    [InlineData("sposta la pastiglia di stasera alle 8")]
    public void IlGiornoDetto_ELOraGiaPassata_LoDice(string frase)
    {
        using var s = Casa();
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == GiaPassata, s.ToString());
        Assert.Equal(new[] { Rip.Il(15, 12, 20), Rip.Il(16, 12, 20) }, s.Volte("la pastiglia", 2));
    }

    [Fact]
    public void IlGiornoDetto_ELOraAncoraDaVenire_QuelGiorno()
    {
        using var s = Casa();
        s.Voce("sposta la pastiglia di oggi alle 21");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a oggi alle 21? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("solo questo");
        Assert.Equal(new[] { Rip.Il(15, 12, 21), Rip.Il(16, 12, 20) }, s.Volte("la pastiglia", 2));
    }

    /// <summary>Un appuntamento da solo non ha "la volta dopo": come prima.</summary>
    [Fact]
    public void AppuntamentoDaSolo_OraGiaPassata_ComePrima()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 15, 0, 0));
        s.Metti("il dentista", 0, 20);
        s.Voce("sposta il dentista alle 8");
        Assert.True(s.UltimaRisposta == "Mi sembra una data già passata. A quando sposto il dentista?", s.ToString());
    }

    /// <summary>La serie finisce oggi: non c'e' una volta dopo, resta "già passata".</summary>
    [Fact]
    public void LaSerieFinisceOggi_NonCeUnaVoltaDopo()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 15, 0, 0));
        s.Serie("la pastiglia", Rip.OgniGiorno, new DateTime(2026, 12, 1, 20, 0, 0), fino: new DateOnly(2026, 12, 15));
        s.Voce("sposta la pastiglia alle 8");
        Assert.True(s.UltimaRisposta == GiaPassata, s.ToString());
    }

    /// <summary>La volta di domani era stata cancellata "solo questa": si passa a quella dopo.</summary>
    [Fact]
    public void LaVoltaDopoECancellata_SiPassaAQuellaAncoraDopo()
    {
        using var s = Casa();
        var domani = Assert.Single(s.Arch.DelGiorno(new DateOnly(2026, 12, 16)));
        domani.Cancellato = true; s.Arch.Salva(domani);
        s.Voce("sposta la pastiglia alle 8");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a giovedì 17 dicembre alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
    }

    /// <summary>Ogni lunedi' alle 18, detto il lunedi' pomeriggio: l'ora nuova (le 10) e' per lunedi' prossimo, e la ginnastica
    /// di stasera resta.</summary>
    [Fact]
    public void OgniLunedi_OraGiaPassataOggi_DalLunediDopo()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 21, 15, 0, 0));
        s.Serie("la ginnastica", Rip.Ogni(DayOfWeek.Monday), new DateTime(2026, 12, 7, 18, 0, 0));
        s.Voce("sposta la ginnastica alle 10");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica a lunedì 28 dicembre alle 10? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica tutte le volte, ogni lunedì alle 10 a cominciare da lunedì 28 dicembre?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto! Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 28 dicembre. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 18), Rip.Il(28, 12, 10), Rip.Il(4, 1, 10, anno: 2027) }, s.Volte("la ginnastica", 15));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    /// <summary>Il 5 di ogni mese alle 18, detto il 5 pomeriggio: la volta dopo e' tra un mese (non era ancora preparata).</summary>
    [Fact]
    public void OgniMese_OraGiaPassataOggi_DalMeseDopo()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 5, 15, 0, 0));
        s.Serie("pago l'affitto", new Regola(Frequenza.Mese, 1, 0, 5), new DateTime(2026, 11, 5, 18, 0, 0));
        s.Voce("sposta l'affitto alle 10");
        Assert.True(s.UltimaRisposta == "Sposto l'affitto a martedì 5 gennaio 2027 alle 10? Si ripete il 5 di ogni mese. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto l'affitto tutte le volte, il 5 di ogni mese alle 10 a cominciare da martedì 5 gennaio 2027?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(5, 12, 18), Rip.Il(5, 1, 10, anno: 2027), Rip.Il(5, 2, 10, anno: 2027) }, s.Volte("pago l'affitto", 70));
        Assert.Equal(new[] { Rip.Il(5, 11, 18) }, s.Arch.Tra(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)).Select(a => a.Inizio));
    }

    /// <summary>Lo stesso giorno della settimana piu' avanti e un'altra ora: i giorni restano quelli, l'ora cambia da quel
    /// giorno ("a cominciare da lunedì 28 dicembre") e la volta che viene prima (lunedi' 21) resta dov'era.</summary>
    [Fact]
    public void StessoGiornoPiuAvanti_AltraOra_TutteLeVolte_LaVoltaPrimaResta()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica a lunedì 28 alle 10");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica a lunedì 28 dicembre alle 10? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica tutte le volte, ogni lunedì alle 10 a cominciare da lunedì 28 dicembre?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 10), Rip.Il(4, 1, 10, anno: 2027) }, s.Volte("la ginnastica", 21));
    }

    /// <summary>Senza un'ora nuova e' la volta indicata che va piu' avanti (come prima): "a cominciare da lunedì 28" lo dice.</summary>
    [Fact]
    public void StessoGiornoPiuAvanti_StessaOra_TutteLeVolte_ComePrima()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica a lunedì 28");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica di lunedì 21 dicembre a lunedì 28 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica tutte le volte, ogni lunedì alle 9 a cominciare da lunedì 28 dicembre?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, anno: 2027) }, s.Volte("la ginnastica", 21));
    }

    // ------------------------------------------------------------------ l'archivio

    /// <summary>La volta di un giorno lontano si prepara da sola (non tutte quelle prima), e quando poi ci si arriva di fila
    /// non se ne fa il doppio.</summary>
    [Fact]
    public void VoltaDel_PreparaSoloQuella_EPoiNonNeFaIlDoppio()
    {
        using var s = new Simulatore();
        var serie = s.Pastiglia();
        int prima = s.Arch.Tutti().Count;
        var lontana = s.Arch.VoltaDel(serie.Id, new DateOnly(2027, 6, 1));
        Assert.NotNull(lontana);
        Assert.Equal(Rip.Il(1, 6, 8, anno: 2027), lontana!.Inizio);
        Assert.Equal(new DateOnly(2027, 6, 1), lontana.GiornoSerie);
        Assert.Equal(prima + 1, s.Arch.Tutti().Count);
        Assert.Equal(lontana.Id, s.Arch.VoltaDel(serie.Id, new DateOnly(2027, 6, 1))!.Id);
        Assert.Single(s.Arch.Tra(new DateTime(2027, 6, 1), new DateTime(2027, 6, 2)));
        Assert.Equal(30, s.Arch.Tra(new DateTime(2027, 6, 1), new DateTime(2027, 7, 1)).Count);
    }

    [Fact]
    public void VoltaDel_NienteSeQuelGiornoNonCade_OSeEStataCancellata()
    {
        using var s = new Simulatore();
        var serie = s.Ginnastica();
        Assert.Null(s.Arch.VoltaDel(serie.Id, new DateOnly(2026, 12, 22)));      // un martedi'
        Assert.Null(s.Arch.VoltaDel(serie.Id, new DateOnly(2026, 11, 30)));      // prima che cominci
        var lunedi = s.Arch.VoltaDel(serie.Id, new DateOnly(2026, 12, 21));
        Assert.NotNull(lunedi);
        lunedi!.Cancellato = true; s.Arch.Salva(lunedi);
        Assert.Null(s.Arch.VoltaDel(serie.Id, new DateOnly(2026, 12, 21)));
        var finita = s.Serie("il corso", Rip.Ogni(DayOfWeek.Friday), new DateTime(2026, 12, 4, 17, 0, 0), fino: new DateOnly(2026, 12, 20));
        Assert.Null(s.Arch.VoltaDel(finita.Id, new DateOnly(2026, 12, 25)));
        Assert.Null(s.Arch.VoltaDel(9999, new DateOnly(2026, 12, 25)));
    }

    /// <summary>"Tutte le volte" da una volta lontana, non ancora preparata: quelle di mezzo (con l'ora vecchia) ci sono tutte.</summary>
    [Fact]
    public void SpostaSerieDa_UnaVoltaLontana_QuelleDiMezzoRestanoConLOraVecchia()
    {
        using var s = new Simulatore();
        var serie = s.Pastiglia();
        var lontana = s.Arch.VoltaDel(serie.Id, new DateOnly(2027, 3, 1))!;
        s.Arch.SpostaSerieDa(serie.Id, lontana, Rip.Il(1, 3, 9, anno: 2027), serie.Regola);
        var tutte = s.Arch.Tra(new DateTime(2026, 12, 1), new DateTime(2027, 3, 11)).Select(a => a.Inizio).ToList();
        Assert.Equal(100, tutte.Count);
        Assert.All(tutte.Take(90), v => Assert.Equal(8, v.Hour));
        Assert.All(tutte.Skip(90), v => Assert.Equal(9, v.Hour));
        Assert.Equal(tutte.Select(v => v.Date).Distinct().Count(), tutte.Count);
    }
}
