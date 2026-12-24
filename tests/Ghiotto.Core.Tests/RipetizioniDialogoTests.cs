using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Aiuti per le prove dei dialoghi sugli impegni che si ripetono (decisione 8). Il simulatore parte da martedi' 15 dicembre
/// 2026 alle 10. Le frasi si dicono COL NOME ("Ehi Ghiotto, ..."), le risposte alle domande di Ghiotto senza nome dopo qualche
/// secondo (come risponde una persona), oppure tutto scritto nella barra.
/// </summary>
static class Rip
{
    public const string SoloOTutte = "Solo questo o tutte le volte?";
    public const string NonCapitoSoloOTutte = "Non ho capito. Solo questo o tutte le volte?";

    /// <summary>Detto a voce col nome.</summary>
    public static Simulatore Voce(this Simulatore s, string frase) => s.Dice("Ehi Ghiotto, " + frase, wake: true);
    /// <summary>La risposta a una domanda sua: senza il nome, dopo qualche secondo.</summary>
    public static Simulatore Risponde(this Simulatore s, string frase) { s.Passano(3); return s.Dice(frase, wake: false); }
    /// <summary>Una battuta nel modo scelto: "voce" = la prima col nome e le risposte senza; "nome" = tutte col nome;
    /// "scritto" = tutte scritte nella barra.</summary>
    public static Simulatore Battuta(this Simulatore s, string modo, string frase, bool prima = false) => modo switch
    {
        "scritto" => s.Scrive(frase),
        "nome" => s.Voce(frase),
        _ => prima ? s.Voce(frase) : s.Risponde(frase),
    };
    /// <summary>Un dialogo intero nel modo scelto: la prima frase e poi le risposte.</summary>
    public static Simulatore Dialogo(this Simulatore s, string modo, params string[] battute)
    {
        for (int i = 0; i < battute.Length; i++) s.Battuta(modo, battute[i], prima: i == 0);
        return s;
    }

    public static Regola Ogni(params DayOfWeek[] giorni) => new(Frequenza.Settimana, 1, Regola.Maschera(giorni));
    public static readonly Regola OgniGiorno = new(Frequenza.Giorno);

    /// <summary>Mette nell'archivio un impegno che si ripete (senza passare dal dialogo): ritorna la serie.</summary>
    public static Serie Serie(this Simulatore s, string titolo, Regola regola, DateTime inizio, DateOnly? fino = null)
    {
        s.Arch.CreaSerie(new Serie { Titolo = titolo, Regola = regola, Inizio = inizio, Fino = fino });
        return s.Arch.SerieVive().Single(x => x.Titolo == titolo);
    }
    /// <summary>La pastiglia ogni giorno alle 8, da due settimane (da martedi' primo dicembre).</summary>
    public static Serie Pastiglia(this Simulatore s) => s.Serie("la pastiglia", OgniGiorno, new DateTime(2026, 12, 1, 8, 0, 0));
    /// <summary>La ginnastica ogni lunedi' alle 9, da lunedi' 7 dicembre.</summary>
    public static Serie Ginnastica(this Simulatore s) => s.Serie("la ginnastica", Ogni(DayOfWeek.Monday), new DateTime(2026, 12, 7, 9, 0, 0));
    public static Appuntamento Metti(this Simulatore s, string titolo, int traGiorni, int ora, int minuti = 0)
    {
        var a = new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddDays(traGiorni).AddHours(ora).AddMinutes(minuti) };
        s.Arch.Salva(a);
        return a;
    }

    /// <summary>Le volte (non cancellate) di quel titolo da oggi per tanti giorni: giorno e ora.</summary>
    public static List<DateTime> Volte(this Simulatore s, string titolo, int giorni = 30) =>
        s.Arch.Tra(s.Adesso.Date, s.Adesso.Date.AddDays(giorni)).Where(a => a.Titolo == titolo).Select(a => a.Inizio).OrderBy(x => x).ToList();
    public static DateTime Il(int giorno, int mese, int ora, int minuti = 0, int anno = 2026) => new(anno, mese, giorno, ora, minuti, 0);
    public static string Regole(this Simulatore s) => string.Join(" | ", s.Arch.SerieVive().OrderBy(x => x.Id).Select(x => $"{x.Titolo}: {x.Regola.Scritta()}"));
}

