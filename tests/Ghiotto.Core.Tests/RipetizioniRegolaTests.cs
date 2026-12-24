using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// La regola degli impegni che si ripetono (decisione dell'utente n. 8): in che giorni cade, come si scrive nell'archivio e come
/// si dice. I conti sono sul calendario: cambio dell'ora, mesi corti, 29 febbraio.
/// </summary>
public class RipetizioniRegolaTests
{
    static DateOnly G(int a, int m, int g) => new(a, m, g);
    static readonly Regola OgniGiorno = new(Frequenza.Giorno);
    static Regola Settimana(params DayOfWeek[] giorni) => new(Frequenza.Settimana, 1, Regola.Maschera(giorni));
    static Regola DueSettimane(params DayOfWeek[] giorni) => new(Frequenza.Settimana, 2, Regola.Maschera(giorni));
    static Regola DelMese(int giorno) => new(Frequenza.Mese, GiornoMese: giorno);
    static Regola DellAnno(int giorno, int mese) => new(Frequenza.Anno, GiornoMese: giorno, Mese: mese);

    // ------------------------------------------------------------ in che giorni cade
    [Fact]
    public void OgniGiorno_TuttiIGiorniDallaPrimaVolta()
    {
        var volte = OgniGiorno.Volte(G(2026, 12, 15), G(2026, 12, 1), G(2026, 12, 20)).ToList();
        Assert.Equal(new[] { 15, 16, 17, 18, 19, 20 }, volte.Select(g => g.Day));
        Assert.All(volte, g => Assert.Equal(12, g.Month));
    }

    [Fact]
    public void OgniLunedi_SoloILunedi()
    {
        var volte = Settimana(DayOfWeek.Monday).Volte(G(2026, 12, 21), G(2026, 12, 15), G(2027, 1, 31)).ToList();
        Assert.Equal(new[] { G(2026, 12, 21), G(2026, 12, 28), G(2027, 1, 4), G(2027, 1, 11), G(2027, 1, 18), G(2027, 1, 25) }, volte);
        Assert.All(volte, g => Assert.Equal(DayOfWeek.Monday, g.DayOfWeek));
    }

    [Fact]
    public void LunediEGiovedi_TuttiEDue()
    {
        var volte = Settimana(DayOfWeek.Monday, DayOfWeek.Thursday).Volte(G(2026, 12, 17), G(2026, 12, 15), G(2026, 12, 31)).ToList();
        Assert.Equal(new[] { G(2026, 12, 17), G(2026, 12, 21), G(2026, 12, 24), G(2026, 12, 28), G(2026, 12, 31) }, volte);
    }

