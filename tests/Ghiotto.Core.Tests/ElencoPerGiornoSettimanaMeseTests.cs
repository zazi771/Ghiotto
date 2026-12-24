namespace Ghiotto.Core.Tests;

/// <summary>Chiesto dall'utente: Ghiotto deve saper elencare gli appuntamenti non solo di un anno qualunque ma anche di un
/// giorno, di una settimana e di un mese qualunque, passati compresi.</summary>
public class ElencoPerGiornoSettimanaMeseTests
{
    static readonly DateTime Adesso = new(2026, 12, 23, 20, 30, 0);      // mercoledì

    static Simulatore Con(bool chiamato = true)
    {
        var s = new Simulatore(Adesso);
        void App(string titolo, int anno, int mese, int giorno, int ora) => s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = new DateTime(anno, mese, giorno, ora, 0, 0) });
        App("cardiologo", 2025, 8, 20, 9);
        App("geometra", 2026, 11, 10, 9);          // novembre, il mese scorso
        App("medico", 2026, 12, 7, 9);             // due settimane fa (7-13 dicembre)
        App("barbiere", 2026, 12, 16, 15);         // la settimana scorsa (14-20 dicembre)
        App("notaio", 2026, 12, 28, 11);           // la prossima settimana
        App("dentista", 2027, 1, 12, 10);
        App("oculista", 2027, 8, 20, 9);
        App("commercialista", 2028, 3, 3, 9);
        if (chiamato) s.Dice("ehi ghiotto");
        return s;
    }

    // ---------------------------------------------------------------- un giorno
    [Theory]
    [InlineData("dimmi appuntamenti del 12 gennaio", "Martedì 12 gennaio 2027 hai un impegno: alle 10 dal dentista. Ti serve altro?")]
    [InlineData("elenca gli appuntamenti di lunedì", "Lunedì 28 dicembre hai un impegno: alle 11 dal notaio. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di domani", "Domani non hai impegni. Ti serve altro?")]
    [InlineData("che appuntamenti avevo ieri", "Ieri non avevi impegni. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di ieri", "Ieri non avevi impegni. Ti serve altro?")]
    [InlineData("che appuntamenti avevo il 20 agosto 2025", "Mercoledì 20 agosto 2025 avevi un impegno: alle 9 dal cardiologo. Ti serve altro?")]
    // al passato e senza l'anno: il giorno gia' passato (chi segna un impegno nuovo pensa invece al prossimo)
    [InlineData("che appuntamenti avevo il 16 dicembre", "Mercoledì 16 dicembre avevi un impegno: alle 15 dal barbiere. Ti serve altro?")]
    [InlineData("che appuntamenti avevo lunedì", "Lunedì 21 dicembre non avevi impegni. Ti serve altro?")]              // lunedì scorso, non il prossimo
    [InlineData("che appuntamenti avevo mercoledì scorso", "Mercoledì 16 dicembre avevi un impegno: alle 15 dal barbiere. Ti serve altro?")]
    [InlineData("che appuntamenti avevo il 16", "Mercoledì 16 dicembre avevi un impegno: alle 15 dal barbiere. Ti serve altro?")]
    [InlineData("che appuntamenti avevo il 10 novembre", "Martedì 10 novembre avevi un impegno: alle 9 dal geometra. Ti serve altro?")]
    [InlineData("che appuntamenti ho il 16 dicembre", "Giovedì 16 dicembre 2027 non hai impegni. Ti serve altro?")]
    public void UnGiornoQualunque(string frase, string risposta)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- una settimana
    [Theory]
    [InlineData("dimmi appuntamenti della settimana scorsa")]
    [InlineData("che appuntamenti avevo la settimana scorsa")]
    [InlineData("cosa avevo in programma la settimana scorsa")]
    [InlineData("elencami gli impegni della scorsa settimana")]
    [InlineData("dimmi gli appuntamenti di una settimana fa")]
    [InlineData("che impegni avevo la settimana passata")]
    public void LaSettimanaScorsa(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal("La settimana scorsa avevi un impegno: mercoledì 16 dicembre alle 15 dal barbiere. Ti serve altro?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dimmi appuntamenti della settimana prossima", "La prossima settimana hai un impegno: lunedì 28 dicembre alle 11 dal notaio. Ti serve altro?")]
    [InlineData("che impegni ho la settimana dopo", "La prossima settimana hai un impegno: lunedì 28 dicembre alle 11 dal notaio. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di questa settimana", "Questa settimana non hai impegni. Ti serve altro?")]
    [InlineData("dimmi appuntamenti tra due settimane", "Nella settimana dal 4 al 10 gennaio non hai impegni. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di due settimane fa", "Nella settimana dal 7 al 13 dicembre avevi un impegno: lunedì 7 dicembre alle 9 dal medico. Ti serve altro?")]
    [InlineData("dimmi gli appuntamenti della settimana dell'11 gennaio", "Nella settimana dall'11 al 17 gennaio hai un impegno: martedì 12 gennaio 2027 alle 10 dal dentista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti della settimana del 12 gennaio", "Nella settimana dall'11 al 17 gennaio hai un impegno: martedì 12 gennaio 2027 alle 10 dal dentista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti della prima settimana di marzo 2028", "Nella settimana dall'1 al 7 marzo 2028 hai un impegno: venerdì 3 marzo 2028 alle 9 dal commercialista. Ti serve altro?")]
    public void UnaSettimanaQualunque(string frase, string risposta)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- un mese
    [Theory]
    [InlineData("dimmi appuntamenti del mese scorso", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("che appuntamenti avevo a novembre", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("che impegni c'erano a novembre", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di novembre 2026", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("dimmi appuntamenti dello scorso novembre", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("che appuntamenti ho a novembre", "A novembre 2027 non hai impegni. Ti serve altro?")]           // senza "avevo": il prossimo
    [InlineData("dimmi appuntamenti di agosto 2025", "Ad agosto 2025 avevi un impegno: 20 agosto alle 9 dal cardiologo. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di agosto dell'anno scorso", "Ad agosto 2025 avevi un impegno: 20 agosto alle 9 dal cardiologo. Ti serve altro?")]
    [InlineData("che impegni ho ad agosto dell'anno prossimo", "Ad agosto 2027 hai un impegno: 20 agosto alle 9 dall'oculista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti dello scorso agosto", "Ad agosto 2026 non avevi impegni. Ti serve altro?")]
    [InlineData("elenca gli appuntamenti di due mesi fa", "Ad ottobre 2026 non avevi impegni. Ti serve altro?")]
    [InlineData("che impegni ho tra otto mesi", "Ad agosto 2027 hai un impegno: 20 agosto alle 9 dall'oculista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti del mese prossimo", "A gennaio 2027 hai un impegno: 12 gennaio alle 10 dal dentista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di gennaio", "A gennaio 2027 hai un impegno: 12 gennaio alle 10 dal dentista. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di marzo 2028", "A marzo 2028 hai un impegno: 3 marzo alle 9 dal commercialista. Ti serve altro?")]
    [InlineData("elencami gli impegni di dicembre", "A dicembre 2026 hai 3 impegni: 7 dicembre alle 9 dal medico, 16 dicembre alle 15 dal barbiere e 28 dicembre alle 11 dal notaio. Ti serve altro?")]
    [InlineData("dimmi appuntamenti di questo mese", "A dicembre 2026 hai 3 impegni: 7 dicembre alle 9 dal medico, 16 dicembre alle 15 dal barbiere e 28 dicembre alle 11 dal notaio. Ti serve altro?")]
    public void UnMeseQualunque(string frase, string risposta)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- un anno detto in altri modi
    [Theory]
    [InlineData("che impegni ho tra due anni", "Nel 2028 hai un impegno: 3 marzo alle 9 dal commercialista. Ti serve altro?")]
    [InlineData("che impegni avevo due anni fa", "Nel 2024 non avevi impegni. Ti serve altro?")]
    [InlineData("che impegni avevo un anno fa", "Nel 2025 avevi un impegno: 20 agosto alle 9 dal cardiologo. Ti serve altro?")]
    public void UnAnnoContatoDaOggi(string frase, string risposta)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- scritto nella barra
    [Theory]
    [InlineData("appuntamenti settimana scorsa", "La settimana scorsa avevi un impegno: mercoledì 16 dicembre alle 15 dal barbiere. Ti serve altro?")]
    [InlineData("appuntamenti mese scorso", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("appuntamenti novembre 2026", "A novembre 2026 avevi un impegno: 10 novembre alle 9 dal geometra. Ti serve altro?")]
    [InlineData("impegni due settimane fa", "Nella settimana dal 7 al 13 dicembre avevi un impegno: lunedì 7 dicembre alle 9 dal medico. Ti serve altro?")]
    [InlineData("appuntamenti ieri", "Ieri non avevi impegni. Ti serve altro?")]
    public void Scritto(string frase, string risposta)
    {
        using var s = Con(chiamato: false);
        s.Scrive(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- le altre domande restano quelle
    [Theory]
    [InlineData("che appuntamenti ho il 12 gennaio", "Martedì 12 gennaio 2027 hai un impegno: alle 10 dal dentista. Ti serve altro?")]
    [InlineData("quando ho il dentista a gennaio", "Martedì 12 gennaio 2027 alle 10 devi andare dal dentista. Ti serve altro?")]
    [InlineData("che impegni ho nel fine settimana", "Nel fine settimana non hai impegni. Ti serve altro?")]
    [InlineData("che impegni ho nei prossimi giorni", "Nei prossimi giorni hai un impegno: lunedì 28 dicembre alle 11 dal notaio. Ti serve altro?")]
    public void LeAltreDomande_RestanoQuelle(string frase, string risposta)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal(risposta, s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- tanti: tutti nella finestra
    [Fact]
    public void UnaSettimanaConTantiImpegni_TuttiNellaFinestra()
    {
        using var s = Con();
        var lun = new DateTime(2026, 12, 28);
        foreach (var (titolo, giorno, ora) in new[] { ("farmacia", 0, 9), ("banca", 1, 10), ("posta", 2, 11), ("meccanico", 3, 12), ("ottico", 4, 15), ("fisioterapista", 5, 16) })
            s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = lun.AddDays(giorno).AddHours(ora) });
        s.Dice("dimmi gli appuntamenti della settimana prossima");
        Assert.StartsWith("La prossima settimana hai 7 impegni, li vedi qui accanto. Il primo è lunedì 28 dicembre alle 9, ", s.UltimaRisposta);
        Assert.DoesNotContain("calendario", s.UltimaRisposta);
        var r = s.Azioni[^1];
        Assert.Equal(7, r.Appuntamenti!.Count);
        Assert.True(r.Appuntamenti.Zip(r.Appuntamenti.Skip(1), (a, b) => a.Inizio <= b.Inizio).All(x => x));
        Assert.Null(r.Calendario);                         // il calendarietto starebbe sopra la finestra
        s.Dice("il secondo");
        Assert.Contains("notaio", s.UltimaRisposta);       // lunedì alle 9 la farmacia, poi alle 11 il notaio
    }

    [Fact]
    public void UnMeseConTantiImpegni_TuttiNellaFinestra()
    {
        using var s = Con();
        for (int g = 2; g <= 16; g += 2) s.Arch.Salva(new Appuntamento { Titolo = "fisioterapia", Inizio = new DateTime(2027, 2, g, 17, 0, 0) });
        s.Dice("elencami gli appuntamenti di febbraio");
        Assert.StartsWith("A febbraio 2027 hai 8 impegni, li vedi qui accanto. Il primo è martedì 2 febbraio 2027 alle 17, ", s.UltimaRisposta);
        Assert.Equal(8, s.Azioni[^1].Appuntamenti!.Count);
        Assert.Equal("febbraio 2027", s.Azioni[^1].AppuntamentiCercati);
    }

    [Fact]
    public void UnMesePassatoConTantiImpegni_Avevi()
    {
        using var s = Con();
        for (int g = 2; g <= 16; g += 2) s.Arch.Salva(new Appuntamento { Titolo = "fisioterapia", Inizio = new DateTime(2026, 10, g, 17, 0, 0) });
        s.Dice("che appuntamenti avevo a ottobre");
        Assert.StartsWith("Ad ottobre 2026 avevi 8 impegni, li vedi qui accanto. Il primo era ", s.UltimaRisposta);
        Assert.Equal(8, s.Azioni[^1].Appuntamenti!.Count);
    }

    // ---------------------------------------------------------------- la regola
    [Theory]
    [InlineData("dimmi appuntamenti della settimana scorsa", "2026-12-14", "2026-12-21", false)]
    [InlineData("che impegni ho la settimana prossima", "2026-12-28", "2027-01-04", false)]
    [InlineData("che impegni ho questa settimana", "2026-12-23", "2026-12-28", false)]       // da oggi a domenica
    [InlineData("appuntamenti tra tre settimane", "2027-01-11", "2027-01-18", false)]
    [InlineData("appuntamenti di tre settimane fa", "2026-11-30", "2026-12-07", false)]
    [InlineData("gli appuntamenti dell'ultima settimana di gennaio", "2027-01-25", "2027-02-01", false)]
    [InlineData("che impegni ho la settimana di Natale", "2026-12-21", "2026-12-28", false)]
    [InlineData("che impegni ho il mese prossimo", "2027-01-01", "2027-02-01", true)]
    [InlineData("che impegni avevo il mese scorso", "2026-11-01", "2026-12-01", true)]
    [InlineData("che impegni ho questo mese", "2026-12-01", "2027-01-01", true)]
    [InlineData("che impegni avevo tre mesi fa", "2026-09-01", "2026-10-01", true)]
    [InlineData("che impegni ho a marzo di quest'anno", "2026-03-01", "2026-04-01", true)]
    [InlineData("che impegni ho il prossimo dicembre", "2027-12-01", "2028-01-01", true)]
    [InlineData("che impegni avevo a dicembre", "2026-12-01", "2027-01-01", true)]
    public void PeriodoDegliImpegni_Regola(string frase, string da, string a, bool mese)
    {
        var p = Cervello.PeriodoDegliImpegni(frase, Adesso);
        Assert.NotNull(p);
        Assert.Equal(DateTime.Parse(da), p!.Da);
        Assert.Equal(DateTime.Parse(a), p.A);
        Assert.Equal(mese, p.Mese != null);
    }

    /// <summary>Un giorno preciso, una cosa, due mesi, nessun periodo: non e' "tutti gli impegni di quella settimana o mese".</summary>
    [Theory]
    [InlineData("che appuntamenti ho il 12 gennaio")]
    [InlineData("quando ho il dentista a gennaio")]
    [InlineData("che impegni ho lunedì della settimana prossima")]
    [InlineData("che impegni ho da gennaio a marzo")]
    [InlineData("che impegni ho domani")]
    [InlineData("dimmi tutti gli appuntamenti")]
    [InlineData("il prossimo appuntamento a gennaio")]
    public void PeriodoDegliImpegni_NonQuesti(string frase) => Assert.Null(Cervello.PeriodoDegliImpegni(frase, Adesso));
}
