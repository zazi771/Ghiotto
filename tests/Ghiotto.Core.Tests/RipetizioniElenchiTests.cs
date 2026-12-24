using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Gli elenchi con gli impegni che si ripetono. Per UN giorno si dicono come gli altri, alla loro ora. Negli elenchi di PIU'
/// giorni (settimana, mese, "i prossimi", il fine settimana) si dicono UNA volta sola, in fondo: «Questa settimana hai 2
/// impegni: domani alle 10 dal dentista e giovedì 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia.»
/// (martedi' 15 dicembre 2026, ore 10).
/// </summary>
public class RipetizioniElenchiTests
{
    /// <summary>Il dentista domani alle 10, la banca giovedi' 17 alle 16, e la pastiglia ogni giorno alle 8 (da due settimane).</summary>
    static Simulatore Casa(bool ginnastica = false)
    {
        var s = new Simulatore();
        s.Metti("dentista", 1, 10);
        s.Metti("banca", 2, 16);
        s.Pastiglia();
        if (ginnastica) s.Ginnastica();
        return s;
    }

    [Theory]
    [InlineData("che impegni ho questa settimana", "Questa settimana hai 2 impegni: domani alle 10 dal dentista e giovedì 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("cosa ho nei prossimi giorni", "Nei prossimi giorni hai 2 impegni: domani alle 10 dal dentista e giovedì 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("che impegni ho a dicembre", "A dicembre 2026 hai 2 impegni: 16 dicembre alle 10 dal dentista e 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("che impegni ho questo mese", "A dicembre 2026 hai 2 impegni: 16 dicembre alle 10 dal dentista e 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("qual è il prossimo appuntamento", "Il prossimo è domani alle 10: dal dentista. Poi giovedì 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("che impegni ho la settimana prossima", "La prossima settimana hai ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("cosa ho nel fine settimana", "Nel fine settimana hai ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("cosa ho sabato e domenica", "Sabato 19 dicembre e domenica 20 dicembre hai ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("che impegni ho a gennaio", "A gennaio 2027 hai ogni giorno alle 8 la pastiglia. Ti serve altro?")]
    public void PiuGiorni_QuelliCheSiRipetonoUnaVoltaSolaInFondo(string domanda, string risposta)
    {
        using var s = Casa();
        s.Voce(domanda);
        Assert.Equal(risposta, s.UltimaRisposta);

        using var scritto = Casa();
        scritto.Scrive(domanda);
        Assert.Equal(risposta, scritto.UltimaRisposta);
    }

    [Theory]
    [InlineData("cosa ho domani", "Domani hai 2 impegni: alle 8 la pastiglia e alle 10 dal dentista. Ti serve altro?")]
    [InlineData("che impegni ho giovedì", "Giovedì 17 dicembre hai 2 impegni: alle 8 la pastiglia e alle 16 in banca. Ti serve altro?")]
    [InlineData("che impegni ho venerdì", "Venerdì 18 dicembre hai un impegno: alle 8 la pastiglia. Ti serve altro?")]
    [InlineData("che impegni ho il 3 gennaio", "Domenica 3 gennaio 2027 hai un impegno: alle 8 la pastiglia. Ti serve altro?")]
    public void UnGiornoSolo_SiDiconoAllaLoroOraComeGliAltri(string domanda, string risposta)
    {
        using var s = Casa();
        s.Voce(domanda);
        Assert.Equal(risposta, s.UltimaRisposta);

        using var scritto = Casa();
        scritto.Scrive(domanda);
        Assert.Equal(risposta, scritto.UltimaRisposta);
    }

    [Fact]
    public void PiuSerie_TutteInFondo()
    {
        using var s = Casa(ginnastica: true);
        s.Voce("che impegni ho la settimana prossima");
        Assert.Equal("La prossima settimana hai ogni giorno alle 8 la pastiglia e ogni lunedì alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho questa settimana");
        // (la ginnastica di questa settimana era lunedi' 14: questa settimana non capita piu', non si dice)
        Assert.Equal("Questa settimana hai 2 impegni: domani alle 10 dal dentista e giovedì 17 dicembre alle 16 in banca. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho lunedì");
        Assert.Equal("Lunedì 21 dicembre hai 2 impegni: alle 8 la pastiglia e alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho a gennaio");
        Assert.Equal("A gennaio 2027 hai ogni giorno alle 8 la pastiglia e ogni lunedì alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void SoloCoseCheSiRipetono_IlProssimo()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Ginnastica();
        s.Voce("qual è il prossimo appuntamento");
        Assert.Equal("Il prossimo è domani alle 8: la pastiglia. Si ripete ogni giorno. E poi ogni lunedì alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void QuellaCheCominciaDopo_DiceDaQuando()
    {
        using var s = new Simulatore();
        s.Serie("la pastiglia", Rip.OgniGiorno, Rip.Il(18, 12, 20));
        s.Voce("che impegni ho questa settimana");
        Assert.Equal("Questa settimana hai ogni giorno alle 20 la pastiglia, da venerdì 18 dicembre. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho la settimana prossima");
        Assert.Equal("La prossima settimana hai ogni giorno alle 20 la pastiglia. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho domani");
        Assert.Equal("Domani non hai impegni. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void QuellaCheFinisce_DiceFinoAQuando_EDopoNonCEPiu()
    {
        using var s = new Simulatore();
        s.Serie("la pastiglia", Rip.OgniGiorno, Rip.Il(15, 12, 20), new DateOnly(2026, 12, 17));
        s.Voce("che impegni ho questa settimana");
        Assert.Equal("Questa settimana hai ogni giorno alle 20 la pastiglia, fino a giovedì 17 dicembre. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho oggi");
        Assert.Equal("Oggi hai un impegno: alle 20 la pastiglia. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho venerdì");
        Assert.Equal("Venerdì 18 dicembre non hai impegni. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho la settimana prossima");
        Assert.Equal("La prossima settimana non hai impegni. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void OgniMese_NelMeseInCuiCapita()
    {
        using var s = new Simulatore();
        s.Metti("dentista", 1, 10);
        s.Serie("l'affitto", new Regola(Frequenza.Mese, 1, 0, 5), Rip.Il(5, 1, 10, 0, 2027));
        s.Voce("che impegni ho a gennaio");
        Assert.Equal("A gennaio 2027 hai il 5 di ogni mese alle 10 l'affitto. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho questa settimana");
        Assert.Equal("Questa settimana hai un impegno: domani alle 10 dal dentista. Ti serve altro?", s.UltimaRisposta);
        s.Voce("qual è il prossimo appuntamento");
        Assert.Equal("Il prossimo è domani alle 10: dal dentista. E poi il 5 di ogni mese alle 10 l'affitto. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho il 5 gennaio");
        Assert.Equal("Martedì 5 gennaio 2027 hai un impegno: alle 10 l'affitto. Ti serve altro?", s.UltimaRisposta);
    }

    /// <summary>Una volta spostata "solo questa" non segue piu' la regola: si dice per conto suo, col suo giorno.</summary>
    [Fact]
    public void UnaVoltaSpostata_SiDicePerContoSuo()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        var domani = s.Arch.DelGiorno(new DateOnly(2026, 12, 16)).Single();
        domani.Inizio = Rip.Il(16, 12, 11); s.Arch.Salva(domani);
        s.Voce("che impegni ho questa settimana");
        Assert.Equal("Questa settimana hai un impegno: domani alle 11 la pastiglia. E poi ogni giorno alle 8 la pastiglia. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho domani");
        Assert.Equal("Domani hai un impegno: alle 11 la pastiglia. Ti serve altro?", s.UltimaRisposta);
    }

    /// <summary>Una volta cancellata "solo questa" in quel giorno non c'e'; se era l'unica dell'elenco, la serie non si nomina.</summary>
    [Fact]
    public void UnaVoltaCancellata_NonSiDice()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        var lunedi = s.Arch.DelGiorno(new DateOnly(2026, 12, 21)).Single();
        lunedi.Cancellato = true; s.Arch.Salva(lunedi);
        s.Voce("che impegni ho lunedì");
        Assert.Equal("Lunedì 21 dicembre non hai impegni. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho la settimana prossima");
        Assert.Equal("La prossima settimana non hai impegni. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho a gennaio");
        Assert.Equal("A gennaio 2027 hai ogni lunedì alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
    }

    // ------------------------------------------------------------------ con la decisione 7 ("che impegni ho" senza il giorno)

    [Fact]
    public void CheImpegniHo_OggiNienteDiRimasto_DiceIlPrimoGiornoCheHaQualcosa()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("che impegni ho");
        // (la pastiglia di oggi era alle 8, sono le 10; quella di domani e' di UN giorno: si dice alla sua ora)
        Assert.Equal("Oggi non hai più impegni, ma domani hai un impegno: alle 8 la pastiglia. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void CheImpegniHo_UnaCosaOgniLunedi_DiceLunedi()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("che impegni ho");
        Assert.Equal("Oggi non hai impegni, ma lunedì 21 dicembre hai un impegno: alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void CheImpegniHo_PrimaDellOra_QuelliDiOggi()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 7, 0, 0));
        s.Pastiglia();
        s.Metti("dentista", 0, 16);
        s.Voce("che impegni ho");
        Assert.Equal("Oggi hai 2 impegni: alle 8 la pastiglia e alle 16 dal dentista. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void TolteTutteLeVolte_NonHaPiuNiente()
    {
        using var s = new Simulatore();
        var serie = s.Pastiglia();
        s.Arch.CancellaSerieDa(serie.Id, new DateOnly(2026, 12, 16));
        s.Voce("che impegni ho");
        Assert.Equal("Non hai appuntamenti segnati. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho questa settimana");
        Assert.Equal("Questa settimana non hai impegni. Ti serve altro?", s.UltimaRisposta);
    }

    // ------------------------------------------------------------------ dopo un elenco: "cancellali"

    /// <summary>Dopo l'elenco di un giorno "cancellali" (e i due si') cancella quelli elencati, cioe' le volte di QUEL giorno:
    /// la serie continua.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DopoLElencoDiUnGiorno_Cancellali_SoloQuelliElencati(bool scritto)
    {
        using var s = Casa();
        void Dice(string f, bool prima = false) { if (scritto) s.Scrive(f); else if (prima) s.Voce(f); else s.Risponde(f); }
        Dice("che impegni ho domani", prima: true);
        Assert.Equal("Domani hai 2 impegni: alle 8 la pastiglia e alle 10 dal dentista. Ti serve altro?", s.UltimaRisposta);
        Dice("cancellali", prima: true);
        Assert.Equal("Li cancello tutti?", s.UltimaRisposta);
        Dice("sì");
        Assert.Equal("Sei sicuro? Cancello 2 impegni e poi non si possono recuperare.", s.UltimaRisposta);
        Dice("sì");
        Assert.Equal("Fatto, ho cancellato tutti e 2 gli impegni di domani. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.DelGiorno(new DateOnly(2026, 12, 16)));
        // la pastiglia degli altri giorni c'e' ancora, e la serie pure
        Assert.Single(s.Arch.SerieVive());
        var volte = s.Volte("la pastiglia", 10);
        Assert.Equal(9, volte.Count);
        Assert.DoesNotContain(Rip.Il(16, 12, 8), volte);
        Assert.Contains(Rip.Il(15, 12, 8), volte);
        Assert.Contains(Rip.Il(17, 12, 8), volte);
    }

    /// <summary>"Cancella tutti gli impegni di domani": lo stesso, solo le volte di quel giorno.</summary>
    [Fact]
    public void CancellaGliImpegniDiDomani_SoloLeVolteDiDomani()
    {
        using var s = Casa();
        s.Voce("cancella tutti gli appuntamenti di domani");
        Assert.Equal("Domani hai 2 impegni: alle 8 la pastiglia e alle 10 dal dentista. Li cancello tutti? Se vuoi cancellarne solo uno, dimmi l'ora o il nome.", s.UltimaRisposta);
        s.Risponde("sì");
        s.Risponde("sì");
        Assert.Equal("Fatto, ho cancellato tutti e 2 gli impegni di domani. Ti serve altro?", s.UltimaRisposta);
        Assert.Single(s.Arch.SerieVive());
        s.Voce("che impegni ho dopodomani");
        Assert.Equal("Giovedì 17 dicembre hai 2 impegni: alle 8 la pastiglia e alle 16 in banca. Ti serve altro?", s.UltimaRisposta);
    }
}