    [Fact]
    public void DalLunediAlVenerdi_MaiSabatoEDomenica()
    {
        var r = Settimana(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        var volte = r.Volte(G(2026, 12, 15), G(2026, 12, 15), G(2027, 1, 15)).ToList();
        Assert.DoesNotContain(volte, g => g.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        Assert.Equal(24, volte.Count);
        Assert.Equal(G(2026, 12, 15), volte[0]);
        Assert.Equal(G(2027, 1, 15), volte[^1]);
    }

    [Fact]
    public void UnaSettimanaSiEUnaNo_SiContaDallaPrimaVolta()
    {
        var volte = DueSettimane(DayOfWeek.Tuesday).Volte(G(2026, 12, 15), G(2026, 12, 1), G(2027, 2, 1)).ToList();
        Assert.Equal(new[] { G(2026, 12, 15), G(2026, 12, 29), G(2027, 1, 12), G(2027, 1, 26) }, volte);
        // con due giorni: le settimane sono quelle da lunedi' a domenica, a partire da quella della prima volta
        var due = DueSettimane(DayOfWeek.Monday, DayOfWeek.Thursday).Volte(G(2026, 12, 17), G(2026, 12, 1), G(2027, 1, 20)).ToList();
        Assert.Equal(new[] { G(2026, 12, 17), G(2026, 12, 28), G(2026, 12, 31), G(2027, 1, 11), G(2027, 1, 14) }, due);
    }

    [Fact]
    public void Il5DiOgniMese()
    {
        var volte = DelMese(5).Volte(G(2027, 1, 5), G(2026, 12, 1), G(2027, 6, 30)).ToList();
        Assert.Equal(new[] { G(2027, 1, 5), G(2027, 2, 5), G(2027, 3, 5), G(2027, 4, 5), G(2027, 5, 5), G(2027, 6, 5) }, volte);
    }

    [Theory]
    [InlineData(31, new[] { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 })]
    [InlineData(30, new[] { 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 })]
    [InlineData(29, new[] { 29, 28, 29, 29, 29, 29, 29, 29, 29, 29, 29, 29 })]
    public void Il29Il30EIl31_NeiMesiCortiELUltimoGiorno(int giorno, int[] attesi)
    {
        var volte = DelMese(giorno).Volte(G(2027, 1, 1), G(2027, 1, 1), G(2027, 12, 31)).ToList();
        Assert.Equal(12, volte.Count);
        Assert.Equal(attesi, volte.Select(g => g.Day));
        Assert.Equal(Enumerable.Range(1, 12), volte.Select(g => g.Month));
    }

    [Fact]
    public void Il31_NelFebbraioBisestileEIl29()
    {
        Assert.Equal(G(2028, 2, 29), DelMese(31).Volte(G(2027, 1, 31), G(2028, 2, 1), G(2028, 2, 29)).Single());
        Assert.Equal(G(2028, 2, 29), DelMese(30).Volte(G(2027, 1, 30), G(2028, 2, 1), G(2028, 2, 29)).Single());
    }

    [Fact]
    public void OgniAnno_LoStessoGiorno()
    {
        var volte = DellAnno(3, 3).Volte(G(2027, 3, 3), G(2026, 1, 1), G(2031, 12, 31)).ToList();
        Assert.Equal(new[] { G(2027, 3, 3), G(2028, 3, 3), G(2029, 3, 3), G(2030, 3, 3), G(2031, 3, 3) }, volte);
    }

    [Fact]
    public void Il29Febbraio_NegliAnniNonBisestiliEIl28()
    {
        var volte = DellAnno(29, 2).Volte(G(2027, 2, 28), G(2027, 1, 1), G(2032, 12, 31)).ToList();
        Assert.Equal(new[] { G(2027, 2, 28), G(2028, 2, 29), G(2029, 2, 28), G(2030, 2, 28), G(2031, 2, 28), G(2032, 2, 29) }, volte);
    }

    [Fact]
    public void Prossima_QuelGiornoCompreso()
    {
        Assert.Equal(G(2026, 12, 15), OgniGiorno.Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2026, 12, 21), Settimana(DayOfWeek.Monday).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2026, 12, 21), Settimana(DayOfWeek.Monday).Prossima(G(2026, 12, 21)));
        Assert.Equal(G(2026, 12, 17), Settimana(DayOfWeek.Monday, DayOfWeek.Thursday).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2027, 1, 5), DelMese(5).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2026, 12, 31), DelMese(31).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2027, 2, 28), DelMese(31).Prossima(G(2027, 2, 15)));
        Assert.Equal(G(2027, 3, 3), DellAnno(3, 3).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2027, 2, 28), DellAnno(29, 2).Prossima(G(2026, 12, 15)));
        Assert.Equal(G(2028, 2, 29), DellAnno(29, 2).Prossima(G(2027, 3, 1)));
        // con la prima volta gia' fissata, "una settimana si' e una no" salta la settimana di mezzo
        Assert.Equal(G(2026, 12, 29), DueSettimane(DayOfWeek.Tuesday).Prossima(G(2026, 12, 16), G(2026, 12, 15)));
        // senza il giorno la regola non sa quando cade
        Assert.Null(new Regola(Frequenza.Settimana).Prossima(G(2026, 12, 15)));
        Assert.Null(new Regola(Frequenza.Mese).Prossima(G(2026, 12, 15)));
        Assert.Null(new Regola(Frequenza.Anno).Prossima(G(2026, 12, 15)));
    }

    public static IEnumerable<object[]> TutteLeRegole() => new[]
    {
        OgniGiorno, new Regola(Frequenza.Giorno, 15), Settimana(DayOfWeek.Monday), Settimana(DayOfWeek.Sunday), Settimana(DayOfWeek.Monday, DayOfWeek.Thursday),
        Settimana(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday),
        DueSettimane(DayOfWeek.Tuesday), DueSettimane(DayOfWeek.Saturday, DayOfWeek.Sunday), DelMese(1), DelMese(5), DelMese(29), DelMese(30), DelMese(31),
        DellAnno(3, 3), DellAnno(29, 2), DellAnno(31, 12), DellAnno(1, 1),
    }.Select(r => new object[] { r });

    /// <summary>Volte() e Cade() dicono la stessa cosa, giorno per giorno, per sei anni (bisestile compreso).</summary>
    [Theory]
    [MemberData(nameof(TutteLeRegole))]
    public void VolteECade_SonoDAccordo(Regola r)
    {
        foreach (var prima in new[] { G(2026, 12, 15), G(2027, 1, 31), G(2028, 2, 29) })
        {
            if (r.Prossima(prima) is not DateOnly primaVolta) continue;
            var volte = r.Volte(primaVolta, G(2026, 1, 1), G(2032, 12, 31)).ToHashSet();
            Assert.NotEmpty(volte);
            Assert.Contains(primaVolta, volte);
            for (var g = G(2026, 1, 1); g <= G(2032, 12, 31); g = g.AddDays(1))
                Assert.True(r.Cade(g, primaVolta) == volte.Contains(g), $"{r.Scritta()} dal {primaVolta}: {g}");
            // a pezzi (come li chiede l'archivio, un po' alla volta) vengono gli stessi giorni, senza doppioni e senza buchi
            var aPezzi = new List<DateOnly>();
            for (var da = G(2026, 1, 1); da <= G(2032, 12, 31); da = da.AddDays(37))
                aPezzi.AddRange(r.Volte(primaVolta, da, da.AddDays(36) > G(2032, 12, 31) ? G(2032, 12, 31) : da.AddDays(36)));
            Assert.Equal(volte.OrderBy(g => g), aPezzi);
        }
    }

    // ------------------------------------------------------------ l'ora resta quella (cambio dell'ora legale)
    [Fact]
    public void LeOttoRestanoLeOtto_AncheQuandoCambiaLOra()
    {
        var s = new Serie { Titolo = "la pastiglia", Regola = OgniGiorno, Inizio = new DateTime(2027, 3, 20, 8, 0, 0) };
        // 28 marzo 2027: comincia l'ora legale; 31 ottobre 2027: finisce
        foreach (var g in s.Volte(G(2027, 3, 20), G(2027, 11, 5)))
            Assert.Equal(new TimeSpan(8, 0, 0), s.Quando(g).TimeOfDay);
        Assert.Equal(new DateTime(2027, 3, 28, 8, 0, 0), s.Quando(G(2027, 3, 28)));
        Assert.Equal(new DateTime(2027, 10, 31, 8, 0, 0), s.Quando(G(2027, 10, 31)));
        Assert.Equal(231, s.Volte(G(2027, 3, 20), G(2027, 11, 5)).Count());
    }

    [Fact]
    public void LaFineELUltimoGiornoCompreso()
    {
        var s = new Serie { Regola = OgniGiorno, Inizio = new DateTime(2026, 12, 15, 8, 0, 0), Fino = G(2026, 12, 18) };
        Assert.Equal(new[] { 15, 16, 17, 18 }, s.Volte(G(2026, 12, 1), G(2027, 1, 31)).Select(g => g.Day));
        Assert.True(s.Attiva(G(2026, 12, 18)));
        Assert.False(s.Attiva(G(2026, 12, 19)));
        // la fine prima dell'inizio: nessuna volta
        var mai = new Serie { Regola = OgniGiorno, Inizio = new DateTime(2026, 12, 15, 8, 0, 0), Fino = G(2026, 12, 10) };
        Assert.Empty(mai.Volte(G(2026, 12, 1), G(2027, 1, 31)));
        Assert.False(mai.Attiva(G(2026, 12, 1)));
        // "ogni lunedi' fino a mercoledi'": dopo l'ultimo lunedi' non ce ne sono altre
        var lun = new Serie { Regola = Settimana(DayOfWeek.Monday), Inizio = new DateTime(2026, 12, 21, 9, 0, 0), Fino = G(2026, 12, 30) };
        Assert.True(lun.Attiva(G(2026, 12, 28)));
        Assert.False(lun.Attiva(G(2026, 12, 29)));
    }

    // ------------------------------------------------------------ com'e' scritta nell'archivio
    [Theory]
    [MemberData(nameof(TutteLeRegole))]
    public void ScrittaERiletta_ELaStessa(Regola r) => Assert.Equal(r, Regola.Leggi(r.Scritta()));

    [Fact]
    public void Scritta_ComeNeiCalendari()
    {
        Assert.Equal("FREQ=DAILY", OgniGiorno.Scritta());
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", Settimana(DayOfWeek.Monday).Scritta());
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO,TH", Settimana(DayOfWeek.Thursday, DayOfWeek.Monday).Scritta());
        Assert.Equal("FREQ=WEEKLY;INTERVAL=2;BYDAY=TU", DueSettimane(DayOfWeek.Tuesday).Scritta());
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=5", DelMese(5).Scritta());
        Assert.Equal("FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3", DellAnno(3, 3).Scritta());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ogni giorno")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=WEEKLY;BYDAY=XX")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=40")]
    [InlineData("FREQ=DAILY;COUNT=3")]
    [InlineData("BYDAY=MO")]
    public void UnTestoCheNonEUnaRegola_NonSiLegge(string? testo) => Assert.Null(Regola.Leggi(testo));

    // ------------------------------------------------------------ come si dice
    [Fact]
    public void Detta_ComeLaDirebbeUnaPersona()
    {
        Assert.Equal("ogni giorno", OgniGiorno.Detta());
        Assert.Equal("ogni lunedì", Settimana(DayOfWeek.Monday).Detta());
        Assert.Equal("ogni domenica", Settimana(DayOfWeek.Sunday).Detta());
        Assert.Equal("ogni lunedì e giovedì", Settimana(DayOfWeek.Thursday, DayOfWeek.Monday).Detta());
        Assert.Equal("ogni lunedì, mercoledì e venerdì", Settimana(DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday).Detta());
        Assert.Equal("dal lunedì al venerdì", Settimana(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday).Detta());
        Assert.Equal("dal lunedì al sabato", Settimana(DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday).Detta());
        Assert.Equal("dal venerdì alla domenica", Settimana(DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday).Detta());
        Assert.Equal("dal sabato al lunedì", Settimana(DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday).Detta());
        Assert.Equal("ogni sabato e domenica", Settimana(DayOfWeek.Saturday, DayOfWeek.Sunday).Detta());
        Assert.Equal("ogni giorno", Settimana(Enum.GetValues<DayOfWeek>()).Detta());
        Assert.Equal("ogni due settimane il martedì", DueSettimane(DayOfWeek.Tuesday).Detta());
        Assert.Equal("ogni due settimane la domenica", DueSettimane(DayOfWeek.Sunday).Detta());
        Assert.Equal("ogni due settimane il lunedì e il giovedì", DueSettimane(DayOfWeek.Monday, DayOfWeek.Thursday).Detta());
        Assert.Equal("il 5 di ogni mese", DelMese(5).Detta());
        Assert.Equal("il primo di ogni mese", DelMese(1).Detta());
        Assert.Equal("l'8 di ogni mese", DelMese(8).Detta());
        Assert.Equal("l'11 di ogni mese", DelMese(11).Detta());
        Assert.Equal("l'ultimo giorno di ogni mese", DelMese(31).Detta());
        Assert.Equal("ogni anno il 3 marzo", DellAnno(3, 3).Detta());
        Assert.Equal("ogni anno il primo gennaio", DellAnno(1, 1).Detta());
        Assert.Equal("ogni anno l'8 dicembre", DellAnno(8, 12).Detta());
        // quelle ancora senza giorno
        Assert.Equal("ogni settimana", new Regola(Frequenza.Settimana).Detta());
        Assert.Equal("ogni due settimane", new Regola(Frequenza.Settimana, 2).Detta());
        Assert.Equal("ogni mese", new Regola(Frequenza.Mese).Detta());
        Assert.Equal("ogni anno", new Regola(Frequenza.Anno).Detta());
    }

    // ------------------------------------------------------------ completare e spostare
    [Fact]
    public void Su_MetteLaRegolaSuQuelGiorno()
    {
        Assert.Equal(Settimana(DayOfWeek.Tuesday), new Regola(Frequenza.Settimana).Su(G(2026, 12, 22)));
        Assert.Equal(DueSettimane(DayOfWeek.Tuesday), new Regola(Frequenza.Settimana, 2).Su(G(2026, 12, 22)));
        Assert.Equal(DelMese(22), new Regola(Frequenza.Mese).Su(G(2026, 12, 22)));
        Assert.Equal(DellAnno(22, 12), new Regola(Frequenza.Anno).Su(G(2026, 12, 22)));
        Assert.Equal(OgniGiorno, OgniGiorno.Su(G(2026, 12, 22)));
    }

    [Fact]
    public void Completa_SoloColGiorno()
    {
        Assert.True(OgniGiorno.Completa);
        Assert.False(new Regola(Frequenza.Settimana).Completa);
        Assert.True(Settimana(DayOfWeek.Monday).Completa);
        Assert.False(new Regola(Frequenza.Mese).Completa);
        Assert.True(DelMese(5).Completa);
        Assert.False(new Regola(Frequenza.Anno).Completa);
        Assert.False(new Regola(Frequenza.Anno, GiornoMese: 3).Completa);
        Assert.True(DellAnno(3, 3).Completa);
    }

    [Fact]
    public void SpostataA_UnGiornoSoloDiventaQuelloNuovo()
    {
        // lunedi' 21 -> martedi' 22
        Assert.Equal(Settimana(DayOfWeek.Tuesday), Settimana(DayOfWeek.Monday).SpostataA(G(2026, 12, 21), G(2026, 12, 22)));
        Assert.Equal(DelMese(7), DelMese(5).SpostataA(G(2027, 1, 5), G(2027, 1, 7)));
        Assert.Equal(DellAnno(4, 3), DellAnno(3, 3).SpostataA(G(2027, 3, 3), G(2027, 3, 4)));
        // lo stesso giorno (cambia solo l'ora): la regola resta com'e'
        Assert.Equal(Settimana(DayOfWeek.Monday), Settimana(DayOfWeek.Monday).SpostataA(G(2026, 12, 21), G(2026, 12, 21)));
        // "ogni giorno" resta ogni giorno
        Assert.Equal(OgniGiorno, OgniGiorno.SpostataA(G(2026, 12, 21), G(2026, 12, 23)));
    }

    [Fact]
    public void SpostataA_ConPiuGiorniCambiaSoloQuello()
    {
        var lunGio = Settimana(DayOfWeek.Monday, DayOfWeek.Thursday);
        Assert.Equal(Settimana(DayOfWeek.Tuesday, DayOfWeek.Thursday), lunGio.SpostataA(G(2026, 12, 21), G(2026, 12, 22)));
        // una settimana dopo, stesso giorno della settimana: i giorni restano quelli
        Assert.Equal(lunGio, lunGio.SpostataA(G(2026, 12, 21), G(2026, 12, 28)));
        // sul giorno che c'e' gia': resta quello solo
        Assert.Equal(Settimana(DayOfWeek.Thursday), lunGio.SpostataA(G(2026, 12, 21), G(2026, 12, 24)));
    }
}