/// <summary>
/// Segnare un impegno che si ripete: lo stesso dialogo di un appuntamento da solo (i pezzi che mancano si chiedono, "Di mattina
/// o di sera?" per le ore dall'una alle sette, poi la frase che dice come si ripete con "giusto?", e si segna solo dopo il si'),
/// a voce e scritto.
/// </summary>
public class RipetizioniCreazioneTests
{
    public static IEnumerable<object[]> Modi() => new[] { new object[] { "voce" }, new object[] { "nome" }, new object[] { "scritto" } };

    [Theory]
    [MemberData(nameof(Modi))]
    public void OgniLunedi_SiSegnaSoloDopoIlSi(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni lunedì alle 9 ho la ginnastica", prima: true);
        Assert.Equal("Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Assert.Empty(s.Arch.SerieVive());

        s.Battuta(modo, "sì");
        Assert.Equal("Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", serie.Regola.Scritta());
        Assert.Equal(Rip.Il(21, 12, 9), serie.Inizio);
        Assert.Null(serie.Fino);
        Assert.Equal(30, serie.PreavvisoMin);
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) }, s.Volte("la ginnastica"));
        // ogni volta e' un appuntamento vero, col suo promemoria mezz'ora prima
        Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => { Assert.Equal(30, a.PreavvisoMin); Assert.False(a.Avvisato); Assert.Equal(serie.Id, a.Serie); });
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void DettoNo_NonSiSegnaNiente(string modo)
    {
        using var s = new Simulatore();
        s.Dialogo(modo, "ogni lunedì alle 9 ho la ginnastica", "lascia stare");
        Assert.Equal("Va bene, lascio stare. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Assert.Empty(s.Arch.SerieVive());
    }

    /// <summary>Tutte le forme chieste: la frase, quello che Ghiotto ripete, la regola segnata e la prima volta.</summary>
    public static IEnumerable<object[]> Forme() => new[]
    {
        // ogni giorno
        new object[] { "tutti i giorni alle 8 devo prendere la pastiglia", "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=DAILY", "2026-12-16 08:00" },
        new object[] { "ogni giorno alle 20 prendo la pastiglia", "Ogni giorno alle 20 devi prendere la pastiglia, a cominciare da oggi: giusto?", "FREQ=DAILY", "2026-12-15 20:00" },
        new object[] { "ricordami di prendere la pastiglia ogni giorno alle 8", "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=DAILY", "2026-12-16 08:00" },
        new object[] { "la pastiglia tutti i giorni alle 8", "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=DAILY", "2026-12-16 08:00" },
        // un giorno della settimana, anche piu' d'uno
        new object[] { "ogni lunedì alle 9 ho la ginnastica", "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 09:00" },
        new object[] { "ho la fisioterapia tutti i lunedì alle dieci", "Ogni lunedì alle 10 hai la fisioterapia, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 10:00" },
        new object[] { "ogni lunedì e giovedì alle 18 ho la piscina", "Ogni lunedì e giovedì alle 18 devi andare in piscina, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO,TH", "2026-12-17 18:00" },
        // dal lunedi' al venerdi'
        new object[] { "dal lunedì al venerdì alle 13 il pranzo alla mensa", "Dal lunedì al venerdì alle 13 hai il pranzo alla mensa, a cominciare da oggi: giusto?", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "2026-12-15 13:00" },
        // il 5 di ogni mese
        new object[] { "il 5 di ogni mese alle 10 pago l'affitto", "Il 5 di ogni mese alle 10 devi pagare l'affitto, a cominciare da martedì 5 gennaio 2027: giusto?", "FREQ=MONTHLY;BYMONTHDAY=5", "2027-01-05 10:00" },
        new object[] { "il 31 di ogni mese alle 10 pago la bolletta", "L'ultimo giorno di ogni mese alle 10 devi pagare la bolletta, a cominciare da giovedì 31 dicembre: giusto?", "FREQ=MONTHLY;BYMONTHDAY=31", "2026-12-31 10:00" },
        // ogni anno
        new object[] { "ogni anno il 3 marzo è il compleanno di Giulia", "Ogni anno il 3 marzo alle 9 hai il compleanno di giulia, a cominciare da mercoledì 3 marzo 2027: giusto?", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3", "2027-03-03 09:00" },
        // ogni due settimane, in tutti i modi di dirlo
        new object[] { "una settimana sì e una no il martedì alle 15 ho la fisioterapia", "Ogni due settimane il martedì alle 15 hai la fisioterapia, a cominciare da oggi: giusto?", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU", "2026-12-15 15:00" },
        new object[] { "ogni due settimane il giovedì alle 17 vado dal fisioterapista", "Ogni due settimane il giovedì alle 17 devi andare dal fisioterapista, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TH", "2026-12-17 17:00" },
        new object[] { "ogni quindici giorni il giovedì alle 17 vado dal fisioterapista", "Ogni due settimane il giovedì alle 17 devi andare dal fisioterapista, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TH", "2026-12-17 17:00" },
    };

    [Theory]
    [MemberData(nameof(Forme))]
    public void LeFormeChieste_AVoce(string frase, string ripete, string regola, string prima) => UnaForma("voce", frase, ripete, regola, prima);

    [Theory]
    [MemberData(nameof(Forme))]
    public void LeFormeChieste_Scritte(string frase, string ripete, string regola, string prima) => UnaForma("scritto", frase, ripete, regola, prima);

    static void UnaForma(string modo, string frase, string ripete, string regola, string prima)
    {
        using var s = new Simulatore();
        s.Battuta(modo, frase, prima: true);
        Assert.Equal(ripete, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Battuta(modo, "sì");
        Assert.StartsWith("Ok! " + ripete[..ripete.IndexOf(", a cominciare")], s.UltimaRisposta);
        Assert.EndsWith("Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(regola, serie.Regola.Scritta());
        Assert.Equal(DateTime.Parse(prima), serie.Inizio);
        Assert.Equal(DateTime.Parse(prima), s.Arch.Tra(s.Adesso, s.Adesso.AddDays(400)).Min(a => a.Inizio));
    }

    // ------------------------------------------------------------------ le domande in mezzo

    [Theory]
    [MemberData(nameof(Modi))]
    public void SenzaLOra_LaChiede(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni lunedì ho la ginnastica", prima: true);
        Assert.Equal("A che ora è la ginnastica?", s.UltimaRisposta);
        s.Battuta(modo, "alle 9");
        Assert.Equal("Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Battuta(modo, "sì");
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
        Assert.Equal(Rip.Il(21, 12, 9), s.Volte("la ginnastica")[0]);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void UnOraTraLUnaELeSette_ChiedeMattinaOSera(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni giorno alle 5 la pastiglia", prima: true);
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        s.Battuta(modo, "di sera");
        Assert.Equal("Ogni giorno alle 17 devi prendere la pastiglia, a cominciare da oggi: giusto?", s.UltimaRisposta);
        s.Battuta(modo, "sì");
        Assert.Equal(Rip.Il(15, 12, 17), Assert.Single(s.Arch.SerieVive()).Inizio);
    }

    [Theory]
    [InlineData("di mattina", 7, "domani")]
    [InlineData("di sera", 19, "oggi")]
    public void DalLunediAlVenerdi_AlleSetteEMezza(string parte, int ora, string da)
    {
        using var s = new Simulatore();
        s.Voce("dal lunedì al venerdì alle 7 e mezza la pastiglia");
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        s.Risponde(parte);
        Assert.Equal($"Dal lunedì al venerdì alle {(ora == 7 ? "7" : "19")} e mezza devi prendere la pastiglia, a cominciare da {da}: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        // sabato 19 e domenica 20 niente
        var volte = s.Volte("la pastiglia", 8);
        Assert.DoesNotContain(volte, v => v.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        Assert.Contains(Rip.Il(18, 12, ora, 30), volte);
        Assert.Contains(Rip.Il(21, 12, ora, 30), volte);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void OgniSettimanaSenzaIlGiorno_ChiedeDaCheGiorno(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni settimana alle 10 ho la ginnastica", prima: true);
        Assert.Equal("A cominciare da che giorno?", s.UltimaRisposta);
        s.Battuta(modo, "il giovedì");
        Assert.Equal("Ogni giovedì alle 10 hai la ginnastica, a cominciare da giovedì 17 dicembre: giusto?", s.UltimaRisposta);
        s.Battuta(modo, "sì");
        Assert.Equal("FREQ=WEEKLY;BYDAY=TH", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    [Fact]
    public void TutteLeDomandeUnaDopoLAltra()
    {
        using var s = new Simulatore();
        s.Voce("ogni mese pago l'affitto");
        Assert.Equal("A che ora devi pagare l'affitto?", s.UltimaRisposta);
        s.Risponde("alle 5");
        Assert.Equal("A cominciare da che giorno?", s.UltimaRisposta);
        s.Risponde("il 5");
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        s.Risponde("di pomeriggio");
        Assert.Equal("Il 5 di ogni mese alle 17 devi pagare l'affitto, a cominciare da martedì 5 gennaio 2027: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Risponde("sì");
        Assert.Equal("Ok! Il 5 di ogni mese alle 17 devi pagare l'affitto. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=5", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
        Assert.Equal(new[] { Rip.Il(5, 1, 17, 0, 2027), Rip.Il(5, 2, 17, 0, 2027), Rip.Il(5, 3, 17, 0, 2027) }, s.Volte("pago l'affitto", 100));
    }

    [Fact]
    public void OgniAnnoSenzaIlGiorno_ChiedeDaCheGiorno()
    {
        using var s = new Simulatore();
        s.Voce("ogni anno ho la visita dal cardiologo");
        Assert.Equal("A che ora è la visita dal cardiologo?", s.UltimaRisposta);
        s.Risponde("alle 11");
        Assert.Equal("A cominciare da che giorno?", s.UltimaRisposta);
        s.Risponde("il 20 marzo");
        Assert.Equal("Ogni anno il 20 marzo alle 11 hai la visita dal cardiologo, a cominciare da sabato 20 marzo 2027: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal("FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=20", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    [Fact]
    public void DaCheGiorno_RispostaNonCapita_LoRichiedeDueVolteEPoiLascia()
    {
        using var s = new Simulatore();
        s.Voce("ogni settimana alle 10 ho la ginnastica");
        Assert.Equal("A cominciare da che giorno?", s.UltimaRisposta);
        s.Risponde("pippo");
        Assert.Equal("Non ho capito. A cominciare da che giorno?", s.UltimaRisposta);
        s.Risponde("pluto");
        Assert.Equal("Non ho capito. A cominciare da che giorno?", s.UltimaRisposta);
        // la domanda si ripete due volte al massimo, poi basta (e non si segna niente)
        s.Risponde("paperino");
        Assert.DoesNotContain("A cominciare da che giorno?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Assert.Empty(s.Arch.SerieVive());
    }

    [Fact]
    public void DaCheGiorno_NonLoSa_NonSegnaNiente()
    {
        using var s = new Simulatore();
        s.Voce("ogni settimana alle 10 ho la ginnastica");
        s.Risponde("boh");
        Assert.Equal("Va bene: quando lo sai, dimmelo e lo segno. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.SerieVive());
    }

    [Fact]
    public void LaCosaChiestaDopo_LaRipetizioneNellaRisposta()
    {
        using var s = new Simulatore();
        s.Voce("devo prendere la pastiglia");
        Assert.Equal("Quando devi prendere la pastiglia?", s.UltimaRisposta);
        s.Risponde("ogni giorno alle 8");
        Assert.Equal("Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal("FREQ=DAILY", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    [Fact]
    public void LOraChiesta_ELaRipetizioneNellaRisposta()
    {
        using var s = new Simulatore();
        s.Voce("domani ho il dentista");
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        s.Risponde("alle 10, ogni settimana");
        Assert.Equal("Ogni mercoledì alle 10 devi andare dal dentista, a cominciare da domani: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal("FREQ=WEEKLY;BYDAY=WE", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    // ------------------------------------------------------------------ le correzioni a "giusto?"

    [Theory]
    [InlineData("no, alle 10", "Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 10:00")]
    [InlineData("no, il martedì", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU", "2026-12-22 09:00")]
    [InlineData("no, ogni lunedì e mercoledì", "Ogni lunedì e mercoledì alle 9 hai la ginnastica, a cominciare da domani: giusto?", "FREQ=WEEKLY;BYDAY=MO,WE", "2026-12-16 09:00")]
    [InlineData("no, da gennaio", "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 4 gennaio 2027: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2027-01-04 09:00")]
    public void AGiusto_UnaCorrezione_LoRipeteCorretto(string correzione, string ripete, string regola, string prima)
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde(correzione);
        Assert.Equal(ripete, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Risponde("sì");
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(regola, serie.Regola.Scritta());
        Assert.Equal(DateTime.Parse(prima), serie.Inizio);
    }

    [Theory]
    [InlineData("fino a marzo", "da lunedì 21 dicembre fino a mercoledì 31 marzo 2027", "2027-03-31")]
    [InlineData("per due mesi", "da lunedì 21 dicembre fino a sabato 20 febbraio 2027", "2027-02-20")]
    public void AGiusto_LaFineDettaDopo(string aggiunta, string daFinoA, string fino)
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde(aggiunta);
        Assert.Equal($"Ogni lunedì alle 9 hai la ginnastica, {daFinoA}: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal(DateOnly.Parse(fino), Assert.Single(s.Arch.SerieVive()).Fino);
    }

    [Fact]
    public void AGiusto_No_ChiedeDiNuovoCheCosaE()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde("no");
        Assert.Equal("Forse ho capito male, ripetimelo: che appuntamento è?", s.UltimaRisposta);
        s.Risponde("la piscina");
        Assert.Equal("Ogni lunedì alle 9 devi andare in piscina, a cominciare da lunedì 21 dicembre: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Risponde("sì");
        Assert.Equal("la piscina", Assert.Single(s.Arch.SerieVive()).Titolo);
    }

    [Fact]
    public void UnAppuntamentoDaSolo_AGiustoDiventaCheSiRipete()
    {
        using var s = new Simulatore();
        s.Voce("lunedì alle 9 ho la ginnastica");
        Assert.Equal("Lunedì 21 dicembre alle 9 hai la ginnastica: giusto?", s.UltimaRisposta);
        s.Risponde("sì, ma ogni lunedì");
        Assert.Equal("Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Risponde("sì");
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    [Fact]
    public void SiEIlPromemoriaInsieme()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde("sì, avvisami un'ora prima");
        Assert.Equal("Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta un'ora prima! Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(60, Assert.Single(s.Arch.SerieVive()).PreavvisoMin);
        Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => Assert.Equal(60, a.PreavvisoMin));
    }

    // ------------------------------------------------------------------ l'inizio e la fine

    [Theory]
    [InlineData("ogni giorno alle 8 la pastiglia fino a Natale", "da domani fino a venerdì 25 dicembre", "2026-12-25", 10)]
    [InlineData("ogni giorno alle 8 la pastiglia per una settimana", "da domani fino a martedì 22 dicembre", "2026-12-22", 7)]
    [InlineData("ogni giorno alle 8 la pastiglia per dieci giorni", "da domani fino a venerdì 25 dicembre", "2026-12-25", 10)]
    [InlineData("ogni giorno alle 8 la pastiglia fino a fine mese", "da domani fino a giovedì 31 dicembre", "2026-12-31", 16)]
    [InlineData("ogni giorno alle 8 la pastiglia fino a venerdì", "da domani fino a venerdì 18 dicembre", "2026-12-18", 3)]
    [InlineData("ogni giorno alle 8 la pastiglia fino al 20 dicembre", "da domani fino a domenica 20 dicembre", "2026-12-20", 5)]
    public void ConLaFine(string frase, string daFinoA, string fino, int quante)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.Equal($"Ogni giorno alle 8 devi prendere la pastiglia, {daFinoA}: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal($"Ok! Ogni giorno alle 8 devi prendere la pastiglia, {daFinoA[daFinoA.IndexOf("fino a")..]}. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(DateOnly.Parse(fino), Assert.Single(s.Arch.SerieVive()).Fino);
        // dopo la fine non ce ne sono piu', nemmeno chiedendo molto avanti
        Assert.Equal(quante, s.Volte("la pastiglia", 400).Count);
        Assert.Equal(DateTime.Parse(fino).AddHours(8), s.Volte("la pastiglia", 400)[^1]);
    }

    [Fact]
    public void LaFinePrimaDellInizio_NonSiSegna()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 la pastiglia fino a ieri");
        Assert.Equal("Così finirebbe prima di cominciare. Me lo ripeti?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Assert.Empty(s.Arch.SerieVive());
    }

    [Theory]
    [InlineData("da lunedì prossimo ogni giorno alle 8 la pastiglia", "lunedì 21 dicembre", "2026-12-21 08:00")]
    [InlineData("ogni giorno alle 8 la pastiglia da lunedì prossimo", "lunedì 21 dicembre", "2026-12-21 08:00")]
    [InlineData("da domani ogni giorno alle 8 la pastiglia", "domani", "2026-12-16 08:00")]
    [InlineData("dal primo gennaio ogni giorno alle 8 la pastiglia", "venerdì 1 gennaio 2027", "2027-01-01 08:00")]
    public void ConIlGiornoDaCuiComincia(string frase, string da, string prima)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.Equal($"Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da {da}: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal(DateTime.Parse(prima), Assert.Single(s.Arch.SerieVive()).Inizio);
        Assert.Equal(DateTime.Parse(prima), s.Volte("la pastiglia", 60)[0]);
    }

    [Fact]
    public void IlGiornoDaCuiCominciaNonTorna_ChiedeQualeDeiDue()
    {
        using var s = new Simulatore();
        s.Voce("da lunedì 22 ogni giorno alle 8 la pastiglia");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Risponde("martedì");
        Assert.Equal("Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da martedì 22 dicembre: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal(Rip.Il(22, 12, 8), Assert.Single(s.Arch.SerieVive()).Inizio);
    }

    [Fact]
    public void UnGiornoCheNonEsiste_LoDice()
    {
        using var s = new Simulatore();
        s.Voce("dal 30 febbraio ogni giorno alle 8 la pastiglia");
        Assert.Equal("Il 30 febbraio non esiste. Che giorno intendevi?", s.UltimaRisposta);
        Assert.Empty(s.Arch.SerieVive());
    }

    /// <summary>La prima volta e' oggi se l'ora deve ancora venire, senno' la prossima.</summary>
    [Theory]
    [InlineData("ogni giorno alle 11 la pastiglia", "oggi", "2026-12-15 11:00")]
    [InlineData("ogni giorno alle 9 e mezza la pastiglia", "domani", "2026-12-16 09:30")]
    [InlineData("ogni martedì alle 15 la pastiglia", "oggi", "2026-12-15 15:00")]
    [InlineData("ogni martedì alle 9 la pastiglia", "martedì 22 dicembre", "2026-12-22 09:00")]
    public void LaPrimaVolta_OggiSeLOraDeveAncoraVenire(string frase, string da, string prima)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.EndsWith($"devi prendere la pastiglia, a cominciare da {da}: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal(DateTime.Parse(prima), Assert.Single(s.Arch.SerieVive()).Inizio);
    }

    // ------------------------------------------------------------------ i giorni difficili

    [Fact]
    public void IlTrentunoDiOgniMese_NeiMesiCortiELUltimoGiorno()
    {
        using var s = new Simulatore();
        s.Voce("il 31 di ogni mese alle 10 pago la bolletta");
        s.Risponde("sì");
        var volte = s.Volte("pago la bolletta", 200);
        Assert.Equal(new[] { Rip.Il(31, 12, 10), Rip.Il(31, 1, 10, 0, 2027), Rip.Il(28, 2, 10, 0, 2027), Rip.Il(31, 3, 10, 0, 2027), Rip.Il(30, 4, 10, 0, 2027), Rip.Il(31, 5, 10, 0, 2027), Rip.Il(30, 6, 10, 0, 2027) }, volte);
    }

    [Fact]
    public void IlTrentaDiOgniMese_AFebbraioELUltimoGiorno()
    {
        using var s = new Simulatore();
        s.Voce("il 30 di ogni mese alle 10 pago la rata");
        Assert.Equal("Il 30 di ogni mese alle 10 devi pagare la rata, a cominciare da mercoledì 30 dicembre: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(30, 12, 10), Rip.Il(30, 1, 10, 0, 2027), Rip.Il(28, 2, 10, 0, 2027), Rip.Il(30, 3, 10, 0, 2027) }, s.Volte("pago la rata", 110));
    }

    [Fact]
    public void IlVentinoveFebbraio_NegliAnniNormaliEIlVentotto()
    {
        using var s = new Simulatore();
        s.Voce("ogni anno il 29 febbraio alle 10 è il compleanno di Ada");
        Assert.Equal("Ogni anno il 29 febbraio alle 10 hai il compleanno di ada, a cominciare da domenica 28 febbraio 2027: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        var volte = s.Arch.Tra(s.Adesso, s.Adesso.AddYears(2).AddMonths(3)).Select(a => a.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(28, 2, 10, 0, 2027), Rip.Il(29, 2, 10, 0, 2028), Rip.Il(28, 2, 10, 0, 2029) }, volte);
    }

    /// <summary>Col cambio dell'ora (ultima domenica di marzo e di ottobre) le 8 restano le 8.</summary>
    [Fact]
    public void ColCambioDellOra_LeOttoRestanoLeOtto()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 la pastiglia");
        s.Risponde("sì");
        var volte = s.Arch.Tra(Rip.Il(26, 3, 0, 0, 2027), Rip.Il(31, 3, 0, 0, 2027)).Select(a => a.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(26, 3, 8, 0, 2027), Rip.Il(27, 3, 8, 0, 2027), Rip.Il(28, 3, 8, 0, 2027), Rip.Il(29, 3, 8, 0, 2027), Rip.Il(30, 3, 8, 0, 2027) }, volte);
        var autunno = s.Arch.Tra(Rip.Il(30, 10, 0, 0, 2027), Rip.Il(2, 11, 0, 0, 2027)).Select(a => a.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(30, 10, 8, 0, 2027), Rip.Il(31, 10, 8, 0, 2027), Rip.Il(1, 11, 8, 0, 2027) }, autunno);
    }

    // ------------------------------------------------------------------ quello che NON e' una serie

    /// <summary>Solo le parole che dicono che si ripete fanno una serie: tutto il resto resta un appuntamento da solo
    /// (o quello che era prima).</summary>
    [Theory]
    [InlineData("lunedì alle 9 ho la ginnastica", "Lunedì 21 dicembre alle 9 hai la ginnastica: giusto?")]
    [InlineData("il 3 marzo alle 10 è il compleanno di Giulia", "Mercoledì 3 marzo 2027 alle 10 hai il compleanno di giulia: giusto?")]
    [InlineData("domani alle 8 prendo la pastiglia", "Domani alle 8 devi prendere la pastiglia: giusto?")]
    [InlineData("il 5 gennaio alle 10 pago l'affitto", "Martedì 5 gennaio 2027 alle 10 devi pagare l'affitto: giusto?")]
    public void SenzaLeParoleDellaRipetizione_UnAppuntamentoDaSolo(string frase, string ripete)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.Equal(ripete, s.UltimaRisposta);
        s.Risponde("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Null(a.Serie);
        Assert.Empty(s.Arch.SerieVive());
        Assert.DoesNotContain("ogni volta", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dal 3 al 10 sono in vacanza")]
    [InlineData("cosa faccio ogni lunedì?")]
    [InlineData("che cosa ho ogni lunedì")]
    [InlineData("ogni tanto mi gira la testa")]
    [InlineData("ogni volta che esco dimentico le chiavi")]
    [InlineData("ogni quanto devo prendere la pastiglia")]
    [InlineData("cerca la mail di ogni lunedì")]
    [InlineData("che impegni ho tutti i giorni")]
    public void FrasiCheNonSegnanoNiente(string frase)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.DoesNotContain("giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Empty(s.Arch.SerieVive());
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Le forme che nessuno ha chiesto restano come prima: un appuntamento solo, e Ghiotto dice che non sa ripeterlo.</summary>
    [Theory]
    [InlineData("ogni due giorni alle 9 la pastiglia")]
    [InlineData("il primo lunedì del mese alle 10 ho la riunione")]
    [InlineData("ogni tre mesi alle 10 ho il controllo")]
    [InlineData("ogni giorno tranne la domenica alle 8 prendo la pastiglia")]
    public void LeFormeNonChieste_UnaVoltaSolaELoDice(string frase)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.DoesNotContain("Ogni", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Contains("Le cose che si ripetono così non le so ancora segnare: per ora lo segno solo questa volta.", s.UltimaRisposta);
        Assert.Null(Assert.Single(s.Arch.Tutti()).Serie);
        Assert.Empty(s.Arch.SerieVive());
    }

    // ------------------------------------------------------------------ due volte la stessa, e una volta sola

    [Fact]
    public void LaStessaDueVolte_NonNeFaDue()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde("sì");
        s.Passano(20 * 60);
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        Assert.Equal("Questo l'avevo già segnato: ogni lunedì alle 9 hai la ginnastica. Ti serve altro?", s.UltimaRisposta);
        Assert.Single(s.Arch.SerieVive());
        Assert.Equal(2, s.Volte("la ginnastica", 14).Count);
    }

    [Fact]
    public void UnAppuntamentoCheCEraGia_DiventaLaPrimaVolta()
    {
        using var s = new Simulatore();
        s.Metti("la ginnastica", 6, 9);            // lunedi' 21 alle 9, segnato da solo
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9) }, s.Volte("la ginnastica", 14));
    }

    [Fact]
    public void UnaSerieConUnaVoltaSola_EUnAppuntamentoNormale()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 la pastiglia fino a domani");
        Assert.Equal("Domani alle 8 devi prendere la pastiglia: giusto?", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.Null(Assert.Single(s.Arch.Tutti()).Serie);
        Assert.Empty(s.Arch.SerieVive());
    }

    // ------------------------------------------------------------------ scritto nella barra: la riga "Segna nel calendario"

    [Theory]
    [InlineData("ogni lunedì alle 9 ginnastica", "Segna nel calendario: ginnastica, ogni lunedì alle 9")]
    [InlineData("ginnastica ogni lunedì alle 9", "Segna nel calendario: ginnastica, ogni lunedì alle 9")]
    [InlineData("pastiglia tutti i giorni alle 20", "Segna nel calendario: pastiglia, ogni giorno alle 20")]
    [InlineData("pastiglia ogni giorno alle 5", "Segna nel calendario: pastiglia, ogni giorno alle 5")]
    [InlineData("ogni lunedì ginnastica", "Segna nel calendario: ginnastica, ogni lunedì")]
    [InlineData("ogni lunedì e giovedì alle 18 piscina", "Segna nel calendario: piscina, ogni lunedì e giovedì alle 18")]
    [InlineData("il 5 di ogni mese alle 9 l'affitto", "Segna nel calendario: l'affitto, il 5 di ogni mese alle 9")]
    [InlineData("ogni due settimane alle 15 la fisioterapia", "Segna nel calendario: la fisioterapia, ogni due settimane alle 15")]
    [InlineData("dal lunedì al venerdì alle 13 la mensa", "Segna nel calendario: la mensa, dal lunedì al venerdì alle 13")]
    [InlineData("ogni giorno alle 8 la pastiglia fino a Natale", "Segna nel calendario: la pastiglia, ogni giorno alle 8, fino a venerdì 25 dicembre")]
    [InlineData("ogni giorno alle 8 la pastiglia per 10 giorni", "Segna nel calendario: la pastiglia, ogni giorno alle 8, per 10 giorni")]
    [InlineData("da lunedì prossimo ogni giorno alle 8 la pastiglia", "Segna nel calendario: la pastiglia, ogni giorno alle 8, da lunedì 21 dicembre")]
    [InlineData("ogni settimana alle 10 il mercato", "Segna nel calendario: il mercato, ogni settimana alle 10")]
    [InlineData("ogni sera alle 9 le gocce", "Segna nel calendario: le gocce, ogni giorno alle 21")]
    public void LaRigaDelCalendario_DiceComeSiRipete(string scritto, string riga)
    {
        using var s = new Simulatore();
        var c = s.Cervello.AppuntamentoScritto(scritto);
        Assert.NotNull(c);
        Assert.Equal(riga, Cervello.RigaCalendario(c!, s.Adesso));
        // e Invio fa quello che la riga dice: parte il dialogo di un impegno che si ripete (niente si segna prima del si')
        s.Scrive(scritto);
        Assert.Empty(s.Arch.Tutti());
        Assert.True(s.UltimaRisposta.EndsWith("giusto?") || s.UltimaRisposta is "A che ora è la ginnastica?" or AiutiCreazione.MattinaOSera or "A cominciare da che giorno?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("ogni lunedì")]
    [InlineData("tutti i giorni")]
    [InlineData("ogni tanto vado al mare")]
    public void LaRigaDelCalendario_NonCEPerQuelloCheNonSiSegna(string scritto)
    {
        using var s = new Simulatore();
        Assert.Null(s.Cervello.AppuntamentoScritto(scritto));
    }

    [Fact]
    public void Scritto_ConTutteLeDomande()
    {
        using var s = new Simulatore();
        s.Scrive("ogni giorno alle 3 pastiglia");
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        Assert.Null(s.Cervello.AppuntamentoScritto("di pomeriggio"));      // risponde alla domanda: non e' un appuntamento nuovo
        s.Scrive("di pomeriggio");
        Assert.Equal("Ogni giorno alle 15 devi prendere la pastiglia, a cominciare da oggi: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Equal("Ok! Ogni giorno alle 15 devi prendere la pastiglia. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(Rip.Il(15, 12, 15), Assert.Single(s.Arch.SerieVive()).Inizio);
    }

    [Fact]
    public void Scritto_UnaParolaSbagliata_PrimaChiedeSeIntendevaQuella()
    {
        using var s = new Simulatore();
        s.Scrive("ginastica ogni lunedì alle 9");
        Assert.Equal("Intendevi forse \"ginnastica\"?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Equal("Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }
}
